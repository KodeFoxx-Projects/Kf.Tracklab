"""Assemble a local Windows Shipping preview from a completed UAT archive."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import tempfile
import zipfile


# Review changes in the UAT output before permitting additional binaries or runtime data.
PAYLOAD = frozenset("""
TrackLab.exe
NOTICES.txt
TrackLab/Content/Paks/global.ucas
TrackLab/Content/Paks/global.utoc
TrackLab/Content/Paks/TrackLab-Windows.pak
TrackLab/Content/Paks/TrackLab-Windows.ucas
TrackLab/Content/Paks/TrackLab-Windows.utoc
TrackLab/Binaries/Win64/tbb12.dll
TrackLab/Binaries/Win64/tbbmalloc.dll
TrackLab/Binaries/Win64/TrackLab-Win64-Shipping.exe
TrackLab/Binaries/Win64/DML/x64/DirectML.dll
TrackLab/Binaries/Win64/D3D12/x64/D3D12Core.dll
TrackLab/Binaries/Win64/D3D12/x64/d3d12SDKLayers.dll
Engine/Config/StagedBuild_TrackLab.ini
Engine/Plugins/NNE/NNERuntimeORT/Binaries/ThirdParty/Onnxruntime/Win64/onnxruntime.dll
Engine/Extras/Redist/en-us/vc_redist.arm64.exe
Engine/Extras/Redist/en-us/vc_redist.x64.exe
Engine/Content/Renderer/TessellationTable.bin
Engine/Content/Slate/Cursor/invisible.cur
Engine/Binaries/ThirdParty/DbgHelp/dbghelp.dll
Engine/Binaries/ThirdParty/Windows/XAudio2_9/x64/xaudio2_9redist.dll
Engine/Binaries/ThirdParty/Vorbis/Win64/VS2015/libvorbisfile_64.dll
Engine/Binaries/ThirdParty/Vorbis/Win64/VS2015/libvorbis_64.dll
Engine/Binaries/ThirdParty/Ogg/Win64/VS2015/libogg_64.dll
Engine/Binaries/ThirdParty/NVIDIA/NVaftermath/Win64/GFSDK_Aftermath_Lib.x64.dll
Engine/Binaries/ThirdParty/MsQuic/v220/win64/msquic.dll
""".split())
OMIT = {"Manifest_NonUFSFiles_Win64.txt", "Manifest_UFSFiles_Win64.txt"}
FONTS = ("ROBOTO_License.txt", "AndroidOpenSourceProject_License.txt", "Noto_License.txt")
# Reviewed against the Win64 Shipping link response and staged DLLs. Include only
# notice text, never the build metadata in Epic's .tps files or a directory dump.
RUNTIME_NOTICES = """
AgilitySDK_v1.619.3.license Blake3_License.txt DirectML_v1.15.4.license
Freetype2.14.1_License.TXT HarfBuzz_2-4-0_License.txt HarfBuzz_UCDN_License.txt
ICU_v78.1.license Imath_LICENSE.txt ITTAPI_License.txt JPEG_License.txt
libcurl_v8.16.0.license libexpat_License.txt libjpeg-turbo_License.txt
libPNG_v1.6.44_License.txt LibTiff_License.txt libwebsockets_notice.txt
MikkTSpace_License.txt MsQuic_License.txt nghttp2_v1.64.0.license NVAPI_v615.license
OggVorbis1.2.0_License.txt oneTBB_LICENSE.txt ONNXRuntime_v1.20.license
Onnxruntime_v1.24.1.license OpenAPV_vv0.2.0.1.license OpenColorIOCoreLib_License.txt
OpenColorIO_library_v2.4.1.license
OpenEXR_License.txt OpenSSL_License.txt Opus_License.txt
VorbisQualityImprovements_License.txt Zlib_License.txt
""".split()
# Pin the complete notice set, including the 70 ONNX Runtime component notices.
# Recheck the DLLs, link response and notice texts when updating the engine.
RUNTIME_SHA256 = "6fb5e1f6c3a6dc894fa6ff12713818da491f64bdb3b64f2420ee16595dfd31d7"
# Only distribute the reviewed public export from export_brands.cs.
CIRCUIT_SHA256 = "3f082d8c09a627af12544d7ed8197d7c08cbb278ffa7bd0e9cf46cfd559c6a22"
PICKER_SHA256 = "4c715bb9a4c98caa568b4a79d13b9b01fdb82a32ec26ba577175e13c47a7c2ca"
PRIVATE_TEXT = re.compile(rb"(?i)(?:\b[a-z]:[\\/]|\\\\[\w.-]+\\|/(?:users|home)/|privatetracks|^Log\w+: )", re.M)


def check_file(path: Path) -> None:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size == 0 or is_link(info):
        raise ValueError("Expected a non-empty regular file")


def is_link(info: os.stat_result) -> bool:
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)


def runtime_notices(third_party: Path) -> bytes:
    directory = third_party / "Licenses"
    sources = {name: directory / name for name in RUNTIME_NOTICES}
    sources.update({
        "HarfBuzz-ms-use": third_party / "HarfBuzz/harfbuzz-12.2.0/src/ms-use/COPYING",
        "AMD AGS": third_party / "AMD/AMD_AGS/inc/amd_ags.h",
        "libpas": third_party / "libpas/src/libpas/ue_include/verse_heap_config_ue.h",
        "Speex resampler": third_party / "libOpus/opus-1.3.1-12/include/speex_resampler.h",
        "WebM": directory / "CEF3_Chromium_License.txt",
    })
    sources.update((p.name, p) for p in directory.glob("*_vort.1.24.1.license"))
    # The 1.24.1 file covers ONNX. The runtime also uses Microsoft's MIT text.
    # Keep licence bodies without older package version headers.
    bodies = {
        "ONNXRuntime_v1.20.license": ("ONNX Runtime", "MIT License"),
        "OpenColorIO_library_v2.4.1.license": ("OpenColorIO", "Copyright Contributors"),
        "libcurl_v8.16.0.license": ("libcurl", "COPYRIGHT AND PERMISSION NOTICE"),
    }
    sections = []
    for name, path in sorted(sources.items()):
        check_file(path)
        encoding = "utf-8-sig"
        if name == "OggVorbis1.2.0_License.txt":
            encoding = "utf-16"
        elif name in ("HarfBuzz_2-4-0_License.txt", "libjpeg-turbo_License.txt"):
            encoding = "cp1252"
        text = path.read_text(encoding=encoding)
        # Select only the copyright and permission block from each header.
        if path.suffix == ".h":
            text = text[:text.index("\n\n")] if name == "AMD AGS" else text[:text.index("*/") + 2]
        elif name == "WebM":
            # Epic bundles the libvpx and libwebm licences together here.
            text = text.replace("\n\n", "\n")
            text = text[text.index("\nlibvpx\n"):text.index("\nWebP image encoder/decoder\n")]
        elif name in bodies:
            name, marker = bodies[name]
            text = text[text.index(marker):]
        sections.append(f"===== {name} =====\n\n{text.rstrip()}\n")
    data = "\n".join(sections).encode("utf-8")
    if PRIVATE_TEXT.search(data) or b"\0" in data or hashlib.sha256(data).hexdigest() != RUNTIME_SHA256:
        raise ValueError("Unexpected runtime notices, review installed engine licence files")
    return data


def picker_data(catalogue: str, stock: str) -> bytes:
    """Supply the four ODbL plan views as used in the picker, in east/south metres."""
    points = re.findall(r"\{(-?\d+),(-?\d+)\}", catalogue.partition("FPoint Points[] = {")[2])
    routes = {}
    for line in catalogue.splitlines():
        match = re.search(r", (\d+), (\d+), 0x[\da-fA-F]+, TEXT\(\"(Indy|GP|DoningtonNational|DoningtonGP)\"\)", line)
        if match:
            start, count = map(int, match.groups()[:2])
            routes[match[3]] = [[int(x), int(y)] for x, y in points[start:start+count]]
    controls = {}
    for key, quoted in re.findall(r'^    \{TEXT\("([A-Za-z0-9]+)"\), TEXT\((".+")\), (?:true|false)\},$', stock, re.M):
        if key in routes:
            road = json.loads(json.loads(quoted))["circuit"]
            controls[key] = [{k: p[k] for k in ("x", "y", "radius", "elevation")} for p in road["points"]]
    data = json.dumps({
        "source": "© OpenStreetMap contributors https://www.openstreetmap.org/copyright",
        "licence": "ODbL 1.0 https://opendatacommons.org/licenses/odbl/1-0/",
        "eastSouthMetres": routes,
        "workshopKnotsMetres": controls,
        "elevation": "© Environment Agency 2022, OGL v3.0 https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/",
    }, ensure_ascii=False, separators=(",", ":"), sort_keys=True).encode("utf-8")
    if hashlib.sha256(data).hexdigest() != PICKER_SHA256:
        raise ValueError("Public circuit previews differ from the reviewed outlines")
    return data


def check_interface(entries: list[str]) -> set[str]:
    prefix = "TrackLab/Content/Inspection/Interface/"
    expected = {prefix + cue + ".ogg" for cue in ("focus", "click", "back", "confirm")}
    if {entry for entry in entries if entry.startswith(prefix)} != expected:
        raise ValueError("Missing or unexpected interface audio in the UFS manifest")
    engine = "TrackLab/Content/Inspection/Audio/"
    idle = engine + "GTIdle.ogg"
    if [entry for entry in entries if entry.startswith(engine)] != [idle]:
        raise ValueError("Missing or unexpected engine audio in the UFS manifest")
    return expected | {idle}


def check_gallery(catalogue: str, entries: list[str]) -> set[str]:
    prefix = "TrackLab/Content/CircuitCards/"
    required = {prefix + name for name in re.findall(r'TEXT\("(circuit-[0-9a-f]{16}\.png)"\)', catalogue)}
    if not required or {e for e in entries if e.startswith(prefix)} != required:
        raise ValueError("Circuit cards in the UFS manifest differ from the preview catalogue")
    font = "TrackLab/Content/Fonts/BarlowCondensed-SemiBoldItalic.ttf"
    if font not in entries:
        raise ValueError("Missing Barlow Condensed in the UFS manifest")
    return required | {font}


def manifest_entries(manifest: Path) -> list[str]:
    check_file(manifest)
    return [line.partition("\t")[0].replace("\\", "/")
            for line in manifest.read_text(encoding="utf-8-sig").splitlines()]


def check_plugins(archive: Path, engine: Path, catalogue: str) -> set[str]:
    """Audit cooked plugins and identify reviewed public files staged both ways."""
    entries = manifest_entries(archive / "Manifest_UFSFiles_Win64.txt")
    public = check_gallery(catalogue, entries) | check_interface(entries)
    # The wet cubemap is loaded by name and can be absent even when the map cooks.
    for sky in ("zwartkops_curve_afternoon_2k", "farmland_overcast_2k"):
        if f"TrackLab/Content/Inspection/Range/{sky}.uasset" not in entries:
            raise ValueError(f"Missing sky cubemap in the UFS manifest: {sky}")
    if "TrackLab/Content/Inspection/Radio/Recovery.pcm" not in entries:
        raise ValueError("Missing recovery radio in the UFS manifest")
    if "TrackLab/Content/Inspection/Range/WeatherSky.uasset" not in entries:
        raise ValueError("Missing circuit overcast material in the UFS manifest")
    if "TrackLab/Content/Inspection/Range/WorkshopRoad.uasset" not in entries:
        raise ValueError("Missing surface picker material in the UFS manifest")
    if "TrackLab/Content/Inspection/Range/WorkshopWater.uasset" not in entries:
        raise ValueError("Missing Workshop water material in the UFS manifest")
    if "TrackLab/Content/Inspection/Range/WorkshopKerbs.uasset" not in entries:
        raise ValueError("Missing Workshop kerb paint in the UFS manifest")
    if "TrackLab/Content/Inspection/Range/WorkshopGravel.uasset" not in entries:
        raise ValueError("Missing Workshop gravel material in the UFS manifest")
    for part in ("Caps/StaticMeshes/Tyre", "Caps/StaticMeshes/Module", "WorkshopRubber",
                 "WorkshopModuleRed", "WorkshopModuleWhite"):
        if f"TrackLab/Content/Inspection/Range/{part}.uasset" not in entries:
            raise ValueError(f"Missing Workshop barrier asset in the UFS manifest: {part}")
    for finish in ("WetPaint", "WetGlass"):
        if f"TrackLab/Content/Inspection/Effects/{finish}.uasset" not in entries:
            raise ValueError(f"Missing wet car material in the UFS manifest: {finish}")
    if "TrackLab/Content/Inspection/Effects/LensRain.uasset" not in entries:
        raise ValueError("Missing rain lens material in the UFS manifest")
    rig = ("Chassis Bed WheelFL WheelFR WheelML WheelMR WheelRL WheelRR BeaconL BeaconR "
           "Boom BoomSleeve Extension Cylinder Piston Hoist Hinge Tip Hook Spreader Sling Clamp RatchetStrap")
    missing = {f"TrackLab/Content/Inspection/Racers/Flatbed/StaticMeshes/{part}.uasset"
               for part in rig.split()} - set(entries)
    if missing:
        raise ValueError("Missing recovery meshes in the UFS manifest: " + ", ".join(sorted(missing)))
    # The source pivot list is checked before packaging. The cook must
    # retain every moving mesh even when loaded only by its runtime name.
    blades = [entry for entry in entries if re.fullmatch(
        r"TrackLab/Content/Inspection/Racers/[^/]+/StaticMeshes/WiperR?\.uasset", entry)]
    if len(blades) != 39 or sum(b.endswith('/Wiper.uasset') for b in blades) != 21:
        raise ValueError("Missing physical wipers in the UFS manifest")
    descriptors = {entry for entry in entries if entry.lower().endswith(".uplugin")}
    if not descriptors:
        raise ValueError("No plugin descriptors in the staged manifest")
    forbidden = {"modelcontextprotocol", "mcpclienttoolset", "pythonscriptplugin", "aiassistant",
                 "alltoolsets", "toolsetregistry", "agentcapability", "unrealcanvasbridge"}
    rejected = set()
    root = (engine / "Engine/Plugins").resolve(strict=True)
    # Editor cook hooks can inject plugin content even when the Game receipt
    # omits its descriptor. Resolve those owners from the installed engine too.
    owners = {entry.rpartition("/")[0] for entry in descriptors}
    for folder in {e.partition("/Content/")[0] for e in entries
                   if e.startswith("Engine/Plugins/") and "/Content/" in e} - owners:
        source_dir = (engine / folder).resolve(strict=True)
        if not source_dir.is_relative_to(root):
            raise ValueError("Plugin content outside the installed engine")
        matches = list(source_dir.glob("*.uplugin"))
        if len(matches) != 1:
            raise ValueError(f"Review plugin content owner for {folder}")
        descriptors.add(f"{folder}/{matches[0].name}")
    for entry in sorted(descriptors):
        if not entry.startswith("Engine/Plugins/") or ".." in Path(entry).parts:
            raise ValueError("Review new plugin source before distribution")
        path = (engine / entry).resolve(strict=True)
        if not path.is_relative_to(root):
            raise ValueError("Plugin descriptor outside the installed engine")
        check_file(path)
        source = path.read_text(encoding="utf-8-sig")
        if path.stem.lower() in forbidden or re.search(r'"NoRedist"\s*:\s*true\b', source, re.I):
            rejected.add(path.stem)
    if rejected:
        raise ValueError("Remove development or restricted plugins before packaging: " + ", ".join(sorted(rejected)))
    print(f"Checked {len(descriptors)} plugin descriptors including content owners")
    return public.intersection(manifest_entries(archive / "Manifest_NonUFSFiles_Win64.txt"))


def public_circuit(project: Path) -> bytes:
    path = project / ".tools/brands-hatch.json"
    try:
        check_file(path)
        data = path.read_bytes()
    except FileNotFoundError as error:
        raise ValueError("Missing .tools/brands-hatch.json. See docs/Unreal-Brands.md to rebuild the public data.") from error
    if PRIVATE_TEXT.search(data) or b"\0" in data or hashlib.sha256(data).hexdigest() != CIRCUIT_SHA256:
        raise ValueError("Public circuit export differs from the reviewed data")
    return data


def collect(archive: Path, project: Path, engine: Path, revision: str) -> dict[str, Path | bytes]:
    if not re.fullmatch(r"(?:[a-fA-F0-9]{40}|[a-fA-F0-9]{64})", revision):
        raise ValueError("Supply the full packaging commit hash")
    version = json.loads((project / "tools/release.json").read_text(encoding="utf-8"))["version"]
    if not re.fullmatch(r"\d+(?:\.\d+){1,3}", version):
        raise ValueError("Invalid version in release metadata")

    if is_link(archive.lstat()):
        raise ValueError("Linked archive directories are forbidden")
    catalogue = (project / "Unreal/Source/TrackLab/VenueCatalogue.inl").read_text(encoding="utf-8-sig")
    copies = check_plugins(archive, engine, catalogue)
    allowed = PAYLOAD | copies
    files: dict[str, Path | bytes] = {}
    pending = [archive]
    while pending:
        folder = pending.pop()
        if is_link(folder.lstat()):
            raise ValueError("Linked archive directories are forbidden")
        for path in folder.iterdir():
            name = path.relative_to(archive).as_posix()
            if stat.S_ISDIR(path.lstat().st_mode):
                if not any(entry.startswith(name + "/") for entry in allowed):
                    raise ValueError("Unexpected archive directory, use a fresh UAT archive")
                pending.append(path)
                continue
            check_file(path)
            if name in OMIT:
                continue
            # UAT can also stage a loose copy of a packed RuntimeDependency.
            # Only discard dual-listed files identical to the exact public source.
            if name in copies:
                source_dir = path.parent.name
                source = project / "Assets" / ("" if source_dir == "Fonts" else source_dir) / path.name
                check_file(source)
                if path.stat().st_size != source.stat().st_size or path.read_bytes() != source.read_bytes():
                    raise ValueError("Loose runtime copy differs from its public source")
                continue
            if name not in PAYLOAD:
                raise ValueError("Unexpected archive file, use a fresh UAT archive")
            files[name] = path
    missing = PAYLOAD.difference(files)
    if missing:
        raise ValueError("Incomplete UAT archive, missing " + ", ".join(sorted(missing)))
    stock = (project / "Unreal/Source/TrackLab/StockRoutes.inl").read_text(encoding="utf-8-sig")

    files.update({
        "README.md": project / "docs/Unreal-Preview-Windows.md",
        "LICENSE": project / "LICENSE",
        "Unreal-Preview-Credits.md": project / "docs/Unreal-Preview-Credits.md",
        "brands-hatch.json": public_circuit(project),
        "british-outlines.json": picker_data(catalogue, stock),
        "BUILD.txt": f"TrackLab {version}\nWindows x64 Shipping\nRevision {revision.lower()}\n".encode(),
    })
    third_party = engine / "Engine/Source/ThirdParty"
    for name in FONTS:
        files["Licenses/" + name] = third_party / "Licenses" / name
    files["Licenses/Barlow-LICENSE.txt"] = project / "Assets/Barlow-LICENSE.txt"
    files["Licenses/Runtime.txt"] = runtime_notices(third_party)
    for name in ("Draco-LICENSE.txt", "OpenJPH-LICENSE.txt", "minizip-ng-LICENSE.txt"):
        files["Licenses/" + name] = project / "tools/unreal/licenses" / name
    for name, path in files.items():
        if isinstance(path, bytes):
            continue
        check_file(path)
        if name.endswith((".dll", ".exe")):
            with path.open("rb") as stream:
                if stream.read(2) != b"MZ":
                    raise ValueError("Invalid executable header in " + name)
        if name.endswith((".md", ".txt", ".json", ".ini")) or name == "LICENSE":
            data = path.read_bytes()
            if PRIVATE_TEXT.search(data) or b"\0" in data:
                raise ValueError("Unexpected path, log or binary data in " + name)
            if name.endswith(".ini") and data.decode("utf-8-sig").strip():
                raise ValueError("Unexpected staged configuration overrides")
            files[name] = data
    return files


def bundle(archive: Path, project: Path, engine: Path, revision: str, output: Path) -> None:
    if output.suffix.lower() != ".zip" or output.resolve().is_relative_to(archive.resolve()):
        raise ValueError("Choose a ZIP destination outside the archive")
    if output.exists():
        raise ValueError("ZIP destination already exists")
    files = collect(archive, project, engine, revision)
    markers = {"/users/", "/home/", project.resolve().as_posix().lower() + "/"}
    private = tuple(s.replace("/", sep).encode(codec)
                    for s in markers for sep in ("/", "\\") for codec in ("utf-8", "utf-16le"))
    overlap = max(map(len, private))
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        staged = Path(temp) / "preview.zip"
        with zipfile.ZipFile(staged, "x") as package:
            for name, source in sorted(files.items()):
                entry = zipfile.ZipInfo(name)  # Fixed epoch and attributes, no build-host metadata.
                entry.create_system = 3
                entry.external_attr = (stat.S_IFREG | 0o644) << 16
                entry.compress_type = zipfile.ZIP_STORED if name.endswith((".ucas", ".pak")) else zipfile.ZIP_DEFLATED
                if isinstance(source, bytes):
                    package.writestr(entry, source)
                    continue
                entry.file_size = source.stat().st_size
                tail = b""
                with source.open("rb") as stream, package.open(entry, "w") as dest:
                    while chunk := stream.read(2 ** 20):
                        if name.startswith("TrackLab"):
                            scan = tail + chunk.lower()
                            if any(marker in scan for marker in private):
                                raise ValueError("Private path detected in " + name)
                            tail = scan[-overlap:]
                        dest.write(chunk)
        with zipfile.ZipFile(staged) as package:
            if package.namelist() != sorted(files) or package.testzip() is not None:
                raise ValueError("ZIP readback failed")
        with staged.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        staged.rename(output)
    print(f"Verified {len(files)} files, {output.stat().st_size} bytes, SHA-256 {digest}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", required=True, type=Path, help="UAT Archive/Windows directory")
    parser.add_argument("--project-root", required=True, type=Path)
    parser.add_argument("--engine-root", required=True, type=Path, help="Unreal installation containing Engine")
    parser.add_argument("--revision", required=True, help="Full packaging commit hash")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        bundle(args.archive, args.project_root, args.engine_root, args.revision, args.output)
    except OSError as error:
        parser.error(f"Could not access a bundle file ({type(error).__name__})")
    except (ValueError, KeyError, zipfile.BadZipFile) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()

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
# Only distribute the reviewed public export from export_brands.cs.
CIRCUIT_SHA256 = "3f082d8c09a627af12544d7ed8197d7c08cbb278ffa7bd0e9cf46cfd559c6a22"
PRIVATE_TEXT = re.compile(rb"(?i)(?:\b[a-z]:[\\/]|\\\\[\w.-]+\\|/(?:users|home)/|privatetracks|^Log\w+: )", re.M)


def check_file(path: Path) -> None:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size == 0 or is_link(info):
        raise ValueError("Expected a non-empty regular file")


def is_link(info: os.stat_result) -> bool:
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)


def collect(archive: Path, project: Path, engine: Path, revision: str) -> dict[str, Path | bytes]:
    if not re.fullmatch(r"(?:[a-fA-F0-9]{40}|[a-fA-F0-9]{64})", revision):
        raise ValueError("Supply the full packaging commit hash")
    version = json.loads((project / "tools/release.json").read_text(encoding="utf-8"))["version"]
    if not re.fullmatch(r"\d+(?:\.\d+){1,3}", version):
        raise ValueError("Invalid version in release metadata")

    files: dict[str, Path | bytes] = {}
    pending = [archive]
    while pending:
        folder = pending.pop()
        if is_link(folder.lstat()):
            raise ValueError("Linked archive directories are forbidden")
        for path in folder.iterdir():
            name = path.relative_to(archive).as_posix()
            if stat.S_ISDIR(path.lstat().st_mode):
                if not any(entry.startswith(name + "/") for entry in PAYLOAD):
                    raise ValueError("Unexpected archive directory, use a fresh UAT archive")
                pending.append(path)
                continue
            check_file(path)
            if name in OMIT:
                continue
            if name not in PAYLOAD:
                raise ValueError("Unexpected archive file, use a fresh UAT archive")
            files[name] = path
    missing = PAYLOAD.difference(files)
    if missing:
        raise ValueError("Incomplete UAT archive, missing " + ", ".join(sorted(missing)))

    files.update({
        "README.md": project / "docs/Unreal-Preview-Windows.md",
        "LICENSE": project / "LICENSE",
        "Unreal-Preview-Credits.md": project / "docs/Unreal-Preview-Credits.md",
        "brands-hatch.json": project / ".tools/brands-hatch.json",
        "BUILD.txt": f"TrackLab {version}\nWindows x64 Shipping\nRevision {revision.lower()}\n".encode(),
    })
    for name in FONTS:
        files["Licenses/" + name] = engine / "Engine/Source/ThirdParty/Licenses" / name
    barlow = project / "Assets/Barlow-LICENSE.txt"
    if barlow.exists():
        files["Licenses/" + barlow.name] = barlow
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
            if name == "brands-hatch.json" and hashlib.sha256(data).hexdigest() != CIRCUIT_SHA256:
                raise ValueError("Public circuit export differs from the reviewed data")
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

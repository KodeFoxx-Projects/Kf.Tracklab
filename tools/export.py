"""Unified cross-platform exporter for TrackLab (Windows Desktop and macOS universal).

Works natively on both Windows and macOS, supporting both Development/Preview and
Release stamps. Stores incompressible MP4 media with ZIP_STORED and binaries with
Deflate, verifies PE FileVersion / Info.plist metadata, and runs check_archives.inspect_archive
before publishing outputs.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys
import tempfile
import zipfile

from check_archives import (
    INTRO,
    SQLITE_MANAGED,
    inspect_archive,
    read_pe_version,
    require,
    sha256,
)
from godot_mcp import ROOT, _resolve_editor, prepare
from setup_toolchain import load_toolchain


def read_manifest() -> tuple[dict, bytes]:
    script = Path(__file__).resolve().with_name("version.mjs")
    # Ensure project.godot, export_presets.cfg and BuildInfo.cs are in sync first.
    subprocess.run(["node", str(script), "check"], cwd=ROOT, check=True, stdout=subprocess.DEVNULL)
    raw = subprocess.check_output(["node", str(script), "manifest"], cwd=ROOT)
    return json.loads(raw), raw


def validate_intro() -> None:
    require(INTRO.is_file() and INTRO.stat().st_size > 8,
            f"Missing or invalid {INTRO}. Check out the actual MP4 before exporting.")
    with INTRO.open("rb") as stream:
        header = stream.read(8)
    require(header[4:] == b"ftyp",
            f"Missing or invalid {INTRO}. Check out the actual MP4 before exporting.")


def ensure_portable_templates(godot_binary: Path) -> None:
    """Wire portable _sc_ editor export templates when running from .tools/."""
    toolchain = load_toolchain()
    version = toolchain["godot"]["templateDir"]
    # For macOS Godot_mono.app/Contents/MacOS/Godot, the portable root is the
    # directory containing Godot_mono.app. For Windows, it is the exe parent.
    if sys.platform == "darwin" and "Godot_mono.app" in godot_binary.parts:
        idx = godot_binary.parts.index("Godot_mono.app")
        portable_root = Path(*godot_binary.parts[:idx])
    else:
        portable_root = godot_binary.parent

    if not (portable_root / "_sc_").is_file():
        return
    templates_dst = portable_root / "editor_data" / "export_templates" / version
    if templates_dst.exists() and any(templates_dst.iterdir()):
        return

    candidates = [
        portable_root / "templates",
        ROOT / ".tools" / "sdk" / "templates",
        ROOT / ".tools" / "templates",
    ]
    if sys.platform == "darwin":
        candidates.append(Path.home() / "Library/Application Support/Godot/export_templates" / version)
    elif sys.platform == "win32" and os.getenv("APPDATA"):
        candidates.append(Path(os.environ["APPDATA"]) / "Godot/export_templates" / version)

    source = next((d for d in candidates if d.is_dir() and any(d.iterdir())), None)
    if source is None:
        return
    templates_dst.parent.mkdir(parents=True, exist_ok=True)
    if templates_dst.exists() or templates_dst.is_symlink():
        if templates_dst.is_dir() and not templates_dst.is_symlink():
            shutil.rmtree(templates_dst)
        else:
            templates_dst.unlink()
    if sys.platform == "win32":
        shutil.copytree(source, templates_dst)
    else:
        os.symlink(os.path.relpath(source, templates_dst.parent), templates_dst)


def verify_runtime_dir(directory: Path, coreclr: str, sqlite_native: str) -> None:
    required = ("Kf.TrackLab.dll", coreclr, sqlite_native, *SQLITE_MANAGED)
    for name in required:
        item = directory / name
        require(item.is_file() and item.stat().st_size > 0, f"Missing runtime file {item}")


def dump_msbuild_issues() -> None:
    for pattern in (".tools/editor_data/mono/build_logs/*/msbuild_issues.csv",
                    ".tools/sdk/editor_data/mono/build_logs/*/msbuild_issues.csv",
                    ".tools/sdk/godot-win64/editor_data/mono/build_logs/*/msbuild_issues.csv"):
        for csv_path in ROOT.glob(pattern):
            if csv_path.is_file() and csv_path.stat().st_size > 0:
                lines = csv_path.read_text(encoding="utf-8", errors="replace").splitlines()
                print(f"--- {csv_path.relative_to(ROOT)} (last 30 lines) ---", file=sys.stderr)
                print("\n".join(lines[-30:]), file=sys.stderr)


def run_checked(cmd: list[str], cwd: Path = ROOT) -> None:
    result = subprocess.run(cmd, cwd=cwd)
    if result.returncode != 0:
        dump_msbuild_issues()
        raise RuntimeError(f"Command failed with exit {result.returncode}: {cmd[0]}")


def preview_doc_paths(manifest: dict, channel: str) -> list[tuple[Path, str]]:
    """Bundle logging.md and Release-<series>.md on preview builds when present."""
    if channel != "preview":
        return []
    series = manifest["buildId"].split("-")[0]
    docs: list[tuple[Path, str]] = []
    for rel in ("logging.md", f"docs/Release-{series}.md"):
        src = ROOT / rel
        if src.is_file():
            docs.append((src, rel))
    return docs


def copy_licenses(dest_dir: Path) -> None:
    dest_dir.mkdir(parents=True, exist_ok=True)
    shutil.copy2(ROOT / "LICENSE", dest_dir / "TrackLab-LICENSE.txt")
    for path in sorted((ROOT / "Assets").glob("*-LICENSE.txt")):
        shutil.copy2(path, dest_dir / path.name)


def export_macos(godot: Path, stage: Path, manifest: dict, manifest_raw: bytes, channel: str) -> tuple[Path, Path]:
    require(sys.platform == "darwin", "macOS universal exports must run on macOS (requires lipo and codesign)")
    mac_dir = stage / "macOS"
    app = mac_dir / "TrackLab.app"
    copy_licenses(mac_dir / "Licenses")
    shutil.copy2(ROOT / "docs" / "mac-gamepad.md", mac_dir / "Xbox-controller.txt")
    for src, rel in preview_doc_paths(manifest, channel):
        dst = mac_dir / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)

    run_checked([str(godot), "--headless", "--path", str(ROOT), "--export-release", "macOS", str(app)])

    info = plistlib.loads((app / "Contents" / "Info.plist").read_bytes())
    require(info.get("TrackLabBuildID") == manifest["buildId"],
            "macOS build ID does not match the release stamp")
    binary_name = info.get("CFBundleExecutable")
    require(binary_name == "Kf.TrackLab", f"Unexpected CFBundleExecutable: {binary_name!r}")
    run_checked(["lipo", str(app / "Contents" / "MacOS" / binary_name), "-verify_arch", "arm64", "x86_64"])
    for arch in ("arm64", "x86_64"):
        data = app / "Contents" / "Resources" / f"data_Kf.TrackLab_macos_{arch}"
        verify_runtime_dir(data, "libcoreclr.dylib", "libe_sqlite3.dylib")
        run_checked(["lipo", str(data / "libe_sqlite3.dylib"), "-verify_arch", arch])
    run_checked(["codesign", "--verify", "--deep", "--strict", str(app)])

    (mac_dir / "manifest.json").write_bytes(manifest_raw)
    zip_path = stage / "TrackLab-macOS.zip"
    # Archive TrackLab.app and text/licenses via ditto to preserve Mach-O
    # permissions and code signatures, then append incompressible MP4 as ZIP_STORED.
    run_checked(["ditto", "-c", "-k", "--norsrc", str(mac_dir), str(zip_path)])
    with zipfile.ZipFile(zip_path, "a") as bundle:
        bundle.write(INTRO, "TrackLab-Intro.mp4", compress_type=zipfile.ZIP_STORED)

    inspect_archive(zip_path, "macOS", manifest)
    versioned = stage / f"TrackLab-{manifest['buildId']}-macOS.zip"
    shutil.copy2(zip_path, versioned)
    return app, versioned


def export_windows(godot: Path, stage: Path, manifest: dict, manifest_raw: bytes, channel: str) -> Path:
    win_dir = stage / "TrackLab"
    win_dir.mkdir(parents=True, exist_ok=True)
    exe_path = win_dir / "TrackLab.exe"
    run_checked([str(godot), "--headless", "--path", str(ROOT),
                 "--export-release", "Windows Desktop", str(exe_path)])

    require(exe_path.is_file() and exe_path.stat().st_size > 0, "Missing exported TrackLab.exe")
    pck_path = win_dir / "TrackLab.pck"
    require(pck_path.is_file() and pck_path.stat().st_size > 0, "Missing exported TrackLab.pck")

    runtime_dir = win_dir / "data_Kf.TrackLab_windows_x86_64"
    verify_runtime_dir(runtime_dir, "coreclr.dll", "e_sqlite3.dll")

    pe_versions = read_pe_version(exe_path.read_bytes())
    require(pe_versions is not None, "Missing PE version resource in exported TrackLab.exe")
    expected_fv = manifest["windows"]["fileVersion"]
    expected_pv = manifest["windows"]["productVersion"]
    require(pe_versions[0] == expected_fv,
            f"Exported TrackLab.exe FileVersion {pe_versions[0]} != manifest {expected_fv}")
    require(pe_versions[1] == expected_pv,
            f"Exported TrackLab.exe ProductVersion {pe_versions[1]} != manifest {expected_pv}")

    copy_licenses(win_dir / "Licenses")
    shutil.copy2(ROOT / "tools" / "TrackLab Forward Plus.cmd", win_dir / "TrackLab Forward Plus.cmd")
    (win_dir / "manifest.json").write_bytes(manifest_raw)
    for src, rel in preview_doc_paths(manifest, channel):
        dst = win_dir / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)

    zip_path = stage / "TrackLab-Windows.zip"
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as bundle:
        for item in sorted(win_dir.rglob("*")):
            if item.is_dir():
                continue
            arcname = "TrackLab/" + item.relative_to(win_dir).as_posix()
            compress = zipfile.ZIP_STORED if item.suffix.casefold() == ".mp4" else zipfile.ZIP_DEFLATED
            bundle.write(item, arcname, compress_type=compress)
        bundle.write(INTRO, "TrackLab/TrackLab-Intro.mp4", compress_type=zipfile.ZIP_STORED)

    inspect_archive(zip_path, "Windows", manifest)
    versioned = stage / f"TrackLab-{manifest['buildId']}-Windows.zip"
    shutil.copy2(zip_path, versioned)
    return versioned


def main(argv: list[str] | None = None) -> int:
    default_target = "all" if sys.platform == "darwin" else "windows"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target", choices=("windows", "macos", "all"), default=default_target,
                        help=f"export target (default: {default_target})")
    parser.add_argument("--channel", choices=("preview", "release"),
                        help="optional channel guard (preview requires Development stamp; release requires Release stamp)")
    parser.add_argument("--output", type=Path,
                        default=Path(os.environ.get("TRACKLAB_BUILD_DIR") or (ROOT / "Builds")),
                        help="output directory (default: TRACKLAB_BUILD_DIR or Builds/)")
    parser.add_argument("--skip-build", action="store_true", help="skip dotnet build before export")
    parser.add_argument("--skip-import", action="store_true", help="skip headless Godot --import before export")
    parser.add_argument("--write-sums", action="store_true",
                        help="write TrackLab-<buildId>-SHA256SUMS.txt when exporting both platforms")
    args = parser.parse_args(argv)

    prepare()
    manifest, manifest_raw = read_manifest()
    build_id = manifest["buildId"]
    detected_channel = "release" if manifest["version"].startswith("Release ") else "preview"
    if args.channel and args.channel != detected_channel:
        raise ValueError(f"Requested --channel {args.channel}, but project is stamped for {detected_channel} ({manifest['version']})")
    channel = args.channel or detected_channel

    validate_intro()
    godot, _ = _resolve_editor()
    ensure_portable_templates(godot)

    out_dir = args.output.resolve()
    out_dir.mkdir(parents=True, exist_ok=True)
    print(f"Exporting TrackLab {build_id} ({channel}) for {args.target}", flush=True)

    if not args.skip_build:
        run_checked(["dotnet", "build", "Kf.TrackLab.csproj", "--nologo"])
    if not args.skip_import:
        run_checked([str(godot), "--headless", "--path", str(ROOT), "--import"])

    with tempfile.TemporaryDirectory(dir=out_dir, prefix=".export.") as tmp:
        stage = Path(tmp)
        mac_app: Path | None = None
        mac_zip: Path | None = None
        win_zip: Path | None = None

        if args.target in ("macos", "all"):
            mac_app, mac_zip = export_macos(godot, stage, manifest, manifest_raw, channel)
        if args.target in ("windows", "all"):
            win_zip = export_windows(godot, stage, manifest, manifest_raw, channel)

        # Ensure the committed stamp did not change mid-export before publishing.
        _, current_raw = read_manifest()
        require(current_raw == manifest_raw, "Version manifest changed during export")

        published: list[Path] = []
        if mac_app is not None and mac_zip is not None:
            existing_app = out_dir / "TrackLab.app"
            if existing_app.exists():
                prev_info = plistlib.loads((existing_app / "Contents" / "Info.plist").read_bytes())
                require(prev_info.get("CFBundleIdentifier") == "com.kf.tracklab",
                        "Another app occupies Builds/TrackLab.app")
                shutil.move(str(existing_app), str(stage / "previous.app"))
            shutil.move(str(mac_app), str(existing_app))
            dst_versioned = out_dir / mac_zip.name
            dst_latest = out_dir / "TrackLab-macOS.zip"
            shutil.move(str(mac_zip), str(dst_versioned))
            shutil.move(str(stage / "TrackLab-macOS.zip"), str(dst_latest))
            published.append(dst_versioned)
            print(f"Created {dst_versioned} ({sha256(dst_versioned)})", flush=True)

        if win_zip is not None:
            dst_versioned = out_dir / win_zip.name
            dst_latest = out_dir / "TrackLab-Windows.zip"
            shutil.move(str(win_zip), str(dst_versioned))
            shutil.move(str(stage / "TrackLab-Windows.zip"), str(dst_latest))
            published.append(dst_versioned)
            print(f"Created {dst_versioned} ({sha256(dst_versioned)})", flush=True)

        if args.write_sums and len(published) == 2:
            sums_path = out_dir / f"TrackLab-{build_id}-SHA256SUMS.txt"
            lines = [f"{sha256(p)}  {p.name}" for p in published]
            sums_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
            print(f"Created {sums_path}", flush=True)

    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, RuntimeError, OSError) as exc:
        sys.exit(str(exc))

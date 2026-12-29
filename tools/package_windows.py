"""Wrap an existing, clean Windows preview export without rebuilding it."""
import argparse
import json
from pathlib import Path
import subprocess
import zipfile

from check_archives import inspect_archive, require, sha256

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = "data_Kf.TrackLab_windows_x86_64"


def package(source, output):
    executable = source / "TrackLab.exe"
    stamp = subprocess.check_output(["node", "tools/version.mjs", "manifest"], cwd=ROOT)
    manifest = json.loads(stamp)
    require(manifest["version"].startswith("Development "), "Use the release pipeline for stable builds")
    version = subprocess.check_output([
        "powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
        "(Get-Item -LiteralPath 'TrackLab.exe').VersionInfo.FileVersion"
    ], cwd=source, text=True).strip()
    require(version == manifest["windows"]["fileVersion"], "Export and checkout versions differ")
    name = "TrackLab-" + manifest["buildId"] + "-Windows"
    files = [executable, source / "TrackLab.pck"]
    for path in sorted((source / RUNTIME).iterdir()):
        require(path.is_file() and not path.is_symlink() and
                (path.suffix == ".dll" or path.name in {
                    "Kf.TrackLab.deps.json", "Kf.TrackLab.runtimeconfig.json", "createdump.exe"}),
                "Unexpected file in .NET export. Use a clean export directory.")
        files.append(path)
    output.mkdir(parents=True, exist_ok=False)
    archive = output / (name + ".zip")
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED, compresslevel=1) as bundle:
        for path in files:
            bundle.write(path, "TrackLab/" + path.relative_to(source).as_posix())
        bundle.writestr("TrackLab/manifest.json", stamp)
        bundle.write(ROOT / "docs/media/TrackLab-Intro.mp4", "TrackLab/TrackLab-Intro.mp4")
        bundle.write(ROOT / "tools/TrackLab Forward Plus.cmd", "TrackLab/TrackLab Forward Plus.cmd")
        for doc in ("logging.md", "docs/Release-" + manifest["buildId"].split("-")[0] + ".md"):
            bundle.write(ROOT / doc, "TrackLab/" + doc)
        bundle.write(ROOT / "LICENSE", "TrackLab/Licenses/TrackLab-LICENSE.txt")
        for path in sorted((ROOT / "Assets").glob("*-LICENSE.txt")):
            bundle.write(path, "TrackLab/Licenses/" + path.name)

    inspect_archive(archive, "Windows", manifest)
    digest = sha256(archive)
    (output / "Windows.sha256").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
    with zipfile.ZipFile(archive) as bundle:
        bundle.extractall(output / name)
    player = output / name / "TrackLab"
    for path in files:
        require(sha256(path) == sha256(player / path.relative_to(source)), "Extracted bytes changed")
    print(f"{len(files)} exported files matched, ZIP SHA-256 {digest}")
    print(player / executable.name)


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("export", type=Path, help="Folder containing the tested TrackLab.exe")
    args.add_argument("destination", type=Path, help="New folder for the ZIP and extracted copy")
    parsed = args.parse_args()
    package(parsed.export.resolve(), parsed.destination.resolve())

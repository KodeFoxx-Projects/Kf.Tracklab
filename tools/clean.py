"""Inspect and safely prune stale local scratch directories in .tools/ and Builds/.

Dry-run by default. Pass --apply to delete only clearly disposable scratch artifacts
while preserving pinned SDKs, Godot editors, extracted templates, and active Builds/TrackLab.app.
"""
import argparse
from pathlib import Path
import shutil
import sys

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / ".tools"
BUILDS = ROOT / "Builds"

# Entries inside .tools/ that represent reusable local toolchains / caches and must be kept.
KEEP_TOOLS = {
    "dotnet",
    "home",
    "sdk",
    "templates",
    "editor_data",
    "Godot_mono.app",
    "Godot_v4.8-stable_mono_win64",
    "swift-cache",
    "_sc_",
}

# Entries inside Builds/ that represent active local outputs or logs to preserve unless --all-builds.
KEEP_BUILDS = {
    "TrackLab.app",
    "TrackLab.exe",
    "TrackLab.pck",
    "Logs",
    "benchmarks",
}


def entry_size(path: Path) -> int:
    if path.is_symlink() or path.is_file():
        try:
            return path.stat().st_size
        except OSError:
            return 0
    total = 0
    for child in path.rglob("*"):
        if not child.is_symlink() and child.is_file():
            try:
                total += child.stat().st_size
            except OSError:
                pass
    return total


def fmt_bytes(size: int) -> str:
    for unit in ("B", "KiB", "MiB", "GiB"):
        if size < 1024 or unit == "GiB":
            return f"{size:.1f} {unit}" if unit != "B" else f"{size} B"
        size /= 1024
    return f"{size:.1f} GiB"


def collect_candidates(include_builds: bool, include_tpz: bool):
    candidates = []
    if TOOLS.is_dir():
        has_extracted_templates = (TOOLS / "templates").is_dir() or (TOOLS / "sdk" / "templates").is_dir()
        for item in sorted(TOOLS.iterdir()):
            if item.name in KEEP_TOOLS:
                continue
            if item.name.endswith(".tpz") and not (include_tpz and has_extracted_templates):
                continue
            candidates.append(item)
    if include_builds and BUILDS.is_dir():
        for item in sorted(BUILDS.iterdir()):
            if item.name in KEEP_BUILDS:
                continue
            candidates.append(item)
    return candidates


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--apply", action="store_true", help="delete listed items (default is dry-run)")
    parser.add_argument("--builds", action="store_true",
                        help="also include historical archives/folders in Builds/ (keeps TrackLab.app, Logs, benchmarks)")
    parser.add_argument("--tpz", action="store_true",
                        help="also remove redundant .tools/*.tpz when extracted templates already exist")
    args = parser.parse_args()

    items = collect_candidates(args.builds, args.tpz)
    if not items:
        print("Nothing to clean.")
        return 0

    total = 0
    for item in items:
        size = entry_size(item)
        total += size
        rel = item.relative_to(ROOT).as_posix()
        print(f"{'DELETE' if args.apply else 'WOULD DELETE'}  {fmt_bytes(size):>10}  {rel}")
        if args.apply:
            if item.is_dir() and not item.is_symlink():
                shutil.rmtree(item)
            else:
                item.unlink(missing_ok=True)

    verb = "Reclaimed" if args.apply else "Reclaimable"
    print(f"\n{verb}: {fmt_bytes(total)} across {len(items)} item(s).")
    if not args.apply:
        print("Re-run with --apply (and optionally --builds --tpz) to delete.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

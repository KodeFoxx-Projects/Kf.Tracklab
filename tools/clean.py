"""Preview abandoned capture scratch at least 24 hours old. Pass --apply to remove it."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import sys
import time

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / ".tools"
BUILDS = ROOT / "Builds"

# Names produced by capture-intro.ps1, capture-intro.sh and export.py.
CAPTURE = re.compile(r"capture-[0-9a-f]{32}|(?:intro|broadcast|incident)\.[A-Za-z0-9]{6}")
CAPTURE_FILE = re.compile(r"frame[0-9]+\.png|frame\.wav|encode|movie\.mp4|loop\.gif")
EXPORT = re.compile(r"\.export\.[a-z0-9_]{8}")


def ordinary(path: Path, *, directory: bool, before: float | None = None) -> bool:
    """Reject links, Windows junctions and other reparse points without following them."""
    try:
        info = path.lstat()
    except OSError:
        return False
    expected = stat.S_ISDIR if directory else stat.S_ISREG
    return (expected(info.st_mode)
            and not getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
            and (before is None or info.st_mtime < before))


def safe_root(path: Path) -> bool:
    return ordinary(path, directory=True) and not os.path.lexists(path / ".git")


def redundant_templates(archive: Path, spec: dict) -> bool:
    for base in (TOOLS, TOOLS / "sdk"):
        folder = base / "templates"
        if not safe_root(base) or not safe_root(folder):
            continue
        if all(ordinary(folder / name, directory=False) and (folder / name).stat().st_size
               for name in spec["requiredFiles"]):
            digest = hashlib.sha256()
            with archive.open("rb") as source:
                for block in iter(lambda: source.read(1024 * 1024), b""):
                    digest.update(block)
            return digest.hexdigest() == spec["sha256"]
    return False


def fmt_bytes(size: int) -> str:
    for unit in ("B", "KiB", "MiB", "GiB"):
        if size < 1024 or unit == "GiB":
            return f"{size:.1f} {unit}" if unit != "B" else f"{size} B"
        size /= 1024
    return f"{size:.1f} GiB"


def collect_candidates(include_builds: bool, include_tpz: bool):
    cutoff = time.time() - 24 * 60 * 60
    if safe_root(TOOLS):
        for item in sorted(TOOLS.iterdir()):
            if not CAPTURE.fullmatch(item.name) or not ordinary(item, directory=True, before=cutoff):
                continue
            files = list(item.iterdir())
            if (all(CAPTURE_FILE.fullmatch(f.name) and ordinary(f, directory=False, before=cutoff)
                    for f in files)
                    and (not files or item.name.startswith("capture-") or item / "encode" in files)):
                yield item, files
        if include_tpz:
            spec = json.loads((ROOT / "tools/toolchain.json").read_text(encoding="utf-8"))["godot"]["templates"]
            archive = TOOLS / spec["filename"]
            if (archive.parent == TOOLS and archive.suffix == ".tpz"
                    and ordinary(archive, directory=False, before=cutoff)
                    and redundant_templates(archive, spec)):
                yield archive, None
    if include_builds and safe_root(BUILDS):
        for item in sorted(BUILDS.iterdir()):
            # Interrupted exports may contain the only copy of the previous app.
            if (EXPORT.fullmatch(item.name) and ordinary(item, directory=True, before=cutoff)
                    and not any(item.iterdir())):
                yield item, []


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--apply", action="store_true", help="delete listed items (default is dry-run)")
    parser.add_argument("--builds", action="store_true",
                        help="also remove empty stale Builds/.export.* staging directories")
    parser.add_argument("--tpz", action="store_true",
                        help="also remove the pinned .tools template archive after checking its digest and extracted files")
    args = parser.parse_args()

    total = 0
    count = 0
    for item, files in collect_candidates(args.builds, args.tpz):
        size = item.lstat().st_size if files is None else sum(path.lstat().st_size for path in files)
        total += size
        count += 1
        rel = item.relative_to(ROOT).as_posix()
        print(f"{'DELETE' if args.apply else 'WOULD DELETE'}  {fmt_bytes(size):>10}  {rel}")
        if args.apply:
            # Never recursively delete a tree. Unexpected new files prevent rmdir.
            if not safe_root(item.parent) or not ordinary(item, directory=files is not None):
                sys.exit("Cleanup target changed. Run the preview again.")
            if files is None:
                item.unlink()
            else:
                for path in files:
                    path.unlink()
                item.rmdir()

    if not count:
        print("Nothing to clean.")
        return 0
    verb = "Reclaimed" if args.apply else "Reclaimable"
    print(f"\n{verb}: {fmt_bytes(total)} across {count} item(s).")
    if not args.apply:
        print("Re-run the same command with --apply to delete.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

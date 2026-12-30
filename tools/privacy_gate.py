"""Privacy and size gate for cross-PC QA artifacts synced via tools/qa_sync.py.

Blocks local paths, emails, UUIDs, PCI/adapter/machine IDs, PrivateTracks names,
raw logs/databases/replays, and oversized files before anything can be staged.
Violation messages are strictly redacted so the gate itself never echoes leaks.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
from pathlib import Path
import re
import sys

DEFAULT_MAX_BYTES = 2 * 1024 * 1024  # 2 MiB

FORBIDDEN_EXTENSIONS = (
    ".jsonl",
    ".log",
    ".sqlite3",
    ".sqlite3-shm",
    ".sqlite3-wal",
    ".tlclip",
    ".tracklab",
    ".tracklab.bak",
    ".json.bak",
)

FORBIDDEN_FILENAMES = {
    "preferences.cfg",
    "controller.cfg",
}

FORBIDDEN_DIR_PARTS = {
    "privatetracks",
    "mapreferences",
    "runs",
    "revisions",
    "replays",
    "logs",
}

BINARY_EXTENSIONS = {
    ".png",
    ".jpg",
    ".jpeg",
    ".webp",
    ".gif",
    ".mp4",
    ".mov",
    ".wav",
    ".ogg",
    ".zip",
}

TEXT_RULES: tuple[tuple[str, re.Pattern], ...] = (
    ("windows_drive_path", re.compile(r"(?<![A-Za-z0-9_])[A-Za-z]:\\")),
    ("windows_slash_path", re.compile(
        r"(?<![A-Za-z0-9_])[A-Za-z]:/(?:Users|Windows|Program Files|ProgramData|AppData|Temp|Projects|codex|home|tmp)\b",
        re.I,
    )),
    ("unc_path", re.compile(r"\\\\[A-Za-z0-9._-]+\\")),
    ("unix_home_path", re.compile(r"(?<![A-Za-z0-9_.-])(?:/Users/|/home/)[A-Za-z0-9._-]+")),
    ("email_address", re.compile(r"(?<![A-Za-z0-9._%+-])[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")),
    ("uuid", re.compile(r"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")),
    ("pci_adapter_id", re.compile(r"(?:^|[^A-Za-z0-9])(?:ven_|dev_|subsys_)[A-Za-z0-9]*", re.I)),
    ("device_identifier", re.compile(r"\b(?:deviceid|adapterid|sid)\b", re.I)),
    ("private_tracks", re.compile(r"privatetracks", re.I)),
)

# High-confidence subset scanned against printable ASCII strings inside binary media files.
BINARY_TEXT_RULES: tuple[tuple[str, re.Pattern], ...] = (
    ("windows_drive_path", re.compile(r"(?<![A-Za-z0-9_])[A-Za-z]:\\(?:Users|Windows|Program Files|AppData|Temp|Projects|codex)\b", re.I)),
    ("unix_home_path", re.compile(r"(?<![A-Za-z0-9_.-])(?:/Users/|/home/)[A-Za-z0-9._-]+")),
    ("email_address", re.compile(r"(?<![A-Za-z0-9._%+-])[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")),
    ("uuid", re.compile(r"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")),
    ("pci_adapter_id", re.compile(r"\b(?:ven_[0-9a-f]{4}|dev_[0-9a-f]{4}|subsys_[0-9a-f]{4,8})\b", re.I)),
    ("device_identifier", re.compile(r"\b(?:deviceid|adapterid)\b", re.I)),
    ("private_tracks", re.compile(r"privatetracks", re.I)),
)

ASCII_RUN = re.compile(rb"[\x20-\x7e]{6,}")


@dataclass(frozen=True)
class Violation:
    path: str
    rule: str
    detail: str

    def to_dict(self) -> dict:
        return {"path": self.path, "rule": self.rule, "detail": self.detail}


def _safe_label(path: Path, base: Path | None = None) -> str:
    label = path.name or "<input>"
    try:
        if base is not None:
            label = path.resolve().relative_to(base.resolve()).as_posix()
    except ValueError:
        pass
    return "<redacted-file>" if scan_text(label) else label


def scan_text(text: str, label: str = "<text>", *, binary_mode: bool = False) -> list[Violation]:
    rules = BINARY_TEXT_RULES if binary_mode else TEXT_RULES
    violations: list[Violation] = []
    seen_rules: set[str] = set()
    for rule_name, pattern in rules:
        if rule_name in seen_rules:
            continue
        if pattern.search(text):
            seen_rules.add(rule_name)
            violations.append(Violation(label, rule_name, f"Blocked by privacy rule '{rule_name}'"))
    return violations


def scan_payload(payload: object, label: str = "<json>") -> list[Violation]:
    """Recursively scan parsed JSON objects/arrays/strings (keys and values)."""
    violations: list[Violation] = []
    seen: set[tuple[str, str]] = set()

    def walk(node: object, pointer: str) -> None:
        if isinstance(node, str):
            for v in scan_text(node, pointer):
                key = (v.path, v.rule)
                if key not in seen:
                    seen.add(key)
                    violations.append(v)
        elif isinstance(node, dict):
            for k, val in node.items():
                key_str = str(k)
                key_violations = scan_text(key_str, f"{pointer}.<key>")
                for v in key_violations:
                    dedup = (v.path, v.rule)
                    if dedup not in seen:
                        seen.add(dedup)
                        violations.append(v)
                safe_key = "<key>" if key_violations else key_str
                walk(val, f"{pointer}.{safe_key}" if pointer else safe_key)
        elif isinstance(node, (list, tuple)):
            for idx, item in enumerate(node):
                walk(item, f"{pointer}[{idx}]")

    walk(payload, label)
    return violations


def check_source_path(path: Path) -> list[Violation]:
    """Check the input before following links or shortening the display name."""
    if path.is_symlink() or (hasattr(path, "is_junction") and path.is_junction()):
        return [Violation("<redacted-link>", "symlink_disallowed", "Symbolic links are not allowed")]
    parents = path.absolute().parent.parts + path.resolve().parent.parts
    if any(part.casefold() in FORBIDDEN_DIR_PARTS for part in parents):
        return [Violation("<redacted-dir>", "forbidden_directory", "Blocked private directory component")]
    return []


def check_path_metadata(path: Path, base: Path | None = None) -> list[Violation]:
    violations: list[Violation] = []
    name_lower = path.name.casefold()

    if blocked := check_source_path(path):
        return blocked
    if "privatetracks" in name_lower:
        violations.append(Violation("<redacted-file>", "private_tracks",
                                    "Blocked PrivateTracks filename"))
    if name_lower in FORBIDDEN_FILENAMES:
        violations.append(Violation("<redacted-file>", "forbidden_filename",
                                    "Blocked private configuration file"))
    for ext in FORBIDDEN_EXTENSIONS:
        if name_lower.endswith(ext):
            violations.append(Violation("<redacted-file>", "forbidden_extension",
                                        f"Blocked raw/private file extension '{ext}'"))
            break
    return violations


def scan_file(path: Path, *, max_bytes: int = DEFAULT_MAX_BYTES, base: Path | None = None) -> list[Violation]:
    violations = check_path_metadata(path, base=base)
    if violations:
        return violations
    safe_label = _safe_label(path, base)
    if not path.is_file():
        violations.append(Violation(safe_label, "not_a_file", "Target is not a regular file"))
        return violations

    size = path.stat().st_size
    if size > max_bytes:
        violations.append(Violation(safe_label, "file_too_large",
                                    f"File size {size} bytes exceeds limit of {max_bytes} bytes"))
        return violations

    raw = path.read_bytes()
    ext = path.suffix.casefold()
    is_binary = ext in BINARY_EXTENSIONS or b"\x00" in raw[:8192]

    if is_binary:
        strings = "\n".join(m.group(0).decode("ascii", errors="ignore") for m in ASCII_RUN.finditer(raw))
        if strings:
            violations.extend(scan_text(strings, safe_label, binary_mode=True))
    else:
        text = raw.decode("utf-8", errors="replace")
        if ext == ".json":
            try:
                parsed = json.loads(text)
            except ValueError:
                violations.extend(scan_text(text, safe_label))
            else:
                violations.extend(scan_payload(parsed, safe_label))
        else:
            violations.extend(scan_text(text, safe_label))
    return violations


def scan_paths(paths: list[Path], *, max_bytes: int = DEFAULT_MAX_BYTES) -> list[Violation]:
    violations: list[Violation] = []
    for target in paths:
        if blocked := check_source_path(target):
            violations.extend(blocked)
            continue
        if not target.exists():
            violations.append(Violation("<redacted-file>", "missing_path", "Path does not exist"))
            continue
        if target.is_dir():
            for child in sorted(target.rglob("*")):
                if child.is_dir():
                    violations.extend(check_source_path(child))
                    continue
                violations.extend(scan_file(child, max_bytes=max_bytes, base=target))
        else:
            violations.extend(scan_file(target, max_bytes=max_bytes, base=target.parent))
    return violations


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("paths", nargs="+", type=Path, help="files or directories to scan")
    parser.add_argument("--max-bytes", type=int, default=DEFAULT_MAX_BYTES,
                        help=f"maximum allowed file size in bytes (default: {DEFAULT_MAX_BYTES})")
    parser.add_argument("--json", action="store_true", dest="as_json",
                        help="emit JSON output")
    args = parser.parse_args(argv)
    if args.max_bytes <= 0:
        parser.error("--max-bytes must be positive")

    violations = scan_paths(args.paths, max_bytes=args.max_bytes)
    if args.as_json:
        print(json.dumps({"ok": not violations, "violations": [v.to_dict() for v in violations]}, indent=2))
    elif violations:
        for v in violations:
            print(f"BLOCKED [{v.rule}] {v.path}: {v.detail}", file=sys.stderr)
    else:
        print(f"Privacy gate passed ({len(args.paths)} target(s) clean).")
    return 1 if violations else 0


if __name__ == "__main__":
    sys.exit(main())

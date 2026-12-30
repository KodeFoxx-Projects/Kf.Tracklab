"""Cross-PC QA artifact sync on an append-only orphan branch (default: qa/<series>).

Uses a temporary git worktree so the active checkout, index and working branch
are never touched. Every staged artifact passes tools/privacy_gate.py first.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from privacy_gate import DEFAULT_MAX_BYTES, scan_paths, scan_payload

ROOT = Path(__file__).resolve().parents[1]


def project_series() -> str:
    project = (ROOT / "project.godot").read_text(encoding="utf-8")
    match = re.search(r'^config/build_id="(\d+\.\d+)-\d{8}\.\d{6}"$', project, re.M)
    if not match:
        raise ValueError("Missing config/build_id in project.godot")
    return match.group(1)


def default_platform() -> str:
    if sys.platform == "darwin":
        return "macos"
    if sys.platform == "win32":
        return "windows"
    return "linux"


def utc_stamp() -> str:
    return datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")


def sanitize_token(value: str, fallback: str = "default") -> str:
    cleaned = re.sub(r"[^A-Za-z0-9._-]+", "-", value.strip()).strip("-._")
    return cleaned[:48] or fallback


def git(*args: str, cwd: Path = ROOT, check: bool = True) -> subprocess.CompletedProcess:
    return subprocess.run(
        ["git", *args],
        cwd=cwd,
        check=check,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )


def resolve_sha(sha: str | None) -> str:
    ref = sha or "HEAD"
    proc = git("rev-parse", "--verify", f"{ref}^{{commit}}", check=False)
    if proc.returncode == 0:
        return proc.stdout.strip().lower()
    if sha and re.fullmatch(r"[0-9a-fA-F]{7,40}", sha):
        return sha.lower()
    raise ValueError(f"Could not resolve commit SHA: {ref}")


def ref_exists(ref: str) -> bool:
    return git("show-ref", "--verify", "--quiet", ref, check=False).returncode == 0


def fetch_qa_branch(branch: str, *, allow_fetch: bool) -> str | None:
    if allow_fetch:
        git("fetch", "origin", branch, check=False)
    if ref_exists(f"refs/remotes/origin/{branch}"):
        return f"refs/remotes/origin/{branch}"
    if ref_exists(f"refs/heads/{branch}"):
        return f"refs/heads/{branch}"
    return None


def enforce_privacy_payload(payload: object, label: str) -> None:
    violations = scan_payload(payload, label)
    if violations:
        summary = "; ".join(f"{v.rule} ({v.path})" for v in violations)
        raise ValueError(f"Privacy gate blocked payload: {summary}")


def enforce_privacy_files(paths: list[Path], max_bytes: int = DEFAULT_MAX_BYTES) -> None:
    violations = scan_paths(paths, max_bytes=max_bytes)
    if violations:
        summary = "; ".join(f"{v.rule} ({v.path})" for v in violations)
        raise ValueError(f"Privacy gate blocked staged file(s): {summary}")


def commit_to_qa_branch(
    branch: str,
    staged_files: dict[str, bytes],
    message: str,
    *,
    dry_run: bool,
    no_push: bool,
    max_bytes: int = DEFAULT_MAX_BYTES,
) -> dict:
    """Write files to an append-only orphan branch via a temporary git worktree."""
    with tempfile.TemporaryDirectory(prefix="tracklab-qa-stage-") as stage_tmp:
        stage_root = Path(stage_tmp)
        written: list[Path] = []
        for rel, content in staged_files.items():
            rel_path = Path(rel)
            if rel_path.is_absolute() or ".." in rel_path.parts:
                raise ValueError(f"Unsafe target path on QA branch: {rel}")
            target = stage_root / rel_path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
            written.append(target)
        enforce_privacy_files(written, max_bytes=max_bytes)

        if dry_run:
            return {
                "dryRun": True,
                "branch": branch,
                "pushed": False,
                "files": sorted(staged_files.keys()),
                "message": message,
            }

        for attempt in range(1, 4):
            base_ref = fetch_qa_branch(branch, allow_fetch=not no_push)
            with tempfile.TemporaryDirectory(prefix="tracklab-qa-wt-") as wt_tmp:
                wt = Path(wt_tmp)
                if base_ref:
                    git("worktree", "add", "--detach", str(wt), base_ref)
                else:
                    git("worktree", "add", "--detach", str(wt), "HEAD")
                try:
                    if not base_ref:
                        git("checkout", "--orphan", f"tmp-orphan-{utc_stamp()}", cwd=wt)
                        git("rm", "-rf", "--quiet", "--ignore-unmatch", ".", cwd=wt)
                        for leftover in list(wt.iterdir()):
                            if leftover.name == ".git":
                                continue
                            if leftover.is_dir():
                                shutil.rmtree(leftover)
                            else:
                                leftover.unlink()

                    for rel, content in staged_files.items():
                        dest = wt / rel
                        if dest.exists():
                            raise ValueError(f"Append-only violation: {rel} already exists on {branch}")
                        dest.parent.mkdir(parents=True, exist_ok=True)
                        dest.write_bytes(content)
                        git("add", "--", rel, cwd=wt)

                    git("commit", "-m", message, cwd=wt)
                    new_sha = git("rev-parse", "HEAD", cwd=wt).stdout.strip()
                    git("update-ref", f"refs/heads/{branch}", new_sha)

                    if no_push:
                        return {
                            "dryRun": False,
                            "branch": branch,
                            "commit": new_sha,
                            "pushed": False,
                            "files": sorted(staged_files.keys()),
                            "message": message,
                        }

                    push = git("push", "origin", f"{new_sha}:refs/heads/{branch}", check=False)
                    if push.returncode == 0:
                        return {
                            "dryRun": False,
                            "branch": branch,
                            "commit": new_sha,
                            "pushed": True,
                            "files": sorted(staged_files.keys()),
                            "message": message,
                        }
                    if attempt == 3:
                        raise RuntimeError(f"Failed to push {branch} after 3 attempts: {push.stderr.strip()}")
                finally:
                    git("worktree", "remove", "--force", str(wt), check=False)
    raise RuntimeError("Unexpected sync exit")


def parse_verify_input(path: Path) -> list[dict]:
    raw = sys.stdin.read() if str(path) == "-" else path.read_text(encoding="utf-8")
    stripped = raw.strip()
    if not stripped:
        raise ValueError("Empty verification input")
    try:
        parsed = json.loads(stripped)
        if isinstance(parsed, list):
            return parsed
        if isinstance(parsed, dict) and isinstance(parsed.get("checks"), list):
            return parsed["checks"]
        if isinstance(parsed, dict):
            return [parsed]
    except ValueError:
        pass
    rows = []
    for line in stripped.splitlines():
        line = line.strip()
        if not line:
            continue
        item = json.loads(line)
        if not isinstance(item, dict):
            raise ValueError("Expected JSON objects in verification stream")
        rows.append(item)
    return rows


def cmd_push_verify(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    checks = parse_verify_input(args.file)
    passed = sum(1 for c in checks if c.get("ok") is True)
    failed = sum(1 for c in checks if c.get("ok") is not True)
    stamp = utc_stamp()
    tag = sanitize_token(args.tag or "verify")
    payload = {
        "schema": "tracklab-qa-verify-v1",
        "sha": sha,
        "platform": args.platform,
        "tag": tag,
        "recordedAtUtc": stamp,
        "passed": passed,
        "failed": failed,
        "checks": checks,
    }
    enforce_privacy_payload(payload, "verify.json")
    rel = f"commits/{sha}/verify/{args.platform}-{tag}-{stamp}.json"
    return commit_to_qa_branch(
        args.branch,
        {rel: (json.dumps(payload, indent=2) + "\n").encode("utf-8")},
        f"qa({args.platform}): verify {sha[:10]} ({passed}/{passed + failed} passed)",
        dry_run=args.dry_run,
        no_push=args.no_push,
    )


def cmd_push_bench(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    rows = json.loads(args.file.read_text(encoding="utf-8"))
    if not isinstance(rows, list):
        raise ValueError("Benchmark summary.json must be a JSON array")
    stamp = utc_stamp()
    tag = sanitize_token(args.tag or "bench")
    payload = {
        "schema": "tracklab-qa-bench-v1",
        "sha": sha,
        "platform": args.platform,
        "tag": tag,
        "recordedAtUtc": stamp,
        "validRows": sum(1 for r in rows if isinstance(r, dict) and r.get("valid") is True),
        "totalRows": len(rows),
        "rows": rows,
    }
    enforce_privacy_payload(payload, "bench.json")
    rel = f"commits/{sha}/bench/{args.platform}-{tag}-{stamp}.json"
    return commit_to_qa_branch(
        args.branch,
        {rel: (json.dumps(payload, indent=2) + "\n").encode("utf-8")},
        f"qa({args.platform}): bench {sha[:10]} ({payload['validRows']}/{payload['totalRows']} valid)",
        dry_run=args.dry_run,
        no_push=args.no_push,
    )


def cmd_push_media(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    stamp = utc_stamp()
    staged: dict[str, bytes] = {}
    media_entries: list[str] = []
    for path in args.files:
        src = path.resolve()
        enforce_privacy_files([src], max_bytes=args.max_bytes)
        safe_name = sanitize_token(src.stem, "media") + src.suffix.lower()
        rel = f"commits/{sha}/media/{args.platform}-{stamp}-{safe_name}"
        staged[rel] = src.read_bytes()
        media_entries.append(rel)
    if args.caption:
        meta = {
            "schema": "tracklab-qa-media-v1",
            "sha": sha,
            "platform": args.platform,
            "recordedAtUtc": stamp,
            "caption": args.caption,
            "files": media_entries,
        }
        enforce_privacy_payload(meta, "media-meta.json")
        staged[f"commits/{sha}/media/{args.platform}-{stamp}-meta.json"] = (
            json.dumps(meta, indent=2) + "\n"
        ).encode("utf-8")
    return commit_to_qa_branch(
        args.branch,
        staged,
        f"qa({args.platform}): media {sha[:10]} ({len(args.files)} file(s))",
        dry_run=args.dry_run,
        no_push=args.no_push,
        max_bytes=args.max_bytes,
    )


def cmd_push_diag(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    src = args.file.resolve()
    enforce_privacy_files([src], max_bytes=args.max_bytes)
    stamp = utc_stamp()
    tag = sanitize_token(args.tag or src.stem or "diag")
    ext = src.suffix.lower() or ".json"
    rel = f"commits/{sha}/diag/{args.platform}-{tag}-{stamp}{ext}"
    return commit_to_qa_branch(
        args.branch,
        {rel: src.read_bytes()},
        f"qa({args.platform}): diag {sha[:10]} ({tag})",
        dry_run=args.dry_run,
        no_push=args.no_push,
        max_bytes=args.max_bytes,
    )


def cmd_claim(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    stamp = utc_stamp()
    area = sanitize_token(args.area)
    agent = sanitize_token(args.agent)
    payload = {
        "schema": "tracklab-qa-claim-v1",
        "area": area,
        "agent": agent,
        "platform": args.platform,
        "issue": args.issue,
        "sha": sha,
        "status": args.status,
        "updatedAtUtc": stamp,
    }
    enforce_privacy_payload(payload, "claim.json")
    rel = f"claims/{area}-{agent}-{stamp}.json"
    return commit_to_qa_branch(
        args.branch,
        {rel: (json.dumps(payload, indent=2) + "\n").encode("utf-8")},
        f"qa({args.platform}): claim {area} ({args.status}) by {agent}",
        dry_run=args.dry_run,
        no_push=args.no_push,
    )


def cmd_status(args: argparse.Namespace) -> dict:
    ref = fetch_qa_branch(args.branch, allow_fetch=not args.no_fetch)
    if not ref:
        return {"branch": args.branch, "exists": False, "sha": args.sha, "artifacts": {}, "claims": []}

    sha_query = args.sha.lower()
    tree = git("ls-tree", "-r", "--name-only", ref).stdout.splitlines()

    matched_commits: set[str] = set()
    artifacts: dict[str, list[str]] = {"verify": [], "bench": [], "media": [], "diag": []}
    for entry in tree:
        parts = entry.split("/")
        if len(parts) >= 4 and parts[0] == "commits" and parts[1].startswith(sha_query):
            matched_commits.add(parts[1])
            bucket = parts[2]
            if bucket in artifacts:
                artifacts[bucket].append(entry)

    claims = []
    for entry in tree:
        if entry.startswith("claims/") and entry.endswith(".json"):
            blob = git("show", f"{ref}:{entry}", check=False)
            if blob.returncode == 0:
                try:
                    record = json.loads(blob.stdout)
                except ValueError:
                    continue
                if not sha_query or str(record.get("sha", "")).startswith(sha_query):
                    claims.append(record)

    return {
        "branch": args.branch,
        "ref": ref,
        "exists": True,
        "query": args.sha,
        "matchedCommits": sorted(matched_commits),
        "artifacts": artifacts,
        "claims": claims,
    }


def add_common_push_args(sub: argparse.ArgumentParser) -> None:
    sub.add_argument("--sha", help="target commit SHA (default: HEAD)")
    sub.add_argument("--platform", choices=("macos", "windows", "linux"), default=default_platform())
    sub.add_argument("--dry-run", action="store_true", help="validate privacy gate without writing to git")
    sub.add_argument("--no-push", action="store_true", help="commit to local QA branch without pushing to origin")


def main(argv: list[str] | None = None) -> int:
    default_branch = f"qa/{project_series()}"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--branch", default=default_branch,
                        help=f"orphan QA sync branch (default: {default_branch})")
    parser.add_argument("--json", action="store_true", dest="as_json", help="emit JSON output")
    subparsers = parser.add_subparsers(dest="command", required=True)

    p_verify = subparsers.add_parser("push-verify", help="upload redacted verify.py results")
    p_verify.add_argument("file", type=Path, help="verify.py --jsonl output file (or '-' for stdin)")
    p_verify.add_argument("--tag", help="short label (e.g. player-win, editor-mac)")
    add_common_push_args(p_verify)

    p_bench = subparsers.add_parser("push-bench", help="upload track-benchmark.mjs summary.json")
    p_bench.add_argument("file", type=Path, help="path to summary.json")
    p_bench.add_argument("--tag", help="short label (e.g. zolder-rear, matrix-balanced)")
    add_common_push_args(p_bench)

    p_media = subparsers.add_parser("push-media", help="upload redacted screenshots/media")
    p_media.add_argument("files", nargs="+", type=Path, help="media files to upload")
    p_media.add_argument("--caption", help="short caption for the media set")
    p_media.add_argument("--max-bytes", type=int, default=DEFAULT_MAX_BYTES)
    add_common_push_args(p_media)

    p_diag = subparsers.add_parser("push-diag", help="upload a redacted diagnostic JSON/markdown summary")
    p_diag.add_argument("file", type=Path, help="diagnostic summary file")
    p_diag.add_argument("--tag", help="short label")
    p_diag.add_argument("--max-bytes", type=int, default=DEFAULT_MAX_BYTES)
    add_common_push_args(p_diag)

    p_claim = subparsers.add_parser("claim", help="record an active/done QA claim to prevent duplicate runs")
    p_claim.add_argument("--area", required=True, help="work area or suite name")
    p_claim.add_argument("--agent", required=True, help="agent/machine handle (non-PII)")
    p_claim.add_argument("--issue", type=int, help="optional GitHub issue number")
    p_claim.add_argument("--status", choices=("active", "done", "released"), default="active")
    add_common_push_args(p_claim)

    p_status = subparsers.add_parser("status", help="inspect QA artifacts and claims for a commit SHA")
    p_status.add_argument("sha", help="full or prefix commit SHA")
    p_status.add_argument("--no-fetch", action="store_true", help="read local QA branch without fetching origin")

    args = parser.parse_args(argv)
    handlers = {
        "push-verify": cmd_push_verify,
        "push-bench": cmd_push_bench,
        "push-media": cmd_push_media,
        "push-diag": cmd_push_diag,
        "claim": cmd_claim,
        "status": cmd_status,
    }
    try:
        result = handlers[args.command](args)
    except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    if args.as_json:
        print(json.dumps(result, indent=2))
    elif args.command == "status":
        if not result["exists"]:
            print(f"QA branch '{result['branch']}' does not exist yet.")
        else:
            print(f"QA branch {result['branch']} ({result['ref']}) for {result['query']}:")
            for kind, items in result["artifacts"].items():
                print(f"  {kind}: {len(items)} file(s)")
                for item in items:
                    print(f"    - {item}")
            if result["claims"]:
                print(f"  claims: {len(result['claims'])}")
                for c in result["claims"]:
                    print(f"    - {c.get('area')} [{c.get('status')}] by {c.get('agent')} ({c.get('platform')})")
    else:
        mode = "DRY-RUN" if result.get("dryRun") else ("PUSHED" if result.get("pushed") else "LOCAL")
        print(f"[{mode}] {result['branch']} <- {', '.join(result['files'])}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

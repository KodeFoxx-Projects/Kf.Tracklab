"""Cross-PC QA artifact, catalog & model-handover sync on orphan QA branches.

Every release version has its own orphan QA branch (`qa/<version>`, supporting
2-, 3- and 4-part versions such as `qa/0.7`, `qa/0.8`, `qa/0.7.1`, `qa/1.2.0.1`)
and `main` has `qa/main` which also carries the cross-version QA catalog
(`catalog/versions.json`) and promotion receipts.

Uses a temporary git worktree so the active checkout, index and working branch
are never touched. Every staged artifact passes tools/privacy_gate.py first.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import uuid

from privacy_gate import DEFAULT_MAX_BYTES, check_path_metadata, scan_paths, scan_payload
from release_cut import (
    QA_BRANCH_RE,
    current_git_branch,
    load_release_config,
    project_series,
    resolve_qa_branch,
)

ROOT = Path(__file__).resolve().parents[1]

# Only these controlled index/pointer paths may be updated in place on a QA
# branch. Every evidence file under commits/, claims/ and timestamped handovers
# stays strictly append-only.
UPDATABLE_EXACT = {"README.md", "meta.json", "catalog/versions.json", "handovers/INDEX.md"}
UPDATABLE_LATEST_RE = re.compile(r"^handovers/issue-\d+/LATEST\.md$")


def is_updatable_path(rel: str) -> bool:
    return rel in UPDATABLE_EXACT or bool(UPDATABLE_LATEST_RE.fullmatch(rel))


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


def git(*args: str, cwd: Path | None = None, check: bool = True) -> subprocess.CompletedProcess:
    # Windows sandbox temp paths plus a commit ID and artifact name can exceed MAX_PATH.
    options = ["-c", "core.longpaths=true"] if sys.platform == "win32" else []
    return subprocess.run(
        ["git", *options, *args],
        cwd=ROOT if cwd is None else cwd,
        check=check,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        encoding="utf-8",
        errors="replace",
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
    remote, local = f"refs/remotes/origin/{branch}", f"refs/heads/{branch}"
    if ref_exists(remote):
        if not allow_fetch and ref_exists(local) and git(
            "merge-base", "--is-ancestor", remote, local, check=False
        ).returncode == 0:
            return local
        return remote
    if ref_exists(local):
        return local
    return None


def write_base(branch: str, *, allow_fetch: bool) -> str | None:
    ref = fetch_qa_branch(branch, allow_fetch=allow_fetch)
    return resolve_sha(ref) if ref else None


def list_qa_branches(*, allow_fetch: bool) -> list[dict]:
    if allow_fetch:
        git("fetch", "origin", "refs/heads/qa/*:refs/remotes/origin/qa/*", check=False)
    seen: dict[str, dict] = {}
    for prefix, scope in (("refs/remotes/origin/qa/", "origin"), ("refs/heads/qa/", "local")):
        proc = git(
            "for-each-ref",
            "--format=%(refname)\t%(objectname:short)\t%(committerdate:iso-strict)\t%(subject)",
            prefix,
            check=False,
        )
        if proc.returncode != 0:
            continue
        for line in proc.stdout.splitlines():
            if not line.strip():
                continue
            refname, short_sha, date, subject = (line.split("\t", 3) + ["", "", "", ""])[:4]
            branch = "qa/" + refname.removeprefix(prefix)
            if not QA_BRANCH_RE.fullmatch(branch):
                continue
            entry = seen.setdefault(
                branch,
                {"branch": branch, "ref": refname, "commit": short_sha, "updatedAt": date, "subject": subject, "scopes": []},
            )
            if scope not in entry["scopes"]:
                entry["scopes"].append(scope)
    return sorted(seen.values(), key=lambda item: (item["branch"] != "qa/main", item["branch"]))


def read_blob_text(ref: str | None, rel: str) -> str | None:
    if not ref:
        return None
    proc = git("show", f"{ref}:{rel}", check=False)
    return proc.stdout if proc.returncode == 0 else None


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
    allow_updates: set[str] | None = None,
    prepared_at: str | None = None,
) -> dict:
    """Write files to an orphan QA branch via a temporary git worktree."""
    if not QA_BRANCH_RE.fullmatch(branch):
        raise ValueError(f"QA branch must match qa/main or qa/<version>, got {branch!r}")
    updatable = allow_updates or set()
    for rel in updatable:
        if not is_updatable_path(rel):
            raise ValueError(f"Path is append-only and cannot be updated in place: {rel}")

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
            local = f"refs/heads/{branch}"
            local_sha = resolve_sha(local) if ref_exists(local) else ""
            base_ref = write_base(branch, allow_fetch=not no_push)
            if updatable and base_ref != prepared_at:
                raise RuntimeError(f"{branch} changed while preparing updates. Rerun to refresh the records.")
            if local_sha:
                if not no_push and not ref_exists(f"refs/remotes/origin/{branch}"):
                    raise RuntimeError(f"{branch} exists only locally. Review local commits before publishing.")
                if not base_ref or git("merge-base", "--is-ancestor", local_sha, base_ref, check=False).returncode:
                    raise RuntimeError(f"{branch} has unpublished commits. Reconcile them before syncing.")
                if git("branch", "--list", "--format=%(worktreepath)", branch).stdout.strip():
                    raise RuntimeError(f"{branch} is checked out. Switch that worktree away before syncing.")
            with tempfile.TemporaryDirectory(prefix="tracklab-qa-wt-") as wt_tmp:
                wt = Path(wt_tmp) / "wt"
                tmp_orphan: str | None = None
                if base_ref:
                    git("worktree", "add", "--detach", str(wt), base_ref)
                else:
                    git("worktree", "add", "--detach", str(wt), "HEAD")
                try:
                    if not base_ref:
                        tmp_orphan = f"tmp-orphan-{utc_stamp()}-{uuid.uuid4().hex[:8]}"
                        git("checkout", "--orphan", tmp_orphan, cwd=wt)
                        git("rm", "-rf", "--quiet", "--ignore-unmatch", ".", cwd=wt)
                        for leftover in list(wt.iterdir()):
                            if leftover.name == ".git":
                                continue
                            if leftover.is_dir():
                                shutil.rmtree(leftover)
                            else:
                                leftover.unlink()

                    changed = False
                    for rel, content in staged_files.items():
                        dest = wt / rel
                        if dest.exists():
                            if rel not in updatable:
                                raise ValueError(f"Append-only violation: {rel} already exists on {branch}")
                            if dest.read_bytes() == content:
                                continue
                        dest.parent.mkdir(parents=True, exist_ok=True)
                        dest.write_bytes(content)
                        git("add", "--", rel, cwd=wt)
                        changed = True

                    if not changed and base_ref:
                        existing_sha = git("rev-parse", "HEAD", cwd=wt).stdout.strip()
                        return {
                            "dryRun": False,
                            "branch": branch,
                            "commit": existing_sha,
                            "pushed": False,
                            "unchanged": True,
                            "files": sorted(staged_files.keys()),
                            "message": message,
                        }

                    git("commit", "-m", message, cwd=wt)
                    new_sha = git("rev-parse", "HEAD", cwd=wt).stdout.strip()

                    if no_push:
                        git("update-ref", local, new_sha, local_sha)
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
                        if git("update-ref", local, new_sha, local_sha, check=False).returncode:
                            print(f"Warning: pushed {branch}, but could not update its local ref.", file=sys.stderr)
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
                    cleanup = git("worktree", "remove", "--force", str(wt), check=False)
                    if cleanup.returncode:
                        print(f"Warning: temporary worktree removal failed for {branch}.", file=sys.stderr)
                    if tmp_orphan and ref_exists(f"refs/heads/{tmp_orphan}"):
                        git("branch", "-D", tmp_orphan)
    raise RuntimeError("Unexpected sync exit")


def parse_verify_input(path: Path) -> list[dict]:
    if str(path) != "-":
        for violation in check_path_metadata(path):
            # verify.py writes JSONL, but only its validated check records may be shared.
            if violation.rule == "forbidden_extension" and path.suffix.casefold() == ".jsonl":
                continue
            raise ValueError(f"Privacy gate blocked verification input: {violation.rule}")
    raw = sys.stdin.read() if str(path) == "-" else path.read_text(encoding="utf-8")
    stripped = raw.strip()
    if not stripped:
        raise ValueError("Empty verification input")
    try:
        parsed = json.loads(stripped)
    except ValueError:
        rows = [json.loads(line) for line in stripped.splitlines() if line.strip()]
    else:
        rows = parsed.get("checks", [parsed]) if isinstance(parsed, dict) else parsed
    if not isinstance(rows, list) or not rows:
        raise ValueError("Expected at least one verification check")
    for index, row in enumerate(rows, 1):
        if (not isinstance(row, dict) or row.keys() - {"check", "ok", "seconds", "summary", "bytes"}
                or not isinstance(row.get("check"), str) or not row["check"].strip()
                or not isinstance(row.get("ok"), bool)
                or not isinstance(row.get("summary", ""), str)
                or type(row.get("bytes", 0)) is not int or row.get("bytes", 0) < 0):
            raise ValueError(f"Invalid verify.py record {index}")
        seconds = row.get("seconds", 0)
        if type(seconds) not in (int, float) or not 0 <= seconds < math.inf:
            raise ValueError(f"Invalid verify.py duration in record {index}")
    return rows


def render_branch_readme(branch: str, cfg: dict) -> str:
    if branch == "qa/main":
        return (
            "# TrackLab Mainline QA Branch (`qa/main`)\n\n"
            "Append-only, privacy-gated cross-PC QA records for `main` plus the\n"
            "cross-version release catalog (`catalog/versions.json`), promotion receipts,\n"
            "and model handover notes (`handovers/`).\n\n"
            "- Managed exclusively by `tools/qa_sync.py` (every file passes `tools/privacy_gate.py`).\n"
            "- Never commit raw logs, private circuits, player names, local paths or credentials.\n"
            "- Per-version QA branches live at `qa/<version>` (e.g. `qa/0.7`, `qa/0.8`, `qa/1.2.0.1`).\n"
        )
    version = branch.removeprefix("qa/")
    return (
        f"# TrackLab {version} QA Branch (`{branch}`)\n\n"
        f"Append-only, privacy-gated cross-PC QA artifacts, benchmarks, diagnostics,\n"
        f"work claims and model handover notes for `release/{version}`.\n\n"
        f"- Active manual QA issue (from `tools/release.json`): {cfg.get('manualQaIssue')}\n"
        f"- Managed exclusively by `tools/qa_sync.py` (every file passes `tools/privacy_gate.py`).\n"
        f"- Mainline catalog & promotion receipts live on `qa/main`.\n"
    )


def merge_catalog(existing_text: str | None, entry: dict, stamp: str) -> dict:
    catalog: dict = {"schema": "tracklab-qa-catalog-v1", "updatedAtUtc": stamp, "versions": {}}
    if existing_text:
        try:
            loaded = json.loads(existing_text)
            if isinstance(loaded, dict) and isinstance(loaded.get("versions"), dict):
                catalog["versions"] = dict(loaded["versions"])
        except ValueError:
            pass
    ver = entry["version"]
    prev = catalog["versions"].get(ver, {})
    merged = {**prev, **{k: v for k, v in entry.items() if v is not None}}
    catalog["versions"][ver] = merged
    catalog["updatedAtUtc"] = stamp
    return catalog


def cmd_init(args: argparse.Namespace) -> dict:
    branch = args.branch
    cfg = load_release_config(ROOT)
    stamp = utc_stamp()
    ref = write_base(branch, allow_fetch=not args.no_push and not args.dry_run)
    meta = {
        "schema": "tracklab-qa-branch-v1",
        "branch": branch,
        "scope": "main" if branch == "qa/main" else branch.removeprefix("qa/"),
        "releaseBranch": "main" if branch == "qa/main" else f"release/{branch.removeprefix('qa/')}",
        "updatedAtUtc": stamp,
    }
    staged: dict[str, bytes] = {
        "README.md": render_branch_readme(branch, cfg).encode("utf-8"),
        "meta.json": (json.dumps(meta, indent=2) + "\n").encode("utf-8"),
    }
    updatable = {"README.md", "meta.json"}
    if branch == "qa/main":
        existing_cat = read_blob_text(ref, "catalog/versions.json")
        entry = {
            "version": cfg["version"],
            "channel": cfg["channel"],
            "releaseBranch": cfg["releaseBranch"],
            "qaBranch": cfg["qaBranch"],
            "manualQaIssue": cfg.get("manualQaIssue"),
            "notesPath": cfg.get("notesPath"),
            "status": "released" if cfg["channel"] == "Release" else "active",
            "updatedAtUtc": stamp,
        }
        catalog = merge_catalog(existing_cat, entry, stamp)
        enforce_privacy_payload(catalog, "catalog/versions.json")
        staged["catalog/versions.json"] = (json.dumps(catalog, indent=2) + "\n").encode("utf-8")
        updatable.add("catalog/versions.json")

    return commit_to_qa_branch(
        branch,
        staged,
        f"qa: initialize {branch}",
        dry_run=args.dry_run,
        no_push=args.no_push,
        allow_updates=updatable,
        prepared_at=ref,
    )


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
    enforce_privacy_files([args.file])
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
        src = path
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
    src = args.file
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


def render_handover_markdown(record: dict) -> str:
    lines = [
        f"# Handover · Issue #{record['issue']}",
        "",
        f"- **Status:** `{record['status']}`",
        f"- **Version / Branch:** `{record['version']}` (`{record['sourceBranch']}`)",
        f"- **Commit:** `{record['sha'][:12]}` (`{record['sha']}`)",
        f"- **Last updated by:** `{record['agent']}` on `{record['platform']}` at `{record['updatedAtUtc']}`",
        "",
        "## What is done",
        record["summary"],
        "",
        "## Next steps for the incoming model",
    ]
    for item in record["nextSteps"]:
        lines.append(f"- [ ] {item}")
    if record.get("verified"):
        lines.extend(["", "## Verified checks"])
        for item in record["verified"]:
            lines.append(f"- {item}")
    if record.get("blockers"):
        lines.extend(["", "## Blockers / Open questions"])
        for item in record["blockers"]:
            lines.append(f"- {item}")
    if record.get("references"):
        lines.extend(["", "## Key files & links"])
        for item in record["references"]:
            lines.append(f"- `{item}`")
    lines.append("")
    return "\n".join(lines)


def collect_latest_handovers(ref: str | None) -> dict[int, dict]:
    latest: dict[int, dict] = {}
    if not ref:
        return latest
    tree = git("ls-tree", "-r", "--name-only", ref).stdout.splitlines()
    for entry in sorted(tree):
        if re.fullmatch(r"handovers/issue-\d+/[^/]+\.json", entry):
            text = read_blob_text(ref, entry)
            if not text:
                continue
            try:
                rec = json.loads(text)
                issue_num = int(rec["issue"])
            except (ValueError, KeyError, TypeError):
                continue
            prev = latest.get(issue_num)
            if prev is None or str(rec.get("updatedAtUtc", "")) >= str(prev.get("updatedAtUtc", "")):
                latest[issue_num] = rec
    return latest


def render_handover_index(branch: str, records: dict[int, dict]) -> str:
    lines = [
        f"# Active Model Handovers (`{branch}`)",
        "",
        "Read the latest note for your ticket before starting work, and post an updated",
        "handover via `tools/qa_sync.py handover` before ending a session or switching machines.",
        "",
        "| Issue | Status | Version | Commit | Agent | Updated (UTC) | Next Step |",
        "| --- | --- | --- | --- | --- | --- | --- |",
    ]
    for issue_num in sorted(records):
        rec = records[issue_num]
        next_preview = (rec.get("nextSteps") or ["—"])[0].replace("|", "/")
        lines.append(
            f"| [#{issue_num}](issue-{issue_num}/LATEST.md) | `{rec.get('status')}` | "
            f"`{rec.get('version')}` | `{str(rec.get('sha', ''))[:10]}` | `{rec.get('agent')}` | "
            f"`{rec.get('updatedAtUtc')}` | {next_preview} |"
        )
    lines.append("")
    return "\n".join(lines)


def cmd_handover(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    cfg = load_release_config(ROOT)
    stamp = utc_stamp()
    agent = sanitize_token(args.agent)
    source_branch = current_git_branch(ROOT) or cfg["releaseBranch"]
    next_steps = [s.strip() for s in args.next_step if s.strip()]
    if not next_steps:
        raise ValueError("Provide at least one --next step for the incoming model")

    record = {
        "schema": "tracklab-qa-handover-v1",
        "issue": args.issue,
        "status": args.status,
        "version": cfg["version"],
        "sourceBranch": source_branch,
        "sha": sha,
        "agent": agent,
        "platform": args.platform,
        "updatedAtUtc": stamp,
        "summary": args.summary.strip(),
        "nextSteps": next_steps,
        "verified": [v.strip() for v in (args.verified or []) if v.strip()],
        "blockers": [b.strip() for b in (args.blocker or []) if b.strip()],
        "references": [r.strip() for r in (args.ref or []) if r.strip()],
    }
    enforce_privacy_payload(record, "handover.json")

    ref = write_base(args.branch, allow_fetch=not args.no_push and not args.dry_run)
    all_latest = collect_latest_handovers(ref)
    all_latest[args.issue] = record

    json_rel = f"handovers/issue-{args.issue}/{stamp}-{agent}.json"
    latest_rel = f"handovers/issue-{args.issue}/LATEST.md"
    index_rel = "handovers/INDEX.md"

    staged = {
        json_rel: (json.dumps(record, indent=2) + "\n").encode("utf-8"),
        latest_rel: render_handover_markdown(record).encode("utf-8"),
        index_rel: render_handover_index(args.branch, all_latest).encode("utf-8"),
    }
    return commit_to_qa_branch(
        args.branch,
        staged,
        f"qa({args.platform}): handover #{args.issue} [{args.status}] by {agent}",
        dry_run=args.dry_run,
        no_push=args.no_push,
        allow_updates={latest_rel, index_rel},
        prepared_at=ref,
    )


def cmd_handover_show(args: argparse.Namespace) -> dict:
    branches = (
        [b["branch"] for b in list_qa_branches(allow_fetch=not args.no_fetch)]
        if args.all_branches
        else [args.branch]
    )
    results: list[dict] = []
    for branch in branches:
        ref = fetch_qa_branch(branch, allow_fetch=not args.no_fetch)
        if not ref:
            continue
        records = collect_latest_handovers(ref)
        for issue_num, rec in sorted(records.items()):
            if args.issue is not None and issue_num != args.issue:
                continue
            results.append({"branch": branch, **rec})
    return {"branches": branches, "handovers": results}


def cmd_promote(args: argparse.Namespace) -> dict:
    sha = resolve_sha(args.sha)
    cfg = load_release_config(ROOT)
    version = args.version or cfg["version"]
    from_branch = args.from_branch or f"qa/{version}"
    to_branch = args.to_branch or "qa/main"
    if not QA_BRANCH_RE.fullmatch(from_branch) or not QA_BRANCH_RE.fullmatch(to_branch):
        raise ValueError(f"Invalid QA promotion branches: {from_branch!r} -> {to_branch!r}")

    stamp = utc_stamp()
    from_ref = fetch_qa_branch(from_branch, allow_fetch=not args.no_push and not args.dry_run)
    linked_files: list[str] = []
    if from_ref:
        tree = git("ls-tree", "-r", "--name-only", from_ref).stdout.splitlines()
        linked_files = [e for e in tree if e.startswith(f"commits/{sha}/")]

    receipt = {
        "schema": "tracklab-qa-promotion-v1",
        "version": version,
        "sha": sha,
        "fromBranch": from_branch,
        "toBranch": to_branch,
        "promotedAtUtc": stamp,
        "platform": args.platform,
        "linkedArtifacts": linked_files,
        "note": args.note or f"Promoted verified {version} commit {sha[:10]} to main",
    }
    enforce_privacy_payload(receipt, "promotion.json")

    to_ref = write_base(to_branch, allow_fetch=not args.no_push and not args.dry_run)
    existing_cat = read_blob_text(to_ref, "catalog/versions.json")
    entry = {
        "version": version,
        "channel": cfg["channel"] if version == cfg["version"] else None,
        "releaseBranch": f"release/{version}",
        "qaBranch": from_branch,
        "manualQaIssue": cfg.get("manualQaIssue") if version == cfg["version"] else None,
        "notesPath": cfg.get("notesPath") if version == cfg["version"] else f"docs/Release-{version}.md",
        "status": args.status or ("released" if cfg["channel"] == "Release" else "active"),
        "latestPromotedSha": sha,
        "promotedAtUtc": stamp,
    }
    catalog = merge_catalog(existing_cat, entry, stamp)
    enforce_privacy_payload(catalog, "catalog/versions.json")

    receipt_rel = f"commits/{sha}/promotions/{sanitize_token(version)}-{stamp}.json"
    staged = {
        receipt_rel: (json.dumps(receipt, indent=2) + "\n").encode("utf-8"),
        "catalog/versions.json": (json.dumps(catalog, indent=2) + "\n").encode("utf-8"),
    }
    return commit_to_qa_branch(
        to_branch,
        staged,
        f"qa({args.platform}): promote {version} {sha[:10]} -> {to_branch}",
        dry_run=args.dry_run,
        no_push=args.no_push,
        allow_updates={"catalog/versions.json"},
        prepared_at=to_ref,
    )


def inspect_single_branch(branch: str, sha_query: str, *, allow_fetch: bool) -> dict:
    ref = fetch_qa_branch(branch, allow_fetch=allow_fetch)
    if not ref:
        return {"branch": branch, "exists": False, "sha": sha_query, "artifacts": {}, "claims": []}

    tree = git("ls-tree", "-r", "--name-only", ref).stdout.splitlines()
    matched_commits: set[str] = set()
    artifacts: dict[str, list[str]] = {"verify": [], "bench": [], "media": [], "diag": [], "promotions": []}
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
            text = read_blob_text(ref, entry)
            if not text:
                continue
            try:
                record = json.loads(text)
            except ValueError:
                continue
            if not sha_query or str(record.get("sha", "")).startswith(sha_query):
                claims.append(record)

    return {
        "branch": branch,
        "ref": ref,
        "exists": True,
        "query": sha_query,
        "matchedCommits": sorted(matched_commits),
        "artifacts": artifacts,
        "claims": claims,
    }


def cmd_status(args: argparse.Namespace) -> dict:
    sha_query = resolve_sha("HEAD") if args.sha.upper() == "HEAD" else args.sha.lower()
    if not args.all_branches:
        return inspect_single_branch(args.branch, sha_query, allow_fetch=not args.no_fetch)

    branches = [b["branch"] for b in list_qa_branches(allow_fetch=not args.no_fetch)]
    if args.branch not in branches:
        branches.append(args.branch)
    if "qa/main" not in branches:
        branches.insert(0, "qa/main")
    per_branch = [
        inspect_single_branch(b, sha_query, allow_fetch=False)
        for b in dict.fromkeys(branches)
    ]
    return {"allBranches": True, "query": sha_query, "branches": per_branch}


def cmd_list_branches(args: argparse.Namespace) -> dict:
    branches = list_qa_branches(allow_fetch=not args.no_fetch)
    return {
        "activeBranch": resolve_qa_branch(root=ROOT),
        "gitBranch": current_git_branch(ROOT),
        "projectVersion": project_series(ROOT),
        "branches": branches,
    }


def add_common_push_args(sub: argparse.ArgumentParser) -> None:
    sub.add_argument("--sha", help="target commit SHA (default: HEAD)")
    sub.add_argument("--platform", choices=("macos", "windows", "linux"), default=default_platform())
    sub.add_argument("--dry-run", action="store_true", help="validate privacy gate without writing to git")
    sub.add_argument("--no-push", action="store_true", help="commit to local QA branch without pushing to origin")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--branch",
        default="auto",
        help="orphan QA sync branch: 'auto' (main -> qa/main, release/<v> -> qa/<v>), 'qa/main', or 'qa/<version>'",
    )
    parser.add_argument("--json", action="store_true", dest="as_json", help="emit JSON output")
    subparsers = parser.add_subparsers(dest="command", required=True)

    p_init = subparsers.add_parser("init", help="bootstrap a QA branch (qa/main or qa/<version>) with README/meta/catalog")
    p_init.add_argument("--dry-run", action="store_true", help="validate without writing to git")
    p_init.add_argument("--no-push", action="store_true", help="commit locally without pushing to origin")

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

    p_handover = subparsers.add_parser("handover", help="record a structured handover note for the next model/developer")
    p_handover.add_argument("--issue", type=int, required=True, help="GitHub issue number")
    p_handover.add_argument("--agent", required=True, help="non-PII model/agent handle (e.g. antigravity-mac, codex-win)")
    p_handover.add_argument(
        "--status",
        choices=("active", "blocked", "ready-for-qa", "ready-to-close", "handed-off"),
        default="handed-off",
    )
    p_handover.add_argument("--summary", required=True, help="concise summary of what was done and pushed")
    p_handover.add_argument("--next", dest="next_step", action="append", required=True,
                            help="next concrete step for the incoming model (repeatable)")
    p_handover.add_argument("--verified", action="append", help="verified check/measurement (repeatable)")
    p_handover.add_argument("--blocker", action="append", help="open blocker or risk (repeatable)")
    p_handover.add_argument("--ref", action="append", help="relevant repo path or issue/run link (repeatable)")
    add_common_push_args(p_handover)

    p_hshow = subparsers.add_parser("handover-show", help="read latest model handover notes")
    p_hshow.add_argument("--issue", type=int, help="filter to a single GitHub issue number")
    p_hshow.add_argument("--all-branches", action="store_true", help="search across qa/main and all qa/<version> branches")
    p_hshow.add_argument("--no-fetch", action="store_true", help="read local QA branch without fetching origin")

    p_promote = subparsers.add_parser("promote", help="record a verified version commit promotion onto qa/main")
    p_promote.add_argument("--version", help="source version (default: tools/release.json version)")
    p_promote.add_argument("--from-branch", help="source QA branch (default: qa/<version>)")
    p_promote.add_argument("--to-branch", default="qa/main", help="destination QA branch (default: qa/main)")
    p_promote.add_argument("--status", choices=("active", "released", "archived"), help="catalog status for this version")
    p_promote.add_argument("--note", help="short promotion note")
    add_common_push_args(p_promote)

    p_status = subparsers.add_parser("status", help="inspect QA artifacts and claims for a commit SHA")
    p_status.add_argument("sha", help="full or prefix commit SHA")
    p_status.add_argument("--all-branches", action="store_true", help="inspect across qa/main and all qa/<version> branches")
    p_status.add_argument("--no-fetch", action="store_true", help="read local QA branch without fetching origin")

    p_list = subparsers.add_parser("list-branches", help="list all qa/main and qa/<version> branches")
    p_list.add_argument("--no-fetch", action="store_true", help="list local QA branches without fetching origin")

    args = parser.parse_args(argv)
    try:
        args.branch = resolve_qa_branch(args.branch, root=ROOT)
    except ValueError as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    handlers = {
        "init": cmd_init,
        "push-verify": cmd_push_verify,
        "push-bench": cmd_push_bench,
        "push-media": cmd_push_media,
        "push-diag": cmd_push_diag,
        "claim": cmd_claim,
        "handover": cmd_handover,
        "handover-show": cmd_handover_show,
        "promote": cmd_promote,
        "status": cmd_status,
        "list-branches": cmd_list_branches,
    }
    try:
        result = handlers[args.command](args)
    except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    if args.as_json:
        print(json.dumps(result, indent=2))
    elif args.command == "list-branches":
        print(f"Active QA branch: {result['activeBranch']} (git={result['gitBranch'] or 'detached'}, version={result['projectVersion']})")
        if not result["branches"]:
            print("  No qa/* branches found yet.")
        for b in result["branches"]:
            print(f"  - {b['branch']} [{','.join(b['scopes'])}] {b['commit']} {b['updatedAt']} · {b['subject']}")
    elif args.command == "handover-show":
        if not result["handovers"]:
            print(f"No handovers found in {', '.join(result['branches'])}.")
        for h in result["handovers"]:
            print(f"#{h['issue']} [{h['status']}] on {h['branch']} · {h['version']} @ {h['sha'][:10]} by {h['agent']} ({h['updatedAtUtc']})")
            print(f"  Summary: {h['summary']}")
            for step in h.get("nextSteps", []):
                print(f"  Next:    [ ] {step}")
    elif args.command == "status":
        entries = result["branches"] if result.get("allBranches") else [result]
        for entry in entries:
            if not entry["exists"]:
                print(f"QA branch '{entry['branch']}' does not exist yet.")
                continue
            print(f"QA branch {entry['branch']} ({entry['ref']}) for {entry['query']}:")
            for kind, items in entry["artifacts"].items():
                if items or not result.get("allBranches"):
                    print(f"  {kind}: {len(items)} file(s)")
                    for item in items:
                        print(f"    - {item}")
            if entry["claims"]:
                print(f"  claims: {len(entry['claims'])}")
                for c in entry["claims"]:
                    print(f"    - {c.get('area')} [{c.get('status')}] by {c.get('agent')} ({c.get('platform')})")
    else:
        mode = (
            "DRY-RUN" if result.get("dryRun")
            else "UNCHANGED" if result.get("unchanged")
            else "PUSHED" if result.get("pushed")
            else "LOCAL"
        )
        print(f"[{mode}] {result['branch']} <- {', '.join(result['files'])}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

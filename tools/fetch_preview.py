"""Fetch, verify and extract a TrackLab preview or release build for local QA.

Resolves a commit SHA, --latest successful CI run, or --tag GitHub Release via gh,
verifies SHA-256 checksums and manifest.json, extracts into Builds/previews/<id>/,
and prints the exact executable path for tools/verify.py --player.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

from check_archives import MAC_EXE, WIN_EXE, inspect_archive, native_command, require, sha256

ROOT = Path(__file__).resolve().parents[1]


def project_series() -> str:
    project = (ROOT / "project.godot").read_text(encoding="utf-8")
    match = re.search(r'^config/build_id="(\d+\.\d+)-\d{8}\.\d{6}"$', project, re.M)
    require(match is not None, "Missing config/build_id in project.godot")
    return match.group(1)


def detect_repo(explicit: str | None) -> str:
    if explicit:
        return explicit
    proc = subprocess.run(["git", "remote", "get-url", "origin"], cwd=ROOT,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    if proc.returncode == 0:
        url = proc.stdout.strip()
        match = re.search(r"github\.com[:/]([^/]+/[^/.]+?)(?:\.git)?$", url)
        if match:
            return match.group(1)
    out = subprocess.check_output(["gh", "repo", "view", "--json", "nameWithOwner", "--jq", ".nameWithOwner"],
                                  cwd=ROOT, text=True).strip()
    require(bool(out), "Could not determine GitHub repository; pass --repo owner/name")
    return out


def gh_json(*args: str) -> object:
    out = subprocess.check_output(["gh", *args], cwd=ROOT, text=True)
    return json.loads(out)


def resolve_platform(choice: str) -> str:
    if choice != "auto":
        return choice
    if sys.platform == "darwin":
        return "macos"
    if sys.platform == "win32":
        return "windows"
    raise ValueError("Specify --platform windows or --platform macos on this host")


def resolve_artifact_for_sha(repo: str, sha: str) -> dict:
    # Expand short SHA via local git when available.
    full = sha.lower()
    proc = subprocess.run(["git", "rev-parse", "--verify", f"{sha}^{{commit}}"], cwd=ROOT,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    if proc.returncode == 0:
        full = proc.stdout.strip().lower()
    data = gh_json("api", f"repos/{repo}/actions/artifacts?per_page=100")
    matches = [
        a for a in data.get("artifacts", [])
        if not a.get("expired") and str(a.get("name", "")).startswith(f"TrackLab-{full[:7]}")
        and str(a.get("name", "")).lower().startswith(f"tracklab-{full[:min(len(full), 40)]}")
    ]
    require(bool(matches), f"No unexpired TrackLab artifact found for commit {sha}")
    matches.sort(key=lambda a: a.get("created_at", ""), reverse=True)
    art = matches[0]
    run_id = art.get("workflow_run", {}).get("id")
    require(run_id is not None, f"Artifact {art['name']} is missing workflow_run.id")
    return {"source": "artifact", "runId": run_id, "artifactName": art["name"], "id": full[:12]}


def resolve_latest_artifact(repo: str, branch: str) -> dict:
    runs = gh_json("api", f"repos/{repo}/actions/workflows/checks.yml/runs?branch={branch}&status=success&per_page=15")
    for run in runs.get("workflow_runs", []):
        run_id = run["id"]
        sha = run["head_sha"]
        arts = gh_json("api", f"repos/{repo}/actions/runs/{run_id}/artifacts")
        for art in arts.get("artifacts", []):
            if not art.get("expired") and art.get("name", "").startswith(f"TrackLab-{sha}-"):
                return {"source": "artifact", "runId": run_id, "artifactName": art["name"], "id": sha[:12]}
    raise ValueError(f"No successful checks.yml run with an unexpired TrackLab artifact on {branch}")


def verify_and_extract(download_dir: Path, platform: str, dest_dir: Path) -> Path:
    target = "macOS" if platform == "macos" else "Windows"
    sums_files = list(download_dir.glob("TrackLab-*-SHA256SUMS.txt"))
    require(len(sums_files) == 1, "Expected exactly one TrackLab-*-SHA256SUMS.txt in downloaded bundle")
    sums_path = sums_files[0]

    checksums: dict[str, str] = {}
    for line in sums_path.read_text(encoding="utf-8").splitlines():
        match = re.fullmatch(r"([a-fA-F0-9]{64})  (\S+)", line.strip())
        require(match is not None and match[2] not in checksums, "Invalid checksum entry in SHA256SUMS.txt")
        checksums[match[2]] = match[1].lower()

    zip_matches = [download_dir / name for name in checksums if name.endswith(f"-{target}.zip")]
    require(len(zip_matches) == 1 and zip_matches[0].is_file(), f"Missing {target} archive in downloaded bundle")
    target_zip = zip_matches[0]
    require(sha256(target_zip) == checksums[target_zip.name], f"SHA-256 mismatch for {target_zip.name}")

    # Verify sibling ZIP too if present in the downloaded directory.
    for name, digest in checksums.items():
        candidate = download_dir / name
        if candidate.is_file():
            require(sha256(candidate) == digest, f"SHA-256 mismatch for {name}")

    manifest_member = "manifest.json" if target == "macOS" else "TrackLab/manifest.json"
    with zipfile.ZipFile(target_zip) as archive:
        manifest = json.loads(archive.read(manifest_member).decode("utf-8"))
    expected_prefix = f"TrackLab-{manifest['buildId']}-"
    require(target_zip.name == f"{expected_prefix}{target}.zip", "Archive filename does not match manifest buildId")

    inspect_archive(target_zip, target, manifest)

    extract_root = dest_dir / f"{manifest['buildId']}-{target}"
    if extract_root.exists():
        shutil.rmtree(extract_root)
    extract_root.mkdir(parents=True, exist_ok=True)
    if target == "macOS":
        native_command("ditto", "-x", "-k", target_zip, extract_root)
        exe = extract_root / MAC_EXE
    else:
        with zipfile.ZipFile(target_zip) as archive:
            archive.extractall(extract_root)
        exe = extract_root / WIN_EXE
    require(exe.is_file(), f"Expected executable missing after extraction: {exe}")
    shutil.copy2(sums_path, extract_root / sums_path.name)
    return exe.resolve()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("sha", nargs="?", help="commit SHA (full or prefix) with staged TrackLab artifact")
    group.add_argument("--latest", action="store_true", help="fetch latest successful checks.yml artifact")
    group.add_argument("--tag", help="fetch assets from a GitHub Release tag (e.g. v0.7)")
    parser.add_argument("--platform", choices=("auto", "windows", "macos"), default="auto")
    parser.add_argument("--branch", help="release branch for --latest (default: release/<series>)")
    parser.add_argument("--repo", help="GitHub repository owner/name (auto-detected from origin)")
    parser.add_argument("--output", type=Path, help="extraction base directory (default: Builds/previews/<id>)")
    parser.add_argument("--dry-run", action="store_true", help="resolve artifact/release metadata without downloading")
    args = parser.parse_args(argv)

    try:
        platform = resolve_platform(args.platform)
        repo = detect_repo(args.repo)
        if args.tag:
            resolved = {"source": "release", "tag": args.tag, "id": args.tag}
        elif args.latest:
            branch = args.branch or f"release/{project_series()}"
            resolved = resolve_latest_artifact(repo, branch)
        else:
            resolved = resolve_artifact_for_sha(repo, args.sha)

        dest = (args.output or (ROOT / "Builds" / "previews" / resolved["id"])).resolve()
        if args.dry_run:
            print(json.dumps({**resolved, "repo": repo, "platform": platform, "destination": str(dest)}, indent=2))
            return 0

        with tempfile.TemporaryDirectory(prefix="tracklab-fetch-") as tmp:
            dl = Path(tmp)
            if resolved["source"] == "release":
                target = "macOS" if platform == "macos" else "Windows"
                subprocess.run(
                    ["gh", "release", "download", resolved["tag"], "-R", repo, "-D", str(dl),
                     "-p", f"TrackLab-*-{target}.zip", "-p", "TrackLab-*-SHA256SUMS.txt"],
                    cwd=ROOT, check=True,
                )
            else:
                subprocess.run(
                    ["gh", "run", "download", str(resolved["runId"]), "-R", repo,
                     "-n", resolved["artifactName"], "-D", str(dl)],
                    cwd=ROOT, check=True,
                )
            exe = verify_and_extract(dl, platform, dest)
    except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    print(str(exe))
    return 0


if __name__ == "__main__":
    sys.exit(main())

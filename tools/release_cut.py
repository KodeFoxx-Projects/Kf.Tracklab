"""Single-source TrackLab version, release cut and QA-branch lifecycle helper.

Reads and validates tools/release.json, supports 2-, 3- and 4-part versions
(e.g. 0.7, 0.8, 0.7.1, 1.2.0.1), computes macOS/Windows native package versions,
resolves the matching QA branch (qa/<version> or qa/main), and automates cutting
the next release line.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
RELEASE_FILE = ROOT / "tools" / "release.json"

VERSION_PATTERN = r"[0-9]+(?:\.[0-9]+){1,3}"
VERSION_RE = re.compile(rf"^{VERSION_PATTERN}$")
BUILD_ID_PATTERN = rf"{VERSION_PATTERN}-\d{{8}}\.\d{{6}}"
BUILD_ID_RE = re.compile(rf"^{BUILD_ID_PATTERN}$")
RELEASE_BRANCH_RE = re.compile(rf"^release/({VERSION_PATTERN})$")
QA_BRANCH_RE = re.compile(rf"^qa/(?:main|{VERSION_PATTERN})$")


def parse_version(raw: str) -> tuple[int, ...]:
    if not isinstance(raw, str) or not VERSION_RE.fullmatch(raw):
        raise ValueError(f"Version must have 2 to 4 numeric segments (e.g. 0.7, 0.7.1, 1.2.0.1): {raw!r}")
    parts = tuple(int(p) for p in raw.split("."))
    if any(p < 0 or p > 65535 for p in parts):
        raise ValueError(f"Version segments must be in 0..65535: {raw!r}")
    return parts


def default_profile_series(version: str) -> str:
    parts = parse_version(version)
    return f"{parts[0]}.{parts[1]}"


def compute_native_versions(version: str, build_number: int) -> dict[str, str]:
    parts = parse_version(version)
    if not isinstance(build_number, int) or build_number < 1 or build_number > 9999:
        raise ValueError(f"Native build number must be in 1..9999: {build_number!r}")
    major, minor = parts[0], parts[1]
    patch = parts[2] if len(parts) >= 3 else 0
    short_version = f"{major}.{minor}.{patch}"
    if len(parts) == 4:
        windows_version = f"{major}.{minor}.{patch}.{parts[3]}"
    else:
        windows_version = f"{short_version}.{build_number}"
    return {
        "shortVersion": short_version,
        "bundleVersion": str(build_number),
        "windowsVersion": windows_version,
    }


def project_build_info(root: Path = ROOT) -> dict[str, object]:
    project = (root / "project.godot").read_text(encoding="utf-8")
    id_match = re.search(rf'^config/build_id="({BUILD_ID_PATTERN})"$', project, re.M)
    if not id_match:
        raise ValueError("Missing or invalid config/build_id in project.godot")
    build_id = id_match.group(1)
    version = build_id.split("-", 1)[0]
    num_match = re.search(r"^config/build_number=(\d+)$", project, re.M)
    if not num_match:
        raise ValueError("Missing config/build_number in project.godot")
    profile_match = re.search(r'^config/custom_user_dir_name="([^"]+)"$', project, re.M)
    if not profile_match:
        raise ValueError("Missing config/custom_user_dir_name in project.godot")
    ver_match = re.search(r'^config/version="([^"]+)"$', project, re.M)
    return {
        "version": version,
        "buildId": build_id,
        "buildNumber": int(num_match.group(1)),
        "profile": profile_match.group(1),
        "shortVersion": ver_match.group(1) if ver_match else None,
    }


def load_release_config(root: Path = ROOT) -> dict:
    path = root / "tools" / "release.json"
    if path.is_file():
        data = json.loads(path.read_text(encoding="utf-8"))
        validate_release_config(data)
        return data
    # Fallback for older commits that predate tools/release.json.
    info = project_build_info(root)
    version = str(info["version"])
    profile = str(info["profile"])
    channel = "Release" if profile.endswith("/Release") else "Development"
    return {
        "schema": "tracklab-release-v1",
        "version": version,
        "channel": channel,
        "profileSeries": default_profile_series(version),
        "releaseBranch": f"release/{version}",
        "qaBranch": f"qa/{version}",
        "mainQaBranch": "qa/main",
        "manualQaIssue": None,
        "modelReviewIssue": None,
        "previousPublishedVersion": None,
        "previousPublishedBuildId": None,
        "notesPath": f"docs/Release-{version}.md",
        "timeZone": "Europe/Brussels",
    }


def validate_release_config(data: dict) -> None:
    if not isinstance(data, dict):
        raise ValueError("tools/release.json must be a JSON object")
    if data.get("schema") != "tracklab-release-v1":
        raise ValueError(f"Unsupported tools/release.json schema: {data.get('schema')!r}")
    version = data.get("version")
    parse_version(version)
    channel = data.get("channel")
    if channel not in ("Development", "Release"):
        raise ValueError(f"tools/release.json channel must be Development or Release, got {channel!r}")
    profile_series = data.get("profileSeries")
    parse_version(profile_series)
    if data.get("releaseBranch") != f"release/{version}":
        raise ValueError(f"tools/release.json releaseBranch must be release/{version}")
    if data.get("qaBranch") != f"qa/{version}":
        raise ValueError(f"tools/release.json qaBranch must be qa/{version}")
    if data.get("mainQaBranch") != "qa/main":
        raise ValueError("tools/release.json mainQaBranch must be qa/main")
    notes_path = data.get("notesPath")
    if not isinstance(notes_path, str) or not notes_path or notes_path.startswith("/") or ".." in Path(notes_path).parts:
        raise ValueError(f"Invalid notesPath in tools/release.json: {notes_path!r}")
    for key in ("manualQaIssue", "modelReviewIssue"):
        val = data.get(key)
        if val is not None and (not isinstance(val, int) or isinstance(val, bool) or val <= 0):
            raise ValueError(f"tools/release.json {key} must be a positive integer or null")


def current_git_branch(root: Path = ROOT) -> str | None:
    proc = subprocess.run(
        ["git", "symbolic-ref", "--quiet", "--short", "HEAD"],
        cwd=root,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    if proc.returncode != 0:
        return None
    return proc.stdout.strip() or None


def resolve_qa_branch(explicit: str | None = None, *, root: Path = ROOT, git_branch: str | None = None) -> str:
    """Resolve the target QA branch:
    - explicit branch name (unless 'auto') wins;
    - on `main` -> `qa/main`;
    - on `release/<ver>` -> `qa/<ver>`;
    - otherwise -> `qa/<tools/release.json version>`.
    """
    if explicit and explicit != "auto":
        if not QA_BRANCH_RE.fullmatch(explicit):
            raise ValueError(
                f"QA branch must be 'qa/main' or 'qa/<version>' (e.g. qa/0.7, qa/1.2.0.1), got {explicit!r}"
            )
        return explicit
    branch = git_branch if git_branch is not None else current_git_branch(root)
    if branch == "main":
        return "qa/main"
    if branch:
        match = RELEASE_BRANCH_RE.fullmatch(branch)
        if match:
            return f"qa/{match.group(1)}"
    cfg = load_release_config(root)
    return cfg["qaBranch"]


def project_series(root: Path = ROOT) -> str:
    """Return the active version string (supports 2-, 3- and 4-part versions)."""
    return load_release_config(root)["version"]


def profile_series(root: Path = ROOT) -> str:
    """Return the profile folder version prefix (TrackLab-<profileSeries>)."""
    return load_release_config(root)["profileSeries"]


def check_consistency(root: Path = ROOT, *, strict_branch: bool = False) -> dict:
    cfg = load_release_config(root)
    info = project_build_info(root)
    version = cfg["version"]
    channel_dir = "Release" if cfg["channel"] == "Release" else "Preview"
    expected_profile = f"TrackLab-{cfg['profileSeries']}/{channel_dir}"
    native = compute_native_versions(version, int(info["buildNumber"]))

    errors: list[str] = []
    if info["version"] != version:
        errors.append(
            f"project.godot build_id version ({info['version']}) != tools/release.json version ({version})"
        )
    if info["profile"] != expected_profile:
        errors.append(
            f"project.godot profile ({info['profile']}) != expected ({expected_profile})"
        )
    if info["shortVersion"] != native["shortVersion"]:
        errors.append(
            f"project.godot config/version ({info['shortVersion']}) != expected ({native['shortVersion']})"
        )

    presets = (root / "export_presets.cfg").read_text(encoding="utf-8")
    expected_preset_checks = {
        "application/short_version": native["shortVersion"],
        "application/version": native["bundleVersion"],
        "application/file_version": native["windowsVersion"],
        "application/product_version": native["windowsVersion"],
    }
    for key, expected_val in expected_preset_checks.items():
        match = re.search(rf'^{re.escape(key)}="([^"]*)"$', presets, re.M)
        if not match or match.group(1) != expected_val:
            actual = match.group(1) if match else None
            errors.append(f"export_presets.cfg {key}={actual!r} != expected {expected_val!r}")

    build_info_cs = (root / "Editor" / "BuildInfo.cs").read_text(encoding="utf-8")
    expected_ver_label = f"{cfg['channel']} {version}"
    if f'Version = "{expected_ver_label}"' not in build_info_cs:
        errors.append(f"Editor/BuildInfo.cs Version does not match {expected_ver_label!r}")
    if f'Id = "{info["buildId"]}"' not in build_info_cs:
        errors.append(f"Editor/BuildInfo.cs Id does not match {info['buildId']!r}")
    if f'Profile = "{expected_profile}"' not in build_info_cs:
        errors.append(f"Editor/BuildInfo.cs Profile does not match {expected_profile!r}")

    branch = current_git_branch(root)
    if strict_branch and branch and branch.startswith("release/") and branch != cfg["releaseBranch"]:
        errors.append(f"Checked-out branch {branch!r} != tools/release.json releaseBranch {cfg['releaseBranch']!r}")

    if errors:
        raise ValueError("; ".join(errors))

    return {
        "ok": True,
        "version": version,
        "channel": cfg["channel"],
        "buildId": info["buildId"],
        "buildNumber": info["buildNumber"],
        "profile": expected_profile,
        "native": native,
        "gitBranch": branch,
        "releaseBranch": cfg["releaseBranch"],
        "qaBranch": resolve_qa_branch(root=root, git_branch=branch),
        "versionQaBranch": cfg["qaBranch"],
        "mainQaBranch": cfg["mainQaBranch"],
        "manualQaIssue": cfg["manualQaIssue"],
        "modelReviewIssue": cfg["modelReviewIssue"],
        "notesPath": cfg["notesPath"],
    }


def cmd_info(args: argparse.Namespace) -> dict:
    cfg = load_release_config(ROOT)
    info = project_build_info(ROOT)
    native = compute_native_versions(cfg["version"], int(info["buildNumber"]))
    branch = current_git_branch(ROOT)
    return {
        **cfg,
        "buildId": info["buildId"],
        "buildNumber": info["buildNumber"],
        "profile": info["profile"],
        "native": native,
        "gitBranch": branch,
        "activeQaBranch": resolve_qa_branch(root=ROOT, git_branch=branch),
    }


def cmd_check(args: argparse.Namespace) -> dict:
    return check_consistency(ROOT, strict_branch=args.strict_branch)


def cmd_next(args: argparse.Namespace) -> dict:
    new_version = args.version.strip()
    parse_version(new_version)
    current = load_release_config(ROOT)
    old_version = current["version"]
    same_version = new_version == old_version
    new_profile_series = args.profile_series or (
        current["profileSeries"] if same_version else default_profile_series(new_version)
    )
    parse_version(new_profile_series)

    previous_pub_ver = current.get("previousPublishedVersion")
    previous_pub_id = current.get("previousPublishedBuildId")
    if not same_version and current.get("channel") == "Release":
        previous_pub_ver = old_version
        previous_pub_id = str(project_build_info(ROOT)["buildId"])

    updated = {
        "schema": "tracklab-release-v1",
        "version": new_version,
        "channel": args.channel,
        "profileSeries": new_profile_series,
        "releaseBranch": f"release/{new_version}",
        "qaBranch": f"qa/{new_version}",
        "mainQaBranch": "qa/main",
        "manualQaIssue": args.manual_qa_issue if args.manual_qa_issue is not None else (
            current["manualQaIssue"] if same_version else None
        ),
        "modelReviewIssue": args.model_review_issue if args.model_review_issue is not None else current.get("modelReviewIssue"),
        "previousPublishedVersion": previous_pub_ver,
        "previousPublishedBuildId": previous_pub_id,
        "notesPath": args.notes_path or (current["notesPath"] if same_version else f"docs/Release-{new_version}.md"),
        "timeZone": current.get("timeZone", "Europe/Brussels"),
    }
    validate_release_config(updated)

    actions: list[str] = []
    next_steps: list[str] = []
    if not args.dry_run:
        node = shutil.which("node") if args.stamp else None
        if args.stamp and not node:
            raise RuntimeError("node is required for --stamp; run `node tools/version.mjs stamp` where Node is installed")
        if subprocess.run(["git", "show-ref", "--verify", "--quiet", f"refs/tags/v{new_version}"], cwd=ROOT).returncode == 0:
            raise ValueError(f"v{new_version} is already tagged; choose a new version")
        if args.create_branch:
            target_branch = updated["releaseBranch"]
            exists = subprocess.run(
                ["git", "show-ref", "--verify", "--quiet", f"refs/heads/{target_branch}"],
                cwd=ROOT,
            ).returncode == 0
            if exists:
                # Metadata was read from HEAD. Never apply it to a different checkout.
                head, target = subprocess.check_output(
                    ["git", "rev-parse", "HEAD", f"refs/heads/{target_branch}"], cwd=ROOT, text=True
                ).splitlines()
                if head != target:
                    raise ValueError(f"{target_branch} differs from HEAD; review and switch branches before cutting")
                subprocess.run(["git", "checkout", target_branch], cwd=ROOT, check=True)
                actions.append(f"Checked out existing branch {target_branch}")
            else:
                subprocess.run(["git", "checkout", "-b", target_branch], cwd=ROOT, check=True)
                actions.append(f"Created branch {target_branch}")

        RELEASE_FILE.write_text(json.dumps(updated, indent=2) + "\n", encoding="utf-8")
        actions.append("Updated tools/release.json")

        if node:
            out = subprocess.check_output([node, str(ROOT / "tools" / "version.mjs"), "stamp"], cwd=ROOT, text=True).strip()
            actions.append(f"Stamped {out} across project.godot, export_presets.cfg, Editor/BuildInfo.cs")
        else:
            next_steps.append("Run `node tools/version.mjs stamp` to stamp project.godot, export_presets.cfg and Editor/BuildInfo.cs")

        if args.init_qa:
            qa_script = str(ROOT / "tools" / "qa_sync.py")
            for qa_branch in ("qa/main", updated["qaBranch"]):
                cmd = [sys.executable, "-B", qa_script, "--branch", qa_branch, "init"]
                if args.no_push:
                    cmd.append("--no-push")
                subprocess.run(cmd, cwd=ROOT, check=True)
                actions.append(f"Initialized {qa_branch}")
        else:
            next_steps.append(
                f"Initialize QA branches: `python3 -B tools/qa_sync.py --branch qa/main init` and "
                f"`python3 -B tools/qa_sync.py --branch {updated['qaBranch']} init`"
            )
    else:
        actions.append(f"[DRY-RUN] Would update tools/release.json ({old_version} -> {new_version}, {args.channel})")
        if args.create_branch:
            actions.append(f"[DRY-RUN] Would create/checkout {updated['releaseBranch']}")
        if args.stamp:
            actions.append("[DRY-RUN] Would run `node tools/version.mjs stamp`")
        if args.init_qa:
            actions.append(f"[DRY-RUN] Would initialize qa/main and {updated['qaBranch']}")

    if updated["manualQaIssue"] is None:
        next_steps.append(
            f"Create the manual Windows/Mac player testing issue for {new_version} on GitHub and record its number in tools/release.json (manualQaIssue)"
        )
    if not (ROOT / updated["notesPath"]).is_file():
        next_steps.append(f"Create release notes at {updated['notesPath']}")
    next_steps.extend([
        "Add a new section to CHANGELOG.md and CHANGELOG-Antigravity.md",
        "Check tools/release-media.mjs if README download links or preview links changed",
        "Verify with `python3 -B tools/release_cut.py check --strict-branch` and `node tools/version.mjs check`",
        f"Push verified commits to origin/{updated['releaseBranch']} and fast-forward origin/main",
    ])

    return {
        "dryRun": args.dry_run,
        "previousVersion": old_version,
        "release": updated,
        "actions": actions,
        "nextSteps": next_steps,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--json", action="store_true", dest="as_json", help="emit JSON output")
    sub = parser.add_subparsers(dest="command", required=True)

    sub.add_parser("info", help="show active release metadata, native versions and resolved QA branch")

    p_check = sub.add_parser("check", help="validate tools/release.json against project.godot, export_presets.cfg and BuildInfo.cs")
    p_check.add_argument("--strict-branch", action="store_true", help="also fail if a release/* branch mismatches tools/release.json")

    p_next = sub.add_parser("next", help="cut or transition to a new version (supports M.m, M.m.p, M.m.p.r)")
    p_next.add_argument("version", help="target version, e.g. 0.8, 0.7.1, 1.2.0.1")
    p_next.add_argument("--channel", choices=("Development", "Release"), default="Development")
    p_next.add_argument("--profile-series", help="override TrackLab-<series> profile folder (default: major.minor)")
    p_next.add_argument("--manual-qa-issue", type=int, help="GitHub issue number for manual player testing")
    p_next.add_argument("--model-review-issue", type=int, help="GitHub issue number for 3D model review")
    p_next.add_argument("--notes-path", help="override release notes path (default: docs/Release-<version>.md)")
    p_next.add_argument("--create-branch", action="store_true", help="create or switch to release/<version>")
    p_next.add_argument("--stamp", action="store_true", help="run `node tools/version.mjs stamp`")
    p_next.add_argument("--init-qa", action="store_true", help="bootstrap qa/main and qa/<version>")
    p_next.add_argument("--no-push", action="store_true", help="keep --init-qa local without pushing to origin")
    p_next.add_argument("--dry-run", action="store_true", help="preview changes without modifying files or git")

    args = parser.parse_args(argv)
    handlers = {"info": cmd_info, "check": cmd_check, "next": cmd_next}
    try:
        result = handlers[args.command](args)
    except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    if args.as_json:
        print(json.dumps(result, indent=2))
    elif args.command == "info":
        print(
            f"TrackLab {result['channel']} {result['version']} ({result['buildId']})\n"
            f"  git branch:    {result['gitBranch'] or '(detached)'}\n"
            f"  releaseBranch: {result['releaseBranch']}\n"
            f"  activeQaBranch:{' '}{result['activeQaBranch']} (version={result['qaBranch']}, main={result['mainQaBranch']})\n"
            f"  profile:       {result['profile']}\n"
            f"  native:        macOS={result['native']['shortVersion']} ({result['native']['bundleVersion']}), "
            f"Windows={result['native']['windowsVersion']}\n"
            f"  manualQaIssue: {result['manualQaIssue']}\n"
            f"  notesPath:     {result['notesPath']}"
        )
    elif args.command == "check":
        print(
            f"Release config OK: {result['channel']} {result['version']} ({result['buildId']}) · "
            f"release={result['releaseBranch']} · qa={result['qaBranch']} · mainQa={result['mainQaBranch']}"
        )
    else:
        for line in result["actions"]:
            print(f"- {line}")
        if result["nextSteps"]:
            print("Next steps:")
            for step in result["nextSteps"]:
                print(f"  [ ] {step}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

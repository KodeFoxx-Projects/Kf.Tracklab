"""Unit tests for multi-part versioning, tools/release_cut.py and tools/qa_sync.py."""
from __future__ import annotations

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import qa_sync
import release_cut


class ReleaseCutTests(unittest.TestCase):
    def test_parse_version_supports_2_3_and_4_segments(self) -> None:
        self.assertEqual(release_cut.parse_version("0.7"), (0, 7))
        self.assertEqual(release_cut.parse_version("0.8"), (0, 8))
        self.assertEqual(release_cut.parse_version("0.7.1"), (0, 7, 1))
        self.assertEqual(release_cut.parse_version("1.2.0.1"), (1, 2, 0, 1))

        for bad in ("0", "v0.7", "1.2.3.4.5", "0.70000", "0.7-rc1", "", "0.-1"):
            with self.assertRaises(ValueError, msg=f"Should reject {bad!r}"):
                release_cut.parse_version(bad)

    def test_compute_native_versions(self) -> None:
        self.assertEqual(
            release_cut.compute_native_versions("0.7", 130),
            {"shortVersion": "0.7.0", "bundleVersion": "130", "windowsVersion": "0.7.0.130"},
        )
        self.assertEqual(
            release_cut.compute_native_versions("0.7.1", 131),
            {"shortVersion": "0.7.1", "bundleVersion": "131", "windowsVersion": "0.7.1.131"},
        )
        self.assertEqual(
            release_cut.compute_native_versions("1.2.0.1", 205),
            {"shortVersion": "1.2.0", "bundleVersion": "205", "windowsVersion": "1.2.0.1"},
        )
        self.assertEqual(release_cut.default_profile_series("0.7.1"), "0.7")
        self.assertEqual(release_cut.default_profile_series("1.2.0.1"), "1.2")

    def test_resolve_qa_branch(self) -> None:
        self.assertEqual(release_cut.resolve_qa_branch("auto", git_branch="main"), "qa/main")
        self.assertEqual(release_cut.resolve_qa_branch("auto", git_branch="release/0.7"), "qa/0.7")
        self.assertEqual(release_cut.resolve_qa_branch("auto", git_branch="release/0.8"), "qa/0.8")
        self.assertEqual(release_cut.resolve_qa_branch("auto", git_branch="release/0.7.1"), "qa/0.7.1")
        self.assertEqual(release_cut.resolve_qa_branch("auto", git_branch="release/1.2.0.1"), "qa/1.2.0.1")
        self.assertEqual(
            release_cut.resolve_qa_branch("auto", git_branch="feature/tyres"),
            release_cut.load_release_config()["qaBranch"],
        )
        self.assertEqual(release_cut.resolve_qa_branch("qa/main"), "qa/main")
        self.assertEqual(release_cut.resolve_qa_branch("qa/1.2.0.1"), "qa/1.2.0.1")
        with self.assertRaises(ValueError):
            release_cut.resolve_qa_branch("qa/not-a-version")

    def test_repo_release_consistency(self) -> None:
        result = release_cut.check_consistency(release_cut.ROOT, strict_branch=False)
        self.assertTrue(result["ok"])
        self.assertEqual(result["mainQaBranch"], "qa/main")
        self.assertEqual(result["versionQaBranch"], f"qa/{result['version']}")

    def test_qa_sync_init_handover_and_promote_in_temp_repo(self) -> None:
        with tempfile.TemporaryDirectory(prefix="tracklab-qa-test-") as tmp:
            repo = Path(tmp)
            subprocess.run(["git", "init", "-b", "release/1.2.0.1"], cwd=repo, check=True, stdout=subprocess.DEVNULL)
            subprocess.run(["git", "config", "user.email", "qa-test@example.com"], cwd=repo, check=True)
            subprocess.run(["git", "config", "user.name", "QA Test"], cwd=repo, check=True)
            (repo / "tools").mkdir()
            (repo / "tools" / "release.json").write_text(
                json.dumps(
                    {
                        "schema": "tracklab-release-v1",
                        "version": "1.2.0.1",
                        "channel": "Release",
                        "profileSeries": "1.2",
                        "releaseBranch": "release/1.2.0.1",
                        "qaBranch": "qa/1.2.0.1",
                        "mainQaBranch": "qa/main",
                        "manualQaIssue": 401,
                        "modelReviewIssue": 171,
                        "previousPublishedVersion": "1.2.0",
                        "previousPublishedBuildId": "1.2.0-20270501.100000",
                        "notesPath": "docs/Release-1.2.0.1.md",
                        "timeZone": "Europe/Brussels",
                    },
                    indent=2,
                )
                + "\n",
                encoding="utf-8",
            )
            (repo / "README.md").write_text("# temp\n", encoding="utf-8")
            subprocess.run(["git", "add", "."], cwd=repo, check=True)
            subprocess.run(["git", "commit", "-m", "initial"], cwd=repo, check=True, stdout=subprocess.DEVNULL)
            sha = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()

            orig_root = qa_sync.ROOT
            orig_rc_root = release_cut.ROOT
            try:
                qa_sync.ROOT = repo
                release_cut.ROOT = repo

                # Initialize qa/main and qa/1.2.0.1
                self.assertEqual(qa_sync.main(["--branch", "qa/main", "init", "--no-push"]), 0)
                self.assertEqual(qa_sync.main(["--branch", "auto", "init", "--no-push"]), 0)

                # Post a handover on auto-resolved qa/1.2.0.1
                rc = qa_sync.main([
                    "--branch", "auto", "handover",
                    "--issue", "401",
                    "--agent", "antigravity-mac",
                    "--status", "ready-for-qa",
                    "--summary", "Hotfix 1.2.0.1 built and verified headlessly",
                    "--next", "Run Windows GPU benchmark on Zolder",
                    "--verified", "macOS arm64: 17/17 probes PASS",
                    "--no-push",
                ])
                self.assertEqual(rc, 0)

                # Privacy gate must reject local user paths in handover notes
                bad_rc = qa_sync.main([
                    "--branch", "auto", "handover",
                    "--issue", "401",
                    "--agent", "antigravity-mac",
                    "--status", "active",
                    "--summary", "Failed reading /Users/alice/PrivateTracks/secret.json",
                    "--next", "Fix path",
                    "--no-push",
                ])
                self.assertEqual(bad_rc, 1)

                # Promote verified commit to qa/main and verify catalog + receipt
                promo_rc = qa_sync.main([
                    "promote", "--sha", sha, "--no-push",
                    "--note", "Promoted verified 1.2.0.1 hotfix to main",
                ])
                self.assertEqual(promo_rc, 0)

                cat_raw = subprocess.check_output(
                    ["git", "show", "refs/heads/qa/main:catalog/versions.json"], cwd=repo, text=True
                )
                cat = json.loads(cat_raw)
                self.assertEqual(cat["versions"]["1.2.0.1"]["qaBranch"], "qa/1.2.0.1")
                self.assertEqual(cat["versions"]["1.2.0.1"]["latestPromotedSha"], sha)

                latest_md = subprocess.check_output(
                    ["git", "show", "refs/heads/qa/1.2.0.1:handovers/issue-401/LATEST.md"], cwd=repo, text=True
                )
                self.assertIn("Hotfix 1.2.0.1 built and verified headlessly", latest_md)
                self.assertIn("Run Windows GPU benchmark on Zolder", latest_md)

                # Append-only guard still blocks overwriting under commits/
                with self.assertRaises(ValueError):
                    qa_sync.commit_to_qa_branch(
                        "qa/1.2.0.1",
                        {"commits/abc1234/verify/run.json": b"{}\n"},
                        "first",
                        dry_run=False,
                        no_push=True,
                    )
                    qa_sync.commit_to_qa_branch(
                        "qa/1.2.0.1",
                        {"commits/abc1234/verify/run.json": b"{}\n"},
                        "duplicate",
                        dry_run=False,
                        no_push=True,
                    )
            finally:
                qa_sync.ROOT = orig_root
                release_cut.ROOT = orig_rc_root


if __name__ == "__main__":
    unittest.main()

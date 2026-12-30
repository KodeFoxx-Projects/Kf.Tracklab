# TrackLab Release, Versioning & Cross-PC QA Lifecycle

This document is the canonical catalog and operating procedure for TrackLab versioning, per-version and mainline QA branches (`qa/<version>` and `qa/main`), and model/developer handovers across machines.

Every AI agent (Antigravity, Codex, Cursor, Claude Code, GitHub Copilot) and human contributor (Yves, KodeFoxx) follows the same machine-readable source of truth: [`tools/release.json`](../tools/release.json).

---

## 1. Single Source of Truth: `tools/release.json`

Never hardcode the active version number (`0.7`, `0.8`, `1.2.0.1`, etc.) in scripts, workflows, or agent instructions. Read [`tools/release.json`](../tools/release.json) or run:

```bash
python3 -B tools/release_cut.py info
```

Key fields in `tools/release.json`:

| Field | Purpose | Example |
| --- | --- | --- |
| `version` | Active version (`M.m`, `M.m.p`, or `M.m.p.r`) | `"0.7"`, `"0.7.1"`, `"1.2.0.1"` |
| `channel` | Build channel (`"Development"` or `"Release"`) | `"Development"` |
| `profileSeries` | Player data folder prefix (`TrackLab-<profileSeries>/<Preview\|Release>`) | `"0.7"` (defaults to `major.minor`) |
| `releaseBranch` | Git branch for this release line | `"release/0.7"` |
| `qaBranch` | Dedicated orphan QA branch for this release line | `"qa/0.7"` |
| `mainQaBranch` | Mainline orphan QA branch + cross-version catalog | `"qa/main"` |
| `manualQaIssue` | Single GitHub issue holding manual Windows/Mac player checks | `195` |
| `modelReviewIssue` | GitHub issue tracking 3D model reviews | `171` |
| `previousPublishedVersion` | Last public stable release version | `"0.6"` |
| `previousPublishedBuildId` | Last public stable build ID | `"0.6-20261229.014648"` |
| `notesPath` | Path to release notes for this version | `"docs/Release-0.7.md"` |
| `timeZone` | Stamp timezone | `"Europe/Brussels"` |

---

## 2. Multi-Part Version Rules (2-, 3-, and 4-Part Versions)

TrackLab supports 2-part (`0.7`, `0.8`), 3-part (`0.7.1`), and 4-part (`1.2.0.1`) numeric versions (each segment `0..65535`). Both `tools/version.mjs` and `tools/release_cut.py` enforce identical mapping to native platform constraints:

| Input `version` | `buildNumber` | `buildId` | Profile Folder | macOS `CFBundleShortVersionString` / `CFBundleVersion` | Windows PE `FileVersion` / `ProductVersion` | Git Release Branch | QA Branch | Git Tag |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `0.7` | `130` | `0.7-YYYYMMDD.HHMMSS` | `TrackLab-0.7/Preview` | `0.7.0` / `130` | `0.7.0.130` | `release/0.7` | `qa/0.7` | `v0.7` |
| `0.8` | `140` | `0.8-YYYYMMDD.HHMMSS` | `TrackLab-0.8/Preview` | `0.8.0` / `140` | `0.8.0.140` | `release/0.8` | `qa/0.8` | `v0.8` |
| `0.7.1` | `135` | `0.7.1-YYYYMMDD.HHMMSS` | `TrackLab-0.7/Release` *(keeps 0.7 saves unless overridden)* | `0.7.1` / `135` | `0.7.1.135` | `release/0.7.1` | `qa/0.7.1` | `v0.7.1` |
| `1.2.0.1` | `205` | `1.2.0.1-YYYYMMDD.HHMMSS` | `TrackLab-1.2/Release` *(unless overridden)* | `1.2.0` / `205` *(exact `1.2.0.1-...` in `TrackLabBuildID`)* | `1.2.0.1` *(4 uint16 PE slots)* | `release/1.2.0.1` | `qa/1.2.0.1` | `v1.2.0.1` |

- **Profile continuity:** By default, `profileSeries` is `major.minor` so patches (`0.7.1`) and hotfixes (`1.2.0.1`) keep the player's saved circuits and telemetry intact. Pass `--profile-series <ver>` to `tools/release_cut.py next` only when a patch intentionally isolates profiles.
- **Immutability:** Never rewrite or force-push published `release/*` branches, release tags, or archived `qa/*` branches.

---

## 3. QA Branch Topology (`qa/<version>` and `qa/main`)

TrackLab keeps two kinds of privacy-gated orphan QA branches, managed exclusively through [`tools/qa_sync.py`](../tools/qa_sync.py) (which uses a temporary worktree and runs [`tools/privacy_gate.py`](../tools/privacy_gate.py) on every staged file):

1. **Per-version QA branch: `qa/<version>`** (e.g. `qa/0.7`, `qa/0.8`, `qa/0.7.1`, `qa/1.2.0.1`)
   - Stores verification summaries, GPU benchmarks, redacted screenshots, diagnostics, active work claims, and ticket handover notes for `release/<version>`.
   - Remains frozen as an audit trail after that version ships.
2. **Mainline QA & Catalog branch: `qa/main`**
   - Stores QA runs performed directly on `main`.
   - Stores promotion receipts (`commits/<sha>/promotions/<version>-<stamp>.json`) whenever a verified `release/<version>` commit is fast-forwarded to `main`.
   - Maintains the cross-version registry `catalog/versions.json` mapping every version to its `release/<version>`, `qa/<version>`, status (`active` / `released` / `archived`), manual QA issue, and latest promoted commit SHA.
   - Mirrors active cross-version handover notes when work spans releases or lands on `main`.

### Automatic Branch Resolution (`--branch auto`, default)

| Checked-out Git Branch | Resolved QA Branch |
| --- | --- |
| `main` | `qa/main` |
| `release/<version>` | `qa/<version>` |
| Feature branch or detached `HEAD` | `qa/<tools/release.json version>` |

Pass `--branch qa/main` or `--branch qa/<version>` explicitly whenever you need to target a specific branch.

### QA Branch File Layout

```text
README.md                                   # Branch purpose (updatable by init)
meta.json                                   # Branch metadata (updatable by init)
catalog/versions.json                       # [qa/main only] Cross-version registry (updatable by init/promote)
commits/<sha>/verify/<platform>-<tag>-<utc>.json       # Append-only verify.py results
commits/<sha>/bench/<platform>-<tag>-<utc>.json        # Append-only benchmark summaries
commits/<sha>/media/<platform>-<utc>-<name>.<ext>      # Append-only redacted captures
commits/<sha>/diag/<platform>-<tag>-<utc>.<ext>        # Append-only redacted diagnostics
commits/<sha>/promotions/<ver>-<utc>.json              # [qa/main] Append-only promotion receipts
claims/<area>-<agent>-<utc>.json                       # Append-only work claims
handovers/INDEX.md                                     # Live table of active ticket handovers (updatable)
handovers/issue-<N>/LATEST.md                          # Current handover note for issue #N (updatable)
handovers/issue-<N>/<utc>-<agent>.json                 # Append-only handover history
```

---

## 4. Mandatory Model / Developer Handover Protocol

Whenever any agent or developer starts or finishes work on a ticket:

### At Session Start
1. Read `tools/release.json` (or run `python3 -B tools/release_cut.py info`).
2. Read live handovers across all QA branches:
   ```bash
   python3 -B tools/qa_sync.py handover-show --all-branches
   ```
3. Check existing QA evidence and active claims for the current commit before re-running expensive tests:
   ```bash
   python3 -B tools/qa_sync.py status HEAD --all-branches
   ```
4. On Windows use `python -B` in place of `python3 -B`. Fetch all remote tips before work. Check `git status -sb`, the target branch and `git rev-parse HEAD`. Fast-forward clean branches only. Preserve uncommitted changes and coordinate any overlap with the author. Never merge a QA branch into game code.
5. Read the issue and all its comments. Use `handovers/INDEX.md` to find `issue-<N>/LATEST.md`. The timestamped JSON records retain earlier decisions. If another PC has claimed overlapping work, agree on who owns each file and test first. Example for the Windows lead on the release branch
   ```bash
   python3 -B tools/qa_sync.py claim --area windows-ci --agent codex-windows --issue 313 --status active
   ```
   A claim announces intent. It does not lock the files. Use the same area and handle with `--status done` or `--status released` when you finish or hand over. Record the original `--sha` if you have switched revisions.

### Before Ending a Session, Switching Machines, or Handing Off a Ticket
1. Verify and push code commits to `origin/release/<version>` and fast-forward `origin/main` (reading both remote tips back).
2. Update both `CHANGELOG.md` and (when working in Antigravity) `CHANGELOG-Antigravity.md`.
3. Post an updated handover note on the active QA branch (`qa/<version>` and, when promoted to `main`, record promotion on `qa/main`):
   ```bash
   python3 -B tools/qa_sync.py handover \
     --issue 313 \
     --agent antigravity-mac \
     --status ready-for-qa \
     --summary "Short factual summary of what shipped and was verified" \
     --verified "macOS arm64: 17/17 headless probes PASS, C# suites PASS" \
     --next "Wait for CI run green, then run Windows GPU benchmark on Zolder" \
     --ref "tools/release.json"
   ```
4. When fast-forwarding `release/<version>` to `main`, record the promotion on `qa/main`:
   ```bash
   python3 -B tools/qa_sync.py promote --sha HEAD --note "Synced verified checkpoint to main"
   ```
5. Post matching evidence on the GitHub issue itself so GitHub and the QA branch stay aligned.

Use the tested **commit SHA** even when two builds show the same version. Separate Windows, Mac, headless, display and listening results. Include a reproducible next step, blockers and the owner of any remaining hardware check. Keep personal paths, names, raw logs, previews and private circuits local. A promotion receipt describes which code reached main. It cannot certify a passing test. Check `linkedArtifacts` and the underlying evidence.

Read back both remote tips and run `handover-show --all-branches` and `status HEAD --all-branches` again. If a simultaneous edit stops an update, fetch and read the new note before preparing a combined update. Use `--dry-run` for a rehearsal. `--no-push` creates real local commits. Review those commits before publishing. If the remote is an ancestor, a normal fast-forward push of the reviewed QA branch preserves them. If histories diverge, keep the local commits on a separate backup branch, reconcile the records with the other owner and reapply missing evidence through the helper against a fresh remote checkout. Never force-push or overwrite a newer index.

---

## 5. Cutting a Next Version (`0.7 → 0.8`, `0.7 → 0.7.1`, `1.2.0 → 1.2.0.1`)

Always start from the verified commit on `main` (or from the published tag when cutting a hotfix such as `0.7.1` or `1.2.0.1`):

1. **Preview the transition (dry-run):**
   ```bash
   python3 -B tools/release_cut.py next 0.8 --channel Development --create-branch --stamp --init-qa --dry-run
   # Or for a hotfix / 4-part version:
   python3 -B tools/release_cut.py next 1.2.0.1 --channel Release --dry-run
   ```
2. **Apply the cut** after fetching branches and tags and checking for a clean tree. Check the planned profile series and manual QA issue. The dry run previews the plan. The actual command creates the local release branch, updates metadata and stamps, and `--init-qa` can push both QA branches. Publishing the game is a separate step.
   ```bash
   python3 -B tools/release_cut.py next 0.8 \
     --channel Development \
     --create-branch \
     --stamp \
     --init-qa
   ```
   *(If `node` is not installed on the current host, omit `--stamp` and run `node tools/version.mjs stamp` on a host with Node.)*
3. **Create the release's manual QA issue on GitHub** (one per version line, like `#195` for `0.7`), then record its issue number in `tools/release.json` (`manualQaIssue`).
4. **Scaffold release docs and changelogs:**
   - Create `docs/Release-<version>.md` (matching `notesPath` in `tools/release.json`).
   - Add a new section in `CHANGELOG.md` and `CHANGELOG-Antigravity.md`.
   - Check `tools/release-media.mjs` if README download or preview links change.
5. **Validate everything before pushing:**
   ```bash
   python3 -B tools/release_cut.py check --strict-branch
   node tools/version.mjs check
   python3 -B tools/release_cut_test.py
   python3 -B tools/check_archives_test.py
   python3 -B tools/privacy_gate_test.py
   ```
6. **Publish to remotes & seed the initial handover:**
   - Push `origin/release/<version>` (and fast-forward `origin/main` when advancing the mainline series; keep hotfix branches separate if `main` has already moved ahead).
   - Confirm `qa/main` (`catalog/versions.json`) and `qa/<version>` are pushed (`python3 -B tools/qa_sync.py list-branches`).
   - Record an initial handover note on `qa/<version>` for the first ticket so the next agent or developer can pick up seamlessly.

## 6. Cleanup after a handover

Close only the players, editors and Blender processes you started. Check their PIDs and executable paths. Preserve other sessions, personal profiles, logs, benchmarks, unfinished edits, stashes and test previews.

Run `python -B tools/clean.py` to preview recognized capture scratch at least 24 hours old. Review the list before repeating the same command with `--apply`. The optional `--builds` flag includes empty abandoned export staging directories. The optional `--tpz` flag checks the pinned template archive and extracted templates before offering to remove the redundant archive. These flags do not authorize a general purge of Builds or .tools.

Treat orphan QA branches as shared history. Refresh the index and latest note through the helper, keep timestamped records and close your claim. Never delete evidence to tidy a list. For a failed temporary worktree cleanup, inspect `git worktree list` and that worktree's status. Remove only your own confirmed disposable worktree by exact path after preserving any edits.

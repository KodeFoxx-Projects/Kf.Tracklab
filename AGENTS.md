# TrackLab development

Read [`tools/release.json`](tools/release.json) (or run `python3 -B tools/release_cut.py info`) at the start of every session to confirm the active version, release branch (`release/<version>`), QA branches (`qa/<version>` and `qa/main`), and manual testing issue. Use `manualQaIssue`, `modelReviewIssue` and `notesPath` from that file for the active checklists and plan. Keep `main` in sync with verified changes. Leave published branches, tags and archived QA branches intact. Use an isolated test profile for probes and keep personal circuit files, telemetry, local map references, logs and credentials out of commits. Use `logging.md` for local run diagnostics. Confirm Windows behaviour on Windows before claiming a Windows playtest.

## Unreal player and Godot authoring

Develop the Unreal player for Windows x64 first and macOS alongside it. Use Blender for detailed models. Use Godot for historical comparisons only. When porting player or editor behaviour, trace the original input, simulation and presentation code from the tag named by `previousPublishedVersion`. Run the earlier game periodically in a disposable profile, especially for the Workshop. Record the original behaviour and captures in the relevant issue before integration, then repeat the interaction in Unreal. Identify the source revision, build type, any input harness, differences and remaining gaps. Share the comparison with the team. Keep Godot out of the Unreal player and build. Use the visual fidelity of Forza Horizon as seen in 2025 as the quality reference for every original TrackLab asset, including people, scenery and equipment. An 8/10 review is provisional. Target at least 9.5/10 in real gameplay. Follow the active release plan for matched views, in-motion comparisons and platform measurements. Keep Unreal MCP optional and local to the editor. Share terrain and scenery across each venue’s layouts. Keep asset acquisitions at €0 and document sources and rights.

For every player-facing change, apply the [gameplay and visual review](docs/Unreal-Feature-Matrix.md#whole-session-review). Compare the same action and return path in the previous stable game. Check the affected camera and HUD at speed, show what the player can still see, and report visual defects and timing separately. Keep the 9.5 minimum per category and aim for 9.8. Link the review in the active release plan. Do not mark an untested view complete.

## Version lifecycle, QA branches and model handovers

Follow [the release and QA lifecycle guide](docs/Release-and-QA-Lifecycle.md) for all version transitions, cross-PC QA artifacts and model handovers.

- **Single source of truth:** Never hardcode release version numbers in scripts, CI or rules. Version metadata (`M.m`, `M.m.p`, or `M.m.p.r`, e.g. `0.7`, `0.8`, `0.7.1`, `1.2.0.1`) lives in `tools/release.json` and is validated by `python3 -B tools/release_cut.py check` and `node tools/version.mjs check`.
- **Cutting a new version:** Use `python3 -B tools/release_cut.py next <version>` (supports 2-, 3- and 4-part versions) to update `tools/release.json`, create `release/<version>`, stamp native macOS/Windows versions, and bootstrap both `qa/<version>` and `qa/main` (`catalog/versions.json`).
- **QA branches for every version and `main`:** Every release line has its own privacy-gated orphan branch `qa/<version>`, and `main` has `qa/main` (which also holds `catalog/versions.json` and promotion receipts). Always sync via `tools/qa_sync.py` (auto-resolves `main` → `qa/main`, `release/<ver>` → `qa/<ver>`). Never commit unredacted logs, private tracks or local paths; `tools/privacy_gate.py` enforces this automatically.
- **Model & developer handovers:** At session start, run `python3 -B tools/qa_sync.py handover-show --all-branches` and `python3 -B tools/qa_sync.py status HEAD --all-branches` to see what another PC or model already verified. Before ending a session or handing off a ticket, update the handover note with `python3 -B tools/qa_sync.py handover --issue <N> ...` (and run `tools/qa_sync.py promote` when syncing `release/<version>` to `main`) so the next model (Antigravity, Codex, Cursor, Claude, Copilot) or human (Yves, KodeFoxx) can pick up with zero guesswork.

## YAGNI and verification

These rules apply to every model and team on Windows and macOS.

- Track the process IDs and launch paths of TrackLab players and Godot test instances you start. Close them promptly when each probe or capture finishes, including on failure, and verify they exited. Preserve the player's own sessions and unrelated editor work.
- Solve the current problem with the smallest clear change. Avoid speculative abstractions, unrelated cleanup and tooling detours unless they unblock the work. Use type safety where it prevents invalid states or catches mistakes. Propose bold ideas when the benefit is concrete and explain how to measure it.
- Prove every fix. Reproduce the problem where possible and repeat the same scenario after the change. Matched before-and-after captures, redacted measurements or a focused reproduction are valid evidence. Record what changed, the setup, the result and any limits in the issue.
- Start with existing checks. Use temporary scripts, probes or tests for one-off verification. Preserve the evidence, then delete those temporary files and remove diagnostic hooks before committing.
- **Zero new permanent tests is normal.** Commit a regression test only when it catches a realistic failure that types, lint and existing coverage miss. Keep it small and deterministic. Add it to CI only when the recurring protection justifies the runtime and maintenance cost.
- Save time and tokens across agents. Share verified results, read relevant changes and rerun checks when the code, environment or risk warrants it.

## Godot and Codex

On macOS, use headless probes wherever possible. Before any direct windowed Godot launch, source `tools/env.sh` and run `require_godot_display` in the same execution context. If it fails, do not start a graphical process there. Use an approved desktop session for display checks. A failed AppKit registration can abort before the first Godot log line. Compare the native crash thread and timestamp with the probe PID, engine log and session exit before attributing a crash to the game. See [launch diagnostics](logging.md#macos-startup-and-shutdown).

For engine, UI or gameplay checks, prefer the [local Godot MCP tools](docs/Godot-MCP.md) when a listed probe covers the change. Check `godot_project` first. Build the Debug assembly and import assets after changes, then use `godot_probe` with the matching check. Report the build and separate headless evidence from display, sound and hardware tests. Use the existing scripts for unsupported checks or if MCP is unavailable. No MCP dependency belongs in the player, export or CI.

On a new development checkout, check `codex mcp get tracklab_godot`. If absent, run `python3 -B tools/godot_mcp.py --setup` on macOS or `python -B tools/godot_mcp.py --setup` on Windows. Preserve existing settings. Keep machine-specific paths local. Reopen Codex to pick up a new registration.

## Blender and Codex

At the start of interactive game development on any developer machine, including Windows and macOS, ensure a local Blender session and Codex MCP bridge are available. Run the matching launcher from the repository root. It installs missing tools and starts Blender if the add-on is unavailable.

- Windows PowerShell — `.\tools\blender\setup.ps1`
- macOS Terminal — `bash tools/blender/setup.sh`

Check [the authoring guide](tools/blender/README.md) for prerequisites, paths and troubleshooting. A new Codex registration takes effect after restarting Codex. Reuse an existing session only when it is safe for the current asset. Leave unrelated work open and unsaved edits untouched. Keep the listener local and telemetry off.

On Windows and macOS, note which Blender sessions are already open before launching the bridge. When authoring is finished, close the Blender sessions started for TrackLab and verify they have exited. Preserve unrelated sessions and unsaved user work. If edits prevent safe closure, tell Yves which session remains open.

Keep Blender, MCP, Python authoring sources and .blend files outside the game. Commit the GLB and Godot import metadata under Assets, along with reproducible sources in tools/blender. Player launches, ordinary builds and CI must remain independent of this optional setup.

Use Blender for assets that need a smooth silhouette or detailed form. Review curved bodywork, roofs, arches, glass and wheel openings from the garage, chase and TV cameras. Improve existing models when the comparison reveals blocky forms. Keep paint channels, sponsor surfaces, damage, lighting and animations intact. Check triangle counts, draw calls and frame times at full and reduced detail before adopting a replacement. Track this work in the active model review.

## Team updates on every development machine

When Yves asks to swarm, split the release into independent areas, name the owners, agree shared interfaces and review their changes together. Assign available agents to remaining tasks or independent verification while useful work remains. The lead integrates, tests and publishes to the requested branch.

In every TrackLab session on Windows and Mac, use the following nested bullet format for progress updates and the final status. During active work update roughly every minute and at milestones. Give the actual agent or team name, including the lead. Only list people or agents doing the work.

- Overall <version> progress 8/60 (13%) — current work and blockers
  - `windows_qa`: Verified 120/120 images. Describe the finding and next step.
  - `runtime`: Verified 5/5 workflow tests. Describe the finding and next step.
  - `suites`: Verified 41/41 records. Describe the finding and next step.
  - `root` (lead): Integration, verification and push status.
  - Open tickets: Each open issue number and its verified percentage.
  - Next: The specific open work the team plans to tackle next.

The numbers and names above are examples. Use live counts from all scoped GitHub issues and their comments. Include each open issue’s verified count and percentage in the update, compactly if needed. Count transferred player tests once and leave them unchecked until verified. Explain any denominator change. Keep checklist progress separate from issue closure and automated test totals.

- Show the release number and percentage with its denominator, such as closed issues out of total scoped issues. Explain changes to scope.
- Give each agent or team its own bullet with its name, task, percentage or verified check count, findings and next action. Label estimates as estimates. Identify completed work and how the lead integrated it.
- Include the lead’s work, tests run, branch pushes and remaining blockers. Keep engineering evidence in the relevant release issue and hands-on results in the active manual QA issue.

## GitHub progress

Read the live issue and all its comments before working on it. During longer sessions, refresh the release threads at checkpoints and before publishing. Compare new player feedback with the code and the original workflow. Record each new requirement in its issue and link dependencies, including workshop and recovery changes. Report which comments were addressed and which remain open.

Reference the relevant issue numbers in each commit. At each verified checkpoint, push the source and update the issue with the version, commit, what changed, test results and links to privacy-reviewed evidence. Distinguish editor, packaged player and reference material. State which checkpoint a downloadable preview contains.

The minimum production review score is 9.5/10 for visuals, models, audio, gameplay and usability. Aim for 9.8/10 across all of them. Record the setup, comparison, observed gaps and reasons for each score. Leave unreviewed areas unscored. Use listening evidence for audio and motion evidence for animation. Passing automation alone does not establish a quality score.

When a new bug surfaces, check existing issues first. Update the matching issue or file a new bug for the active release with the affected build, observed and expected behaviour, reproduction steps and redacted evidence. Record the priority, link related tests and distinguish confirmed facts from suspected causes. Include the issue in the release totals.

Push each verified checkpoint to `origin/release/<version>` (from `tools/release.json`), then fast-forward `origin/main` to that same tested commit and record the promotion on `qa/main` via `tools/qa_sync.py promote`. Read both tips back. If either has advanced independently, integrate the new work and verify again before syncing. Respect branch protection and use a pull request where required. Do this throughout the session so work can continue on another machine. Fetch and integrate concurrent changes without force-pushing. Report any unpublished work and the reason it is pending.

Before closing an issue, read its live description and every comment. Check for additional task lists in both. Update each original checklist, including follow-up lists in comments, and read back the changed entries. Check each verified item in the body, preserving the author's wording and unrelated edits. Leave partial or untested work unchecked. For a hardware check, link the outstanding item to the current release testing issue and specify the device, setup and expected result.

Before ticking any boxes or closing an issue, post a comment naming what shipped, including the individual models, layouts or settings, the commit, checks run, evidence and any outstanding work. Do this for partial progress too. Reopen or keep the issue open when implementation is missing. Read the issue back to verify its state and checklist. Apply this on every development machine.

Include a captioned gallery in visual progress updates throughout the issue. Show matching before and after views where available. For vehicles include the garage, cockpit, chase and TV views. For motion include the approach, action and recovery where possible. Label reference material, development captures and exported player screenshots separately. State the build, platform, actual resolution and settings. Put longer comparisons in collapsible sections.

Use a disposable profile and review each image for private content. Exclude private maps, player names, local paths and logs. Run `python -B tools/qa_sync.py push-media <files> --sha <code-commit> --caption "<setup>"` and link to the immutable QA commit with descriptive alt text. Verify the images load. For timing, sound or other behaviour that a still cannot establish, include a redacted measurement or trace. Close completed issues once the evidence is verified and explain why the issue is ready to close.

### Changelogs

Keep [CHANGELOG.md](CHANGELOG.md) as the general release and development changelog for TrackLab. Maintain a separate [CHANGELOG-Antigravity.md](CHANGELOG-Antigravity.md) for work carried out with Gemini in Antigravity, recording the issues addressed, design decisions, verification checks and evidence. Keep both changelogs in sync and push them alongside every verified checkpoint on `release/<version>` and `main`.

### Windows handoff on every development machine

Keep engineering evidence on the relevant issue. Use the active manual QA issue as the single player-testing checklist for Windows and Mac. Move hands-on items into it with source links and stable test IDs. Link back from the original issue, preserve the requested test and report its status. Keep unresolved defects, automated tests and profiling work with engineering. Use this split for the handoff instructions below.

Before implementation, sort new feedback into the relevant release issues, preserve the original requests and reread the updated tasks and comments. Keep one hands-on QA checklist per release. Give the tester the exact build, commit, setup, linked source issues, hardware, repeatable steps, expected result and a place to record a failure.

When implementation and local verification are complete and only Windows gameplay or hardware checks remain, move those pending checks to the active manual QA issue. Keep them unchecked there and link back to each original. Replace each transferred source checkbox with a labelled link describing what was moved. Record the transfer, checked work, proof and outstanding tests in the source issue, then close the completed implementation issue. Read both sides back. Do not mark an unperformed test as passed. Leave unresolved defects or incomplete changes open, and reopen the relevant issue on regression.

Include an in-engine screenshot or a short redacted measurement when it helps review a visual or performance change. Use fixed commit links and isolated profiles. Never attach a private screenshot underlay, raw log, player trace or machine path. Include the build and platform in written results. Keep Mac, GitHub Actions and hands-on Windows evidence separate.

During an extended development session, aim to publish a verified checkpoint every 30–45 minutes. Keep the README current with player-visible changes, ticket links and the difference between source and downloadable builds. Publish a Windows preview only after the clean package, privacy and extracted-player checks pass.

## Desktop menus in every release

When reviewing any issue that adds a driving overlay, compare visibility with the timing tower in `Editor/Timing.cs`. Keep the road, mirrors, braking markers and other vehicles visible. Use compact translucent backgrounds for routine hints, stronger contrast for timing and warnings, and solid panels for focused menus and confirmations. Check light and dark scenery at both target resolutions. Record a matched view on the relevant issue.


Review [sound and interface sources](docs/Sound-and-interface.md) for all changes to menus, editor tools, driving, replay and presentation. Check the existing mix and interface first, then compare reusable resources including ccMixter. Record the individual asset, licence, credit, edits and where it plays. Verify short cues at several volumes, loss of focus, mute, overlapping effects and clear radio speech. Separate mixer measurements from listening tests.

TrackLab is a desktop game. Windows is the primary target and macOS is supported. Do not plan mobile versions. Carry this through 0.4, 0.5, 0.6 and every later release.

- Treat usability as part of feature development. Preserve access to existing settings, explanations, saved data and simulation systems. If a page becomes crowded, group related actions and disclose detail on request.
- Make menus, dropdowns, tabs, colour controls and long lists operable with a keyboard alone, gamepad, mouse and trackpad. Keep focus visible, restore it on Back, and avoid requiring hover, drag or a scroll wheel as the only way to choose a value.
- Test the changed flows, cancellation, input switching and adjacent screens at 960 × 600, fullscreen and high display scaling. Follow [the desktop interaction checklist](docs/Desktop-UX.md). Apply the verification rules above and record actual hardware evidence separately.

Use [the rendering review](docs/Rendering-review.md) and [Prompting Atlas graphics terminology](https://promptingatlas.com/fields/graphics) when planning future visual features. Check actual renderer support and compare matched scene timings before recommending settings. Keep the in-game benchmark within one minute.

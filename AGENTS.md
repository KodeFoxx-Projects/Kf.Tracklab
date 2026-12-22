# TrackLab development

Work on `release/0.4` for the Windows x64 and universal macOS release. Use an isolated test profile for probes and keep personal circuit files, telemetry, local map references, logs and credentials out of commits. Use `logging.md` for local run diagnostics. Confirm Windows behaviour on Windows before claiming a Windows playtest.

## Blender and Codex

At the start of interactive game development on any developer machine, including Windows and macOS, ensure a local Blender session and Codex MCP bridge are available. Run the matching launcher from the repository root. It installs missing tools and starts Blender if the add-on is unavailable.

- Windows PowerShell — `.\tools\blender\setup.ps1`
- macOS Terminal — `bash tools/blender/setup.sh`

Check [the authoring guide](tools/blender/README.md) for prerequisites, paths and troubleshooting. A new Codex registration takes effect after restarting Codex. Reuse an existing session only when it is safe for the current asset. Leave unrelated work open and unsaved edits untouched. Keep the listener local and telemetry off.

Keep Blender, MCP, Python authoring sources and .blend files outside the game. Commit the GLB and Godot import metadata under Assets, along with reproducible sources in tools/blender. Player launches, ordinary builds and CI must remain independent of this optional setup.

Use Blender for assets that need a smooth silhouette or detailed form. Review curved bodywork, roofs, arches, glass and wheel openings from the garage, chase and TV cameras. Improve existing models when the comparison reveals blocky forms. Keep paint channels, sponsor surfaces, damage, lighting and animations intact. Check triangle counts, draw calls and frame times at full and reduced detail before adopting a replacement. Track this work in the release model review, currently #171.

## Team updates on every development machine

When Yves asks to swarm, split the release into independent areas, name the owners, agree shared interfaces and review their changes together. Assign available agents to remaining tasks or independent verification while useful work remains. The lead integrates, tests and publishes to the requested branch.

During active work give short **bullet-point updates** roughly every minute and at milestones. This applies to every release and every development machine, even when work moves between Windows and Mac.

- Show the release number and percentage with its denominator, such as closed issues out of total scoped issues. Explain changes to scope.
- Give each agent or team its own bullet with its name, task, percentage or verified check count, findings and next action. Label estimates as estimates. Identify completed work and how the lead integrated it.
- Include the lead’s work, tests run, branch pushes and remaining blockers. Distinguish automated results from Windows hands-on checks. Put the latter in the release testing issue, currently #189.

## GitHub progress

Before closing an issue, read its live description and every comment. Check for additional task lists in both. Update each original checklist, including follow-up lists in comments, and read back the changed entries. Check each verified item in the body, preserving the author's wording and unrelated edits. Leave partial or untested work unchecked. For a hardware check, link the outstanding item to the current release testing issue and specify the device, setup and expected result.

Post a short comment naming what shipped, including the individual layouts or settings, the commit, the checks run and any outstanding work. Reopen or keep the issue open when implementation is missing. Read the issue back to verify its state and checklist. Apply this on every development machine.

For a visual change, consider adding an in-game screenshot to the GitHub comment or closing note. Prioritise new models, track designs, menus and effects where seeing the result helps someone review it later. Link to the exact commit’s image with descriptive alt text and the tested settings. Use a disposable profile. Exclude private maps, player names, local paths and logs. A screenshot is optional for routine fixes.

### Windows handoff on every development machine

Before implementation, sort new feedback into the relevant release issues, preserve the original requests and reread the updated tasks and comments. Keep a single Windows build and hands-on QA issue per release. For 0.4, [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189) supersedes #170. Give the tester the exact build, commit, setup, linked source issues, hardware, repeatable steps, expected result and a place to record a failure.

When implementation and local verification are complete and only Windows gameplay or hardware checks remain, move those pending checks to the Windows QA issue. Keep them unchecked there and link back to each original. Replace each transferred source checkbox with a labelled link describing what was moved. Record the transfer, checked work, proof and outstanding tests in the source issue, then close the completed implementation issue. Read both sides back. Do not mark an unperformed test as passed. Leave unresolved defects or incomplete changes open, and reopen the relevant issue on regression.

Include an in-engine screenshot or a short redacted measurement when it helps review a visual or performance change. Use fixed commit links and isolated profiles. Never attach a private screenshot underlay, raw log, player trace or machine path. Include the build and platform in written results. Keep Mac, GitHub Actions and hands-on Windows evidence separate.

## Desktop menus in every release

TrackLab is a desktop game. Windows is the primary target and macOS is supported. Do not plan mobile versions. Carry this through 0.4, 0.5, 0.6 and every later release.

- Treat usability as part of feature development. Preserve access to existing settings, explanations, saved data and simulation systems. If a page becomes crowded, group related actions and disclose detail on request.
- Make menus, dropdowns, tabs, colour controls and long lists operable with a keyboard alone, gamepad, mouse and trackpad. Keep focus visible, restore it on Back, and avoid requiring hover, drag or a scroll wheel as the only way to choose a value.
- Test the changed flows, cancellation, input switching and adjacent screens at 960 × 600, fullscreen and high display scaling. Follow [the desktop interaction checklist](docs/Desktop-UX.md). Add repeatable checks where practical and record the actual hardware evidence separately.

Use [the rendering review](docs/Rendering-review.md) and [Prompting Atlas graphics terminology](https://promptingatlas.com/fields/graphics) when planning future visual features. Check actual renderer support and compare matched scene timings before recommending settings. Keep the in-game benchmark within one minute.

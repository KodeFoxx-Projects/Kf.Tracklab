# TrackLab development

Work on `release/0.4` for the Windows preview. Use an isolated test profile for probes and keep personal circuit files, telemetry, local map references, logs and credentials out of commits. Use `logging.md` for local run diagnostics. Confirm Windows behaviour on Windows before claiming a Windows playtest.

## Blender and Codex

At the start of interactive game development on any developer machine, including Windows and macOS, ensure a local Blender session and Codex MCP bridge are available. Run the matching launcher from the repository root. It installs missing tools and starts Blender if the add-on is unavailable.

- Windows PowerShell — `.\tools\blender\setup.ps1`
- macOS Terminal — `bash tools/blender/setup.sh`

Check [the authoring guide](tools/blender/README.md) for prerequisites, paths and troubleshooting. A new Codex registration takes effect after restarting Codex. Reuse an existing session only when it is safe for the current asset. Leave unrelated work open and unsaved edits untouched. Keep the listener local and telemetry off.

Keep Blender, MCP, Python authoring sources and .blend files outside the game. Commit the GLB and Godot import metadata under Assets, along with reproducible sources in tools/blender. Player launches, ordinary builds and CI must remain independent of this optional setup.

## Team updates on every development machine

When Yves asks to swarm, split the release into independent areas, name the owners, agree shared interfaces and review their changes together. Assign available agents to remaining tasks or independent verification while useful work remains. The lead integrates, tests and publishes to the requested branch.

During active work give short **bullet-point updates** roughly every minute and at milestones.

- Show the release number and percentage with its denominator, such as closed issues out of total scoped issues. Explain changes to scope.
- Give each active agent a bullet with its task, progress against concrete checks, findings and next action. Identify completed work and how the lead integrated it.
- Include the lead’s work, tests run, branch pushes and remaining blockers. Distinguish automated results from Windows hands-on checks. Put the latter in the release testing issue, currently #170.

## GitHub progress

Before closing an issue, read its live description and update its original task list. Check each verified item in the body, preserving the author's wording and unrelated edits. Leave partial or untested work unchecked. For a hardware check, link the outstanding item to the release testing issue and specify the device, setup and expected result.

Post a short comment naming what shipped, including the individual layouts or settings, the commit, the checks run and any outstanding work. Reopen or keep the issue open when implementation is missing. Read the issue back to verify its state and checklist. Apply this on every development machine.

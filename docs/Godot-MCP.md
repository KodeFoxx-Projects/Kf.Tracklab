# Godot checks in Codex

Use this optional bridge when a change needs a repeatable run of the actual C# game. Most of the scene is assembled by `Studio.cs` at runtime. Looking at `Main.tscn` alone misses the menus and driving systems.

For live scene inspection, consider [OREBRON's editor bridge](https://github.com/OREBRON/godot-mcp). For C# script introspection, evaluate [blentz/godot-mcp](https://github.com/blentz/godot-mcp) against our pinned .NET build first. Neither external server is required here.

## Set up one checkout

Install Python 3.9 or newer, Codex CLI and the [source build prerequisites](../README.md#run-from-source). From the repository root, build and import once with the smoke command for your platform. Repeat after changing C# or assets.

| Platform | Register the project tools |
| --- | --- |
| macOS | `python3 -B tools/godot_mcp.py --setup` |
| Windows | `python -B tools/godot_mcp.py --setup` |

The setup creates a local, Git-ignored `.codex/config.toml` with absolute paths. If a config already exists it prints the section to merge and leaves your file alone. Use `codex mcp get tracklab_godot` from this checkout to verify the command. Open a new Codex session in the trusted checkout. If you move it, update the paths. To disconnect, remove only the `[mcp_servers.tracklab_godot]` section.

The server looks for the Godot .NET executable in `GODOT`, the same local `.tools` location as the preview scripts, then `godot` on PATH. If your desktop app has a different PATH, add `env = { GODOT = 'absolute path to the executable' }` inside the server section. Use the console executable on Windows.

## Pick the smallest useful check

Ask Codex to run `godot_project` and report the editor version, build ID and Debug assembly status. Then ask for `godot_probe` with one of these names.

| Probe | Use it for |
| --- | --- |
| `smoke` | Launch and basic circuit editor behavior |
| `keyboard`, `gamepad` | Keyboard navigation or simulated controller input |
| `intro-controls`, `loading` | Opening controls, loading transitions and audio handoff |
| `session` | AI speed cycling through 20×, takeover and session controls |
| `scene-lab` | Kyalami live driving, rain clearing over wet tarmac, pinned road, F8 mark, F9 and AI handback |
| `pit-crew` | Pit service behavior |
| `tyre` | Check rolling, kerb, grass, gravel, scrub, stopped contact and mute through the tyre limiter |
| `engine` | Compare engine loops and levels across classes |
| `incident-audio` | Record service, rain, release, impact, pause and replay at 1× and 8×. Allow several minutes. All audio probes use Dummy and cannot test your speakers. |
| `autosave` | Queue an editor and race snapshot, supersede with a manual save, check focus changes, private previews, failure, retry and shutdown |
| `landscape` | Generate 20 previews, recover a seed, cancel safely, accept from the editor and undo a terrain stroke |
| `hotlap-setup` | Weather, tyre and starting conditions, session modes and navigation |

### Run the same checks from a terminal

For combined physics and editor checks, see [the compact Debug runner](../tools/README.md). The `flyover` check covers shot timing, cue selection, skips and pit handoff.

After building Debug and importing assets, run `python -B tools/godot_mcp.py --check landscape hotlap-setup keyboard gamepad smoke loading` from the checkout. Use `python3` on macOS. Pick one or more probe names from the table. The command stops at the first failure and shares the same build freshness check, isolation and cleanup as MCP. No running Codex session is required.

The [server](../tools/godot_mcp.py) uses [MCP over standard input and output](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports). No listener, editor add-on or Python packages are needed. It accepts fixed checks only. Each runs in a fresh headless process through the same [probe runner](../tools/check_archives.py) used for package verification. It checks the runtime build ID, engine diagnostics, success marker and clean shutdown. Temporary logs and saves are deleted on exit.

For a failure, repeat the corresponding [preview command](../README.md#run-from-source) with a fresh log and append e.g. `--loading-probe` after `--smoke`. Follow [logging.md](../logging.md) for private local review. Use a real display for visuals and frame pacing, speakers for audio and a physical controller for device checks. This bridge does not modify a running editor or a player's game.

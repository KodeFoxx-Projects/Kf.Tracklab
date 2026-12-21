# Authoring assets with Blender

The Windows game and Godot builds use exported GLB meshes. These launchers are for a developer who wants Codex and Blender connected while authoring. Install the Codex CLI first and run the matching command from the repository root.

**Windows PowerShell** uses WinGet for missing Blender and uv installations.

```powershell
.\tools\blender\setup.ps1
```

**macOS** uses Homebrew if Blender or uv is missing. To use a nonstandard installation, set `BLENDER_BIN` to the Blender executable.

```bash
bash tools/blender/setup.sh
```

The launchers use [uv](https://docs.astral.sh/uv/getting-started/installation/) with Python 3.12 to install [mcp-for-blender 2.7.0](https://pypi.org/project/mcp-for-blender/2.7.0/) in a dedicated environment. On Windows this lives under `%LOCALAPPDATA%\TrackLab\BlenderMCP`. On macOS it lives under `~/Library/Application Support/TrackLab/BlenderMCP`. They copy the bundled add-on to the current Blender version’s user scripts folder and register a [Codex MCP server](https://developers.openai.com/codex/mcp/) called `blender`.

Restart Codex after first registration. Rerun the same command after closing Blender. If the add-on is running, setup checks its version and privacy setting. Otherwise setup opens a dedicated factory session with the add-on enabled. A conflicting Codex entry, changed add-on or unrelated listener stops setup. Inspect `codex mcp get blender` locally and preserve any custom settings.

The add-on can execute Python in Blender. Keep it on `127.0.0.1:9876` with telemetry disabled, use it for trusted work and close the dedicated Blender window when finished. Do not publish this port.

See [the Heathrow jet](Heathrow/README.md) for an example of a repeatable background export that also works independently of MCP.

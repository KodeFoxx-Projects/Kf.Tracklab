# TrackLab on Unreal Engine for desktop

Open [TrackLab.uproject](../Unreal/TrackLab.uproject) with UE 5.9. Run the commands below from the repository root in an interactive desktop session. Windows x64 is primary. Build macOS locally on a Mac. Godot remains a separate authoring tool.

The [Editor target](../Unreal/Source/TrackLabEditor.Target.cs) builds the module used by Unreal Editor and the [uncooked game](https://dev.epicgames.com/documentation/en-us/unreal-engine/running-unreal-engine) below. The [Game target](../Unreal/Source/TrackLab.Target.cs) builds native player code. A [standalone package](https://dev.epicgames.com/documentation/en-us/unreal-engine/build-configurations-reference-for-unreal-engine) also needs cooked content. The current [startup map](../Unreal/Config/DefaultEngine.ini) is the engine's empty Entry level. Expect a diagnostics overlay over an empty scene.

## Windows x64

Install [Game development with C++](https://dev.epicgames.com/documentation/en-us/unreal-engine/setting-up-visual-studio-development-environment-for-cplusplus-projects-in-unreal-engine) and the Windows SDK. For VS 2022 use 17.14 with MSVC 14.44.35211 or later in the 14.44 series. For VS 2026 use 14.50.35723 or later in the 14.50 series. Avoid MSVC 14.51. Prefer SDK 10.0.26100.0.

Set `UE_ROOT` to the local UE 5.9 installation directory containing `Engine`. Run in PowerShell.

```powershell
$engine = Join-Path $env:UE_ROOT 'Engine'
$project = (Resolve-Path 'Unreal\TrackLab.uproject').Path
$build = Join-Path $engine 'Build\BatchFiles\Build.bat'
& $build TrackLabEditor Win64 Development "-Project=$project" -WaitMutex
if ($LASTEXITCODE) { throw 'Editor build failed' }
& $build TrackLab Win64 Development "-Project=$project" -WaitMutex
if ($LASTEXITCODE) { throw 'Game build failed' }
$profile = Join-Path $env:TEMP ("TrackLab-" + [guid]::NewGuid())
& (Join-Path $engine 'Binaries\Win64\UnrealEditor.exe') $project -game -windowed -ResX=1280 -ResY=800 "-UserDir=$profile" -TrackLabDiagnostics
```

## macOS

Use [Epic's recommended Xcode 26.1.1](https://dev.epicgames.com/documentation/en-us/unreal-engine/macos-development-requirements-for-unreal-engine). [Apple lists macOS 15.6 through 26.x](https://developer.apple.com/xcode/system-requirements) for that toolchain. Epic flags Xcode 26.4 as incompatible. Select the full Xcode installation and ensure the Metal toolchain is installed. Set `UE_ROOT` as above and run in Terminal.

```bash
set -e
xcodebuild -version
xcrun --find metal
engine="${UE_ROOT:?Set UE_ROOT to the installation directory}/Engine"
project="$PWD/Unreal/TrackLab.uproject"
bash "$engine/Build/BatchFiles/Mac/Build.sh" TrackLabEditor Mac Development "-Project=$project" -WaitMutex
bash "$engine/Build/BatchFiles/Mac/Build.sh" TrackLab Mac Development "-Project=$project" -WaitMutex
profile="$(mktemp -d)"
"$engine/Binaries/Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor" "$project" -game -windowed -ResX=1280 -ResY=800 "-UserDir=$profile" -TrackLabDiagnostics
```

Verify the architecture of each app and plugin on the intended hardware before promising Intel or universal builds. On Metal, test conventional geometry and shadows first. Epic lists Nanite and virtual shadow maps as beta on M2 and newer, and hardware ray-traced Lumen as experimental there. Keep a comparison with software lighting. These steps still need a native Mac run.

## Open the tyre directly

After building TrackLabEditor, set `UE_ROOT` as above. Run these commands from the repository root with Python 3.10+ (`python3` on macOS). The [launcher](../tools/unreal/inspect_tyre.py) gives each run its own profile. The [first run](../tools/unreal/tyre_studio.py) imports the two original GLBs via the bundled Python Script Plugin and Interchange. It saves the generated map locally in `Unreal/Content/Inspection/Tyre`. Keep that folder disposable and close other editors on the project before generating it. Subsequent launches open the saved level directly. If import fails or sources change, move that folder aside before regenerating.

```sh
python -B tools/unreal/inspect_tyre.py grass grass dirt
python -B tools/unreal/inspect_tyre.py grass grass dirt road wet --capture
python -B tools/unreal/inspect_tyre.py dirt dirt dirt --capture --hide-hud
```

In the studio, press **1** for 10 m of grass, **2** for 10 m of damp soil, **3** for 25 m of dry asphalt, **4** for 25 m of wet asphalt or **0** for a clean tyre. Use **F6** to hide the readout. The HUD shows the [calculated coverage](Unreal-Tyre-Wear.md) for a single stationary model. The step sequence supplies controlled contact distances. It does not drive a vehicle. The capture option runs offscreen, prints the output path and closes the test player. Inspect the final frame and log separately. Frame duration during screenshot capture includes stalls and is unsuitable for benchmarking.

## Frame counter and quick benchmark

The top-right counter averages frames over half-second windows. Fresh development profiles start with it on, Shipping profiles with it off. Press **F7** or the gamepad menu button to open Display options. Select the frame counter with **Enter**, the bottom face button or a click. Press **F7** or the right face button to go back. The preference is stored in the active profile. The inspection launcher deliberately starts a new profile every time. For a persistence check, reuse the same disposable `-UserDir` in the direct game command above. The full **F6** panel is independent.

```sh
python -B tools/unreal/inspect_tyre.py grass grass dirt --benchmark
python -B tools/unreal/inspect_tyre.py grass grass dirt --benchmark --quality high
python -B tools/unreal/inspect_tyre.py grass grass dirt --quality epic --hide-hud
```

The first command measures the real Unreal renderer at 1920 × 1080 with a 60 FPS cap. It starts at Epic and stops at the first viable setting. The second isolates High. The third previews Epic in the interactive inspection window. All three leave personal settings intact. Use [Unreal scalability](https://dev.epicgames.com/documentation/en-us/unreal-engine/scalability-reference-for-unreal-engine) and [temporal super resolution](https://dev.epicgames.com/documentation/en-us/unreal-engine/temporal-super-resolution-in-unreal-engine) for the comparison. Epic and High render at 100%. Balanced uses 85% with textures at High. Project lighting methods still apply. The test does not enable every optional renderer feature.

Allow two seconds to settle, then five seconds per measured preset and one second between retries. The nominal timing window is 7, 13 or 19 seconds plus transition overhead. Editor startup, first import and initial shader compilation add time. Only compare warm runs after shader compilation finishes. A candidate needs at least 59 FPS, a 95th percentile frame interval of at most 18 ms, fewer than 2% of frames above 20 ms and GPU p95 at most 13.3 ms where reported. A missing GPU timer leaves headroom unknown. These provisional cutoffs allow scheduling jitter. The packaged lap still targets 16.67 ms p95. If all settings fail with similar frame times, inspect CPU, streaming and pacing before reducing visual quality further.

This static wheel measures a small scene. Repeat on the same lap with moving vehicles, dense foliage, wet surfaces, crew, damage, particles and streaming before choosing a race preset. Check shader compilation hitches separately, repeat after a warm-up lap and include sustained temperatures. Never change GPU power limits in the benchmark.

## Inspect the running game

- Remove `-game` to open the editor. Use **Play** to enter the game. `-TrackLabDiagnostics` starts the [HUD](../Unreal/Source/TrackLab/TrackLabGameMode.cpp) visible. **F6** or pressing **both thumbstick buttons** toggles it. Check the frame counter, interval, viewport, rendering interface, GPU time when available, map and camera. An instantaneous frame interval cannot establish benchmark performance.
- Use **F9** or `Shot ShowUI` in the development console for a [screenshot](https://dev.epicgames.com/documentation/en-us/unreal-engine/taking-screenshots-in-unreal-engine). Find it under the selected profile's `Saved/Screenshots/<platform>`. Capture the same camera with the HUD hidden, then visible. Record actual dimensions, platform, GPU, settings and commit. Label editor, uncooked and packaged runs separately. A `-NullRHI` probe cannot establish visual quality.
- Close the test instance and confirm its process exits. Review captures for private details before sharing through [QA sync](Release-and-QA-Lifecycle.md). Keep profiles and raw logs local.

## Plugins and editor automation

The inspected Windows installation is UE 5.9.0, changelist 61469031. Its plugin descriptors list Enhanced Input, Interchange, MetaSound and Niagara as 1.0. The project enables all four. Optional Chaos Vehicles 1.0 and Chaos Modular Vehicle 0.1 are experimental. Chaos Visual Debugger 0.1 is beta. Check the actual engine build on each machine.

[Epic Unreal MCP](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor) 1.0 is experimental. Use it only with a trusted local editor. It has no authentication. Check the editor's server status and process before connecting. For a separate Codex client, merge this entry into local settings only if needed.

```toml
[mcp_servers.unreal-mcp]
url = "http://127.0.0.1:8000/mcp"
```

If the port is occupied, start the editor with `-ModelContextProtocolStartServer -ModelContextProtocolPort=<free-port>` and match the client URL. Confirm the session points to TrackLab before making changes. Never expose the listener on the LAN. Keep MCP optional for builds and CI. The installed plugin declares runtime modules and `NoRedist`. Check the game receipt and staged files for MCP dependencies, then confirm the packaged player runs without the editor, MCP server or Godot.

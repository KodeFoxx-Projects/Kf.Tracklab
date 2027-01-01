# TrackLab on Unreal Engine for desktop

Open [TrackLab.uproject](../Unreal/TrackLab.uproject) with UE 5.9. Run the commands below from the repository root in an interactive desktop session. Windows x64 is primary. Build macOS locally on a Mac. Godot remains a separate authoring tool.

The [Editor target](../Unreal/Source/TrackLabEditor.Target.cs) builds the module used by Unreal Editor and the [uncooked game](https://dev.epicgames.com/documentation/en-us/unreal-engine/running-unreal-engine) below. The [Game target](../Unreal/Source/TrackLab.Target.cs) builds native player code. A [standalone package](https://dev.epicgames.com/documentation/en-us/unreal-engine/build-configurations-reference-for-unreal-engine) also needs cooked content. The [startup map](../Unreal/Config/DefaultEngine.ini) for the game is DrivingRange. The editor itself opens Entry. Prepare the content below before launching a clean checkout.

## Switch drivers

From Quick drive, choose the driver beside the title or press Up from Start driving. Pick one of eight local slots and confirm **Switch**. Each driver owns all their cars' designs, input calibration, rumble, theme, FPS display, audio, track copies and benchmark records. A driver stays active when you change cars, layouts or modes. The last confirmed driver returns at startup. Save or revert an unfinished track before switching. There are no passwords or access controls. Anyone with access to this installation can inspect the files.

In a writable extracted Windows build, look beside the top-level `TrackLab.exe`. Move the whole `UserData` folder to keep your drivers when replacing a preview. Close the game first and back up the destination rather than overwriting another driver's files.

| File under UserData | Purpose |
|---|---|
| `Active.txt` | Last confirmed slot, 1–8. Invalid values return to Driver 1. |
| `Driver-1/Preferences.ini` | Paint choices per car, audio, controls and display preferences. Other drivers have their own folders. |
| `Driver-1/Tracks/*.tracklab` | Inspectable JSON documents. Save copy creates a new file. |
| `Driver-1/Benchmarks/` | UTC timing reports, separate from private tracks. |

The driver menu shows the active folder. If Windows cannot write beside the launcher, the packaged player normally uses `%LOCALAPPDATA%\TrackLab\Saved\UserData`. These locations have independent profiles. No automatic transfer occurs. Explicit `-UserDir`, unattended tests, editor runs and Mac use the Saved location. Engine logs, caches, system graphics settings, automated preview checks and screenshots remain engine-managed. Accepted quick graphics presets last for the current process. The game leaves earlier Workshop folders and 0.7 saves alone.

## Design and test a circuit

Choose **Design track** or press F4 / View. Select a point in Plan. Use Tab or the D-pad to focus **Kerb side**. Arrows, A and the minus/plus controls cycle Auto, None, Left, Right and Both in driving direction. **Auto kerbs** only changes corners set to Auto. Use **Exact position** for coordinates. Check the result in 3D and take a test drive with F5 / Menu. Use F5 / Menu, F4 / View or Esc to return. Ctrl+S or Cmd+S saves a new copy. Open lists the active driver's saved filenames. Only the chosen document is parsed. Designs at least 32 KiB load in the background. Press Esc or B to cancel without replacing the open draft. The current import limit is 1 MiB per design.

## Choose car paint

In **Local drivers**, highlight a slot and press **F2** or gamepad **X**. With the mouse, pick a slot and click **Rename**. Type a name or use the on-screen keys. Press **F2** or the gamepad **Menu** button to save, or use **Esc** or **B** to cancel. A blank name restores the numbered label. Each slot stores its name in a separate UTF-8 `Name.txt` file. Renaming a driver leaves the numbered folder and all of its contents in place.

Open **Paint** beside **Design track**. Browse 24 collections of nine designs from [the original catalogue](../Storage/RaceDesigns.cs) with PgUp/PgDn or LB/RB. Preview a swatch, then use C or X to customize it. Choose a race number, one sponsor, a pattern and body, trim and accent colours. The number and sponsor lists support ten-step jumps with the collection buttons. Comet is exclusive to the GT.

**Review paint** returns to the preview. Confirm **Apply** to save. Leave customization and choose **Cancel** to restore the previous design. **Original** restores the authored finish. Number and sponsor are independent controls. Select None to remove added markings. When you choose a number, look for it on both sides. FunCup and M2 also carry it on the rear wing, Apex on the roof and Vela on the nose and front wing. Released panels retain their number. Choosing None reveals any original markings built into the mesh. Helmets and additional sponsor slots remain open.

## Tune a controller

Open **Settings → Controller**. Move with Tab, Shift+Tab, the arrows, D-pad or stick. Left and right change the value. You can also click either half of a row. Enter or A selects an action. Esc or B cancels a measurement or goes back. Changes are saved for this local player profile and apply to any connected pad.

Choose **Steering**, **LT Brake** or **RT Throttle** under **Axis**. Each has independent settings.

| Setting | Range | Default |
|---|---|---|
| Dead zone | Ignore the first 0–45% of travel | 12% steering, 4% for each trigger |
| Full at | Reach full input at 55–100% of travel | 100% |
| Curve | 0.50–2.00. Quick responds earlier. Gentle gives finer control near rest. | 1.00 linear |

For unwanted steering or pedal input, release the selected control and choose **Measure drift**. Hold still for two seconds. Review the suggested dead zone, rounded up from the peak plus one percentage point. Choose **Apply** within 15 seconds to save. Movement above 15%, focus loss, a disconnect or leaving the row cancels the reading. **Reset this axis** restores just the selected control. Release the stick and triggers before resuming.

**Rumble** starts off. Increase it in 25% steps to feel kerbs, brake lock and crashes during manual driving on a supported pad. Adjusting the setting never sends a test pulse.

## Inspect a crash

While driving, press **F6** or both stick buttons together for diagnostics. With the panel open, **I** or a single press and release of the right stick button switches between the overview and **Impact and suspension**. The original shortcut closes either page. The tyre studio keeps its original readout.

The four columns follow the car, front left through rear right. Check suspension travel, rim speed, wheel load, hub drag, rail crush and attached parts. A lost wheel has no displayed suspension travel or rim speed. Its load and drag come from chassis contact with the ground. The three open-wheel models show wing status in the lamp row.

The last impact frame stays visible until another impact or a reset. Its age uses driving time. Impulses are summed magnitudes in newton-seconds, split into normal and tangential contact. Energy loss is the vehicle's share in kilojoules. Centred contacts split across two corners contribute once in total. Rubbing below the impact threshold does not replace the last collision.

## Check a Windows preview

Use the [Windows preview controls and benchmark](Unreal-Preview-Windows.md). Look in the selected driver's `Benchmarks` folder. Each UTC CSV retains one row per quality attempt. Its companion `<stem>.<preset>.frames.json` contains consecutive frame intervals, start dimensions, scenario, machine and display context, GPU sample count and runs over 16.67 ms. The slowest 1% rate is 1000 divided by the mean duration in milliseconds of the slowest rounded-up 1% of frames. The quick recommendation uses the existing capped tolerance. It can pass below the stricter production threshold.

For a separate foreground engineering sample, add `-TrackLabUncapped -TrackLabQuality=epic` to `-TrackLabBenchmark`. This disables adaptive retries and requests no frame cap. Verify actual output, VSync off, frame generation off and the active scene independently. A passing timing row cannot establish presentation or input latency. Fixed-step and offscreen captures do not qualify. [Review the full scenarios](Unreal-Feature-Matrix.md).

For an automated smoke test, add `-TrackLabPreviewCheck -unattended -RenderOffScreen -NoSound` and `-UserDir=` followed by a fresh absolute profile path to the packaged launcher. The check uses the player controller to start driving, accelerate, brake and enter the workshop. Check for four PNGs and a successful `result.txt` under `Saved/PreviewCheck`. It only runs on cooked content with the explicit flags and isolated save directory. A physical controller and visible desktop still need a separate run.

## Drive a car

For a two-car trial add `-TrackLabRival` to a Brands Hatch run in the player. For example, launch `TrackLab.exe -TrackLabLayout=Indy -TrackLabCar=FunCup -TrackLabTrial=lap -TrackLabRival`. The two cars start eight metres apart. The guided player follows the other car. Press T or X to take control, and press again to hand back to the AI. The rival keeps driving during both changes. The rival shares the route, terrain, weather and physics clock. A pause stops both. This trial uses matching vehicles, a single player engine mix and no race classification.

The native venue selector reads a generated public catalogue. When stock circuit definitions change, regenerate with `python -B tools/unreal/venue_catalogue.py Unreal/Source/TrackLab/VenueCatalogue.inl` from the repository root with the .NET SDK. Append `--check` to verify it. The game uses the checked-in table, public `Assets/CircuitCards` previews and Barlow font. The Unreal game target stages the PNGs and font, and the bundle check validates them against the catalogue.

Build TrackLabEditor first using the instructions below. Set `BLENDER_BIN` to Blender 5.3 and `UE_ROOT` to the engine directory. The [launcher](../tools/unreal/drive.py) uses a separate local profile each time. Close any sessions holding the generated assets before preparing them. The first command checks and fetches only the [CC0 material and scenery files](../tools/unreal/asset-intake.json) for the venue. It generates car parts in background Blender, validates meshes in Unreal and starts at Brands Hatch. Later runs use the local imports. Omit `--all-cars` and use `--prepare` to build just the GT, the selected car and the scene.

```sh
python -B tools/unreal/drive.py --all-cars --car FunCup --layout Indy
python -B tools/unreal/drive.py --car Vela --layout GP --trial
python -B tools/unreal/drive.py --car GT --trial --camera tv
python -B tools/unreal/drive.py --car Ironvale --capture --camera front
python -B tools/unreal/drive.py --car GT --trace --repair
python -B tools/unreal/drive.py --car Ridgeback --benchmark
```

WASD or arrows drive and steer. S brakes before reversing. Space is the handbrake. On a controller use the left stick, triggers, B for reverse and A for handbrake. C or right shoulder switches between chase, front, TV, hood and aerial. Settings → Cameras saves the TV look, 80s tape strength and reduced motion per driver. The TV camera grades the scene before drawing the HUD. Reduced motion removes driving blur and TV grain. Tab or left shoulder cycles available imports. R or Y restarts in manual mode. On a circuit, keyboard T or gamepad X switches between manual and guided driving in place. Press keyboard X to finish at the next valid lap. Pause and choose Finish or restart to end now or restart guided. On the range, T or X starts a barrier strike. L or D-pad down switches layout on the [shared circuit](Unreal-Brands.md). B toggles the tyre barrier on the range. H hides the instruments. F6 shows wheel loads, alignment, temperature, wear and pickup. F7 controls the independent FPS counter.

The [driving notes](Unreal-Driving.md) explain the tyre model and collision limits. The range trial uses an offset tyre stack and physical debris. The circuit includes timing, kerbs, run-off and indexed track barriers. The benchmark restarts the same input sequence for each quality tier. Fixed-step captures and headless traces cannot measure real-time game performance. `--movie` writes a silent frame sequence for inspection.

## Controller and workshop

On the start screen press **A** to drive. Use the left stick or D-pad to select and change options. **Menu** opens settings on the start screen and pauses or resumes a drive. **View** opens the circuit workshop. In the workshop use **Menu** to start a test drive and press it again to return to the design. **B** backs out of menus and reverses while driving.

Steer with the left stick, accelerate with **RT**, brake with **LT** and use **A** for the handbrake. Centre the stick and release both triggers and the face buttons before resuming after a disconnect. **D-pad up** switches weather. **D-pad right** starts service when stationary in the pits.

After updating an existing development checkout, regenerate the vehicle quarter exports, range and effect materials before packaging. Twenty-one cars need physical blades. GT, Mirage and Aster have one each. The other enclosed vehicles have two. If the glass or hinges change, run Blender in background with `--python tools/blender/race_wipers.py -- Unreal/Source/TrackLab/FleetWipers.inl` to refresh the non-GT poses and contact rails. The GT sweep uses its own spindle fit in `TrackLabDrive.cpp`. Grouped quarter imports validate the meshes, pivot list and paint for every car before retiring any prior import. Run `python -B tools/unreal/import_racer.py --verify-skins` to check the manifests. The **first** rain switch after regenerating the materials is the useful cold-start test. Run `python -B tools/unreal/check_desktop.py --wet-paint --size 960x600` and repeat at 1440x900. Check the stock GT bonnet during rain and after the surface dries.

Use `-TrackLabCar=GT -TrackLabLayout=Indy -TrackLabTrial=lap -TrackLabCamera=5 -TrackLabRain -TrackLabBenchmark` for a moving cockpit sample. The camera workload includes the optical layer and wiping where applicable. The report adds the Drops preference, last submitted droplet count and blade state. A last-frame snapshot cannot establish a full sweep. Keep screenshots outside the timed interval.

Run python -B tools/unreal/check_desktop.py --input gamepad --size 1440x900 to replay the menu, workshop, trigger and reconnect checks in isolated Development profiles. Also run at 960x600. These are simulated Unreal inputs. Use the release testing issue for the physical controller and real unplug tests.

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

The top-right counter averages frames over half-second windows. Fresh development profiles start with it on, Shipping profiles with it off. Press **F7** for Display options. With a controller open Settings from the session menu. Select the frame counter with **Enter**, the bottom face button or a click. Press **F7** or the right face button to go back. The preference is stored in the active profile. The inspection launcher deliberately starts a new profile every time. For a persistence check, reuse the same disposable `-UserDir` in the direct game command above. The full **F6** panel is independent.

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

## Quick graphics check

In the standalone game, open Settings and choose Test graphics. Keep the window active at the resolution you intend to use. The stationary view warms up for two seconds, then records five seconds of real frame times per measured setting. GPU pressure can trigger a cheaper setting. Review the result and keep or discard the temporary change. It expires on exit. This view cannot establish full-grid performance. Use the driving benchmark for moving traffic and rain.

The editor-only MCP smoke check used the local loopback endpoint with protocol `2025-11-25`. Discovery returned `list_toolsets`, `describe_toolsets`, `describe_tools` and `call_tool`. Verify that the temporary editor process exits and its port closes. The packaged game has no MCP dependency.

# TrackLab 0.4 · Windows x64 hardware checks for 0.5

Use the [stable v0.4 Windows ZIP](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.4) as the baseline for the remaining hands-on checks in **0.5**. The [player guide](preview-0.4.md) covers both Windows x64 and macOS. Optional checks with a [physical Mac controller](mac-gamepad.md) belong in [#135](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/135).

Record Windows results in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). Use **Pass**, **Fail** or **Untested**. Keep the 0.4 baseline, 0.5 retest, editor and packaged game results separate. Automated checks cannot establish steering feel, audio quality or frame pacing on your hardware.

## 1. Identify the build

- [ ] **Packaged player.** Extract the whole Windows ZIP into a new folder. Keep `TrackLab.exe`, `TrackLab.pck`, `data_Kf.TrackLab_windows_x86_64`, licences and `manifest.json` together. If a checksum list accompanies the ZIP, compare it with `Get-FileHash -Algorithm SHA256` on the archive. Open **TrackLab.exe** first for Compatibility. No development tools are needed to play.
- [ ] Compare **About** with the manifest and record the full build ID, commit if known, Windows version, GPU model and driver, display size, scaling, refresh rate, input devices and connection. Stable 0.4 shares the 0.3 profile at `user://`. Back up that profile before testing upgrades. Development and beta builds use a separate `Preview-<version>` subfolder.
- [ ] **Optional source comparison.** Use a clean checkout of the [v0.4 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/v0.4), the .NET SDK in [global.json](../global.json) and Godot 4.8 .NET. Set `$env:GODOT` to the editor's console executable if it isn't on PATH or in the local tools folder. Run these PowerShell commands from the repository root.

```powershell
git fetch origin tag v0.4
git switch --detach v0.4
git rev-parse --short HEAD
dotnet --version
dotnet run -c Release --project Tests/GeometryTests.csproj
dotnet run -c Release --project Tests/Storage/StorageTests.csproj
dotnet run -c Release --project Tests/Racing/RacingTests.csproj
dotnet run -c Release --no-build --project Tests/Racing/RacingTests.csproj -- --signals
.\tools\preview.ps1
```

Stop on a failed command. The preview script builds, imports and launches the editor-hosted game. Running the stable tag this way also uses the stable profile. [Blender setup](../tools/blender/README.md) is for development machines only. [verify-windows.ps1](../tools/verify-windows.ps1) runs on GitHub Actions only. Check the Windows job for the same commit, including the exported save, SQLite and radio checks.

To compare a local export, close the preview, install the matching .NET export templates and point `$env:GODOT` at the console editor. Export into a separate directory. Keep this local export distinct from the packaged ZIP when reporting.

```powershell
$out = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ("TrackLab-" + [guid]::NewGuid()))
& $env:GODOT --headless --path $PWD.Path --export-release 'Windows Desktop' (Join-Path $out.FullName 'TrackLab.exe')
if ($LASTEXITCODE) { throw 'Windows export failed' }
$out.FullName
```

## 2. First launch and driving

Start with the packaged game before repeated benchmarks. Press **F8** when a problem occurs. Use **F9** to review that run locally.

- [ ] **Loading** · #190. Select a circuit at 960 × 600 and native resolution. Check the first still, moving footage, readable status and music fade. Check a saved custom layout against its outline, width, distance and tightest turn. Try an unfinished design. Look for an unexpected black frame or a hidden button activated by a second click.
- [ ] **Opening and menus** · #186, #182. Confirm a cold launch goes straight to KodeFoxx with no loading screen or menu audio first. Check the standalone MP4 next to the executable. Time the 29-second intro after warm-up. Watch the edit sweeps, moving cars, sun and rain changes, cockpit impact, debris, flatbed pickup and menu fade. Listen for gaps or clipping. Replay at low and high quality. Skip during editing, rain and recovery. Confirm graphics, paint, input focus and menu music return correctly.
- [ ] **Venue restoration.** Open Heathrow GP and restart the game with that circuit selected. Skip while the film shows Heathrow. Check the control tower, road and kerbs in the designer. Repeat with Antwerp GP during the Antwerp shot. Confirm the city's quays and streets appear after the skip.
- [ ] **Controls** · #135, #182. Check fullscreen, F11, 960 × 600 and native resolution with Windows scaling. Follow the [navigation checks](Menu-navigation.md) using keyboard, mouse, trackpad and a physical Xbox pad. Test steering, triggers, disconnect, reconnect, saved bindings, pause and AI handover. Hide and restore the HUD with H.
- [ ] **Garage** · #179–184. Choose a design, change three colours, assign number 0 then 99, and change all three body and helmet sponsors. Check Spotify and Mercedes against both dark and light paint with both drivers. Look for an opaque rectangle around artwork, missing numbers, clipping or misplaced logos after restarting. Compare the [vehicle silhouettes](Vehicle-review.md) in garage, chase and TV. Try front-drive Clio Cup at Meadow Club and rear-drive M2 CS Racing at Heathrow Runway. Compare braking, kerbs, power on exit, sound and controller response.
- [ ] **Race and history** · #135, #158, #159. Run a GT or truck at Ardenne Park. Pass pit entry, box on request, take over, drive a clean manual lap in fixed conditions and hand back. Compare live and saved sector ownership, ghost delta, radio, timeline, tyre advice and the corner exit graph. Try Hard Push, cancel it and try Chase my line. Reopen history. Watch for logbook stalls, duplicate ghosts or private test times on the leaderboard.
- [ ] **Damage and recovery** · #187, #188. Repeat light contact, a second hit, front and rear aero loss, overheating and terminal wheel or suspension loss across all five classes. Compare repairable and severe damage, handling, exposed hardware, flags, radio and HUD advice. Cancel Force Crash once, then confirm. Watch the approach, lift, departure and handoff in Antwerp, Heathrow and a narrow pit lane. Check walls, wheel contact, underside, shadow, deck and crane clearance. Verify repairs, cleared debris, saved records and recovery after a skip.

## 3. Designer and venues

- [ ] **Layouts** · #169, #185. Calibrate a permitted reference, trace two layouts, place and rotate a stand, tree and pond, undo, save, reopen and export. Move road over an object and back. Check the correct thumbnail after rename, visual edit and restart. Confirm exported tracks contain no map image or local path. Forget the map and check that the source file survives.
- [ ] **Venues** · #169, #172, #176. On Heathrow GP, Club and Runway check runway markings, aircraft, kerbs and independent records. On Antwerp GP, Historic and Docks inspect narrow exits, the clock, MAS, stands and quays. Try dry and wet conditions in plan view and TV. Check pit service with Formula, GT and truck. Let the 4–10 second flyover finish, then try keyboard, click and pad skips, mute and focus loss. The car and timer should wait. Restart should bypass the flight.
- [ ] **Weather and scenery** · #171, #174, #175, #177, #178. Compare Spa, Zolder and fictional circuits at daylight and low sun. Switch attendance levels and calm to strong wind. Watch marshals, flags, clouds, shadows and distant geometry. Cycle dry, drizzle, heavy rain and dry over the Scheldt, docks, Silver Basin lake and a custom pond. Check reflections, shore gaps, puddles, spray and readability. Change venues and look for leftover assets.

## 4. Repeatable Windows checks

Close the game. From the repository root set `$game` to the actual extracted executable. Run each check separately. The probes use temporary profiles. The grid and benchmark need a rendered desktop. Keep the window in focus and at a fixed size. Record the actual resolution. Repeat any runs marked invalid in `summary.json`.

```powershell
$game = (Resolve-Path (Read-Host 'Path to extracted TrackLab.exe')).Path
.\tools\check-windows-grid.ps1 -Game $game -Repeat 2
node .\tools\track-benchmark.mjs $game 1920x1080 native 15 0
node .\tools\track-benchmark.mjs $game 1920x1080 low 15 0
```

- [ ] **Grid and budget** · #171, #173, #174. Each grid pass expects 40 stints and 40 captures. Each Node.js run writes a local `summary.json` for 12 combinations of Heathrow, Antwerp and Spa, dry and wet, chase and TV. The last argument selects Formula (0), GT (1), truck (2), Clio (3) or M2 (4). Aim for **≥60 FPS and p95 ≤16.67 ms**. Record worst frame, frames ≥50 ms, output and internal resolution, MSAA and renderer. Follow the [art card](Windows-art-review.md) for cold and warm runs, memory and draws. Compare the optional **TrackLab Forward Plus.cmd** separately. Test automatic tuning, cancellation and settings after restart.
- [ ] **Hitches** · [#141](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/141). Compare cold and warm GT launches in heavy rain at Zolder against dry runs. Separate the opening from track entry. Watch Antwerp TV 3–9 seconds after launch. For [#147](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/147), pause a stopped Formula car after service at Highbank Oval. Compare pause alone, a dry weather change and a transition to rain. For [#159](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/159), compare first and later manual personal-best crossings with ghost on and off.
- [ ] **Vehicle cleanup** · [#188](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/188). Repeat garage swaps and wheel loss during normal play, then run the isolated stress case eight times. A passing series cannot exclude an intermittent crash.

```powershell
foreach ($i in 1..8) {
    $log = Join-Path $env:TEMP ("TrackLab-vehicle-" + [guid]::NewGuid() + ".log")
    $options = '--headless --audio-driver Dummy --log-file "{0}" -- --smoke --vehicle-stress-probe' -f $log
    $run = Start-Process -FilePath $game -WorkingDirectory (Split-Path $game) -Wait -PassThru -ArgumentList $options
    if ($run.ExitCode -ne 0 -or !(Test-Path -LiteralPath $log) -or
        !(Select-String -Quiet -LiteralPath $log -SimpleMatch 'Vehicle stress PASS') -or
        (Select-String -Quiet -LiteralPath $log -Pattern '^\s*((SCRIPT )?ERROR:|FATAL:|Unhandled exception)')) {
        throw "Run $i failed. Keep the local log for review."
    }
    Write-Output "Vehicle stress $i/8 passed"
}
```

## 5. Report in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189)

Use one entry per failure. Retest the same steps on the fix. Leave untested hardware or scenarios explicit.

- **Result and issue** · Build ID, commit, package or editor, Windows and GPU driver
- **Setup** · Venue and layout, car, weather, camera, inputs, graphics and resolution
- **Reproduction** · Steps, elapsed time, repeat count, expected and actual behavior
- **Evidence** · Relevant measurements, reviewed crop or short redacted excerpt

Keep complete logs, machine paths, local references, private circuits, crash dumps and player profiles on the test PC.

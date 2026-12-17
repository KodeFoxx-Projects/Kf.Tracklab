# TrackLab 0.3 Windows driving checks

Record hands-on results once in [the combined 0.3 playtest log, #116](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/116). Use **F9 → Run report** to preview a private summary of all stints in the selected launch. Add how the controls felt and anything that looked or sounded wrong. The exercises below cover several implementation issues at once.

Use the packaged Windows game. Record the build ID, pad model and connection. Leave recording on for the comparison exercises. Press **F8** when something feels wrong and **Shift + F8** to find the local report. Review the report before sharing. An automated controller test cannot measure stick feel, physical trigger travel or Bluetooth reconnection.

## Graphics and weather

Open **TrackLab.exe** for the standard renderer. On a PC with a recent graphics card, double-click **TrackLab Forward Plus.cmd** in the extracted folder to try Forward+ for one launch. In **Graphics**, choose **Native**, **125%** or **150%** for the detailed sky, four shadow cascades and wet road shading. Forward+ adds screen-space indirect lighting and ambient occlusion at these settings. The renderer is chosen at launch. Your 3D quality and anti-aliasing choices are saved across launches.

Try **125%** with **Auto** first. Auto uses up to 4× MSAA. The 3D size and effective anti-aliasing appear on the panel. Very large windows reduce the sample count and limit supersampling. The graphics driver may also cap MSAA. Text and controls stay at the window resolution.

| Dry · Forward+ Native | Heavy rain · Forward+ Native |
| --- | --- |
| ![Dry circuit with transparent approach guide](media/lighting-dry.png) | ![Same camera in heavy rain showing wet reflections and a lower cloud ceiling](media/lighting-rain.png) |

On the start screen, open **Graphics**, cycle the **TV** weather button and run **TV test**. Compare the same circuit in dry and heavy rain. Aim for consistent frame times and zero frames above 50 ms. On a slower machine try **Balanced** and **Auto**. Cancel with Esc or the active controller's B button.

During a hotlap, use **Pause → Weather**. Preview with LB/RB or Left/Right. Back cancels without changing the session. **Restart session** returns to the pit box paused, with the same car, driver and camera. Timing starts over with the new weather and recommended tyres. Recording keeps the previous run. A corner practice drill stays dry.

For isolated diagnostics use the executable directly. The double-click launcher is only for normal play. The following example runs a 30-second wet Zolder benchmark without touching player records.

```powershell
.\TrackLab.exe --rendering-method forward_plus --windowed --resolution 1920x1080 --log-file tv.log -- --tv-test --track=5 --seconds=30 --quality=3 --msaa=4 --rain=3
```

Quality values 0–4 follow the Graphics choices from Performance to 150%. Rain values 0–3 run from Dry through Heavy rain. Omit `--msaa` for Auto, or use 0, 2, 4 or 8. Omit `--rendering-method forward_plus` to test the regular renderer. Check `TV_RENDER` for the actual render size, selected samples, tyres and weather. Each `TV_SAMPLE` reports frame times for a window of up to ten seconds.

## Drive through a shower

**Settings (F10) → Graphics → Rain on lens** starts on. On Balanced or higher, beads drift down and fade around the edges of the view. A few beads linger for several seconds after rain stops. Performance, Aerial and Circuit views skip the effect. Switch it off to remove just the beads. The game remembers your choice. Rain in the world, tyre spray, sound and grip continue.

| Three one-minute slots | Heavy rain at Zolder |
| --- | --- |
| ![Weather plan set to sunshine, heavy rain and sunshine](media/weather-plan.png) | ![Lens drops leave the car and braking line clear](media/rain-driving.png) |

Open **Pause → Weather → Weather plan**. Each of the three slots lasts 1, 2, 5 or 10 minutes of driving time. The sequence repeats until you change it or restart. Try **Sunshine → Heavy rain → Sunshine** for a short demonstration. Random mode picks one slot ahead. Set the odds of rain and sunshine in 25% steps. Cloud cover takes the remaining share. Rainy slots can be drizzle, rain or heavy rain.

Starting a plan keeps the car, tyres and position. The previous recording closes, and the next recording is marked **Changing weather · Practice**. The forecast freezes during pause. In a wet session, **Let rain ease** brings out the sun without a pit stop. **Bring back rain** reverses the transition. A fixed weather restart restores ordinary timing and clears the old water map.

Look at the weather and track temperature under the tyre readout. Rain is the intensity from the sky. Track water is the bulk level. Water at the tyres depends on local drainage and how often the car has run there. The temperature is a simulated estimate with thermal lag. The model uses relative water levels and a simplified pair of tyre paths. It does not measure puddle depth in millimetres.

Listen for a forecast warning and a tyre recommendation. The driver decides whether to use the pit wall. Safety calls take priority. From home, press **R** for **Run history → Graphs → Weather**. Scrub over the graph to find the point on the map. Orange shows rainfall and blue shows water at the tyres. Check the compound and track temperature at that point. Older runs may lack these channels.

![Zolder telemetry showing the road drying before the next shower, followed by water building up under the tyres](media/rain-telemetry.png)

## Team radio and navigation

Press **H** during a drive to switch between the full HUD and a clear camera view. The full view keeps the timing tower, sector comparison, track map and instruments. For radio text in both views, use **Settings → Race & captions → Always**. Pit wall messages wrap on the left. Check the car stays visible when the pace controls appear.

![Full HUD with pit wall captions below the timing tower and clear of the rear wing](media/pit-wall-left.png)

In the hotlap setup, pick an **AI driver** and **Engineer** independently. Choose **Listen** to hear another take. GP and GP F are two fictional engineers with stock synthetic voices. Each cue has at least three readings. In manual control only the engineer speaks.

Use Tab or Shift+Tab in menus to move focus, arrows to move between controls, Enter to activate and Escape to go back. During live driving Tab still switches driver. Use the D-pad and A/B on Xbox. In run history Tab or LB/RB changes the view. Scrub graphs with the pointer, arrow keys or right stick.

## Circuit Zolder · Formula · Push · Medium · Dry

1. Let the AI finish a flying lap. Take over before braking for a tight bend. Listen for the engineer. Any driver reply should stop immediately. Try a slower entry, turn later and unwind the steering earlier. Hand back after the exit. Check the pit wall for a line decision. Repeat at a different bend if the AI is already quicker.
2. Pause. Compare the solo times and look for the assisted lap label. Move over the graph or map. Use **LB/RB** to compare neighbouring turns. Use **Next lesson** to see how a saved pass differs from its reference. **Session traces** brings back the two laps. Check readability in a small window as well as full screen.
3. Ride the kerb with a tyre on the line. Compare that with a deliberate excursion beyond the paint. Only the latter should trigger a track-limits penalty. Use **Limits** to locate the loss on the trace. Drive a clean corner later in the same lap. Verify that it can still teach the AI.
4. Open **Run history**. Check **You vs AI**, **Corners** and **Compare lines** on the same recording. Look for an engineer note for the selected turn. Restart with the same setup to check learning. A manual best requires a valid solo lap.

These steps cover #95–97, #99, #101, #103, #105, #107 and #110–113. See [how to read a line decision](Corner-learning.md).

## Ardenne Park · GT and Truck

1. Check straight braking, then progressively add steering while easing off LT. Listen for tyre scrub and watch for skid marks. Apply RT gradually and then hold it as the car straightens. Note any alternating surge and cut. Repeat a familiar bend with wet tyres in heavy rain.
2. Pass the pit entry without requesting service. Check the next lap starts normally. Request a stop explicitly on the next approach and confirm the mapped button in the local log.
3. Try a corner in the truck before the AI has a reference. Start a fresh Push session with matching tyres and conditions. Check the saved line against the simulated AI and read the engineer notes. A rejected line should have a reason. The private test must leave the leaderboard alone.
4. Compare the three classes at steady revs, under load and on lift-off. Check a shift and a spoken tip in chase and TV views on speakers and headphones. Use **F6** to isolate the motor.

These steps cover #94, #100, #102, #104, #106–109. For #66, complete the [two-controller checks](Controller-test.md). For #4, repeat the editor save, reload, four camera views and replay on the extracted release archive.

## Reproducible checks

The [release guide](Release.md) covers packaging and the isolated Godot probes. For the controller and line simulations, run these from the repository root with the pinned SDK.

```powershell
dotnet run -c Release --project Tests/Racing/RacingTests.csproj -- --pad-grip
dotnet run -c Release --project Tests/Racing/RacingTests.csproj -- --teaching
dotnet run -c Release --project Tests/Storage/StorageTests.csproj
.\tools\preview.ps1 --windowed --resolution 960x600 --audio-driver Dummy '--' --smoke --development-probe
```

### Windows grid regression (#115)

The audio system holds the six recorded engine loops and one skid loop for its lifetime. The recovery truck shares the idle clip. The Windows engine test switches between Formula, GT and truck, collects unused wrappers in the isolated test process and checks that each car gets the same live audio objects back. The normal game never forces a collection for this workaround.

Run `TrackLab.exe --headless --audio-driver Dummy --log-file engine.log -- --smoke --engine-probe` from the extracted game folder. Look for **Engine loop reuse passed** and **Engine audio probe passed**. Treat **Handle is not initialized** as a failure even if those lines appear. Reopen #115 with the build ID and stage if it returns.

Inspect an existing Godot log without launching the game.

```powershell
.\tools\check-windows-grid.ps1 -Log .\Builds\playtest-grid-1280x800.log
```

To repeat the rendered check on an extracted Windows package, run the following when the game is idle. Each run uses a temporary profile, a 1280 × 800 window and dummy audio.

```powershell
.\tools\check-windows-grid.ps1 -Game .\TrackLab\TrackLab.exe -Repeat 3
```

The check stops on a nonzero exit, incomplete grid or engine error, even if the game prints a pass message. Share the summary, which identifies the surrounding stint reports and the last stage reached. Keep raw logs in your temporary directory private.

### Memory checks (#127)

Run the game with an isolated profile from a PowerShell prompt in the extracted folder.

```powershell
.\TrackLab.exe --windowed --resolution 1280x800 --audio-driver Dummy --log-file memory.log -- --smoke --memory-probe
```

Look for **Memory probe passed** and check for engine errors. The test rebuilds Zolder 16 times, then runs 40 stints in one process. It switches from Highbank Oval truck to Meadow Club Formula and drives Zolder in heavy rain and drizzle. Each group ends at the same idle scene. The test waits for queued work, permits finalizers to run and measures memory again. Forced collections are confined to this test.

Compare **MEM_SAMPLE** cycles 3 and 10. **live** measures managed bytes after collection. **allocated** measures total managed allocations during the cycle. **private** includes memory reserved by the runtime and drivers. Godot may report zero for counters unavailable in an exported build. Use a debug build for those counters. The test flags more live or orphan nodes, over 8 MiB of managed growth after warmup, or more than 8 MiB of extra native memory across the 16 mesh updates. Smaller changes still deserve investigation if they repeat consistently.

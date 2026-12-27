# TrackLab 0.5 · Draw it, drive it, teach it, watch it

Build 126 · `0.5-20261226.205758` · Windows x64 and universal macOS

Tighten a corner, take the wheel and show the AI a different line. Compare your times 80 metres past the exit, then rewind the replay to see where you gained ground.

- Drive Kyalami at sunset or explore all three Snetterton layouts.
- Choose the time of day, weather and tyres. Watch a drying line form as cars clear water.
- Follow the pit crew through a tyre change, then call a flatbed if you need a ride back.

Download the **Windows.zip** or **macOS.zip** for your system under [release assets](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.5). Both include the runtime and opening film.

## Back up before first launch

**Release 0.5 shares the 0.4 profile.** Launching it can update your autosave, settings and records even if you install it in a different folder.

Close every copy of TrackLab. Open the profile folder using the File Explorer address bar on Windows or **Go → Go to Folder** in Finder on Mac.

| Platform | Profile folder |
|---|---|
| Windows | `%APPDATA%\Godot\app_userdata\Kf.TrackLab` |
| macOS | `~/Library/Application Support/Godot/app_userdata/Kf.TrackLab` |

If the folder exists, copy the entire `Kf.TrackLab` folder to a separate, dated location. Open the copy and compare the files and folder sizes with the original. Keep this backup until you have checked your saved circuits in 0.5.

## Verify and install

1. If your download includes `TrackLab-…-SHA256SUMS.txt`, open a terminal in the folder containing the platform ZIPs and checksum file. On Windows, run `Get-FileHash -Algorithm SHA256 .\TrackLab-*-Windows.zip` in PowerShell. On Mac, run `shasum -a 256 TrackLab-*-macOS.zip`. Compare the result with the line for the same filename. Stop if the values differ.
2. Extract the entire platform ZIP into a new folder. Open `manifest.json` in a text editor. Check that `version` is `Release 0.5`, `buildNumber` is `126` and `buildId` matches the ID in the ZIP filename. On Windows the manifest is inside `TrackLab`. On Mac it sits beside the app.
3. Start the game and compare **About** with `buildId`. Both packages include the game engine and .NET runtime.

| Platform | How to start |
|---|---|
| Windows x64 | Open the **TrackLab** folder and run **TrackLab.exe**. Keep **TrackLab.pck** and the data folder alongside it. The executable is unsigned. |
| macOS 14 or later | Open **TrackLab.app** on Apple silicon or Intel. The universal app is ad hoc signed and unnotarized. macOS may block it. |

The standalone `TrackLab-Intro.mp4` beside the game shows the opening sequence, including Kyalami at dusk, the Formula crew at work and a wet recovery.

## Transfer a circuit

Saved 0.4 circuits already use the shared profile. Earlier development and beta builds kept their own saves in `Preview-0.5`. To bring over one of those designs or move a circuit between computers, open it in the original game. In the circuit library choose **Export** and save a new `.tracklab` file. In 0.5 choose **Import**, check the layout, then choose **Import a copy** and give it a new name. The file contains just the circuit design.

## Try a lap

Choose **First drive · Teach the AI** to reshape a corner on a copy of Meadow Club. Watch the AI set a reference, then compare exit speeds and elapsed times through the checkpoint 80 metres beyond the corner.

For a full session, open **Hotlap** and pick Kyalami or one of Snetterton’s three layouts. Choose a car, leave **AI driver** on and select **Next · Weather**. Fixed conditions allow timed laps. Changing weather starts untimed practice.

Choose tyres, then try **Sunset** on **Review hotlap**. Select **Start hotlap** and let the AI drive out of the pits before you take over.

| On track | Keyboard | Xbox defaults |
|---|---|---|
| Take over or hand back | Tab | View |
| Steer | ← / → | Left stick |
| Accelerate / brake | ↑ / ↓ | RT / LT |
| Change camera | C | Y |
| Call for a stop | P | X |
| Request a flatbed | T | LB |
| Pause | Esc | Menu |

At a stop, watch the crew step clear before the green signal rises. To end a lap on track and return by truck, press **T** or **LB**, or choose **Pause → Flatbed…**. Select **Call flatbed** to confirm. The car stops before pickup. If the engineer has already dispatched recovery, the same truck takes you back. The garage crew checks the car and repairs any damage.

If Auto Tune reports VSync, your display may be limiting the frame rate. Compare another run with **Settings → Graphics → GPU & FPS → VSync** turned off. This can cause tearing. Turn it back on for synchronized playback.

## Known issues and verification

The [automated package checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/actions/runs/52085536634) passed on Windows, Intel Mac and Apple silicon. Hands-on Mac verification, high display scaling and the physical Xbox flatbed shortcut remain open. On Windows, **Pause → Flatbed** also calls the truck.

See the [Windows engineering checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). The [first driving view can take several seconds](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/141). [Frame pacing and Mac testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/193) remain under review.

Share [player feedback](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195) with the build ID, platform, circuit and steps. Keep private maps and logs local.

# TrackLab 0.6 · Race yesterday’s lap on today’s track

Build 129 · `0.6-20261229.014648` · Windows x64 and universal macOS

Set a lap on a clean track at Monza. Come back at sunset with rubber on the racing line and chase your own ghost. Can you beat it before the lights come on?

[![A Formula car climbs the concrete banking at Monza in the opening film.](https://raw.githubusercontent.com/KodeFoxx-Projects/Kf.Tracklab/v0.6/docs/media/06-film-269.jpg)](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-Intro.mp4)

[Download the game](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.6) · [Watch the opening film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-Intro.mp4)

## What’s new

- **Ten new layouts bring the total to 28.** Drive Monza GP, Monza 1955 or the Oval. Take Suzuka’s figure eight, compare Fiorano Veloce and Lenta, or try Ford Lommel’s Handling and High Speed courses. The fictional Kestrel Ridge adds GP and Club layouts.
- **Build a crossing and choose which road goes over.** In the designer, open **Surface** with **S** or D-pad Down. Repave one strip through a bend and feel how the grip changes in the wet.
- **Read the road.** Dry laps build up rubber where you drive. Rain gradually washes it away. Listen for the joints in the concrete, stones hitting the car in a gravel trap and the echo under a bridge.
- **Watch the crew work.** Choose your driver and engineer, follow live telemetry in the garage and listen for advice on which line to take as the track changes.
- **Keep the last five minutes.** Open **Pause → Watch replay**, change angle with **C**, then use **Set start**, **Set end** and **Save clip**. A long crash replay now follows the car to its resting place before the flatbed arrives.

## Back up before first launch

**Release 0.6 shares the stable profile with 0.5 and 0.4.** Starting it can update your autosave, settings and records even if you extract the game into a different folder.

Close every copy of TrackLab. Paste the path below into the File Explorer address bar on Windows or **Go → Go to Folder** in Finder on Mac.

| Platform | Profile folder |
|---|---|
| Windows | `%APPDATA%\Godot\app_userdata\Kf.TrackLab` |
| macOS | `~/Library/Application Support/Godot/app_userdata/Kf.TrackLab` |

If the folder exists, copy the **entire** `Kf.TrackLab` folder to a separate, dated location. Compare the files and folder sizes with the original. Keep that backup until you have checked your saved circuits in 0.6. Your stable circuits are available automatically. Preview users can [transfer a circuit](#transfer-a-circuit).

## Verify and install

1. Download your platform ZIP and the [checksums for build 129](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-SHA256SUMS.txt). In the download folder, run the command below for your system. Compare the result with the checksum for that exact filename. Stop if they differ.
2. Extract the entire ZIP into a new folder. Open `manifest.json` inside the Windows **TrackLab** folder or beside the Mac app. Check for `Release 0.6`, build number `129` and build ID `0.6-20261229.014648`.
3. Start the game and check the same build ID in **About**. Both packages include the runtime and `TrackLab-Intro.mp4`.

**[Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-Windows.zip)** · Verify in PowerShell.

```powershell
Get-FileHash -Algorithm SHA256 .\TrackLab-0.6-20261229.014648-Windows.zip
```

Run **TrackLab.exe** inside **TrackLab**. Keep **TrackLab.pck** and the data folder alongside it. The executable is unsigned.

**[macOS 14 or later](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-macOS.zip)** · Verify in Terminal.

```bash
shasum -a 256 TrackLab-0.6-20261229.014648-macOS.zip
```

Open **TrackLab.app** on Apple silicon or Intel. The app is ad hoc signed and unnotarized. macOS may block it.

## Transfer a circuit

Development and beta builds keep their saves in a separate subfolder such as `Preview-0.6` or `Preview-0.5`. To bring a design into the release or move it to another computer, open the circuit in the original build. In the circuit library choose **Export** and save a new `.tracklab` file.

In 0.6 choose **Import**, check the layout, then choose **Import a copy** and give it a new name. The file carries only the circuit design. Your settings, telemetry, ghosts and replay clips stay in the original profile.

## Try a ghost challenge

1. Open **Hotlap**, choose **Monza 1955** and a Formula car, then pick fixed dry weather. On **Review hotlap**, select **Green** and **Ghost laps → Automatic best**. Choose **Start hotlap**. If the AI is driving, press **Tab** to take over before the timing line. Drive one complete, clean manual lap.
2. Return with the same layout, road finish and car class. Choose **Rubbered in**, **18:00 Sunset** and a **60×** clock. The sky advances a minute every second while lap timing stays in real time.
3. In **Ghost laps → All laps**, select your earlier run and start the hotlap. It stays your target even if you beat it. Changing weather is for untimed practice and pauses ghost recording and playback.

## Known issues and verification

The [first driving view can take several seconds on Windows](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/141). We’re also investigating an intermittent pause in the Rear camera during wet driving.

The [hands-on checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195) continue in 0.7. They include Intel Mac startup, physical Xbox controls, high display scaling, listening tests and crash recovery performance on Windows and Mac. If the controller shortcut doesn’t call the truck, use **Pause → Flatbed… → Call flatbed**.

When reporting a problem, include your build ID, platform, circuit, car, settings and steps to reproduce it. Keep private maps, player names and raw logs local.

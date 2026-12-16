[![TrackLab 0.1 — on the grid, over the circuit, down to the brakes and into a GT hotlap](docs/media/tracklab.gif)](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.1)

# TrackLab · Design a circuit. Chase the last tenth.

Bank a turn. Add a chicane. Put a crest just before the braking zone. Take a Formula car out of the pits and find out what you’ve built.

**Drive it yourself or run the pit wall.** Send your driver out on softs, call for a qualifying attempt and watch the sectors from trackside. Then pull up the data and see where you could have gone quicker.

**[Download 0.1 for Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.1/TrackLab-0.1-20261215.223221-Windows.zip)　·　[Download 0.1 for macOS](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.1/TrackLab-0.1-20261215.223221-macOS.zip)**

[Installation and controls](#first-drive)　/　[Watch the opening film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.1/TrackLab-Intro.mp4)　/　[Release notes](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.1)　/　[Build from source](#run-from-source)

Single-player · Offline · Apple Silicon, Intel Mac and Windows x64 · No separate engine or runtime install

## Inside the 0.2 development build

The downloads above are the published **0.1** game. This preview is in [release/0.2](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/release/0.2). [Build the preview](#run-from-source) or follow [the playtest fixes](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/57).

Packaged 0.2 builds open in fullscreen. Press **F11** or **Alt + Enter** to switch to a window. To start in a window from the command line, append `-- --windowed`.

| Carry speed through 14° of banking | Find another tenth at the pit wall |
| --- | --- |
| ![Formula car climbing the banked turn at Highbank Oval](docs/media/highbank.png) | ![Pit wall with live tyre temperatures, target fuel and a timed stint order](docs/media/pit-strategy.png) |

**Start small or go flat out.** Meadow Club is a short six-corner circuit. Highbank Oval has sweeping banked turns and a level pit lane. Open any of the eight examples, make a copy, then change the camber, height or radius and see what it does to your line. Press **C** in Design to draw a chicane on a straight.

**Try the same corner four ways.** Select a bend and choose **Practise**. Compare a reference run with a late apex, a wider entry or a compromised first turn. A slower first apex can buy more speed all the way down the straight. Repeat a quicker attempt to teach it to the AI. Press **R** to retry or **Tab** to drive.

![Speed traces for two timed laps at Zolder, with sector splits, a track map and the last engineering note](docs/media/run-history.png)

Open **Run history** on the start screen. Move the pointer across the trace to follow the car on the map. Compare speed, pedals, tyre temperatures and G loads with the quickest other timed lap in the run. The local database records at 10 Hz and keeps the last 60 runs. Turn recording off from the same screen. Lap records keep manual, assisted and AI times separate.

**Choose your weather.** Open **Tyres & weather** in the garage. Formula slicks have red, yellow or white sidewalls for soft, medium or hard. Use green intermediates in drizzle and blue wets in heavy rain. GT offers soft, hard and wet. Trucks have standard tyres and wets. Qualifying starts on softs where available, so check the recommendation before leaving a wet garage.

| A GT in the spray | A Formula car in its service bay |
| --- | --- |
| ![A wet chase camera at Spa](docs/media/wet-chase.png) | ![A car stopped in its own box off the fast lane](docs/media/service-bay.png) |

**Press E to run the pit wall.** Queue a stint, set its lap count, choose the next tyres and fuel load, then listen for the readback. A pit call sends the car off the through lane into its marked garage bay. A clean stop takes four seconds. Damage costs extra time. Enable mechanical trouble in **F10 → Race & captions** to add the risk of tyre and suspension faults.

![A trackside marshal waves two yellow flags beside an illuminated caution panel](docs/media/marshals.gif)

**Watch the flags.** Foam distance boards break on contact. When debris lands on the road, listen for the sector number and wait for the all-clear. Heavy crashes bring out a flatbed. The engineer checks on the driver, and the recovery crew lowers the car into its bay. Choose **Force crash…** on the Hotlap HUD or pause menu to review the stunt. Press **Esc** to cancel and stay paused, or confirm to end the run. Some crash radio reactions include strong language.

**Take the wheel.** Pick your controller under **F10 → Race & captions → Controller setup**. Calibrate the triggers, let the controls settle at neutral, then steer or squeeze a trigger to take over from the AI at 1×. **Tab** hands control back. [Controller test guide](docs/Controller-test.md)

**Pick your broadcast.** Switch cameras with **C** and TV treatments with **V**. Adjust 80s tracking, focus, flares, shadows and captions under **F10**. Try the moving TV benchmark from the start screen. Press **F8** to mark a moment and **F9** to review the log or preview a private report.

## Play TrackLab 0.1

The following tour and films show the published version. The build instructions use the current development branch.

## What if that corner went uphill?

Drag a turn and watch the kerbs, run-off, braking boards and suggested line move with it. Pull the road up on the elevation graph, then swing the camera down to see how much of the exit a driver can still see.

![Moving corner nine at Ardenne Park, lifting it by 15 metres and inspecting the new crest in 3D](docs/media/workshop.gif)

**Try it at Spa.** Copy Spa-Francorchamps from the circuit library. Make the climb steeper and run both versions in a GT. Keep an eye on how soon the throttle bar fills as you come over the crest.

Start from scratch and you can choose the pit straight, adjust the width of the road and put a kerb exactly where you want it. TrackLab builds the pit lane and boxes, places the starting lights and divides the lap into three sectors.

<details>
<summary>Explore all six circuits and the elevation editor</summary>

Choose Ardenne Park, Porto Mare, Silver Basin, Eifel GP, Spa-Francorchamps or Circuit Zolder. Each is an editable starting point. The real-world layouts and elevations are approximations.

![The circuit library with the six starting layouts](docs/media/library.png)

Press **E** to edit the profile. Raise a point, undo a change or save the new layout under another name. Your original stays in the library.

![An editable elevation profile at Spa](docs/media/elevation.png)

![A bend taking shape in the opening blueprint sequence](docs/media/design.gif)

</details>

## One chicane. Three different braking points.

A Formula car can carry speed through the fast left. A GT rewards a clean exit. In a racing truck, you might need to start braking a whole marker board earlier.

| Pick a silhouette | Put your colours on it |
| --- | --- |
| ![All nine original cars and trucks in the game](docs/media/lineup.png) | ![Formula, GT and truck on the garage turntable with six different liveries](docs/media/garage.gif) |

**Nine vehicles, six livery designs per vehicle and three paint colours you can mix.** Pick the long nose, wing or cab you like. Give it a signature look and choose your driver and engineer. Customise a model and livery featured in the opening film and you’ll see your colours there too. Models in the same class share their handling.

<details>
<summary>Step inside the garage</summary>

![Choose your car, livery, driver and run plan](docs/media/garage.png)

| Under the visor | Out on the grid |
| --- | --- |
| ![A helmeted Formula driver](docs/media/driver.png) | ![Two Formula cars on the grid in the opening film](docs/media/grid.png) |

![GT livery from the opening sequence](docs/media/livery.png)

</details>

## Beat the driver you’ve been coaching

Leave the AI in charge for the out lap. Watch it warm the tyres, learn the bends and make small corrections. Call **Push harder** and listen for the reply. Once the AI sets a time, take the wheel and try to beat its best sector.

![The pit wall calling for a push lap with tyre feedback, split times and a live G meter](docs/media/pit-wall.png)

**Take the wheel with the arrow keys.** Feel the car give up grip when a tyre catches the grass. Hear the kerbs under one side of the car and gravel rattling under the floor. Press **Tab** to hand the car back, even in the middle of a lap.

**Stay on the pit wall.** Choose a long run, a push lap or qualifying. The engineer reads times to the millisecond, flags a missed line and asks for cooler tyres. The AI changes its braking and throttle to respond. Call the car in for service and send it back out to chase its own best.

## Put your circuit on television

| In the chase camera | From the trackside lens |
| --- | --- |
| ![Following a Formula car at Ardenne Park with the sector tower visible](docs/media/hotlap.png) | ![A GT climbing through Spa in a trackside TV shot](docs/media/racing.gif) |

Follow the car in chase view, look straight down at the racing line, or pull back to see the whole circuit. Switch to **TV** and let the director take over. The camera holds the bend as the car approaches, pans past the apex and picks it up again down the road.

**[Watch and hear a 32-second GT run at Spa](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.1/TrackLab-Broadcast.mp4)** · Headphones bring out the engine crossing the stereo field and the echo off the pit wall.

Press **V** for ’80s tape static, ’90s colour, the cooler 2000s feed or a clean picture. Press **H** to leave just the racing.

<details>
<summary>See the wheel camera, the aerial shot and the long lens</summary>

Stand on the brakes at the end of a straight. A narrow band of red builds behind the spokes and fades as you accelerate away. A light tap leaves the discs dark. Catch the wheel close-up at 0:11.6 in the opening film.

| Under braking | On the approach |
| --- | --- |
| ![Front disc at maximum heat](docs/media/brakes.png) | ![Close-up of the front wheel in the opening film](docs/media/intro-brakes.png) |
| ![Three Formula cars from overhead](docs/media/overhead.png) | ![Two cars coming down the straight](docs/media/approach.png) |

![A trackside pass at Ardenne Park](docs/media/sun.png)

</details>

## Miss the braking point?

Clip a marker board and it comes down. Hit a barrier and you might limp home with a bare rim. Hit it hard enough and the engineer asks if you’re okay.

| The impact | The ride home |
| --- | --- |
| ![A Formula car leaves the road and loses a wheel](docs/media/incident.gif) | ![The recovery crew lifting the damaged car and loading the flatbed](docs/media/tow.gif) |

Watch the replay from another angle as the flags come out. One of three recovery trucks lifts the wreck and takes it back to the pits. Press **Space** to skip the film or **Enter** at the garage for another go.

[See the full crash and recovery with team radio](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.1/TrackLab-Incident.mp4)

<details>
<summary>Try a staged crash on your own circuit</summary>

Pause with **Esc**, choose **Force crash** and confirm. This ends the current run. Your design, records and learned pace stay intact. If there’s no suitable barrier, your lap stays paused.

| From the gravel | Back to the box |
| --- | --- |
| ![The crane picking up a Formula car](docs/media/recovery.png) | ![The flatbed carrying the wreck past the garages](docs/media/pits.png) |

</details>

## Mix your own soundtrack

Press **F6** to bring up the Mix desk. Start with the keys in *After Hours*, bring in a bass line and add the beat and lead as you go. Switch to *Racing Game Menu* for a faster 165 BPM track. Dial up the tyre noise, turn down the crowd or give the engineer more room. Your settings follow you between the menu, circuit designer and hotlap. Music stays off on track until you switch on **Music while racing**.

<details>
<summary>Explore the Mix desk</summary>

![Eight individual channel levels, soundtrack selector and four synchronized instruments](docs/media/mix.png)

Drag a fader or use ↑ and ↓ to choose a channel. Adjust it with ← and →. Hold Shift to change one percent at a time. **R** switches race music on or off while the desk is open. **M** mutes everything. **Enter** and **Esc** close the desk and keep the mix.

</details>

TrackLab 0.1 is a single-car hotlap game. The multi-car shots in the trailer come from the in-engine opening film.

## First drive

[Download TrackLab 0.1](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.1) and choose the ZIP for your computer. Match its build ID to the one on the start screen. If you have the [source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/release/0.1), use the [build guides](#run-from-source) below.

- **macOS** — Extract the archive ending in `-macOS.zip` and open `TrackLab.app`. The universal build supports Apple Silicon and Intel. It is ad hoc signed and has no Apple notarization.
- **Windows x64** — Extract the entire archive ending in `-Windows.zip` and run `TrackLab\TrackLab.exe`. Keep the `.pck` and `data_…` folder beside it. The executable is unsigned.

Both builds include the .NET runtime. The operating system may ask you to confirm the publisher. Use a build from a source you trust.

Click or press a key to skip the KodeFoxx logo and opening film. Choose **About** or press **A** on the start screen for a quick guide and the build number. Choose **Hotlap** or press **F5**. Pick a vehicle and a run plan. For a first look, leave **AI driver** and **Racing line and sectors** on, then choose **Start hotlap**.

Choose your driver and engineer independently. Watch the five red lights come on. The AI leaves its pit box after two seconds. Press **F** to speed through the out lap and warm-up. Press a driving key at any point to take over. Press **X** during a valid flying lap to finish it before pitting. The chequered flag comes out at the next crossing. The AI heads for service. In manual mode, drive into your box or press **Tab** to hand over.

The clock starts at pit exit. Match **S1 in cyan**, **S2 in amber** and **S3 in purple** on the map and timing tower. Each crossing updates **Latest**. A valid flying lap sets records in **Best**. Normally the first timed lap is Lap 2. Call for qualifying on the out lap to start timing at the next crossing. The first complete lap can then count. A change of pace during a lap never grants time for a partial lap.

<details>
<summary><strong>Read the timing tower and see what the AI learns</strong></summary>

| Tower label | What the time covers |
| --- | --- |
| PIT | Part of a sector, starting at pit exit |
| PRAC | A complete sector during the out lap or warm-up |
| LAP | A flying split awaiting a valid finish |
| INV | A split on an invalid lap or a lap back to the pits |

**Confidence** tells you how well the AI knows the layout. The driver updates its memory as it completes sections of roughly 24 metres, starting on the out lap. An unfamiliar section can reach 55% confidence on the first pass and 90% on the next. The HUD shows the average across the circuit.

**Learned pace** is the average speed adjustment across the lap. The driver asks for more speed where the tyres held and the car stayed close to the line. It backs off where it slid or missed the line. A reading of +2% can include a faster straight and a slower hairpin. The adjustment is saved per circuit layout and car class.

**Planned speed** is the speed the AI wants *here*. It accounts for grip, the run plan and the braking distance to upcoming turns. Watch it drop before a tight bend. The large speedometer shows how fast the car is actually going.

The AI can miss the apex slightly on unfamiliar corners. Its mistakes shrink as the same sections become familiar. The G meter shows the resulting loads on the driver. **LAT** reads positive to the right, **LONG** reads positive under acceleration and negative under braking. The peak tracks the highest combined driving load this stint.

</details>

<details>
<summary><strong>Driving controls, run plans and pit stops</strong></summary>

| While driving | Action |
| --- | --- |
| ↑ or W · ←/→ or A/D | Accelerate and steer |
| ↓, S or Space | Brake. Hold at rest for about 0.6 seconds to reverse |
| Tab | Switch between manual and AI, returning to normal speed |
| 1 · 2 · 3 · 4 | Pit wall commands for the AI. Run plan, conserve, push harder or qualifying |
| F10 | Open graphics settings. The race pauses |
| F11 or Alt + Enter | Toggle full screen |
| C | Cycle chase, overhead, whole circuit and trackside TV cameras |
| V | Switch between the clean image and 80s, 90s or 2000s TV filters |
| H | Hide or restore the timing, map and instruments |
| B · M | Toggle the guide or mute sound |
| F | Cycle 1×, 2×, 4× and 8× with the AI driving |
| P | Request a pit stop now, giving up the current lap |
| X | Request the chequered flag and a pit stop after this lap |
| F6 | Open the Mix desk, pausing a live lap |
| F7 | Open the flag guide and preview a signal |
| R | Reset to the box and start a fresh stint |
| F8 · Shift + F8 | Mark a moment in the local playtest log or reveal the file |
| F9 | Read or pin the live session log |
| Esc | Pause, resume, return to the editor, stage a crash or exit the game |

For gamepad control, select manual driving or press **Tab** first. Steer with the left stick, accelerate with the right trigger and brake with the left trigger.

To spectate, leave the AI on and choose **TV**. Move the pointer to bring the floating controls back. The camera and filter are independent, so you can also drive from the chase view with any of the four looks. The game starts with the 90s filter and remembers changes. The filter leaves timing and instruments sharp.

**Long run** starts with a full tank and a conservative AI pace. **Push lap** uses a medium load. **Qualifying** uses less fuel and a faster pace. On flying laps in the two faster plans, the AI can take a tighter line over an inside kerb. The AI requests service below 9% fuel or above 80% tyre wear. In manual mode, follow the pit entry and stop near the centre of your box. Service takes four seconds, replenishes fuel and tyres, and restarts the out lap. Session records and driver knowledge survive a stop.

The engineer reads timed laps and sector splits to the millisecond and calls out time gained or lost on a sector against the existing record. Listen for radio checks, pit instructions, flags, tyre warnings and the driver’s reply after a heavy hit. Both voices are synthesized offline. Each dialogue cue has at least three readings per voice. Listen for acknowledgements after a sector gain or a slower lap. Turn off **Radio voice** in Hotlap setup for captions only. The radio shares the screen with the instruments, so hiding the HUD also hides driving captions. Use **F7** to see all 11 signals. Select a row during Hotlap for a three-second test. A preview never changes the race result. Blue is available for preview only because there is no passing traffic in a single-car session.

![The marshal guide and pit radio beside a Formula car starting from its box](docs/media/flags.png)

</details>

<details>
<summary><strong>Full screen and the 3D benchmark</strong></summary>

Choose **Graphics** on the start screen or press **F10**. Use **F11**, **Alt + Enter** or the full-screen button to change display mode. On macOS, **Control + Command + F** also works. On a keyboard that reserves the function keys, hold **Fn**.

![Graphics settings, with three rendering profiles and a benchmark button](docs/media/graphics.png)

Start with **Balanced**. It limits the 3D image to about 2.3 million pixels and keeps text at display resolution. **Native** uses the full resolution. **Performance** reduces 3D resolution, switches off edge smoothing and starts with shadows, lens flares and cinematic focus off. Switch individual effects back on to compare.

Choose **Run benchmark** from the start screen's graphics panel. Three camera moves show the current car and circuit for about 12 seconds. The first second warms up the renderer. The result shows average FPS, how long 95% of frames took or less, and the number of frames that took 50 ms or more. Compare profiles at the same window size and on the same circuit. This measures rendering, so a busy racing session may run differently. Press **Esc** to cancel. Resizing cancels the test.

To close TrackLab, choose **Exit game** on the start screen or the Hotlap pause menu and confirm. Press **Esc** to cancel.

</details>

<details>
<summary><strong>Design and save your own livery</strong></summary>

Choose Formula, GT or Truck, then pick one of three models and six livery patterns. Each class has its own six starting palettes. Change the primary, secondary and detail colours to make a livery your own. The model and paint choices are cosmetic. The vehicle class determines handling and performance.

Drag the car to inspect it from all sides. Choose a paint channel, then pick a swatch or open **Mix** to select a hue, saturation and brightness. The garage remembers the last model and pattern you chose for each class. Each combination keeps its own colours between sessions. Resetting the paint restores the original palette for the current model and pattern only.

</details>

<details>
<summary><strong>Build your first circuit and learn the editor shortcuts</strong></summary>

Choose **Open designer** or press **Enter** on the start screen. Try the editable Ardenne Park, Porto Mare, Silver Basin, Eifel GP, Spa-Francorchamps or Circuit Zolder examples from **Circuit library**. Click the circuit name in the designer to reopen the library.

1. Choose **New**. Place at least three points with the mouse. Leave a long straight and clear space to one side for the pits. Click the first point or press **Enter** to close the loop.
2. Drag a corner and adjust its radius in the right panel. A smaller *fitted* value means the requested bend would consume too much of a neighbouring straight. Move points apart to give the bend room.
3. Press **E** and drag a profile dot vertically, or use the selected point's **Elevation** slider. Check the steepest grade. The curve between points and the pit ramps update automatically.
4. Try **K** and click a road edge to put a kerb on that side. Click it again to remove it. **Shift-click** restores automatic placement for that corner. The panel also offers both sides.
5. Press **P** and click a straight to move the pits and grid. The **Pit side** control pins the current straight. Clear **Start straight** to let the editor look for space again.
6. Press **B** for the suggested line and sectors, **L** for a camera preview or **F5** to drive. Save a named copy before switching projects.

The editor fits 300, 200 and 100 m boards on the approach to a corner where there is room. Zoom in or enable the guide with **B** to read the labels. Short straights can have fewer boards. The lights mark the starting gantry. Broken boards return at the next session.

**If the car can’t climb away from the pit box**, flatten the pit straight in the elevation editor or change the class or fuel plan in Hotlap. The garage checks the initial climb with the selected fuel load. You can still build steep sections elsewhere.

**If Hotlap won't start**, close the loop, resolve road or pit overlaps and leave at least 72 m of usable straight between bends. Shorten neighbouring radii or move the pit lane to another straight. Overlap checks use the plan view, so raising a crossing will not produce a working bridge.

| In the designer | Action |
| --- | --- |
| V · D | Select and move points, or draw. Double-click road in Select to insert a point |
| Backspace or Delete | Remove the selected point |
| G · Shift | Toggle 10 m snapping or hold Shift while placing or moving a point |
| I · Forest button | Show or hide handles, or toggle forest scenery and guardrails |
| H, right-drag, middle-drag or Space-drag | Pan |
| Scroll or pinch · F | Zoom or fit the circuit |
| Tab | Switch between Design and 3D view. Drag in 3D to orbit |
| Space · Esc in preview | Pause playback or return to the previous view |
| T · Esc | Choose a theme or cancel a drag, dialog or tool |
| Ctrl/Cmd + D | Copy the current track, including edits that have not yet been named |
| Ctrl/Cmd + N, O, S | New, open, save |
| Ctrl/Cmd + Z · Ctrl/Cmd + Shift + Z | Undo or redo. One drag is one edit |

The editor allows 256 points with 6 m minimum spacing, a uniform width from 12 to 22 m, requested radii from 12 to 300 m, and heights from −50 to 150 m. With the profile open, use left and right to select a point, then up and down to move it in 0.5 m steps. Hold Shift for 0.1 m precision. Length is measured along the horizontal centreline. Heights are relative to the design's own reference level.

</details>

<details>
<summary><strong>Review a playtest or report a problem</strong></summary>

If something feels wrong, press **F8**. The game marks that instant without stopping the lap. Press **Shift + F8** to show the current file in Finder or Explorer. On some keyboards, hold **Fn** as well.

Press **F9** or choose **Log**. Filter by track events, team radio, problems or markers. Click an event for detail, step back through previous runs or choose **Pin live log** to watch the newest entries as you drive. Each view holds up to 500 events. The [logging guide](logging.md) describes the full file, event fields and troubleshooting checks.

![TrackLab session log open beside the chase view](docs/media/session-log.png)

Each launch writes a local file under `runs/` in the game's user data folder. It includes build and hardware details, circuit names, car and camera settings, pit visits, sector times, lap events, sampled performance, warnings and errors. On track, markers include braking, slip, speed, position, tyre state and the mix settings for kerbs, grass, gravel and scrub. The log also catches short tyre contacts and heat warnings between samples. Mix settings describe what the game asked the mixer to play. Speaker volume is unknown. The game keeps the latest 20 runs, up to 4 MiB each. It records no video or microphone audio and uploads nothing.

For a quick summary from a checkout with Node.js, run the commands below. The first reads the latest playtest. The second compares the last three.

```sh
node tools/review-run.mjs
node tools/review-run.mjs --last 3
```

A missing exit entry can mean the game is still open or stopped unexpectedly. To [report a problem](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/new/choose), include the build ID, what you noticed and the relevant marker. Check any log excerpts for personal information before posting them publicly.

</details>

<details>
<summary><strong>Find saved circuits, timing records and logs</strong></summary>

The editor autosaves a single working copy. **Save** creates a separate named design or asks before replacing one. Opening a different circuit changes the working copy. Undo history covers up to 128 edits in memory.

[Godot's user data directory](https://docs.godotengine.org/en/stable/tutorials/io/data_paths.html) is usually `~/Library/Application Support/Godot/app_userdata/Kf.TrackLab/` on macOS and `%APPDATA%\Godot\app_userdata\Kf.TrackLab\` on Windows.

| File or directory | Contents |
| --- | --- |
| `session.json` | Autosaved working copy |
| `circuits/*.json` | Named circuits. Keep hashed filenames intact when copying between machines |
| `*.json.bak` | Previous circuit or session on overwrite. If a working copy is missing or unreadable, the loader checks this backup. A removed named project stays out of the library |
| `timing/*.json` | Best lap, best sectors and learned pace adjustments by car class and layout |
| `garage.json` | Selected model and pattern per class plus custom colours for all 54 combinations |
| `preferences.cfg` | Theme, vehicle class, driver, camera filter and mute setting |
| `telemetry.sqlite3` | Local 0.2 run history, traces and corner evidence |
| `runs/tracklab-*.jsonl` | Per-launch diagnostics, F8 markers and performance samples |
| `tracklab.log` and `tracklab.log.1` | Current and previous event logs |

Renaming a circuit keeps its records. Changing geometry, elevation, scenery, kerbs or pit configuration can create a separate timing file. In 0.2, manual, assisted and AI times have separate records. Older times without an owner stay unclassified. Grass, gravel, exceeding track limits or a barrier impact can invalidate a flying lap.

</details>

## Run from source

<details>
<summary><strong>macOS · Build and run on Apple Silicon or Intel</strong></summary>

Install [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/), the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) and Git with SHA-256 support. The [SDK configuration](global.json) requests 11.0.101 and allows later 11.0 feature bands. The first run needs NuGet access.

Put `dotnet` and `godot` on your PATH or set `GODOT` to the full path of the executable inside the app. The scripts also recognise a local toolchain under `.tools/`.

```bash
git clone --branch release/0.2 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
bash tools/preview.sh
```

The script compiles the game, imports assets and launches TrackLab. To edit the project in Godot, open [project.godot](project.godot).

To make a ZIP, install the matching [Godot .NET export templates](https://godotengine.org/download/archive/4.8-stable/), Node.js and the Apple command line tools. Run `bash tools/export.sh macos` for the universal Mac build or `bash tools/export.sh` for both platforms. Find the app and versioned archives in `Builds/`.

</details>

<details>
<summary><strong>Windows · Build and run on x64</strong></summary>

Install [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/), the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) and Git with SHA-256 support. The [SDK configuration](global.json) requests 11.0.101 and allows later 11.0 feature bands. The first run needs NuGet access.

Open PowerShell with `dotnet` and `godot` on your PATH. If the editor has a versioned filename, set `$env:GODOT` to its full executable path.

```powershell
git clone --branch release/0.2 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
.\tools\preview.ps1
```

The script builds C#, imports assets and launches TrackLab. To package it, install the [Godot .NET export templates](https://godotengine.org/download/archive/4.8-stable/), open [project.godot](project.godot), and select **Project → Export → Windows Desktop**. Export into an empty folder. Keep the executable, pack, runtime directory and third-party notices together.

</details>

<details>
<summary><strong>Run tests and prepare a release</strong></summary>

### Check a change

Run the three console test projects on either platform. If the SDK is installed only under `.tools/`, first run `source tools/env.sh` in Bash.

```sh
dotnet run -c Release --project Tests/GeometryTests.csproj
dotnet run -c Release --project Tests/Storage/StorageTests.csproj
dotnet run -c Release --project Tests/Racing/RacingTests.csproj
```

The racing suite exercises all three classes and all three plans on the eight examples and a compact circuit. It checks out laps, warm-ups, flying laps, sector totals, service, manual recovery, grades, surfaces, barriers and learned pace. A useful manual check is to edit a hill, undo once, reopen a named save, drive through the pit exit and switch between AI and manual in a braking zone.

```bash
bash tools/preview.sh --headless -- --smoke
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --gallery --brake-view
```

Smoke tests use a temporary profile. The game checks both voice banks, a torn tyre, two wheel-loss scenarios, a replay with a frozen lap clock, a tow to the pits, restart and skip. The tyre probe measures the audio after the tyre limiter, including stationary and muted checks. Add `--log-probe` after `--smoke` to verify a deliberate warning and a caught managed exception in that profile. Run `node --test tools/review-run.test.mjs` to test the report reader. Gallery mode needs a display. It checks flare occlusion against a panel in front of the light, switches focus between targets at 8 m and 24 m, measures chase and TV frame rates and writes screenshots into `Builds/`.

See the [release checklist](docs/Release.md) for branch naming, build stamps, media updates and package verification.

</details>

<details>
<summary><strong>How the simulation works and where to tune it</strong></summary>

- [Geometry](Core/Geometry.cs) fits circular arcs between straights, generates kerbs and pit merges, and smoothly interpolates elevation. [Examples](Core/Examples.cs) stores editable control points in metres.
- [RaceLine](Core/RaceLine.cs) smooths a path within the road and estimates GT speeds from curvature, acceleration and braking. Green suggests carrying speed, amber easing off, red braking. The braking point changes with vehicle, tyres and gradient.
- [Vehicle](Racing/Vehicle.cs) sets mass, power, gearing, grip, drag and downforce. The 120 Hz bicycle model shares tyre grip between turning and braking. Grade affects gravity and wheel load. Paint, kerbs and the pit lane reduce grip. Grass and gravel add resistance. [SurfaceMap](Racing/SurfaceMap.cs) handles the pit wall, outer tyre barriers and forest guardrails. Suspension and individual wheel dynamics are outside this model.
- [RaceControl](Racing/RaceControl.cs) uses speed into the barrier to distinguish a scrape from a damaging hit. [Recovery](Editor/Recovery.cs) records the approach and the first moments after impact at 120 Hz. It plays the car poses back against live scenery and simulates the loose components again. The truck follows a staged approach and a pit-lane shot. The scene uses directional shadows and translucent shafts to approximate sunlight in the trees. [Lens flares](Editor/LensFlares.cs) follow the sun, vehicle lamps, start lights and marshal panels. The camera checks opaque depth before drawing reflections under the broadcast filter and HUD. [Cinematic focus](Editor/CinematicFocus.cs) measures the subject along the camera axis. The [bokeh shader](Editor/Bokeh.cs) softens scenery beyond that range and feathers tyre marks to match. [TrackEquipment](Core/TrackEquipment.cs) places distance boards and the starting gantry. [DriverDynamics](Racing/DriverDynamics.cs) measures G from changes in velocity before barrier corrections.
- [Driver](Racing/Driver.cs) plans the approach to each corner, accounts for class-specific grip and downforce, and adjusts pace as the car completes each section. Abrupt corners and extreme slopes can still defeat the driver. Use **R** to recover. [HotLap](Racing/HotLap.cs) handles timing, fuel plans and service.
- [TyreContact](Racing/TyreContact.cs) checks the surface under four tyre positions for audio and skid marks at 120 Hz. [TyreSynth](Editor/TyreSynth.cs) adds speed-dependent kerb strikes, gravel impacts, grass and tyre scrub to the field recordings.
- [Director](Editor/Director.cs) chooses a camera from the car’s position and the visible road ahead. [BroadcastAudio](Editor/BroadcastAudio.cs) estimates relative velocity, applies Doppler pitch to the moving sources and uses distance, stereo panning, two early reflections and reverb to place the feed. Stand proximity, terrain and the pit lane influence the echo. Radio and music bypass this processing.
- [TrackAudio](Editor/TrackAudio.cs) mixes the engine loops with generated exhaust pulses, overrun, wind, shift transients and tyre feedback. [Intro](tools/intro.mjs) and [ambience](tools/ambience.mjs) render the bundled music and venue audio. Node.js runs the audio generators, release stamp and packaging checks.
- When upgrading the engine, keep the .NET SDK package in [Kf.TrackLab.csproj](Kf.TrackLab.csproj), the project feature version and the template version in [export.sh](tools/export.sh) aligned. Run the tests and both exports after a toolchain change.

### Edit the opening film

Edit the ordered [OpeningShots](Editor/OpeningShots.cs) list to change the cuts, camera, captions or cars. Use a circuit name from [Examples](Core/Examples.cs). Each section is a zero-based control point or `null` for the start line. Distances are in metres and times in seconds. Put the camera car first in every driving shot. Each car reads the garage colours for its class, model (0–2) and pattern (0–5) without changing the saved selection.

The 2.4-second [KodeFoxx cue](tools/studio-sound.mjs) plays before the film. Count these shots from the first blueprint frame, at 0:02.4 in the recording. The livery shot starts at 2.20 seconds and cycles three paints on the same GT. The grid appears at 4.45, the Formula pass at 5.80, the GT chase at 6.50, and the truck at 7.67. The sequence goes overhead at 8.39 and cuts to the front brake at 9.195. Two downshifts lead into the long-lens approach at 10.00 and the trackside view at 11.54. The car passes the lens at 12.22. The crash shot starts at 12.72 and the wheel comes off at 13.42. Check the title at 14.39 and menu reveal at 16.50 against the 17.5-second soundtrack. The gallery captures thirteen intro frames from twelve shots.

On macOS, run `bash tools/capture-intro.sh` to capture a new 1280 × 800 preview at 30 fps. Godot renders the actual shots and audio into temporary files. The script encodes them as `Builds/TrackLab-Intro.mp4` including the opening seconds of the menu. The game always renders the intro live. Use `bash tools/capture-intro.sh broadcast` to capture a 32-second GT run at Spa, with four seconds in chase view followed by 28 seconds of TV coverage. Use `bash tools/capture-intro.sh incident` for the scripted run-off at Ardenne Park. Each recording also updates its corresponding README GIF. The incident film includes the radio exchange, replay and return to the garage.

</details>

## References and credits

Designed by Yves Schelpe and Codex · KodeFoxx

<details>
<summary>Inside the game · About TrackLab</summary>

![The KodeFoxx logo, quick guide and build details](docs/media/about.png)

</details>

The opening and About screen use the [KodeFoxx Projects](https://github.com/KodeFoxx-Projects) studio logo. See the [studio artwork and sound credits](Assets/Studio-LICENSE.txt).

TrackLab source is available under the [MIT licence](LICENSE). Third-party media, fonts and runtimes retain the licences listed below.

The development build includes [SQLite and .NET provider notices](Assets/SQLite-LICENSE.txt).

The real-world examples use approximate shapes, heights and turn radii. The pit lanes, sectors and scenery are generated. These are editable interpretations for play, with no homologation or engineering validation.

<details>
<summary><strong>Circuit references, design research and asset licences</strong></summary>

- The width controls draw on [FIA Appendix O, §7.3](https://www.fia.com/system/files/documents/appendix_o_2026_published_03112026_3.pdf#page=18). TrackLab applies one width throughout, including the grid.
- Flag colours and meanings draw on [Formula 1’s guide to flags](https://www.formula1.com/en/latest/article/the-beginners-guide-to-formula-1-flags.T5DqOqbWI6S4Va8Y5yMld). TrackLab uses simplified rules for a single car.
- Livery research included [Andy Werner on designing in 3D](https://prod.pdg-pcom-contenthub.pdcp.porsche.digital/stories/design/how-to-design-a-porsche-racecar-livery-with-andy-werner/) and [Andy Blackmore on fitting graphics around bodywork](https://www.fcpeuro.com/blog/qa-with-andy-blackmore-the-man-behind-fcp-euros-2019-livery). The fictional vehicles and patterns in TrackLab are original.
- Circuit references include the [Spa-Francorchamps map](https://www.spa-francorchamps.be/assets/e70cff50-ae5d-4aaa-896b-54c8a953a357/all-plan-acces.pdf#page=3), [Nürburgring GP profile for Eifel GP](https://overcut.gg/tracks/nurburgring), [Zolder elevation profile](https://overcut.gg/tracks/zolder), [Lotus on Track's Zolder guide](https://www.lotus-on-track.com/circuit-guides/zolder/) and [Gridtime's Zolder layout](https://gridtime.aluxzenlabs.com/en/circuits/be/circuit-zolder).
- For background on exit priority, trajectory planning and repeated-lap learning, see [Driver61](https://driver61.com/uni/different-corner-technique/), [Kapania, Subosits and Gerdes](https://arxiv.org/abs/1902.00606) and [Rosolia and Borrelli](https://arxiv.org/abs/1901.08184). TrackLab uses simpler rules for interactive editing and driving.
- [Kenney Interface Sounds](https://kenney.nl/assets/interface-sounds), [Racing Game Menu by MintoDog](https://opengameart.org/content/racing-game-menu) and the [garage recordings](Assets/Interface-LICENSE.txt) are CC0. The game also includes four original synchronized stems. See [team radio credits](Assets/Radio-LICENSE.txt) for the voices and [the generator](tools/radio/generate.py) for offline speech assembly.
- [vinish.dev](https://vinish.dev/free-sound-effects) supplied [engine, skid and shift sounds](Assets/Audio-LICENSE.txt) under CC BY 4.0. TrackLab loops, pitches and layers the clips. [Freesound recordings](Assets/SurfaceAudio-LICENSE.txt) and [Kenney trackside models](Assets/Trackside-LICENSE.txt) are CC0.
- [Inter](Assets/Inter-LICENSE.txt) and [Barlow](Assets/Barlow-LICENSE.txt) use the SIL Open Font License. Retain the [Godot](Assets/Godot-LICENSE.txt), [Godot third-party](Assets/GodotThirdParty-LICENSE.txt), [.NET](Assets/DotNet-LICENSE.txt) and [.NET third-party](Assets/DotNetThirdParty-LICENSE.txt) notices in redistributed builds.

</details>

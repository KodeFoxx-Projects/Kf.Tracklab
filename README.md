[![The sun drops behind the Formula car as rain sweeps across the track in the TrackLab 0.4 opening film](docs/media/04-hero.gif)](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-Intro.mp4)

# TrackLab 0.4 · Draw a circuit. Drive it. Teach the AI your line.

**[Download for Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-Windows.zip)　·　[Download for Mac](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-macOS.zip)**

Make the last corner a little wider. Let the AI set a time, take over on the next lap and see how early you can get back on the throttle. Hand the car back and watch from the grandstand as the AI tries your exit.

**Offline single-player** · 14 layouts across 10 venues · 11 vehicles · Keyboard, mouse and Xbox controls

[First drive](#first-drive) · [Controls](#controls) · [Watch the opening film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-Intro.mp4) · [Behind the shots](docs/Opening-04.md) · [What’s new](CHANGELOG.md) · [Build from source](#run-from-source)

## Take the runway or thread the streets

| Heathrow · Three layouts | Antwerp · Three layouts |
|---|---|
| ![Aerial view of a runway, a bend being edited and the two cup cars racing](docs/media/04-heathrow.gif) | ![From the cathedral skyline to a racing truck on the streets of Antwerp](docs/media/04-antwerp.gif) |
| Turn a disused airfield into a speed trap. Brake beside a parked aircraft and aim for the next taxiway. [Explore the layouts](docs/media/04-circuit-Heathrow.png) | Run alongside the Scheldt with the cathedral above the roofs. Watch the walls as the road narrows. [Explore the layouts](docs/media/04-circuit-Antwerp.png) |

Start with **Circuit library → Heathrow → Runway**. Press **F5**, pick the M2 CS and let the AI leave the pits. Press **Tab** to drive and **Tab** again to hand back. Cycle **C** until you reach **TV** to watch from trackside.

## Make it yours

| Reshape a corner | Paint the grid |
|---|---|
| ![Editing the radius of Turn 5 from 19 to 53 metres](docs/media/04-editor.gif) | ![Three M2 paint schemes changing during a pass](docs/media/04-livery.gif) |
| Pull a bend open and watch the kerbs follow. Save a second layout and try the same straight with a different exit. | Pick from **216 liveries** and **154 sponsors**. Choose a number from 0 to 99, mix your colours and paint the helmet separately. |

Trace a local reference image, set the scale and place scenery beside your circuit. The reference stays on your computer. Each layout gets its own [circuit card](docs/media/04-circuit-Library.png) and a [loading card](docs/media/04-loading.png) built from the road you drew. A short in-game flyover takes you down to the pits.

**One clean corner is enough.** Even if you lose the lap at the next bend, you can still teach the AI something. Listen for the engineer to tell you when the team has saved your line, measured a gain or adopted it.

## Teach one corner

1. **Set a reference.** Choose **Circuit Zolder → Hotlap → Formula → Push lap**. Leave recording on. Let the AI finish the out lap, warm-up and a timed lap.
2. **Try a different exit.** Press **View** on Xbox or **Tab** on the keyboard before braking. Follow the corner marker and keep the exit clean for another 80 metres. The engineer can coach you while you drive. Your AI teammate stays quiet.
3. **Hand back.** Press the same button again. Look for **AI trying your line**. Pause to see the lap and sector bests for each driver. Only a complete, valid solo lap sets a personal record.

![The speed graph and Zolder map follow both cars through Turn 6 in an isolated teaching demo](docs/media/teaching-03.gif)

### Did that late apex pay off?

Press **J** to paint both lines on the road. Your path is orange and the AI’s is cyan. In **Run history → Corners**, follow both paths from the same entry. Check who was quicker at the exit, then check again 80 metres later. Sometimes the slower apex wins the straight.

The AI can test an exit in a private simulation. **Line learned** means the AI can try it. **AI lap test passed** means a simulated lap actually improved. If the line repeatedly loses time or runs wide in comparable conditions, the AI can give it up. [Read the corner-learning guide](docs/Corner-learning.md).

<details>
<summary><strong>How the AI checks your line and remembers a clean corner</strong></summary>

**Pause** for a side-by-side comparison of your lap, sectors and telemetry with the AI. Open **Run history → You vs AI** to review a saved session. A † marks a clean standalone sector and an asterisk marks an unofficial time. [How to teach an unconventional exit, try a V-line and read the engineer's feedback](docs/Corner-learning.md).

1. Pick **Circuit Zolder → Formula → Push lap**. Leave **Run history → Recording** on. Let the AI finish a timed lap for an immediate comparison, or take over early to save a corner for later.
2. Take over **before braking** with **View** or **Tab**. Use the left stick, **RT** for throttle and **LT** for brake. The engineer can still coach you. Driver replies stop as soon as you take control.
3. Watch the ring on the map and fill the **Show your line** bar through the exit. **Line learned** shows how much you gained. Hand back with **View** or **Tab** and look for **AI trying your line** on its next attack. A track-limits mistake breaks the current sample. Earlier lessons survive and you can demonstrate another clean corner once the caution clears. Handing back inside the corner cancels that sample. A mixed lap is marked **Assisted**.
4. To demonstrate a full lap, take control before the start line and keep it through the next crossing. A clean lap beating the AI can earn credit for linked corners where your better exit carried more speed into the next turn. Only full manual laps can set a manual best or ghost.
5. In **Run history**, read **Engineer notes** for the turn, gain and decision. The AI blends your line and speed into its next attack and reverts after two comparable slower or failed attempts. For a repeatable approach, select a rounded bend in Design and choose **Practise**. Run the reference, then press **Tab** to drive the attempt.

**Saved a corner before the AI set a time?** Start another **Push lap** or **Qualifying** session with the same circuit geometry, car class, water level and tyre compound. While you prepare, the game can run a private AI lap to check those corners. A candidate needs a quicker split and a competitive exit. The AI then tries your line and keeps it only if both that section and its clean lap improve. Simulated comparisons stay off the leaderboard.

Demonstrations stay local. Turning recording off skips both saving and recalling demonstrations. The dry line planner can still test alternative entries and apexes in the background. Brushing the pit entry can cost the current lap. If you stay on the racing line without requesting a stop, you can continue teaching after the caution clears.

**Compare your line with the AI.** Press **J** in Hotlap to paint the latest recorded sections in orange for you and cyan for the AI. Press **J** again to restore the previous guide. For a saved run, open **Run history → Compare lines**. Select each pass with the arrows and move the pointer over the map to magnify the bend. The fastest timed pass is selected first, or the longest section if that driver has no timed lap. Partial lines are available even when a lap cannot set a ghost.

Formula and GT gain more grip at speed, with the strongest effect in Formula. Truck keeps its weight and full low-speed steering range. At speed, the last bit of stick travel asks for less steering to limit scrub. With a gamepad, **LT** builds pressure progressively. **ABS** indicates that the game is reducing brake demand as each axle runs out of grip. **TC** indicates a cut in drive torque. Power returns smoothly as you unwind the stick. Lifting **RT** cuts the demand immediately. The bars still show your trigger inputs. Brake in a straight line for the shortest stop and ease off as you turn. The assists use estimated tyre forces. TrackLab does not simulate individual wheel speeds.

See the [Windows controller setup and tests](docs/Controller-test.md).

</details>

## Build the corner you want to drive

[Bank a corner](#bank-a-corner) on Highbank Oval, [compare lines](#find-the-faster-exit) through the same chicane or [run a qualifying stint](#call-a-qualifying-stint) in the rain. When the car comes in, [compare the laps](#chase-your-ghost) and take your own best time back onto the circuit as a ghost.

## Bank a corner

![Formula car leaning into a banked turn at Highbank Oval](docs/media/highbank.png)

**Can you take the same left as quickly with the road flat?**

1. Open **Circuit library**, choose **Copy** on Highbank Oval and name your version. Select the lower-left point, **Corner 01**.
2. If the guide is hidden, press **B**. Pick **Truck** above the map and note the estimated apex speed. Click the **−14°** value beside **Banking** to level the turn. Watch the estimate change.
3. Drag **Banking** left to lift the outside edge again. On a right turn, drag right. You can ask for up to 18° either way. The editor limits the roll where there’s too little road to blend it in.
4. Press **Tab** to orbit the circuit in 3D. Press **F5**, choose a run plan and select **Start hotlap**. Drive the bend in the truck, then try it in a Formula car.

![Highbank Oval in Design with Corner 01 selected, the truck braking estimate above the map and the banking slider set to 14 degrees left](docs/media/banking.png)

*Above the circuit, switch classes to compare the braking point and apex speed. At right, change the banking without moving the centreline. The 15 m track width and 195 m corner radius stay the same.*

### Draw a chicane in one drag

Press **C** in Design and drag sideways on a straight of at least 90 m. Pull the other way to reverse the chicane. Check both radii, kerbs and heights before releasing. **Esc** cancels the preview. One undo removes the whole chicane.

![Moving a corner at Ardenne Park, raising the road and inspecting the new crest in 3D](docs/media/workshop.gif)

Press **E** and drag a dot on the elevation profile. The road, run-off, automatic kerbs and suggested line move together. Check [the elevation profile](docs/media/elevation.png), then press **L** to see how late the exit comes into view.

<details>
<summary><strong>Start from a blank map, solve an overlap or share a circuit</strong></summary>

[Browse the circuit library](docs/media/library.png) or open **New**. Place at least three points, leave one clear straight for the pits and click the first point to close the loop. Drag a point to change the bend. A smaller fitted radius means the corner would otherwise eat into its neighbour.

- **Choose a starting point.** Meadow Club has six turns for quick experiments. Try Ardenne Park, Porto Mare, Silver Basin, Eifel GP, Spa-Francorchamps or Circuit Zolder for longer runs. Highbank Oval puts the pit lane on the flat.
- **Shape the road.** Adjust the width from 12 to 22 m, request radii from 12 to 300 m and set heights from −50 to 150 m. Place up to 256 points at least 6 m apart. Length follows the horizontal centreline.
- **Set the kerbs.** Press **K** and click an edge. Click again to remove the kerb or Shift-click to restore automatic placement. Choose **Both** in the corner panel to cover both sides.
- **Place the pits.** Press **P** and click a straight. The grid, lights, entry, service bays and exit follow it. Change **Pit side** or clear **Start straight** to let the editor choose again. The approach gets distance boards where there’s room.
- **Fix a conflict.** Click the numbered arrows on a warning to inspect each side of an overlap. Adjust the radius or move a point. Leave at least 72 m of usable straight for the pits. Flatten a steep pit exit if the selected car can’t pull away. Crossings still count as overlaps at different heights.
- **Keep a version.** Save a named design before opening another. **Copy current** includes unsaved edits. **Circuit library → Autosaves** keeps up to 24 revisions. Preview one and choose **Restore a copy**.
- **Share just the circuit.** Choose **Export** in the library. Your friend can open the `.tracklab` file with **Import**, preview it and choose **Import a copy**. The file leaves out settings, logs, records and driver memory.

![The opening film traces a circuit over the designer grid](docs/media/design.gif)

</details>

## Find the faster exit

A fast first apex can leave you on the wrong side of the road for the next turn. **Try the compromise at Circuit Zolder.**

1. Select **Corner 06** with **Formula** chosen in the line guide. Click **Practise**. Let the AI finish the **Reference** run.
2. Try **Late apex**, **Wide entry**, **Compromise** or **V-line**. On a suitable bend, try **Kerb** to clip the painted inside edge. Each attempt starts with the same rolling approach, fuel and tyres. The clock keeps running past the exit, so the speed you carry down the straight counts.
3. Compare entry, minimum and exit speed. Press **R** to repeat the run. Two consistent AI runs more than 0.02 seconds quicker than the reference can teach the driver that line.
4. Press **Tab** to try it yourself. The AI sets up the approach and hands over at the gate. **Esc** returns to Design.

![Formula practice result at Zolder turn six showing the learned Compromise line, three speeds and the time gained against Reference](docs/media/practice.png)

*Read the top strip for exit speed and the lower strip for time gained. In this run the Formula car exits at 221 km/h and gains 0.147 seconds. A negative time means quicker.*

Practice uses a dry circuit and keeps your lap records intact. Leave **Run history → Recording on** to carry the AI’s line choices into later runs on the same layout and class.

## Choose a car for the job

![Five Formula liveries and live colour mixing in the Zolder garage](docs/media/garage-03.gif)

Open **AI driver** or **Engineer** to try a voice. Use **Listen** to preview your choice. Choose a different engineer without changing who drives. Press **X** on a controller to jump straight to the lists.

<details>
<summary><strong>See the Formula, GT and truck turntables</strong></summary>

![The garage turntable shows the Vela F26 Formula car, Volante RS GT and Boreal HX truck in different liveries](docs/media/garage.gif)

</details>

A **Formula** car gains grip with speed. A **GT** rewards a clean exit. In a **Truck**, try braking a board earlier. Switch between them on a circuit you know and listen for the kerbs, the gravel under the floor and the air release as the truck brakes.

| Renault Clio Cup | BMW M2 CS Racing |
|---|---|
| ![Yellow Clio Cup at Meadow Club](docs/media/04-clio.png) | ![BMW M2 CS Racing at Heathrow](docs/media/04-bmw.png) |
| Start at **Meadow Club**. This five-speed, front-drive hatch takes a kerb in stride. Lift a little if the nose pushes wide. | Try **Heathrow Runway**. Brake in a straight line, then unwind the wheel as the rear tyres put the power down. |

Formula, GT and truck each have three bodies. The two one-make cars each have their own handling, gearing and lap history. Drag the car around in the garage to check a number or a sponsor from the other side.

[View the cars from three angles](docs/Vehicle-review.md) · [Pick a sponsor](docs/media/04-studio-sponsors.png) · [Design a helmet](docs/media/04-studio-helmet.png) · [Meet the driver](docs/media/driver.png)

### Drive through a shower

| The spray behind a Formula car | A GT hits the wet kerb |
|---|---|
| ![Formula cars approach and pass the camera in rain](docs/media/intro-rain.gif) | ![A GT crosses the kerb in a sheet of spray](docs/media/04-spray.gif) |

![Formula car on a wet Zolder start straight in heavy rain](docs/media/wet-zolder.png)

Open **Pause → Weather → Weather plan**. Try sunshine, heavy rain and sunshine again. Watch where water gathers and where repeated passes start to dry the road. Listen for the forecast and decide when to box for tyres.

Changing weather keeps the session in practice. For lap records choose fixed conditions. **Run history → Graphs → Weather** compares rainfall with water at the tyres, compound and track temperature.

<details>
<summary><strong>Choose a tyre for each class</strong></summary>

![A GT follows the racing line over wet kerbs in heavy rain at Spa-Francorchamps](docs/media/wet-chase.png)

In **Hotlap**, choose a run plan first, then open **Tyres & weather**. Pick **Dry**, **Drizzle**, **Damp** or **Heavy rain**. Check **Recommended** before leaving the garage. In the 0.5 preview, automatic qualifying starts on soft slicks where available in the dry and follows the surface conditions in the wet. You can still choose a specific compound.

| Class | Dry choices | Wet weather |
| --- | --- | --- |
| Formula | Soft, Medium, Hard | Intermediate for drizzle or damp, Wet for heavy rain |
| GT, Clio Cup and M2 CS | Soft, Hard | Wet |
| Truck | Standard | Wet |

Try softs for a short attack or harder tyres for a longer run. Watch front and rear temperatures separately. A slide can cost grip long after you’ve straightened the car.

</details>

## Call a qualifying stint

1. Leave **AI driver** on. Press **E** during the out lap to pause at the pit wall.
2. Choose **Prep + qualify**, set **Timed laps before boxing** to **2** and choose the fuel load for the next stop. Select **Issue order** and listen for the readback.
3. Watch the car weave to build tyre temperature. The next clear crossing starts the attempt. Interrupted laps can extend the stint. Use **F** to watch the AI at up to 8×.
4. After the second clean timed lap, follow the car into its bay. A routine stop takes 3.2 seconds in Formula, 10 seconds in GT, Clio Cup or M2 CS, and 13 seconds in a truck. Repairs add up to eight seconds.

The crew stages your chosen tyres on the approach. Watch the wheel exchange in Chase or TV, or switch cameras with **C**. Formula and truck teams pass the used wheels back towards the garage. The smaller GT and cup teams use one handler at each corner. Hold position until the engineer clears you to leave. The service clock stops when you pause.

![Pit wall at Zolder with front and rear temperatures, tyre choices, four stint plans, lap count and fuel target](docs/media/pit-strategy.png)

*At the top, **Fit now** changes the mounted tyres while in the box. In the 0.5 preview, **Next stop → Auto** follows the track water level until service begins. Pick a compound to reserve it for one stop, or choose **Auto** again to cancel that choice. Once the crew starts work the selection is locked. The middle row sets the stint and the bottom row sets the next fuel load.*

![Formula car pulled into its marked service bay beside the garage, clear of the pit lane](docs/media/service-bay.png)

**Change the plan mid-run.** Use **Push**, **Conserve** or **Push + cool** for a stint of 1–20 timed laps. **P** calls the car in this lap. **X** lets it finish the flying lap first. Taking over cancels a queued stint. If you’re driving manually, follow the pit entry and stop in your marked box or hand back with **Tab**.

<details>
<summary><strong>Understand the timing tower, coaching and what the AI learns</strong></summary>

[See the timing tower on track](docs/media/hotlap.png) · [See the driver’s instruments](docs/media/pit-wall.png)

**Long run** starts with a full tank. **Push lap** uses a medium load. **Qualifying** starts light. The AI normally drives an out lap and a warm-up lap before timing starts. A qualifying call on the out lap can make the first complete lap count. Use **Add warm-up lap** or **Cool down** when the pit wall offers it.

The partial clock starts at pit exit. Match cyan **S1**, amber **S2** and purple **S3** on the map and timing tower. **PIT** marks a partial sector, **PRAC** a practice split, **LAP** a flying split awaiting the finish and **INV** an invalid split. Grass, gravel, track limits and impacts can spoil a lap.

- **Confidence** measures familiarity across the circuit. The AI learns in sections of roughly 24 m. A section can reach 55% on the out lap and 90% on the second pass.
- **Learned pace** averages the driver’s speed adjustments. It can gain speed on the straight and back off in a slippery bend. The engineer can call out a missed apex or overheating tyres and coach smoother inputs.
- **Planned speed** is the target at this point on the road, including braking for the next bend. The dash shows actual speed.
- **LAT** measures side load, positive to the right. **LONG** rises under acceleration and goes negative under braking. The peak shows the largest combined driving load this stint.

</details>

## Chase your ghost

![A red Formula car chases a translucent cyan ghost through Circuit Zolder](docs/media/ghost.gif)

*In [this frame](docs/media/ghost.png), the red car trails by 0.263 seconds. We used two AI laps in a separate Zolder session for this demonstration, with the second lap as the cyan reference. Your game records your clean manual best.*

**Press G before the start of a flying lap.** Take over before the line, keep the car on track and set a new clean manual best. Watch for **ARMED** and **REC**. On the next flying lap, a translucent car replays your best. A negative delta puts you ahead at the same point on the road.

Manual, AI and assisted laps have separate records. Switch drivers during a lap and it counts as assisted. Older times without a driver stay unclassified. Renaming a circuit keeps its records. Changing its shape, class or surface wetness gives you a different comparison.

### Where did you lose the tenth?

Open the lap comparison from **Pause** and pin two passes. In this example, the AI took sector two by 0.180 s, but the human driver gained 0.340 s in sector three. Drag the cursor to see where their speeds diverged. The orange and cyan markers move together on the map.

![TrackLab 0.4 comparing two untimed Zolder passes, with a sector breakdown, speed traces and a synchronised map](docs/media/04-lap-trace.png)

![Run history comparing two Zolder laps with speed traces, a map, sector times and an engineer’s note](docs/media/run-history.png)

Return to the start screen and open **Run history**. Choose a session with **Older** or **Newer**. Switch views with **Tab** or **LB / RB**.

- **Corners** opens on the largest measured difference between the selected passes. Click the map or step through turns with the arrows. Compare time, minimum speed and exit speed, then check the matching engineer note. Use **Run ↻** on either side to cycle sessions for that driver on the same layout, car class and water level. Check the plans and builds before attributing a gain to a line. Tyres, fuel, pace and entry speeds can differ.
- **Compare lines** keeps both passes and centres the zoom on your chosen turn. Move the pointer across the map to inspect another location.
- **Graphs** opens on the fastest timed lap when one exists. Select a lap with **−** or **+**. Complete timed laps are aligned by distance. The grey trace favours the fastest available lap by the other driver in the same session. Incomplete laps use elapsed time. On new recordings, hover over **Pedals** to compare raw trigger input with the applied control values.

Corner estimates use the 10 Hz history, including untimed sections. A corner needs both gates within a continuous trace. The 120 Hz coach separately checks the driving line, track limits, comparable entry and exit speeds and ownership before accepting a lesson. Its stored benchmark may be from another session. Older custom layouts need their original geometry loaded for corner labels.

1. Find the biggest gap on **Speed**. Move the pointer across the trace to locate the car on the map.
2. Switch to **Pedals**. Did you brake earlier, or were you late getting back on the gas?
3. Check **Tyres**, **G load**, the three splits and the engineer’s notes. Pick one corner to try again.

TrackLab saves up to 60 runs locally, sampling ten times a second. Choose **Recording off** to stop recording future runs. Ghost recording uses **G**. Lap records and diagnostic logs are saved separately.

## Put your circuit on television

![A Volante RS passes the trackside camera, rides a kerb and climbs the next bend in chase view](docs/media/tracklab.gif)

![Trackside camera following a GT down a curving straight at Spa](docs/media/racing.gif)

Cycle **C** to **TV**. The director holds the bend as the car approaches, follows it past the apex and cuts to the next stretch of road. Turn up the sound for the engine sweeping across the stereo field and the echo off the pit wall. The crowd stays in the stands.

**[Archive · GT broadcast at Spa in 0.3](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.3/TrackLab-Broadcast.mp4)**

- **V** switches between a clean picture, ’80s tape, ’90s colour and a cooler 2000s feed. Open **F10 → Graphics** to choose **Subtle**, **Classic** or **Worn** tracking for the ’80s picture.
- **H** hides the instruments. Want to keep radio captions? Choose **F10 → Race & captions → Always**. Pick a caption size and contrast independently of the picture.
- Open **Settings → Mix desk** or press **F6** to [balance the sound](docs/media/mix.png). Adjust the engine, surfaces, voices and crowd. Build a mix from four instruments in *After Hours* or switch to *Racing Game Menu*. Music stays off on track until you turn on **Music while racing**.

<details>
<summary><strong>See the wheel camera and the opening grid</strong></summary>

The live opening film uses your garage colours. Follow [the cars on the grid](docs/media/grid.png), [the overhead shot](docs/media/overhead.png), [the long approach](docs/media/approach.png) and [the trackside pass](docs/media/sun.png). Hotlap itself is a single-car session.

A narrow band of red builds behind the spokes during hard braking and fades as the car accelerates. Compare [the wheel in the film](docs/media/intro-brakes.png) with [a hot brake disc on track](docs/media/brakes.png).

</details>

## When the braking point goes by

Lose a front wing and your next braking point changes. Damage the cooling system and the engineer asks you to lift and coast. Check the [damage display](docs/media/04-cooling.png) before committing to another lap. A broken suspension can end the run and bring out the [recovery truck](docs/media/04-vehicle-recovery.webp).

![Formula car runs off, hits a barrier and sheds a wheel](docs/media/incident.gif)

Clip a distance board and it comes down. Leave debris on the racing surface and you’ll hear which sector is under caution. A hard impact can tear a tyre off its rim or take the entire wheel. The engineer checks on the driver over the radio. Some crash reactions include strong language.

![A recovery crane lifts the damaged car onto a flatbed for the return to the garage](docs/media/tow.gif)

**[Archive · Crash, radio and recovery in 0.3](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.3/TrackLab-Incident.mp4)** · [Crane close-up](docs/media/recovery.png) · [Return to the pits](docs/media/pits.png)

Try **Force crash…** on the Hotlap HUD or pause menu. **Esc** cancels the confirmation and leaves the car paused. A moving car continues under AI control to a suitable bend before the staged impact. Starting in the pits or with a damaged car can use a rolling start. The circuit and lap records stay intact. Press **Space** to skip the recovery or **Enter** at the garage for another session.

<details>
<summary><strong>Read the flags and call for recovery</strong></summary>

![A trackside marshal waves two yellow flags beside an illuminated caution panel](docs/media/marshals.gif)

Ease off for yellow, be ready to stop for double yellow and wait for the green all-clear. **F7** opens the [flag guide](docs/media/flags.png). Click any of the 11 signals to preview it for three seconds during a Hotlap. Blue is a preview-only signal in this single-car mode.

**F10 → Race & captions → Mechanical trouble** adds the risk of suspension and tyre faults from hard kerb strikes and impacts on your next Hotlap. Collision damage is always active. If the car is damaged, use **E → Park & recover**. A serious failure brings out the flatbed automatically.

</details>

## First drive

### System requirements and installation

Both ZIPs include Godot, the .NET runtime and a standalone **TrackLab-Intro.mp4** beside the game. Launch TrackLab to see the in-engine film. It opens on KodeFoxx. Loading films appear when you choose a circuit. Allow room for a 960 × 600 window. The game starts in fullscreen.

| Platform | Install build `0.4-20261222.021519` |
|---|---|
| [Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-Windows.zip) | Extract the whole ZIP. Run `TrackLab\TrackLab.exe`. Keep the pack and data folder beside the unsigned executable. |
| [Mac, Apple silicon and Intel](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-macOS.zip) | On macOS 14 or newer, extract the ZIP and open **TrackLab.app**. The app is ad hoc signed and unnotarized. macOS may block it. |

[Verify both ZIPs with SHA-256](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-SHA256SUMS.txt) · [Upgrading from 0.3 or a preview](docs/preview-0.4.md) · [Previous release](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.3)

**Try Graphics → Auto tune** at the resolution you plan to use. It runs in heavy rain and can test two lighter settings. [Review the recommendation](docs/media/04-tune.png) before applying it. The targets are 60 FPS on Windows and 30 FPS on Mac. Results depend on the scene and your hardware.

### Get on track in a minute

1. Click to skip the opening or let the KodeFoxx cue roll into the film. Choose **About** on the start screen to see the build ID.
2. Select **Hotlap** or press **F5**. Pick a class and **Push lap**. Choose John, Bryce, Cori or Kristin for either role. GP Lambiasa and GP Lambiasa F are also available as engineers. Keep **AI driver** and **Line and sectors** on.
3. Choose **Start hotlap**. The AI pulls out of the box. Watch one corner from above with **C**. Use the arrow keys to take over, or **Tab** to hand the car back.
4. Press **Esc** to pause. Choose **Exit to editor** to change the bend, **Start screen** to review your run or **Exit game** to quit.

## Controls

**Hotlap starts in the chase camera.** Move the pointer to bring the floating controls back. On keyboards with media keys, hold **Fn** for function keys.

| Hotlap | Action |
| --- | --- |
| ↑ or W · ←/→ or A/D | Accelerate and steer |
| ↓, S or Space | Brake. Hold at rest for about 0.6 seconds to reverse |
| Tab | Switch between the AI and manual control at 1× |
| F | Cycle 1×, 2×, 4× and 8× with the AI driving |
| 1 · 2 · 3 · 4 | Return to plan, conserve, push harder or qualify |
| E | Open or close the pit wall |
| P · X | Box this lap or finish the flying lap before pitting |
| R | Reset to the pit box |
| G | Toggle the manual best ghost |
| C | Cycle Chase, Top-down, Circuit and TV |
| V · H · B | Change filter, toggle the HUD or toggle the racing line |
| M · F6 | Mute or open the Mix desk |
| F7 · F9 | Open the flag guide or live session log |
| F8 · Shift + F8 | Mark a moment or reveal the local log file |
| F10 | Open settings and pause the race |
| F11 or Alt + Enter | Toggle full screen |
| Esc | Pause or resume |

<details>
<summary><strong>Designer, corner practice and menu shortcuts</strong></summary>

Use **Ctrl** for file and undo shortcuts.

| Design | Action |
| --- | --- |
| V · D | Select or draw. Double-click the road in Select to add a point |
| Enter · Delete or Backspace | Close the loop or remove the selected point |
| C · K · P | Draw a chicane, set kerbs or place the pits |
| E | Show the elevation graph. Select a point with ←/→ and nudge with ↑/↓ in 0.5 m steps. Hold Shift for 0.1 m |
| B | Show the line, braking estimates and sectors |
| G · Shift | Toggle 10 m snapping or hold Shift while placing or moving a point |
| I · Forest button | Show or hide handles, or toggle forest scenery and guardrails |
| H, right-drag, middle-drag or Space-drag | Pan the map |
| Scroll or pinch · F | Zoom or fit the circuit |
| Tab · L · F5 | Switch Design and 3D, preview a lap or open Hotlap |
| Space · Esc in preview | Pause playback or return to the previous view |
| T · Esc | Choose a theme or cancel a drag, dialog or tool |
| Ctrl/Cmd + D | Copy the current circuit |
| Ctrl/Cmd + N, O, S | New, open, save |
| Ctrl/Cmd + Z · Ctrl/Cmd + Shift + Z | Undo or redo |

In **corner practice**, **R** retries, **Tab** changes driver and restarts the approach, **C** switches cameras and **Esc** returns to the designer.

On the **start screen**, **Enter** opens Design. **T** opens the Grand Prix, Papaya, Midnight and Heritage themes. In the **Mix desk**, use ↑/↓ to select a channel, ←/→ to adjust and Shift for 1% steps. **R** toggles race music. **Tab** cycles controls and **Enter** activates a button or finishes editing a channel. **Esc** saves and returns.

On a controller, move with the D-pad or left stick. **LB** jumps to channels and **RB** jumps to music. Press **A** to select a song or toggle a layer, then **B** to save and return.

</details>

<details>
<summary><strong>Set up a controller</strong></summary>

### Xbox controller

Connect an Xbox-compatible pad before launch or while playing. Press **A** to skip the film, **A** on Hotlap and **A** again to start. Release the stick and triggers before taking over from the AI.

| Screen | Default Xbox controls |
| --- | --- |
| Start and menus | D-pad or left stick moves the outline. A selects, B goes back. Menu opens settings on the start screen. |
| Controller setup | Use the D-pad while testing the stick. A activates a setting. After selecting a binding, press the new button. |
| Designer | Menu opens Hotlap. B returns to the start screen. Use the mouse and keyboard to edit the circuit. |
| Garage | LB/RB change class. Right stick rotates the car. Y toggles AI. X opens voices. Select **Start hotlap** with A. |
| Voice list | Left/right switches between AI driver and engineer. Up/down moves through voices. A saves and previews, B cancels. |
| Garage → Livery → Mix | Use left/right to adjust saturation, up/down for brightness and LB/RB for hue. Hold X for fine adjustments. A or B returns to the garage. Keyboard uses arrows, Q/E for hue, Shift for fine adjustments and Enter to finish. Changes save automatically. |
| On track | Left stick steers, RT accelerates and LT brakes. Y changes camera, X calls for a stop and Menu pauses or resumes. |
| Driver and ghost | Press **View** (two overlapping squares) to take over or hand back to the AI. Press **RB** to toggle the ghost during a hotlap. The keyboard equivalents are **Tab** and **G**. |
| Recovery | A skips the tow or starts another session once back in the garage. |

![Steering input and output with a live response graph](docs/media/controller.png)

Open **F10 → Controller → Test & tune**. Choose Steering, LT Brake or RT Throttle with **LB/RB**. Leave the control at rest and press **Measure drift**. Check the suggested dead zone before applying it. Try **Smooth** for finer initial control or **Quick** for a stronger initial response. The graph and meters update as you move the control. Each axis saves automatically for that pad.

Use **Buttons → Test buttons** to check a mapping safely. Press **B** to stop testing. Select a driving action to remap it. Reusing an assigned button swaps the two actions across all pads.

Check **Pause → Driving controls** for your current bindings. If you already assigned RB to another action, that action keeps it and Ghost uses a free button. While paused, use the D-pad and **A** to toggle Ghost. For a first recording, drive a full valid manual lap in fixed weather.

Let the controls settle at neutral before steering or squeezing a trigger to take over. A deliberate input returns the game to 1×. **Tab** hands control back to the AI. Disconnecting the selected pad pauses manual driving.

See the [controller tuning guide](docs/Controller-test.md) and [Windows Xbox playtest at Zolder](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/116#issuecomment-7807525325).

</details>

<details>
<summary><strong>Full screen, graphics and benchmarking</strong></summary>

The packaged game starts in full screen. Press **F11** or **Alt + Enter** to switch modes. For a windowed launch from the command line, append `-- --windowed`.

Open **Settings → Graphics → GPU & FPS** to see which graphics device and renderer TrackLab is using. The FPS counter starts on and refreshes about twice a second. Turn off **Show FPS** here to hide it. TrackLab remembers your choice and keeps recording [local frame timings](logging.md) either way.

Open [Graphics](docs/media/graphics.png) on the start screen. **Balanced** limits the 3D render to about 2.3 million pixels while keeping text sharp. **Native** uses display resolution. **Performance** lowers 3D resolution, disables edge smoothing and starts with shadows, lens flares and cinematic focus off. Switch individual effects back on to compare.

From the start screen, open **Settings → Graphics**. Choose weather and use **Drive** for 30 seconds behind the moving AI car, **TV** for broadcast cameras or **Showroom** for a stationary car. **Dry + rain** runs two 15-second chase tests on the same circuit with a fresh warm-up for each. The two latest results stay visible so you can change one setting and repeat. If both runs hit the FPS cap, compare GPU time when available. Wet tyres and a slower line can change the scenery covered in 15 seconds. Compare profiles at the same size on the same circuit. Look for higher average FPS, a lower 95th-percentile frame time and fewer frames taking 50 ms or more. Press **Esc** or **B** to cancel.

![Dry and heavy rain results with average FPS, GPU time and slow frames at Zolder](docs/media/benchmark.png)

When both runs hit the frame cap, compare GPU time if available. Wet tyres and speed can change how far the car travels in each pass.

</details>

<details>
<summary><strong>Keep saves, review a run or report a problem</strong></summary>

The designer autosaves one working copy. A named save lives separately. TrackLab keeps up to 128 edits in memory for undo.

| Local file or folder | Contents |
| --- | --- |
| `session.json` · `circuits/` · `revisions/` | Working copy, named circuits and autosaves |
| `timing/` | Best laps, sectors, driver memory and manual ghosts |
| `garage.json` | Model and livery choices |
| `preferences.cfg` · `controller.cfg` | Settings, controller bindings and calibration |
| `telemetry.sqlite3` | Local run history and practice evidence |
| `runs/` · `tracklab.log` | Per-launch diagnostics and event log |

On Windows, use `%APPDATA%\Godot\app_userdata\Kf.TrackLab\`.

Press **F8** to mark a moment. Open **F9 → Marks**, select the entry and choose **Preview report**. Read it before choosing **Copy report**. Or choose **Pin live log** in the [session log](docs/media/session-log.png) to watch new entries as you drive.

The latest 20 launch logs can use up to 4 MiB each. They include system details, circuit names, race events, performance samples, warnings and errors. The game records no video or microphone audio and uploads nothing. Keep raw logs private. To [report an issue](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/new/choose), include the build ID, reproduction steps and a reviewed excerpt. See the [logging guide](logging.md) for the full file format and command-line review tools.

</details>

## Run from source

<details>
<summary><strong>macOS · Build on macOS 14 or newer</strong></summary>

Install [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/), the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) and Git with SHA-256 support. The [SDK configuration](global.json) requests 11.0.101 and allows later 11.0 feature bands. The first run needs NuGet access.

Put `dotnet` and `godot` on your PATH or set `GODOT` to the full path of the executable inside the app. The scripts also recognise a local toolchain under `.tools/`.

```bash
git clone --branch release/0.4 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
bash tools/preview.sh
```

The script compiles the game, imports assets and launches TrackLab. To edit the project in Godot, open [project.godot](project.godot).

To make a ZIP, install the matching [Godot .NET export templates](https://godotengine.org/download/archive/4.8-stable/), Node.js and the Apple command line tools. Run `bash tools/export.sh macos` for the universal Mac build or `bash tools/export.sh` for both platforms. Find the app and versioned archives in `Builds/`.

</details>

<details>
<summary><strong>Windows · Build and run on x64</strong></summary>

Install [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/), the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) and Git with SHA-256 support. The [SDK configuration](global.json) requests 11.0.101 and allows later 11.0 feature bands. The first run needs NuGet access.

Open PowerShell with `dotnet` and `godot` on your PATH, or use a local toolchain after cloning. For a local setup, extract the SDK ZIP into `.tools\dotnet\` and the Godot .NET Windows x64 ZIP into `.tools\`, keeping its `Godot_v4.8-stable_mono_win64` folder. The preview script prefers these local tools. Set `$env:GODOT` to the full path of a console executable to override the editor.

```powershell
git clone --branch release/0.4 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
.\tools\preview.ps1
```

The script builds C#, imports assets and launches TrackLab. To run an isolated smoke test, use `.\tools\preview.ps1 --headless '--' --smoke`. Keep the quotes around `'--'` so PowerShell passes the separator to Godot.

To package it, install the [Godot .NET export templates](https://godotengine.org/download/archive/4.8-stable/), open [project.godot](project.godot), and select **Project → Export → Windows Desktop**. Export into an empty folder. Keep the executable, pack, runtime directory and third-party notices together.

</details>

<details>
<summary><strong>Run tests and prepare a release</strong></summary>

Run these test projects on either platform. In Bash, use `source tools/env.sh` first if the SDK lives under `.tools/`.

```sh
dotnet run -c Release --project Tests/GeometryTests.csproj
dotnet run -c Release --project Tests/Storage/StorageTests.csproj
dotnet run -c Release --project Tests/Racing/RacingTests.csproj
```

The [release checklist](docs/Release.md) covers build stamps, media updates, capturing the intro, gallery checks and exact ZIP verification. Use the [first-drive sheet](docs/First-drive-test.md) to check how easily a newcomer finds the race controls.

```bash
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --headless -- --smoke --development-probe
bash tools/preview.sh --windowed --resolution 1280x800 --audio-driver Dummy -- --gallery --brake-view
```

Smoke and gallery runs use a temporary profile. Gallery mode needs a display and saves its images in `Builds/`.

</details>

<details>
<summary><strong>Explore the simulation and edit the opening film</strong></summary>

- [Geometry](Core/Geometry.cs) fits the straights, arcs, banking, kerbs and pit merges. [Examples](Core/Examples.cs) stores circuit control points in metres. [RaceLine](Core/RaceLine.cs) fits a path through linked turns.
- [Vehicle](Racing/Vehicle.cs) uses a 120 Hz bicycle model with shared braking and cornering grip. [Tyre contact](Racing/TyreContact.cs) samples four wheel positions for sound and marks. [SurfaceMap](Racing/SurfaceMap.cs) locates the road, pit wall and barriers. Individual suspension travel and wheel rotation are outside the handling model.
- [Driver](Racing/Driver.cs) adapts pace to grip, grade and the road ahead. [Corner practice](Racing/CornerPractice.cs) compares alternative lines. [HotLap](Racing/HotLap.cs) handles timing and stops. Abrupt corners or extreme slopes can still defeat the driver. **R** returns the car to its box.
- [Race control](Racing/RaceControl.cs) distinguishes a scrape from a damaging hit. [Recovery](Editor/Recovery.cs) replays the car’s motion against live scenery and simulates loose parts again.
- [Director](Editor/Director.cs) chooses the lens and camera position. [Cinematic focus](Editor/CinematicFocus.cs), [bokeh](Editor/Bokeh.cs) and [flares](Editor/LensFlares.cs) follow the shot. [Broadcast audio](Editor/BroadcastAudio.cs) adds Doppler pitch, reflections and reverb to [the car mix](Editor/TrackAudio.cs).
- Edit [OpeningShots](Editor/OpeningShots.cs) to change the cars, camera cues and cuts. Each shot starts at a time in seconds after the studio cue. The first car anchors the camera. Model and livery indices start at zero. Keep the final title and menu reveal in sync with [the score](tools/intro.mjs).
- On macOS, run `bash tools/capture-intro.sh` for the film. Add `broadcast` for the 32-second GT run at Spa or `incident` for the staged crash. The script captures in-engine video and audio and updates the matching GIF.

</details>

## Credits and licences

**Designed by Yves Schelpe and Codex · KodeFoxx**

TrackLab source is available under the [MIT licence](LICENSE). The opening and About screen use the [KodeFoxx Projects](https://github.com/KodeFoxx-Projects) logo. See the [studio credits](Assets/Studio-LICENSE.txt) and [opening score credits](Assets/Intro-LICENSE.txt), including the Versilian Studios Chamber Orchestra samples.

The real-world circuits are editable approximations for play. Heights and turn radii are estimates. TrackLab generates the pit lanes, sectors and scenery.

<details>
<summary><strong>Circuit references, design research and third-party licences</strong></summary>

- The engine and data layer include [Godot](Assets/Godot-LICENSE.txt), [Godot third-party](Assets/GodotThirdParty-LICENSE.txt), [.NET](Assets/DotNet-LICENSE.txt), [.NET third-party](Assets/DotNetThirdParty-LICENSE.txt) and [SQLite provider](Assets/SQLite-LICENSE.txt) notices. Keep these with redistributed builds.
- [Inter](Assets/Inter-LICENSE.txt) and [Barlow](Assets/Barlow-LICENSE.txt) use the SIL Open Font License.
- The width controls draw on [FIA Appendix O, §7.3](https://www.fia.com/system/files/documents/appendix_o_2026_published_03112026_3.pdf#page=18). TrackLab applies one width throughout, including the grid.
- Flag colours and meanings draw on [Formula 1’s guide to flags](https://www.formula1.com/en/latest/article/the-beginners-guide-to-formula-1-flags.T5DqOqbWI6S4Va8Y5yMld). TrackLab uses simplified rules for a single car.
- Livery research included [Andy Werner on designing in 3D](https://prod.pdg-pcom-contenthub.pdcp.porsche.digital/stories/design/how-to-design-a-porsche-racecar-livery-with-andy-werner/) and [Andy Blackmore on fitting graphics around bodywork](https://www.fcpeuro.com/blog/qa-with-andy-blackmore-the-man-behind-fcp-euros-2019-livery). The fictional vehicles and patterns in TrackLab are original.
- Circuit references include the [Spa-Francorchamps map](https://www.spa-francorchamps.be/assets/e70cff50-ae5d-4aaa-896b-54c8a953a357/all-plan-acces.pdf#page=3), [Nürburgring GP profile for Eifel GP](https://overcut.gg/tracks/nurburgring), [Zolder elevation profile](https://overcut.gg/tracks/zolder), [Lotus on Track's Zolder guide](https://www.lotus-on-track.com/circuit-guides/zolder/) and [Gridtime's Zolder layout](https://gridtime.aluxzenlabs.com/en/circuits/be/circuit-zolder).
- For background on exit priority, trajectory planning and repeated-lap learning, see [Driver61](https://driver61.com/uni/different-corner-technique/), [Kapania, Subosits and Gerdes](https://arxiv.org/abs/1902.00606) and [Rosolia and Borrelli](https://arxiv.org/abs/1901.08184). TrackLab uses simpler rules for interactive editing and driving.
- [Kenney Interface Sounds](https://kenney.nl/assets/interface-sounds), [Racing Game Menu by MintoDog](https://opengameart.org/content/racing-game-menu) and the [garage recordings](Assets/Interface-LICENSE.txt) are CC0. The game also includes four original synchronized stems. See [team radio credits](Assets/Radio-LICENSE.txt) for the voices and [the generator](tools/radio/generate.py) for offline speech assembly.
- [vinish.dev](https://vinish.dev/free-sound-effects) supplied [engine, skid and shift sounds](Assets/Audio-LICENSE.txt) under CC BY 4.0. TrackLab loops, pitches and layers the clips. [Freesound recordings](Assets/SurfaceAudio-LICENSE.txt) and [Kenney trackside models](Assets/Trackside-LICENSE.txt) are CC0.
- [Joseph Sardin at BigSoundBank](Assets/Audio-LICENSE.txt) recorded the pneumatic wrench, falling metal and rain on a car roof. TrackLab uses edited excerpts under CC0.

</details>

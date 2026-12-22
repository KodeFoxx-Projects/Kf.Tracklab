# Driving TrackLab 0.4

**[Download TrackLab 0.4 for Windows or Mac](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.4)** · [Opening film](Opening-04.md) · [Vehicle comparisons](Vehicle-review.md)

Fly over Heathrow, pull a bend into shape and watch the cars take your line. In the garage, try a short-wheelbase Clio Cup or the rear-drive M2 CS Racing and change the paint, driver helmet and number independently. The [opening storyboard](media/04-opening.jpg) shows 20 frames from the live game.

## Start your first lap

Download the ZIP for your computer from the [v0.4 release](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.4). Both packages include the game engine and .NET runtime.

| Platform | Launch |
|---|---|
| Windows x64 | Extract the whole ZIP. Open the **TrackLab** folder and run **TrackLab.exe**. Keep the executable, data folder and pack together. |
| macOS 14 or newer | Extract the ZIP and open **TrackLab.app**. One universal app runs on Apple silicon and Intel Macs. |

Choose **Circuit library → Heathrow → Runway** and open the layout. Press **F5** for Hotlap, choose a car and start the run. The AI drives out of the pits. Press **Tab** to take over. Steer with the arrow keys, accelerate with **Up** and brake with **Down** or **Space**. Press **Tab** again to hand back. **C** changes the camera. **Esc** pauses.

**Upgrading from 0.3?** Stable 0.4 uses the same local game profile as 0.3. Keep a backup before switching versions. If you built a circuit in a development or beta preview, open that build and choose **Circuit library → Export**. In the stable game, choose **Import → Import a copy**. This brings over the circuit without moving your preview profile, records or reference images.

## Try a one-make car

Open **Hotlap** and choose **Clio Cup** or **M2 CS**. Each gets a dedicated chassis, engine note, garage, tyre setup, timing history and line memory. Both work with the same livery and driver tools as Formula, GT and truck.

| Renault Clio Cup | BMW M2 CS Racing |
|---|---|
| ![Yellow Renault Clio Cup in the Meadow Club garage](media/04-clio.png) | ![BMW M2 CS Racing at Heathrow Runway](media/04-bmw.png) |
| Try Meadow Club. The compact front-drive hatch takes a kerb in stride. Ease off the throttle if it runs wide. | Try Heathrow Runway. Brake in a straight line and unwind the wheel as the rear tyres put the power down. |

The five-speed Clio uses the [200 bhp Cup V specification](https://www.cliocup.fr/IMG/pdf/clio_cup_series_2025_guidelines_v2_copie.pdf#page=3). The seven-speed BMW uses the [365 PS F87 race configuration](https://www.bmw-m.com/en/fastlane/motorsport/race-cars/bmw-m2-cs-racing.html). Our handling, sound and weight estimates are game tuning. [See the editable Blender shells](../tools/blender/CupCars/README.md).

## Find a graphics setup

Choose **Auto tune** in Graphics. The game tests your current setup in heavy rain and can test two lighter settings. It compares average FPS and frame pacing against the target for this computer. [Review the result](media/04-tune.png), keep your setup or apply the recommendation. Run the test again after changing display resolution.

## Design your race colours

In **Hotlap → Designs, sponsors & helmet**, open **Spotlight** for Spotify, Silver Arrows or Black Arrows. Choose from [216 designs](Designs.md) and mix three colours on the live model. Rotate it by dragging, using Q and E or moving the right stick. Set your race number from 0 to 99.

| Pick a palette | Bring your own partners |
|---|---|
| ![Spotlight with Silver Arrows](media/04-studio-silver.png) | ![Spotify with two independently chosen partners](media/04-studio-sponsors.png) |
| [View the helmet editor](media/04-studio-helmet.png) | [Browse the full collection](media/04-studio-groups.png) |

Select a main sponsor and two partners from [154 choices](Sponsors.md). **Use main sponsor colours** applies its design and keeps your partners. Switch to **Helmet** for a separate design, paint and three placements. The studio saves each change locally. Change collections with the picker, scroll, Page Up and Page Down or LB and RB. See [desktop controls](Menu-navigation.md).

## Six routes, two venues

Open the circuit library from the track name at the top of Design. **Heathrow** is an imagined race weekend on a retired airport. Run the long GP route, dart across the apron in Club or stretch a Formula car down Runway. Look for bolt-on kerbs, the airport tower, a curved terminal roof and the two types of grounded aircraft.

**Antwerp** is a fictional closed street race. GP links the quays, old town and docks. Historic takes a shorter route past the cathedral. Docks loops north around the harbour. The barriers leave room for the distance boards and a narrow paved shoulder. Racing lines and landmarks are adapted for the game.

| Venue | Layout 0 | Layout 1 | Layout 2 |
|---|---|---|---|
| Heathrow | GP | Club | Runway |
| Antwerp | GP | Historic | Docks |

Choose **Current track layouts → New layout** to branch an existing course. Name and save a new circuit first. The original remains editable. Each layout can keep its own road, pits, point elevations, objects and paint. Geometry and driving conditions determine record compatibility. Repainting an otherwise identical course leaves its timing history intact.

## See the venue before the green light

Choose **Start hotlap** in the garage. A live aerial shot introduces the route in its kerb colours, swings past a landmark if one is visible, dives towards a numbered bend and settles behind your car. A short crescendo from the TrackLab score follows the camera. Each flight lasts 4–10 seconds, based on the circuit length and the available sights. The clock, tyres and driving inputs wait for the handover.

**Skip** with Space, Enter, Escape, a click or tap, or A, B or Start on the active controller. Restarts and benchmarks go straight to the action.

- At [Spa](Spa-landmarks.md), look for the Endurance Tower and the long roof at Raidillon. At [Zolder](Zolder-landmarks.md), follow the turbine blades to the hospitality tower and bridges.
- At Antwerp, the cathedral clock runs on local Belgian time. Docks takes the flight to the MAS. Look for temporary stands near the castle and along the quays.
- The [fictional venues](Fictional-landmarks.md) have their own sights, from the cabins of Highbank’s observation wheel to the domes reflected in Silver Basin’s lake.

## Trace a map on this computer

1. Open a new design. Press **M** or choose **Map & objects → Map**. Open a local PNG or JPEG you have permission to use, up to 4096 × 4096 and 32 MiB.
2. Drag the image with the left button. Right-drag pans the view. Adjust rotation and opacity. Use **Set scale from two points**, click the endpoints of a known distance, then enter its length in metres. The first point stays fixed.
3. Choose **Trace route**, click along the road and close the loop at the first point. Save under a unique name. In another layout of the same venue use **Load saved** to show the reference deliberately.
4. Reopen **Map & objects → Objects** and choose a tree, stand, tower, hangar, aircraft, **Pond** or **Lake**. For water, use level ground away from the track and pits. Click to place. Select a marker to change it. Q and R rotate, M moves the selection and Delete removes it. Undo works on object changes. Moving the road over an object hides it until the area clears. Its marker stays in Objects with a warning. Use the Map tab to return to the image. Save the named layout again with Ctrl+S after editing objects.
5. The local image copy and alignment stay in `MapReferences` under your game profile. **Hide** keeps them there. **Forget map** removes the local reference for all layouts at this venue. It leaves the original image and track files untouched. An exported `.tracklab` carries the design and props. It contains no reference image or path.

| Silver Basin at sunset | The same view in a storm |
|---|---|
| ![The observatory and setting sun reflected across the lake](media/04-silver-sunset.png) | ![Overcast sky and the lake in heavy rain](media/04-silver-storm.png) |
| [Raindrop rings on a player-added pond](media/04-rain-rings.png) | [Local flags above the Scheldt](media/04-antwerp-flags.png) |

See [Trackside flags](Venue-flags.md) for the local designs and their sources.

## Choose a graphics budget

Open **Settings → Graphics → Low power & scale**. Choose **Use low power** for lighter scenery, no MSAA and a 720p target. The interface stays at the display resolution. **Restore Balanced** returns to the standard profile. The graphics panel shows the actual rendering resolution. Try changing one option at a time between benchmark passes.

Open **Graphics → Wind & crowd** to choose wind direction and strength. Watch the moving cloud banks, flags, windsocks and water for the direction of travel. Calm stops drifting clouds. Pick **Test week**, **Promotion**, **Weekend** or **Race** to set attendance. Economy scenery keeps empty seating.

A dry drive starts under broken clouds in the warm light of sunset. Your selected rain and changing-weather plans still control conditions. Look closely at the surface for raindrop rings. Native and higher can reflect the quay or a nearby building in the water. Lower presets retain moving water and sky highlights.

Windows aims for at least 60 FPS and Mac for 30 FPS. The benchmark reports average FPS and the 95th-percentile frame time. At 60 FPS each frame has about 16.7 ms. At 30 FPS it has about 33.3 ms. Watch for an occasional long frame even when the averages are good. The [art and benchmark checks](Windows-art-review.md) explain how to compare runs.

## Try a faster line

Choose **Push lap** for a timed attempt from the next eligible crossing. Use **Pit wall → Add warm-up lap** if you need more preparation. Taking over mid-lap makes that lap shared. You can still teach a clean corner.

With telemetry recording enabled and fixed weather, take the wheel before the approach. Stay in control through the exit. The coach checks track limits, approach speed and how the car leaves the corner. A later mistake elsewhere can cost you the lap record while leaving a useful demonstration intact.

For two to four connected turns, the coach times the entire sequence including the road between them. A slower first apex can pay back at the last exit. A saved line is a proposal. **Pause → Test my corners** lets you request a private replay when a proposal is pending, including on Long Run. The engineer can acknowledge the save or a verified gain when the radio is clear. Check the lesson notes for the result.

The AI plans through nearby bends even before you show it a line. When you drive, stay in control for at least 25 m before the first timing gate and 80 m beyond the last gate. If a sequence struggles in private testing, the coach can try a shorter stretch. The radio header names the linked turns. The engineer voices the entry turn and the advice. Turn numbers start at the timing stripe and skip straight editor points.

## Ask the AI to experiment

With the AI driving in fixed conditions, choose **Hard Push** on Pause or Pit wall. Finish any scheduled stint order first. Hard Push compares up to 36 alternate lines in the background. In dry conditions it can also test four changes to braking and power delivery. It uses the selected car, compound and current fuel load, with fresh tyres for the private comparisons. It never writes those simulated lap times to the leaderboards.

**Pause → Chase my line** asks the AI to try your clean corners. To target a specific sequence, open **All laps**, pin your lap as A and drag across the graph. Choose **Chase section**. Without a selection, **Chase A** tests the lap. This requires a live session, AI control, telemetry and clean human turns on the current tyres. TrackLab keeps up to 32 laps of eligible turns for this experiment. The AI steers towards your measured positions and calculates its own braking and acceleration.

The AI keeps a candidate only if it improves both clean test laps by more than 0.020 s each. A winning line can be fitted in the pit box or at a lap boundary. Take the wheel or use **Stop Hard Push** to end the experiment. A line already in use is restored at a safe boundary. Watch Pit wall for the result and the log for individual turns.

## Read the evidence

* **Pause or Run history → All laps** opens the full-screen comparison. Use **L** on the keyboard or **Y** with the standard controller bindings. Pick A and B, then switch between speed, pedal inputs, lateral load and deltas. Scrub the plot and follow the marker on the map. A comparison can include untimed laps. Check conditions and tyre compounds before interpreting a gap.
* **Drag across the graph** in either direction to compare the paths, travel time and exit speeds over one distance range. **Z** or a right-stick click zooms at the cursor. **Q / E** or the shoulder buttons step through turns. **Esc** or **B** returns to the full track. **Tab** and **Shift+Tab** move focus. The map uses recorded positions and the comparison estimates times from 10 Hz samples. Gaps, handovers and local track cuts can prevent a comparison.
* **Pause → Ghost**, **Pit wall → Enable ghost** or **G** shows whether a manual ghost is waiting, recording, ready, playing or paused. Drive a clean full manual lap in fixed conditions. The car fades from view at close overlap. Use the timing delta to see the gap.
* **Changing weather** lets you compare a wet entry with a drying exit in **All laps**. Once conditions begin changing, the rest of the session is practice. Records and line learning pause even if the rain returns to its starting level.
* **F9** opens the logbook. Readable reports go to `Logs` next to the Windows executable or `Builds/Logs` when running from the editor. On macOS and in read-only installations, look in `Logs/Sessions` under the game profile.

## Give the circuit its own colours

Open **Design → Paint**. Choose **Classic**, **Tricolour** or **Grouped 4 + 1**. The grouped design places four narrow stripes ahead of a wide accent block. Turn on **Emblem** to select a slash, chevron, diamond, lightning bolt, chequer or ring design. Choose a national flag or a club design that borrows your paint colours. **Apply to circuit** adds the badge to the editor, pause and live lap screens, and to both faces of the start gantry. Save the circuit to keep your design. Paint leaves grip, track limits and existing records intact.

## See the venue before you drive

Open **Circuit library** and compare the routes over aerial views from the game. Follow the cathedral spire along the Scheldt in Antwerp, or pick a line through the airfield at Heathrow. The white outline and start dot stay visible while the scenery loads. The library stores local previews and reuses them until a visible change calls for a fresh view.

![Circuit library with the eight example layouts](media/04-circuit-Library.png)
![Antwerp GP, Historic and Docks](media/04-circuit-Antwerp.png)
![Three routes across Heathrow](media/04-circuit-Heathrow.png)

## Read the car after a hit

Check the right-hand damage strip for the affected corner, aero loss and coolant temperature. A missing front wing makes fast corners harder to hold. A hard hit at the rear calls for gentler acceleration. On a cooling warning lift early and head for service. When the strip says **STOP**, wait for recovery.

![The engineer calls for an early lift as the front-right tyre and cooling system need attention](media/04-cooling.png)

Use **F9** to compare the engineer's calls with the impact and repair timeline. The [logging guide](../logging.md) describes the local reports.

## Help test 0.5

The remaining hands-on hardware checks carry forward to 0.5. Use the [Windows playtest checklist](Windows-04-handoff.md) and report your build and results in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). If you play on a Mac with a physical Xbox controller, the [controller guide](mac-gamepad.md) covers pairing and calibration. Optional Mac controller feedback goes in [#135](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/135). Keep full logs and private circuits on your computer.

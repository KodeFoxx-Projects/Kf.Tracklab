# Driving the 0.4 preview

The Windows preview keeps its own profile in `user://Preview-0.4`. Your 0.3 records, controller settings, saved circuits and ghosts stay in the stable profile. A new preview starts with empty records.

## Try a faster line

Choose **Push lap** for a timed attempt from the next eligible crossing. Use **Pit wall → Add warm-up lap** if you need more preparation. Taking over mid-lap makes that lap shared. You can still teach a clean corner.

With telemetry recording enabled and fixed weather, take the wheel before the approach. Stay in control through the exit. The coach checks track limits, approach speed and how the car leaves the corner. A later mistake elsewhere can cost you the lap record while leaving a useful demonstration intact.

For two to four connected turns, the coach times the entire sequence including the road between them. A slower first apex can pay back at the last exit. A saved line is a proposal. **Pause → Test my corners** lets you request a private replay when a proposal is pending, including on Long Run. The engineer can acknowledge the save or a verified gain when the radio is clear. Check the lesson notes for the result.

The AI plans through nearby bends even before you show it a line. When you drive, stay in control for at least 25 m before the first timing gate and 80 m beyond the last gate. If a sequence struggles in private testing, the coach can try a shorter stretch. The radio header names the linked turns. The engineer voices the entry turn and the advice. Turn numbers start at the timing stripe and skip straight editor points.

## Ask the AI to experiment

With the AI driving in fixed conditions, choose **Hard Push** on Pause or Pit wall. Finish any scheduled stint order first. Hard Push compares up to 36 alternate lines in the background. In dry conditions it can also test four changes to braking and power delivery. It uses the selected car, compound and current fuel load, with fresh tyres for the private comparisons. It never writes those simulated lap times to the leaderboards.

**Pause → Chase my line** asks the AI to try your clean corners. To target a specific sequence, open **All laps**, pin your lap as A and drag across the graph. Choose **Chase section**. Without a selection, **Chase A** tests the lap. This requires a live session, AI control, telemetry and clean human turns on the current tyres. The preview keeps up to 32 laps of eligible turns for this experiment. The AI steers towards your measured positions and calculates its own braking and acceleration.

The AI keeps a candidate only if it improves both clean test laps by more than 0.020 s each. A winning line can be fitted in the pit box or at a lap boundary. Take the wheel or use **Stop Hard Push** to end the experiment. A line already in use is restored at a safe boundary. Watch Pit wall for the result and the log for individual turns.

## Read the evidence

* **Pause or Run history → All laps** opens the full-screen comparison. Use **L** on the keyboard or **Y** with the standard controller bindings. Pick A and B, then switch between speed, pedal inputs, lateral load and deltas. Scrub the plot and follow the marker on the map. A comparison can include untimed laps. Check conditions and tyre compounds before interpreting a gap.
* **Drag across the graph** in either direction to compare the paths, travel time and exit speeds over one distance range. **Z** or a right-stick click zooms at the cursor. **Q / E** or the shoulder buttons step through turns. **Esc** or **B** returns to the full track. **Tab** and **Shift+Tab** move focus. The map uses recorded positions and the comparison estimates times from 10 Hz samples. Gaps, handovers and local track cuts can prevent a comparison.
* **Pause → Ghost**, **Pit wall → Enable ghost** or **G** shows whether a manual ghost is waiting, recording, ready, playing or paused. Drive a clean full manual lap in fixed conditions. The car fades from view at close overlap. Use the timing delta to see the gap.
* **F9** opens the logbook. Readable reports go to `Logs` next to the Windows executable, or `Builds/Logs` when running from the editor. A read-only folder falls back to the profile.

## Give the circuit its own colours

Open **Design → Paint**. Choose **Classic**, **Tricolour** or **Grouped 4 + 1**. The grouped design places four narrow stripes ahead of a wide accent block. Turn on **Emblem** for the paired slashes. Choose a national flag or a club design that borrows your paint colours. **Apply to circuit** adds the badge to the editor, pause and live lap screens, and to both faces of the start gantry. Save the circuit to keep your design. Paint leaves grip, track limits and existing records intact.

## Local test circuits

Development and beta builds can open local circuit files from `%LOCALAPPDATA%\Kf.TrackLab\PrivateTracks` on Windows. The start screen shows **Debug · Test circuits** only when it finds a file. Select **Enable for this launch**, then open a temporary copy in the designer or set up a hotlap. Save explicitly to the preview library to keep edits. The preview uses a generic name in logs and leaves the original file alone.

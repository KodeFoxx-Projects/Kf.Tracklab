# How to trade lines with the AI

## A one-corner experiment

1. Pick a **Push** or **Qualifying** session. Turn **Recording** on in Run history. Let the AI run a clean flying lap so the engineer has a reference.
2. Take over with **View** or **Tab** before braking. Press **J** to compare paths. Watch for the ring around the bend and keep control until you clear the exit.
3. Try a later rotation. Leave the car straighter as you add throttle. A slower apex can work if the extra speed helps you down the following straight.
4. Hand back to the AI. Watch for **AI trying your line**. In the pause menu, compare **Speed**, **Throttle** and **Brake** at the same distance. The AI learning row shows active and pending counts. Check the engineer notes in Run history for the decision.
5. For a repeatable test, select a rounded bend in Design and choose **Practise**. Run **Reference**, then **V-line**. The approach is held constant. Check the exit speed and time to the following braking zone. Repeat the quicker alternative twice for a saved practice result.

## Reading the times

The live tower always shows **You** in orange and **AI** in cyan. Each column keeps the best official solo lap and independent sector records for that layout, car class and water level. The session best may be **Assisted** if control changed on that lap. A mixed lap never becomes either driver's solo record.

**Pause** compares the current session. **Run history → You vs AI** compares both drivers within the selected recording. Use Tab or the controller shoulder buttons to change history views. The graph selects each driver's best valid lap, falling back to an untimed lap or a partial trace. The sector minima may come from different laps.

**Follow a corner.** Move across the distance graph or the small track map. The orange and cyan markers show the two recorded positions at the same distance along the circuit. A ring and dot indicate overlapping positions. The speed or pedal values below the graph follow your cursor. The coloured strip marks the sectors. Tight groups of turns share a label, with a tick for each apex. Step through individual turns with the on-screen arrows, Left/Right, or LB/RB while paused. A missing sample stays blank. The positions are interpolated from 10 Hz data, so use Compare lines for a closer look at the paths.

**Review the lesson.** Choose **Next lesson** while paused, or select a turn and choose **Compare saved lines**. The orange line is yours and the cyan line is the AI reference. The grey edges show the road. Move the right stick, hover over the graph or close-up, or press Shift + Left/Right. Both markers follow the same position from entry to exit. LB/RB or the arrows change turns. Choose **Session traces** to return to the current drive. The right stick also scrubs the session and history graphs in **You vs AI**.

The header identifies the faster corner and the faster exit separately. Green map dots mark active lines, amber dots mark pending trials and grey dots mark lines the AI kept for comparison. A pending pass can appear before the first timed lap. An active line with an unverified lap gain has no measured full-lap benefit yet.

![Simulated teaching example in Pause with the two lines, speed graph and course map](media/lesson-lines.png)

**Did the exit pay off?** Open **Run history → Corners** to see two recorded paths clipped to the same entry and exit. The second comparison uses the original entry and finishes 80 m past the exit. A slower corner can take the lead on that stretch. Gaps, pit entry, a change of driver and recorded track-limit excursions exclude affected comparisons. Older recordings without matching geometry omit the road edges. The dots mark the two apex positions.

An older untimed pass can show **Est.** and **Track limits unrecorded**. You can compare the shapes and the estimated split, but the game cannot confirm a legal exit advantage. A missing or interrupted stretch is reported separately.

![Simulated comparison of two Zolder passes showing the lead at the exit and 80 m later](media/corner-review.png)

**Read the gains separately.** The session graph estimates a corner split from the two displayed traces. A saved lesson uses the higher frequency timing gates and may come from an earlier drive. A recorded AI reference comes from a session. A simulated AI reference comes from a private test. The test lap gain measures how much the AI improved after blending in your path. It can be smaller than your own advantage in that corner. Rejected tests also leave a reason in the engineer notes.

**Find the mistake.** Choose **Limits** on the pause or You vs AI graph. A red line and a ring locate the most recent recorded track-limits invalidation, even after a later valid lap. The affected driver's trace switches to the continuous pass containing the incident. **Back to best** restores the original comparison. The table keeps its session results throughout. The marker needs new telemetry with the physics event and enough samples from that driver. Older runs, gaps and a kerb touch alone cannot supply it.

| Mark | Meaning |
| --- | --- |
| No mark | Official solo result |
| † | Complete, clean sector by that driver on a shared, unfinished or otherwise untimed lap |
| * | Unofficial observation. It can include a track-limits error or a practice sector. |
| — | No attributable result yet |

The board prefers official values. Where those are missing, it uses a clean sector first, then an unofficial observation. Neither fallback changes records or ghosts. Old recordings lack per-sector driver and validity data. A full solo lap can provide a comparison, but an invalid lap from an older build cannot prove which sectors were clean.

## What counts as a line

At 120 physics steps per second the game checks whether any intact tyre reaches the track, including the painted edge. It projects the tyre shoulders using the wheelbase and the car's heading. Riding a kerb is legal while a tyre still touches the line or road. All four beyond the line invalidates the lap. Pit entries, damage and safety rules still apply. New recordings log the first track-limits loss and store boundary status with the 10 Hz trace.

The coach samples lateral position and speed at 21 equally spaced points from entry through exit. On normal tracks the gates sit 55–78 metres on either side of the apex. A handoff inside the window, an excursion, a safety interruption or a recovery breaks the sample. Completed clean corners survive a later mistake. A human can demonstrate another corner after a caution clears, even while the lap is invalid. The AI needs a valid attacking lap to establish its reference.

## How the AI decides

- **Quicker split.** With a live reference, a clean demonstration must gain over 0.020 s, enter no more than 2 m/s or 5% faster (whichever is larger), and lose no more than 1.5 m/s at exit. A faster valid solo lap against the AI can credit linked corners with a 0.010 s threshold and allow the previous exit's higher approach speed.
- **Quicker exit.** If the normal comparison fails, a comparable entry, up to 0.150 s lost in the corner and at least 1.5 m/s (5.4 km/h) extra exit speed qualify a new candidate for a private test. The AI must gain over 0.010 s both through the next 80 m and on a clean full lap. Short tracks cap the extra distance at a tenth of the lap. The test can finish in the background. Results take effect during preparation or at a lap boundary.
- **Missing reference.** A saved demonstration can be checked in a later matching Push or Qualifying session. The private driver uses matching car, tyres, water, layout, pace memory and active lines. The test does not write a leaderboard time. A simulated reference is identified separately from a recorded AI run.
- **Applying the result.** The AI smooths sampled offsets, fades the change toward the entry and exit, and adjusts its target pace. Its own steering and braking controller still drives the car. Two comparable failures or regressions over 0.060 s trigger a rollback. A verified exit is judged through the extended gate.
- **Engineer advice.** On a clear dry run at normal speed the engineer can name an upcoming turn, compare recorded AI and human passes, or suggest an experiment. A faster recorded AI exit can prompt an earlier unwind. If your saved exit works better, the AI receives the line and the engineer can call it out. Safety messages take priority. There are no driver replies during manual control.

The coach stores matching corner evidence locally. Turning recording off skips recalling and saving player demonstrations and collecting new traces. The separate dry AI planner can still test its own alternatives.

## When to try a V

A tight corner followed by a straight rewards an early return to power. Try braking mostly straight, turning later, accepting a lower minimum speed and opening the steering as the car points down the exit. A flowing arc can preserve more speed in a fast bend. In a linked sequence, check the following corner before declaring a winner. See [Driver61 on racing lines](https://driver61.com/uni/racing-line/), [prioritising corners](https://driver61.com/uni/prioritising-corners/) and [Lights Out on driving styles](https://lightsout.fyi/driving-styles).

TrackLab's automatic planner tests the V on bends with a radius up to 70 m, roughly 60° or more of direction change and at least 110 m of usable run-out. It requires a quicker exit, over 0.040 s gained in the drill and over 0.020 s gained in the full-lap comparison. These are tuning choices for the game. The white-line rule draws on the [FIA driving standards](https://api.fia.com/sites/default/files/2026_f1_driving_standards_guidelines.pdf#page=2).

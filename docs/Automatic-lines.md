# Automatic racing lines

## What changed in 0.6

Watch an AI Push run with the guide on. The map rings the next changed turn. The speed colours follow the AI’s plan. Cyan dashes show the original path where the two lines separate enough to read. **Test lap** is the gain for the whole first private lap, including all changed turns. The **Learned pace** percentage tracks a separate speed adjustment from grip and tracking errors. Taking control removes the extra stroke and gives your own corner lessons priority.

![Circuit Zolder from the chase camera. The AI stays left of the original cyan line for a later T10 apex.](media/06-line-chase.jpg)

[See the same pass from above](media/06-line-aerial.jpg) · [See Meadow Club retain its reference](media/06-line-retained.jpg)

The [background worker](../Racing/LineTrials.cs) checks a saved plan first. If the dry corner drills fail to find a repeatable gain, it now tries up to twelve alternative plans, including linked corners. The wet search already did this. Each candidate and reference starts with matching fuel, tyres, weather and pace. **Both clean flying laps must improve by more than 20 ms each.** The driver waits for a timing crossing if the result arrives mid-lap. Private results never enter the timing tower. With recording enabled a faster comparable live lap can save the proposal for rechecking. Two consecutive comparable laps more than 60 ms slower than the slower reference restore the original.

### Matched check for [#260](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/260)

On macOS, a disposable Release simulation called `LineTrials.Automatic` from fresh dry Push starts across five classes and the 19 circuits in the preview 127 teaching matrix. Against preview 127 physics the fallback raised accepted plans from **71/95 to 74/95**. A separate comparison with 0.6 load transfer enabled went from **69/95 to 75/95**, keeping all 69 original winners. The ordinary `--teaching` scan measures drill proposals before this fallback.

The six additional plans with load transfer were Spa GT and Clio Cup at T1, Snetterton 100 Clio Cup at T5, Kyalami Formula at T5 and Kyalami GT and M2 CS at T16. The first four used a late apex, the final two a V-line. At Spa the GT reference laps of 141.882 and 140.280 s became 141.840 and 140.238 s.

The captures above use an isolated macOS Godot 4.8 Debug session at 960 × 600, dry Push with the default compound. At Circuit Zolder the Formula car changed five turns. The first private lap fell from 70.074 to 69.413 s and the paths separated by up to 1.55 m near T10. The probe checked manual handover and AI return. At Meadow Club the GT kept the reference and the extra stroke remained absent.

## 0.5 adoption checks

Windows x64, Godot 4.8 .NET, Release, headless. Tested in the packaged preview 80 (`0.5-20261222.122917`) with the [adoption probe](../Editor/LineAdoptionChecks.cs). Run `--headless -- --smoke --line-adoption-probe` with the preview executable. This creates a disposable profile.

The probe drives Circuit Zolder and a new ten-point drawing, Alder Bend. For each car and surface it runs Push at 1×, closes the session and SQLite store, reopens both and runs at 8×. The second session uses the pace data saved by the first. Each session has a fresh reference driver with matching starting fuel, tyres, water and pace. A second independent driver follows the selected plan at 120 Hz. The probe checks the live path, position, speed, gear, steering, brake and requested and applied throttle against that driver at each session update.

**40 clean full-lap comparisons, 0 invalid.** This count covers the final reference and selected plans only. Sixteen choices improved both private laps, ran in the first session and passed revalidation after reopening. Four retained the reference twice. After each successful recall the test forced two misses with an impossible one-second target. All 16 held the line after one miss, then restored the reference and cleared the saved proposal after two. These are forced rollbacks.

**Six interruptions excluded.** A separate wet Formula run on Zolder briefly switched to manual control, then back to the AI at 8×. The pending plan stayed cancelled through the next crossing. A caution board, changed rain, a pit call, an off-track excursion and a simulated impact each cancelled a queued result too. The companion Hard Push probe checks cancellation and priority for saved drills and player coaching.

## First timed lap

Each row names one measured turn. **Late** means later apex and **V** means tighter rotation. Arrows compare reference → selected plan at 1×. Pickup is metres after the apex at the start of 100 ms of sustained power. The gate is 80 m past the lesson exit. Its clock starts 90 m before the apex. Negative deltas favour the selected plan. Lap deltas use the two displayed times rounded to milliseconds.

| Circuit | Class | Water | Turn | Pickup m | Exit m/s | Gate m/s | Gate Δs | Lap Δs | Reopen Δs |
|---|---|---|---|---:|---:|---:|---:|---:|---:|
| Zolder | Formula | Dry | T4 Kerb | 0.0→0.0 | 66.1→69.4 | 74.4→76.5 | −0.208 | −0.656 | −0.619 |
| Zolder | Formula | Wet | T16 Late | 12.5→0.0 | 38.5→42.4 | 58.9→61.0 | +0.057 | −0.295 | −0.277 |
| Zolder | GT | Dry | T6 Late | 4.2→3.1 | 44.5→47.4 | 52.4→54.3 | −0.163 | −0.679 | −0.653 |
| Zolder | GT | Wet | T16 V | 13.6→0.0 | 31.0→33.4 | 45.2→46.5 | −0.105 | −0.434 | −0.419 |
| Zolder | Truck | Dry | T6 Late | 6.3→5.0 | 30.0→31.7 | 35.3→36.3 | −0.201 | −0.629 | −0.602 |
| Zolder | Truck | Wet | T16 Late | 14.8→0.0 | 20.6→22.0 | 28.3→29.1 | +0.111 | −0.384 | −0.391 |
| Zolder | Clio Cup | Dry | T6 Late | 5.5→4.2 | 34.8→36.5 | 39.7→40.8 | −0.153 | −0.506 | −0.465 |
| Zolder | Clio Cup | Wet | T16 Late | 14.1→0.0 | 25.4→27.2 | 34.9→35.8 | +0.112 | −0.323 | −0.311 |
| Zolder | M2 CS | Dry | T6 Late | 5.2→4.1 | 37.6→39.7 | 43.3→44.7 | −0.158 | −0.454 | −0.401 |
| Zolder | M2 CS | Wet | T16 V | 13.9→0.0 | 28.0→29.9 | 38.4→39.3 | −0.057 | −0.337 | −0.330 |
| Alder Bend | Formula | Dry | T10 Reference | 0.0→0.0 | 60.4→60.4 | 71.1→71.1 | 0.000 | 0.000 | 0.000 |
| Alder Bend | Formula | Wet | T5 Late | 24.3→23.7 | 34.1→36.0 | 55.3→56.5 | −0.044 | −0.146 | −0.157 |
| Alder Bend | GT | Dry | T10 Reference | 0.0→0.0 | 43.1→43.1 | 52.1→52.1 | 0.000 | 0.000 | 0.000 |
| Alder Bend | GT | Wet | T5 Late | 24.7→14.8 | 28.3→29.7 | 43.3→44.2 | −0.043 | −0.233 | −0.229 |
| Alder Bend | Truck | Dry | T10 Compromise | 0.0→0.0 | 28.3→29.1 | 33.9→35.3 | −0.032 | −0.461 | −0.343 |
| Alder Bend | Truck | Wet | T5 Late | 25.3→14.1 | 19.6→20.4 | 27.5→28.0 | −0.059 | −0.337 | −0.361 |
| Alder Bend | Clio Cup | Dry | T10 Reference | 0.0→0.0 | 33.5→33.5 | 38.9→38.9 | 0.000 | 0.000 | 0.000 |
| Alder Bend | Clio Cup | Wet | T5 Late | 25.6→16.9 | 23.4→24.5 | 33.8→34.5 | −0.050 | −0.176 | −0.204 |
| Alder Bend | M2 CS | Dry | T10 Reference | 0.0→0.0 | 36.1→36.1 | 42.3→42.3 | 0.000 | 0.000 | 0.000 |
| Alder Bend | M2 CS | Wet | T5 Late | 25.4→16.2 | 26.0→27.1 | 37.4→38.0 | −0.031 | −0.213 | −0.209 |

Wet Zolder T16 shows why the whole lap matters. Formula, truck and Clio Cup crossed the gate later despite higher speeds. Their full plans still won. Earlier turns can change the approach speed here. Use the [matched-entry lesson](Corner-learning.md) to isolate a single change.

The companion Windows checks passed `--practice`, `--corner-matrix` (3,030 trials), `--teaching` (55/75 faster dry plans), `--wet-lines` (75 dry/wet pairs) and the engineer and Hard Push probes. These are automated simulation results. They measure neither physical controls nor rendering speed.

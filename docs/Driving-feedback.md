# Driving feedback in preview 80

Run the RacingTests executable with `--driving-trace` for the synthetic AI trace or `--wheel-patches` for single-wheel lock, braking, slide and release checks. The first emits one row per active 120 Hz tick. The second uses a 16 m wide test course and a rolling start at 36 m/s. These are measurements of TrackLab gameplay.

The trace columns are example/class/tyre, tick, signed distance from the apex (m), speed (m/s), requested and applied steering, requested and applied throttle, requested and applied brake, front load fraction, slip, normalized RPM and gear. Four groups of load (N), longitudinal slip and lateral slip follow in front-left, front-right, rear-left and rear-right order. Compare at the same distance. The check rejects non-finite motion, position jumps, rapid opposite shifts within 30 ticks and incomplete or invalid runs.

## Gear change

In the wet linked turns, the GT crossed the 2→1 boundary at 22.844 m/s, dipped to 22.480 and shifted back to second 0.200 s later. The gearbox now requires another 0.5 m/s drop before a single downshift. The normal RPM calculation still feeds engine braking, cooling, sound and the display. This is a small handling change. Reverse and jumps of more than one gear are unchanged.

Across 18,542 active ticks in the hairpin, crest and linked examples, all 12 Formula and GT runs were legal. Rapid reversals fell from one to zero. The linked wet GT took 11.642 s to the common gate (−0.003 s), exiting at 35.21 m/s (+0.01 m/s). No other displayed gate delta exceeded 0.001 s. These comparisons use simulated AI controls. The synchronized dashboard, audio and physical input checks are separate.

## Contact patches

| Class | Dry stop (m) | Wet stop (m) |
|---|---:|---:|
| Formula | 37.12 | 38.64 |
| GT | 49.33 | 52.15 |
| Truck | 75.19 | 82.55 |
| Clio Cup | 62.60 | 67.48 |
| M2 CS | 57.49 | 61.46 |

![Controlled braking, dry and wet lock, slide, TV view and chase view at the edge of the road](media/05-patch-motion.jpg)

# Driving feedback

Run the RacingTests executable with `--driving-trace` for the synthetic AI trace or `--wheel-patches` for single-wheel lock, braking, slide and release checks. The first emits one row per active 120 Hz tick. The second uses a 16 m wide test course and a rolling start at 36 m/s. These are measurements of TrackLab gameplay.

The trace columns are example/class/tyre, tick, signed distance from the apex (m), speed (m/s), requested and applied steering, requested and applied throttle, requested and applied brake, front load fraction, slip, normalized RPM and gear. Four groups of load (N), longitudinal slip and lateral slip follow in front-left, front-right, rear-left and rear-right order. Compare at the same distance. The check rejects non-finite motion, position jumps, rapid opposite shifts within 30 ticks and incomplete or invalid runs.

## Gear change

In the wet linked turns, the GT crossed the 2→1 boundary at 22.844 m/s, dipped to 22.480 and shifted back to second 0.200 s later. The gearbox now requires another 0.5 m/s drop before a single downshift. The normal RPM calculation still feeds engine braking, cooling, sound and the display. This is a small handling change. Reverse and jumps of more than one gear are unchanged.

Across 18,542 active ticks in the hairpin, crest and linked examples, all 12 Formula and GT runs were legal. Rapid reversals fell from one to zero. The linked wet GT took 11.642 s to the common gate (−0.003 s), exiting at 35.21 m/s (+0.01 m/s). No other displayed gate delta exceeded 0.001 s. These comparisons use simulated AI controls. The synchronized dashboard, audio and physical input checks are separate.

Run `--smoke --engine-probe --shift-feedback` to check the engine response on the same 12 approaches at 120 Hz, sampled at 60 frames per second. The engine cut or blip follows successive gears in simulation time. The clutch and exhaust sounds share one attack per 170 ms of real time to avoid overlapping bursts at fast-forward. Pausing holds both sounds and resetting clears them without queuing a delayed shift.

On Windows at 1×, all 92 shifts triggered both sounds across 9,286 frames. At 8× the engine followed all 92 changes across 1,177 frames, with 60 distinct attacks and 32 merged into bursts. The probe also checks rapid reversals, pause and reset. It measures game events and player state. Speaker latency and listening quality need a separate listening test.

## Steering and shift lights

The five lights on the steering wheel use the same normalized engine speed as the dashboard. They illuminate from left to right at 55%, 65%, 75%, 85% and 95%. The immediate incident replay and the live replay ring retain the displayed level. Saved TLR1 clips carry no engine speed, so their wheel lights stay off.

The Windows x64 check used preview 86 source (`0.5-20261222.142549`, `1d6d31b`) with this wheel-light change in an isolated profile. Run `--smoke --camera-probe --mount-test` to check the hands, wheel direction and lamp levels. The probe checked 44 combinations of chassis, driver and frame rate across 1,980 frames and matched live lamps to RPM for 21,829 Spa and Antwerp frames. The incident and director probes also check rewind and saved playback.

[Watch the GT through Opposite turns with game audio](media/05-gt-shifts.mp4). Godot recorded the hard-tyre AI pass at 1× in OpenGL Compatibility with a 48 kHz stereo mix. The diagnostic overlay moves the dashboard above the wheel and adds the simulation tick, normalized RPM, steering and running count of shift sound triggers. The clip covers 416 consecutive frames at 30 fps, four physics steps each, including all seven shifts. The original 1280 × 800 capture was scaled to 960 × 600. This capture predates the fast-forward audio revision.

![Four moments from the dry GT pass with the corresponding wheel lights, normalized RPM and gear](media/05-gt-lamps.jpg)

## Contact patches

| Class | Dry stop (m) | Wet stop (m) |
|---|---:|---:|
| Formula | 37.12 | 38.64 |
| GT | 49.33 | 52.15 |
| Truck | 75.19 | 82.55 |
| Clio Cup | 62.60 | 67.48 |
| M2 CS | 57.49 | 61.46 |

![Controlled braking, dry and wet lock, slide, TV view and chase view at the edge of the road](media/05-patch-motion.jpg)

## Matched control checks

Run RacingTests with `--matched-controls`. A 36 m/s rolling stop on level asphalt uses 70% and 100% brake, with and without pad modulation, in all five classes. Dry starts use the default set and full water uses wet tyres. Each case repeats twice at one step per batch and once at eight. The test compares all 120 Hz samples, measures distances to 18 m/s and rest, and counts ticks with at least one locked wheel. Grouping steps tests reproducibility only.

The hairpin, crest and linked bends share a rolling approach per class and weather. After the entry gate the production line follower guides AI or a synthetic manual driver. Binary commands carry rounding error into the next input. The pad proxy inverts the steering curve for a normalized stick and reports requests beyond full stick. Both proxies hold inputs for two physics ticks. Compare exit and downstream speeds in m/s, gate time in seconds and throttle pickup in metres from the apex. These are control-path checks. Physical keyboard, calibrated controller, synchronized audio and camera tests remain separate.

In the Windows preview 83 source fixture the truck stopped from 36 m/s in 63.81 m dry and 83.10 m wet at full direct brake, with 200 and 400 lock ticks. Pad modulation gave 64.39 m and 83.07 m with zero lock ticks. All three wet linked GT approaches crossed the entry at 54.090 m/s.

| Wet linked GT | Exit (m/s) | Downstream time (s) | Downstream speed (m/s) |
|---|---:|---:|---:|
| AI | 35.214 | 11.642 | 47.441 |
| Binary proxy | 33.396 | 11.630 | 46.355 |
| Pad proxy | 34.476 | 11.706 | 46.954 |

### Calibrated simulated controls

A separate Windows x64 check used the preview 86 source fixture with the wheel lights above. A temporary headless probe sent W/A/S/D events through Godot's key state. It also calibrated two simulated pads, saved and reloaded their profiles and checked neutral before driving. Both pads used a 16-bit stick and 8-bit triggers. Brake travel ran from 17 to 233 and throttle from 21 to 237 out of 255. One used default tuning. The other used steering, brake and throttle exponents of 1.35, 0.83 and 1.23. The probe inverted the axis curves to request the same guided inputs, then quantized the raw readings before the game's calibration and driving code.

All 72 passes were legal across three bends, Formula, GT and truck, dry and wet, with four control paths at each matched entry. The 18 AI and 18 keyboard passes matched the earlier AI and binary traces at the reported precision. Across 36 pad passes the largest absolute differences from the normalized pad were 0.007 m/s at exit, 0.004 m/s downstream and 0.001 s at the gate. The wet linked GT exited at 34.477 m/s on the default pad and 34.476 m/s on the tuned pad. Both took 11.706 s to the gate and reached 46.954 m/s there.

The five classes repeated each dry and wet stop twice from 36 m/s. All 100 stops agreed with their repeat. Full braking by keyboard and either pad reproduced the direct and regulated distances respectively to 0.001 m. At a requested 70% brake the largest change from the normalized pad was 0.095 m. Neither pad locked a wheel. Physical keyboard, controller and device latency checks remain with the player tests.

## Tyre marks and replay

Run `--smoke --wheel-damage-probe --patch-motion` and `--smoke --wheel-damage-probe --incident-motion` with a disposable profile. The first logs the first contact gain above 0.001 and first printed segment in 120 Hz ticks. A segment requires two adjoining samples. The second compares 12 scripted impacts across Antwerp, Heathrow and wet Zolder with 32 poses each. It checks mark timing at the hit, missing wheels, live state and venue cleanup. Only rendered runs read back instance transforms or save pictures.

`--smoke --director-replay-probe` also seeks across a synthetic wraparound and reloads the clip. The live field holds 4,096 segments and the tape retains at most 32,768 births. Scrubbing stays silent. Forward playback reconstructs rubber, grass and gravel from recorded deposits, estimates scraping from wheel condition and speed, and triggers a generic impact from the logged event. TLR1 stores no original audio, barrier material, microphone mix or complete wet spray. Replay cannot reproduce every live sound or recover worn-out history. The automatic incident rewind uses the original physics tick for each pose. In a saved recording of that rewind the older TLR1 clock remains frozen during recovery.

On Windows x64 at 960 × 600 in OpenGL Compatibility, a mark born at 257.633 s read back as 257.500 s. Storing whole ticks across the existing half-precision channels preserved 32,768/32,768 GPU slot reads over eight forward, reverse and repeated seeks. The synthetic time crosses 2²² ticks. The check compares birth tick, transform, surface and opacity, and verifies player routing with dummy audio. It does not measure speaker latency.

| Highbank GT, 36 m/s | Audio tick | First segment tick | Segments | Peak opacity |
|---|---:|---:|---:|---:|
| Controlled braking | — | — | 0 | 0 |
| Dry lock | 15 | 29 | 104 | 0.850 |
| Wet lock | 6 | 18 | 201 | 0.126 |
| Countersteer | 1 | 6 | 204 | 0.850 |
| Runoff | 0 | 5 | 106 | 0.540 |

The guided GT pass through Opposite turns also checked 469/469 segment directions and heights at their birth ticks. Chase, TV and replay used the same linked approach. Explicit seek, pause, a stopped clock, mute and the last frame all silenced replay contact cues.

# Road water and grip

The road shader uses local water depth and the circuit's reservoir separately. The lower-frequency ripple disturbs the reflected sky even under thick cloud. Fine detail fades with distance. Physical tyre passage reduces the reflected light where a path has drained. The dry shape and the water grid are unchanged.

![Standing water and tyre passage from the same elevated positions at Zolder, Spa, Antwerp GP and Highbank](media/05-road-water.jpg)

The Windows x64 comparison used a disposable preview 83 source fixture on a GeForce RTX 4080 at 960 × 600 in Compatibility. Each pair fixes the eye, sun angle and road station. Clouds continue to drift. Eight synthetic passes displace water through the production sampling function. Highbank follows a line 1.5 m right of centre across the bank. The scene omits the car and driving overlays to keep the surface visible. The simulation also ran independent AI laps on these layouts and Antwerp Historic and Docks.

Dry, downpour, displaced, clearing and renewed rain were each captured from low and elevated views. The displaced state adds a reduced-detail low view. The 44 matched frames retained the same draw counts and water samples. The wet GT lookup at Spa read 0.562 water in a wheel groove and 0.929 at the shoulder, giving grip factors of 0.837 and 0.789. These values describe TrackLab's simulation.

## Reproduce the physics check

Run RacingTests with `--weather`. A GT on wet tyres waits on a dry track for 60 seconds of rain, then drives two wet passes, one clearing pass and two passes after rain resumes. The test samples the same lateral position 45 m beyond the timing line on every pass and compares the depth with a parallel reservoir without traffic. It verifies an untouched opposite margin, valid laps, no damage and the same compound throughout. Six layouts passed all five crossings each.

## Timing limits

The [48 static camera samples](wet-frame-samples.csv) cover two processes per version. The first pair ran baseline then candidate. The repeat pair reversed order. Each window reports its first process-frame interval separately from the next 40 intervals. The runs were capped near 120 FPS. Median intervals for the repeat windows were 8.31–8.34 ms. The candidate's repeat p95 range was 8.35–11.12 ms versus 8.35–9.45 ms on the baseline.

The first switch to reduced detail at Zolder was slow in both versions. It took 220.93 and 123.18 ms on the baseline versus 408.16 and 199.03 ms on the candidate. A separate six-launch Zolder experiment used the same shader loader and reversed order after the first three runs. With a warmed cache, the baseline and candidate took 7.39 and 8.91 ms on the switch. Treat cold first-use cost as unresolved. These samples include a graphics preset change, scheduling and window presentation. They do not measure shader compilation in isolation.

The visual test used scripted tyre sweeps. The automated GT laps ran separately. Moving cameras, spray and lamp effects, Forward+, macOS and player feedback remain outside this comparison.

## Reflected lamps in Preview 90

On a wet road, the material compares the reflected view direction with the active car's front and rear lamp positions. Surface ripples and the amount of water left in each tyre groove affect the highlight. The four light sources use the car's existing lamp banks. This approximation covers the active car within ten metres of each fragment. It does not ray-trace occluding scenery.

Run the Windows player with `--windowed --resolution 1280x800 --audio-driver Dummy --disable-vsync --rendering-method gl_compatibility -- --smoke --surface-probe --wet-cycle --wet-lamps --wet-profile`. Repeat with `forward_plus`, then with Compatibility and `--low-power` after the separator. Use a disposable profile for each run.

The second wet crossing at each track includes an extra matched pair. The car stays on the brakes in both shots. Only the road's lamp inputs are cleared for the control. Releasing the brake must leave just the two front sources. The timing window precedes the comparison and excludes image readback. The first interval measures submission through the next draw. The p95 is the 38th sorted interval among the following 40.

![Spa GT braking in rain, with road lighting on the left and disabled on the right, from top to bottom Compatibility, Forward+ and low power](media/05-road-lamps.png)

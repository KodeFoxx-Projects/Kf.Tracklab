# TrackLab 0.4 rendering review

The priority for [#174](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/174) is keeping a braking board legible on approach, the tyres grounded and the track readable in rain. Spend extra pixels on a TV close-up only when frame delivery holds up. [Asset review](Windows-art-review.md) covers the meshes. [#173](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/173) covers player controls. Record Windows playtests in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189), which supersedes [#170](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/170).

| Target | Mean | 95th percentile frame time |
|---|---:|---:|
| Windows | ≥60 FPS | ≤16.67 ms |
| macOS | ≥30 FPS | ≤33.33 ms |

Both measures matter. A high mean can hide a hitch on every camera cut. These are acceptance targets, with no new frame limiter. The source review and automated state checks are complete. **Matched 0.4 hardware timings and captures remain open.**

## Review decisions and evidence

Numbers follow the checkboxes in #174, in order. The [Windows test card](Windows-04-handoff.md) covers the hardware checks. Headless checks establish game state only.

| Item | 0.4 decision and local evidence | What to check on the target device |
|---|---|---|
| 1 · Atmosphere | Keep distance haze, a low sun and woodland shaft meshes. The lighting probe verified shadow fade and rain tint. Defer volumetric lighting. | Read boards on approach in rain. The race sun is fixed. The film moves its own light and cannot certify a sunrise lap. |
| 2 · Shadows | Keep soft sun shadows and contact patches. [Recovery frames](Vehicle-review.md#collision-and-pickup-review) show the shadow staying on the ground during the lift. Defer coloured transmission. | Inspect loose wheels on slopes, split transitions and Forward+ occlusion at screen edges. |
| 3 · Indirect light | Keep cool fill and optional screen-space bounce. Editable layouts rule out a single venue bake. Reserve path tracing for offline reference. | Look for disappearing colour bleed on a pan. Compare Native with and without Forward+. |
| 4–5 · Lights and flare | All 11 vehicle lamp sets and recovery beacons passed state checks. Keep emissive accents, bounded streaks and instanced spray. Skip full-screen bloom, individual point lights, cookies and IES profiles. | Check lens occlusion in the gallery, wet spray against glass and undisturbed HUD contrast. |
| 6–7 · Camera and edges | Keep broadcast channel lag, vignette and grading. Defer optical aberration and shutter blur. The [opening](Opening-04.md) includes a cockpit shot. Gameplay has no dedicated photo or cockpit mode. | Compare Clean against each era during TV and recovery. Sweep MSAA at fixed scale on wire, paint, ghost silhouettes, logos and signs. |
| 8–9 · Surfaces | Preserve paint masks, local wear and distance-filtered value noise. The [vehicle comparison](Vehicle-review.md) shows rounded forms at three distances. Avoid extra relief, stochastic tile and splat passes. | Inspect transparent decals and gravel from a moving camera. Check repetition and distant shimmer. |
| 10 · Water | Keep wetness-driven road highlights plus one optional planar view. Silver Basin close-ups showed the building reflection in dry and wet conditions, with rings in rain. Defer caustics. | Inspect the docks at grazing angles. Check the transition to sky-only reflections on Low power. |
| 11 · Optical materials | Keep painted visor highlights and tinted glazing. Defer layered, scattering and refractive materials until close-ups justify the cost. | Check visor legibility and overlapping glass in chase and replay. |
| 12–16 · Cost and tuning | The Antwerp runs below separate first-use hitches from sustained cost. The Mac auto-tune probe passed. | Run the three-venue matrix cold and warm, then test Apply, Cancel and restart within the benchmark workflow. |
| 17 · Film | An isolated Mac editor check on `0.4-20261222.005359` tested Balanced and Low power. Skipping in rain and continuing to the menu both restored the chosen scale, MSAA, effects, crowd and scenery. The preference file stayed byte-identical in all four cases. | Recheck the [graded film and timed handoff](Opening-04.md#rehearse-on-windows) on a real display. |

For [#171](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/171), use the [mesh inventory](Windows-art-review.md) for source geometry and the [vehicle measurements](Vehicle-review.md#measurement-setup) for submitted primitives. Repeat the three camera angles with the same model and paint. Include the Boreal truck, whose second revised Native run reached 5.76 ms p95 in isolation. Record first entry and repeated switches separately from lap timing.

Run each probe separately from the extracted Windows folder. Keep the gallery and timed auto-tune run visible. The controls probe covers normal skips. Repeat the four film cases manually with both profiles and compare settings after relaunch.

```powershell
.\TrackLab.exe --headless --audio-driver Dummy -- --smoke --lighting-probe
.\TrackLab.exe --headless --audio-driver Dummy -- --smoke --intro-controls-probe
.\TrackLab.exe --windowed --resolution 1440x900 -- --smoke --gallery
.\TrackLab.exe --windowed --resolution 1440x900 -- --smoke --auto-benchmark-probe
```

## What runs

[project.godot](../project.godot) selects Compatibility. Windows can opt into Forward+ for one launch with [TrackLab Forward Plus.cmd](../tools/TrackLab%20Forward%20Plus.cmd). Verify the renderer that actually started in `TV_RENDER`. The [Godot 4.8 renderer matrix](https://docs.godotengine.org/en/4.8/tutorials/rendering/renderers.html) distinguishes engine support from the subset TrackLab enables.

| Graphics choice | 3D image budget and Auto MSAA | Effects at selection |
|---|---|---|
| **Balanced**, default | Up to 2.304 million pixels, maximum 100%, 2× | Two sun shadow cascades to 148 m, simpler sky and asphalt, eight focus samples in cinematic shots |
| **Performance** | Up to 1.1 million pixels, maximum 82%, MSAA off | Shadows, cinematic focus and flares start off. Lens rain beads are suppressed. Weather and surface grip still work. |
| **Low power & scale → Use low power** | Performance with a 720p height limit and MSAA off | Adds lighter scenery. Skips the startup focus pass while focus is disabled. Switching focus back on uses eight samples at Performance. |
| **Native** | Window resolution, 2× | Four cascades to 184 m, detailed sky and road highlights, 18 focus samples. Forward+ adds ambient occlusion and indirect light in perspective. |
| **125% / 150%** | Supersampling, 4× | Same effects as Native. Expect higher pixel and memory costs. Extra resolution stops at 14.75 million pixels or 8,192 on the longer side, with Native as the floor. |

[Graphics.cs](../Editor/Graphics.cs) lets players keep the chosen preset and separately limit 3D height to 540, 720, 900 or 1,080 pixels. [DisplayMode.cs](../Editor/DisplayMode.cs) keeps a 25% minimum scale, so very large displays can exceed the nominal limits. A 3,456 × 2,234 display at the 720p limit draws about 1,114 × 720, roughly 10% of its native 3D pixels. HUD resolution stays intact. Geometry, the simulation and full-window canvas effects do not shrink by that ratio. Try **Clean** if the TV overlay itself is expensive.

## Wind

Open **Settings → Graphics → Wind & crowd**. Choose **Calm**, **Breeze** or **Strong** and the direction the wind blows **toward**. The compass uses north at the top of the plan. **Reset wind** restores the east-southeast breeze. Compare **Test week**, **Promotion**, **Weekend** and **Race** attendance in a stand. The heading, strength and attendance are saved across launches, independently of the graphics preset. These controls affect scenery only. They leave tyre grip, vehicle handling and the forecast unchanged.

[Horizon](../Scenery/Horizon.cs) shares the wind vector with flags and windsocks. A second shader global carries the accumulated displacement into the visible sky and [detailed wet-road reflections](../Scenery/CircuitWorld.cs). Calm holds the current position. Changing direction starts from there. Look for the same flow after a TV cut and in the wet patches, with the sun and ridges stationary.

[Godot's sky shader documentation](https://docs.godotengine.org/en/4.8/tutorials/shaders/shader_reference/sky_shader.html) explains why using `TIME` directly would invalidate the radiance cubemap every frame. TrackLab leaves the cloud offset out of the lighting pass. An isolated Compatibility check confirmed that altering the shared global left the sampled radiance unchanged, while a weather material update refreshed it.

## Light, weather and visibility

| Implementation | What to look for and where the cost goes |
|---|---|
| [TrackLighting](../Scenery/TrackLighting.cs), [Horizon](../Scenery/Horizon.cs), [CircuitWorld](../Scenery/CircuitWorld.cs) | A single low directional sun aligns with the sky. Clouds cool the light and fade its shadows. Perspective fog ends at 680 m in forests or 820 m elsewhere. The track shader applies its own distance haze once, stronger in rain. Sky noise and forward scatter suggest atmosphere. There is no physical sky simulation or selectable dawn/dusk cycle. Plan view removes fog and sun shadows. |
| [Woodland](../Scenery/Woodland.cs), [Facilities](../Scenery/Facilities.cs), [Airfield](../Scenery/Airfield.cs) | Instanced trees reduce submissions. Translucent shafts suggest light through trees and cost overdraw. Economy shrinks the perspective tile radius from 880 to 600 m and hides shafts immediately. Decorative crowds and terminal roof ribs disappear on the next rebuild. Watch for skyline gaps after a TV cut. Compatibility has no volumetric fog. |
| [RaceCar](../Scenery/RaceCar.cs), [TrackLighting](../Scenery/TrackLighting.cs) | A soft contact patch anchors the car under the directional shadow. Each extra cascade draws casters again. Check banked corners, kerbs, detached wheels and a lifted wreck for floating or duplicate patches. Check the fade beyond the last split. Warm sun and cool fill tint the shaded side. No ray-traced contacts, coloured transmission or PCSS. |
| [IndirectLighting](../Scenery/IndirectLighting.cs) | Native and higher on Forward+ add screen-space ambient occlusion (0.85 m) and indirect light (2.2 m). Expect local darkening and colour bleed that can vanish at the screen edge. Compatibility supports SSAO in Godot 4.8, but TrackLab leaves it off there. SSIL requires Forward+. Keep dynamic GI off. A baked lightmap could suit a fixed terminal, but editable layouts invalidate a venue bake. Offline path tracing would only serve as a lighting reference. |
| [RecoveryRig](../Scenery/RecoveryRig.cs), [BrakeDiscs](../Scenery/BrakeDiscs.cs) | Beacons, beam meshes and halos suggest working lamps. Heated discs brighten locally. These cues avoid a shadowed point light per emitter. Check the tow in rain for clipped glare and visible wheel detail. No IES profiles or light cookies. |
| [Weather](../Editor/Weather.cs), [LensRain](../Editor/LensRain.cs) | Instanced streaks, paired spray and lens beads use bulk updates. Many overlapping translucent pixels can still cost time in close chase. Compare wet chase with wet TV and watch spray against the car, not just against the sky. |

## Camera and materials

| Implementation | Decision and limitation |
|---|---|
| [LensFlares](../Editor/LensFlares.cs), [Bokeh](../Editor/Bokeh.cs) | Perspective menu, intro, lap preview, TV and recovery shots can use layered flare sprites and streaks, capped at 12 emitters. This avoids applying broad bloom across the road. Cinematic focus samples colour and depth over the screen. [Godot's screen-copy order](https://docs.godotengine.org/en/stable/tutorials/shaders/screen-reading_shaders.html) can leave transparent spray or glass out of that image. Check fences crossing the car and focus changes at cuts. Keep the driver's chase and plan views clear. |
| [Broadcast](../Editor/Broadcast.cs), [Driving](../Editor/Driving.cs) | Clean, 80s, 90s and 2000s looks use stylised colour, edge falloff and analogue artefacts such as channel lag. Echoes do not simulate shutter motion blur. Compare Clean first, then ensure coloured kerbs, venue signs, flags and timing text remain distinct in each era. Exercise chase, aerial, circuit, director and recovery replay. There are no separate cockpit or photo modes to certify. |
| [DisplayMode](../Editor/DisplayMode.cs) | Compare Off, 2×, 4× and 8× on silhouettes, wire, long stripes, small signs and the ghost. Sample ceilings fall from 8× to 4×, 2× and Off past 4,194,304, 8,388,608 and 16,777,216 internal pixels. Drivers can lower them further. [MSAA](https://docs.godotengine.org/en/stable/tutorials/3d/3d_antialiasing.html) mainly helps geometry edges. Shader highlights and discarded fence pixels can still shimmer. Compatibility lacks alpha-to-coverage and TAA. |
| [CircuitWorld](../Scenery/CircuitWorld.cs), [RaceCar](../Scenery/RaceCar.cs), [Airfield](../Scenery/Airfield.cs) | Material branches combine authored base colours, conventional roughness on selected meshes, procedural road grain, grass bands, gravel, panel edges, joints, bolts and discarded gaps. Vehicle paint uses livery masks and calculated highlights for a metal-like response. Fine patterns fade with distance. Multiple scales of value noise on land and sky give fractal-like variation. No Perlin implementation, stochastic tile sampling, terrain splat stack, general normal/height map pipeline or parallax occlusion pass is required here. |
| [TrackWater](../Scenery/TrackWater.cs), [CircuitWorld](../Scenery/CircuitWorld.cs), [AntwerpCity](../Scenery/AntwerpCity.cs) | An R8 water grid carries local track wetness. Low settings add an angle-dependent sky tint. Detailed shading adds ripples, cloud colour and glancing sun highlights. The Scheldt, docks and placeable ponds and lakes use [shared water shading](../Scenery/WaterReflection.cs). See the water budget below. Check puddles against dry tyre paths and the quay at grazing angles. |

For glass, visors and paint, keep the current highlights until a sustained close-up shows a specific failure. Clear coat, cloth sheen, subsurface scattering, thin-film iridescence, optical refraction by index and spectral dispersion remain research. Most are subpixel at trackside distances. Any future pass should demonstrate a visible gain at the same camera and fit the measured frame budget.

## Evidence and repeatable checks

| Earlier dry reference | Earlier heavy rain reference |
|---|---|
| ![Dry chase with clear chevron and track boundary](media/lighting-dry.png) | ![Wet chase with darker sky and broken highlights on the road](media/lighting-rain.png) |

The [0.3 Forward+ pair](Windows-03-checks.md) shows a useful contrast check. In heavy rain the far treeline loses contrast and reflections brighten the road ahead. The white edge and green guide remain distinct. The distant board is too small to judge its lettering here. Repeat at approach speed on the current build.

- The [Spa geometry comparison](Windows-art-review.md) measured **2,841 → 1,722 trees** and **801,954 → 680,670 submitted primitives** with economy scenery on the same reduced wet TV view. Draws stayed at 90. The stationary Apple M5 test excluded spray and HUD. These counters cannot predict a frame rate.
- A short 0.4 cloud test used a fixed camera, Apple M5, Godot 4.8 Compatibility, 960 × 540 and two 1.2 s windows per variant. Heathrow dry at Performance, Heathrow wet at Native, Spa drizzle at Balanced and Antwerp dry at Native all showed motion. In the Heathrow pair a cloud patch moved about 5 px left and 3 px down. The hangar and dry road stayed fixed. Wet road highlights moved. Static and moving skies averaged 8.28–8.34 ms near the project's 120 FPS cap. This small, capped test cannot quantify GPU cost or replace the full driving runs.
- Earlier local Zolder diagnostics on Apple M5, Godot 4.8 Compatibility, build `0.2-20261215.233423`, Formula, 3,420 × 1,934 Native, 80s TV, measured first-ten-second p95 values of 16.11 and 16.58 ms with focus and 14.25 ms without it. Cold maxima were 71.6, 76.7 and 101.1 ms respectively. The runs differed in visible tree counts. This flags focus and cold frames for retesting. It gives no reliable speedup estimate for 0.4.
- [LightingVerification](../Editor/LightingVerification.cs) checks preset splits, sun alignment, cloud tint and shadow fade, dry recovery and renderer gating. `--smoke --lighting-probe` passed headlessly alongside the development and intro-controls checks. A display is required to compare images or time a GPU.

Run the packaged game with the same window, refresh rate, power source, car, layout and filter. These commands start a matched pair from the Windows package directory.

```powershell
.\TrackLab.exe --windowed --resolution 1920x1080 --log-file heathrow-dry.log -- --tv-test --venue=heathrow --layout=0 --car=0 --quality=1 --filter=0 --rain=0 --seconds=40
.\TrackLab.exe --windowed --resolution 1920x1080 --log-file heathrow-wet.log -- --tv-test --venue=heathrow --layout=0 --car=0 --quality=1 --filter=0 --rain=3 --seconds=40
```

1. Repeat with `--venue=antwerp --layout=0` for the docks. For wooded Spa replace both venue arguments with `--track=4`. Compare each dry and heavy-rain pair on Balanced and again with `--low-power`. Use a fresh log name for each run. Include the first cold launch and a warm repeat. Check the native display size too, especially on Retina.
2. Compare the same camera and road position in clear low sun and cloud. Wet weather changes both sky and road. Record those conditions honestly and leave true sunrise and dusk pending a controllable sun. Inspect board legibility, fence shimmer, wet glare and brake markers while driving. Add a separate TV cut and recovery check. Preserve one matched pair of frames per venue.
3. Record build, GPU, driver, renderer, output size and actual internal size, MSAA, weather, car, route, preset, filter and power profile. Use [TVBenchmark](../Editor/TVBenchmark.cs) output. `TV_RENDER` gives the internal size. `TV_SAMPLE` gives per-window p95/p99, maximum, over-50 ms count, CPU/GPU timings and cuts. Keep unavailable GPU times blank. Use `TV_DONE` for whole-run mean and p95. Never average window percentiles.
4. If a target fails, repeat with one change at a time. Try focus off for TV, shadows off for dense tracks, then a smaller image for rain. If lower resolution barely helps, examine geometry, uploads, CPU timing and cut behaviour before losing more image detail. Attach evidence and the remaining defect to [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189).

## Water and sky budget

The shared sky starts with broken clouds and a low sunset on every circuit. The sky, woodland light shafts, vehicle highlights, wet road and water specular highlights follow the same direction. Forecast sunshine opens the cloud cover. Rain softens the light and adds rings only where the camera can resolve them. This is a fixed sun angle.

Ponds, lakes, docks and the Scheldt use one shader. Exposure scales the wave slopes and the river adds a slow current. The extra reflection pass is limited to one **480-pixel-wide** unlit view of the static circuit mesh, clipped at the nearest active water height. Other heights use the sky approximation. The view switches off outside the near range, in plan view, on lower presets and with lighter scenery enabled. Cars, instanced trees, separate GLBs and people are outside this reflection mesh. There is no ray tracing, water refraction or caustics pass.

## Development measurements

These are short, isolated measurements taken while integrating the 0.4 preview on Apple M5, Godot 4.8 Compatibility, 1280 × 800. The run used Formula on Antwerp GP in wet weather and the 1980s TV filter. GPU time was unavailable. The measurements do not certify another build or a Windows device.

| 15-second run | Internal pixels | Average FPS | p95 frame | Longest frame | Frames over 50 ms | Mean draws |
|---|---|---:|---:|---:|---:|---:|
| Native, MSAA 2×, before | 1280 × 800 | 116.4 | 9.62 ms | 94.75 ms | 3 | 347 |
| Native, MSAA 2×, primed | 1280 × 800 | 119.4 | 9.46 ms | 33.55 ms | 0 | 347 |
| Low power, MSAA off, before | 1049 × 656 | 117.6 | 12.70 ms | 87.07 ms | 2 | 222 |
| Low power, MSAA off, primed | 1049 × 656 | 119.7 | 12.16 ms | 31.71 ms | 0 | 222 |

In matched heavy-rain runs, the first visible tyre marks, belfry hands and dock cranes triggered long frames around 4 and 8 seconds. Removing each draw in isolation removed the corresponding stall. [MaterialWarmup](../Scenery/MaterialWarmup.cs) submits a clipped instance of each material and mesh format at setup, including the cinematic skid-mark variant. It frees the proxies after one draw. The benchmark still counts all frames in the timed pass. Temporary per-frame diagnostics recorded p99 falling from 11.32 to 10.12 ms on Native and 14.79 to 13.03 ms on Low power.

The cost shifted to loading. The first cold Native startup frame outside the timed pass grew from 1.155 to 1.451 seconds. The primed Low power startup frame took 1.057 seconds. A smaller 26–32 ms frame remained near 3.9 seconds. Low power reduced draw calls by about 36% but its p95 was slower in this sample. Measure startup and the full run separately on Windows, including a cold launch and a repeat on the same hardware.

## Graphics terminology for future releases

Use [Prompting Atlas · Graphics](https://promptingatlas.com/fields/graphics) to identify terms for lighting, atmosphere, materials, lens effects, shadows and sampling. Check each idea against the active Godot renderer and a measured scene. In the menu, describe what changes on screen and the performance trade-off in plain language. For example, lower the 3D resolution for a pixel-bound scene, try fewer samples for costly edge smoothing and try fewer shadows for a scene with many shadow casters. Retest the same camera and weather after each adjustment. Keep UI text at display resolution.

The extended developer comparison runs three venues, both cameras and two weather states, one process at a time. From the repository, run `node tools/track-benchmark.mjs path/to/TrackLab.exe 1920x1080 balanced 15 0`. Use the executable inside the app bundle on Mac. Choose balanced, low or native, then seconds per case and the numeric car ID. Keep the game visible. Review summary.json in the printed directory before sharing. Raw logs may contain local paths. The player-facing benchmark is a separate short test.

For [#193](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/193), run the matrix twice with `1280x800 balanced 10 0`. Keep only rows with `valid: true` and repeat any cases that lost focus or changed size. Report the two passes separately. Each launch starts a new process and can reuse driver caches.

The 0.5 command-line benchmark records `firstFrameMs` and `secondFrameMs` after the window settles. The first second includes the frame that crosses the one-second mark. Compare `firstSecondFrames`, `firstSecondP95Ms`, `firstSecondMaxMs` and `firstSecondOver50` against the full run. Both slow-frame counts include intervals of exactly 50 ms. Check `coldMs` and `focusWaitMs` separately for startup delays. The published 0.4 player only reports whole-run and interval statistics for measured frames.

Append `--render-stats` to a direct `--tv-test` run for mean and peak draw calls, peak video memory in bytes reported by Godot, and the sample counts for each metric. A missing counter reads `unavailable`. Upload and camera-cut peaks cover the entire associated frame. A zero upload count means the measured interval contained no recorded tree uploads.

Use `--switch-cameras` in a separate run of at least ten seconds. It enables the counters and alternates chase and TV at two-second intervals, four times. Compare `switches`, `switchMaxMs` and `switchOver50` with the fixed-camera runs. The switch measurement covers the next frame and counts intervals of 50 ms or longer. Keep camera-switch measurements separate from venue changes.

The 0.5 runner saves each `TV_EFFECT` line in the row’s `effects` array. The first active lens beads, tyre spray and glint each get one entry if observed. `frameMs` measures the entire frame. Other work can coincide, and an active emitter may be occluded. Check `glintBeforeTiming` for a glint already active during setup. Older players omit the array.

For the wet warm-up experiment, run the player directly with `--windowed --resolution 1280x800 --audio-driver Dummy -- --tv-test --track=4 --car=0 --quality=1 --filter=0 --rain=3 --seconds=10`. Repeat with `--warm-wet` appended. On Compatibility this draws the airborne rain at time zero and submits transparent lens beads and a clipped spray instance during setup. Report the time from launch through the second driving frame as well as the individual intervals. An earlier shader draw can move a delay into setup. Confirm `warmWet=True`, then compare startup and the first measured second in off/on/on/off order. Add `--chase` for the chase camera.

For the first yellow flag on Compatibility, run `--windowed --resolution 1280x800 --audio-driver Dummy -- --tv-test --track=5 --car=1 --quality=2 --filter=1 --rain=3 --tow --seconds=62`. Add `--cold-flags` to skip the clipped cloth draw at session setup in an isolated run. Compare setup, first second and `TV_EFFECT name=yellow` across alternating runs. That marker measures the whole frame with the first active flags. It cannot establish shader time, visibility or the state of the driver cache. Exclude unfocused or resized runs.

For the dry Spa TV glint check use `--rain=0`. In Compatibility a direct TV launch skips the logo, so it draws the same zero-gain flare during setup if no light is already active. `warmGlint=True` identifies this draw. The first active glint still has its own `TV_EFFECT` row. Compare with `--cold-glint` to skip preparation while keeping the effect enabled, then with `--no-flare` to disable the effect entirely. Record startup time (`coldMs`), first-second peak, first glint and whole-run peak. Keep driver cache state and process startup separate.

### Native Mac graphics check for 0.5

Extract the matching Mac ZIP into `Builds`. From the repository root in Bash, keep each window visible, focused and unchanged. Run the first matrix before other graphics tests. The printed temporary directory holds private logs and captures.

```bash
(
set -e
repo=$PWD
game="$repo/Builds/TrackLab.app/Contents/MacOS/Kf.TrackLab"
cd "$(mktemp -d)"
pwd
for option in '' --warm-wet --warm-wet ''; do
    node "$repo/tools/track-benchmark.mjs" "$game" 1280x800 balanced 10 0 $option
done
probe() {
    local dir
    dir=$(mktemp -d "$PWD/probe.XXXXXX")
    TMPDIR="$dir/" "$game" --audio-driver Dummy --log-file "$dir/run.log" --windowed --resolution 1280x800 "$@"
}
wet=(-- --smoke --surface-probe --wet-cycle --wet-lamps --wet-profile)
probe --disable-vsync --rendering-method gl_compatibility "${wet[@]}"
probe --disable-vsync --rendering-method forward_plus "${wet[@]}"
probe --disable-vsync --rendering-method gl_compatibility "${wet[@]}" --low-power
for check in surface weather development drive-benchmark auto-benchmark loading director-replay gamepad; do
    probe -- --smoke "--$check-probe"
done
python3 -B "$repo/tools/check_fps.py" "$game" --renderer gl_compatibility --captures fps-window
python3 -B "$repo/tools/check_fps.py" "$game" --renderer forward_plus --fullscreen --captures fps-full
)
```

- **#193** Require 12 valid 1280 × 800 Compatibility rows per `summary.json` on the same build and adapter. Compare startup, first lens and spray frames, opening second and full pass against the Mac 30 FPS target. Check `warmWet` only activates on wet rows in the middle two runs.
- **#202** Check the actual renderer, size and low-power flag in `Surface settings`. Each [wet cycle](Wet-road.md) should yield 21 focused `WetCost` samples, 15 crossings, three dry resets and 48 PNGs. Repeat interrupted runs.
- **#223** Inspect the FPS on/off pairs at 960 × 600 and fullscreen, the GPU and benchmark result pages, loading, replay and pause. Compare the reported GPU and API with the active renderer. Record the Mac model, macOS version, display scaling and actual pixel sizes. The 150% 3D preset does not test desktop scaling.
  - For Auto Tune, match the highlighted row in `Tune-Results.png` to the measured GPU in `Tune-GPU.png`. Look for `Auto tune probe passed` in `run.log`. In the final `auto-tune` summary in the private JSONL log, check that `elapsedMs` is below 60,000 and `restored=true` confirms the original settings were restored. If `run.log` says `Functional check only`, repeat in the foreground before reporting timings.

### 0.4 Mac preview observations

Apple M5 at 1920 × 1080, 2× MSAA, 1980s chase view, Formula on Mediums at Meadow Club. An isolated manual-input fixture recorded a personal best and replayed it. The first visible ghost frame took 87.27 ms before warming the clipped mesh format and 8.34 ms afterwards. The first and second replay windows then measured p95 9.29 and 9.27 ms, peak 24.64 and 11.04 ms. Repeat on Windows with real input before signing off #159.

At Highbank, a manual Medium to Soft stop and resume produced peaks of 20.80 ms after pause, 20.40 ms on the first sunshine change and 10.55 ms on the second in the first 150 frames. A wet start peaked at 74.45 ms on frame four, with 73.79 ms between frames. The process and UI measurements were 0.11 and 0.56 ms. No generation-two collection coincided. The direct diagnostic skipped the entire introductory warm-up. Two more direct trials peaked at 77.20 and 70.54 ms. With a normal player skip preserving warm-up, wet p95 was 10.56 and 18.27 ms, peak 20.06 and 21.97 ms, with no frames above 50 ms in either 150-frame window. An unfocused repeat was excluded. The original Windows reports still need the exact checks in #189.


On the extracted 0.4-20261222.010107 Mac preview the 12 Formula passes at 1280 × 800 Balanced, Compatibility and 2× MSAA measured 110.3 to 120 FPS with a worst p95 of 12.81 ms. Each lasted ten seconds on Heathrow, Antwerp or Spa, using dry and wet conditions in chase and TV. Fourteen intervals still exceeded 50 ms, twelve at Spa. The revised runner records up to eight detailed slow intervals per pass and excludes focus loss or resizing from its score. Record the excluded rows too.

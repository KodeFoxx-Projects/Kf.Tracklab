# TrackLab Unreal feature and evidence matrix

Use the [41-page visual guide](AAA_Racing_Game_Visual_Quality_and_Implementation_Guide.pdf) as the visual target. Pages 1–11 are concept references. Pages 12–41 cover implementation and review, alongside the supplied Unreal Engine Master Prompt §§1–16. A reference image earns no implementation credit. The [release plan](Release-0.8.md), player feedback and verified runtime behavior determine what ships.

## Whole session review

Use the [driving comparison](Unreal-Driving-Parity.md) for the corresponding 0.7 code and acceptance cases, from starts and timing through coaching, results and replay.

[Review #356](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/356) applies across the port. Start with a new disposable driver. Compare the same route through the 0.7 game, including cancellation, switching input and returning. Record where a player can continue, where state changes, and where the path ends. A standalone scene, screenshot or automated lap proves only that step.

| Play through in order | State to verify on the way back |
|---|---|
| Select a driver, open the library, pick a venue layout or copy it to the editor. | Return to the same selection. Keep the original unchanged. Check another driver sees only their own work. |
| Shape curves, grade, banking, kerbs, terrain, water and pits. Undo, save, reopen, test drive, revise and test again. | Restore the camera, selected point, undo history and pending edits after a drive. Compare road, grip and landmarks between design, test and race. Check event configurations share the venue. |
| Pick car, livery, compound, fuel, weather and mode. Take over the guided lap, then hand back control. | Keep setup and input preferences. Check starts, sector splits, lap validity, flags, standings, rival behaviour, ghost and tyre state against the same events. |
| Run several laps, leave the road, scrub tyres, damage the car, pit or call recovery. | Compare telemetry, steering feel, engineer cues and visible wear. Service only requested parts. Verify lap invalidation, pit exit and neutral controls. |
| Finish or abandon, inspect results, review markers, replay, compare laps and retry or return to design. | Distinguish an abandoned run from a result. Confirm replays and history reference the correct driver, car and track revision after restart. |

### Check the picture as well as the controls

The prior [race camera list](../Editor/Timing.cs) has Chase, Top-down, Circuit, TV and Onboard. [Pit service](../Editor/Driving.cs) uses TV pan, Wheel, Onboard and Overhead. [Broadcast](../Editor/Broadcast.cs) has Clean, 80s TV, 90s TV and 2000s TV with three tape-strength settings. Compare each separately. Match framing, pan, lens, listener, visibility through cuts and the return camera. Grade only the 3D scene so timing, captions and controls stay sharp. Check low motion, speed blur, exposure and colour against the same approach, action and exit. The current Unreal trackside view alone cannot satisfy that list.

| Review in every affected view | Evidence to bring back |
|---|---|
| Bodywork and surfaces | Inspect panel reflections, tyre contact, seams, scratches and wet rims. Vary roughness and normal detail with material scale. Check mips, occlusion and restrained procedural noise under motion. Keep smooth paint where the finish calls for it. |
| Lighting and weather | Compare dry and overcast HDRIs, soft shadows, volumetric light, skin and leaf scattering. Check transitions and highlight detail in SDR. Test HDR output separately on a supported display. |
| Water and particles | Inspect wind ripples, depth tint, reflections, spray, dust, smoke, sparks and debris at different speeds. Check camera visibility and temporal trails. Compare [planar reflections](https://dev.epicgames.com/documentation/en-us/unreal-engine/planar-reflections-in-unreal-engine) on supported flat water against their extra scene render cost. |
| Presentation and performance | Use the [desktop review](Desktop-UX.md) and check gamepad, mouse and keyboard. Record camera, phase, settings, driver build, full and reduced detail, one defect per failing category and a repeatable comparison. Measure live frame times separately, with the same view and no capture requests. |

## Production review

**Every asset, presentation category and game-quality review must reach 9.5/10 or higher.** A provisional review, an untested view or a lower score keeps the item open. No averaging across vehicles or categories. Record silhouette and bodywork, wheels and contact, materials, glass and interior, lighting, world, motion and UI separately. Include driving response, sound, animation, editor usability, reliability and performance in the overall decision. A score cannot waive a failing functional test.

- Match page 2's original indigo GT under comparable lighting. Inspect the thin blue stripe, wing supports, layered lamps, curved reflections, carbon edges, grille depth and loaded tyre footprint. Use pages 3–6 and 8 to differentiate all [23 models in eight classes](Unreal-Vehicle-Review.md). Keep a single catalogue even where a concept suggests another car.
- Review matched garage, cockpit, chase and TV images dry and wet, at speed and in slow motion. Compare approach, contact, separation and recovery. Trace lamp output, exposed mounts, cracked glass, paint transfer, debris, wheel posture and changed steering to the same contact. Reject mirrored scars, rubbery folds and floating tyres.
- Pages 7, 9 and 10 tie pits, the editor, coaching and the HUD to real simulation events. Compare input, picture, audio and recorded results at the same instant. Include failed and cancelled operations.
- Keep one terrain and scenery world for each of [21 venues](Unreal-Venues.md). Select among 40 timed layouts and handle the untimed Lommel pad separately. Keep weather, date and time independent of layout. Never duplicate a whole world for another route.

## The first complete journey

Validate the tyre model on the Lommel pad independently. On Brands Hatch Indy, select Fun Cup 1.8, drive Paddock Hill through a worn, graded sector, repeat in rain with a rival, enter the pits, collide, inspect the replay, edit the corner, save a copy, reopen and drive it. Compare resulting geometry, telemetry and input state to the public baseline. This journey remains **incomplete**. A guided lap verifies only one part of it.

The **in-game designer is core gameplay**. Retain the 0.7 actions, keyboard, mouse, trackpad and gamepad paths. Test at 960 × 600, high scaling and fullscreen. If profiling justifies an editor-only lower detail tier, reduce distant scenery, shadow or reflection cost first. Keep terrain contours, lake boundaries, visible joins, bridges, kerbs, banking, controls, collision and test-drive geometry identical. Restore the driving preset on exit or cancellation.

## Twelve baseline workflows

Compare the existing Godot source with the native [Unreal module](../Unreal/Source/TrackLab/). The following are open review boundaries. Keep historical files intact. No automatic import of older saves is required.

| ID | 0.7 workflow and Unreal entry point | Remaining acceptance work | Issues |
|---|---|---|---|
| F01 | Library and garage · SessionMenu, RaceRoute | Filter, stock copy, history, all venue identities and practice pad | #325 #331 #350 |
| F02 | RoadTools · TrackWorkshop, TrackDocument | Surfaces, kerb themes, props, pits, crossings, camera orbit and edit parity | #337 #338 |
| F03 | Terrain · WorkshopTerrain | Seed, sculpt, level, lake basin, closing-edge bridge and jump eligibility | #337 #344 |
| F04 | HotlapSetup · TrackLabDrive, RaceDynamics | Practice fuel, mode presets, flags, ghost matching and first drive | #328 #336 |
| F05 | Input · RacePad, RaceRumble, TrackLabDrive | Seamless AI handoff, device switching, reconnect, bindings, wheel and pedals | #336 #338 |
| F06 | Lessons and line learning · RaceRoute, RaceOpponent | Private lessons, 80 m gate, human/AI distance traces and undo learned lines | #336 #339 |
| F07 | WetTrack, TyreDeposits · RaceDynamics, TrackLabCircuit | Local water, rubber and dry line, per-wheel grip, rear steer, lab and weather controls | #329 #332 #351 |
| F08 | PitService · CrashZone, RaceSafety, TrackLabPitCrew | Classification, flags, puncture, repairs, cooling, fuel, pit choreography and recovery | #334 #335 #341 |
| F09 | RaceDesigns, DriverLook · CarPaint, SessionMenu | Compare all designs, channels, number, sponsors, helmets, crew, voices and setups across drivers | #325 #338 #355 |
| F10 | ReplayTape · TrackLabDrive, TrackLabAudio | State playback, quarter-second stepping, clips, ghost identity and arrivals | #339 #347 |
| F11 | TelemetryStore, LapReview · TrackDocument, LocalProfile | Profile isolation, run library, SQLite, compatible comparisons and plots | #337 #339 #355 |
| F12 | MarkerReport, ReadableRunLog · TrackLabGameMode, ImpactDiagnostics | Markers, live log desk, TXT/JSONL, historical CLI and privacy checks | #345 #348 #354 |

## Existing benchmark and evidence

Use Settings → Test graphics for a short recommendation and [the same benchmark runner](Unreal-Preview-Windows.md) for controlled sessions. Each row specifies a reproducible test or the missing input needed to make it reproducible. **Partial** means a relevant implementation exists. **Open** means the required scenario still needs integration. Neither status is a pass. Link captures, build, hardware and measured limits in the corresponding issues. Keep player-only checks in [#330](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330).

| Case | Code or asset and setup | Evidence required | Status |
|---|---|---|---|
| B01 Garage | F01/F09 · GT, Original then team design | Four views, clearance, material slots, draw cost, cancellation | Partial #325 #349 |
| B02 Dry lap | F04 · FunCup, Indy, guided lap then manual | Full lap, sector gates, motion and timings | [Partial](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/328) |
| B03 Worn road | F02/F07 · Paddock Hill kerb and runoff | Aggregate, repairs, contact IDs, slip, vertical motion, sound and dust | Partial #331 #343 |
| B04 Wet lap | F07 · same lap, rain and rival | Spray, drying line, puddles, wet paint, braking delta and GPU time | Partial #332 #342 |
| B05 Light cycle | DrivingRange sky · sunset, night and pit lane | Exposure, headlights, glass, cached shadows and cost | Open #332 |
| B06 Dynamics | F07 · Lommel straight, skidpad, slalom, bump | 120 Hz slip, travel, brake distance and speed comparisons | Partial #329 |
| B07 Damage | F08 · rub, offset, rear lock, paired and second impact | Scuffs, fragments, impulse, energy, alignment, handling and solver cost | Partial #335 #341 #351 |
| B08 Traffic | F06 · Indy with rival then grid | Pass, contact, limits, standings and CPU profile | Partial #336 |
| B09 Roster | F01 · each class, layout and eligible jump | Stable IDs, track hash, model-specific logs and split times | Partial #325 #331 |
| B10 Pits | F08 · valid stop, abort and release | Tools, real displays, clean tyres, service state and timings | Partial #334 |
| B11 Streaming | F03 · GP at speed, warm and cold | LOD transitions, wildlife variation, wind, moving water, hitches and residency | Partial #344 #347 #352 |
| B12 Cameras | F10 · switch views then replay impact | Mirrors, instruments, matching states and cost | Partial #339 |
| B13 Feedback | F05 · dry, wet, kerb, lock, crash and mute | Audio parameters, actual listening, pad and wheel feel | Partial #333 #338 |
| B14 Repeatability | TrackLabGameMode · Test graphics twice and cancel | Exact settings restore, camera, sample order and focus | Partial #345 #353 |
| B15 Real frames | BenchmarkReport · native and TSR at equal output | Base frame distribution, artifact review, CPU/GPU and memory | Open #353 |
| B16 Optional GPU paths | Installed plugin and runtime capability probe | Test supported reconstruction, latency and generated frames separately, retain fallback | Optional, unverified #345 |
| B17 Asset pipeline | Blender exporters and Unreal import · rebuild clean | Rights, generation recipe, shader cost, memory, close-up and gameplay | Partial #327 #346 |
| B18 Editor | F02/F03 · Plan → terrain → Test → reopen → coach | Undo, IDs, terrain, collision, focus, errors, time to drive | [Partial](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/337) |
| B19 Diagnostics | F11/F12 · two drivers, saved track, event and restart | Reconcile TXT, JSONL, SQLite, CSV and marker with actual run | Open #354 #355 |

Use timed runs under one minute each. Compare cold and warm repeats with real elapsed time, foreground focus, uncapped frame rate and frame generation off. Require mean ≥60 real FPS, p95 ≤16.67 ms and no sustained drops at the chosen playable settings. Report p99, slowest 1%, hitches, input latency, VRAM and headroom. Keep the 60 FPS cap in ordinary play. Record actual output, internal resolution, driver, features and missing data. Separate screenshots and fixed-step replays from timing. Verify Windows DX12 first and Mac Metal separately. Keep every acquisition at €0 with [provenance](Unreal-Assets.md).

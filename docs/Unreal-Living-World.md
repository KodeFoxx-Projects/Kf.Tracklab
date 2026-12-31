# River crossing · Unreal Engine 5.9 scene test

This is a proposed test for the Unreal player. The source assets have been checked locally. Water, foliage motion, camera behaviour, sound and performance still need in-engine evidence.

## One repeatable drive

Use an original 240 m test road on a wooded bend beside a river. Include a short bridge, a sheltered pool, a shallow paved ford on a separate service route and a braking marker visible through morning mist. Keep this fixture separate from the racing layouts. Mark the riverbank at 0.1, 0.5 and 2 m water depth so a camera, collision probe and rendered bed can be compared at the same positions.

Record a Fun Cup 1.8 crossing the bridge at 60 km/h, passing through 5 cm of standing water on the service route at 20 km/h and stopping clear of the ford. Run a dry control first. Repeat with the same input trace, sun angle and seed in rain and a crosswind. Use a floating test object and a separate submerged camera for deep water.

## Water, riverbed and atmosphere

1. Enable the [Water plugin](https://dev.epicgames.com/documentation/en-us/unreal-engine/water-system-in-unreal-engine) in the test project. Give the [river spline](https://dev.epicgames.com/documentation/unreal-engine/water-body-actors-in-unreal-engine) a broad pool, a narrowing and a downstream bend. Set width, depth and velocity per control point. Use a 1 m/s reference current over a marked 10 m reach. A passive tracer following that field should take about ten seconds. Repeat at zero and reversed flow. River motion follows spline velocity. Test wind ripples separately.
2. Sculpt a continuous gravel bed with silt near the bank, larger rocks at the bend and exposed wet edges. Compare bed collision and surface height at the markers. In [Single Layer Water](https://dev.epicgames.com/documentation/unreal-engine/single-layer-water-shading-model-in-unreal-engine), adjust absorption, scattering and refraction so stones are sharp in shallow water and progressively harder to see at depth. Check reflections of trees and the bridge from a low camera and when objects leave the screen.
3. Give the river its own underwater post-process material. Move a camera from 0.5 m above to 1 m below and back. Check the transition at the waterline, attenuation with distance, underside of the surface, sediment, bed texture and rock occlusion. Repeat under the bridge. Reject a visible volume boundary, exposed sky below the bank or a floating bottom.
4. Compare a local ripple simulation with a cheaper animated normal field. Drop one object, then two at different points, then run the ford crossing. Check expanding, overlapping rings, downstream wakes, foam behind rocks and settling after motion stops. Use bounded [fluid simulation](https://dev.epicgames.com/documentation/unreal-engine/fluid-simulation-in-unreal-engine-overview) near contact only if the comparison justifies the cost.
5. Use [height and volumetric fog](https://dev.epicgames.com/documentation/unreal-engine/volumetric-fog-in-unreal-engine) with denser mist in the channel and thinner air over the road. Compare sunrise, headlamps and bridge shadows. Look for light trails and loss of braking-board contrast. Check reduced settings with volumetric fog disabled.

## Shared motion and sound

Record one time-varying wind vector in metres per second, plus gust seed and rain intensity. Try still air, 4 m/s across the road and an 8 m/s gust, then reverse direction. Feed the same samples to gameplay, sound, Niagara and a [material parameter collection](https://dev.epicgames.com/documentation/en-us/unreal-engine/using-material-parameter-collections-in-unreal-engine). Keep river current independent. Test that reversing wind changes the spray plume without reversing the river.

| Event | Visible and physical response | Listening check |
| --- | --- | --- |
| Gust over the bank | Anchor trunks and roots. Delay branch bending, flutter individual leaves, bend grass tips, release a few leaves and let them settle on the road or drift downstream. Keep foliage clear of collision geometry. | Rustle should rise locally with the gust and recede inside the cockpit. |
| Wheel enters and leaves water | Sample depth and wheel speed relative to flow at the contact patch. Apply drag and grip changes once in the vehicle simulation. Send spray, ripple and wet-track events at the contact point. Suppress spray at rest. | Match the entry slap, sustained spray and exit tail to each axle. Avoid duplicate splash sounds on prolonged contact. |
| Object falls into the pool | Compare a sinking object with a floating test body using [buoyancy pontoons](https://dev.epicgames.com/documentation/unreal-engine/water-buoyancy-component-in-unreal-engine). Log immersion and downstream speed. Verify the bridge deck stays dry above the river. | Place the splash at impact. Crossfade the river ambience as the listener submerges and restore normal sound on exit. |

Use the simulation timestamp, event ID, source, location, depth, surface normal, relative velocity and impulse to drive [Niagara Data Channels](https://dev.epicgames.com/documentation/unreal-engine/niagara-data-channels-overview) and [MetaSounds](https://dev.epicgames.com/documentation/unreal-engine/7-16-metasounds). Replay the recorded events without generating a second set of contacts. Check pause, seek, mute, focus loss and radio intelligibility against the [sound review](Sound-and-interface.md).

## Camera and introductions

Use [Cine Camera Actors and Sequencer](https://dev.epicgames.com/documentation/en-us/unreal-engine/cinematic-cameras-in-unreal-engine) with a consistent filmback. The following shots are starting points for a skippable nine-second circuit arrival.

| Time | Shot |
| --- | --- |
| 0–3 s | A low 24 mm move above the current reveals submerged stones, ripples and the bridge through foliage. |
| 3–6 s | A 50 mm trackside pan follows the car through reflected trees, mist and dappled light. Keep focus on the car as a near branch crosses the frame. |
| 6–9 s | A 35 mm rear follow settles into the selected driving camera. Blend exposure, field of view and audio listener position before releasing control. |

For the opening film, test a short river insert between original racing shots. Keep it separate from circuit arrival so skipping either leaves no stale audio, letterboxing or input lock. Test skip during every shot and restore menu focus on cancellation.

During driving, keep the cockpit horizon readable, use damped chase movement with speed-sensitive look-ahead and prevent the camera entering terrain or bridge pillars. Compare cockpit, chase and trackside TV over the same bump. Test the reduced-motion option with shake and speed zoom off. Keep focus deep enough to read the next braking marker.

## Local sources and acceptance evidence

Three [Poly Haven CC0 assets](https://polyhaven.com/license) are staged locally for inspection. The ignored intake manifest records source URLs, authors, byte sizes, provider MD5 and local SHA-256. All 20 files passed these checks, totalling 131,479,489 bytes. The glTF references and buffer bounds were checked. Source triangle counts below come from indexed triangle primitives before Unreal import.

| Source | Use and limits |
| --- | --- |
| [River Small Rocks](https://polyhaven.com/a/river_small_rocks) · Rob Tuytel and Rico Cilliers | Three 2K maps for the bed. Align the aggregate scale with the submerged depth markers. |
| [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) · Kless Gyzen | Six meshes, 63,127 triangles total. Place near the waterline and check damp edges and contact shadows. |
| [Tree Small 02](https://polyhaven.com/a/tree_small_02) · Rico Cilliers | One source mesh, 2,062,487 triangles, with a separate leaf opacity mask. Inspect close-up, author wind weights and compare reduced geometry before mass placement. |

Capture matched dry and wet approaches, contact, recovery and the underwater transition. Include a short clip for wind and ripples. Label editor and packaged results separately with build, commit, OS, GPU, actual resolution, render scale, settings and seed. Attach redacted flow, depth, wheel-force and audio timing traces. Keep physical listening and controller reports in the active manual checklist.

On Windows DX12 and Mac Metal, compare identical runs of at most 60 seconds each. Toggle water detail, fog, foliage and particles one at a time. Record CPU and GPU frame times, p95/p99, memory, draw calls and stalls alongside [matched views](Rendering-review.md). Report unsupported features and the fallback image for each device.

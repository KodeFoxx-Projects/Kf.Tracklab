# TrackLab 0.8 · Unreal development plan

[Port tracker](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/324) · [Vehicle review](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/325) · [Manual player tests](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330) · [Published 0.7 baseline](Release-0.7.md)

[Whole gameplay and visual review · #356](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/356) applies to every player-facing change. Run the affected part of the [whole-session review](Unreal-Feature-Matrix.md#whole-session-review) in both directions. Keep the complete session open until the links work together.

**Unreal Engine 5.9 is the sole shipping player target for Windows x64 and macOS.** It will run the simulation, graphics, sound, replay and in-game designer. Blender supplies original models. Godot is optional for historical comparisons. Its builds cannot qualify an Unreal milestone.

[Visual quality guide (PDF)](AAA_Racing_Game_Visual_Quality_and_Implementation_Guide.pdf) · [Feature and evidence matrix](Unreal-Feature-Matrix.md)

Build 131 remains the stable 0.7 release. [Windows Preview 1](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.8-preview.1) is an early Unreal build. The separate 79f4400 candidate completed four unattended packaged laps with the GT and Fun Cup on dry Indy and wet GP. Hands-on reviews and full performance qualification remain open. [Build the native Unreal project and inspect a tyre](Unreal-Desktop.md).

The [wheel and tyre plan](Unreal-Tyre-Wear.md) builds on the [vehicle and crash trials](Unreal-Physics.md). Use [one shared world per venue](Unreal-Venues.md) and layer [weather, water and vegetation](Unreal-Living-World.md) over the selected route. Review [assets](Unreal-Assets.md), [Fab entitlements](Unreal-Fab.md) and [sound and interface candidates](Unreal-Audio-and-UI.md) before adoption. Keep the acquisition budget at €0.

## What a successful lap looks like

Start in the garage with a Fun Cup 1.8. Change its paint and check the edges of the glass, seals and wheel arches under moving reflections. Drive down Paddock Hill Bend at Brands Hatch Indy. The front suspension should compress under braking, the steering should lighten as grip runs out and the sound should tell you when the tyres start sliding. Run again in rain. Follow a rival through spray, touch the kerb, finish and watch the same event from the TV camera. Change that corner in the designer and repeat in Unreal.

Use this lap to decide whether to scale up production. Preserve the existing editable circuit approximation. Validate tyre forces separately on the Ford Lommel test pad before tuning the car to one corner.

## Art direction for every asset

Review the [23 garage models and their individual damage points](Unreal-Vehicle-Review.md) alongside the [crush and component failure trials](Unreal-Crash-Zones.md). Reuse the contact and material rules. Fit the actual parts and load paths for each vehicle.

**Aim for a polished 2025–2026 racing game, using Forza Horizon as seen in 2025 as the fidelity reference for every asset.** Reject visibly faceted curves, placeholder surfaces and distracting detail changes at gameplay distances. Build original TrackLab designs with documented rights to each source. Review in motion at the actual driving resolution. A cinematic render alone cannot pass the review.

For every visual change, attach captioned screenshots to the issue. For crashes, compare the approach, impact, separation and recovery. Use the [archived Antwerp GT gallery](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/335#issuecomment-8250193575) as a starting point. Compare a shallow scrape with an offset strike and a second hit. Verify that deformation, detached parts, altered handling and sound follow the contact. Include impulse, yaw, energy and frame timings with the images.

| Review | What to inspect |
| --- | --- |
| All 23 vehicle models | Panel curvature, gaps, layered paint and decals, glass thickness, tyre deformation, brakes, underbody, driver fit, cockpit controls, mirrors and damage. |
| All 40 layouts at 21 venues | Scale, banking, road texture at grazing angles, surface transitions, rubber, kerbs, drainage, verges, fences, signage, pits, crowds, tree lines and skyline. |
| People and equipment | Driver hands, faces, fabric, headsets, spectators, tool contact, jack movement and crane clearance. Watch approach, action and recovery. |
| Lighting and movement | Low sun, night and rain. Check reflected detail, shadow contact, wetness, wheel spray, grit, smoke and sparks against physics events. Look for shimmer, ghosting and visible changes in detail. |
| Presentation | Legible HUD, menus and instruments, consistent camera exposure, broadcast cuts and the opening film. Label rendered footage separately from gameplay. |

Keep a row per asset or named variant in the relevant issue with its stable ID, source, rights, owner, revision, full and reduced detail, review views and open defects. A shared material approval does not clear every model that uses it. Compare the same camera, weather, time, route and settings in garage, cockpit, chase and TV views. Record actual resolution, render scale, CPU and GPU timings, memory, draw calls and streaming hitches. Use the [rendering review](Rendering-review.md) and [graphics terminology](https://promptingatlas.com/fields/graphics) for consistent descriptions.

## Production sequence

1. **Get both editors building.** [Set up C++](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/326) on Windows x64 first and macOS alongside it. Establish [clean native builds](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/340) immediately. Keep engine installs, machine paths, caches and temporary assets local. Confirm Mac architectures with an actual build before promising compatibility. Exclude Linux, mobile and web targets.
2. **Prove the authoring loop.** [Interchange](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/327) brings Blender geometry into Unreal. Test GLB plus a versioned manifest carrying stable IDs, units, axes, wheel pivots, banking, grip and gates. Reimport twice without losing Unreal materials. Keep Unreal content outside Godot scanning. Ship an independent Unreal player with its own [track designer and data exchange](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/337).
3. **Prove the drive.** Integrate [one packaged lap](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/328) with [vehicle dynamics](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/329), [desktop controls](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/338) and [sound](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/333). Compare fixed inputs at different render rates. Measure braking distance, yaw, slip, load, suspension travel, consistency and cost. Choose the solver from these results. Tune engine load, gearbox, surface, wind, reverb, impacts and radio against the same events. Follow the [sound review](Sound-and-interface.md) and separate mix measurements from listening.
4. **Expand from the reviewed lap.** Cover [vehicles](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/325), [venues](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/331), [lighting and weather](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/332), [people and service equipment](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/334), [damage and recovery](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/335), [AI and coaching](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/336) and [replays and cameras](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/339). Record actual coverage before accepting each batch.
5. **Qualify both desktops.** Run matched benchmarks of at most one minute per run. Compare cold and warm runs, median, p95 and p99 frame times and memory at each detail tier. Set budgets from the first measurements. Prove real hardware, controls, listening and display behaviour in [manual QA](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330). The six outstanding Godot checks stay in [the earlier checklist](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195) and the Mac GPU comparison stays in [its engineering issue](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/313).

## Unreal Engine 5.9 setup

| When | Components and purpose |
| --- | --- |
| First build | Use Enhanced Input for devices and Interchange for import. Prototype Chaos Vehicles against a custom tyre model. Use MetaSounds for adaptive audio and Niagara for weather and effects. Verify plugin names and availability on both desktops. |
| As needed | Evaluate Common UI for navigation, Control Rig for animation, PCG for scenery and Movie Render Queue for presentation. Compare [Chaos Modular Vehicles](https://dev.epicgames.com/documentation/unreal-engine/chaos-modular-vehicles-overview) if breakable assemblies need it. Keep the physics comparison controlled. |
| Local tooling | Epic’s [Unreal MCP](https://dev.epicgames.com/documentation/unreal-engine/unreal-mcp-in-unreal-editor) is experimental and bundled. Use only a trusted local editor session, verify the project and limit tool access. No external bridge, player dependency or CI requirement. |
| Launcher options | Engine source helps debugging. Templates and editor symbols are useful but optional. Defer MetaHuman data until a character trial needs it. Windows Arm64, mobile, TV, visionOS, WebAssembly and Linux modules are unnecessary for this scope. |

Compare Windows DX12 and Mac Metal separately. Treat Nanite, Lumen and shadow options as measurements to make per GPU. Keep conventional geometry detail levels, lighting and shadows available where advanced paths are unsuitable. Check [Epic’s Mac requirements](https://dev.epicgames.com/documentation/en-us/unreal-engine/macos-development-requirements-for-unreal-engine) before choosing Xcode or relying on beta rendering support.

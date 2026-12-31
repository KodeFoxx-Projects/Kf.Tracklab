# Visual assets for the Unreal player

[Vehicle review](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/325) · [Venues](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/331) · [Lighting and weather](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/332) · [Crash evidence](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/335#issuecomment-8250193575)

## Approved GT target

Use the **second image**, the original deep indigo GT photographed from a low front three-quarter angle in a pit garage, as the visual target for [#349](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/349). It is an AI concept. Build an original continuous 3D shell around the wheel centres and suspension travel. Trace the low nose through the two pronounced front arches into broad rear shoulders. Preserve the thin ice-blue centre stripe, dark clearcoat, recessed lamp optics, honeycomb intakes, splitter with carbon weave, side ducts and high wing. Glass must reveal the seat, harness slots and crossed cage. Reflections should travel smoothly across panels. Inspect tyre contact, rotor and caliper clearance at steering lock.

Match the camera, floor contact and long overhead reflections before scoring the silhouette. Follow with side, rear, cockpit, chase and TV checks, then a moving highlight test in Unreal. Score body, wheels, materials, glass/interior and lighting separately. Treat 8/10 as provisional and require at least 9.5/10 for the finished game. The original TrackLab wheel is a separate study. A complete GT body has yet to pass.

## Reproduce the GT and barrier studies

The [GT assembly](../tools/blender/gt_study.py) is an original offline reference. The [clean GLB](../tools/blender/preview/TrackLabGTStudy.glb) has 285 nodes, 249 mesh definitions, 45 materials and 1,291,518 triangles including instances. It measures 4.839 × 2.177 × 1.222 m including mirrors. The axles sit at X ±1.38 m, with wheel centres Y ±0.84 m and Z 0.340 m. The exporter removed 1,213 zero-area faces and 139 tiny slivers including repeats. Recheck the calipers and rear cooling exit after import. A comparison found 33 changed corner normals across 34.41 mm². The mesh has no UVs, baked livery, damage rig, lower detail tiers or performance approval.

Use Blender 5.3 from the repository root. Create the local `.tools` directory and place the 2K Zwartkops Pit HDRI under `.tools/asset-intake/` and Asphalt 01 JPEG maps in `.tools/polyhaven-review/`. Use the source names `zwartkops_pit_2k.hdr`, `asphalt_01_diff_2k.jpg`, `asphalt_01_arm_2k.jpg` and `asphalt_01_nor_dx_2k.jpg`. Source links and credits are below. The shader uses the green roughness channel and inverts the DirectX normal's green channel for Blender. The background command loads a fresh scene. Omit `--export` to leave the checked-in model unchanged.

```sh
blender -b --factory-startup --disable-autoexec --python-exit-code 1 -P tools/blender/gt_study.py -- --review --detail --final --export
blender -b --factory-startup -P tools/blender/gt_study.py -- --livery 18 --scuff --detail
blender -b --factory-startup -P tools/blender/gt_study.py -- --impact 0 --detail --final
blender -b --factory-startup -P tools/blender/gt_study.py -- --impact .15 --detail --final
blender -b --factory-startup -P tools/blender/gt_study.py -- --impact .30 --separated --screen laminated --detail
blender -b --factory-startup -P tools/blender/gt_study.py -- --impact .30 --separated --flight-ms 135 --screen laminated
blender -b --factory-startup -P tools/blender/gt_study.py -- --barrier
```

The 226 paint choices comprise 216 race designs and 10 GT patterns. The selector and original sponsor decals run in Blender. Inspect the printed name, bonnet, door and windscreen strip when changing index. Check each new [vehicle map](Unreal-Vehicle-Review.md) for duplicate or missing parts before testing an impact.

The first strike darkens the near lamp, chips its lens and chips paint above the buckled grille. The severe pose removes 23 optical pieces, shows the radiator and harness, deforms the tyre and folds the mirror. The added screen strike is optional. Compare laminated cracks against polycarbonate scuffs. The six loose bumper pieces share one pivot. Airborne samples use prescribed velocities, rotation and gravity. The resting position is staged separately. Contact, handling, break timing and bounces require [Unreal trials](Unreal-Crash-Zones.md).

The separate 3 m barrier includes five four-tyre stacks, a scuffed bolted belt and a galvanized rail. Test strikes at a seam, post, tyre and end cap before assigning collision and energy absorption. Use the same venue world to inspect a dry pass, standing water and a wet recovery. Match debris and tyre pickup to asphalt, grass or gravel at each contact.

## What is available

| Collection | Verified scope | Next review |
| --- | --- | --- |
| [Local CC0 inventory](../tools/unreal/asset-intake.json) | 55 records. The 54 active files total 234,263,058 bytes across 40 Poly Haven files, 13 audio files and one Kenney input archive. The rejected Spectral GT RS reference remains listed for provenance. | Run the [offline verifier](../tools/unreal/README.md) before comparing sources or importing them. See [preview credits](Unreal-Preview-Credits.md) for what the driving scene actually uses. |
| [Fab library](Unreal-Fab.md) | 32 saved entries, zero packages installed. | Check each entitlement, package version, licence and platform support before installation. |
| [AustralWaves field recordings](https://yorgenmusic.itch.io/australwaves-cc0-field-recordings) · yörgen | Separate 66,253,972-byte CC0 starter ZIP from itch.io. Its ten recording entries and credits are outside the 54-file inventory. | The archive remains unextracted. Review the included credits and audition the recordings before use. |

These are acquisition records. Unreal acceptance requires import, rendering or audio checks and evidence from the player.

## First material trials

The two Poly Haven surfaces below account for six of the local files. Each set has 2K JPEG maps for diffuse colour, DirectX normals and packed ambient occlusion, roughness and metallic channels (`diff`, `nor_dx`, `arm`).

| Material and credit | Intended use | What to check in Unreal |
| --- | --- | --- |
| [Asphalt 01](https://polyhaven.com/a/asphalt_01) · Charlotte Baglioni and Dario Barresi | Worn track edges and pit lane | Start with the 2.1 m scan scale. Check aggregate at grazing angles, pattern repetition down the straight and roughness under rain. |
| [Grass Ground](https://polyhaven.com/a/grass_ground) · [Charlotte Baglioni](https://api.polyhaven.com/info/grass_ground) | Worn soil under the verge | Blend exposed roots into grass clumps. Add actual blades and flowers at the camera edge. Check depth and shadow continuity as detail changes. |

Use sRGB for diffuse colour, normal-map compression for `nor_dx` and linear sampling for `arm`. Inspect the red, green and blue masks individually. Keep grip, kerb height and drainage in the track data so a material change cannot alter braking.

The local [Leafy Grass](https://polyhaven.com/a/leafy_grass) and [Muddy Tracks](https://polyhaven.com/a/muddy_tracks) sets and [Grass Medium 01](https://polyhaven.com/a/grass_medium_01) mesh support verge trials. See the [river crossing test](Unreal-Living-World.md) for the riverbed, mossy rocks and tree. The glTF models include OpenGL normals. Verify channel orientation at import.

## GT wheel and visible tyre wear

The [wheel script](../tools/blender/gt_wheel.py) builds an original 680 mm slick on a split-spoke rim. The [wheel GLB](../tools/blender/preview/TrackLabGTWheel.glb) has 145,908 triangles in eight meshes. Rotate the tyre, rim, lock and rotor together under `Spin`. Keep the caliper under `BrakeFixed`. Blender uses +X forward, +Y outboard and +Z up. After glTF conversion the axle is −Z and up is +Y.

From the repository root, use Blender 5.3 with the Zwartkops Pit HDRI available from the local inventory. The first command regenerates the wheel GLB and inspection still. Each review command writes only PNGs. The final command exports only the studio pickup overlay and needs no HDRI.

```sh
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_wheel.py -- --render
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_wheel.py -- --wear-review
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_wheel.py -- --pickup-review
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_wheel.py -- --pickup-export
```

The 1280 × 800 Blender Cycles stills use 32 samples and a 57 mm lens. The five matched tyre views show new, scrubbed and worn rubber, then grass and dirt on the scrubbed base. The illustrative radial losses are 0, 0.85 and 2.7 mm. Inspect disappearing mould lines, shallower indicator holes, shoulder graining, rubber pickup and a single flat spot. The renders add surface microtexture, mud smears and wear geometry beyond the wheel GLB.

The [studio overlay](../tools/blender/preview/TrackLabPickup.glb) shares the undeformed wheel’s origin and axes. Attach it to the rotating assembly. Toggle `GrassPickup1` through `GrassPickup8` and `DirtPickup1` through `DirtPickup8` independently to study gradual shedding. The eight groups per type distribute 1,434 complete blades and 3,573 clods across the tyre. The overlay alone has 298,914 triangles and 64 material primitives. Budget a cheaper representation for gameplay. The stills and overlay show art direction. [Runtime wear](Unreal-Tyre-Wear.md), grip changes, self-cleaning, replay and frame cost need separate Unreal tests.

## Vehicles, trackside objects and light

| Candidate | Trial and limits |
| --- | --- |
| [Spectral GT RS](https://github.com/JaronKBragg7337/spectral-gt-rs/blob/34499c501908818a2b08e589a7aecf963343cee7/REALTIME.md) · JaronKBragg7337 · [CC0](https://github.com/JaronKBragg7337/spectral-gt-rs/blob/34499c501908818a2b08e589a7aecf963343cee7/LICENSE) | **Rejected.** Image 1 shows this Blender import with apparently detached panels, opaque glass and simplified wheels. Exclude it from production, reference design and the Unreal project. Retain the hash only for the historical intake record. |
| [Gravel Stones](https://polyhaven.com/a/gravel_stones) · Amal Kumar and [Asphalt 019](https://ambientcg.com/view?id=Asphalt019) · ambientCG | Compare run-off gravel and damaged service roads. Match ejected particles to the surface size and colour. |
| [Old Tyre](https://polyhaven.com/a/old_tyre) and [Covered Car](https://polyhaven.com/a/covered_car) · MP | Test tyre walls and a static garage prop. Inspect markings and scale. Give barriers separate collision and restraint behaviour. |
| [Zwartkops Pit](https://polyhaven.com/a/zwartkops_pit) and [Zwartkops Curve Afternoon](https://polyhaven.com/a/zwartkops_curve_afternoon) · Dimitrios Savva and Jarod Guest | Compare sheltered and open-sky reflections on the same paint sample. Use these as lighting references and preserve each venue’s own skyline. |
| [Kenney Car Kit](https://kenney-assets.itch.io/car-kit) and [Quaternius Cars](https://quaternius.com/packs/cars.html) · CC0 | Test interchange, orientation and scale only. Use detailed original cars for the driving and damage reviews. |

## Fab shortlist

[Epic’s free programme](https://www.unrealengine.com/fabfreecontent) rotates every two weeks. On 31 December 2026 the [limited-time page](https://www.fab.com/limited-time-free) advertised offers ending **12 January at 9:59 AM ET**. Check the [library record](Unreal-Fab.md) for the saved items. The suggestions below describe possible uses.

- [Forest Strip](https://www.fab.com/listings/473b11b3-12c7-463e-8627-c37c8b4a68aa) by EzBiomes could populate spline-based tree lines. Test reproducibility, sightlines and wind cost on both desktops.
- [Sandstorm FX](https://www.fab.com/listings/707760fe-c844-477b-8463-bab6230d9bd8) by VFX4GAME could supply Niagara dust elements. Drive emission from actual tyre slip and surface contact. Measure visibility and overdraw in traffic.
- Skip [ithappy’s low-poly animals](https://www.fab.com/listings/1be6641a-a71c-45eb-af56-98679efd50e3) because the visual style conflicts with the trackside art direction.

The [free catalogue](https://www.fab.com/search?is_free=1) also listed these candidates at review time. Engine compatibility and performance remain unverified.

| Publisher | Candidates and use |
| --- | --- |
| Quixel Megascans | Compare [Asphalt](https://www.fab.com/listings/eb97ec51-1041-46a4-831d-78178efd2651) with the Poly Haven trial. Use [Asphalt Patch](https://www.fab.com/listings/c741e8f8-e0d9-4d7f-99d7-0306155223fb) for local repair decals. |
| Quixel Megascans | Test [Lawn Grass](https://www.fab.com/listings/f111aa4c-3388-4564-bb7d-c434323c00bf) and [Wild Grass](https://www.fab.com/listings/04d7fa86-3c2f-48be-a305-cd4df4144497) ground textures under foliage. Check wind and detail transitions across [European Black Alder](https://www.fab.com/listings/9de7ce19-5813-42d2-a5f0-5e6447006f72) variants. |
| HDRI Hub | Use [HDR 040 Field](https://www.fab.com/listings/00475587-cb16-4bec-900e-82b35dd8e17c) for a sunny 8K daylight comparison. |
| GridForge Materials | Try [16-bit landscape brushes and masks](https://www.fab.com/listings/05630fb4-c0a5-4a21-914c-0fec1a2580d3) on distant terrain outside authored road and collision geometry. |

## Source and review rules

Record each chosen asset’s URL, author, revision or hash, licence, redistribution rights, edits and in-game location. [Poly Haven](https://polyhaven.com/license) and [ambientCG](https://docs.ambientcg.com/license/) allow redistribution of their CC0 asset files. Poly Haven treats gallery renders and API use separately. [CC0](https://creativecommons.org/publicdomain/zero/1.0/) leaves trademarks and personal rights intact. For [Fab Standard](https://www.fab.com/eula) assets, keep source files in authorised private storage and publish only references and import settings here. Check each listing’s AI restrictions before using assisted workflows.

[VibeAssets](https://vibeassets.io/) documents a [search API](https://vibeassets.io/agent.md). Verify each contributor’s provenance and rights before using community uploads. Use the [itch.io filter](https://itch.io/game-assets/ai-code/free/tag-vibe-coding) for discovery and check each creator’s listing and licence before selecting a pack.

## Four visual checks from the supplied gallery

1. **Red coupé in mist.** Watch trees move across curved glass and layered paint without unstable reflections or fog halos.
2. **Canal cottages.** Check weathering, roof and masonry detail, water reflections and tree cover at low sun.
3. **Sunlit courtyard.** Inspect potted trees, flowers, fabric folds and dappled contact shadows under moving foliage.
4. **Purple carbon car.** Preserve clearcoat over weave and dense foreground grass and wildflowers without shimmer or abrupt changes in detail.

Use original TrackLab scenes. Post matched garage, cockpit, chase and TV screenshots at full and reduced detail. Include approach, impact and recovery for damage. Label editor and packaged captures with commit, build, platform, resolution and settings. Compare motion, CPU and GPU frame times, memory and draw calls on Windows and Mac before adoption.

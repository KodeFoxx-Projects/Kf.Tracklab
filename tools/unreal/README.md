# TrackLab Unreal asset preparation

## Source inventory

[The CC0 inventory](asset-intake.json) records the source, creator and SHA-256 digest for 55 files. One vehicle is rejected. The remaining 54 active files total 234,263,058 bytes. The local review copies are authoring inputs. A prepared game reads its cooked content independently of these files and Blender.

Run from the repository root with Python 3.10 or newer. Use `python3` on macOS and `python` on Windows.

```sh
python3 -B tools/unreal/asset-intake.py
python3 -B tools/unreal/asset-intake.py --fetch
```

Both commands skip the rejected Spectral GT RS. The first command verifies existing files offline. The second retrieves only missing files from the listed HTTPS sources. It rejects redirects, limits each response to the expected size plus one byte (128 MiB maximum file size), and checks length and SHA-256 before creating a file. It leaves mismatches untouched and returns a nonzero exit code for incomplete verification. If a publisher changes a file, review the new source and licence before updating the inventory.

- `.tools/asset-intake/` contains the environment, water, vehicle, sound and ambience candidates. Kenney Input Prompts stays zipped. Its publisher issues a temporary link at download time.
- `.tools/polyhaven-review/` holds the diffuse, DirectX normal and packed ARM maps for [Asphalt 01](https://polyhaven.com/a/asphalt_01) and [Grass Ground](https://polyhaven.com/a/grass_ground). Both directories are ignored by Git.
- The [CC0 dedication](https://creativecommons.org/publicdomain/zero/1.0/) covers the selected assets. Review branding and incidental content separately. The Ogg and MP3 files are compressed audition copies. Check the original masters before production use.

Keep the source and credit trail in the [asset audit](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/346). The intake tool leaves conversion to the following authoring steps.

## Generate a preview

Build the TrackLabEditor target for the engine associated with [TrackLab.uproject](../../Unreal/TrackLab.uproject). Set `UE_ROOT` to the installation containing `Engine` and `BLENDER_BIN` to the Blender executable. Close any preview that holds the assets being regenerated. Run preparation separately from editor builds and cooks. The importer starts one editor commandlet per assembly and uses port 8194 for its optional local MCP listener. Neither the Blender bridge nor Unreal MCP is required.

Use the full checkout. The exporter reads [the GT wheel](../blender/preview/TrackLabGTWheel.glb), the [two Cup body cages](../blender/CupCars/README.md), the truck and Mirage profiles and the bundled [Barlow Condensed](../../Assets/Barlow-LICENSE.txt) lettering. Blender 5.3.1 on Windows was used for the development exports. Each export runs in a separate background process with factory settings and auto-execution disabled. The [Blender guide](../blender/README.md) covers authoring prerequisites.

Run one of these commands from the repository root. Preparation also starts the selected preview in a disposable profile.

```powershell
python -B tools/unreal/drive.py --prepare --car GT --capture
python -B tools/unreal/drive.py --all-cars --layout Indy --car FunCup --rain --capture
```

The range uses seven verified CC0 files. A circuit adds 23 dependencies for vegetation and rocks. `--prepare` builds the GT and the selected car, adding scenery when a layout is requested. `--all-cars` builds the entire fleet and scenery. Both fetch missing scene dependencies and regenerate the materials and level. Use `--layout GP` for the longer circuit. Omit both preparation flags to reuse generated content. The launcher prints the profile and capture paths. A `--trace` run checks simulation without rendering.

Check for `RACE_READY` for each requested assembly, a zero exit code and nine frames for `--capture`. Review the printed profile's `Effects.log`, `Prepare.log` and `Drive.log` locally if a generation or preview step fails. Each mesh import uses a separate profile with its own `Import.log`. A `--trace` run cannot validate materials. Verify tyre contact, reflections, rain and tree coverage in the rendered capture.

## Regenerate a changed model

For a single authoring iteration, export the relevant ID using [race_export.py](../blender/race_export.py) and import it into Unreal. The example uses a Blender executable on PATH.

```sh
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/race_export.py -- GT
python3 -B tools/unreal/import_racer.py GT
```

- Vehicle sources use metres with +X forward, −Y left and +Z up. The exporter compensates for Interchange handedness. Each part uses its mount as the local origin. Wheel and stationary brake pivots coincide. Damaged parts retain the same pivot as their intact counterpart. The three body studies correspond to intact, 15 cm and 30 cm crush. Detached lamp geometry includes chipped optics. Formula attachment slots use the actual metal or composite structure.
- [Brands](../blender/race_export.py) verifies the Poly Haven source bytes before repacking. Tree geometry uses a reduced bark mesh and 3,830 two-sided foliage cards from the original atlas. The resulting 11,810 triangles replace the 2,062,487-triangle source for both desktop renderers. Grass and leaves use the source coverage maps. [Pits](../blender/race_pits.py) creates original open and closed garage bays at 8 m intervals, plus wall and timing modules at 4 m intervals. Local −Y faces the circuit.
- The Brands import uses offscreen rendering to compile the generated `Canopy` material. Verify `RACE_CANOPY` and an alpha coverage threshold of 0.41 before comparing crowns from the workshop and chase cameras. The material varies the leaf tint per tree. Local movement follows the dry gust frequencies and fades between 42 and 95 m. The wetness multiplier currently applies only to the driving effects.
- [Wildlife](../blender/race_wildlife.py) creates eleven meshes. The perched jackdaw swaps its folded wings and feet for two articulated wings on takeoff. The beaver has separate limbs, head and tail. Keep both at unit scale. The [jackdaw](https://www.wildlifetrusts.org/wildlife-explorer/birds/crows-and-shrikes/jackdaw) measures 33.9 cm from bill to tail with a 70 cm wingspan. The [Eurasian beaver](https://www.wildlifetrusts.org/wildlife-explorer/mammals/beaver) measures 76.9 cm from nose to rump with a 32.7 cm tail from pivot to tip. These include outer feathers and fur. Inspect ground contact, wing clearance and movement from driver and trackside cameras.
- [Crew](../blender/race_crew.py) produces fifteen articulated body parts and two independent tools. Keep the gun pivot on the wheel socket and the cloth pivot on its contact face. Use the generated joint positions in centimetres when checking the neutral stance.
- The GLBs and geometry manifests live under `.tools/racers/`. [import_racer.py](import_racer.py) writes `Unreal/Content/Inspection/Racers/<ID>/StaticMeshes` and a headerless `pivots.csv` with part name and XYZ in centimetres. It validates the complete set of meshes, material slots and bounds before publishing the pivots. A failed import keeps the previous generated directory available for recovery.
- [effect_materials.py](effect_materials.py) builds Rain, Spark, Mist, Chip and Tread in `/Game/Inspection/Effects`. [driving_range.py](driving_range.py) builds the scene and surface materials. Both run in isolated editor commandlets with `-RenderOffScreen -AllowCommandletRendering` to compile the shader graphs. Regenerate through the preview command whenever those sources change.

## Credits and distribution

The circuit lighting uses [Zwartkops Curve Afternoon](https://polyhaven.com/a/zwartkops_curve_afternoon) by Dimitrios Savva and Jarod Guest. [Tree Small 02](https://polyhaven.com/a/tree_small_02) is by Rico Cilliers, [Grass Medium 01](https://polyhaven.com/a/grass_medium_01) by Rob Tuytel and Rico Cilliers, and [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) by Kless Gyzen. All five surface and scenery groups plus the HDRI have individual CC0 records in the inventory. See [British circuits](../../docs/British-Circuits.md) for the separate OpenStreetMap and Environment Agency survey credits. The layout exporter preserves those notices in [BrandsHatch.inl](../../Unreal/Source/TrackLab/BrandsHatch.inl).

Keep generated editor assets and logs local. Uncooked packages can contain absolute source paths. Distribute only the verified cooked player with its credits. The Windows [packaging helper](package_preview.ps1) checks the expected input types under `Inspection/Racers`. Use `-WhatIf` to inspect its plan before cooking. For cross-PC reviews share the authoring sources and approved, privacy-checked captures. An offline Blender comparison establishes geometry and alignment only.

Before sharing a build outside the team, compare the cooked manifest with the [preview credits](../../docs/Unreal-Preview-Credits.md).

1. Include the credits, [MIT notice](../../LICENSE) and matching `brands-hatch.json` in the archive. Make the [map attribution](https://osmfoundation.org/wiki/Licence/Attribution_Guidelines#Computer_games_and_simulations) easy to find in the game and keep the [ODbL data offer](https://opendatacommons.org/licenses/odbl/1-0/) accessible. [Rebuild the public circuit data](../../docs/Unreal-Brands.md#rebuild-the-public-data) with the repository .NET SDK and compare the regenerated include before using the data.
2. Check the current year, product name and [Epic notices](https://www.unrealengine.com/eula/unreal) against the release. Match the archive's actual third-party libraries and Slate fonts to their notices in `Engine/Source/ThirdParty/Licenses`. For the installed engine the Slate font notices are `ROBOTO_License.txt`, `AndroidOpenSourceProject_License.txt` and `Noto_License.txt`. Check the platform-specific dependencies separately. The Barlow lettering is geometry. Include its licence if bundling the font file itself.
3. Review rights for the circuit, vehicle names, body designs and marks before public distribution. The [Cup bodywork notes](../blender/CupCars/README.md) identify the visual references. Check the actual release payload for additional assets or notices whenever the player changes.

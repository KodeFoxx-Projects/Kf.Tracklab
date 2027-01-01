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

The range uses eight verified CC0 files. A circuit adds 23 dependencies for vegetation and rocks. `--prepare` builds the GT and the selected car, adding scenery when a layout is requested. `--all-cars` builds the entire fleet and scenery. Both fetch missing scene dependencies and regenerate the materials and level. Use `--layout GP` for the longer circuit. Omit both preparation flags to reuse generated content. The launcher prints the profile and capture paths. A `--trace` run checks simulation without rendering.

Check for `RACE_READY` for each requested assembly, a zero exit code and nine frames for `--capture`. Review the printed profile's `Effects.log`, `Prepare.log` and `Drive.log` locally if a generation or preview step fails. Each mesh import uses a separate profile with its own `Import.log`. A `--trace` run cannot validate materials. Verify tyre contact, reflections, rain and tree coverage in the rendered capture.

## Body damage and reference counts

[Race quarters](../blender/race_quarters.py) cuts the evaluated shell at the longitudinal and transverse centre planes. Each of the four sections retains the vehicle origin. The intact cut edges are reused across poses, including the split normals. Damage on the right is formed on the actual right panels. Each side keeps its lettering and driver position.

[Panel damage](../blender/race_tear.py) splits connected faces, retains a short hinge, models a broken edge and projects streaks of tyre rubber onto the damaged skin. The [GT study](../blender/gt_impact.py) also exposes a broken lamp mount, a damaged cooler, supports and wiring. The [FIA impact structure study](https://www.fia.com/sites/default/files/basicpage/file/FROM%20AUTO%233%20NEW%20F1%20SIDE%20IMPACT%20SYSTEM.pdf) informed the distinction between local fracture and progressive structural crush. [Endurance race photographs](https://adayatdaraces.wordpress.com/2012/07/03/blancpain-endurance-series-race-marks/) informed the tyre transfer. The meshes and marks are original. No reference photos are supplied with the game.

Each body position (FL, FR, RL, RR) has three states. For example, the left rear can use `BodyRL`, `HurtBodyRL` or `WreckBodyRL`. The two front corners also have separate lamps and bumper components. A right-only impact can substitute `HurtLipR` on the shared splitter. The rear lamp damage belongs to the affected quarter. Rear lights do not launch as independent pieces. The game selects these authored poses from simulated damage. The exact tear path, tyre marks and fibre lengths are fixed within a pose.

The Windows Blender 5.3.1 reference export for [#343](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/343) counted all stored poses, including detached pieces and the GT barrier. These counts describe the source GLBs before cooking. Only the active pieces are visible during a drive. Tessellation can vary slightly across builds.

| Export group | Assemblies | Meshes | Material slots | Triangles |
| --- | ---: | ---: | ---: | ---: |
| Vehicles with four independent corners | 23 | 938 | 6,587 | 10,801,866 |
| Brands vegetation and rocks | 1 | 24 | 26 | 99,667 |
| Pits | 1 | 4 | 37 | 23,752 |
| Wildlife | 1 | 11 | 52 | 56,736 |
| Crew | 1 | 17 | 59 | 51,320 |
| Total | 27 | 994 | 6,761 | 11,033,341 |

The [vehicle inventory](../../docs/Unreal-Vehicle-Review.md#vehicle-export-inventory) records rig pivots and geometry per garage ID. The 23 exports have 276 body sections. The two projection grids per section use 15 mm spacing. Import validates the header, sequence, dimensions and length of each generated `paint.skin` before replacing a working asset. Run `python -B tools/unreal/import_racer.py --verify-skins` before staging to find missing, malformed or misplaced profiles.

Run `python -B tools/unreal/drive.py --car GT --capture --camera front --rub --strike left --clean` for the dry 8 m/s side contact. Repeat with `right`. Expect one short transfer on the struck door and no parts released. For a structural comparison, remove `--rub` and use `--speed 17` then `--speed 43`. Check steering, the lamp pocket, panel and lip, plus the wheel and underbody at the higher speed. The default capture uses the fixed-step simulation. Measure frame rate separately.

## Regenerate a changed model

For a single authoring iteration, export the relevant ID using [race_export.py](../blender/race_export.py) and import it into Unreal. The example uses a Blender executable on PATH.

```sh
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/race_export.py -- --quarters GT
python3 -B tools/unreal/import_racer.py --quarters GT
```

Use `--quarters` on both commands for a vehicle. This writes and reads `.tools/racers-quarters/`. The standalone commands without the switch keep the earlier whole-body workflow under `.tools/racers/`. Both workflows import to the same Unreal asset paths, replacing the prior generated copy of the selected model. Keep `Brands`, `Pits`, `Wildlife` and `Crew` in the separate batch without the switch. The preview launcher makes that selection automatically.

For a matched development review of the GT bonnet and headlamp on the source assembly, use the same camera and light rig in three isolated jobs.

```sh
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_study.py -- --impact 0 --detail --final
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_study.py -- --impact 0.15 --detail --final
blender --background --factory-startup --disable-autoexec --python-exit-code 1 --python tools/blender/gt_study.py -- --impact 0.30 --separated --screen laminated --detail --final
```

The `GT-Corner` stills in `.tools/` show the Blender source rig before the quarter cuts. Compare both front corners, the rear shoulders and the centre seam again in Unreal. Check the barrier for its actual worn tread and post finishes. Its mesh uses the conventional static mesh renderer so its materials do not require Nanite permutations.

- Vehicle sources use metres with +X forward, −Y left and +Z up. The exporter compensates for Interchange handedness. Each part uses its mount as the local origin. Wheel and stationary brake pivots coincide. Damaged parts retain the same pivot as their intact counterpart. The three body studies correspond to intact, 15 cm and 30 cm crush. Detached lamp geometry includes chipped optics. Formula attachment slots use the actual metal or composite structure.
- [Brands](../blender/race_export.py) verifies the Poly Haven source bytes before repacking. Tree geometry uses a reduced bark mesh and 3,830 two-sided foliage cards from the original atlas. The resulting 11,810 triangles replace the 2,062,487-triangle source for both desktop renderers. Grass and leaves use the source coverage maps. [Pits](../blender/race_pits.py) creates original open and closed garage bays at 8 m intervals, plus wall and timing modules at 4 m intervals. Local −Y faces the circuit.
- The Brands import uses offscreen rendering to compile the generated `Canopy` material. Verify `RACE_CANOPY` and an alpha coverage threshold of 0.41 before comparing crowns from the workshop and chase cameras. The material varies the leaf tint per tree. Local movement follows the dry gust frequencies and fades between 42 and 95 m. The wetness multiplier currently applies only to the driving effects.
- [Wildlife](../blender/race_wildlife.py) creates eleven meshes. The perched jackdaw swaps its folded wings and feet for two articulated wings on takeoff. The beaver has separate limbs, head and tail. Keep both at unit scale. The [jackdaw](https://www.wildlifetrusts.org/wildlife-explorer/birds/crows-and-shrikes/jackdaw) measures 33.9 cm from bill to tail with a 70 cm wingspan. The [Eurasian beaver](https://www.wildlifetrusts.org/wildlife-explorer/mammals/beaver) measures 76.9 cm from nose to rump with a 32.7 cm tail from pivot to tip. These include outer feathers and fur. Inspect ground contact, wing clearance and movement from driver and trackside cameras.
- [Crew](../blender/race_crew.py) produces fifteen articulated body parts and two independent tools. Keep the gun pivot on the wheel socket and the cloth pivot on its contact face. Use the generated joint positions in centimetres when checking the neutral stance.
- [import_racer.py](import_racer.py) writes `Unreal/Content/Inspection/Racers/<ID>/StaticMeshes` and a headerless `pivots.csv` with part name and XYZ in centimetres. It validates the complete set of meshes, material slots and bounds before publishing the pivots. A failed import keeps the previous generated directory available for recovery.
- [CarGraphics.cpp](../../Unreal/Source/TrackLab/CarGraphics.cpp) projects the same 512 × 512 number texture onto the primary side panels and any extra numbered surfaces. Check both sides in clean, damaged and wrecked poses. After a panel breaks away its decal keeps the old texture. A new inscription on the car must leave the loose panel unchanged. For a workshop round trip compare the shape of the glyphs as well as overall brightness, since auto-exposure can change on return.
- [effect_materials.py](effect_materials.py) builds Rain, Spark, Mist, Chip, Tread, Skid, Transfer, Livery and RacePlate in `/Game/Inspection/Effects`. [driving_range.py](driving_range.py) builds the scene and surface materials. Both run in isolated editor commandlets with `-RenderOffScreen -AllowCommandletRendering` to compile the shader graphs. Regenerate through the preview command whenever those sources change.

## Credits and distribution

The circuit lighting uses [Zwartkops Curve Afternoon](https://polyhaven.com/a/zwartkops_curve_afternoon) by Dimitrios Savva and Jarod Guest for clear weather and [Farmland Overcast](https://polyhaven.com/a/farmland_overcast) by Grzegorz Wronkowski for rain. [Tree Small 02](https://polyhaven.com/a/tree_small_02) is by Rico Cilliers, [Grass Medium 01](https://polyhaven.com/a/grass_medium_01) by Rob Tuytel and Rico Cilliers, and [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) by Kless Gyzen. All five surface and scenery groups plus both HDRIs have individual CC0 records in the inventory. See [British circuits](../../docs/British-Circuits.md) for the separate OpenStreetMap and Environment Agency survey credits. The layout exporter preserves those notices in [BrandsHatch.inl](../../Unreal/Source/TrackLab/BrandsHatch.inl).

### Recovery radio

`drive.py --prepare`, `drive.py --all-cars` and the Windows packaging helper generate the radio bank. For a direct editor build or cook, run `python3 -B tools/unreal/prepare_radio.py` from the repository root on macOS, or use `python` on Windows. The script uses the two versioned EngineerPit and EngineerImpact WAV files and their JSON indexes. It verifies the three selected clips and writes 213,280 bytes to `Unreal/Content/Inspection/Radio/Recovery.pcm`. Keep that generated file local.

The Game target stages the bank as UFS. A missing or wrong-size file leaves captions and the driving mix available in the editor. The Windows preview bundler rejects a cook whose UFS manifest lacks the bank.

### Packaging

Keep generated editor assets and logs local. Uncooked packages can contain absolute source paths. Distribute only the verified cooked player with its credits. The Windows [packaging helper](package_preview.ps1) checks the expected input types under `Inspection/Racers`. Use `-WhatIf` to inspect its plan before cooking. For cross-PC reviews share the authoring sources and approved, privacy-checked captures. An offline Blender comparison establishes geometry and alignment only.

After cooking, set `$archive` to the fresh UAT `Archive/Windows` folder, `$revision` to the full commit hash used for packaging and `$env:UE_ROOT` to the matching engine installation. From the project root, run the [ZIP helper](bundle_preview.py) with Python 3.11 or newer.

The Game target disables the editor toolsets and MCP. Keep the Editor target separate. Check the Shipping receipt, the UFS manifest and the Pak listing for authoring plugins before distribution. The ZIP helper reads the staged descriptors from the matching engine installation and rejects development bridges and `NoRedist` entries. The outer ZIP filenames alone cannot establish what is inside a Pak.

```powershell
python -B tools/unreal/bundle_preview.py --archive $archive --project-root . --engine-root $env:UE_ROOT --revision $revision --output ".tools/TrackLab-$revision.zip"
```

The helper validates the Shipping file list and public circuit export, omits the two staging manifests, includes the notices and reads back the ZIP before reporting its SHA-256. It rejects an existing destination. No upload occurs. Test a fresh extraction separately. Native binaries can include SDK installation paths. Review those and compare the cooked manifest with the [preview credits](../../docs/Unreal-Preview-Credits.md) before sharing outside the team.

1. Include the credits, [MIT notice](../../LICENSE) and matching `brands-hatch.json` in the archive. Make the [map attribution](https://osmfoundation.org/wiki/Licence/Attribution_Guidelines#Computer_games_and_simulations) easy to find in the game and keep the [ODbL data offer](https://opendatacommons.org/licenses/odbl/1-0/) accessible. [Rebuild the public circuit data](../../docs/Unreal-Brands.md#rebuild-the-public-data) with the repository .NET SDK and compare the regenerated include before using the data.
2. Check the current year, product name and [Epic notices](https://www.unrealengine.com/eula/unreal) against the release. Match the archive's actual third-party libraries and Slate fonts to their notices in `Engine/Source/ThirdParty/Licenses`. For the installed engine the Slate font notices are `ROBOTO_License.txt`, `AndroidOpenSourceProject_License.txt` and `Noto_License.txt`. Check the platform-specific dependencies separately. The Barlow lettering is geometry. Include its licence if bundling the font file itself.
3. Review rights for the circuit, vehicle names, body designs and marks before public distribution. The [Cup bodywork notes](../blender/CupCars/README.md) identify the visual references. Check the actual release payload for additional assets or notices whenever the player changes.

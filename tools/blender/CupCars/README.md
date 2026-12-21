# TrackLab Cup bodywork

The two Blender scenes contain editable, metre-scale control cages for the painted lower body, wheel housings and roof. The hatch has a high rear shoulder, short bonnet and extended cabin. The coupé has a longer bonnet, flared arches and a low roof ending ahead of a short boot. Each scene uses one level of Catmull–Clark subdivision and a decimation modifier. Both modifiers are evaluated on GLB export.

Run from the repository root with Blender 5.3 on your PATH.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/CupCars/body.py
```

This rebuilds both compressed Blender sources and both GLBs. Make lasting profile changes in [body.py](body.py) first. Reimport the GLBs in Godot after editing them. Blender +Y becomes Godot −Z, the forward direction. Each file has one triangle surface, smooth normals, identity transforms and no textures. The script checks the exported primitive count and an 8,000-triangle ceiling for each exterior.

| Asset | Wheelbase | GLB triangles | Nose to tail |
|---|---:|---:|---:|
| [Clio Cup](../../../Assets/CupCars/ClioCup.glb) | 2.579 m | 6,200 | 4.050 m |
| [M2 CS Racing](../../../Assets/CupCars/M2CS.glb) | 2.693 m | 6,552 | 4.461 m |

[The runtime car builder](../../../Scenery/CupCars.cs) reads each imported mesh once and caches the indexed vertex and normal buffers. It expands the triangles into the regular car chassis. The shader can project livery colours over the smooth surface and the crash system can fold the body. Glass, roll cages, seating, doors’ hardware, detachable wings, lamps, mirrors, grille details, wheels, brake discs and number plates stay in the game code. The built-in profile supplies a fallback if a mesh is unavailable. Windows players need only the exported game.

## References

The models were authored for TrackLab using dimensions and visual references. The game contains no source photographs or third-party car meshes.

- [Clio Cup Series 2025 guidelines, page 3](https://www.cliocup.fr/IMG/pdf/clio_cup_series_2025_guidelines_v2_copie.pdf#page=3) and [Renault Clio competition gallery](https://www.caradisiac.com/renault-clio-5-voici-les-variantes-cup-rally-et-rx-177118.htm). The supplied trackside photograph also informed the swept tail lamps, spoiler, driver-side exhaust and fluorescent rear number.
- [BMW M Motorsport technical data and gallery](https://www.bmw-m.com/en/fastlane/motorsport/race-cars/bmw-m2-cs-racing.html) and [BMW M2 CS Racing track photography](https://www.bmwblog.com/2020/09/28/photo-gallery-bmw-m2-cs-racing/). Check the separated headlamp rings, rear wing supports and quad exhaust outlets when changing the body.
- Manufacturer names and the Renault diamond and BMW roundel refer to their respective owners. These fan-made models imply no official relationship or clearance.

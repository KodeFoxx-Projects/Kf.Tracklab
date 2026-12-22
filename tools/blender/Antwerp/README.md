# Rijnkaai crane

An original harbour crane inspired by [the preserved Antwerp port cranes](https://nnieuws.be/artikel/bescherming-van-twee-historische-havenkranen). The jib points towards negative X. One Blender metre maps to one world metre. Riveted steel shapes, a glazed cab, ladder, hook, wheeled base and a raised lattice jib share a vertex-colour material.

From the repository root, use Blender 5.3 with an empty background scene.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Antwerp/crane.py
```

This replaces the generated Rijnkaai.blend and Assets/Antwerp/Rijnkaai.glb. Make source changes in crane.py. Reimport in Godot .NET and retain the GLB import metadata. The script checks mesh validity, one material primitive, vertex colours and a 4,000 triangle budget. The first export contains 1,640 triangles. Six instances share the mesh. Lighter scenery uses a simple batched crane instead. The game runs without the authoring tools.

## Scheldt river vessels

The passenger ship, waterbus, two barges and tug use one original Blender hull. A reference vessel measures 100 × 16 metres. Eighteen sections, concentrated near the curved bow and transom, form the rising gunwale, flared stem, ivory cove, waterline and timber deck. The bow points along Blender +Y, converted to Godot −Z on export.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Antwerp/scheldt.py
```

This rewrites Scheldt.blend and Assets/Antwerp/Scheldt.glb. Keep the GLB and its Godot import metadata together. Edit the stations and colours in scheldt.py and regenerate. The single surface uses 356 triangles and no textures. The U coordinate stores each original quad corner divided by 1024. The V coordinate stores one of five colour indices divided by eight. Preserve these coordinates when re-exporting.

Scenery/Scheldt.cs reconstructs the 178 quads once, scales them to each river vessel and applies its individual paint. They join the existing static city batch. Low detail uses a six-section silhouette with 17 quads and skips the GLB load. The same reduced hull covers a missing or incompatible asset. To compare, open Antwerp GP and view the long moored passenger vessel south of the pier from over the water. In a camera probe, aim from (-465, 40, 520) at (-313, 8, 586) with a 34° vertical field of view.

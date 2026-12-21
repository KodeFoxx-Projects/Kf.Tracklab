# Rijnkaai crane

An original harbour crane inspired by [the preserved Antwerp port cranes](https://nnieuws.be/artikel/bescherming-van-twee-historische-havenkranen). The jib points towards negative X. One Blender metre maps to one world metre. Riveted steel shapes, a glazed cab, ladder, hook, wheeled base and a raised lattice jib share a vertex-colour material.

From the repository root, use Blender 5.3 with an empty background scene.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Antwerp/crane.py
```

This replaces the generated Rijnkaai.blend and Assets/Antwerp/Rijnkaai.glb. Make source changes in crane.py. Reimport in Godot .NET and retain the GLB import metadata. The script checks mesh validity, one material primitive, vertex colours and a 4,000 triangle budget. The first export contains 1,640 triangles. Six instances share the mesh. Lighter scenery uses a simple batched crane instead. The game runs without the authoring tools.

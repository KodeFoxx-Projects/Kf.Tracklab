# Comet apron jet

Comet is an original, fictional twinjet parked at the Heathrow venue. It has a low wing with swept tips, two recessed fans, an offset sunset tail stripe and paired landing gear. The cabin, fan blades, door frames and paint are geometry in a single mesh. There are no texture dependencies.

To regenerate both `Comet.blend` and `Assets/Heathrow/Comet.glb`, run this from the repository root with Blender 5.3 on your PATH.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Heathrow/comet.py
```

The script replaces both generated files. Edit the script to keep changes across rebuilds. In Godot the nose points along −Z, the starboard wing points along +X and the tyres sit at ground level. The mesh spans 58.5 m, measures 64.5 m nose to tail and reaches 18.75 m high. Leave the apron slots and boarding bridges aligned when changing these dimensions.

The export checks for one primitive, vertex colours, no image references and fewer than 4,000 triangles. Open Heathrow in Godot after rebuilding to check the doors against the bridges. The game loads the GLB directly. Blender and the authoring files stay outside the Windows package.

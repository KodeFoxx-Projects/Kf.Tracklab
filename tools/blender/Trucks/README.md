# Truck body kits

These are original fictional cab shapes for TrackLab. Rebuild all three Blender files and their single-surface GLBs with Blender 5.3.1 from the repository root.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Trucks/cabs.py
```

Open the Godot .NET project to refresh the import settings. File names, front wheel clearance and roof number positions match [Touring.cs](../../../Scenery/Touring.cs) and [TruckModels.cs](../../../Scenery/TruckModels.cs). Blender +Y becomes local −Z on export. Each component uses a subdivision modifier and a simplified export mesh. The player version needs only the imported assets.

| Model | Curved surfaces | GLB triangles |
|---|---|---:|
| Kessel T8 | Cab roof and bumper | 766 |
| Ironvale RT | Roof, bonnet and both front wheel brows | 1,594 |
| Boreal HX | Nose, roof and rear fairing | 1,002 |

The rest of the vehicle stays in the runtime kit, including all of the original glass, supports, grilles, wheel trim, light panels, stacks and sponsor mounts. The [vehicle review](../../../docs/Vehicle-review.md) records the look and geometry cost in the game.

# Grandstand modules

Run Blender in the background from the repository root. On Windows with the local Blender 5.3 install, use

```powershell
& 'F:\Program Files\Blender Foundation\Blender 5.3\blender.exe' --background --factory-startup --python-exit-code 1 --python tools/blender/Grandstand/terrace.py
```

On macOS use the same arguments with the local Blender executable. Open the project in Godot to refresh import metadata. Keep the local `.blend` and generated caches outside the player. The game reads only `Assets/Grandstand/Terrace.glb` through the Godot import.

Models use metres. Each module has its own origin, faces Blender −Y and becomes a Godot +Z facing module. The script exports all modules in one file with a single vertex-colour surface per module. The modules share the origin for instancing. Isolate a mesh in Blender for inspection.

| Mesh | Placement |
|---|---|
| Terrace | Two 9.4 m bays, eight 1.6 m rows. First tread at 1 m and each rise 0.86 m. |
| Canopy | Rear posts and sloping fascia aligned to the terrace base. |
| Bench | Four seats on a 3 m frame. The closest chair back sits behind the spectator's hips. |
| Stair | Four substeps with handrail for one tier transition between bays. |
| Group0, Group1, Group2 | Four spectators each. Standing figures occupy the back row. |

The pit grandstands retain their circuit roof profiles and the larger Raidillon terrace has a dedicated base. The smaller freestanding terraces use the Blender base and optional roof. A seeded draw per group controls the four attendance presets. Moving a camera across the detail boundary reuses the same occupied group and switches between a full cluster and a four-person cutout. The active tier count and stair openings stay fixed.

`--smoke --stand-probe` exercises levels, camera transitions and crowd gain using disposable data. Add `--stand-profile` for repeated wide and long-lens pans. Run both Compatibility and Forward+ for a renderer comparison.

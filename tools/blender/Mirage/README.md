# Mirage LM

Original wheel pod mesh for TrackLab’s fictional GT prototype. From the repository root, run `blender --background --factory-startup --python-exit-code 1 --python tools/blender/Mirage/pods.py` with Blender 5.3.1. Open the project in Godot .NET to refresh [the import settings](../../../Assets/Mirage/MirageLM.glb.import).

The script regenerates the editable control cage and modifiers in `MirageLM.blend`, then exports a single surface with normals to [MirageLM.glb](../../../Assets/Mirage/MirageLM.glb). The local axes are in metres, with Blender +Y pointing towards the front. Keep the 380 mm wheel openings aligned with `Arch` in `Scenery/Touring.cs`. The lamps, inner wheel liners, trim and sponsors are separate game geometry. Check all three viewing distances in the [vehicle review](../../../docs/Vehicle-review.md) after changing the profile.

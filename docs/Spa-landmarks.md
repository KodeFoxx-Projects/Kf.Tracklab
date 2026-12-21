# Spa-Francorchamps · Endurance and Raidillon

| Descending from La Source | Climbing through Raidillon |
|---|---|
| ![Endurance Tower, red steel, glazed hospitality floors and garages](media/spa-endurance.png) | ![Raidillon seating and the hospitality level below its cantilevered roof](media/spa-raidillon.png) |

These are in-engine views of the 0.4 scenery. Look to the right on the descent from La Source for the Endurance Tower and garages. The second landmark comes into view on the left as the car climbs through Eau Rouge. The camera can use the tower as a flyover subject when its site is clear. The driving line, elevation profile, timing and working pit boxes stay on the original layout.

## What informed the design

- The circuit's [Endurance Tower photographs](https://www.spa-francorchamps.be/en/directory/rooms/215_tour-endurance) show a six-sided structure on the descent, with red columns and stacked panoramic windows. The Blender model uses that silhouette, projecting floor bands, inset panels in Belgian colours and aerials. The adjacent garage fronts and upper windows take their cue from the [Endurance mezzanines](https://www.spa-francorchamps.be/en/directory/rooms/214_mezzanines-endurance).
- The [Belgian GP seating guide](https://www.spagrandprix.com/en/gold-3-eau-rouge) locates the covered stand overlooking Raidillon. [FEBE's construction photographs](https://febeawards.be/febeawards22/fea22-palmares/) show the precast tiers and strong horizontal lines. In TrackLab the stand follows the hillside, with hospitality glazing beneath the steps and an overhanging canopy supported from the rear.
- Dimensions, seating and the six garage bays are artistic approximations for the editable circuit. All geometry and paint are original. No reference images, sponsor graphics or outside models are bundled.

## Runtime and authoring

[SpaLandmarks.cs](../Scenery/SpaLandmarks.cs) checks road and pit clearance and honours player-placed props. An edited road that moves too far from a site leaves that landmark out. The woodland mask clears space around the active footprints. Leaving Spa hides the imported tower.

The [Blender export](../Assets/Spa/Endurance.glb) uses one mesh with 3,132 triangles, a single vertex-colour material and no image textures. Its 22.26 m roof and aerials reach 26.63 m overall. The stand and garages share the existing track mesh. Fast editor previews, lighter scenery and a missing GLB fall back to a batched hexagonal tower. Lighter scenery also reduces seating rows and omits the detailed canopy beams and crowd cutouts.

To edit the tower, change [endurance.py](../tools/blender/Spa/endurance.py). From the repository root, run the following command using Blender 5.3. It replaces the generated [Blender scene](../tools/blender/Spa/Endurance.blend) and GLB, checks mesh validity, then verifies one primitive, vertex colours, no external images and fewer than 4,000 triangles.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/Spa/endurance.py
```

Reimport the GLB with Godot .NET and retain the import metadata. The Windows game needs only the imported mesh. Blender stays on the authoring machine.

## Verification

An isolated Godot 4.8 Compatibility check ran on Apple M5 at 1,280 × 800. The two views above used the detailed geometry. Both sites passed the road and prop clearance checks. The reduced view showed the fallback tower and the stand without the crowd. Switching to Zolder cleared both sites and hid the imported mesh.

For [Windows review](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/170), load Spa at Native and again with **Lighter scenery** enabled before loading. Look for tree intersections, visible step foundations, a clear board on the climb, and movement of the Belgian flags above the garages. Confirm the wet approach remains legible from chase and TV. Then open Zolder and check that Spa's tower is gone.

# Designer scenery on Windows · TrackLab 0.5

The [Objects controls](Designer-scenery.md) let scenery overlap. The renderer clips the portion inside the road, pit lane and service apron. A grandstand or aircraft centred across the road can therefore look cut in two. Moving the road away exposes the original object again. Dimensions and angle stay in the circuit file.

![Overhead road and river crossings, wet pit straight, an elevated layout and a sloping bank meeting the water](media/05-designer-crossings.jpg)

The top row shows full detail on dry asphalt and reduced detail on wet asphalt. The bottom row shows the elevated layout from the preview camera and the bank at ground level. This deliberately crowded fixture includes a 98 × 38 m stand rotated 25°, a tree, an aircraft, an 18 × 112 m pond, a 139 × 69 m lake and a variable-width river crossing both straights twice.

## What the renderer does

[DecorationField](../Scenery/DecorationField.cs) allocates 64 m tiles around the placed shapes. One channel keeps the driving deck clear. The other blends connected water and banks on the existing ground triangles. This keeps water attached on slopes and avoids overlapping surfaces at a river mouth. The water follows the grade. It does not simulate depth, flooding or buoyancy. Full detail can mirror nearby static scenery at one water level. Lighter scenery uses the sky.

## Isolated Windows checks

- `dotnet run -c Release --project Tests/GeometryTests.csproj` checks deck coverage, river continuity, fitted dimensions, preview bounds, recovery after a road edit and 24,001 metre samples along a 2 m wide, 24 km stream.
- `dotnet run -c Release --project Tests/Storage/StorageTests.csproj` checks legacy defaults, two rivers, independent copies, undo and redo, session and named saves, portable exchange without a reference map and 16 rejected inputs.
- A disposable source fixture on Windows x64, Godot 4.8 .NET, OpenGL and an RTX 4080 captured 12 views at 1200 × 720. All five objects survived all four rebuilds. The mirror was active in all six full-detail views and disabled in all six reduced-detail views. Twelve switches between the fixture and six built-in layouts cleared and restored the objects.

| Detail and surface | Debug rebuild | GPU time for three views |
|---|---:|---:|
| Full, dry | 13.87 ms | 0.26–0.55 ms |
| Full, wet | 15.99 ms | 0.50–0.62 ms |
| Reduced, dry | 13.52 ms | 0.31–0.35 ms |
| Reduced, wet | 11.84 ms | 0.24–0.32 ms |

These are individual viewport readings after twelve frames per static camera. They exclude player input, racing and packaged build performance. Hardware controls and macOS need separate verification.

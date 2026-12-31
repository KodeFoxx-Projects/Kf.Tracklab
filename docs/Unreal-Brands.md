# Brands Hatch in Unreal

The Indy and GP layouts use [one circuit actor](../Unreal/Source/TrackLab/TrackLabCircuit.cpp). The [selected route](../Unreal/Source/TrackLab/RaceRoute.cpp) determines timing, guidance and the road sampled under each tyre. Both routes run in the same east, south and up coordinate frame. Positions and distances are in metres until converted to centimetres for Unreal. Distance zero is the timing line. Positive offset is to the driver's right.

## Rebuild the public data

The editable inputs are [BrandsHatch.cs](../Core/BrandsHatch.cs) and [Geometry.cs](../Core/Geometry.cs). The [exporter](../tools/unreal/export_brands.cs) calls the same geometry builder as the authoring project. It rotates the samples to start on the timing line, checks for increasing distance, and writes the Indy loop plus the distinct GP section to [BrandsHatch.inl](../Unreal/Source/TrackLab/BrandsHatch.inl). No Godot runtime, network map service or player files are required.

From the repository root, create a local `.tools` directory if absent. Use the .NET 11 SDK. For a verification pass write a separate include.

```sh
dotnet run --project tools/unreal/export_brands.csproj --artifacts-path .tools/brands-build -- .tools/brands-hatch.json .tools/check-brands.inl
python -B -c "from pathlib import Path as P; assert P('.tools/check-brands.inl').read_bytes() == P('Unreal/Source/TrackLab/BrandsHatch.inl').read_bytes()"
```

For intentional source changes, review the numerical differences, then repeat with `Unreal/Source/TrackLab/BrandsHatch.inl` as the last argument. Keep the working JSON, temporary outputs and any raw references outside the commit. The JSON includes complete closed loops, zero-based junction indices, station, XYZ, yaw and banking in radians, grade as rise over run, width and kerb flags. The repeated end sample closes the timing line.

| Route | Samples | Length | Last common sample before the detour | First common sample after the detour |
|---|---:|---:|---:|---:|
| Indy | 1,001 | 1,943.627 m | 617 at 1,203.322 m | 796 at 1,548.219 m |
| GP | 1,999 | 3,915.990 m | 617 at 1,203.322 m | 1,794 at 3,520.582 m |

These are source junctions. At each fork, some samples still overlap physically. The mesh clips the GP strip against the Indy edge. The GP contact model follows the Indy plane until the centrelines are 13 m apart, then blends to its own profile over the next 26 m of lateral separation. This reconciles the independently fitted elevations. The shared grass grid follows road elevations near the pavement and tapers into procedural hills. The 12 m road, 35 mm kerb crown, approximate right-side pit apron and painted grid are gameplay geometry. The source supplies no measured banking here. Beyond the active route, current wheel queries can classify the unused branch as grass.

## Verify the drive

After the [desktop build](Unreal-Desktop.md) and local car and range preparation, run [drive.py](../tools/unreal/drive.py) in its disposable profile. Use `python3` on macOS.

```sh
python -B tools/unreal/drive.py --car FunCup --layout Indy --laps 2 --trace
python -B tools/unreal/drive.py --car FunCup --layout GP --laps 2 --trace
python -B tools/unreal/drive.py --car FunCup --layout GP --camera chase --capture
```

1. Check for two ordered `TrackLabLap` records in each trace and the correct route length. The guided driver starts 12 m before the line. The first crossing starts the clock. Each lap requires three successive quarter-distance gates before the next forward crossing. Try reversing across the line and cutting between branches in an interactive run.
2. Inspect the approach, fork and return with matched camera, date, time and weather. Look for grass through asphalt, duplicated paint, visible elevation steps, tyre clearance, misplaced trees and opposing shadows. Repeat on Windows DX12 and macOS Metal. Record resolution, settings and build. A headless trace provides no rendering or controller evidence.
3. Check tyre state at station 322 m, offset −6.2 m in the GT. The left tyres mount the kerb and the right tyres stay on asphalt. At the timing line compare grass at −8.5 m and the paved pit apron at +8.5 m.

**Windows portable MSVC measurements.** Regenerating the same source produced byte-identical include and JSON files. A temporary geometry probe sampled both centrelines and offsets ±1.355 m every 0.5 m. All 35,160 positions intersected road triangles. The maximum absolute mesh-to-route height error fell from 44.53 cm at a GP junction to 1.88 cm after reconciling elevations and subdividing the road. None of the 21,792 road triangle centres lay below the terrain. The probe checked the numerical vertex arrays outside Unreal.

Calling `ApplySurface`, `Guide` and `Advance` at 120 Hz with a 22 m/s target produced 32 completed timed laps across eight [chassis](Unreal-Driving.md), two routes and two consecutive laps. Maximum absolute offset was 0.680 m. Interpolated Fun Cup times were 96.965 and 96.434 s on Indy, 191.406 and 190.853 s on GP. Use these as repeatability baselines. Player timing is sampled separately and can differ with the input update rate.

## Source credits

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright). Derived coordinates are available under the [Open Database Licence 1.0](https://opendatacommons.org/licenses/odbl/1-0/). The [venue fit](British-Circuits.md) documents the origin, event timing sheets and errors.

The longitudinal height profile uses [Environment Agency 2022 composite terrain data](https://environment.data.gov.uk/dataset/13787b9a-26a4-4775-8523-806d13af58fc), tile TQ5560, relative to 114 m above Ordnance Datum Newlyn. © Environment Agency copyright and/or database right 2022. All rights reserved. Licensed under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/). Retain both source notices with derived route data.

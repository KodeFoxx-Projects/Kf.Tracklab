# TrackLab 0.4 · Windows art review

[Art checklist #171](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/171) tracks the visual review. Record Windows measurements and reviewed captures in [playtest #189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). The [Mac venue comparison](Venue-review-04.md) covers 116 matched views on 14 layouts. The remaining Windows measurements cover GPU timings, cold starts, repeated switches and replay.

## What ships

Paths in the table start in [Scenery](../Scenery) unless another folder is named. TrackLab builds the procedural assets from C# in metres. Rows marked GLB include imported models.

| Family | Source and construction | What to check on the move |
|---|---|---|
| Formula | `RaceCar.cs`, `Formula.cs`, `OpenWheelModels.cs` | Read the three noses and wing silhouettes through a pan. Watch cockpit and suspension clearance at steering lock. |
| GT and racing trucks | `Touring.cs`, `GtModels.cs`, `TruckModels.cs`, common paint in `RaceCar.cs` | Check roof and screen reflections, wheel arch gaps, livery boundaries and contact on banking. |
| Driver, helmet and cockpit | `DriverRig.cs`, `DriverHelmet.cs`, `DriverPanels.cs` | Compare both drivers in each class. Watch hands and head movement in a chicane and check helmet clearance. |
| Wheels, brakes and damage | `RaceCar.cs`, `BrakeDiscs.cs`, `Crush.cs`, `Wreckage.cs` | Compare light braking against a sustained stop. Inspect glow decay, wet tread and the detached wheel or rim in replay. |
| Recovery | `RecoveryRig.cs`, `Editor/Recovery.cs` | Five fleet colourways share the three-axle carrier. Check beacon glare, rigging, bed clearance and touchdown for all five classes. |
| Clio Cup and M2 CS | `CupCars.cs`, `Assets/CupCars` | Compare the upright hatchback and coupé rooflines from the same corner. Check wheel clearance at full steering lock, wet brake lights, bonnet decals and helmet visibility. |
| Officials, flags, signals and brake boards | `MarshalKit.cs`, `Marshals.cs`, `TracksideEquipment.cs`, `TrackEquipmentShapes.cs`, `BoardDebris.cs`, `Core/TrackEquipment.cs`, `Core/CircuitFlags.cs` | Check wave readability, yellow and double yellow, gantry badges on both faces and the foam after a board strike. |
| Road, barriers and ground cover | `CircuitWorld.cs`, `Facilities.cs`, `ClearanceMap.cs`, `TerrainHeightField.cs` | Inspect rail gaps, gravel colour, grass and cut lines, edge shimmer and kerb joints. Ground cover comes from the terrain shader. |
| Garages, spectators and main stands | `CircuitArchitecture.cs`, `Facilities.cs`, `PitTower.cs` | Compare open seating at Highbank, the sloped Zolder canopy, folded Spa bays and the arched Heathrow roof. Check clock digits from both directions and the main stand. |
| Trackside kit · GLB | `Assets/Trackside`, `Editor/Trackside.cs` | Repeated stands, flags, tents, offices, garages, radar, lights and banners share meshes. Check scale and repeated silhouettes as the TV camera pulls back. |
| Trees, sky and lighting | `Woodland.cs`, `Horizon.cs`, `TrackLighting.cs`, `IndirectLighting.cs` | Compare near and distant crowns, roadside shadows, light shafts and the skyline under low sun. Pan across a tile boundary at speed. |
| Water and rain | `TrackWater.cs`, `Editor/Weather.cs`, `Editor/LensRain.cs`, wet shading in `CircuitWorld.cs` | Check a dry line after rain, tyre spray, streaks and lens drops. Inspect glare on the braking markers. |
| Heathrow · GLB | [Comet](../Assets/Heathrow/Comet.glb), [import settings](../Assets/Heathrow/Comet.glb.import), [Blender source](../tools/blender/Heathrow/comet.py) | Check wheel contact, paint colours, the jet bridge and engine clearance on Club's infield straight. |
| Heathrow · procedural | `Airfield.cs`, `RegionalAircraft.cs`, `Core/Heathrow.cs` | Track the high-wing turboprops, service tugs and stairs, retired runway thresholds and tower across all three routes. |
| Spa · GLB | [Endurance Tower and Raidillon](Spa-landmarks.md), [Blender source](../tools/blender/Spa/endurance.py) | Check tower glazing, the view up the hill, the simplified tower and the transition away from Spa. |
| Circuit Zolder | [VIP hospitality, turbine skyline and bridges](Zolder-landmarks.md) | Check the race-control roofline, bridge clearances, prop suppression and rotor motion. |
| Fictional venues | [Site inventory and test positions](Fictional-landmarks.md) | Check each landmark from the road and the flight. Place an overlapping object and verify it takes priority. |
| Antwerp · GLB | [Rijnkaai crane](../tools/blender/Antwerp/README.md), `Scheldt.cs`, `AntwerpClock.cs` | Look for the six shared cranes, quayside balconies, boat reflections, cathedral clock and the low power silhouettes. |
| Water and shoreline | `WaterBodies.cs`, `WaterReflection.cs` | Rotate a pond and a lake. Compare rain, calm air, strong wind and the nearest reflection plane. |
| Animated cloth and crowds | `CircuitFabric.cs`, `MarshalKit.cs`, `Marshals.cs`, `CircuitWorld.cs` | Review local flags in a breeze. Switch all four crowd levels. Verify the nine temporary stands across the three Antwerp routes. |
| Antwerp | `AntwerpCity.cs`, `AntwerpLandmarks.cs`, `Core/Antwerp.cs` | Follow the quay under the cranes. Look for clipped boats, street barriers, landmarks and balcony or window shimmer. |
| Designer scenery | `CircuitProps.cs`, `PropPlacement.cs`, `Editor/PropEditor.cs` | Rotate every prop, move a road across it, undo, save, reopen and switch venues. Check the pit approach and adjacent custom placements. |

### Provenance and rebuilding

The twelve trackside GLBs come from Kenney Racing Kit under CC0. [Source, pinned revision and licence](../Assets/Trackside-LICENSE.txt) accompany them. Each file has Godot import metadata. The source GLBs contain 41 primitives totalling 2,286 triangles before instancing and import optimisation.

The two aircraft are original fictional designs. The [Comet rebuild guide](../tools/blender/Heathrow/README.md) includes the Blender command, dimensions and export checks. Reimport and review the GLB and its `.import` together whenever the script changes. The smaller twin turboprop is generated directly in Godot. Blender, authoring scripts, bridge tools and working scenes stay out of player installs.

The retired airport is a fictional arrangement. The terminal takes its long arch, perimeter supports and 21 bays from [RSHP’s Terminal 5 project](https://rshp.com/projects/transport/terminal-5-heathrow-airport/). The triangular mast and glazed cab follow [RSHP’s 87 m Heathrow tower](https://rshp.com/projects/transport/air-traffic-control-tower-heathrow/). Reference photographs included [the Heathrow apron](https://www.cemsys.com/case-studies/industries/aviation/heathrow-airport) and [Lewis Clarke’s tower photograph](https://www.geograph.org.uk/photo/4798950). No photograph, airline mark or external map is part of the scenery.

## Geometry and draw budgets

An isolated Godot 4.8 .NET Debug scene counted `MeshInstance3D` children with assigned meshes immediately after `RaceCar.Setup` with the same driver. Mesh resources were deduplicated by RID. The triangle figures sum `Mesh.GetFaces().Length / 3` over instances, including repeated wheels and any hidden parts. They describe the assembled model before camera culling or shadow passes.

| Class | Mesh nodes and surfaces, variants 1 / 2 / 3 | Unique meshes | Triangles |
|---|---|---|---|
| Formula | 26 / 27 / 27 | 21 / 22 / 22 | 16,558 / 18,354 / 15,746 |
| GT | 27 / 27 / 27 | 22 / 22 / 22 | 18,342 / 19,126 / 18,630 |
| Truck | 27 / 27 / 27 | 22 / 22 / 22 | 18,342 / 20,502 / 18,674 |

Use the largest current variant in each class as a comparison point for replacements. Explain increases with a matched frame and a Windows timing sample. Preserve separately animated wheels and detachable parts. Combine fixed trim before introducing new surfaces.

* Comet uses one vertex-coloured primitive, 5,748 vertices and 3,212 triangles, below its 4,000-triangle export limit. The regional plane uses one surface with 974 submitted triangles including buffer padding. Each type uses one MultiMesh. The stock airport has 13 jets and 9 turboprops, or 50,522 source triangles per complete pass before culling.
* The terminal, apron equipment and stand architecture share the circuit batch. Each populated seating block adds one cutout quad. The tower uses three instanced quads and one 60 × 39 RGB texture. Its data changes at whole seconds, resets and lap results. A simulated Heathrow GP lap of 107.01086 s displayed 1:47.010 for Last and Best. Reset cleared both fields.
* Tree crowns reuse the existing rings and draw groups. Distance and view direction govern transform uploads. Economy scenery shortens the perspective tile radius from 880 to 600 m, disables shafts and omits crowds, apron equipment and roof ribs on the next rebuild. Confirm distant cuts remain hidden in the haze at high speed.

### Rendered development checks

These are static frame counters from a Mac editor-hosted scene on Apple M5, OpenGL 4.1 Metal 91.7, Godot 4.8 Compatibility, 1280 × 800. The camera settled for six frames with a stationary GT variant 2, no HUD, detailed lighting, 4× MSAA and perspective shadows. The wet case used `WetSurface(0.6)` without rain particles. The frame counters include rendering passes and padded geometry. They do not measure Windows frame time.

| Matched Spa view | Visible trees | Draw calls | Submitted primitives |
|---|---:|---:|---:|
| Chase, dry, before and after the crown edit | 1,165 | 332 | 1,548,830 |
| TV, dry, before and after the crown edit | 2,841 | 334 | 1,725,760 |
| TV, wet, before and after the crown edit | 2,841 | 333 | 1,725,542 |
| TV, wet, expanded airport and pit assets loaded earlier, 82% scale, simple lighting, no MSAA or shadows | 2,841 | 90 | 801,954 |
| Same settings with economy scenery enabled | 1,722 | 90 | 680,670 |

To match the tree comparison, place the car on Spa road sample 225 facing the tangent. The chase camera sits 11 m behind and 2.7 m up with a 39° field of view, looking 6 m ahead and 0.95 m above the car. The TV camera sits 29 m ahead, 8 m right and 3 m up, looking at a point 1.1 m above the car with a 19° field of view. Keep the route-switch order fixed because the circuit reuses mesh capacity across rebuilds.

## Windows follow-up

1. Compare two clean preview builds on the same PC. Record the commit and About ID, Windows version, GPU, driver, renderer, output and internal resolution, MSAA, frame cap, VSync, shadow and economy settings. Use a disposable preview profile. Keep local maps, saved circuits and personal logs private.
2. Record the first visible frame and first TV cut after a fresh launch. Then repeat the same route twice warm. Collect `TV_START`, `TV_RENDER`, `TV_SAMPLE` and `TV_DONE`. Compare p95, p99, worst frame, count above 50 ms, CPU and GPU time and tree uploads. Mark an unavailable GPU timer as unknown.
3. Use the same camera at the same marker for each comparison. Test Spa in daylight and low sun, dry and wet. Compare chase, TV, editor and replay. Repeat on Heathrow Club, Antwerp GP and Highbank Oval in the app. Inspect actual rain as well as standing water.
4. Repeat with Performance and with economy scenery. If supported, run Forward+ separately. Use the Godot profiler in a matching development build for calls, primitives, visible objects, mesh counts and memory. Compare the same idle scene after ten switches. Check that aircraft, clock faces and old prop batches disappear and memory levels off.
5. Prioritise first-cut and switch spikes before raising geometry budgets. Profile the two aircraft batches and the largest joined circuit mesh. Investigate dividing a batch spatially only if extra calls cost less than the saved off-camera work.

From the extracted Windows build, run the commands below one at a time. Track index 4 is Spa in the current sample list. Confirm the name in `TV_START` before comparing results.

```powershell
.\TrackLab.exe --windowed --resolution 1920x1080 --log-file spa-dry.log -- --tv-test --track=4 --car=1 --quality=2 --msaa=4 --rain=0 --seconds=60
.\TrackLab.exe --windowed --resolution 1920x1080 --log-file spa-wet.log -- --tv-test --track=4 --car=1 --quality=2 --msaa=4 --rain=3 --seconds=60
.\TrackLab.exe --windowed --resolution 1280x800 --audio-driver Dummy --log-file memory.log -- --smoke --memory-probe
```

## Antwerp GP · Mac development comparison

Two 30-second runs used the built-in TV benchmark in isolated Godot 4.8 .NET Debug sessions on Apple M5, macOS 27.2.1, OpenGL 4.1 Metal 91.7 Compatibility. Both used a 1280 × 800 window, VSync, a 120 FPS cap, muted audio, dry Formula on medium tyres and the 80s TV filter. Both had five camera cuts and finished in the tracking shot at 184 km/h.

| Profile | Internal resolution | Frames | Mean FPS | Mean ms | p95 ms | p99 ms | Worst ms | Frames ≥50 ms |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Balanced | 1280 × 800, 2× MSAA | 3,575 | 119.2 | 8.392 | 12.065 | 12.931 | 78.471 | 2 |
| Low power | 1049 × 656, no MSAA | 3,588 | 119.6 | 8.362 | 12.072 | 12.510 | 76.904 | 1 |

The development harness selected the venue and profile before building the scene and calculated percentiles over the full run. A resized Low power run was discarded and repeated at fixed size. Both profiles approached the cap and had a hitch above 70 ms. GPU timing was unavailable and power consumption was unmeasured. Windows, dawn and wet-weather comparisons remain open.

Repeat on Windows with the new venue and profile switches. Run each command separately and keep the window size fixed.

```powershell
.\TrackLab.exe --windowed --resolution 1280x800 --audio-driver Dummy --log-file antwerp-balanced.log -- --tv-test --venue=antwerp --layout=0 --quality=1 --seconds=30 --car=0 --filter=1 --rain=0
.\TrackLab.exe --windowed --resolution 1280x800 --audio-driver Dummy --log-file antwerp-low-power.log -- --tv-test --venue=antwerp --layout=0 --low-power --seconds=30 --car=0 --filter=1 --rain=0
```

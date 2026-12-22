# Vehicle review · TrackLab 0.4

The [catalogue review](Windows-art-review.md) tracks the broader [art pass](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/171). This check covers the original nine cars on one Mac. The [Windows playtest](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/170) still needs moving cars, wet and low-sun laps, cold entry, repeat loads, memory and frame times on Windows hardware.

## Mirage LM

The old body cut across both banks of headlamps. Three faceted parts met above each front wheel. The [Blender replacement](../tools/blender/Mirage/README.md) runs continuously from nose to tail with rounded shoulders and a shallow scoop between the wheels. Both banks now show three uninterrupted lamps. The existing glass, driver, mirrors, wheels, carbon trim, detachable lighting, paint and sponsor mounts stay in the same positions.

![Left, the former stepped front wing with interrupted headlamps. Right, the same view with rounded pods and clear lamp strips.](media/04-vehicle-mirage.webp)

[BlenderSkin.cs](../Scenery/BlenderSkin.cs) loads the 39,996-byte GLB once and merges both pods into the painted chassis. The original C# geometry remains available if the asset cannot load. The [Clio Cup and M2 CS](../tools/blender/CupCars/README.md) use the same reader for their body shells. Player machines need only the imported game assets.

## Three viewing distances

Each row shows the three cars in garage order. The images use the showroom shader, one paint setup and one fixed camera at each distance. This isolates geometry from the circuit background, motion blur and weather.

![Garage view of the nine original cars, Formula above GT above trucks](media/04-vehicle-garage.webp)

[Rear chase distance](media/04-vehicle-chase.webp) · [Trackside broadcast distance](media/04-vehicle-broadcast.webp)

| Model | Inspection notes | Draws | Primitives |
|---|---|---:|---:|
| Vela F26 | Front wing, airbox and open wheels stay distinct at distance. Angular sidepod intake remains visible up close. | 26 | 16,714 |
| Montier 79 | Low windscreen, induction stacks and exposed exhausts distinguish the vintage body. Bonnet shoulders remain faceted. | 27 | 18,508 |
| Aster X1 | Canopy, long nose and swept rear wing keep separate profiles. | 27 | 15,916 |
| Aldera GT | Wheel gaps, thin pillars and separate rear wing are readable. The squared front corners warrant a later close review. | 27 | 18,496 |
| Volante RS | Flat bonnet and square grille suit the fastback. Louvres remain distinct in the rear view. | 27 | 19,282 |
| Mirage LM | Replaced the stepped pods. Wheel openings and wing end plates remain clear. | 27 | 18,798 → 19,914 |
| Kessel T8 | Rounded the cab roof and bumper. Upright glass, wheel cut-outs and spare stay distinct. | 27 | 18,496 → 19,158 |
| Ironvale RT | The rounded bonnet and paired front arches sit clear of the wheels. Stacks and tank remain separate. | 27 | 20,658 → 21,988 |
| Boreal HX | Smoothed the roof-to-tail transition and front bumper. The tall glass and air intake remain. | 27 | 18,840 → 19,690 |

## Measurement setup

Godot 4.8 .NET, Compatibility, Apple M5, OpenGL 4.1 Metal 91.7. Isolated 1080 × 675 viewport with a 31° vertical field of view. In car-local metres, camera positions were (−5.4, 2.1, −4), (1.3, 3.8, 9) and (23, 6, −9), aimed at (0, 0.55, 0). Truck positions were multiplied by 1.25, then raised 0.8 m and aimed at (0, 1.23, 0). All 27 views were captured before and after. The five unchanged models kept identical draw and primitive counts.

For the Mirage garage view, each scale ran old, new, new, old with VSync off. Each run warmed up for 20 frames and timed 120 intervals between Godot frame-post-draw signals. These are isolated wall-clock intervals in milliseconds. They include CPU scheduling and cannot predict full-race frame rates.

| Render scale | Original p50 / p95 | New p50 / p95 |
|---|---|---|
| 100%, 2× MSAA | 1.072 / 3.527 and 1.073 / 3.443 | 1.114 / 3.615 and 1.103 / 3.622 |
| 75%, no MSAA | 0.436 / 1.189 and 0.465 / 0.931 | 0.453 / 0.767 and 0.472 / 0.915 |

The 1,988-triangle mesh replaces 872 procedural primitives for a net increase of 1,116. The game submits the same 27 draws at all three distances. The imported pods share the chassis buffer, so reducing the render scale saves pixel work but leaves that geometry count unchanged.

## Cup cars and trucks

![Left, initial Blender shells. Right, revised Clio and M2 with curved screen pillars, swept headlamps and rounded grilles.](media/04-vehicle-cups.webp)

Both Cup models now use swept roof corners, bowed windshield pillars and curved rear quarter panels in Blender. Curved glass, mirrors, splitter lips and tapered headlamp and intake shapes follow the shell. The [truck kits](../tools/blender/Trucks/README.md) add rounded roofs and model-specific shapes. Each vehicle stays at 27 draws. The Clio comparison rose from 26,044 to 26,872 primitives and the BMW from 29,238 to 30,906.

The table reports both observed medians per revision using the same two-run protocol as above. Treat the variation as measurement noise until the Windows track test. The second native Boreal run reached a 5.76 ms p95, above both original runs (2.71 and 3.34 ms), so check the high-roof truck particularly on sustained laps.

| Model | Native original p50 (ms) | Native revised p50 (ms) | 75% original p50 (ms) | 75% revised p50 (ms) |
|---|---|---|---|---|
| Clio Cup | 1.21, 1.15 | 0.92, 1.19 | 0.97, 0.98 | 0.98, 0.98 |
| M2 CS | 1.20, 0.63 | 1.19, 0.61 | 0.58, 0.67 | 0.69, 0.65 |
| Kessel | 1.13, 1.10 | 1.13, 1.12 | 0.90, 0.91 | 0.92, 0.94 |
| Ironvale | 1.11, 1.10 | 1.14, 1.12 | 0.93, 0.55 | 0.95, 0.94 |
| Boreal | 0.71, 1.15 | 0.74, 0.99 | 0.94, 0.92 | 0.95, 0.94 |

## Collision and pickup review

![Four gameplay frames from each pickup. Each row moves from the stopped vehicle through lifting and driving away to a pit handoff.](media/04-vehicle-recovery.webp)

These are in-engine captures of a truck at Antwerp GP, the Clio at Heathrow GP and the M2 at Porto Mare, from top to bottom. In the first two columns, check the gap under the chassis against the tyre contact and ground shadow. The shadow stays on the apron or gravel as the load rises. The third column shows the load supported by the deck. The crane transfers it towards the service square clear of the garage in the last column. I saw no rail or wall clipping in these frames. The high camera only shows the lower edge of the body. Check the full underside, axle stubs and wheel contact from a low replay angle on Windows, especially on slopes.

The [recovery path test](../Tests/Racing/RecoveryPathChecks.cs) samples all four truck corners every 22 cm against rail and pit boundaries. It covers the 14 built-in layouts and five car classes, plus service and pit-lane pickups and both sides of tight Antwerp bends. Recheck with the following command.

```sh
dotnet run -c Release --project Tests/Racing/RacingTests.csproj -- --signals
```

## Repeating the vehicle stress case

[Issue #188](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/188) tracks a single native fault on the Godot NodePath finalizer thread during an isolated Mac test. Seven unchanged repeats passed. Both the [loose wheel](../Scenery/Wreckage.cs) and [recovery](../Editor/Recovery.cs) now scope their temporary `Contact` paths with `using`. Model swaps enumerate child nodes directly. Eight repeats of the original probe with the scoped wheel path also passed. The root cause remains open.

The [checked-in probe](../Editor/VehicleStress.cs) keeps all model changes, decals and lamps in one callback so deferred removals stay queued. It requests three variant indices for each of five classes and both drivers. The single-model Clio and M2 map every request to variant zero. Each setup exercises 157 marking selections, including invalid indices, checks child identities, detaches a wheel and verifies the shadow material and repair. The lamp sweep then tests all 11 models.

Run this after building and importing with the Godot 4.8 .NET editor. Use a fresh process for every repeat, check for `Vehicle stress PASS` and require exit status zero. The [Windows handoff](Windows-04-handoff.md) covers the packaged executable.

```sh
"$GODOT" --headless --audio-driver Dummy --path . -- --smoke --vehicle-stress-probe
```

On Apple M5, development build 53 passed eight fresh Debug processes and eight more with the ExportRelease game assembly loaded in the same isolated headless editor host. Every run reported 30 setups, 4,710 markings, 30 wheel repairs and 11 lamp sets. The sandbox reported a macOS certificate lookup error. The process exited cleanly each time.

### Checking shutdown across cold launches

From the repository root in PowerShell, set `$game` to the extracted `TrackLab.exe`. The first command runs eight vehicle sweeps and eight intro-control checks. The second runs only the vehicle sweep in a prebuilt, imported project using the Godot .NET console executable.

```powershell
python -B tools/check_teardown.py "$game" --repeat 8
python -B tools/check_teardown.py "$env:GODOT" --project . --repeat 8 --probe vehicle-stress
```

Each launch uses a fresh profile. The [checker](../tools/check_teardown.py) requires the expected workload, a clean shutdown record and exit code zero. It checks the console and engine log for errors even after PASS. Keep raw logs private. Record the published baseline, local export, Debug and optimised editor runs separately in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189).

Headless results cover [vehicle teardown](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/191) and [intro skips and audio controls](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/194). A passing series cannot rule out an intermittent crash. Intel Mac reproduction, controller feel, audio quality and graphics still require separate checks.

# TrackLab pit crew

Run these commands from the repository root with Blender 5.3, the project’s .NET SDK and Godot 4.8 .NET. The first command builds the four GLBs from procedural geometry and validates ground contact for each pose and suit. Blender runs in a separate factory session and leaves open scenes alone. Use a disposable Godot test profile.

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/blender/PitCrew/crew.py
godot --headless --path . --import
godot --headless --path . --script tools/blender/PitCrew/verify.gd
dotnet build Kf.TrackLab.csproj
godot --headless --path . --script tools/blender/PitCrew/verify_livery.gd
```

Append `-- --review Builds/PitCrew` to the Blender command for local Cycles renders of all seven poses and their props. Only the GLBs and Godot import metadata under `Assets/PitCrew` belong in the game.

## Rig and materials

Each crew file contains four adult builds on a shared 15-bone rig. The Sprint and Endurance women's cuts and the standard and Heavy men's cuts vary shoulder and waist profiles, suit panels, helmets, gloves and boots. Call `SetMember(id)` before `Setup` to fit one uniform. IDs 0–3 use wheel guns, 4–7 remove tyres, 8–11 fit replacements and 12–13 operate jacks. Their heights range from 1.63 to 1.89 m. The livery check verifies the 14 assignments, live repaints, material sharing, contrast, fixed finishes and spare stripes at both detail levels.

Godot uses +Y up, −Z forward and +X to the worker’s right. The origin is at ground level. Both rigs have the same bone names and order. The one-second static clips are `clear`, `retreat`, `carry`, `brace`, `lift`, `kneel` and `reach`. The source clips stay in place. The service clock drives the path in bay space. `MechanicSteps` plans alternating contacts along that path and solves the legs against a planted foot. The upper body follows the work before the hands solve onto the tool, wheel or panel. Capture repeated stops to compare the lead foot, stride, reach, glance and camera path. Pass `-- --crew-only` to rebuild the two uniforms without changing tools.

The grip centres are the origins of `HandL` and `HandR`. The right knee rests at (0.157, 0.099, −0.081) in both kneeling poses. WheelGun points along −Z, with the origin at the socket face. In `reach` put the socket at (0, 0.36, −0.90). Jack has its origin at the saddle and its handle extends along +Z. In `brace` place it at (0, 0.125, −1.68). The verification script checks the grips within 2 mm. Spare has its axle along X, a radius of 0.335 m, and a width of 0.286 m including the tyre stripe. The preview places its centre at (0, 0.79, −0.49) for `carry` and (0, 0.34, −0.67) for `lift`.

Keep the tools and workers under the same parent. The listed grip dimensions describe the unscaled rig. Apply `HoldGun` or `HoldJack` after positioning and posing the operator each frame. The two-bone solver reaches both grips while keeping the elbow bend from the authored pose.

Uniform, gun and jack use Primary, Secondary and Accent from the car. Graphite, Visor and Alloy keep their original finish. The spare uses its own Compound material. Apply team colours with `Setup` and refresh attached tools with `DressTool` when the paint changes.

| Asset | Triangles | Materials | Meshes |
|---|---:|---:|---:|
| Crew per worker | 20,844–21,120 | 9 | 1 active of 4 |
| CrewLow per worker | 7,328 | 9 | 1 active of 4 |
| Tools | 5,252 | 6 | 3 |
| ToolsLow | 2,152 | 6 | 3 |

These are exported counts. Measure draw calls, timing and memory in the actual game with the active camera and crew count.

The 14 default roles use seven women and seven men. `SetLook` can override each role after `SetMember`. The fitted suit and zipper follow the same rings at both detail levels. Flat and Full move the front panel from its neutral Medium fit. Portrait adjusts eye spacing and brow shape independently by member. Skin and hair stay independent of team colours on repaint or detail changes.

Run the livery check after a fresh import. In an isolated test profile, use `-- --smoke --driver-look-probe` to check the editor, save, reopen and inspect both levels of detail. For a service regression use `-- --smoke --pit-crew-probe --crew-height=163` and repeat with `--crew-height=189`. Each override dresses all members in Full and exercises all vehicle variants. Omitting the height uses the original roster.

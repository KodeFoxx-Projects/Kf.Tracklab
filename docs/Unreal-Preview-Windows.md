# TrackLab driving preview • Windows x64

Extract the entire ZIP into a new folder. Keep the Engine and TrackLab folders next to **TrackLab.exe** and start that launcher. This is an unsigned Unreal Engine development preview for a DirectX 12 system. The game runs locally. No Epic, Fab or editor login is needed to play.

The tested graphics target is DirectX 12 with Shader Model 6. If Windows reports that the Visual C++ runtime is missing, the x64 installer is included at `Engine/Extras/Redist/en-us/vc_redist.x64.exe`. Check the Microsoft publisher signature before installation.

## Take your first lap

Choose **Fun Cup 1.8**, **Brands Hatch Indy** and **Sunshine**. Select **Watch a lap** to learn the downhill turns, or **Start driving** to go straight to the grid. If you start with a guided lap, reset to take control. The GP layout uses the same venue. Changing car or layout starts a new run.

| Action | Xbox layout | Keyboard |
| --- | --- | --- |
| Select and adjust | Left stick or D-pad | Arrow keys |
| Confirm or go back | A or B | Enter or Esc |
| Drive and steer | RT and left stick | W and A / D |
| Brake | LT | S |
| Reverse | Hold B | Hold S |
| Handbrake | A | Space |
| Reset and drive | Y | R |
| Change view | RB | C |
| Switch car | LB | Tab |
| Toggle rain | D-pad up | V |
| Pit service when stopped in the lane | D-pad right | P |
| Pause | Menu | Esc |
| Circuit workshop | View | F4 |
| Start or end a workshop test | Menu | F5 |
| Diagnostics | Press both sticks | F6 |

Select **Settings** to adjust the theme, volume, mute or FPS counter. Choose **Controller** to set **Rumble** (off by default), then choose **Axis** to tune steering, LT or RT. **Dead zone** ignores movement near rest. **Full at** sets the travel needed for maximum input. A **Curve** above 1 softens small inputs. Use **Measure drift** with the control released for two seconds, then review and apply the suggestion or press Back. **Reset this axis** leaves the other two controls alone. This local profile applies across pads.

If the controller disconnects while driving, reconnect it, centre the stick and release the triggers and buttons before resuming. The keyboard can take over.

In the workshop, move a corner, change its radius, switch to **3D view** and test the result. **Save copy** writes a separate design. This preview uses its own profile. It does not import older saves.

## Try a controlled collision

From the extracted folder in PowerShell, run `.\TrackLab.exe -TrackLabCar=GT -TrackLabTrial=offset -TrackLabCamera=2`. Watch the front corner and the car's path after the strike. Use **R** to drive again. **X** or **T** repeats the trial.

To see the same hit at different severities, add `-TrackLabSpeed=9`, `-TrackLabSpeed=17` or `-TrackLabSpeed=43` (metres per second at launch). Use `-TrackLabCamera=1` for a closer view. For a glancing contact try `.\TrackLab.exe -TrackLabCar=GT -TrackLabTrial=rub -TrackLabSpeed=8 -TrackLabCamera=1 -TrackLabStrike=left`.

## Check performance

**Settings → Test graphics** measures the stationary view for five seconds after warmup and can retry a lower preset. Keep current or apply the suggestion for this session. Driving in rain or traffic can cost more.

From the extracted folder, run `.\TrackLab.exe -TrackLabCar=FunCup -TrackLabLayout=Indy -TrackLabTrial=lap -TrackLabBenchmark -TrackLabAuto -windowed -ResX=1920 -ResY=1080`. Keep the game in focus. After warm-up it measures five seconds at a time and retries at lower quality if necessary. Read the timestamped CSV in the game's `Saved/Benchmarks` folder. This short solo sample leaves your settings unchanged. Traffic, rain and impacts need separate checks.

## Scope and known limits

This is a work in progress. The two Brands layouts, workshop loop, guided driving, weather and damage studies cover part of the planned game. Cars share components and some shapes. Crash visuals use authored stages and physical loose parts. Rear body damage has fewer detachable pieces. The full venue list, complete competition and replay modes, finished art, controller remapping and Mac build remain in development. The frame-rate target is 60 FPS and performance varies by hardware.

For a reproducible report, include the revision from BUILD.txt, car, layout, weather, input device and the last action. Use a game-only screenshot without private information.

## Notices

Read LICENSE and Unreal-Preview-Credits.md for software and asset credits. The supplied brands-hatch.json contains the shared circuit data under the Open Database Licence. You may use the included Unreal Engine technology only as incorporated in this game. To the extent allowed by applicable law, the licensed Unreal Engine technology is supplied as is. All warranties, conditions and representations relating to it are disclaimed, and Epic and its licensors have no liability relating to that technology.

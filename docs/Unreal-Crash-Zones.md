# Progressive crush and mount separation

The [native zone model](../Unreal/Source/TrackLab/CrashZone.h) measures permanent axial shortening and separation for one load path. A front-left crash box and a front-right one each keep independent state. This is a gameplay prototype. Its parameters are illustrative and carry no real vehicle safety meaning.

## Sources and design choices

The public [BMGLab GitHub organisation](https://github.com/BMGLab) lists biomedical and data science projects. I found no vehicle physics implementation there. [BeamNG's own BeamNGpy](https://github.com/BeamNG/BeamNGpy) exposes scenarios, vehicle control and sensor data for BeamNG.tech. The useful idea for TrackLab is to replay one input sequence and compare the resulting motion and damage.

| Public mechanism | TrackLab comparison and proposed test |
|---|---|
| BeamNG [braced structures](https://documentation.beamng.com/modding/vehicle/intro_jbeam/) and [break groups](https://documentation.beamng.com/modding/vehicle/sections/beams/) distinguish elastic travel, permanent deformation and member failure. | [Legacy damage](Damage.md) uses class and corner load thresholds. Retain the distinct wheel, aero, cooling, stop and repair outcomes. Compare the same offset strike with separate rails, mounts and crossmembers. Each attachment should fail once. |
| [Flexbodies](https://documentation.beamng.com/modding/vehicle/sections/flexbodies/) follow selected structural points. | Drive local panel folds from nearby shortening. Leave the opposite corner intact unless work reaches it. Move collision shapes, suspension pickups and visual mounts together. |
| [Pressure wheels](https://documentation.beamng.com/modding/vehicle/sections/wheels/) connect tyre deflection and traction to contact load and sliding speed. [Bounded beams](https://documentation.beamng.com/modding/vehicle/sections/beams/bounded/) allow distinct bump and rebound damping. | The existing [wheel patches](../Racing/WheelPatch.cs) track load, slip, water and contact. Repeat braking and a kerb crossing before and after bending one mount. Compare travel, wheel alignment, braking distance and yaw at matched inputs. |

The header contains original TrackLab code. A full node-and-beam solver, contact detection, elastic rebound, vehicle motion, visible folds and physical debris remain separate integration work.

## What to compare with Wreckfest

[Wreckfest](https://wreckfest.thqnordic.com/) connects the protection of reinforcement to the handling cost of added mass. Its [PC fall update](https://thqnordic.com/news/the-fall-update-for-wreckfest-has-arrived-on-pc) records a panel detachment fix. [Wreckfest 2's handling and damage patch](https://steamcommunity.com/games/1203190/announcements/detail/687520329382236825) addresses grip recovery, directional crush, partial bumper attachment, separate tyre and wheel loss, and windows failing under light contact. These are behavioural references. The following TrackLab trials remain open.

- **Steering after impact.** At Ford Lommel, repeat a brake, turn and throttle exit with identical inputs. Compare a clean GT, extra reinforcement with its mass included, a cosmetic scrape and one displaced suspension pickup. Plot yaw, wheel alignment, slip and steering correction through grip recovery. Check that superficial paint damage leaves handling unchanged.
- **Hanging versus detached.** Strike one bumper corner, run over a kerb, then hit the remaining mount. The loose end should pivot around the surviving attachment and strike nearby surfaces. Release once on final failure, carrying the attachment's velocity into the debris. Repeat with a stripped tyre and then a lost wheel. Compare rim contact, drag and replay.
- **Glass and sightlines.** Compare a light nudge, a local pane strike and a bent window frame. Match the fitted material in each vehicle. Test retained cracks on laminated glass independently from fragment loss on a breakable side pane. Check the bonnet, driver and view through the damaged screen from the cockpit.

Pair each comparison with a credited real crash photograph at a similar angle. Mark the contact point, fold direction and surviving fasteners. Keep reference photos separate from TrackLab captures. A still cannot establish impact energy or part release timing.

## Work and force contract

Give each zone a stable member ID and one fixed `FCrashZoneSpec`. For shortening x metres, the resisting force is `YieldN + HardeningNPerM × x` newtons. Its integral gives permanent work in joules. After full stroke, further work tears the mount. On release the zone stops carrying load. A zero hardening coefficient gives constant resistance.

Call `Zone.Apply(Spec, EnergyJ, PeakLoadN)` with the **incremental** normal work assigned to the zone and its peak compressive force. The force limit prevents a light contact from reaching a stiffer section. The two-argument overload assumes the solver already qualified the plastic work. Exclude sliding friction, elastic return and energy dissipated by the barrier. Allocate work across parallel paths once. Only `RemainingJ` can continue to another member in series.

Log `AbsorbedJ`, `RemainingJ`, `CrushM`, `ResistanceN(Spec)` and the one-shot `bSeparatedNow` event. A fully crushed attached part can still carry load. Release the part only when its required attachments have failed. Transfer its mass and motion once. Feed surviving geometry into the [driving and damage trials](Unreal-Physics.md). Reset each repaired zone with `Zone = {};`.

## Local part response

Keep one `FCrashParts` per local assembly. Pass separate peak loads through `FCrashPartLoads` to `Parts.Apply(Loads, Spec)`. Leave untouched parts at zero. Never broadcast the rail force to every component. These stages consume no extra energy. Persist them through replay and reset them on repair.

| Component | First threshold | Second threshold |
|---|---|---|
| Lamp | 1,500 N switches the light off | 6,500 N releases the housing |
| Suspension pickup | 22,000 N bends the mount | 52,000 N breaks it |
| Grille | 4,000 N buckles the grille | 18,000 N detaches it |
| Glazing | 2,500 N cracks the pane | 8,500 N fragments a breakable pane. Laminated glazing retains cracks. |

These are adjustable game values in `FCrashPartSpec`. A strong strike can cross both thresholds at once. Light the lamp only in the `Lit` stage. A panel has two independent zone inputs, `bMountAReleased` and `bMountBReleased`. After either fails it hangs from the surviving mount. The second distinct failure makes `Apply` return true once, signalling release. Unreal still needs to drive constraints, steering, lights and visible glass from these states.

A separate Windows MSVC C++17 probe passed **56 part checks** alongside the 83 zone checks below. A light nudge changed nothing. An offset hit with local lamp, suspension and grille loads of 2.1, 24 and 5.8 kN left a failed lamp, bent suspension, buckled grille and one surviving panel mount. The second strike at 6.9, 32 and 19 kN released the panel, lamp and grille while the suspension stayed bent. The screen and opposite corner were untouched. Independent pane tests checked both materials. Repeated mount events, reversed failure order, invalid loads and repair were also exercised.

## Checking simultaneous impacts

The [damage pose resolver](../Unreal/Source/TrackLab/TrackLabDamage.h) reads all four corners after each step. A corner uses its dented section after 25 mm of crush or the first torn mount, and its torn section when both mounts fail. A failed rear lamp also selects the damaged rear section. The front lamp housings follow their own loads. The splitter is shared and can detach only once. The HUD counts spawned debris separately from simulated failures.

The quartered body format supplies `Body`, `HurtBody` and `WreckBody` with each of the suffixes `FL`, `FR`, `RL`, `RR`. Legacy whole-body imports show only the most severe front deformation. A torn rear section sheds a curled strip and a smaller lens or wing fragment when their mounts fail. The housing remains on the body. Chaos simulates each piece with a box proxy and continuous collision detection. Adjacent rear fragments ignore one another to prevent an artificial kick on release. The barrier contact plane adjusts the launch velocity once. A second strike against that barrier still needs collision geometry for loose pieces.

The solver splits a centred strike across both rails before evaluating each lamp. The larger of lateral contact offset and normalised rail intrusion determines how much end load reaches the mount. This approximation keeps a small central bump from disabling the lights and allows full-width collapse to break both housings. The thresholds are game tuning. Run the same 17 m/s centre strike after changing the load path and inspect both sides, the failed-lamp material and the contact shadow.

Released wheels can come from any corner. Each retained wheel samples local scrub at the contact patch. A broken upright adds hub drag while the wheel still carries load. The GT screen is a shared severe-front damage pose. Independent window loading and continuous skin deformation still need separate simulation and assets.

### A surviving front mount

The [front mount](../Unreal/Source/TrackLab/PanelHinge.h) follows the distinction between angular limits and drive behaviour in Epic's [constraint reference](https://dev.epicgames.com/documentation/en-us/unreal-engine/physics-constraint-reference-in-unreal-engine). A single failed attachment allows the hurt quarter to swing about an estimated vertical pin. A 120 Hz torsion spring damps the motion inside the stops. The initial swing energy is capped by the impact work left after plastic crush. A second failure transfers the pose to Chaos once, with bounded extra spin. Vertical sag, self-contact and accurately surveyed pin positions remain open.

Run `TrackLab.Crash.HangingPanel` for both sides, a repeated strike, zero-work input, release, sleep, repair and reset. The 7 m/s GT left offset study produced 208.65 mm of crush, 2.85 J of hinge motion and no free panel. The separate 43 m/s study released the wheel, lamp, corner and lip. Inspect both on a moving camera. The illustrative tuning cannot predict a real vehicle's crash response.

Run `TrackLab.Crash.DamagePose` for the centred impact, a subsequent rear lamp failure, repair and unequal front damage. For a solver comparison, launch the GT from (−30, 0) at 17 m/s, yaw zero, throttle 0.10. Use the [offset test](Unreal-Driving.md#offset-barrier-trial) with the following tyre stack placements. Rear trials use yaw π, speed −17 m/s and neutral pedals.

| Stack centre Y in metres | Stack yaw in radians | Expected loaded corner |
|---:|---:|---|
| −1.92 | −0.75 | Front left |
| +1.92 | +0.75 | Front right |
| 0 | 0 | Both front corners |
| −1.92 | −0.75 | Rear right on the rear trial |

These are solver fixtures. Compare the rendered silhouettes and panel boundaries separately at approach, first touch, 0.35 seconds and 2.4 seconds after impact. Verify the untouched corners and the repair state from both sides.

## Repeatable numerical fixture

Run the [development automation test](../Unreal/Source/TrackLab/CrashTests.cpp) from the Unreal Session Frontend or use the console command `Automation RunTests TrackLab.Crash.ProgressiveImpact`. On Windows x64, both Unreal 5.9 Development targets built and the isolated uncooked game with `-NullRHI` passed the test with exit code 0. The test exercises two mounts and independent part loads, including the 120-step boundary where cumulative rounding previously prevented release. The single-path table below describes the separate numerical fixture.

The [GT Blender poses](Unreal-Assets.md#reproduce-the-gt-and-barrier-studies) use selected crush distances to illustrate an offset strike. The C++ model is independent. A collision still needs to supply measured work and contact loads. Reuse those events for the correct model's local part IDs, panel constraints, audio, particles and replay.

Use `FCrashZoneSpec{40000., 120000., 0.30, 2000.}`. A Windows MSVC C++17 probe with /W4 /WX passed **83 numerical checks** at absolute tolerance 1e-8. These are isolated calculations. No Unreal driving or collision results are implied.

| Preview state | Increment supplied | Cumulative work | Crush | Separated | Resistance |
|---|---:|---:|---:|---|---:|
| Reset | 0 J | 0 J | 0 m | false | 40,000 N |
| First strike | 7,350 J | 7,350 J | 0.15 m | false | 58,000 N |
| Second strike | 12,050 J | 19,400 J | 0.30 m | true | 0 N |

The preview fields `energy_j`, `crush_m` and `separated` store the cumulative states above. Label any Blender sequence an offline illustration.

- From reset, 10,000 J at 39,999 N leaves the box intact. At 58,000 N the same input absorbs 7,350 J, leaving 2,650 J. A repeat at that force adds no crush.
- At 17,400 J total, the box reaches full stroke and still resists 76,000 N. A further 2,000 J separates it. Subsequent work passes through without another event.
- Split 19,400 J and 21,000 J independently into 1, 30, 60, 120 and 240 equal increments. Expect one separation, 0.30 m crush and respectively 0 J or 1,600 J unspent. The release comparison allows relative rounding error of 1e-12.
- Repeat with a fresh neighbouring zone, a reset, invalid inputs and a constant 100 N box with 0.10 m stroke and no tear allowance. The last case returns 1 J from 11 J.

Next, compare a sustained scrape with two strikes 0.25 s apart in the Antwerp GT fixture. The [legacy 0.45 s cooldown](../Racing/RaceControl.cs) can mask a second strike. Use contact separation and fresh work to distinguish incidents. Record approach, contact, separation and recovery alongside the force and energy trace for [#335](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/335).

## Contact evidence in the driving range

A side rub accumulates tangential contact work. A separate structural model handles normal impact. [Paint transfer](../Unreal/Source/TrackLab/TrackLabPaint.cpp) keeps up to twelve local marks per car. It projects them onto the selected quarter and pose using [Blender surface samples](../tools/blender/race_paint.py). Missing cells leave gaps where a panel has broken away. The marks follow the contact direction and work. Contact height still uses a chassis-specific estimate. The monster trucks expose their tyres below the painted shell, so their cabs skip this tyre-wall effect.

The GT left and right rub trials each measured 1,756.38 J followed by 338.69 J at the next 60 Hz frame. Each produced one mark with zero releases. The GT offset trial at 17 m/s released the panel, lamp and grille, with a retained wheel and −6.878° of toe change. At 43 m/s it also lost the wheel. The primary normal speed was 31.18 m/s. Only 21,768 J went into the modelled crush zone out of a much larger total energy loss. The 300 mm travel cap is a calibration limit. A second contact with an exhausted zone can still deflect the car.

A lost wheel stops transmitting drive and braking forces. Its corner falls until a measured chassis point supports the load. Contact drag, sparks, a narrow scrape and sound use the resulting floor contact. The truck cabs select the lowest reachable sill or beam as the chassis tilts. The rear rubber flap folds independently of the supporting structure. Rigid meshes still switch between three poses. Loose rigid pieces, the panel hinge and the suspension continue moving after the switch. Tyre scuffing and scraping can leave different marks during the same slide.

### Offset calibration

Repeat the same dry left strike using the three speeds in the [Windows preview guide](Unreal-Preview-Windows.md#try-a-controlled-collision). Speed here is at launch, before the scripted throttle input. The GT previously reached 300 mm at every setting. The revised solver computes normal work from impulse and mean closing speed, bounds it by kinetic loss, then gives the rail 15% and the outboard bracket 10% of that normal work. The bracket and rail can absorb only the work available within their remaining travel. At 200 mm shortening the inboard carrier also tears free. These shares and thresholds are tuning choices. The residual is unmodelled loss, including the obstacle.

| Launch m/s | Normal m/s | Rail shortening mm | Panel | Lamp | Grille | Wheel |
|---:|---:|---:|---|---|---|---|
| 9 | 7.7766 | 113.02 | Retained | Lost | Retained | Retained |
| 17 | 12.9560 | 263.07 | Lost | Lost | Lost | Retained |
| 43 | 31.1800 | 300.00 | Lost | Lost | Lost | Lost |

For the first run, the trace gives 55,286.30 J total loss, 35,246.46 J normal work and 20,039.84 J sliding work. The normal share splits into 7,654.97 J permanent damage, 2.85 J hinge motion and 27,588.64 J residual. Compare additional impacts with the remaining travel. Real crash test programmes use specified speeds and overlaps. The [RCAR low-speed procedure](https://www.rcar.org/Papers/Procedures/rcar_LowSpeedCrashTest2_2.pdf) and [IIHS small overlap programme](https://www.iihs.org/news/detail/small-overlap-front-crash-rating-program-delivers-real-world-benefits) provide context only.

### Reference and limits

The [Spa GT3 splitter report](https://newsroom.porsche.com/en/2021/motorsports/porsche-24-hour-race-spa-francorchamps-belgium-25256.html) supports treating local aero damage separately from a steering failure. [Endurance race photos](https://adayatdaraces.wordpress.com/2012/07/03/blancpain-endurance-series-race-marks/) show varying transfer streaks. [BeamNG's flexbody documentation](https://documentation.beamng.com/modding/vehicle/sections/flexbodies/) describes deforming a surface with moving nodes. TrackLab currently has no continuous node-driven shell. The ranges above describe the current simulation only. They are unsuitable for predicting vehicle safety.

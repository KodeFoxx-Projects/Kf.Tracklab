# Visible wear on each tyre

**Proposed Unreal behaviour.** A front-left lock should leave a mark that turns with that wheel, affects its grip, appears on the removed tyre in the pits and returns at the same instant in replay. The other three tyres keep their own history.

## Preserve the existing distinctions

The [current tread model](../Racing/TyreState.cs) already tracks wear, temperature, pickup and lock damage separately in **FL, FR, RL, RR** order. [WheelPatch](../Racing/WheelPatch.cs) supplies load, slip, water and contact surface. Wear accumulates under load. Pickup can clear. A puncture reduces health and a missing wheel contributes no grip. The [in-car display](../Editor/TyreReadings.cs) reports remaining health, which can differ from remaining rubber. [Pit service](../Racing/PitService.cs) distinguishes a routine set change from a damaged wheel.

## One source of truth

1. **Identify the tyre.** Assign each fitted tyre an ID independent of its corner. Store its compound, temperature, inner shoulder, centre and outer shoulder wear, pickup, local flat-spot angle and severity, and separate carcass condition. Define inner and outer relative to the car centreline on both sides. Retain the removed tyre's final reading. Replace only the IDs actually changed during service.
2. **Update at the physics step.** For each loaded patch, accumulate dissipated slip work from the opposing tangential force and relative sliding velocity over the step. Split it across the three bands using normalised pressure weights from contact samples. Until those samples exist, use equal weights and label the estimate. Calibrate wear per joule by compound, temperature and surface against the [existing driving trials](Unreal-Physics.md). [Racing research on thermal management and wear](https://www.tandfonline.com/doi/full/10.1080/00423114.2024.2342534) motivates the comparison. TrackLab coefficients still need measurement.
3. **Keep the result consistent.** Clamp band wear to 0–1 and derive total wear by tread area. Apply the grip reduction once in the wheel solver. Record a lock at the contact angle in tyre coordinates. Do not charge the same lost rubber twice. No abrasion in flight, at rest without slip, on a bare rim or in [fixed-consumable hotlaps](../Racing/Vehicle.cs). Keep road rubber in the separate [deposit model](../Racing/TyreDeposits.cs).
4. **Render the same state.** Send a read-only snapshot to the game thread. With separate tyre mesh components, use [Custom Primitive Data](https://dev.epicgames.com/documentation/unreal-engine/storing-custom-data-in-unreal-engine-materials-perprimitive) for each tyre. For a shared vehicle mesh, isolate tyre material slots per corner. Use tyre-local UVs so scrub, loose rubber and flat spots rotate with the tread. Reveal polished bands and worn indicator holes on slicks. Reduce groove relief on wet tyres. Show temporary dirt and water separately. Preserve sidewall markings and avoid visible texture movement between detail levels.

## Grass, soil and washing the tread clean

The [Unreal studio](Unreal-Desktop.md#open-the-tyre-directly) exercises the first [C++ contact model](../Unreal/Source/TrackLab/TyrePickup.h). Each tyre has a shared coverage budget of 1. Grass adds 0.035 per metre, gravel adds 0.055 and the new soil trial adds 0.055 times wetness. On the road, clear 0.007 plus 0.010 times water per metre, preserving the mix of remaining material. These are game tuning values. Incoming material can displace earlier deposits. A detached tyre, bare rim, unloaded patch or stationary car adds nothing. Reset on replacement. Never use cleaning to undo loss of rubber, a puncture or a lock-up.

With 20 m of grass, expect 70% grass. Another 10 m on soil at 60% wetness displaces 3 points of grass, giving 67% grass and 33% soil. Then 25 m on dry pavement and 25 m on fully wet pavement leave 26.8% grass and 13.2% soil. A final 25 m wet clears both. The eight visibility groups per material are a close-up approximation. Percentages describe the simulation state, independent of pixel coverage.

Next, feed each wheel its actual contact distance, load, surface, water and phase. Compare the legacy pickup contribution to grip (up to 13% loss) without applying the penalty twice. Test one wheel off, two wheels off, a spin and a trip through gravel. Rotate clumps with the tread, vary smears with wetness and trigger brief Niagara and audio events only for released material. Check the pits and replay against the same tyre IDs. Bake distant detail before fielding the close-up overlay on a grid.

## Where the player sees it

| View | What must agree |
| --- | --- |
| Cockpit and HUD | A nose-up four-corner view shows **wear used**, temperature and fault text. Display a missing tyre as absent. Keep warnings legible without colour and retain compact, detailed and hidden modes. |
| Garage and pits | Select a corner with keyboard, controller or pointer. Inspect inner, centre and outer readings beside a rotating close-up. Compare the outgoing and fitted IDs. Queuing or cancelling a [compound choice](../Racing/TyreOptions.cs) leaves the current wear untouched. |
| Diagnostics | Extend the [Unreal HUD](../Unreal/Source/TrackLab/TrackLabGameMode.cpp) with simulation step, corner, tyre ID, three band values, contact load, slip work, grip and lock angle. Keep wear, health and grip explicitly labelled. |
| Replay | Extend the [four-corner recording](../Editor/ReplayTape.cs) and [versioned decoder](../Editor/ReplayCodec.cs). Save wheel phase, wear bands, damage and service transitions. Seek across a replacement without blending between IDs. For old recordings show available totals and mark missing bands unavailable. |

## Quick fixtures and expected readings

Use the Fun Cup 1.8 on Hard tyres at Ford Lommel. Hold at the [compound optimum](../Racing/TyreOptions.cs) of 89 °C on dry, clean asphalt. Seed all bands equally on intact tyres without pickup or lock damage. The values below come from [TyreFactor](../Racing/Vehicle.cs) and [TyreAt](../Racing/TyreState.cs). They are reference inputs and calculated expectations, pending Unreal measurements.

| Fixture | Wear used | Remaining health | Tread grip multiplier | Close-up |
| --- | ---: | ---: | ---: | --- |
| New | 0% | 100% | 1.0000 | Clean surface, unworn indicators |
| Used | 50% | 50% | 0.9050 | Scrubbed contact bands |
| Worn | 85% | 15% | 0.8385 | Shallow indicators and a visible wear warning |

Repeat with only FL at 85%. Its health must read 15% while the other three stay at 100%. The set average wear is 21.25%, so an average alone would hide the warning. Then apply equal-width FL bands of 90%, 50% and 10%. The average matches the used fixture, but the inner shoulder must look more worn. Mirror the case on FR. Test lock, gravel pickup, clean-up, puncture, replacement and replay seek using the [tyre](../Tests/Racing/TyreChecks.cs) and [wheel damage](../Tests/Racing/WheelDamageChecks.cs) scenarios.

On Windows and Mac, compare identical physics inputs at 30, 60 and 120 fps rendering. Record band deltas, stopping distance, yaw, replacement step and replay error. Attach matched new, used and worn captures in garage, cockpit, pits, chase and TV views with the build, settings and resolution. Include close-ups of the same wheel angle and a redacted before/after trace. Keep physical feedback separate in [manual QA](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330).

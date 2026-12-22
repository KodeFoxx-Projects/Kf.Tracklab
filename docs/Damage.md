# Damage and recovery in 0.5

These are gameplay settings for player and AI hotlaps. The HUD names the affected part and shows **BOX** for repairs or **STOP** for recovery.

## What triggers a stop

[Barrier response](../Racing/BarrierResponse.cs) accounts for contact direction, rotation and energy absorbed by the wall. Divide the remaining impact speed by the [class resistance](../Racing/Vehicle.cs) to get the **load** below. The **corner load** is that value times `0.75 + 0.35 × abs(ImpactSide)`. A side hit puts more load on the wheel.

- **Continue.** Below load 9 a registered scrape can dent the body and raise yellow without adding damage.
- **Box.** Loads of 9, 22, 55 and 72 add 1, 2, 3 and 4 damage points respectively. Use the highest threshold reached. Damage accumulates to 4, costing 2.5% tyre grip per point. A damaging hit requests service where available.
- **Stop.** A load above 39, a total of 4 points, a hanging or missing wheel, broken suspension or full steering, brake or engine damage cuts drive immediately. Double yellow precedes red. The car slows to rest and the flatbed returns it to the garage. Changing drivers cannot restart the engine or restore the invalid lap.

## What deteriorates

| Part | Effect and escalation |
|---|---|
| [Wheel and rim](../Racing/Mechanical.cs) | On a fresh corner, load at the wheel of 14 punctures, 16 tears the tyre, 30 leaves the Formula wheel hanging and 32 detaches it. Other classes use 36 and 40 for hanging and detachment. A puncture, torn tyre or cracked rim adds drag and steering pull, cuts grip and limits speed toward 22 m/s. |
| Repeat hits | After the 0.45 s impact cooldown, another damaging hit at that corner can strip a puncture at corner load 9. An exposed rim cracks at 8 or detaches at 20. A cracked rim detaches at 8. During a stop a second hit at the hanging wheel can break its link at **load** 8 without another dispatch. |
| Suspension | With **Mechanical trouble**, hard kerb contacts and barrier hits build risk. A damaging barrier hit at risk 45% or above can cause drag and steering pull. At 100% a wall hit breaks the suspension. A severe wall hit breaks it even with the option off. At full kerb risk, high slip tears a driven tyre, otherwise the front suspension bends or breaks. |
| Steering, brakes and engine | Corner loads above 15 add steering damage at the front or engine damage at the rear. Both add brake damage, with an extra 0.38 on a previously exposed rim. The three damage fractions independently reduce steering demand, braking force and drive by up to 60%, 62% and 55%. |
| Aero and cooling | Front and rear panel losses change high-speed grip and balance according to class. Truck panels carry no downforce. A front hit at load 17 or above with the front panel lost damages cooling. Lift to lower coolant temperature. The warning starts at 113 °C and clears below 105 °C. Above 120 °C, engine damage retains the higher of its previous value and `(temperature − 120) / 13`, capped at 1. At 133 °C the engine fails. |

[Service](../Racing/PitService.cs) adds two seconds per damage point, one for puncture, tyre loss or rim fracture and two for affected suspension, capped at eight extra seconds. [Repair and garage reset](../Racing/HotLap.cs) clear component damage and restore coolant to 88 °C.

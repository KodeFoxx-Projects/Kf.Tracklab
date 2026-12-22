# Damage and recovery in 0.5

These are gameplay settings for player and AI hotlaps. The HUD names the affected part and shows **BOX** for repairs or **STOP** for recovery.

## What triggers a stop

[Race control](../Racing/RaceControl.cs) registers hits at closing speeds of at least 1.6 m/s, with a 0.45 s cooldown. **Load** is the normal impact speed after [barrier absorption](../Racing/BarrierResponse.cs), divided by [class resistance](../Racing/Vehicle.cs). **Corner load** is `load × (0.75 + 0.35 × abs(ImpactSide))`. Side hits load the wheel more.

- **Continue.** Below load 9 a scrape raises yellow and can dent the body without adding damage points.
- **Box.** Loads of 9, 22, 55 and 72 add 1, 2, 3 and 4 points respectively. Use the highest threshold reached. Each point costs 2.5% tyre grip. A damaging hit requests service where available.
- **Stop overrides Box.** Load above 39, four accumulated points, a hanging or missing wheel, broken suspension or full steering, brake or engine damage cuts drive immediately. Double yellow precedes red. The car coasts to a stop for recovery. Switching drivers cannot restart it or restore the lap.

## What deteriorates

| Part | Effect and escalation |
|---|---|
| [Wheel and rim](../Racing/Mechanical.cs) | Corner load 14 punctures, 16 tears the tyre. Formula wheels hang at 30 and detach at 32. Other classes use 36 and 40. A puncture, torn tyre or cracked rim adds drag and steering pull, reduces grip and limits speed toward 22 m/s. |
| Repeat hits | A damaging hit at the same corner strips a puncture at corner load 9. An exposed rim cracks at 8 or detaches at 20. A cracked rim detaches at 8. While coasting, a hanging wheel breaks free at **load** 8 without a second dispatch. |
| Suspension | With **Mechanical trouble**, kerbs and impacts build risk. At 45% a damaging wall hit causes drag and steering pull. At 100% it breaks the suspension. Severe wall hits break it even with the option off. At full kerb risk, slip above 0.45 tears a driven tyre. Otherwise the front suspension bends or breaks. |
| Controls | Corner loads above 15 damage steering at the front or engine at the rear. Both damage brakes. A damaging hit on a bare rim adds 0.38 brake damage. Steering, brake and engine damage independently reduce steering input, braking force and drive by up to 60%, 62% and 55%. |
| Aero | Front and rear panel losses change high-speed grip and balance by class. Truck panels carry no downforce. |
| Cooling | Front hits at load 17 or above with the nose panel lost damage cooling. Lift to cool the engine. The warning starts at 113 °C and clears below 105 °C. Above 120 °C, engine damage rises to at least `(temperature − 120) / 13` and persists until repair. At 133 °C the engine fails. |

[Service](../Racing/PitService.cs) adds two seconds per damage point, one for puncture, tyre loss or rim fracture and two for affected suspension, capped at eight extra seconds. [Repair and garage reset](../Racing/HotLap.cs) clear component damage and restore coolant to 88 °C.

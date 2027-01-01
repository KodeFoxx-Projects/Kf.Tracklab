# Driving and contact checks

The [native driving model](../Unreal/Source/TrackLab/RaceDynamics.cpp) advances in 1/120 s increments. Each call accepts up to 0.25 s of elapsed time and carries fractional steps forward. Distances are metres, velocities are m/s and angles are radians. The local axes point forward, right and up. Positive yaw turns right. The [Unreal actor](../Unreal/Source/TrackLab/TrackLabDrive.cpp) converts to centimetres, applies the wheel and body poses and handles loose parts.

## What the simulation covers

- Each wheel stores load, travel, steering angle including toe, camber, rim speed, slip and delivered force. A combined grip limit couples acceleration, braking and cornering. Dry asphalt, kerbs, grass, dirt and gravel have separate grip and rolling drag. Water, slip work, temperature, abrasion, lock damage and [pickup](Unreal-Tyre-Wear.md) affect traction independently at each wheel.
- The [Brands route](Unreal-Brands.md) samples grade and kerb height at each wheel. The chassis integrates planar translation and yaw. Roll, pitch and heave follow the contact loads. Vertical jumps, rollovers, full suspension linkages and chassis beam dynamics remain outside this model.
- The solver sweeps the car's oriented bounds, including rotation, against each static barrier or one moving car. A normal and friction impulse act at the contact point. Above 1.6 m/s closing speed the event feeds permanent [crush and part loads](Unreal-Crash-Zones.md). The impulse divided by 105 ms estimates a load for gameplay. Released wheels stop supplying forces. Detached visual parts currently leave the parent chassis mass unchanged.
- `FRaceSpec::For` uses [class parameters](../Racing/Vehicle.cs) and model dimensions for GT, Ironvale, Fun Cup, Vela, Ridgeback, Clio, M2 and Apex. The front drive fraction is 1 for Clio and 0.5 for Ridgeback. The rest use rear drive. Grip, ride stiffness, gearing and damage thresholds are tuning assumptions. Keep the [garage class and variant](Unreal-Vehicle-Review.md) independent of the physics enum.

## Offset barrier trial

Start at (−30, 0), yaw zero, 17 m/s, throttle 0.10. The tyre stack centre is (0, −1.92), half extents (0.4115, 1.5). Use yaw −0.75 rad for the standard trial. At the first impact, copy the car and call `Repair()` on the copy, preserving its pose and velocities. Drive both with 0.55 throttle and no steering for three seconds. Compare positions relative to the repaired control. The comparison isolates the change in handling after the strike.

| Chassis | First hit, s | Damaged speed after 3 s, m/s | Damaged Y minus repaired Y, m |
|---|---:|---:|---:|
| GT | 1.600 | 18.980 | −10.357 |
| Ironvale | 1.600 | 13.411 | −4.013 |
| Fun Cup | 1.667 | 15.305 | −6.880 |
| Vela | 1.550 | 30.838 | −18.081 |
| Ridgeback at −0.85 rad | 1.567 | 18.345 | −5.079 |
| Clio | 1.642 | 14.161 | −11.450 |
| M2 | 1.633 | 17.046 | −8.543 |
| Apex | 1.633 | 16.148 | −4.922 |

These are Windows MSVC solver measurements at 120 Hz. The wider Ridgeback caught the standard stack again and stopped. Rotating that fixture to −0.85 rad kept one strike and a clear exit. For a graduated GT check, launch at 5, 8 and 17 m/s. The observed front-left panel stayed attached, hung from one mount, then detached. The corresponding rail crush was 126, 254 and 300 mm.

With the [desktop build](Unreal-Desktop.md) and locally generated driving assets, compare the two independent Unreal runs. Record the impact time, toe, position, speed and released parts. Replace `--trace` with `--capture` for rendered frames. Check the approach, contact and recovery in matching views.

```sh
python -B tools/unreal/drive.py --car GT --trace
python -B tools/unreal/drive.py --car GT --trace --repair
```

## Lock a rear tyre before impact

Run `python -B tools/unreal/drive.py --car GT --trial --strike rear-left --lock-before-impact` or launch `TrackLab.exe -TrackLabRange -TrackLabCar=GT -TrackLabTrial=offset -TrackLabStrike=rear-left -TrackLabLockBeforeImpact`. Use `rear-right` for the other side. The car starts in reverse at 43 m/s by default. It applies the handbrake for 20 m and coasts from X = −10 m to the tyre stack. The tyre model determines lock, scuffing and wheel release. Compare with the same strike at `--speed 43` or `-TrackLabSpeed=43` without the modifier. At low speed the car may stop short.

## Two-car trial

Call `FRaceDynamics::AdvancePair(dt, A, inputA, B, inputB)` once per frame for two distinct cars. Apply road state to both before stepping. This mode handles the pair alone. The first car supplies the shared fractional step clock. Both cars receive local events with `bVehicle` true and `BarrierId` −1. Sum the contact shares on **one** car for the normal impulse. Sum `LostJ` across **both** cars for total dissipated energy. The current model divides this budget by inverse mass as an approximation of crush compliance.

For the offset rear strike, start two GTs at yaw zero. A starts at (−30, 0) at 25 m/s with throttle 0.10. B starts at (0, 1.24) at 7 m/s with throttle 0.15. The first contact at 1.450 s loaded A's front right and B's rear left. The measured normal impulse was 12,114.51 N·s per car, in opposite directions. The combined kinetic loss was 87,967.73 J. The final positions at three seconds were (32.574, 1.837) and (38.650, 4.185) at 30, 60, 120 and 240 Hz input updates.

Run [`TrackLab.Driving`](../Unreal/Source/TrackLab/RaceDynamicsTests.cpp) in Unreal automation. The pair test compares momentum and energy against two freely moving cars exposed to the same external forces. It covers head-on, unequal-mass rear contact, a rotating corner against a stationary car, and the offset trial across frame rates. Other tests cover the static barrier, swept thin obstacles, tyre pickup, lock damage and wheel loss. The figures above come from portable C++ runs. Verify player visuals, input hardware, sound, frame pacing and packaged builds separately.

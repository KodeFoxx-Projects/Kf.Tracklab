# Onboard camera

Choose **Onboard** from the driving camera row, or press **C** or the mapped camera button (**Y** by default) after TV. One more press returns to Chase. The same cycle works in corner practice. A locked service temporarily offers four pit cameras. Your driving view returns after the stop.

Formula uses a roll-hoop camera. GT, Clio Cup, M2 CS, Truck, Monster Truck and Stadium Truck use cabin cameras. The Monster Truck driver sits in the centre. The Stadium Truck driver sits on the left. Road pitch, bank and kerb height move the chassis. **Pause → Driving controls → Reduce onboard motion** switches off the extra pitch and roll from load and kerbs. The setting is saved. Cabin views hide the local helmet, lift shadow details on the vehicle and soften the car mix. The radio stays on its own bus. Windscreen rain remains outside the cabin. Formula keeps open-air sound and lens drops when enabled.

In replay, select the angle button or press **C** or **Y** to cycle Recorded view, Chase, Overhead and Onboard. Recorded view keeps the saved lens. The new override uses the clip's chassis and steering. The TLR1 format has no gear or suspension-load channel, so gear stays on the live HUD and the override uses a steady mount. The camera IDs 0–3 are unchanged. Older players cannot load a clip containing the new camera ID 4.

## Engineering check

Use an isolated profile and launch with `--smoke --camera-probe --mount-test`. Add `--camera-capture` for screenshots and rendered frame intervals. The probe checks all 22 models with both driver rigs at 30 and 60 Hz, for 88 mount checks. It also checks camera cycling, reduced motion, recovery, replay, practice and two timed driving routes. The rain images compare visibility with the car at one fixed position. They do not measure wet grip. Frame samples cover 120 rendered frame intervals per route after 12 warm-up frames during the rendered test.

Use `--smoke --circuit-probe --snetterton-views --compare-halo` with a rendered viewport to compare the seated service lens and the selectable Formula mount. Each view is checked against an unobstructed view of the same bridge sign on the Snetterton 300 and 200 approaches.

The physical mirror shells supply visual reference points. They do not render rear-facing views. Physical controller feel, monitor scaling and comfort need hands-on testing.

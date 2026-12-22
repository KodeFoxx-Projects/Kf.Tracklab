# TrackLab 0.3 Windows controller test · [#66](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/66)

## Find a comfortable response

For 0.3, post one set of results in [the combined playtest log](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/116). While paused, **Driving controls** shows your current Xbox assignments beside the keyboard shortcuts. Open **Controller setup** there to tune the live pad. **B** returns first to the guide and then to timing, keeping the car paused.

Press **F10** or **Menu** on the start screen. Select **Controller → Test & tune**. Select a pad with the device arrows, then select **Steering**, **LT Brake** or **RT Throttle**. **LB/RB** cycles through the axes. Use the D-pad and A to change a setting while the stick is being tested. Mouse users can drag the sliders and move over the graph to preview a point.

![Controller setup showing an example with simulated steering, brake and throttle inputs](media/controller-tuning.png)

**Input** is the measured travel after trigger calibration. **Output** is your driving request after the dead zone, full-input point and curve. The car's speed-dependent steering, braking and traction assists apply afterwards. Left steering is negative. The graph shows the size of the movement in either direction.

| What you notice | What to try |
| --- | --- |
| Steering moves at rest | Select Steering and **Measure drift**. Leave the stick alone for two seconds. Review the suggested dead zone and select **Apply**. The suggestion rounds the peak up to a whole percent and adds one point. Movement above 15% cancels the reading. |
| Small corrections feel slow | Reduce the dead zone by one point at a time or try **Quick**. Check that the output still rests at zero. |
| Braking is abrupt | Choose LT Brake and **Smooth**. Check the output at half travel. Adjust the response curve until light pressure is easy to hold. |
| A trigger never reaches 100% | With both triggers released start calibration. Hold both fully down and confirm. Check each separately. Lower **Full input at** only if you still need to reach maximum output sooner. |
| You want to start again | **Reset axis** restores just the selected response. **Reset range** removes both trigger endpoint measurements. **Reset buttons** restores the five shared assignments in 0.5. |

Quick, Linear and Smooth change the response exponent to 0.80, 1.00 and 1.50 respectively. The slider allows 0.50–2.00. The dead zone can be 0–45% and full input 55–100%. The default settings preserve the existing 14% steering and 4% pedal dead zones, full travel and linear response. Changes save automatically on adjustment or slider release. Drift suggestions need confirmation.

The design draws on [EA's per-axis F1 calibration](https://www.ea.com/games/f1/f1-25/accessibility), the [F1 button test](https://simracingsetup.com/ea-sports-f1/f1-25-controller-settings-guide/) and community explanations of steering response in [Assetto Corsa](https://steamcommunity.com/sharedfiles/filedetails/?id=2708874268) and [Competizione](https://steamcommunity.com/sharedfiles/filedetails/?id=3114635318). The ranges and presets above are specific to TrackLab.

## Menu and driving checks

Run the packaged game on Windows with two controllers connected. Test both as the selected pad. Copy the build ID from the start screen. Use **Fn** if needed.

1. Press **A** to skip the film. Move between Hotlap and the library using the D-pad and left stick. A held stick should move focus once. Open settings with **Menu** and return with **B**.
2. Select **Hotlap** with **A**. Switch class with **LB/RB**, rotate the car with the right stick, and toggle AI twice with **Y**. Start with **A** and let the controls settle before driving.
3. Press **Menu** to pause. Select **Pit wall**, press **B** to return to pause and **A** to resume. Check that mouse movement hides the focus outline and the next D-pad press restores it.

For a repeatable simulated check, run `.\tools\preview.ps1 --headless '--' --smoke --gamepad-probe` in PowerShell. A successful run prints `Gamepad probe passed`. Record physical results separately below.

| OS and version | Selected pad model and connection | Name shown in game | Build ID | Step results |
| --- | --- | --- | --- | --- |
| Windows · pad A | | | | |
| Windows · pad B | | | | |

## Checks for each pad

1. **Select and check drift.** Open **F10 → Controller**. Use the device arrows. Only the selected pad should move the meters. Check both steering directions. Measure drift and check the response at rest, half travel and full travel. Under **Buttons → Test buttons** check each assignment and press **B** to end the test.
2. **Calibrate.** Release both triggers and start calibration. Squeeze both fully and confirm. Release them before resuming. **LT Brake** and **RT Throttle** should each sweep from 0% to 100% while the other stays at zero. Set different curves and dead zones on each pad, switch back and check that both keep their own values.
3. **Remap.** Note the original bindings. Click **Pause** and press the **Camera** button. The bindings should swap. Do the same for **Pit request** and **AI / manual**. In 0.5, remap **Ghost** too. Choose **Done** twice. Relaunch with both pads connected and check selection, calibration, dead zone and shared bindings. If Pause is mapped to A or a D-pad direction, that button still selects or moves focus inside the pause screen.
4. **Take over at speed.** Choose **Hotlap** with **AI driver** on. Hold RT as you click **Start hotlap**. Press **F** three times for 8×. Release everything, then try the other pad. The AI should keep driving throughout. On a straight, squeeze the selected RT. Expect immediate throttle and manual control at 1×. Test the swapped buttons and resume.
5. **Use the live panels.** While driving manually, open **F9** and switch to **F7**. Steering and pedals should still respond. Camera and driver buttons should have no effect. The mapped **Pause** should close the panel and pause. Press it again to resume.
6. **Return to AI.** Keep RT held and press **AI / manual**. The AI should stay in control at 1×. Release the controls, then steer to take over again. Repeat the handback with **Tab**. Move the mouse to reveal **Take over** when the AI is driving.
7. **Disconnect.** Resume manual driving. Disconnect the other pad first. Driving should continue. Reconnect it, open **F6** and disconnect the selected pad. Close the mixer with **Esc**. The car should stay paused. Reconnect and confirm the selected device in **F10**. Resume explicitly and check control. Disconnect the selected pad again during a live lap. Expect an immediate pause.
8. **Request a stop.** On a clear lap with no stop already planned, press the remapped **Pit request** button. Verify that the pit request appears and the driver stays the same. The local log should include `Box requested` with `source=pad-button` and the mapped button name.
9. **0.5 handover and ghost.** Check **Pause → Driving controls**. On track, hold **View** to switch drivers once. Release before switching again. Hold **RB** to enable the ghost once and press it again to disable it. Try both while spectating at 8× and driving manually. Toggling Ghost should leave driver and speed unchanged. Try a changing-weather run and check for the fixed-weather explanation. In Pause, RB still navigates and **A** selects Ghost. For a four-button profile that already assigned RB, confirm the previous action keeps RB and Ghost uses the available button. Record physical tests in [#195 P04, P09 and P34](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195).

TrackLab distinguishes identical models by their order among connected pads of that model. Keep the connection order consistent. If Windows reorders identical pads, confirm the selection and meter readings in F10 before resuming. When the game is waiting for a missing second pad, use the device arrows to select the first one explicitly.

## Record actual results

Mark each step pass, fail or untested. Note meter ranges, dead zone, button swap, speed and driver after handoff, and whether each disconnect paused the car. For failures, include circuit, car, steps to reproduce and the **F8** marker number from **F9**. Restore your settings after testing.

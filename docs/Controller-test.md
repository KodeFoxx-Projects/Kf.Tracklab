# TrackLab 0.3 Windows controller test · [#66](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/66)

Run the packaged game on Windows with two controllers connected. Test both as the selected pad. Copy the build ID from the start screen. Use **Fn** if needed.

## Menu and driving checks from the 0.2 gamepad preview

1. Press **A** to skip the film. Move between Hotlap and the library using the D-pad and left stick. A held stick should move focus once. Open settings with **Menu** and return with **B**.
2. Select **Hotlap** with **A**. Switch class with **LB/RB**, rotate the car with the right stick, and toggle AI twice with **Y**. Start with **A** and let the controls settle before driving.
3. Press **Menu** to pause. Select **Pit wall**, press **B** to return to pause and **A** to resume. Check that mouse movement hides the focus outline and the next D-pad press restores it.

For a repeatable simulated check, run `.\tools\preview.ps1 --headless '--' --smoke --gamepad-probe` in PowerShell. A successful run prints `Gamepad probe passed`. Record physical results separately below.

| OS and version | Selected pad model and connection | Name shown in game | Build ID | Step results |
| --- | --- | --- | --- | --- |
| Windows · pad A | | | | |
| Windows · pad B | | | | |

## Checks for each pad

1. **Select and check drift.** Open **F10 → Race & captions → Controller setup**. Use the device arrows. Only the selected pad should move the meters. Check **Steering** in both directions. Note any drift at rest and the **Stick dead zone** that clears it.
2. **Calibrate.** Activate **Release both triggers, then calibrate** with both released. Squeeze both fully and select **Hold both fully and confirm**. Release them before resuming. **LT Brake** and **RT Gas** should each sweep from 0% to 100% while the other stays at zero. Set different dead zones on each pad, switch back and check that both keep their own values.
3. **Remap.** Note the original bindings. Click **Pause** and press the **Camera** button. The bindings should swap. Do the same for **Pit request** and **AI / manual**. Choose **Done** twice. Relaunch with both pads connected and check selection, calibration, dead zone and bindings. The four button bindings are shared. If Pause is mapped to A or a D-pad direction, that button still selects or moves focus inside the pause screen.
4. **Take over at speed.** Choose **Hotlap** with **AI driver** on. Hold RT as you click **Start hotlap**. Press **F** three times for 8×. Release everything, then try the other pad. The AI should keep driving throughout. On a straight, squeeze the selected RT. Expect immediate throttle and manual control at 1×. Test the swapped buttons and resume.
5. **Use the live panels.** While driving manually, open **F9** and switch to **F7**. Steering and pedals should still respond. Camera and driver buttons should have no effect. The mapped **Pause** should close the panel and pause. Press it again to resume.
6. **Return to AI.** Keep RT held and press **AI / manual**. The AI should stay in control at 1×. Release the controls, then steer to take over again. Repeat the handback with **Tab**. Move the mouse to reveal **Take over** when the AI is driving.
7. **Disconnect.** Resume manual driving. Disconnect the other pad first. Driving should continue. Reconnect it, open **F6** and disconnect the selected pad. Close the mixer with **Esc**. The car should stay paused. Reconnect and confirm the selected device in **F10**. Resume explicitly and check control. Disconnect the selected pad again during a live lap. Expect an immediate pause.
8. **Request a stop.** On a clear lap with no stop already planned, press the remapped **Pit request** button. Verify that the pit request appears and the driver stays the same. The local log should include `Box requested` with `source=pad-button` and the mapped button name.

TrackLab distinguishes identical models by their order among connected pads of that model. Keep the connection order consistent. If Windows reorders identical pads, confirm the selection and meter readings in F10 before resuming. When the game is waiting for a missing second pad, use the device arrows to select the first one explicitly.

## Record actual results

Mark each step pass, fail or untested. Note meter ranges, dead zone, button swap, speed and driver after handoff, and whether each disconnect paused the car. For failures, include circuit, car, steps to reproduce and the **F8** marker number from **F9**. Restore your settings after testing.

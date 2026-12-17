# Xbox controllers on Mac · TrackLab 0.3 preview

You need the extracted **TrackLab.app** and a Bluetooth Xbox controller. The universal app includes the game engine and .NET runtime for Intel and Apple silicon. [Godot uses SDL 3 for controller input](https://docs.godotengine.org/en/stable/tutorials/inputs/controllers_gamepads_joysticks.html). You can play without installing a separate driver, SDL, Steam or development tools.

## Pair and drive

1. Check the controller model. [Apple lists](https://support.apple.com/en-us/111101) Xbox Series X and S, Bluetooth model 1708, Elite Series 2 and Adaptive Controller. Older Xbox pads without Bluetooth cannot use this pairing method.
2. Press the Xbox button to power on. Hold the small pairing button until the light flashes quickly. On the Mac, open **System Settings → Bluetooth**, find the controller and click **Connect**.
3. Open TrackLab and press **A** to skip the film. On the start screen press **Menu** to open settings, then choose **Controller → Test & tune**. The keyboard shortcut for settings is **F10** or **Fn + F10**.
4. Select the controller with the device arrows. Look for **Standard mapping** or the saved trigger ranges. If TrackLab shows **Check device mapping**, verify all three meters before driving.
5. Check that the left stick steers in both directions and returns to zero. Test **LT** for brake and **RT** for gas separately. Each should move smoothly from 0% to 100% while the other stays at zero. If needed, start calibration with both triggers released, then hold both fully down for the second click.
6. Return to the start screen. Select **Hotlap** with **A**, leave the AI on and start the run. Release both triggers and center the stick. Steer or squeeze RT to take over at 1×. **View** (two overlapping squares) or **Tab** hands back to the AI. **Menu** pauses, **Y** changes camera and **X** requests a pit stop.

## If something feels wrong

- If macOS cannot see the controller, check the batteries, disconnect it from the previous PC or console, and pair again. See [Apple's troubleshooting steps](https://support.apple.com/en-us/111099) and the [Xbox firmware guidance linked by Apple](https://support.apple.com/en-us/111101).
- If buttons behave differently, check **System Settings → Game Controllers** on macOS Ventura or later for custom mappings. In TrackLab, try **Buttons → Test buttons** or **Reset buttons**. Use **Menu** for the game menu. macOS can reserve the Xbox logo button for system actions.
- If steering drifts, choose **Steering → Measure drift** and review the suggestion. The [tuning guide](Controller-test.md) explains the live response graph. If you have two identical pads or change from Bluetooth to USB, use the device arrows to confirm the right one moves the meters.

## Physical test for this preview

The automated checks simulate controller input. A real Mac and pad are still needed to verify Bluetooth discovery, trigger travel and reconnects. Try connecting before launch and again while playing. Disconnect during manual driving and check that the car pauses. Reconnect, release the controls, confirm the selected device, then resume explicitly. Relaunch and verify your saved settings.

For a bug report, include the build ID, macOS version, Intel or Apple silicon, controller model, device name shown in TrackLab, meter ranges and the step that failed.

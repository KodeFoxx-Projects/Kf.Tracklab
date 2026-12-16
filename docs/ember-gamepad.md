# Xbox input in TrackLab 0.3 and Ember

[Ember 0.4 beta](https://github.com/KodeFoxx-Projects/Ember/blob/v0.4-beta.20261215-1416/game/Ember.csproj) and [TrackLab](../Kf.TrackLab.csproj) both use Godot .NET 4.8. [Godot uses SDL 3 for desktop controller input](https://docs.godotengine.org/en/stable/tutorials/inputs/controllers_gamepads_joysticks.html). Keep the same Godot button and axis names on Windows and macOS. Pair a [supported Xbox controller](https://support.apple.com/en-us/111101) through Bluetooth before testing the Mac apps.

| Ember implementation | TrackLab decision |
| --- | --- |
| [SetupGamepad and OnJoyConnectionChanged](https://github.com/KodeFoxx-Projects/Ember/blob/v0.4-beta.20261215-1416/game/Source/Gamepad.cs#L19-L55) find connected pads, clear held inputs and allow another pad to take over. | [Controller.cs](../Editor/Controller.cs) keeps the selected driver in control. Disconnecting their pad pauses manual driving. A second pad must never inherit the throttle. |
| [GamepadButton](https://github.com/KodeFoxx-Projects/Ember/blob/v0.4-beta.20261215-1416/game/Source/Gamepad.cs#L104-L151) routes button presses by screen. | [PadMenu.cs](../Editor/PadMenu.cs) keeps focus local to the current screen. Check **A** to confirm and **B** to return. On track, **Menu** maps to `Start` and **View** to `Back` by default. |
| [PollGamepad](https://github.com/KodeFoxx-Projects/Ember/blob/v0.4-beta.20261215-1416/game/Source/Gamepad.cs#L221-L236) reads both sticks and triggers and uses thresholds for actions. | [Driving.cs](../Editor/Driving.cs) needs continuous steering, brake and throttle. Verify half pressure on each trigger independently and check neutral before taking control from the AI. |

## Compare the two Mac builds

Use the same controller, connection and macOS version for both games. Connect while playing, switch to the mouse, return to the pad, then disconnect during motion. In Ember the fox should stop. In TrackLab the car should pause and wait for an explicit resume. Repeat with USB if supported and log it separately.

Record the build IDs and the first step where behavior differs. If both apps miss the device, check pairing and firmware first. If only TrackLab fails, inspect device selection, bindings and the live trigger meters before changing the mapping. [Ember's hardware test](https://github.com/KodeFoxx-Projects/Ember/issues/7) and [TrackLab's Mac test](mac-gamepad.md) need separate results from real controllers.

# Desktop interaction checklist

Use this review for every TrackLab release. Start from the player’s task, then verify the route into it and the route back. Run the same task on Windows and macOS. Target desktop controls only.

## Visibility on the road

While driving, keep corner entries, braking markers and other cars visible. Use compact translucent backgrounds at the edges for lap times, standings, speed, FPS, diagnostics and secondary hints. Keep text, flags and gear indicators solid. Leave stronger contrast behind urgent warnings, confirmations and menus. Check an actual dry grid and a wet lap in motion with the timing tower, FPS and each diagnostic page visible together. Repeat in test drive and after changing cameras. Check that the time is still readable across road markings, spray and shadows.

## Before changing a screen

1. List the current actions, game systems, shortcuts, saved values and information that the screen exposes. Preserve them in the new design. Give each moved control a clear destination.
2. Put the main action in a stable place. Use short visible labels and show which class, layout, driver or piece of equipment will change. Differentiate selection, focus and hover with more than colour alone.
3. Put large collections into groups or pages. Keep the current value visible. Make the next and previous pages reachable without gestures. Provide feedback when a value changes and explain why an unavailable action is disabled.

## Verify the interaction

| Input | Try this with the other devices idle |
|---|---|
| Keyboard | Use Tab and Shift+Tab, arrows, Enter and Escape. Open a dropdown, reach its last option, select it, reopen it and cancel. Check text fields and shortcuts separately. |
| Gamepad | Use the D-pad and stick, confirm and Back, then any labelled shoulder shortcuts. Test a disconnect and a held input during a page change. Verify there is a way out of every submenu. |
| Mouse | Check the whole visible hit area, wheel scrolling, selection and clear or reset. Reach every command without a keyboard shortcut. |
| Trackpad | Click, scroll in both directions and drag where supported. Verify a small gesture moves one selection or page and leaves any underlying canvas still. Try the visible controls without scrolling. |
| Mixed | Change input mid-menu. Verify focus follows the current device, hints stay relevant, and the next confirm acts exactly once. |

A modal takes priority over the screen behind it. Back closes one level and returns focus to the control that opened it. Test cancel and confirm from the first and last item, including with a long name. On reopening a saved game, verify that each selection belongs to the correct car, circuit or profile.

## Every release candidate

- [ ] Walk the main menu, designer, library, setup, livery studio, settings, hotlap, pause, recovery, telemetry, logbook and exit. Check the original actions against the inventory and preserve the underlying simulation behaviour.
- [ ] Inspect 960 × 600, fullscreen, wide windows and high display scaling. Use a dark and a light theme. Check clipping, contrast, readable focus, labels, units and status feedback.
- [ ] Repeat changed flows with all four inputs. Check Back, cancellation, switching, focus loss and reopening. Include a physical Windows controller pass and a Mac trackpad pass when those devices are available.
- [ ] Run the automated navigation, gamepad and workshop checks. Record the build ID, platform, input, screen size, tested path and any unresolved result in that release’s test issue. Keep simulated and physical checks distinct.
- [ ] Check that scrolling, dropdowns, live previews and transitions remain responsive, and that lowering 3D quality preserves text and controls.

Any outstanding item needs an owner and an issue link. Never mark a physical test as passed from an automated input event.

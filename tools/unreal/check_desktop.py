"""Replay desktop keyboard and simulated gamepad input in isolated Unreal sessions.

Requires a development TrackLabEditor build, prepared Indy and GT assets,
UE_ROOT and Pillow. Use --size 1440x900 for the larger desktop check.
Use --input road for only the simulated gamepad road-editing check.
Use --profiles for a separate driver naming, settings and paint round trip.
Use --review to compare wet live and recorded cameras either side of a cut.
"""
import argparse
import configparser
import json
import math
import os
from pathlib import Path
import re
import socket
from statistics import median
import subprocess
import sys
import tempfile

from PIL import Image, ImageChops, ImageStat

from drive import PROJECT, RANGE, run


# Unreal consumes one Defer per frame. Give each key a separate release frame
# so the same command line exercises presses, held controls and modifiers.
THEMES = (
    (20, "shot"), (25, "T"), (33, "shot"), (38, "T"), (46, "shot"),
    (51, "T"), (59, "shot"), (64, "T"), (72, "shot"),
    (78, "F4"), (116, "shot"), (122, "V"), (145, "shot"),
    (151, "V"), (174, "shot"), (186, "Quit"),
)
EDIT = (
    (8, "F4"), (18, "shot"), (21, "Down"), (26, "Right"),
    (31, "LeftControl", 37), (33, "S"), (42, "shot"),
    (45, "F5"), (51, "W", 83), (80, "shot"), (87, "Escape"), (94, "shot"),
    (98, "LeftControl", 104), (100, "O"), (109, "shot"),
    (113, "Enter"), (121, "shot"), (133, "Quit"),
)
PAD_EDIT = (
    (8, "Gamepad_Special_Right"), (15, "Gamepad_LeftX axis 0.9 7"), (25, "shot"),
    (29, "Gamepad_FaceButton_Right"), (34, "Gamepad_Special_Left"), (42, "shot"),
    (47, "Gamepad_Special_Right"), (54, "Gamepad_FaceButton_Right", 79), (76, "shot"),
    (82, "Gamepad_Special_Right"), (90, "shot"), (94, "Gamepad_FaceButton_Right"),
    (101, "shot"), (111, "Quit"),
)
# In Road, X outside Timing must never delete a point. Preserve a local
# width while changing the default, snap the line and bank the next point.
PAD_ROAD = (
    (4, "Gamepad_Special_Left"), (7, "shot"), (8, "Gamepad_RightThumbstick"),
    (10, "Gamepad_FaceButton_Left"), (11, "Gamepad_DPad_Down"),
    (12, "Gamepad_LeftTriggerAxis axis 0.9 4"), (14, "Gamepad_DPad_Right"),
    (16, "Gamepad_DPad_Up"), (18, "Gamepad_DPad_Right"), (20, "Gamepad_DPad_Down"), (22, "shot"),
    (23, "Gamepad_RightShoulder"), (24, "Gamepad_DPad_Down"), (26, "Gamepad_FaceButton_Left"),
    (27, "Gamepad_DPad_Down"), (29, "Gamepad_DPad_Right"), (31, "shot"),
    (32, "LeftControl", 35), (33, "S"),
    # Y resets banking, timing and local width. B returns to Design before exiting.
    (36, "Gamepad_FaceButton_Top"), (37, "Gamepad_DPad_Up"), (39, "Gamepad_FaceButton_Top"),
    (40, "Gamepad_DPad_Up"), (42, "Gamepad_LeftShoulder"), (43, "Gamepad_FaceButton_Top"),
    (45, "Gamepad_FaceButton_Right"), (47, "shot"), (48, "LeftControl", 51), (49, "S"),
    (52, "Gamepad_FaceButton_Right"), (58, "shot"), (62, "Quit"),
)
PAD_DRIVE = (
    (8, "Gamepad_FaceButton_Bottom"), (14, "Gamepad_RightTriggerAxis axis 0.8 26"), (36, "shot"),
    (43, "Gamepad_LeftTriggerAxis axis 0.95 20"), (59, "shot"),
    (66, "Gamepad_RightTriggerAxis axis 0.95 24"), (86, "shot"), (91, "disconnect"),
    # Reconnect with the throttle held. It must stay inactive until first released.
    (93, "reconnect"), (94, "Gamepad_RightTriggerAxis axis 0.95 39"), (98, "shot"),
    (102, "Gamepad_Special_Right"), (111, "shot"), (129, "shot"),
    (139, "Gamepad_RightTriggerAxis axis 0.95 22"), (157, "shot"), (167, "Quit"),
)
# Hold the same throttle and use Y to reset the GT to the same starting
# state before each full-lock pass. The range has a level, straight launch.
STEERING = (
    (8, "Gamepad_FaceButton_Bottom"), (14, "Gamepad_RightTriggerAxis axis 0.65 220"), (24, "shot"),
    (27, "Gamepad_LeftX axis 0.10 16"), (39, "shot"),
    (45, "Gamepad_LeftX axis 0.20 20"), (60, "shot"),
    (68, "Gamepad_FaceButton_Top"), (84, "Gamepad_LeftX axis -1 32"), (111, "shot"), (144, "shot"),
    (150, "Gamepad_FaceButton_Top"), (166, "Gamepad_LeftX axis 1 32"), (193, "shot"), (226, "shot"),
    (236, "Quit"),
)
# Watch Indy at 30 Hz, switch from front to TV, end the run and review it.
# The first recorded pose follows Enter by one frame, so the two playback
# captures are offset by 79 - 17 - 1 frames from the live captures.
# First rain on a fresh material map used to replace the GT with a checkerboard.
WET_PAINT = (
    (4, "SpaceBar", 146), (24, "shot"), (27, "V"), (83, "shot"),
    (86, "V"), (144, "shot"), (149, "Quit"),
)

REVIEW = (
    (5, "Down"), (8, "Down"), (11, "Down"), (14, "Down"), (17, "Enter"),
    (22, "C"), (35, "shot"), (38, "C"), (49, "shot"), (52, "Escape"),
    (55, "Down"), (58, "Down"), (61, "Down"), (64, "Down"), (67, "Enter"),
    (70, "Down"), (73, "Enter"), (76, "Up"), (79, "Enter"),
    (96, "shot"), (110, "shot"), (115, "Quit"),
)
# F2 used to force the unlit view even while renaming. Save A by keyboard
# and I by pad, then cancel a second edit of each before restarting.
NAMES = (
    (5, "T"), (8, "Up"), (11, "Enter"), (14, "shot"), (17, "F2"), (20, "Enter"),
    (23, "shot"), (26, "F2"), (29, "Right"), (32, "Gamepad_FaceButton_Left"),
    (35, "Gamepad_DPad_Down"), (38, "Gamepad_FaceButton_Bottom"), (41, "Gamepad_Special_Right"),
    (44, "shot"), (47, "Gamepad_FaceButton_Left"), (50, "Gamepad_FaceButton_Bottom"),
    (53, "Gamepad_FaceButton_Right"), (56, "Left"), (59, "F2"), (62, "BackSpace"),
    (65, "Escape"), (68, "shot"), (74, "Quit"),
)
# Keep the same isolated UserDir across restarts. First attempt to switch
# while a track is dirty, then save it and switch. Customize the Indy Speedway
# design, reload it, preview a different colour by pad and cancel.
DRIVERS = (
    (8, "M"), (11, "LeftBracket"), (14, "F4"), (19, "Down"), (22, "Right"), (25, "F4"),
    (28, "Up"), (31, "Enter"), (33, "shot"), (34, "Right"), (37, "Enter"), (40, "shot"), (43, "Enter"), (46, "shot"),
    (49, "F4"), (54, "LeftControl", 59), (56, "S"), (61, "F4"), (64, "Up"), (67, "Enter"),
    (70, "Right"), (73, "Enter"), (76, "Enter"), (79, "shot"), (85, "Quit"),
)
DESIGN = (
    (5, "shot"), (8, "T"), (11, "T"), (14, "Up"), (17, "Up"), (20, "Up"), (23, "Up"), (26, "Enter"),
    (29, "Down"), (32, "PageDown"), (35, "shot"), (38, "C"), (41, "PageDown"), (44, "Down"),
    (47, "Down"), (50, "Right"), (53, "Down"), (56, "Right"), (59, "shot"), (62, "Down"), (65, "Down"),
    (68, "Down"), (71, "Enter"), (74, "shot"), (77, "Enter"), (80, "shot"), (86, "Quit"),
)
RESTORE = (
    (5, "Up"), (8, "Up"), (11, "Up"), (14, "Up"), (17, "Enter"), (20, "shot"),
    (23, "Gamepad_FaceButton_Left"), (26, "Gamepad_DPad_Down"), (29, "Gamepad_DPad_Down"),
    (32, "Gamepad_DPad_Down"), (35, "shot"), (38, "Gamepad_DPad_Right"), (41, "shot"),
    (44, "Gamepad_FaceButton_Right"), (47, "Gamepad_FaceButton_Right"), (50, "Down"), (53, "Down"),
    (56, "Down"), (59, "Enter"), (62, "Left"), (65, "Enter"), (68, "Enter"), (71, "shot"), (77, "Quit"),
)


def commands(sequence):
    events = []
    for frame, key, *release in sequence:
        events.append((frame, "Quit" if key == "Quit" else f"TrackTest {key}"))
        if key not in ("Quit", "shot", "disconnect", "reconnect") and " axis " not in key:
            events.append((release[0] if release else frame+2, f"TrackTest {key} up"))
    return ",".join("Defer "*frame + action for frame, action in sorted(events))


def check(ok, reason):
    if not ok:
        raise SystemExit(reason)


def read_frames(files, count, size):
    check(len(files) == count, f"Expected {count} PNG captures, found {len(files)}")
    frames = []
    for path in files:
        with Image.open(path) as image:
            check(image.format == "PNG" and image.size == size, f"Unexpected image size or format in {path.name}")
            thumb = image.convert("RGB").resize((160, 100))
        check(ImageStat.Stat(thumb.convert("L")).stddev[0] > 4., f"Empty or flat capture in {path.name}")
        frames.append(thumb)
    return frames


def difference(a, b):
    return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean)/3.


def verify_wet_paint(frames):
    # A patch of stock indigo bonnet in the fixed front three-quarter view.
    # Grey fallback tiles lose the blue channel advantage even under rain fog.
    colours = [ImageStat.Stat(frame.crop((46, 50, 66, 56))).median for frame in frames]
    dry, wet, restored = [b - r for r, _, b in colours]
    print("Bonnet median RGB (dry, rain, drained)", colours)
    check(wet > 4 and min(dry, restored) > wet + 12,
          "Expected stock paint through first rain and recovery after drying")


def verify_review(frames):
    # Exclude HUDs on both views. Select quiet midtones on the live image
    # only, so clipping in playback cannot exclude a washed-out patch.
    # The right-hand map, rival, G-force and tyre panels start near x=129.
    scene = [image.crop((42, 18, 122, 72)) for image in frames]
    for i, name in enumerate(("front", "TV")):
        live, replay = scene[i], scene[i+2]
        a, b = live.convert("L"), replay.convert("L")
        shifts = []
        for y in range(0, 54, 9):
            for x in range(0, 80, 8):
                box = x, y, x+8, y+9
                patch = ImageStat.Stat(a.crop(box))
                if 18 <= patch.mean[0] <= 225 and patch.stddev[0] <= 28:
                    shifts.append(ImageStat.Stat(b.crop(box)).mean[0]-patch.mean[0])
        check(len(shifts) >= 12, f"Insufficient midtones in {name} view")
        bias = median(shifts)
        print(f"{name} replay minus live luma {bias:+.2f}/255 over {len(shifts)} patches")
        check(abs(bias) <= 16, f"{name} replay exposure differs by more than 16/255")
        check(difference(live, replay) < difference(scene[1-i], replay), f"Missing {name} camera cut")


def verify_steering(output, rows):
    results = re.findall(r"InputProbe key=shot [^\r\n]*?stick=([-\d.]+) rack=([-\d.]+) "
                         r"limit=([-\d.]+) yaw=([-\d.]+)", output)
    check(len(results) == len(rows), "Missing steering measurements. Rebuild the development editor.")
    stick, rack, limit, yaw = zip(*(map(float, result) for result in results))
    y = [float(row[3]) for row in rows]
    for i, expected in enumerate((0., .1, .2, -1., 0., 1., 0.)):
        check(abs(stick[i]-expected) < .005, f"Stick {expected} reached the controller as {stick[i]} at frame {i}")
        check(0. < limit[i] < 1., f"Invalid steering limit at frame {i}")
    response = [value / maximum for value, maximum in zip(rack, limit)]
    check(all(abs(rack[i]) < .0001 and abs(yaw[i]) < .0001 and abs(y[i]) < .001 for i in (0, 1)),
          "The GT steered at neutral or inside the 12% stick dead zone")
    check(.075 < response[2] < .11 and yaw[2] > .002, "20% stick did not give a small proportional response")
    for i, sign in ((3, -1), (5, 1)):
        # The steering rack has a finite slew rate while the speed-dependent limit falls.
        check(.94 < sign*response[i] < 1.08 and sign*yaw[i] > .07 and sign*y[i] > .1,
              f"Full stick did not steer the GT toward the requested side at frame {i}")
        check(abs(response[i+1]) < .01, f"Rack failed to recenter after frame {i}")
    check(abs(y[4]+y[6]) < .08 and abs(yaw[4]+yaw[6]) < .025, "Left and right turns did not mirror")
    print("Range stick / rack (rad) / yaw (rad) / offset (m)",
          *(f"{s:+.2f}/{r:+.5f}/{a:+.5f}/{d:+.3f}" for s, r, a, d in zip(stick, rack, yaw, y)))


def read_log(log):
    output = log.read_text(encoding="utf-8-sig", errors="replace")
    check(not re.search(r": (?:Fatal|Error):|Fatal error:|Ensure condition failed|Assertion failed|"
                        r"Failed to compile Material|Command not recognized:.*TrackTest", output, re.I),
          "Unreal reported an error. Inspect the isolated log.")
    return output


def verify(profile, log, sequence, size):
    output = read_log(log)
    rows = re.findall(r"InputProbe key=shot blocked=(\d) speed=([-\d.]+) x=([-\d.]+) y=([-\d.]+) "
                      r"lit=(\d) theme=(-?\d+) pad=(\d) forward=([-\d.]+)", output)
    count = sum(event[1] == "shot" for event in sequence)
    check(len(rows) == count, f"Expected {count} gated shot records, found {len(rows)}")
    frames = read_frames(sorted(profile.rglob("*.png")), count, size)
    if sequence == WET_PAINT:
        check(all(row[0] == "0" and row[4] == "1" and abs(float(row[1])) < .1 for row in rows),
              "Wet paint comparison requires the stationary, lit GT")
        return verify_wet_paint(frames)
    if sequence == REVIEW:
        check([row[0] for row in rows] == ["0", "0", "1", "1"] and all(row[4] == "1" for row in rows)
              and rows[2][1:4] == rows[3][1:4], "Expected two live views followed by frozen simulation")
        return verify_review(frames)
    copies = list(profile.rglob("*.tracklab"))
    gamepad = sequence in (PAD_EDIT, PAD_ROAD, PAD_DRIVE, STEERING)
    for i, (blocked, speed, x, y, lit, theme, pad, forward) in enumerate(rows):
        check(lit == "1", f"Frame {i} left lit rendering")
        check(pad == ("1" if gamepad else "0"), f"Wrong input prompts at frame {i}")
        expected = 1 if sequence == PAD_EDIT else i % 4 if sequence == THEMES and i < 5 else 0
        check(int(theme) == expected, f"Incorrect theme at frame {i}")
        if sequence == STEERING:
            check(blocked == "0" and float(forward) > .3, f"Expected active range drive at frame {i}")
            continue
        if sequence == PAD_DRIVE:
            check(blocked == ("1" if i == 3 else "0"), f"Unexpected drive pause state at frame {i}")
            continue
        moving = sequence in (EDIT, PAD_EDIT) and i == 2
        check(blocked == ("0" if moving else "1"), f"Unexpected control state at frame {i}")
        if moving and gamepad:
            check(float(forward) < -.3, "B failed to reverse during a Workshop test")
        else:
            check(float(speed) > 1. if moving else float(speed) == 0., f"Unexpected vehicle speed at frame {i}")
        if not moving:
            check((x, y) == rows[0][2:4], f"Parked position changed at frame {i}")

    if sequence == PAD_ROAD:
        check(len(copies) == 2, "Expected two saved copies, one after B left Road")
        edited, reset = sorted((json.loads(p.read_text(encoding="utf-8-sig"))["circuit"] for p in copies),
                               key=lambda c: "startDistance" not in c)
        points = edited["points"]
        check([p["radius"] for p in points] == [65, 55, 60, 55, 45, 55], "A road shortcut changed the corners")
        check(math.isclose(edited["width"], 12.1) and points[0].pop("width", None) == 12.01 and
              points[1].pop("banking", None) == .5 and edited.pop("startDistance", 0) > 0,
              "Expected independent width, bank and timing edits")
        check(edited == reset, "Reset should remove just the three overrides")
        design, road, _, returned, menu = (frame.crop((125, 13, 158, 71)) for frame in frames)
        check(difference(design, returned) < difference(design, road) and difference(returned, menu) > 5.,
              "B must return to Design, then close the workshop")
        print("Road editing preserved six corners, point and default widths, reset and two-step Back")
        return
    if sequence != EDIT:
        check(not copies, "An unsaved session created a circuit")
    if sequence == STEERING:
        verify_steering(output, rows)
    elif sequence == PAD_DRIVE:
        gas, brake, speed, paused, resume, held, armed = [float(row[7]) for row in rows]
        check(gas > .5 and brake < gas-.3 and speed > brake+.5, "Expected acceleration, braking and acceleration")
        check(abs(paused-speed) < .9 and paused > .3, "Lost vehicle speed on disconnect")
        check(max(resume, held) <= paused+.15 and held <= resume+.1, "Held throttle leaked through pause")
        check(armed > held+.5, "Throttle failed to re-arm after returning to neutral")
        check(min(difference(frames[2], frames[3]), difference(frames[3], frames[4])) > 5.,
              "Missing visible pause or return to driving")
        print("Simulated RT / LT / RT / disconnect / resume / held / re-armed speeds (m/s)",
              *(row[7] for row in rows))
    elif sequence == PAD_EDIT:
        check(difference(frames[0], frames[1]) > 5., "View did not open the workshop")
        check(difference(frames[3], frames[4]) > 5., "B did not return to the menu")
        check(difference(frames[1], frames[3]) < difference(frames[2], frames[3]),
              "Menu did not restore the design")
        print(f"Simulated stick changed theme once, B reversed at {rows[2][7]} m/s, design and menu restored")
    elif sequence == THEMES:
        check(all(difference(frames[i], frames[i+1]) > 1. for i in range(4)), "Missing visible theme change")
        check(difference(frames[4], frames[5]) > 5., "F4 did not show the workshop")
        tilt = min(difference(frames[5], frames[6]), difference(frames[6], frames[7]))
        check(tilt > 3. and difference(frames[5], frames[7]) < tilt, "V did not switch to 3D and back")
        print("Themes 0 1 2 3 0, workshop plan / 3D / plan, 8 lit captures")
    else:
        check(len(copies) == 1, f"Expected exactly one saved copy, found {len(copies)}")
        circuit = json.loads(copies[0].read_text(encoding="utf-8-sig"))["circuit"]
        points = circuit["points"]
        check(len(points) == 6 and points[0]["radius"] == 66, "Expected first radius to change from 65 to 66 m")
        check(math.dist(tuple(map(float, rows[2][2:4])), tuple(map(float, rows[0][2:4]))) > 1.,
              "F5 did not enter the test circuit")
        modal = min(difference(frames[3], frames[4]), difference(frames[4], frames[5]))
        check(modal > 5. and difference(frames[3], frames[5]) < modal, "Open dialog did not appear and close")
        print(f"Radius 66 m, one saved copy, test speed {rows[2][1]} m/s, parked state restored, 6 lit captures")


def launch(editor, profile, log, sequence, size, persist=False):
    # Keep concurrent developer probes away from an editor's local MCP listener.
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    command = [editor, PROJECT, RANGE, "-game", "-TrackLabUITest", "-TrackLabMenu",
               "-TrackLabRange" if sequence == STEERING else "-TrackLabLayout=Indy",
               "-TrackLabCar=GT", "-unattended", "-RenderOffScreen",
               "-ForceRes", "-windowed", f"-ResX={size[0]}", f"-ResY={size[1]}",
               "-NoScreenMessages", "-NoSound", "-NoSplash", "-NoP4", "-Multiprocess",
               "-NoLiveCoding", "-NoAnalytics", f"-ModelContextProtocolPort={port}", f"-UserDir={profile}", f"-Abslog={log}",
               "-usefixedtimestep", "-fps=30" if sequence == REVIEW else "-fps=60", "-ExecCmds=" + commands(sequence)]
    if sequence == WET_PAINT:
        command.remove("-TrackLabMenu")
        command[command.index("-fps=60")] = "-fps=12"
        command.extend(("-TrackLabCamera=1", "-TrackLabHideFPS", "-TrackLabWildlifeSeed=-50"))
    if sequence == REVIEW:
        command.extend(("-TrackLabRain", "-TrackLabRival", "-TrackLabHideFPS"))
    if persist:
        # UE suppresses INI writes under -Multiprocess unless explicitly enabled.
        command.append("-MultiprocessSaveConfig")
    check(len(subprocess.list2cmdline(command)) < 14000, "Desktop test command exceeds the length budget")
    run(command, log=log)


def check_profiles(editor, size):
    profile = Path(tempfile.mkdtemp(prefix="TrackLab-Drivers-"))
    print("Isolated profile and named captures", profile, flush=True)
    frames = {}
    first, fresh, second, pad = (1, 0, 1, 60), (0, 0, 0, 65), (2, 0, 0, 65), (2, 1, 0, 65)
    typing = (1, 0, 0, 65)
    for sequence, names, expected in (
        (NAMES, ("defaults", "typing", "padname", "named"), [typing, typing, (1, 1, 0, 65), typing]),
        (DRIVERS, ("reloaded", "confirm", "dirty", "switched"), [first, first, first, fresh]),
        (DESIGN, ("restart", "speedway", "custom", "review", "applied"), [fresh, second, second, second, second]),
        (RESTORE, ("restored", "pad", "draft", "original"), [second, pad, pad, first]),
    ):
        before = set(profile.rglob("*.png"))
        log = profile / (names[0] + ".log")
        launch(editor, profile, log, sequence, size, persist=True)
        files = sorted(set(profile.rglob("*.png"))-before)
        for path, name, image in zip(files, names, read_frames(files, len(names), size)):
            frames[name] = image
            path.rename(profile / f"{len(frames):02d}-{name}.png")
        rows = re.findall(r"InputProbe key=shot blocked=1 speed=0\.000 .*?lit=1 theme=(\d+) pad=(\d) "
                          r".*?muted=(\d) volume=(\d+)", read_log(log))
        check([tuple(map(int, row)) for row in rows] == expected,
              f"Unexpected lit mode, drive state, theme, input device or sound settings in {log.name}")
        labels = {p.parent.name: p.read_bytes() for p in profile.rglob("UserData/Driver-*/Name.txt")}
        check(labels == {"Driver-1": b"A", "Driver-2": b"I"}, "UTF-8 driver names changed or crossed slots")
        if sequence == NAMES:
            continue
        active = list(profile.rglob("UserData/Active.txt"))
        driver = "1" if sequence == RESTORE else "2"
        check(len(active) == 1 and active[0].read_text(encoding="utf-8-sig").strip() == driver,
              "Incorrect active driver after exit")
        root = active[0].parent
        tracks = list(profile.rglob("*.tracklab"))
        check(len(tracks) == 1 and tracks[0].parent == root / "Driver-1/Tracks" and
              json.loads(tracks[0].read_text(encoding="utf-8-sig"))["circuit"]["points"][0]["radius"] == 66,
              "The workshop edit did not stay with Driver 1")
        if sequence != DRIVERS:
            config = configparser.ConfigParser(interpolation=None)
            config.read(root / "Driver-2/Preferences.ini", encoding="utf-8-sig")
            check(config.getint("TrackLab.Livery.GT", "DesignId", fallback=None) == 9 and
                  config.getint("TrackLab.Livery.GT", "Number", fallback=None) == 9 and
                  config.getint("TrackLab.Livery.GT.Palette.9", "Scheme", fallback=None) == 6 and
                  config.getint("TrackLab.Livery.GT.Palette.9", "Body", fallback=None) == 0x131627,
                  "Saved Speedway design, number, pattern or paint changed")

    # Broad regions on the normalized 160 x 100 frame avoid font and pixel matching.
    # A cold grey fallback should never differ as much as a deliberate paint change.
    def compare(a, b, region):
        return difference(frames[a].crop(region), frames[b].crop(region))

    menu, body = (4, 7, 56, 94), (64, 30, 154, 70)
    for slot in ((8, 39, 30, 44), (32, 39, 54, 44)):
        changed = compare("defaults", "named", slot)
        check(changed > .25 and compare("named", "reloaded", slot) < changed*.5,
              "Driver label did not change or survive restart and cancellation")
    restored = compare("custom", "pad", body)
    edited = compare("pad", "draft", body)
    print(f"Mean body RGB difference on restart {restored:.2f}, pad colour change {edited:.2f}")
    check(compare("confirm", "dirty", menu) > .15, "No warning after trying to leave an unsaved track")
    check(edited > 5. and restored < edited*.5, "Initial livery differs from reload or pad edit did not repaint")
    print(f"Driver names, settings, workshop guard, paint restart and cancellation passed, {len(frames)} lit captures")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--size", choices=("960x600", "1440x900"), default="960x600")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--input", choices=("all", "keyboard", "gamepad", "road", "steering"), default="all")
    mode.add_argument("--review", action="store_true", help="compare live and replay exposure across a wet TV cut")
    mode.add_argument("--wet-paint", action="store_true", help="check the first dry to wet GT material swap and back")
    mode.add_argument("--profiles", action="store_true", help="check driver isolation and livery reload across restarts")
    args = parser.parse_args()
    size = tuple(map(int, args.size.split("x")))
    check(os.getenv("UE_ROOT"), "Set UE_ROOT to the installation containing Engine.")
    binary = {"win32": "Win64/UnrealEditor-Cmd.exe",
              "darwin": "Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor"}.get(sys.platform)
    check(binary, "Use a Windows or macOS Unreal build.")
    editor = Path(os.environ["UE_ROOT"]) / "Engine/Binaries" / binary
    check(editor.is_file(), "Cannot find the Unreal editor. Check UE_ROOT.")
    if args.profiles:
        check_profiles(editor, size)
        return
    sessions = []
    if args.input in ("all", "keyboard"):
        sessions.extend((("Themes", THEMES), ("Edit", EDIT)))
    if args.input in ("all", "gamepad"):
        sessions.extend((("PadEdit", PAD_EDIT), ("PadDrive", PAD_DRIVE)))
    if args.input in ("all", "gamepad", "road"):
        sessions.append(("PadRoad", PAD_ROAD))
    if args.input in ("all", "steering"):
        sessions.append(("Steering", STEERING))
    if args.review:
        sessions = [("Review", REVIEW)]
    if args.wet_paint:
        sessions = [("WetPaint", WET_PAINT)]
    for label, sequence in sessions:
        profile = Path(tempfile.mkdtemp(prefix=f"TrackLab-Desktop-{label}-"))
        print("Isolated profile", profile, flush=True)
        log = profile / "Desktop.log"
        launch(editor, profile, log, sequence, size)
        verify(profile, log, sequence, size)
    print(f"Desktop checks passed at {args.size}")


if __name__ == "__main__":
    main()

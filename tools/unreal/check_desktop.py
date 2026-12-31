"""Replay the menu and workshop in two disposable offscreen Unreal sessions.

Requires a development TrackLabEditor build, prepared Indy and GT assets,
UE_ROOT and Pillow. Use --size 1440x900 for the larger desktop check.
"""
import argparse
import json
import math
import os
from pathlib import Path
import re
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


def commands(sequence):
    events = []
    for frame, key, *release in sequence:
        events.append((frame, "Quit" if key == "Quit" else f"TrackTest {key}"))
        if key not in ("Quit", "shot"):
            events.append((release[0] if release else frame+2, f"TrackTest {key} up"))
    return ",".join("Defer "*frame + action for frame, action in sorted(events))


def check(ok, reason):
    if not ok:
        raise SystemExit(reason)


def read_frames(profile, count, size):
    files = sorted(profile.rglob("*.png"))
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


def verify(profile, log, sequence, size):
    output = log.read_text(encoding="utf-8-sig", errors="replace")
    check(not re.search(r": (?:Fatal|Error):|Fatal error:|Ensure condition failed|Assertion failed|"
                        r"Failed to compile Material|Command not recognized:.*TrackTest", output, re.I),
          "Unreal reported an error. Inspect the isolated log.")
    rows = re.findall(r"InputProbe key=shot blocked=(\d) speed=([-\d.]+) x=([-\d.]+) y=([-\d.]+) "
                      r"lit=(\d) theme=(-?\d+)", output)
    count = sum(event[1] == "shot" for event in sequence)
    check(len(rows) == count, f"Expected {count} gated shot records, found {len(rows)}")
    frames = read_frames(profile, count, size)
    copies = list(profile.rglob("*.tracklab"))
    for i, (blocked, speed, x, y, lit, theme) in enumerate(rows):
        moving = sequence == EDIT and i == 2
        check(lit == "1", f"Frame {i} left lit rendering")
        check(blocked == ("0" if moving else "1"), f"Unexpected control state at frame {i}")
        check(float(speed) > 1. if moving else float(speed) == 0., f"Unexpected vehicle speed at frame {i}")
        if not moving:
            check((x, y) == rows[0][2:4], f"Parked position changed at frame {i}")
        check(int(theme) == (i % 4 if sequence == THEMES and i < 5 else 0), f"Incorrect theme at frame {i}")

    if sequence == THEMES:
        check(not copies, "Theme switching created a circuit")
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--size", choices=("960x600", "1440x900"), default="960x600")
    args = parser.parse_args()
    size = tuple(map(int, args.size.split("x")))
    check(os.getenv("UE_ROOT"), "Set UE_ROOT to the installation containing Engine.")
    binary = {"win32": "Win64/UnrealEditor-Cmd.exe",
              "darwin": "Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor"}.get(sys.platform)
    check(binary, "Use a Windows or macOS Unreal build.")
    editor = Path(os.environ["UE_ROOT"]) / "Engine/Binaries" / binary
    check(editor.is_file(), "Cannot find the Unreal editor. Check UE_ROOT.")
    for label, sequence in (("Themes", THEMES), ("Edit", EDIT)):
        profile = Path(tempfile.mkdtemp(prefix=f"TrackLab-Desktop-{label}-"))
        print("Isolated profile", profile, flush=True)
        log = profile / "Desktop.log"
        command = [editor, PROJECT, RANGE, "-game", "-TrackLabUITest", "-TrackLabMenu",
                   "-TrackLabLayout=Indy", "-TrackLabCar=GT", "-unattended", "-RenderOffScreen",
                   "-ForceRes", "-windowed", f"-ResX={size[0]}", f"-ResY={size[1]}",
                   "-NoScreenMessages", "-NoSound", "-NoSplash", "-NoP4", "-Multiprocess",
                   "-NoLiveCoding", "-NoAnalytics", f"-UserDir={profile}", f"-Abslog={log}",
                   "-usefixedtimestep", "-fps=60", "-ExecCmds=" + commands(sequence)]
        check(len(subprocess.list2cmdline(command)) < 14000, "Desktop test command exceeds the length budget")
        run(command, log=log)
        verify(profile, log, sequence, size)
    print(f"Desktop checks passed at {args.size}")


if __name__ == "__main__":
    main()

"""Repeat TrackLab's vehicle and intro probes in fresh headless processes (#191, #194)."""
import argparse
from pathlib import Path
import re
import shutil
import tempfile

from check_archives import MESH_WORKLOAD, run_probe, require


PROBES = {
    "vehicle-stress": ("Vehicle stress PASS",),
    "intro-controls": ("Intro controls probe passed",
                       r"pointer, Escape, F6, Space, music gain and persisted mute passed"),
}


def verify(game, project, folder, probe, require_garage_reload=False, mesh_lifetime=False):
    marker, *checks = PROBES[probe]
    args = [f"--{probe}-probe"]
    if mesh_lifetime:
        require(probe == "intro-controls", "Mesh lifetime requires the intro-controls probe")
        args.append("--mesh-lifetime")
        checks.append(MESH_WORKLOAD)
    log, build = run_probe(game, folder, marker, *args, project=project)
    if probe == "vehicle-stress":
        # A legacy player and a current player must each complete their own
        # workload. Mixed or truncated signatures cannot pass as either one.
        lamps = re.findall(r"\b(\d+) vehicle lamp sets\b", log)
        stress = re.findall(r"\bsetups=(\d+) markings=(\d+) wheel repairs=(\d+)\b", log)
        if lamps == ["11"] and stress == [("30", "4710", "30")]:
            print("Vehicle coverage: legacy 5 classes, 11 models")
        elif lamps == ["22"] and stress == [("56", "8792", "56")]:
            print("Vehicle coverage: 7 classes, 22 models")
        elif lamps == ["23"] and stress == [("62", "9734", "62")]:
            print("Vehicle coverage: 8 classes, 23 models")
        else:
            raise ValueError(f"{folder.name} incorrect vehicle workload")
    require(all(re.search(check, log) for check in checks), f"{folder.name} incorrect workload")
    if probe == "intro-controls" and require_garage_reload:
        require("Intro garage reload and replay skip passed" in log,
                f"{folder.name} missing garage reload and replay check")
    return build


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="extracted executable or Godot .NET with --project")
    parser.add_argument("--project", type=Path, help="prebuilt, imported project for the editor host")
    parser.add_argument("--repeat", type=int, default=8, help="cold launches per probe (default 8)")
    parser.add_argument("--probe", choices=PROBES, help="run just one probe")
    parser.add_argument("--require-garage-reload", action="store_true",
                        help="require the 0.5 build 60 intro replay checkpoint")
    parser.add_argument("--mesh-lifetime", action="store_true",
                        help="exercise coachwork uploads under collection pressure during intro-controls")
    args = parser.parse_args()
    if args.mesh_lifetime and args.probe != "intro-controls":
        parser.error("--mesh-lifetime requires --probe intro-controls")
    if args.repeat < 1:
        parser.error("--repeat must be positive")
    game = args.game.resolve()
    project = args.project.resolve() if args.project else None
    if not game.is_file() or (project and not (project/"project.godot").is_file()):
        parser.error("Choose an executable and, for an editor, the TrackLab project folder")

    root = Path(tempfile.mkdtemp(prefix="TrackLab-teardown-")).resolve()
    print(f"Private logs under the system temp folder in {root.name}", flush=True)
    failed = False
    try:
        for probe in ([args.probe] if args.probe else PROBES):
            for n in range(1, args.repeat + 1):
                folder = root/f"{probe}-{n}"
                try:
                    build = verify(game, project, folder, probe, args.require_garage_reload, args.mesh_lifetime)
                except ValueError as exc:
                    failed = True
                    raise SystemExit(str(exc)) from None
                print(f"{probe} {n}/{args.repeat} passed, build {build}, clean exit", flush=True)
    finally:
        if not failed:
            shutil.rmtree(root, ignore_errors=True)


if __name__ == "__main__":
    main()

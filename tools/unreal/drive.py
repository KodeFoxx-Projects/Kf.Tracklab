"""Start the TrackLab Unreal driving scene, or run a repeatable impact probe."""
import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from import_racer import MODELS, PROJECT, ROOT
from inspect_tyre import quality_commands, report_benchmark

HERE = Path(__file__).resolve().parent
RANGE = "/Game/Inspection/Range/DrivingRange"
SCENERY = tuple(name for name in ("Brands", "Pits", "Wildlife", "Crew", "Flatbed") if name in MODELS)
CARS = tuple(name for name in MODELS if name not in SCENERY)


def run(command, timeout=600, log=None):
    flags = subprocess.CREATE_NO_WINDOW if sys.platform == "win32" and timeout else 0
    with subprocess.Popen(command, creationflags=flags) as process:
        print("TrackLab PID", process.pid, command[0], flush=True)
        try:
            code = process.wait(timeout=timeout)
        finally:
            if process.poll() is None:
                process.kill()
                process.wait()
            print("Exited", process.pid, process.returncode, flush=True)
        if code:
            raise SystemExit(f"Command failed with exit {code}. See {log or 'console'}")


def prepare(editor, cars, flags, profile):
    blender = os.getenv("BLENDER_BIN") or shutil.which("blender")
    if not blender or not Path(blender).is_file():
        raise SystemExit("Set BLENDER_BIN to the Blender executable.")
    run([sys.executable, "-B", HERE / "asset-intake.py", "--venue" if "Brands" in cars else "--range", "--fetch"])
    for pool, switches in ((CARS, ("--quarters",)), (SCENERY, ())):
        batch = [model for model in cars if model in pool]
        if not batch:
            continue
        for model in batch:
            run([blender, "--background", "--factory-startup", "--disable-autoexec",
                 "--python-exit-code", "1", "--python", ROOT / "tools/blender/race_export.py",
                 "--", *switches, model])
        run([sys.executable, "-B", HERE / "import_racer.py", *switches, *batch], timeout=len(batch)*480)
    log = profile / "Prepare.log"
    run([editor, PROJECT, *flags, f"-abslog={profile/'Effects.log'}", "-unattended", "-RenderOffScreen", "-AllowCommandletRendering", "-nosound",
         "-EnablePlugins=PythonScriptPlugin", "-run=pythonscript", f"-script={HERE/'effect_materials.py'}"])
    run([editor, PROJECT, *flags, f"-abslog={log}", "-unattended", "-RenderOffScreen", "-AllowCommandletRendering", "-nosound",
         "-EnablePlugins=PythonScriptPlugin", "-run=pythonscript", f"-script={HERE/'driving_range.py'}"], log=log)
    output = log.read_text(encoding="utf-8-sig", errors="replace")
    materials = (profile / "Effects.log").read_text(encoding="utf-8-sig", errors="replace")
    if "Failed to compile Material" in output + materials:
        raise SystemExit("Material compilation failed. Inspect Prepare.log and Effects.log.")
    for effect in ("Rain", "Spark", "Mist", "Chip", "Tread", "Skid", "Transfer", "Livery", "RacePlate", "LensRain", "WetPaint", "WetGlass"):
        if f"TrackLabEffects material /Game/Inspection/Effects/{effect}.{effect}" not in materials:
            raise SystemExit(f"Missing generated effect {effect}. See Effects.log.")
    if "TrackLabRange ready" not in output:
        raise SystemExit("Range generation failed. See the isolated log.")


def report(profile, log, args):
    text = log.read_text(encoding="utf-8-sig", errors="replace")
    impacts = re.findall(r"Display: (TrackLabImpact .+)", text)
    rubs = re.findall(r"Display: (TrackLabRubTrial .+)", text) if args.rub else []
    end = re.search(r"Display: (TrackLabEnd .+)", text)
    laps = re.findall(r"Display: (TrackLabLap .+)", text)
    if args.rub and (not rubs or impacts):
        raise SystemExit("Expected a sliding contact below the damage threshold. Check the isolated log.")
    if args.crest:
        crest = re.findall(r"Display: (TrackLabCrest .+)", text)
        if not crest:
            raise SystemExit("Missing crest telemetry.")
        def value(line, key):
            return float(re.search(fr"{key}=([-0-9.]+)", line)[1])
        peak = max(crest, key=lambda row: value(row, "lift_m"))
        landing = max(crest, key=lambda row: value(row, "landing_mps"))
        print(peak, landing, sep="\n")
        if args.car == "GT" and not args.rain and args.speed in (36., 46.):
            airborne = [row for row in crest if value(row, "lift_m") > 0.]
            if (bool(airborne) != (args.speed == 46.) or impacts or
                    any(value(row, "load_n") for row in airborne) or
                    (airborne and value(landing, "landing_mps") <= 0.)):
                raise SystemExit("Unexpected dry GT crest response.")
    if not end or (args.layout and len(laps) != args.laps) or (not args.layout and not args.crest and not (impacts or rubs)):
        raise SystemExit("Missing lap, impact or incomplete run. Check the isolated log.")
    print(*(laps or rubs or impacts), sep="\n")
    print(end[1])
    traces = re.findall(r"Display: (TrackLabRun .+)", text)
    if traces:
        print(traces[-1])
    if args.capture or args.movie:
        shots = sorted(profile.rglob(f"Range-{args.car}-*.png"))
        if (args.capture and len(shots) != 9) or (args.movie and len(shots) < 60):
            raise SystemExit(f"Incomplete capture ({len(shots)} frames)")
        print("Captured", len(shots), "frames in", shots[0].parent)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--car", choices=CARS, default="GT")
    parser.add_argument("--prepare", action="store_true", help="generate GT, selected car, scene and the required CC0 materials")
    parser.add_argument("--all-cars", action="store_true", help="prepare the entire available fleet")
    parser.add_argument("--camera", choices=("chase", "front", "tv", "hood", "aerial", "cockpit"), default="chase")
    parser.add_argument("--clean", action="store_true", help="hide instruments and FPS for photography")
    parser.add_argument("--diagnostics", action="store_true")
    parser.add_argument("--rain", action="store_true", help="start with wet tyres, spray and a wet surface")
    parser.add_argument("--layout", choices=("Indy","GP"), help="load the shared Brands Hatch venue")
    parser.add_argument("--laps", type=int, default=1, help="timed laps per automated circuit run")
    parser.add_argument("--speed", type=float, help="trial launch speed in m/s (17 by default, 8 for --rub, 43 for --lock-before-impact)")
    parser.add_argument("--crest", action="store_true", help="GP crest at 46 m/s, or --speed 36 for a grounded GT control")
    parser.add_argument("--rub", action="store_true", help="guided tyre-stack side scrape, calibrated for a dry GT")
    parser.add_argument("--strike", choices=("left", "right", "centre", "rear-left", "rear-right"),
                        help="barrier contact in vehicle coordinates, reversing for rear strikes")
    parser.add_argument("--lock-before-impact", action="store_true",
                        help="apply the handbrake for the first 20 m of a rear offset strike")
    parser.add_argument("--repair", action="store_true", help="restore wheel alignment and drive after impact, preserving body damage")
    parser.add_argument("--quality", choices=("epic","high","balanced"))
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--trial", action="store_true", help="start with an offset barrier strike, then take control")
    mode.add_argument("--capture", action="store_true", help="nine fixed-step frames, including approach and recovery")
    mode.add_argument("--trace", action="store_true", help="headless fixed-step probe")
    mode.add_argument("--movie", action="store_true", help="save a PNG sequence at 60 simulation frames per second")
    mode.add_argument("--benchmark", action="store_true", help="time the driving scene without screenshot stalls")
    args = parser.parse_args()
    if args.speed is None:
        args.speed = 46. if args.crest else 8. if args.rub else 43. if args.lock_before_impact else 17.
    if args.crest and (args.rub or args.layout or args.repair or args.strike or args.benchmark):
        parser.error("--crest selects its own GP launch and cannot be combined with range or benchmark modes.")
    if args.rub and (args.layout or args.strike not in (None, "left", "right")):
        parser.error("--rub uses the range and accepts --strike left or right.")
    if args.layout and args.repair:
        parser.error("Use --repair on the driving range.")
    if args.layout and args.movie:
        parser.error("Full lap movies require a separate recording. Use --capture for representative frames.")
    if not 1 <= args.laps <= 100:
        parser.error("Choose between one and 100 laps.")
    automatic = args.capture or args.movie or args.trace or args.benchmark
    if args.lock_before_impact and args.strike not in ("rear-left", "rear-right"):
        parser.error("--lock-before-impact requires --strike rear-left or rear-right.")
    if args.strike and (args.layout or not (args.trial or args.rub or automatic)):
        parser.error("--strike requires a driving range trial")
    if args.repair and not (args.trial or automatic):
        parser.error("--repair requires a trial")
    if not 4 <= args.speed <= 65:
        parser.error("Choose a launch speed between 4 and 65 m/s.")
    if not os.getenv("UE_ROOT"):
        parser.error("Set UE_ROOT to the installation containing Engine.")
    binaries = Path(os.environ["UE_ROOT"]) / "Engine/Binaries"
    if sys.platform == "win32":
        editor = binaries / "Win64/UnrealEditor.exe"
        commandlet = binaries / "Win64/UnrealEditor-Cmd.exe"
    elif sys.platform == "darwin":
        editor = commandlet = binaries / "Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor"
    else:
        parser.error("Use a Windows or macOS Unreal build.")
    if not editor.is_file() or not commandlet.is_file():
        parser.error("Check UE_ROOT and install the Unreal editor.")
    profile = Path(tempfile.mkdtemp(prefix="TrackLab-Drive-"))
    print("Isolated profile", profile, flush=True)
    flags = [f"-UserDir={profile}", "-NoAnalytics", "-NoLiveCoding", "-nop4", "-nosplash"]
    if args.prepare or args.all_cars:
        from prepare_radio import prepare as prepare_radio
        prepare_radio(PROJECT.parent.parent)
        models = CARS if args.all_cars else tuple(dict.fromkeys(("GT",args.car)))
        prepare(commandlet, models + (SCENERY if args.layout or args.all_cars else ()), flags, profile)
    content = PROJECT.parent / "Content/Inspection"
    if not (content / "Range/DrivingRange.umap").is_file() or not all(
            (content / "Racers" / name / "pivots.csv").is_file() for name in ("GT",args.car)):
        parser.error("Generate content first with --prepare or --all-cars.")
    log = profile / "Drive.log"
    camera = ("chase", "front", "tv", "hood", "aerial", "cockpit").index(args.camera)
    flags.extend([f"-abslog={log}", f"-TrackLabCar={args.car}", f"-TrackLabCamera={camera}"])
    if args.clean or (automatic and not args.benchmark):
        flags.append("-TrackLabHideFPS")
    if args.clean:
        flags.append("-TrackLabClean")
    if args.diagnostics:
        flags.append("-TrackLabDiagnostics")
    if args.layout:
        flags.extend([f"-TrackLabLayout={args.layout}", f"-TrackLabLaps={args.laps}"])
    elif not args.crest:
        flags.append("-TrackLabRange")
    if args.rain:
        flags.append("-TrackLabRain")
    if args.strike:
        flags.append(f"-TrackLabStrike={args.strike}")
    if args.lock_before_impact:
        flags.append("-TrackLabLockBeforeImpact")
    if args.trial or args.rub or args.crest or automatic:
        trial = "crest" if args.crest else "lap" if args.layout else "rub" if args.rub else "offset"
        flags.extend([f"-TrackLabTrial={trial}", f"-TrackLabSpeed={args.speed}"])
    if args.repair:
        flags.append("-TrackLabRepairControl")
    if automatic:
        flags.extend(["-NullRHI" if args.trace else "-RenderOffScreen", "-ForceRes", "-NoScreenMessages",
                      "-nosound", "-unattended"])
        if args.benchmark:
            flags.extend(["-TrackLabBenchmark", f"-TrackLabQuality={args.quality or 'epic'}"])
            if not args.quality:
                flags.append("-TrackLabAuto")
        else:
            flags.extend(["-usefixedtimestep", "-fps=60", "-TrackLabTrace" if args.trace else
                          "-TrackLabMovie" if args.movie else "-TrackLabShots"])
    if args.quality and not args.benchmark:
        flags.append("-ExecCmds=" + ",".join(quality_commands(args.quality)))
    width, height = (1920,1080) if args.benchmark else (1440,900)
    run([commandlet if automatic else editor, PROJECT, RANGE, "-game", *flags, "-windowed",
         f"-ResX={width}", f"-ResY={height}"], timeout=(600*args.laps if automatic else None), log=log)
    if args.benchmark:
        report_benchmark(log, f"Brands Hatch {args.layout}" if args.layout else "Driving range")
    elif automatic:
        report(profile, log, args)


if __name__ == "__main__":
    main()

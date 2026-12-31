"""Launch the isolated Unreal tyre fixture. Run after building TrackLabEditor."""
import argparse
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

PROJECT = Path(__file__).resolve().parents[2] / "Unreal" / "TrackLab.uproject"
MAP = "/Game/Inspection/Tyre/TyreInspection"
GROUPS = ("ViewDistance", "AntiAliasing", "Shadow", "GlobalIllumination", "Reflection",
          "PostProcess", "Texture", "Effects", "Foliage", "Shading", "Landscape")


def quality_commands(quality):
    # Individual console overrides stay in this process only.
    level = {"epic": 3, "high": 2, "balanced": 1}[quality]
    commands = [f"sg.{group}Quality {max(level, 2) if group == 'Texture' else level}"
                for group in GROUPS]
    return [*commands, "r.AntiAliasingMethod 4", "r.ScreenPercentage 85" if quality == "balanced"
            else "r.ScreenPercentage 100"]


def report_benchmark(log, scene="Tyre studio"):
    text = log.read_text(encoding="utf-8-sig", errors="replace") if log.is_file() else ""
    trials = list(re.finditer(
        r"TrackLabBenchmark samples=\d+ seconds=[\d.]+ fps=[\d.]+ p50_ms=[\d.]+ p95_ms=[\d.]+ "
        r"p99_ms=[\d.]+ gpu_p95_ms=([\d.]+) over20=\d+ quality=(epic|high|balanced) passed=([01])\b", text))
    for trial in trials:
        print(f"1920x1080 TSR | {trial.group()}")
    if "TrackLabQualityMismatch" in text:
        raise SystemExit("Unreal could not apply the requested preset. Check the isolated log.")
    if not trials:
        raise SystemExit("Missing Unreal benchmark result. Check the isolated log.")
    gpu, quality, passed = trials[-1].groups()
    if passed == "0" and float(gpu) <= 13.3:
        advice = "Check frame pacing and CPU stalls before lowering graphics."
    elif passed == "0":
        advice = {"epic": "Try high.", "high": "Try balanced.",
                  "balanced": "Check frame stalls and test a lower output resolution."}[quality]
    else:
        advice = f"Try {quality} in a full-grid test."
    if float(gpu) == 0:
        advice += " GPU timing unavailable. Verify headroom separately."
    print(advice, f"{scene} only. No player settings changed.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("steps", nargs="*", help="grass, dirt, road, wet or reset, in order")
    parser.add_argument("--hide-hud", action="store_true")
    parser.add_argument("--options", action="store_true", help="open the options panel at startup")
    parser.add_argument("--hide-fps", action="store_true", help="hide the FPS counter")
    parser.add_argument("--quality", choices=("epic", "high", "balanced"),
                        help="temporary TSR preset, 100%% scale or 85%% on balanced")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--capture", action="store_true", help="take a 1280x800 still and exit")
    mode.add_argument("--benchmark", action="store_true",
                      help="time at 1920x1080, stepping down from epic unless --quality fixes a preset")
    args = parser.parse_args()
    steps = [v.lower() for v in args.steps]
    if set(steps) - {"grass", "dirt", "road", "wet", "reset"}:
        parser.error("Expected grass, dirt, road, wet or reset")
    if not os.getenv("UE_ROOT"):
        parser.error("Set UE_ROOT to the Unreal installation containing Engine. See docs/Unreal-Desktop.md")
    binaries = Path(os.environ["UE_ROOT"]) / "Engine/Binaries"
    if sys.platform == "win32":
        editor = binaries / "Win64/UnrealEditor.exe"
        commandlet = binaries / "Win64/UnrealEditor-Cmd.exe"
    elif sys.platform == "darwin":
        editor = commandlet = binaries / "Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor"
    else:
        parser.error("Build TrackLabEditor on Windows or Mac")
    if not editor.is_file() or not commandlet.is_file():
        parser.error("Unreal Editor missing. Check UE_ROOT")
    profile = tempfile.mkdtemp(prefix="TrackLab-Tyre-")
    print("Isolated profile and captures", profile, flush=True)
    flags = [f"-UserDir={profile}", "-NoAnalytics", "-NoLiveCoding", "-nop4", "-nosplash"]
    level = PROJECT.parent / (MAP.replace("/Game/", "Content/") + ".umap")
    marker = level.with_suffix(".ready")
    sources = PROJECT.parents[1] / "tools/blender/preview"
    script = Path(__file__).with_name("tyre_studio.py")
    if not (marker.exists() and level.exists()):
        if level.parent.exists() and any(level.parent.iterdir()):
            parser.error("Incomplete generated content. Move Content/Inspection/Tyre aside before regenerating.")
        subprocess.run([commandlet, PROJECT, *flags, "-unattended", "-nullrhi", "-nosound",
                        "-EnablePlugins=PythonScriptPlugin", "-run=pythonscript", f"-script={script}"],
                       check=True, timeout=360)
        if not level.exists():
            parser.error("Missing generated level. Inspect the Unreal import log.")
        marker.touch()
    elif any(p.stat().st_mtime > marker.stat().st_mtime for p in
             [script, sources / "TrackLabGTWheel.glb", sources / "TrackLabPickup.glb"]):
        parser.error("Studio sources changed. Move Content/Inspection/Tyre aside before regenerating.")
    if not args.hide_hud:
        flags.append("-TrackLabDiagnostics")
    if args.options:
        flags.append("-TrackLabOptions")
    if args.hide_fps:
        flags.append("-TrackLabHideFPS")
    automatic = args.capture or args.benchmark
    log = Path(profile) / "TrackLabBenchmark.log"
    quality = args.quality or ("epic" if args.benchmark else None)
    if quality:
        flags.append(f"-TrackLabQuality={quality}")
    # Benchmark trials apply and verify the preset in Unreal before sampling.
    commands = quality_commands(quality) if quality and not args.benchmark else []
    if automatic:
        editor = commandlet
        flags.extend(["-RenderOffScreen", "-ForceRes", "-NoScreenMessages", "-nosound", "-unattended"])
    if args.capture:
        commands.extend(["Defer " * 140 + "Shot", "Defer " * 185 + "Quit"])
    if args.benchmark:
        flags.extend(["-TrackLabBenchmark", f"-abslog={log}"])
        if not args.quality:
            flags.append("-TrackLabAuto")
    if commands:
        flags.append("-ExecCmds=" + ",".join(commands))
    width, height = (1920, 1080) if args.benchmark else (1280, 800)
    with subprocess.Popen([editor, PROJECT, MAP, "-game", *flags, "-windowed", f"-ResX={width}", f"-ResY={height}",
                           "-TyreSteps=" + "+".join(steps)]) as game:
        print("TrackLab", game.pid, editor, flush=True)
        try:
            result = game.wait(timeout=360 if automatic else None)
        except subprocess.TimeoutExpired:
            raise SystemExit("Unreal inspection timed out. Check the isolated log.") from None
        finally:
            if automatic and game.poll() is None:
                game.kill()
                game.wait()
        if result:
            raise SystemExit(result)
    if args.benchmark:
        report_benchmark(log)
    elif args.capture:
        shots = list(Path(profile).rglob("Screenshot*.png"))
        if len(shots) != 1:
            parser.error("Expected one screenshot in the isolated profile")
        print(shots[0])


if __name__ == "__main__":
    main()

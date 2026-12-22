"""Repeat TrackLab's vehicle and intro probes in fresh headless processes (#191, #194)."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import tempfile

from check_archives import launch_probe, require


PROBES = {
    "vehicle-stress": ("Vehicle stress PASS", r"\b11 vehicle lamp sets\b",
                       r"\bsetups=30 markings=4710 wheel repairs=30\b"),
    "intro-controls": ("Intro controls probe passed",
                       r"pointer, Escape, F6, Space, music gain and persisted mute passed"),
}
FAULT = re.compile(r"Handle is not initialized|^\s*(?:(?:SCRIPT )?ERROR:|FATAL:|Unhandled exception|"
                   r"CrashHandlerException|handle_crash:|Fatal error\.)", re.I | re.M)


def verify(game, project, folder, probe):
    process, log = launch_probe(game, folder, f"--{probe}-probe", project=project)
    console = process.stdout.decode("utf-8", errors="replace")
    (folder/"console.log").write_text(console, encoding="utf-8")
    marker, *checks = PROBES[probe]
    phase = "checkpoint reached" if marker in log else "checkpoint missing"
    # A native or managed failure can surface during finalization after PASS.
    # Report only recognized symbols. Raw output and player paths stay local.
    output = log + "\n" + console
    if process.returncode or FAULT.search(output):
        frames = re.findall(r"\b(?:Godot|TrackLab|System)\.[\w.]+(?=\()", output)
        handle = "uninitialized handle" if "Handle is not initialized" in output else "engine failure"
        raise ValueError(f"{handle}, {phase}, exit {process.returncode}, frames {frames[:4]}")
    require(marker in log and all(re.search(check, log) for check in checks),
            "Missing probe checkpoint or incorrect workload")

    # Neither probe prints TRACKLAB_RUN_LOG. Only inspect the fresh TMP directory.
    runs = list(folder.glob("TrackLab-test-*/runs/tracklab-*.jsonl"))
    require(len(runs) == 1, "Expected one isolated run log")
    events = [json.loads(line) for line in runs[0].read_text(encoding="utf-8").splitlines()]
    require(events and events[-1]["kind"] == "exit" and events[-1]["message"] == "Clean shutdown",
            "No clean shutdown")
    require(not any(e["kind"] in ("error", "warning", "exception", "fatal") for e in events),
            "Runtime reported a diagnostic")
    startup = next((e["message"] for e in events if e["kind"] == "startup"), "")
    build = re.search(r"\b\d+\.\d+-\d{8}\.\d{6}\b", startup)
    require(build, "Missing runtime build ID")
    return build[0]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="extracted executable or Godot .NET with --project")
    parser.add_argument("--project", type=Path, help="prebuilt, imported project for the editor host")
    parser.add_argument("--repeat", type=int, default=8, help="cold launches per probe (default 8)")
    parser.add_argument("--probe", choices=PROBES, help="run just one probe")
    args = parser.parse_args()
    if args.repeat < 1:
        parser.error("--repeat must be positive")
    game = args.game.resolve()
    project = args.project.resolve() if args.project else None
    if not game.is_file() or (project and not (project/"project.godot").is_file()):
        parser.error("Choose an executable and, for an editor, the TrackLab project folder")

    root = Path(tempfile.mkdtemp(prefix="TrackLab-teardown-")).resolve()
    print(f"Private logs under the system temp folder in {root.name}", flush=True)
    for probe in ([args.probe] if args.probe else PROBES):
        for n in range(1, args.repeat + 1):
            folder = root/f"{probe}-{n}"
            try:
                build = verify(game, project, folder, probe)
            except subprocess.TimeoutExpired:
                raise SystemExit(f"{folder.name} timed out after 150 seconds") from None
            except (ValueError, KeyError, OSError) as exc:
                reason = "I/O error" if isinstance(exc, OSError) else str(exc)
                raise SystemExit(f"{folder.name} failed, {reason}") from None
            print(f"{probe} {n}/{args.repeat} passed, build {build}, clean exit", flush=True)


if __name__ == "__main__":
    main()

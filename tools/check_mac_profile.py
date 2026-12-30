"""Verify first launch and restart of the exact Mac package on hosted CI.

Run before the archive smoke tests. Those redirect game storage to a scratch
directory, but Godot can already have opened its own log under user://.
Only a fresh GitHub-hosted Mac may exercise the real Application Support path.
We exclusively create synthetic files, never reset existing data, and let the
disposable VM retire the fixtures. No logs or profile contents leave the VM.
"""
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

from check_archives import FAULT, MAC_EXE, native_command, require, verify_pair

ROOT = Path(__file__).resolve().parents[1]


def project_series():
    project = (ROOT / "project.godot").read_text(encoding="utf-8")
    match = re.search(r'^config/build_id="(\d+\.\d+)-\d{8}\.\d{6}"$', project, re.M)
    require(match is not None, "Missing config/build_id in project.godot")
    return match.group(1)


def check_launch(result, current, previous, attempt):
    console = result.stdout.decode(errors="replace")
    if result.returncode == 0 and not FAULT.search(console):
        return
    # Keep raw output and player identifiers on the runner. A signal before
    # the banner and a shutdown fault after opening storage need different fixes.
    engine = current / "logs/godot.log"
    runs = set((current / "runs").glob("tracklab-*.jsonl")) - previous
    stage = "before-banner"
    if "Godot Engine" in console:
        stage = "engine"
    if runs:
        stage = "run-opened"
        for run in runs:
            try:
                for line in run.read_text(encoding="utf-8").splitlines():
                    event = json.loads(line)
                    if isinstance(event, dict) and event.get("kind") == "exit" and event.get("message") == "Clean shutdown":
                        stage = "clean-exit"
                        break
            except (OSError, ValueError):
                pass  # A crash can leave an unreadable or partial run.
    fault = "process-exit"
    if FAULT.search(console):
        fault = "engine-error"
    for token in ("Handle is not initialized", "array.cpp", "CrashHandlerException",
                  "UnauthorizedAccessException", "IOException", "NullReferenceException",
                  "ObjectDisposedException", "InvalidOperationException", "Unhandled exception"):
        if token.lower() in console.lower():
            fault = token
            break
    frames = dict.fromkeys(re.findall(r"\b(?:Godot|TrackLab|System)\.[\w.]{1,120}(?=\()", console))
    raise ValueError(f"Mac profile launch {attempt} failed, exit {result.returncode}, "
                     f"stage {stage}, engine log {engine.is_file()}, new runs {len(runs)}, "
                     f"{fault}, frames {list(frames)[:4]}")


def seed(folder, name, limit):
    points = [dict(x=x, y=y, radius=35, kerb="auto") for x, y in ((0, 0), (500, 0), (500, 400), (0, 400))]
    session = {"version": 1, "circuit": {"name": name, "closed": True, "points": points,
               "width": 16, "autoKerbs": True, "pitEnabled": True, "pitSide": 1, "pitSegment": -1}}
    files = {folder / "session.json": json.dumps(session).encode(),
             folder / "preferences.cfg": f"[graphics]\nrender_limit={limit}\n".encode()}
    for path, data in files.items():
        with path.open("xb") as stream:
            stream.write(data)
    return files


def exercise(game, support, manifest, series=None):
    series = series or project_series()
    channel = "Release" if manifest["version"].startswith("Release ") else "Preview"
    base = support / f"TrackLab-{series}"
    current = base / channel
    sibling = base / ("Preview" if channel == "Release" else "Release")
    legacy = support / "Godot/app_userdata/Kf.TrackLab"
    for folder in (current, sibling, legacy):
        require(folder.resolve() == folder and (not folder.exists() or
                folder.is_dir() and not any(folder.iterdir())), "Expected a fresh Mac runner")
    sibling.mkdir(parents=True, exist_ok=True)
    legacy.mkdir(parents=True, exist_ok=True)
    markers = seed(legacy, "Earlier driver", 1080) | seed(sibling, "Other channel", 1080)
    previous = set()
    for number in range(3):
        # No --smoke, --log-file or home overrides. Check the actual engine,
        # app log and session resolution before accepting the next launch.
        result = subprocess.run([game, "--headless", "--audio-driver", "Dummy", "--quit-after", "12"],
                                cwd=game.parent, timeout=90, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT)
        check_launch(result, current, previous, number + 1)
        require((current / "logs/godot.log").is_file(), "Missing engine log in expected channel")
        runs = set((current / "runs").glob("tracklab-*.jsonl"))
        require(len(runs - previous) == 1, "Expected one new native run")
        log, = runs - previous
        previous = runs
        events = [json.loads(line) for line in log.read_text(encoding="utf-8").splitlines()]
        messages = {entry["kind"]: entry["message"] for entry in events}
        startup = messages.get("startup", "")
        require(manifest["buildId"] in startup and
                messages.get("exit") == "Clean shutdown", "Unexpected build or unclean exit")
        if sys.platform == "darwin":
            require(f" · {os.environ['RUNNER_ARCH'].upper()} · " in startup.upper(),
                    "Player architecture differs from the native runner")
        design, limit = ("Restart fixture", 720) if number else ("Briarfall Park", 0)
        require(f" · {design} · " in messages.get("design", "") and
                f"renderLimit={limit} " in messages.get("display", ""), "Wrong session or preferences")
        require(all(p.read_bytes() == expected for p, expected in markers.items()),
                "A seeded file changed on startup")
        require(all(p in markers for folder in (legacy, sibling) for p in folder.iterdir()),
                "Unexpected data in a different profile")
        if number == 0:
            markers.update(seed(current, "Restart fixture", 720))
    return channel


def main():
    series = project_series()
    require(sys.platform == "darwin" and os.getenv("GITHUB_ACTIONS") == "true" and
            os.getenv("RUNNER_ENVIRONMENT") == "github-hosted" and
            os.getenv("GITHUB_REF") == f"refs/heads/release/{series}",
            f"Only for hosted {series} Mac CI")
    import pwd
    home = Path(pwd.getpwuid(os.getuid()).pw_dir)
    require(home == Path.home() and home.name == "runner", "Expected an ephemeral runner account")
    script = Path(__file__).with_name("version.mjs").resolve()
    manifest = json.loads(subprocess.check_output(["node", script, "manifest"]))
    require(manifest["buildId"].startswith(f"{series}-"), f"Expected the {series} package")
    files = verify_pair(Path(sys.argv[1]).resolve(), manifest)
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp).resolve()
        native_command("ditto", "-x", "-k", files["macOS"], root)
        native_command("codesign", "--verify", "--deep", "--strict", root / "TrackLab.app")
        channel = exercise(root / MAC_EXE, home / "Library/Application Support", manifest, series=series)
        print(f"Native Mac {series} {channel} passed · fresh defaults, two restarts, intact markers")


if __name__ == "__main__":
    main()

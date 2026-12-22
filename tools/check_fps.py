"""Check the real FPS setting over three launches, without reusing a player profile."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_archives import FAULT


def verify(game, project=None, renderer=None, fullscreen=False, captures=None):
    project_args = ["--path", project] if project else []
    display = ["--headless"] if not renderer else [
        "--rendering-method", renderer,
        "--fullscreen" if fullscreen else "--windowed",
        "--resolution", "1920x1080" if fullscreen else "960x600",
    ]
    with tempfile.TemporaryDirectory(prefix="TrackLab-fps-") as root:
        previous = None
        for index, expected in enumerate((True, False, True)):
            folder = Path(root) / str(index)
            folder.mkdir()
            env = dict(os.environ, TEMP=str(folder), TMP=str(folder), TMPDIR=str(folder))
            args = ["--fps-probe"]
            if previous:
                shutil.copyfile(previous, folder / "TrackLab-fps-fixture.cfg")
                args.append("--fps-resume")
            log = folder / "probe.log"
            process = subprocess.run(
                [game, *project_args, *display, "--audio-driver", "Dummy",
                 "--log-file", log, "--", "--smoke", *args],
                cwd=game.parent, env=env, timeout=90, stdout=subprocess.PIPE,
                stderr=subprocess.STDOUT,
            )
            output = log.read_text(encoding="utf-8") if log.exists() else ""
            console = process.stdout.decode("utf-8", errors="replace")
            marker = f"FPS display passed · start={expected} saved={not expected}"
            if process.returncode or marker not in output or FAULT.search(output+"\n"+console):
                raise ValueError(f"FPS restart check failed at launch {index+1}, exit {process.returncode}")
            previous, = folder.glob("TrackLab-test-*/preferences.cfg")
            if captures is not None and renderer:
                captures.mkdir(parents=True, exist_ok=True)
                for name in ("FpsOn", "FpsOff"):
                    if project:
                        image = project / "Builds" / f"{name}.png"
                        if f"Captured {name}" not in output:
                            raise ValueError(f"Missing editor capture {name}")
                    else:
                        image, = folder.glob(f"TrackLab-test-*/Builds/{name}.png")
                    shutil.copyfile(image, captures / f"{index}-{name}.png")
            print(marker, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("--project", type=Path, help="Godot source directory when using an editor binary")
    parser.add_argument("--renderer", choices=["gl_compatibility", "forward_plus"])
    parser.add_argument("--fullscreen", action="store_true")
    parser.add_argument("--captures", type=Path, help="Local output directory for rendered device settings")
    options = parser.parse_args()
    verify(options.game.resolve(), options.project.resolve() if options.project else None,
           options.renderer, options.fullscreen, options.captures)

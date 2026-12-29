"""Chain local Debug checks. See tools/README.md for scope and output."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

from check_archives import run_probe
from godot_mcp import PROBES, ROOT, prepare, tool

RACING = ROOT / "Tests/Racing"
PROJECT = RACING / "RacingTests.csproj"
SUITES = re.findall(r'^if \(args\.Contains\("--([a-z-]+)"\)\)',
                    (RACING / "Program.cs").read_text(encoding="utf-8"), re.M)
CHECKS = {"geometry": "Tests/GeometryTests.csproj", "storage": "Tests/Storage/StorageTests.csproj",
          "racing": PROJECT, **dict.fromkeys(SUITES, PROJECT)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("checks", nargs="*")
    parser.add_argument("--list", action="store_true", help="show supported checks")
    parser.add_argument("--player", type=Path, help="run headless probes in an exported TrackLab executable")
    parser.add_argument("--jsonl", action="store_true", help="one JSON object per check")
    parser.add_argument("--keep-going", action="store_true", help="run independent checks after a failure")
    args = parser.parse_args()
    if args.list:
        print("Simulation:", *CHECKS)
        print("Headless Godot:", *PROBES)
        return 0
    if not args.checks:
        parser.error("Select checks with --list")
    if args.player:
        args.player = args.player.resolve()
        if not args.player.is_file() or args.player.stem.casefold() != "tracklab":
            parser.error("--player requires a TrackLab executable")
    for name in args.checks:
        if name not in CHECKS and name not in PROBES:
            parser.error(f"Unknown check {name!r}. See --list")
        if args.player and name not in PROBES:
            parser.error(f"{name} requires source. Run separately without --player")

    prepare()
    built = set()
    failed = False
    directory = ROOT / "Builds/checks"
    directory.mkdir(parents=True, exist_ok=True)
    for name in args.checks:
        start = time.monotonic()
        result = {"check": name, "ok": False}
        try:
            if args.player:
                flags = [] if name == "smoke" else [f"--{name}-probe"]
                with tempfile.TemporaryDirectory(dir=directory) as tmp:
                    _, stamp = run_probe(args.player, Path(tmp)/name, PROBES[name], *flags)
                result["summary"] = f"Player {stamp}, clean shutdown"
            elif name in PROBES:
                result["summary"] = tool("godot_probe", {"probe": name})
            else:
                project = CHECKS[name]
                cmd = ["dotnet", "run", "--project", str(project), "-c", "Debug"]
                if project in built:
                    cmd.append("--no-build")
                if name in SUITES:
                    cmd.extend(["--", "--" + name])
                with tempfile.TemporaryDirectory(dir=directory) as tmp, tempfile.NamedTemporaryFile(
                        dir=directory, prefix=name+"-", suffix=".log", delete=False) as log:
                    env = dict(os.environ, TEMP=tmp, TMP=tmp, TMPDIR=tmp)
                    run = subprocess.run(cmd, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=600)
                path = Path(log.name)
                if run.returncode:
                    raise ValueError(f"Exit {run.returncode}. Inspect Builds/checks/{path.name} locally")
                built.add(project)
                result["bytes"] = path.stat().st_size
                path.unlink()
            result["ok"] = True
        except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as error:
            failed = True
            result["summary"] = str(error) if isinstance(error, ValueError) else type(error).__name__
        result["seconds"] = round(time.monotonic() - start, 2)
        if args.jsonl:
            print(json.dumps(result), flush=True)
        else:
            print("PASS" if result["ok"] else "FAIL", name, str(result["seconds"])+"s",
                  result.get("summary", ""), flush=True)
        if failed and not args.keep_going:
            break
    return int(failed)


if __name__ == "__main__":
    sys.exit(main())

"""Chain local Debug checks. See tools/README.md for scope and output."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
from itertools import groupby
from pathlib import Path
import subprocess
import sys
import tempfile
import time

from check_archives import run_probe
from godot_mcp import (
    PROBES,
    ROOT,
    available_tiers,
    check_editor_ready,
    prepare,
    probe_extra_markers,
    probe_flags,
    probe_timeout,
    probes_for_tier,
    run_editor_probe,
)
from sim_checks import CHECKS, run_checks


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("checks", nargs="*")
    parser.add_argument("--tier", choices=available_tiers(),
                        help="run all headless Godot probes in a named tier from tools/probes.json")
    parser.add_argument("--jobs", type=int, default=1, choices=range(1, 5),
                        help="parallel simulation and isolated headless Godot workers (1–4)")
    parser.add_argument("--list", action="store_true", help="show supported checks")
    parser.add_argument("--player", type=Path, help="run headless probes in an exported TrackLab executable")
    parser.add_argument("--jsonl", action="store_true", help="one JSON object per check")
    parser.add_argument("--keep-going", action="store_true", help="run independent checks after a failure")
    args = parser.parse_args()
    if args.list:
        print("Simulation:", *CHECKS)
        print("Headless Godot:", *PROBES)
        print("Tiers:", ", ".join(f"{t} ({len(probes_for_tier(t))})" for t in available_tiers()))
        return 0

    selected = list(args.checks)
    if args.tier:
        selected.extend(probes_for_tier(args.tier))
    if not selected:
        parser.error("Select checks with --list or --tier")
    if args.player:
        args.player = args.player.resolve()
        if not args.player.is_file() or args.player.stem.casefold() not in {"tracklab", "kf.tracklab"}:
            parser.error("--player requires a TrackLab executable")
    for name in selected:
        if name not in CHECKS and name not in PROBES:
            parser.error(f"Unknown check {name!r}. See --list")
        if args.player and name not in PROBES:
            parser.error(f"{name} requires source. Run separately without --player")

    if args.jobs > 1 and not args.keep_going:
        parser.error("--jobs above 1 requires --keep-going to report all started checks")
    prepare()
    built = {}
    failed = False
    directory = ROOT / "Builds/checks"
    directory.mkdir(parents=True, exist_ok=True)

    # Validate the Godot editor and Debug assembly once on the main thread
    # before running any Godot probes (especially when --jobs > 1).
    editor_context = None
    has_godot_probes = any(name in PROBES for name in selected)
    if has_godot_probes and not args.player:
        try:
            game, _, build_id, ready = check_editor_ready()
            if not ready:
                raise ValueError("Build the Debug project and import assets before running probes.")
            editor_context = (game, build_id)
        except (ValueError, OSError, subprocess.SubprocessError) as error:
            editor_context = error

    def engine(name):
        start = time.monotonic()
        result = {"check": name, "ok": False}
        try:
            if args.player:
                flags = probe_flags(name)
                timeout = probe_timeout(name)
                with tempfile.TemporaryDirectory(dir=directory, prefix=f"probe-{name}-") as tmp:
                    output, stamp = run_probe(args.player, Path(tmp) / name, PROBES[name],
                                              *flags, timeout=timeout)
                for extra in probe_extra_markers(name):
                    if extra not in output:
                        raise ValueError(f"{name} missing secondary checkpoint")
                result["summary"] = f"Player {stamp}, clean shutdown"
            else:
                if isinstance(editor_context, Exception):
                    raise editor_context
                game, build_id = editor_context
                result["summary"] = run_editor_probe(name, game=game, expected_build=build_id,
                                                     work_dir=directory)
            result["ok"] = True
        except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as error:
            result["summary"] = str(error) if isinstance(error, ValueError) else type(error).__name__
        result["seconds"] = round(time.monotonic() - start, 2)
        return result

    def results():
        for simulation, names in groupby(selected, key=CHECKS.__contains__):
            batch = list(names)
            if simulation:
                yield from run_checks(batch, directory, args.jobs, built)
            elif args.jobs > 1 and len(batch) > 1:
                with ThreadPoolExecutor(max_workers=args.jobs) as pool:
                    yield from pool.map(engine, batch)
            else:
                for name in batch:
                    yield engine(name)

    for result in results():
        failed |= not result["ok"]
        if args.jsonl:
            print(json.dumps(result), flush=True)
        else:
            print("PASS" if result["ok"] else "FAIL", result["check"], str(result["seconds"]) + "s",
                  result.get("summary", ""), flush=True)
        if failed and not args.keep_going:
            break
    return int(failed)


if __name__ == "__main__":
    sys.exit(main())

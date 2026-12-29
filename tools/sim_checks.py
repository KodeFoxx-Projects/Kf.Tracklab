"""Build each TrackLab simulation project once, then run isolated checks."""
from concurrent.futures import ThreadPoolExecutor
from itertools import groupby
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time

TESTS = Path(__file__).resolve().parents[1] / "Tests"
RACING = TESTS / "Racing/RacingTests.csproj"
SUITES = re.findall(r'^if \(args\.Contains\("--([a-z-]+)"\)\)',
                    RACING.with_name("Program.cs").read_text(encoding="utf-8"), re.M)
CHECKS = {"geometry": TESTS / "GeometryTests.csproj", "storage": TESTS / "Storage/StorageTests.csproj",
          "racing": RACING, **dict.fromkeys(SUITES, RACING)}


def execute(name, directory, assemblies):
    start = time.monotonic()
    result = {"check": name, "ok": False}
    path = None
    project = CHECKS[name]
    try:
        with tempfile.TemporaryDirectory(dir=directory) as tmp, tempfile.NamedTemporaryFile(
                dir=directory, prefix=name+"-", suffix=".log", delete=False) as log:
            path = Path(log.name)
            env = dict(os.environ, TEMP=tmp, TMP=tmp, TMPDIR=tmp)
            if project not in assemblies:
                # The first check for each project runs alone, before sharing the binary.
                build = subprocess.run(["dotnet", "build", str(project), "-c", "Debug", "-v:q",
                                        "-t:Build", "-getProperty:TargetPath"], env=env,
                                       stdout=subprocess.PIPE, stderr=log, timeout=600)
                log.write(build.stdout)
                log.flush()
                if build.returncode:
                    raise ValueError(f"Build failed. Inspect Builds/checks/{path.name} locally")
                dll = Path(os.fsdecode(build.stdout).strip().split("\n")[-1])
                if dll.name != project.stem+".dll" or not dll.is_file():
                    raise ValueError(f"Missing assembly. Inspect Builds/checks/{path.name} locally")
                assemblies[project] = dll
            cmd = ["dotnet", str(assemblies[project])]
            if name in SUITES:
                cmd.append("--"+name)
            run = subprocess.run(cmd, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=600)
        if run.returncode:
            raise ValueError(f"Exit {run.returncode}. Inspect Builds/checks/{path.name} locally")
        result["bytes"] = path.stat().st_size
        path.unlink()
        result["ok"] = True
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        result["summary"] = str(error) if isinstance(error, ValueError) else type(error).__name__
        if path and not isinstance(error, ValueError):
            result["summary"] += f". Inspect Builds/checks/{path.name} locally"
    result["seconds"] = round(time.monotonic()-start, 2)
    return result


def run_checks(names, directory, jobs, assemblies):
    """Keep builds serial. Only submit checks whose assembly is ready."""
    for project, batch in groupby(names, key=CHECKS.__getitem__):
        for name in batch:
            if jobs > 1 and project in assemblies:
                with ThreadPoolExecutor(max_workers=jobs) as pool:
                    yield from pool.map(lambda key: execute(key, directory, assemblies), [name, *batch])
                break
            yield execute(name, directory, assemblies)

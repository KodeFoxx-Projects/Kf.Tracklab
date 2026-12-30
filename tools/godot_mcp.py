"""Optional local Codex bridge to TrackLab's existing headless Godot .NET probes."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from check_archives import run_probe

ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / ".tools"
PROBES_PATH = Path(__file__).resolve().with_name("probes.json")
PROBE_SPECS = json.loads(PROBES_PATH.read_text(encoding="utf-8"))["probes"]
PROBES = {name: spec["marker"] for name, spec in PROBE_SPECS.items()}
TOOLS = [
    {"name": "godot_project", "description": "Check the local Godot .NET editor, TrackLab build and Debug assembly.",
     "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False}},
    {"name": "godot_probe", "description": "Run a prebuilt TrackLab check headlessly in a disposable profile. Input and sound are simulated.",
     "inputSchema": {"type": "object", "required": ["probe"], "additionalProperties": False,
                     "properties": {"probe": {"type": "string", "enum": list(PROBES)}}}},
]


_CACHED_EDITOR = None


def probe_flags(name):
    spec = PROBE_SPECS[name]
    flags = [] if name == "smoke" else [f"--{name}-probe"]
    flags.extend(spec.get("extraArgs", ()))
    return flags


def probe_extra_markers(name):
    return list(PROBE_SPECS[name].get("extraMarkers", ()))


def probe_timeout(name):
    return PROBE_SPECS[name].get("timeout")


def probes_for_tier(tier):
    return [name for name, spec in PROBE_SPECS.items() if tier in spec.get("tiers", ())]


def available_tiers():
    tiers = []
    for spec in PROBE_SPECS.values():
        for tier in spec.get("tiers", ()):
            if tier not in tiers:
                tiers.append(tier)
    return tiers


def _resolve_editor():
    global _CACHED_EDITOR
    if _CACHED_EDITOR is not None:
        return _CACHED_EDITOR
    candidates = [
        LOCAL / ("sdk/godot-win64/Godot_v4.8-stable_mono_win64_console.exe"
                 if os.name == "nt" else "sdk/Godot_mono.app/Contents/MacOS/Godot"),
        LOCAL / ("Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe"
                 if os.name == "nt" else "Godot_mono.app/Contents/MacOS/Godot"),
    ]
    editor = next((p for p in candidates if p.is_file()), None)
    binary = os.getenv("GODOT") or (editor if editor else shutil.which("godot"))
    if not binary or not Path(binary).is_file():
        raise ValueError("Set GODOT to the Godot .NET executable or install the local editor.")
    game = Path(binary).resolve()
    version = subprocess.check_output([game, "--version"], stderr=subprocess.DEVNULL,
                                      timeout=10, text=True).strip()
    if not re.fullmatch(r"4\.8\.[\w.]*mono\.[\w.]+", version):
        raise ValueError("Use the Godot 4.8 .NET editor specified by TrackLab.")
    _CACHED_EDITOR = (game, version)
    return _CACHED_EDITOR


def check_editor_ready():
    """Validate editor, build stamp and Debug assembly freshness once before running probes."""
    game, version = _resolve_editor()
    project = (ROOT / "project.godot").read_text(encoding="utf-8")
    build = re.search(r'^config/build_id="([0-9]+(?:\.[0-9]+){1,3}-[0-9]{8}\.[0-9]{6})"$', project, re.M)
    if not build:
        raise ValueError("Missing build stamp. Check tools/version.mjs.")
    dll = ROOT / ".godot/mono/temp/bin/Debug/Kf.TrackLab.dll"
    sources = (p for d in ("Core", "Editor", "Racing", "Scenery", "Storage") for p in (ROOT / d).rglob("*.cs"))
    ready = dll.is_file() and all(p.stat().st_mtime_ns <= dll.stat().st_mtime_ns
                                  for p in (ROOT / "Kf.TrackLab.csproj", *sources))
    return game, version, build[1], ready


def run_editor_probe(probe, game=None, expected_build=None, work_dir=None):
    """Run a single headless editor probe in an isolated temporary directory."""
    if game is None or expected_build is None:
        game, _, expected_build, ready = check_editor_ready()
        if not ready:
            raise ValueError("Build the Debug project and import assets before running probes.")
    flags = probe_flags(probe)
    timeout = probe_timeout(probe)
    with tempfile.TemporaryDirectory(prefix=f"tracklab-mcp-{probe}-", dir=work_dir) as tmp:
        output, actual = run_probe(game, Path(tmp) / probe, PROBES[probe],
                                   *flags, "--temporary-captures", project=ROOT, timeout=timeout)
    for extra in probe_extra_markers(probe):
        if extra not in output:
            raise ValueError(f"{probe} missing secondary checkpoint")
    if actual != expected_build:
        raise ValueError("Runtime and project build IDs differ. Rebuild before retrying.")
    return f"{PROBES[probe]} · {actual} · clean shutdown, isolated profile removed."


def tool(name, args):
    if not ((name == "godot_project" and args == {}) or
            (name == "godot_probe" and isinstance(args, dict) and set(args) == {"probe"}
             and isinstance(args["probe"], str) and args["probe"] in PROBES)):
        raise ValueError("Unknown tool or invalid arguments. See tools/list.")
    game, version, build_id, ready = check_editor_ready()
    if name == "godot_project":
        return f"Godot {version}, TrackLab {build_id}, Debug assembly {'current' if ready else 'needs a build'}."
    if not ready:
        raise ValueError("Build the Debug project and import assets before running probes.")
    return run_editor_probe(args["probe"], game=game, expected_build=build_id)


def respond(req):
    method = req.get("method")
    params = req.get("params", {})
    if not isinstance(params, dict):
        return {"error": {"code": -32602, "message": "Expected named parameters"}}
    if method == "initialize":
        version = params.get("protocolVersion")
        if version not in ("2024-11-05", "2025-03-26", "2025-06-18", "2025-11-25"):
            version = "2025-11-25"
        result = {"protocolVersion": version, "capabilities": {"tools": {}},
                  "serverInfo": {"name": "tracklab-godot", "version": "1.0.0"}}
    elif method == "ping":
        result = {}
    elif method == "tools/list":
        result = {"tools": TOOLS}
    elif method == "tools/call":
        try:
            message = tool(params.get("name"), params.get("arguments", {}))
            failed = False
        except ValueError as exc:
            message, failed = str(exc), True
        except (OSError, subprocess.SubprocessError):
            message, failed = "Could not read the project or launch Godot .NET.", True
        result = {"isError": failed, "content": [{"type": "text", "text": message}]}
    else:
        return {"error": {"code": -32601, "message": "Unknown method"}}
    return {"result": result}


def prepare():
    os.chdir(ROOT)
    dotnet = LOCAL / "dotnet"
    if (dotnet / ("dotnet.exe" if os.name == "nt" else "dotnet")).is_file():
        os.environ["DOTNET_ROOT"] = str(dotnet)
        os.environ["PATH"] = str(dotnet) + os.pathsep + os.environ.get("PATH", "")
        os.environ.setdefault("DOTNET_CLI_HOME", str(LOCAL / "home"))
    os.environ.setdefault("DOTNET_NOLOGO", "1")
    os.environ.setdefault("DOTNET_CLI_TELEMETRY_OPTOUT", "1")


def serve():
    prepare()
    for line in sys.stdin.buffer:
        try:
            req = json.loads(line)
        except (ValueError, UnicodeError):
            print('{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}', flush=True)
            continue
        if not isinstance(req, dict) or "id" not in req:
            continue  # Notifications do not have a response.
        print(json.dumps({"jsonrpc": "2.0", "id": req["id"], **respond(req)}), flush=True)


if __name__ == "__main__":
    if sys.argv[1:] == ["--setup"]:
        # Absolute paths work from subdirectories and desktop launches without a shell.
        section = ("[mcp_servers.tracklab_godot]\n"
                   f"command = {json.dumps(sys.executable, ensure_ascii=False)}\n"
                   f"args = {json.dumps(['-B', str(Path(__file__).resolve())], ensure_ascii=False)}\n"
                   "tool_timeout_sec = 180\n")
        config = ROOT / ".codex/config.toml"
        config.parent.mkdir(exist_ok=True)
        if config.exists():
            if section not in config.read_text(encoding="utf-8"):
                sys.exit("Existing project config preserved. Merge this section manually:\n" + section)
        else:
            with config.open("x", encoding="utf-8") as file:
                file.write(section)
        print("TrackLab Godot MCP configured for this checkout. Restart Codex to load it.")
    elif len(sys.argv) > 2 and sys.argv[1] == "--check":
        names = sys.argv[2:]
        if any(name not in PROBES for name in names):
            sys.exit("Choose from " + ", ".join(PROBES))
        prepare()
        try:
            print(tool("godot_project", {}))
            for name in names:
                print(tool("godot_probe", {"probe": name}))
        except (ValueError, RuntimeError, OSError, subprocess.SubprocessError) as error:
            sys.exit(str(error))
    elif len(sys.argv) == 1:
        serve()
    else:
        sys.exit("Usage: godot_mcp.py [--setup | --check PROBE ...]")

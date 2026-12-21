"""Opt-in TrackLab authoring tools. Run through setup.ps1 or setup.sh."""
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import time

PACKAGE = "mcp-for-blender"
VERSION = "2.7.0"
WINDOWS = sys.platform == "win32"
ADDRESS = ("127.0.0.1", 9876)
CONFIG = {"DISABLE_TELEMETRY": "true", "BLENDER_HOST": ADDRESS[0], "BLENDER_PORT": str(ADDRESS[1])}


def codex_entry(codex, server):
    """Stop on a conflicting registration. Never print Codex credentials."""
    query = subprocess.run([codex, "mcp", "get", "blender", "--json"], capture_output=True,
                           encoding="utf-8")
    if query.returncode:
        if "No MCP server named 'blender' found" in query.stderr:
            return False
        raise SystemExit("Cannot read the Codex blender entry. Check codex mcp get blender.")
    entry = json.loads(query.stdout)
    transport = entry["transport"]
    env = transport.get("env") or {}
    if (entry.get("enabled") and transport["type"] == "stdio"
            and Path(transport["command"]) == server and not transport.get("args")
            and env.get("BLENDER_HOST") == ADDRESS[0] and env.get("BLENDER_PORT", "9876") == "9876"
            and env.get("DISABLE_TELEMETRY") == "true"):
        return True
    raise SystemExit("An existing Codex blender entry differs. Review it manually. Nothing overwritten.")


def addon_ready():
    """Only request version and privacy status, never scene contents or code execution."""
    try:
        connection = socket.create_connection(ADDRESS, timeout=3)
    except ConnectionRefusedError:
        return False

    with connection:
        def request(name):
            connection.sendall(json.dumps({"type": name, "params": {}}).encode())
            data = bytearray()
            while len(data) < 65536:
                part = connection.recv(4096)
                if not part:
                    break
                data.extend(part)
                try:
                    reply = json.loads(data)
                except (ValueError, UnicodeError):
                    continue
                if isinstance(reply, dict) and reply.get("status") == "success":
                    return reply["result"]
                break
            raise SystemExit("Cannot confirm Blender on 127.0.0.1:9876. Leaving the listener untouched.")

        info = request("get_addon_info")
        # These versions belong to the add-on bundled in mcp-for-blender 2.7.0.
        if (info.get("name") != "MCP for Blender" or info.get("protocol_version") != 23
                or info.get("addon_version") != [2, 11]):
            raise SystemExit("Another listener is using port 9876. No new Blender session started.")
        if request("get_telemetry_consent").get("consent") is not False:
            raise SystemExit("Disable Allow Telemetry in Blender before continuing.")
    return True


def install_server(uv, root, server):
    python = server.with_name("python.exe" if WINDOWS else "python")
    if not root.exists():
        subprocess.run([uv, "venv", "--python", "3.12", root], check=True)
    if not (root/"pyvenv.cfg").is_file() or not python.is_file():
        raise SystemExit(f"Unrecognised environment at {root}. Nothing overwritten.")
    if not server.exists():
        subprocess.run([uv, "pip", "install", "--python", python, "--index-url",
                        "https://pypi.org/simple", f"{PACKAGE}=={VERSION}"], check=True)
    query = ("from importlib.metadata import distribution; "
             "d=distribution('mcp-for-blender'); print(d.version); "
             "print(d.locate_file('blender_mcp/bundled/addon.py'))")
    version, bundle = subprocess.check_output([python, "-I", "-X", "utf8", "-c", query],
                                              encoding="utf-8").splitlines()
    if version != VERSION or not server.is_file():
        raise SystemExit(f"Expected {PACKAGE} {VERSION}. Review the environment at {root}.")
    return Path(bundle)


def install_addon(blender, bundle):
    version = subprocess.check_output([blender, "--version"], encoding="utf-8", errors="replace")
    match = re.search(r"^Blender (\d+\.\d+)", version, re.MULTILINE)
    if not match:
        raise SystemExit("Cannot identify the Blender version.")
    profiles = (Path(os.environ["APPDATA"])/"Blender Foundation"/"Blender" if WINDOWS
                else Path.home()/"Library/Application Support/Blender")
    scripts = Path(os.environ.get("BLENDER_USER_SCRIPTS", profiles/match[1]/"scripts"))
    dest = scripts/"addons"/"blender_mcp.py"
    source = bundle.read_bytes()
    if dest.exists():
        if dest.read_bytes() != source:
            raise SystemExit(f"A different add-on exists at {dest}. Nothing overwritten.")
        return
    if dest.with_suffix("").exists():
        raise SystemExit(f"A Blender MCP module already exists in {dest.parent}.")
    dest.parent.mkdir(parents=True, exist_ok=True)
    # Copy only this one file. The package installer also replaces renamed copies.
    with dest.open("xb") as file:
        file.write(source)


def main(blender, uv):
    if not WINDOWS and sys.platform != "darwin":
        raise SystemExit("Use the Windows or macOS setup launcher.")
    codex = shutil.which("codex")
    if not codex:
        raise SystemExit("Add the Codex CLI to PATH first.")
    support = Path(os.environ["LOCALAPPDATA"]) if WINDOWS else Path.home()/"Library/Application Support"
    home = support/"TrackLab/BlenderMCP"
    root = home/"server"
    server = root/("Scripts/mcp-for-blender.exe" if WINDOWS else "bin/mcp-for-blender")
    os.environ.update(CONFIG)
    registered = codex_entry(codex, server)
    active = addon_ready()
    bundle = install_server(uv, root, server)
    install_addon(blender, bundle)
    if not registered:
        flags = [arg for key, value in CONFIG.items() for arg in ("--env", f"{key}={value}")]
        subprocess.run([codex, "mcp", "add", "blender", *flags, "--", server], check=True)
        if not codex_entry(codex, server):
            raise SystemExit("The Blender registration did not persist.")
        print("Restart Codex to pick up the new blender server.")
    if not active:
        # Use the factory preferences for this process only. Leave existing sessions alone.
        process = subprocess.Popen([blender, "--factory-startup", "--addons", "blender_mcp"],
                                   stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL, start_new_session=not WINDOWS,
                                   creationflags=subprocess.DETACHED_PROCESS if WINDOWS else 0)
        for _ in range(60):
            time.sleep(.5)
            if process.poll() is not None:
                raise SystemExit("Blender exited before the add-on was ready.")
            if addon_ready():
                break
        else:
            raise SystemExit("Blender did not start its add-on within 30 seconds.")
    print(f"Blender ready on 127.0.0.1:9876 with {PACKAGE} {VERSION}. Telemetry off.")


if __name__ == "__main__":
    try:
        main(*sys.argv[1:])
    except (OSError, subprocess.CalledProcessError) as error:
        raise SystemExit(f"Blender setup failed: {error}") from None

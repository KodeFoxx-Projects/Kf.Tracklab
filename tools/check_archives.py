"""Verify the frozen TrackLab ZIPs before promoting the exact same bytes."""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import plistlib
import re
import stat
import struct
import subprocess
import sys
import tempfile
import zipfile


TARGETS = ("macOS", "Windows")
MAC_APP = "TrackLab.app/Contents/"
MAC_EXE = MAC_APP + "MacOS/Kf.TrackLab"
WIN_EXE = "TrackLab/TrackLab.exe"
INTRO = Path(__file__).resolve().parents[1]/"docs"/"media"/"TrackLab-Intro.mp4"
SQLITE_MANAGED = ("Microsoft.Data.Sqlite.dll", "SQLitePCLRaw.core.dll",
                  "SQLitePCLRaw.batteries_v2.dll", "SQLitePCLRaw.provider.e_sqlite3.dll")


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def expects_gamepad(manifest):
    # Keep verification of frozen releases independent of newer probes.
    return not manifest["buildId"].startswith(("0.1-", "0.2-"))


def verify_mac_minimum(info, arch, native_minima=()):
    def version(value):
        require(isinstance(value, str) and re.fullmatch(r"\d+(?:\.\d+){0,2}", value),
                "Missing or invalid Mac minimum for "+arch)
        parts = tuple(map(int, value.split(".")))
        return parts+(0,)*(3-len(parts))

    shared = info.get("LSMinimumSystemVersion")
    declared = info.get("LSMinimumSystemVersionByArchitecture", {}).get(arch, shared)
    required = max([(14, 0, 0)] + [version(v) for v in native_minima])
    require(version(declared) >= required, f"Mac minimum for {arch} is below {required}")


def is_04_or_later(manifest):
    return not manifest["buildId"].startswith(("0.1-", "0.2-", "0.3-"))


def is_05_or_later(manifest):
    return is_04_or_later(manifest) and not manifest["buildId"].startswith("0.4-")


def verify_intro(archive, name):
    # Compare against the validated film in the release checkout, not a second
    # ZIP or an untrusted checksum supplied inside the archive.
    require(INTRO.is_file(), "Missing reference TrackLab-Intro.mp4")
    mismatch = "Wrong standalone film " + name
    require(archive.getinfo(name).file_size == INTRO.stat().st_size, mismatch)
    with INTRO.open("rb") as source, archive.open(name) as packaged:
        require(source.read(8)[4:] == b"ftyp", "Invalid reference TrackLab-Intro.mp4")
        source.seek(0)
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            require(chunk == packaged.read(len(chunk)), mismatch)


def read_pe_version(data):
    """Read (FileVersion, ProductVersion) from a Windows PE RT_VERSION resource."""
    if len(data) < 64 or data[:2] != b"MZ":
        return None
    pe_off = struct.unpack_from("<I", data, 0x3C)[0]
    if pe_off + 24 > len(data) or data[pe_off:pe_off + 4] != b"PE\x00\x00":
        return None
    coff = pe_off + 4
    num_sec, _, _, _, _, opt_size, _ = struct.unpack_from("<HHIIIHH", data, coff)
    opt = coff + 20
    if opt + opt_size > len(data) or opt_size < 2:
        return None
    magic = struct.unpack_from("<H", data, opt)[0]
    dd_off = opt + (96 if magic == 0x10B else 112 if magic == 0x20B else -1)
    if dd_off < opt or dd_off + 24 > opt + opt_size:
        return None
    rsrc_rva, rsrc_size = struct.unpack_from("<II", data, dd_off + 16)
    if not rsrc_rva or not rsrc_size:
        return None
    sec_start = opt + opt_size
    sections = []
    for i in range(num_sec):
        off = sec_start + i * 40
        if off + 40 > len(data):
            break
        vsize, vaddr, rsize, rptr = struct.unpack_from("<IIII", data, off + 8)
        sections.append((vaddr, max(vsize, rsize), rptr, rsize))

    def rva_to_off(rva):
        for vaddr, span, rptr, rsize in sections:
            if vaddr <= rva < vaddr + span:
                delta = rva - vaddr
                if delta < rsize:
                    return rptr + delta
        return None

    rsrc_base = rva_to_off(rsrc_rva)
    if rsrc_base is None:
        return None

    def dir_entries(dir_off):
        if dir_off + 16 > len(data):
            return []
        n_named, n_id = struct.unpack_from("<HH", data, dir_off + 12)
        entries = []
        pos = dir_off + 16
        for _ in range(n_named + n_id):
            if pos + 8 > len(data):
                break
            entries.append(struct.unpack_from("<II", data, pos))
            pos += 8
        return entries

    ver_dir = None
    for name_id, off_data in dir_entries(rsrc_base):
        if name_id == 16 and (off_data & 0x80000000):
            ver_dir = rsrc_base + (off_data & 0x7FFFFFFF)
            break
    if ver_dir is None:
        return None
    for _, off2 in dir_entries(ver_dir):
        if not (off2 & 0x80000000):
            continue
        lang_dir = rsrc_base + (off2 & 0x7FFFFFFF)
        for _, off3 in dir_entries(lang_dir):
            if off3 & 0x80000000:
                continue
            entry_off = rsrc_base + off3
            if entry_off + 16 > len(data):
                continue
            data_rva, data_size = struct.unpack_from("<II", data, entry_off)
            raw_off = rva_to_off(data_rva)
            if raw_off is None or raw_off + data_size > len(data):
                continue
            blob = data[raw_off:raw_off + data_size]
            sig = blob.find(b"\xbd\x04\xef\xfe")
            if sig != -1 and sig + 24 <= len(blob):
                _, _, fv_ms, fv_ls, pv_ms, pv_ls = struct.unpack_from("<IIIIII", blob, sig)
                fv = f"{(fv_ms >> 16) & 0xFFFF}.{fv_ms & 0xFFFF}.{(fv_ls >> 16) & 0xFFFF}.{fv_ls & 0xFFFF}"
                pv = f"{(pv_ms >> 16) & 0xFFFF}.{pv_ms & 0xFFFF}.{(pv_ls >> 16) & 0xFFFF}.{pv_ls & 0xFFFF}"
                return fv, pv
    return None


def inspect_archive(path, target, manifest):
    mac = target == "macOS"
    prefix = "" if mac else "TrackLab/"
    runtimes = ([MAC_APP+"Resources/data_Kf.TrackLab_macos_"+arch+"/" for arch in ("arm64", "x86_64")]
                if mac else [prefix+"data_Kf.TrackLab_windows_x86_64/"])
    # The only loose JSON files in an export are package metadata. A private
    # circuit may have any filename, and its name must stay out of CI logs.
    metadata = {prefix+"manifest.json"}
    metadata.update(folder+"Kf.TrackLab."+suffix for folder in runtimes
                    for suffix in ("deps.json", "runtimeconfig.json"))
    with zipfile.ZipFile(path) as archive:
        names = set()
        for item in archive.infolist():
            parts = PurePosixPath(item.filename).parts
            require(parts and not item.filename.startswith("/") and "\\" not in item.filename
                    and ":" not in item.filename and ".." not in parts
                    and not stat.S_ISLNK(item.external_attr >> 16),
                    "Unexpected ZIP path " + item.filename)
            key = item.filename.casefold()
            name = parts[-1].casefold().rstrip(" .")
            private = any(p.casefold().rstrip(" .") in {"privatetracks", "logs", "runs", "revisions", "circuits", "timing",
                                                       "mapreferences", "replays", "circuit-postcards"}
                          for p in parts)
            private |= name in {"controller.cfg", "preferences.cfg"} or name.endswith(".tlclip")
            private |= name.endswith(".tracklab") and not (mac and item.filename == MAC_EXE)
            private |= name.endswith((".tracklab.bak", ".json.bak", ".jsonl", ".log",
                                      ".sqlite3", ".sqlite3-shm", ".sqlite3-wal"))
            private |= re.fullmatch(r"tracklab-[0-9]{8}.*\.txt", name) is not None
            private |= name.endswith(".json") and item.filename not in metadata
            require(not private, "Unexpected private circuit, profile or log data in "+target+" archive")
            require(key not in names, "Duplicate entry " + item.filename)
            names.add(key)
        require(archive.testzip() is None, "Invalid ZIP checksum in " + path.name)

        def needed(name):
            require(name in archive.namelist() and archive.getinfo(name).file_size > 0,
                    "Missing or empty " + name)
            return name

        def verify_runtime(data):
            needed(data+"Kf.TrackLab.dll")
            needed(data+("libcoreclr.dylib" if mac else "coreclr.dll"))
            # Frozen 0.1 predates the telemetry database. New builds need
            # both the managed provider and the matching native library.
            if not manifest["buildId"].startswith("0.1-"):
                for dependency in SQLITE_MANAGED:
                    needed(data+dependency)
                needed(data+("libe_sqlite3.dylib" if mac else "e_sqlite3.dll"))

        stamp = json.loads(archive.read(needed(prefix+"manifest.json")))
        require(stamp == manifest, "Wrong manifest in " + path.name)
        if is_04_or_later(manifest):
            verify_intro(archive, needed(prefix+"TrackLab-Intro.mp4"))
        needed(prefix+"Licenses/TrackLab-LICENSE.txt")
        if not manifest["buildId"].startswith("0.1-"):
            needed(prefix+"Licenses/SQLite-LICENSE.txt")
            needed(prefix+"Licenses/Radio-LICENSE.txt")
        if is_05_or_later(manifest) and manifest.get("buildNumber",0)>=67:
            credits=archive.read(needed(prefix+"Licenses/Audio-LICENSE.txt")).decode("utf-8-sig")
            for item in ("Joseph SARDIN", "CC0 1.0", "s0965.html", "s1776.html", "s0235.html", "s1293.html",
                         "gun_release.wav", "gun_tighten.wav", "panel_strike.wav", "rim_strike.wav", "roof_rain.wav"):
                require(item in credits, "Missing pit or impact audio credit in "+target+": "+item)
        if mac:
            needed(MAC_EXE)
            needed(MAC_APP+"Resources/Kf.TrackLab.pck")
            if expects_gamepad(manifest):
                needed("Xbox-controller.txt")
            info = plistlib.loads(archive.read(needed(MAC_APP+"Info.plist")))
            require(info.get("TrackLabBuildID") == manifest["buildId"] and
                    info.get("CFBundleExecutable") == "Kf.TrackLab" and
                    info.get("CFBundleVersion") == manifest["macOS"]["bundleVersion"] and
                    info.get("CFBundleShortVersionString") == manifest["macOS"]["shortVersion"],
                    "Mac bundle version does not match the manifest")
            for arch in ["arm64", "x86_64"]:
                if is_04_or_later(manifest):
                    verify_mac_minimum(info, arch)
                verify_runtime(MAC_APP+"Resources/data_Kf.TrackLab_macos_"+arch+"/")
        else:
            exe_bytes = archive.read(needed(WIN_EXE))
            if exe_bytes.startswith(b"MZ") and isinstance(manifest.get("windows"), dict):
                versions = read_pe_version(exe_bytes)
                require(versions is not None, "Missing PE version resource in " + WIN_EXE)
                expected_file = manifest["windows"].get("fileVersion")
                expected_product = manifest["windows"].get("productVersion")
                if expected_file:
                    require(versions[0] == expected_file,
                            f"Windows FileVersion {versions[0]} does not match manifest {expected_file}")
                if expected_product:
                    require(versions[1] == expected_product,
                            f"Windows ProductVersion {versions[1]} does not match manifest {expected_product}")
            needed(prefix+"TrackLab.pck")
            verify_runtime(prefix+"data_Kf.TrackLab_windows_x86_64/")


def verify_pair(folder, manifest):
    build = manifest["buildId"]
    require(re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}-[0-9]{8}\.[0-9]{6}", build), "Invalid build ID")
    prefix = "TrackLab-"+build+"-"
    files = {target: folder/(prefix+target+".zip") for target in TARGETS}
    checksums = {}
    for entry in (folder/(prefix+"SHA256SUMS.txt")).read_text(encoding="utf-8").splitlines():
        match = re.fullmatch(r"([a-fA-F0-9]{64})  (\S+)", entry)
        require(match and match[2] not in checksums, "Invalid or duplicate checksum")
        checksums[match[2]] = match[1].lower()
    require(set(checksums) == {path.name for path in files.values()}, "Expected exactly two candidate checksums")
    for target, path in files.items():
        require(sha256(path) == checksums[path.name], "Wrong SHA-256 for "+path.name)
        inspect_archive(path, target, manifest)
        print("Verified", path.name, checksums[path.name], flush=True)
    return files


def launch_probe(game, folder, *probes, project=None, timeout=None):
    # A fresh profile per launch prevents a preceding probe or a player's
    # saved controller bindings from influencing the result.
    folder.mkdir()
    temporary = str(folder)+os.sep
    env = dict(os.environ, TMPDIR=temporary, TEMP=temporary, TMP=temporary)
    log = folder/"probe.log"
    path = ["--path", project] if project is not None else []
    # The incident mix records full pit stops in real time, even headlessly.
    if timeout is None:
        timeout = 900 if "--line-adoption-probe" in probes else 300 if "--incident-audio-probe" in probes else 150
    process = subprocess.run([game, "--headless", "--audio-driver", "Dummy", *path,
                              "--log-file", log, "--", "--smoke", *probes],
                             cwd=game.parent, env=env,
                             timeout=timeout,
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    output = log.read_text(encoding="utf-8") if log.is_file() else ""
    return process, output


FAULT = re.compile(r"Handle is not initialized|^\s*(?:(?:SCRIPT )?ERROR:|FATAL:|Unhandled exception|"
                   r"CrashHandlerException|handle_crash:|Fatal error\.)", re.I | re.M)


INTRO_STAGES = {"mesh-upload", "mesh-repair", "display-lifetime", "ident", "warmup-pointer", "warmup-escape", "score", "garage", "reload", "rain",
                "warmup-pointer-gc", "warmup-escape-gc", "slide", "pit", "airport", "monza", "city", "brands", "donington",
                "monster", "jump", "kyalami", "menu-track", "full-song", "mixer", "muted-replay"}
INTRO_OPERATIONS = {"sequence", "mesh", "display-build", "display-retire", "venue-build", "venue-queue", "venue-free", "venue-collect", "menu-frame",
                    "menu-queue", "atmosphere", "film-build", "quality", "quality-frame", "input", "covered-settings",
                    "covered-venues", "covered-effects", "covered-skip", "restore"}
MESH_WORKLOAD = r"Mesh lifetime passed · uploads=180 collections=[1-9][0-9]*\b"


def intro_failure_stage(output, console):
    # Never infer ordering across streams. A late PASS in the other stream
    # cannot tell us where an earlier error occurred. Older builds lack labels.
    stream = console if FAULT.search(console) and not FAULT.search(output) else output
    stage = "unknown"
    for line in stream.splitlines():
        if FAULT.search(line):
            break
        if line == "Intro controls probe passed":
            stage = "after-pass"
        elif line.startswith("INTRO_STAGE "):
            label = line.removeprefix("INTRO_STAGE ")
            if label in INTRO_STAGES:
                stage = label
    return stage


def run_probe(game, folder, marker, *probes, project=None, timeout=None):
    """Wait for teardown, then check both streams and the isolated run, even after PASS."""
    try:
        process, output = launch_probe(game, folder, *probes, project=project, timeout=timeout)
        console = process.stdout.decode("utf-8", errors="replace")
        (folder/"console.log").write_text(console, encoding="utf-8")
    except subprocess.TimeoutExpired as timeout:
        raise ValueError(f"{folder.name} timed out after {timeout.timeout} seconds") from None
    except (OSError, UnicodeError):
        raise ValueError(f"{folder.name} launch or log I/O failed") from None
    phase = "checkpoint reached" if marker in output else "checkpoint missing"
    context = f"{folder.name} failed, {phase}, exit {process.returncode}"
    # Only report recognized symbols. Raw logs can contain local paths and player data.
    combined = output + "\n" + console
    if process.returncode or marker not in output or FAULT.search(combined):
        if "--cards-probe" in probes and marker not in output:
            counts = r"^Circuit cards passed · built-in=([0-9]{1,5}) "
            expected = re.match(counts, marker)
            observed = re.search(counts, output, re.M)
            if expected and observed:
                context += f", bundled cards expected {expected[1]}, got {observed[1]}"
        if "--session-probe" in probes:
            # DrivingContext can contain player data. Report only the location
            # of a matching fixed assertion label in this checkout.
            source = Path(__file__).resolve().parents[1]/"Editor"/"SessionVerification.cs"
            label = re.search(r"Session · ([^\r\n·\"]{1,160}) · ", combined)
            if label and source.is_file():
                literal = '"' + label[1] + '"'
                lines = source.read_text(encoding="utf-8").splitlines()
                hits = [i for i, line in enumerate(lines, 1) if literal in line]
                if len(hits) == 1:
                    context += f", matching label at SessionVerification.cs:{hits[0]}"
        if "--intro-controls-probe" in probes:
            context += f", intro stage={intro_failure_stage(output, console)}"
            detail = re.search(r"^INTRO_CONTEXT ([a-z-]+) (main|background)\r?$", console, re.M)
            if detail and detail[1] in INTRO_OPERATIONS:
                context += f", operation={detail[1]}, thread={detail[2]}"
        # ExceptionUtils and the bridge can repeat before the first game
        # frame. Preserve the getter and its caller in both Windows and Mac logs.
        frames = list(dict.fromkeys(re.findall(r"\b(?:Godot|TrackLab|System)\.[\w.]{1,120}(?=\()", combined)))
        # A first-chance trace can be the only place where the caller still
        # exists. Only pass known symbol formats from this one diagnostic.
        trace = re.search(r"^INTRO_HANDLE (.+)$", console, re.M)
        if trace and "--intro-controls-probe" in probes:
            symbols = [name for name in trace.group(1).strip().split(" -> ")
                       if re.fullmatch(r"(?:Godot|TrackLab)\.[\w.]{1,120}", name)]
            frames = list(dict.fromkeys(symbols + frames))
        reason = "probe failure"
        if "handle is not initialized" in combined.lower():
            reason = "uninitialized handle (#115)"
        elif re.search(r"^\s*at: _ref \(core/variant/array\.cpp:\d+\)", combined, re.M):
            reason = "array reference failure (#194)"
        raise ValueError(f"{context}, {reason}, frames {frames[:4]}")

    # Some probes don't print TRACKLAB_RUN_LOG. Only read their fresh TMP directory.
    runs = list(folder.glob("TrackLab-test-*/runs/tracklab-*.jsonl"))
    require(len(runs) == 1, f"{context}, expected one isolated run log")
    try:
        events = [json.loads(line) for line in runs[0].read_text(encoding="utf-8").splitlines()]
    except (ValueError, OSError):
        raise ValueError(f"{context}, unreadable run log") from None
    require(all(isinstance(e, dict) and isinstance(e.get("kind"), str) for e in events),
            f"{context}, invalid run log")
    require(events and events[-1]["kind"] == "exit" and events[-1].get("message") == "Clean shutdown",
            f"{context}, no clean shutdown")
    diagnostics = [(e["kind"], e.get("message")) for e in events
                   if e["kind"] in ("error", "warning", "exception", "fatal")]
    # The private panel deliberately imports one malformed circuit at the end.
    expected = [("error", "Could not read this test circuit.")] if "--private-panel-probe" in probes else []
    require(diagnostics == expected, f"{context}, unexpected or missing runtime diagnostic")
    startup = next((e.get("message") for e in events if e["kind"] == "startup"), "")
    build = re.search(r"\b\d+(?:\.\d+){1,3}-\d{8}\.\d{6}\b", startup) if isinstance(startup, str) else None
    require(build, f"{context}, missing runtime build ID")
    return output, build[0]


def native_command(tool, *args):
    """Keep extraction paths and tool output out of failures on hosted runners."""
    try:
        result = subprocess.run([tool, *args], stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                text=True, errors="replace")
    except OSError:
        raise ValueError(f"Could not launch {tool}") from None
    require(result.returncode == 0, f"{tool} exited with {result.returncode}")
    return result.stdout


def repeat_teardown(game, manifest):
    checker = Path(__file__).with_name("check_teardown.py").resolve()
    command = [sys.executable, "-B", checker, game, "--repeat", "8"]
    if manifest.get("buildNumber", 0) >= 60:
        command.append("--require-garage-reload")
    # The checker already prints a redacted failure. Avoid a CalledProcessError
    # traceback containing its full command, including both absolute paths.
    try:
        result = subprocess.run(command)
    except OSError:
        raise ValueError("Could not launch teardown checker") from None
    require(result.returncode == 0, f"Teardown checker exited with {result.returncode}")


def check_mesh_lifetime(game, root, manifest):
    if not is_05_or_later(manifest) or manifest.get("buildNumber", 0) < 73:
        return
    # The Intel failure surfaced after ordinary restarts had all passed.
    # Run the same strict workload twice on each native Mac architecture.
    folders = ["mesh-lifetime"]
    if sys.platform == "darwin" and manifest["buildNumber"] >= 90:
        folders.append("mesh-lifetime-repeat")
    for folder in folders:
        verify_mesh_lifetime_run(game, root/folder, manifest)


def verify_mesh_lifetime_run(game, folder, manifest):
    log, build = run_probe(game, folder, "Intro controls probe passed",
                           "--intro-controls-probe", "--mesh-lifetime")
    require(build == manifest["buildId"] and re.search(MESH_WORKLOAD, log),
            "Missing mesh lifetime workload or incorrect build")
    if manifest["buildNumber"] >= 77:
        require("Mesh repairs passed · setups=120 repairs=120" in log.splitlines(),
                "Missing mesh repair workload")
        print("Verified 120 car setups and repairs under collection pressure", flush=True)
    if manifest["buildNumber"] >= 87:
        require(re.search(r"^Intro lifetime passed · warmups=4 collections=[1-9][0-9]*$", log, re.M),
                "Missing warm-up collection workload")
        print("Verified four covered skips under collection pressure", flush=True)
    if manifest["buildNumber"] >= 90:
        require("Display lifetime passed · direct=120 queued=120" in log.splitlines(),
                "Missing display retirement workload")
        print("Verified 120 direct and 120 deferred display car retirements", flush=True)
    print("Verified 180 coachwork uploads under collection pressure on", sys.platform, flush=True)


def check_fps_preferences(game, manifest):
    if is_05_or_later(manifest) and manifest.get("buildNumber", 0) >= 90:
        # check_fps shares the archive fault detector. Import it only for
        # eligible native runs. This tests persistence without a display.
        from check_fps import verify
        verify(game)
        print("Verified FPS preferences over three headless launches on", sys.platform, flush=True)


def smoke_native(files, manifest):
    require(sys.platform in ("darwin","win32"), "Native smoke requires a Mac or Windows runner")
    mac = sys.platform == "darwin"
    archive = files["macOS" if mac else "Windows"]
    with tempfile.TemporaryDirectory(prefix="TrackLab démo ") as directory:
        root = Path(directory).resolve()
        game = root/(MAC_EXE if mac else WIN_EXE)
        if mac:
            native_command("ditto", "-x", "-k", archive, root)
            native_command("codesign", "--verify", "--deep", "--strict", root/"TrackLab.app")
            native_command("lipo", game, "-verify_arch", "arm64", "x86_64")
            if not manifest["buildId"].startswith("0.1-"):
                for arch in ("arm64","x86_64"):
                    native = root/MAC_APP/("Resources/data_Kf.TrackLab_macos_"+arch)/"libe_sqlite3.dylib"
                    native_command("lipo", native, "-verify_arch", arch)
                    if is_04_or_later(manifest):
                        info = plistlib.loads((root/MAC_APP/"Info.plist").read_bytes())
                        for library in native.parent.glob("*.dylib"):
                            loads = native_command("otool", "-arch", arch, "-l", library)
                            minima = re.findall(r"cmd LC_(?:BUILD_VERSION|VERSION_MIN_MACOSX)\s+"
                                                r"cmdsize \d+\s+(?:platform \S+\s+)?"
                                                r"(?:minos|version) ([\d.]+)", loads)
                            require(minima, "Missing deployment target for "+library.name)
                            verify_mac_minimum(info, arch, minima)
        else:
            with zipfile.ZipFile(archive) as z:
                z.extractall(root)
        profile = root/"archive"
        output, build = run_probe(game, profile, "TrackLab editor smoke test passed",
                                  "--tyre-probe", "--archive-probe")
        require(build == manifest["buildId"], "Runtime build ID differs from ZIP")
        # The original 0.1 smoke suite already asserts both voices and reopens
        # the named circuit. Later builds also emit an explicit checkpoint.
        if not manifest["buildId"].startswith("0.1-"):
            require("TRACKLAB_PACKAGED_CHECKS=radio-4,sqlite,save-reopen" in output,
                    "Missing packaged SQLite, save or speech checks")
            databases = list(profile.glob("TrackLab-test-*/telemetry.sqlite3"))
            require(len(databases)==1 and databases[0].stat().st_size>0,
                    "The exported game did not create its isolated telemetry database")
        print("Passed packaged save, reopen, radio and clean exit on", sys.platform, flush=True)
        if expects_gamepad(manifest):
            # The gamepad probe has a dedicated entry point and exits early.
            # Run it separately so it cannot bypass the full archive smoke.
            run_probe(game, root/"gamepad", "Gamepad probe passed", "--gamepad-probe")
            print("Passed simulated gamepad menus and driver handoff on", sys.platform, flush=True)
        if is_04_or_later(manifest):
            # The main smoke advances a muted film. This separate launch also
            # exercises the imported score, controls and restoration after skips.
            run_probe(game, root/"intro-controls", "Intro controls probe passed", "--intro-controls-probe")
            print("Passed packaged intro controls and audio handoff on", sys.platform, flush=True)
            if manifest.get("buildNumber", 0) >= 56:
                run_probe(game, root/"loading", "Loading screen probe passed", "--loading-probe")
                print("Passed packaged loading media, rotation and mixer on", sys.platform, flush=True)
        # Reproduce #191 and #194 against the exact same staged binaries on
        # Windows, Intel Mac and Apple silicon. Keep earlier release gates intact.
        if is_05_or_later(manifest):
            if manifest.get("buildNumber", 0) >= 69:
                build_number = manifest["buildNumber"]
                cards = (40 if build_number >= 130 else
                         28 if build_number >= 127 else
                         18 if build_number >= 103 else
                         17 if build_number >= 85 else 14)
                run_probe(game, root/"cards", f"Circuit cards passed · built-in={cards} ", "--cards-probe")
                print("Verified", cards, "bundled circuit cards in the packaged game on", sys.platform, flush=True)
            repeat_teardown(game, manifest)
        check_mesh_lifetime(game, root, manifest)
        check_fps_preferences(game, manifest)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, help="directory with the two versioned ZIPs and SHA256SUMS.txt")
    parser.add_argument("--inspect-only", action="store_true", help="verify ZIP contents without launching")
    parser.add_argument("--manifest", type=Path, help="trusted reference manifest for a previous release")
    options = parser.parse_args()
    if options.manifest:
        manifest = json.loads(options.manifest.read_text(encoding="utf-8"))
    else:
        script = Path(__file__).with_name("version.mjs").resolve()
        manifest = json.loads(subprocess.check_output(["node",script,"manifest"]))
    files = verify_pair(options.folder.resolve(),manifest)
    if not options.inspect_only:
        smoke_native(files,manifest)


if __name__ == "__main__":
    main()

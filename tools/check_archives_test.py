"""Small fixture checks for the release gate. No executable is launched."""
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path
import plistlib
import struct
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from check_archives import (MAC_APP, MAC_EXE, WIN_EXE, check_fps_preferences, check_mesh_lifetime, native_command, read_pe_version, repeat_teardown,
                            run_probe, sha256, verify_pair, verify_mac_minimum)
from check_teardown import verify


class ArchiveChecks(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="TrackLab élève ")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.film = self.root/"TrackLab-Intro.mp4"
        self.film.write_bytes(b"\x00\x00\x00\x14ftypmp42\x00\x00\x00\x00isom")
        reference = patch("check_archives.INTRO", self.film)
        reference.start()
        self.addCleanup(reference.stop)
        self.manifest = {
            "buildId": "0.2-20261215.223221",
            "macOS": {"shortVersion": "0.2.0", "bundleVersion": "17"}
        }

    def candidates(self, omit=None, mismatch=False, minimum=None, extra=None, wrong_film=None):
        stamp = json.dumps(self.manifest)
        prefix = "TrackLab-" + self.manifest["buildId"] + "-"
        metadata = {"TrackLabBuildID": self.manifest["buildId"], "CFBundleExecutable": "Kf.TrackLab",
                    "CFBundleVersion": "17", "CFBundleShortVersionString": "0.2.0"}
        if minimum:
            metadata["LSMinimumSystemVersionByArchitecture"] = minimum
        mac = {
            MAC_EXE: "exe", MAC_APP+"Resources/Kf.TrackLab.pck": "pack",
            MAC_APP+"Info.plist": plistlib.dumps(metadata),
            "manifest.json": stamp, "Licenses/TrackLab-LICENSE.txt": "licence",
        }
        if self.manifest["buildId"].startswith(("0.3-", "0.4-", "0.5-", "0.6-", "0.7-")):
            mac["Xbox-controller.txt"] = "pair and test"
        for arch in ("arm64","x86_64"):
            data = MAC_APP+"Resources/data_Kf.TrackLab_macos_"+arch+"/"
            mac[data+"libcoreclr.dylib"] = "runtime"
            mac[data+"Kf.TrackLab.dll"] = "managed"
            mac[data+"libe_sqlite3.dylib"] = "native"
        win = {
            WIN_EXE: "exe", "TrackLab/TrackLab.pck": "pack",
            "TrackLab/data_Kf.TrackLab_windows_x86_64/coreclr.dll": "runtime",
            "TrackLab/data_Kf.TrackLab_windows_x86_64/Kf.TrackLab.dll": "managed",
            "TrackLab/data_Kf.TrackLab_windows_x86_64/e_sqlite3.dll": "native",
            "TrackLab/manifest.json": "{}" if mismatch else stamp,
            "TrackLab/Licenses/TrackLab-LICENSE.txt": "licence"
        }
        for data, entries in [(MAC_APP+"Resources/data_Kf.TrackLab_macos_arm64/",mac),
                              (MAC_APP+"Resources/data_Kf.TrackLab_macos_x86_64/",mac),
                              ("TrackLab/data_Kf.TrackLab_windows_x86_64/",win)]:
            entries[data+"Kf.TrackLab.deps.json"] = "{}"
            entries[data+"Kf.TrackLab.runtimeconfig.json"] = "{}"
            for name in ("Microsoft.Data.Sqlite.dll", "SQLitePCLRaw.batteries_v2.dll",
                         "SQLitePCLRaw.core.dll", "SQLitePCLRaw.provider.e_sqlite3.dll"):
                entries[data+name] = "managed"
        hashes = []
        for target, entries in [("macOS",mac),("Windows",win)]:
            if self.manifest["buildId"].startswith(("0.4-", "0.5-", "0.6-", "0.7-")):
                movie = self.film.read_bytes()
                if target == wrong_film:
                    movie = movie[:-1] + bytes([movie[-1] ^ 1])
                entries[("TrackLab/" if target=="Windows" else "")+"TrackLab-Intro.mp4"] = movie
            if extra and extra[0] == target:
                entries[extra[1]] = "private data"
            licences=("TrackLab/" if target=="Windows" else "")+"Licenses/"
            entries[licences+"SQLite-LICENSE.txt"]="licence"
            entries[licences+"Radio-LICENSE.txt"]="licence"
            entries.setdefault(licences+"Audio-LICENSE.txt",
                               (Path(__file__).resolve().parents[1]/"Assets"/"Audio-LICENSE.txt").read_bytes())
            file = self.root/(prefix+target+".zip")
            with zipfile.ZipFile(file,"w") as archive:
                for name, value in entries.items():
                    if name != omit:
                        archive.writestr(name,value)
            hashes.append(sha256(file)+"  "+file.name)
        (self.root/(prefix+"SHA256SUMS.txt")).write_text("\n".join(hashes)+"\n",encoding="utf-8")

    def test_pit_credits_ship_on_both_platforms(self):
        self.manifest.update(buildId="0.5-20261222.101533",buildNumber=67)
        floors=dict(arm64="14.0", x86_64="14.0")
        self.film.write_bytes(self.film.read_bytes()+bytes(1024*1024))
        self.candidates(minimum=floors)
        verify_pair(self.root,self.manifest)
        for target,prefix in (("macOS",""),("Windows","TrackLab/")):
            name=prefix+"Licenses/Audio-LICENSE.txt"
            self.candidates(minimum=floors,omit=name)
            with self.assertRaisesRegex(ValueError,"Missing or empty .*Audio-LICENSE"):
                verify_pair(self.root,self.manifest)
            self.candidates(minimum=floors,extra=(target,name))
            with self.assertRaisesRegex(ValueError,"Missing pit or impact audio credit"):
                verify_pair(self.root,self.manifest)

    def test_standalone_film_matches_checkout_in_each_zip(self):
        self.manifest["buildId"] = "0.4-20261222.014918"
        floors = dict(arm64="14.0", x86_64="14.0")
        self.film.write_bytes(self.film.read_bytes() + bytes(1024 * 1024))
        self.candidates(minimum=floors)
        verify_pair(self.root, self.manifest)
        for target, prefix in (("macOS", ""), ("Windows", "TrackLab/")):
            with self.subTest(target=target):
                self.candidates(minimum=floors, omit=prefix+"TrackLab-Intro.mp4")
                with self.assertRaisesRegex(ValueError, "Missing or empty .*TrackLab-Intro"):
                    verify_pair(self.root, self.manifest)
                self.candidates(minimum=floors, wrong_film=target)
                with self.assertRaisesRegex(ValueError, "Wrong standalone film"):
                    verify_pair(self.root, self.manifest)
        self.film.write_bytes(b"version https://git-lfs.github.com/spec/v1")
        self.candidates(minimum=floors)
        with self.assertRaisesRegex(ValueError, "Invalid reference TrackLab-Intro"):
            verify_pair(self.root, self.manifest)

    def test_mac_minimum_matches_native_dependencies(self):
        self.manifest["buildId"] = "0.4-20261217.123456"
        floors = dict(arm64="14.0", x86_64="14.00")
        self.candidates(minimum=floors)
        verify_pair(self.root, self.manifest)
        for arch in floors:
            self.candidates(minimum={**floors, arch: "13.6"})
            with self.assertRaisesRegex(ValueError, "Mac minimum for "+arch):
                verify_pair(self.root, self.manifest)
            with self.assertRaisesRegex(ValueError, "Mac minimum for "+arch):
                verify_mac_minimum({"LSMinimumSystemVersion": "14.0"}, arch, ["14.0.1"])

    def test_rejects_private_data_even_with_valid_checksums(self):
        for target, root in (("Windows", "TrackLab/"), ("macOS", MAC_APP+"Resources/")):
            for name in ("Logs/session.txt", "PrivateTracks/project.bin", "seCreT.TRACKLAB", "Secret.json",
                         "Preferences.cfg", "controller.cfg", "clip.tlclip", "MapReferences/source.map",
                         "Replays/clip.tmp", "cache/circuit-postcards/private.png",
                         "backup.JSON.bak", "runs/play.jsonl", "tracklab-20261217.txt", "telemetry.sqlite3-wal"):
                self.candidates(extra=(target, root+name))
                with self.subTest(target=target, name=name), self.assertRaisesRegex(ValueError, "Unexpected private") as error:
                    verify_pair(self.root, self.manifest)
                self.assertNotIn(name, str(error.exception))

    def test_digest(self):
        self.candidates()
        files = verify_pair(self.root,self.manifest)
        with files["macOS"].open("ab") as archive:
            archive.write(b"changed")
        with self.assertRaisesRegex(ValueError,"SHA-256"):
            verify_pair(self.root,self.manifest)

    def test_payload(self):
        for missing in [MAC_APP+"Resources/data_Kf.TrackLab_macos_arm64/libcoreclr.dylib",
                        MAC_APP+"Resources/data_Kf.TrackLab_macos_x86_64/Kf.TrackLab.dll",
                        "TrackLab/data_Kf.TrackLab_windows_x86_64/coreclr.dll",
                        "TrackLab/Licenses/SQLite-LICENSE.txt","Licenses/Radio-LICENSE.txt",
                        MAC_APP+"Resources/Kf.TrackLab.pck","TrackLab/TrackLab.pck"]:
            self.candidates(omit=missing)
            with self.subTest(missing=missing), self.assertRaisesRegex(ValueError,"Missing or empty"):
                verify_pair(self.root,self.manifest)

    def test_manifest(self):
        self.candidates(mismatch=True)
        with self.assertRaisesRegex(ValueError,"Wrong manifest"):
            verify_pair(self.root,self.manifest)

    def test_controller_guide_in_new_mac_packages(self):
        self.manifest["buildId"] = "0.3-20261216.123456"
        self.candidates()
        verify_pair(self.root, self.manifest)
        self.candidates(omit="Xbox-controller.txt")
        with self.assertRaisesRegex(ValueError, "Xbox-controller"):
            verify_pair(self.root, self.manifest)

    @patch("check_archives.subprocess.run")
    def test_handle_error_overrides_successful_probe(self, launch):
        marker = "Gamepad probe passed"
        error = "ERROR: System.InvalidOperationException: Handle is not initialized."
        for source in ("console", "log"):
            def fake_game(args, **kwargs):
                log = args[args.index("--log-file")+1]
                log.write_text(marker + ("\n"+error if source=="log" else ""), encoding="utf-8")
                launch.return_value.stdout = error.encode() if source=="console" else b""
                launch.return_value.returncode = 0
                return launch.return_value
            launch.side_effect = fake_game
            with self.subTest(source=source), self.assertRaisesRegex(ValueError, "#115"):
                run_probe(self.root/"game", self.root/source, marker, "--gamepad-probe")

    @patch("check_archives.subprocess.run")
    def test_intro_fault_reports_only_fixed_stages_before_first_error(self, launch):
        marker = "Intro controls probe passed"
        error = "ERROR: Handle is not initialized."
        private = "private-fixture"
        stages = f"INTRO_STAGE ident\nINTRO_STAGE reload\nINTRO_STAGE {private}\n"
        for i, (log, console, expected) in enumerate([
            (stages+error+"\nINTRO_STAGE rain\n"+marker, "", "reload"),
            ('INTRO_STAGE mesh-upload\nERROR: Condition "!success" is true.\n'
             '   at: _ref (core/variant/array.cpp:67)\nINTRO_STAGE ident\n'+marker, "", "mesh-upload"),
            (marker, "INTRO_STAGE city\r\n"+error, "city"),
            (marker, "INTRO_STAGE warmup-escape-gc\r\n"+error, "warmup-escape-gc"),
            (marker, "INTRO_STAGE warmup-pointer-gc\r\n"+error, "warmup-pointer-gc"),
            (marker, "INTRO_STAGE airport\nINTRO_HANDLE Godot.MeshInstance3D.get_Mesh -> "
             f"TrackLab.RaceCar.InitDamage -> {private}\n"+error, "airport"),
            ("INTRO_STAGE muted-replay\n"+error+"\n"+
             ("Godot.Bridge.ScriptManagerBridge.SwapGCHandleForType()\n"
              "Godot.NativeInterop.ExceptionUtils.LogException()\n")*2+
             f"Godot.MeshInstance3D.get_Mesh()\nTrackLab.RaceCar.InitDamage() in {private}\n"+marker,
             "", "muted-replay"),
            (marker, error, "unknown"),
            (f"INTRO_STAGE rain {private}\n{error}", "", "unknown"),
            (marker+"\n"+error, "", "after-pass"),
        ]):
            def fake_game(args, **kwargs):
                args[args.index("--log-file")+1].write_text(log, encoding="utf-8")
                return subprocess.CompletedProcess(args, 0, stdout=console.encode())
            launch.side_effect = fake_game
            with self.subTest(case=i), self.assertRaisesRegex(ValueError, "intro stage="+expected) as failed:
                run_probe(self.root/"game", self.root/f"intro-{i}", marker, "--intro-controls-probe")
            if expected=="mesh-upload":
                self.assertIn("array reference failure (#194)", str(failed.exception))
                self.assertNotIn("array.cpp", str(failed.exception))
            if expected in ("airport","muted-replay"):
                self.assertIn("TrackLab.RaceCar.InitDamage", str(failed.exception))
                self.assertIn("Godot.MeshInstance3D.get_Mesh", str(failed.exception))
            self.assertNotIn(private, str(failed.exception))

    @patch("check_archives.subprocess.run")
    def test_intro_context_is_limited_to_known_operations_and_thread_roles(self, launch):
        error = "ERROR: Handle is not initialized."
        for i, (detail, expected) in enumerate([
            ("film-build main", "operation=film-build, thread=main"),
            ("covered-venues background", "operation=covered-venues, thread=background"),
            ("private-fixture main", None),
            ("film-build 12345", None),
            ("menu-frame main private-fixture", None),
        ]):
            def fake_game(args, **kwargs):
                args[args.index("--log-file")+1].write_text("INTRO_STAGE warmup-pointer\n"+error, encoding="utf-8")
                return subprocess.CompletedProcess(args, 1, stdout=f"INTRO_CONTEXT {detail}\r\n".encode())
            launch.side_effect = fake_game
            with self.subTest(case=i), self.assertRaisesRegex(ValueError, "intro stage=warmup-pointer") as failed:
                run_probe(self.root/"game", self.root/f"intro-context-{i}", "Intro controls probe passed",
                          "--intro-controls-probe", "--mesh-lifetime")
            message = str(failed.exception)
            if expected:
                self.assertIn(expected, message)
            else:
                self.assertNotIn("operation=", message)
                self.assertNotIn("thread=", message)
            self.assertNotIn("private-fixture", message)
            self.assertNotIn("12345", message)

    @patch("check_archives.subprocess.run")
    def test_controller_probe_requires_its_own_checkpoint(self, launch):
        def fake_game(args, **kwargs):
            self.assertEqual(args[-3:], ["--", "--smoke", "--gamepad-probe"])
            log = args[args.index("--log-file")+1]
            self.assertEqual(Path(kwargs["env"]["TMPDIR"]), log.parent)
            log.write_text("TrackLab editor smoke test passed", encoding="utf-8")
            return launch.return_value
        launch.return_value.returncode = 0
        launch.return_value.stdout = b""
        launch.side_effect = fake_game
        with self.assertRaisesRegex(ValueError, "gamepad failed"):
            run_probe(self.root/MAC_EXE, self.root/"gamepad", "Gamepad probe passed", "--gamepad-probe")

    @patch("check_archives.subprocess.run")
    def test_native_failure_reports_status_without_raw_output(self, launch):
        private = "/Users/private-fixture/saved.tracklab"
        marker = "Intro controls probe passed"
        stack = f"\nat Godot.NativeInterop.SetGodotObjectPtr() in {private}"
        for i, (code, fault, message, expected) in enumerate([
            (0, "Handle is not initialized", "", "uninitialized handle"),
            (0, "ERROR: late teardown", "", "probe failure"),
            (1, "", "", "exit 1"),
            (0, "", json.dumps({"kind":"warning","message":private}), "diagnostic"),
            (0, "", private, "unreadable run log"),
        ]):
            folder = self.root/f"intro-controls-{i}"
            def fake_game(args, **kwargs):
                (folder/"probe.log").write_text(f"{marker}\n{private}", encoding="utf-8")
                runs = folder/"TrackLab-test-123"/"runs"
                runs.mkdir(parents=True)
                (runs/"tracklab-test.jsonl").write_text(
                    message+'\n{"kind":"exit","message":"Clean shutdown"}', encoding="utf-8")
                return subprocess.CompletedProcess(args, code, stdout=(fault+stack).encode())
            launch.side_effect = fake_game
            printed = StringIO()
            with self.subTest(case=i), redirect_stdout(printed):
                with self.assertRaisesRegex(ValueError, expected) as failed:
                    run_probe(self.root/MAC_EXE, folder, marker, "--intro-controls-probe")
                detail = str(failed.exception)
                self.assertIn(f"checkpoint reached, exit {code}", detail)
                self.assertNotIn(private, detail+printed.getvalue())
                if fault:
                    self.assertIn("Godot.NativeInterop.SetGodotObjectPtr", detail)

    @patch("check_archives.subprocess.run")
    def test_commands_hide_private_paths_and_select_build_gate(self, launch):
        game = self.root/MAC_EXE
        launch.return_value.returncode = 1
        launch.return_value.stdout = str(game)
        with self.assertRaisesRegex(ValueError, "^codesign exited with 1$"):
            native_command("codesign", "--verify", game)
        for build in (59, 60):
            with self.assertRaisesRegex(ValueError, "^Teardown checker exited with 1$"):
                repeat_teardown(game, {"buildNumber":build})
            self.assertEqual("--require-garage-reload" in launch.call_args.args[0], build >= 60)
        launch.side_effect = subprocess.TimeoutExpired([str(game)], 150)
        with self.assertRaisesRegex(ValueError, "^intro-controls timed out after 150 seconds$"):
            run_probe(game, self.root/"intro-controls", "Intro controls probe passed", "--intro-controls-probe")

    @patch("check_archives.subprocess.run")
    def test_teardown_checks_after_pass(self, launch):
        vehicle = ("Gantry, marshal panels, 11 vehicle lamp sets and recovery beacons passed\n"
                   "Vehicle stress PASS · setups=30 markings=4710 wheel repairs=30\n")
        intro = ("INTRO controls · pointer, Escape, F6, Space, music gain and persisted mute passed\n"
                 "Intro controls probe passed\n")

        def fake_game(args, **kwargs):
            folder = Path(kwargs["env"]["TMP"])
            self.assertEqual(args[-3:], ["--", "--smoke", f"--{probe}-probe"])
            self.assertEqual(args[args.index("--audio-driver")+1], "Dummy")
            self.assertEqual(args[args.index("--path")+1], self.root)
            log = args[args.index("--log-file")+1]
            self.assertEqual(log.parent, folder)
            log.write_text(output, encoding="utf-8")
            runs = folder/"TrackLab-test-123"/"runs"
            runs.mkdir(parents=True)
            (runs/"tracklab-test.jsonl").write_text(
                '{"kind":"startup","message":"Release 0.4 (0.4-20261222.021519)"}\n'+exit_event,
                encoding="utf-8")
            return launch.return_value

        launch.side_effect = fake_game
        clean = '{"kind":"exit","message":"Clean shutdown"}'
        for i, (output, code, console, exit_event, failure) in enumerate([
            (vehicle, 0, b"", clean, None),
            (intro, 0, b"", clean, None),
            (vehicle, 1, b"", clean, "exit 1"),
            (vehicle.replace("4710", "471"), 0, b"", clean, "workload"),
            (vehicle.replace("11 vehicle", "10 vehicle"), 0, b"", clean, "workload"),
            (vehicle, 0, b"", "", "clean shutdown"),
            (intro, 0, b"", '{"kind":"warning"}\n'+clean, "diagnostic"),
            (intro, 0, b"Handle is not initialized", clean, "uninitialized handle"),
            (intro+"ERROR: late failure\n", 0, b"", clean, "checkpoint reached"),
            (intro, 0, b"", clean, "missing garage reload"),
            (intro+"Intro garage reload and replay skip passed\n", 0, b"", clean, None),
        ]):
            probe = "intro-controls" if output.startswith("INTRO") else "vehicle-stress"
            launch.return_value.returncode = code
            launch.return_value.stdout = console
            args = (self.root/"godot", self.root, self.root/str(i), probe, i >= 9)
            with self.subTest(case=i):
                if failure:
                    with self.assertRaisesRegex(ValueError, failure):
                        verify(*args)
                else:
                    self.assertEqual(verify(*args), "0.4-20261222.021519")

    @patch("check_teardown.run_probe")
    def test_mesh_lifetime_requires_complete_uploads_and_collection(self, run):
        skips = "pointer, Escape, F6, Space, music gain and persisted mute passed\n"
        for marker in ("", "uploads=179 collections=20", "uploads=180 collections=0", "uploads=180 collections=20"):
            run.return_value = (skips+"Mesh lifetime passed · "+marker, "fixture")
            def probe():
                return verify(self.root/"game", None, self.root, "intro-controls", mesh_lifetime=True)
            with self.subTest(marker=marker):
                if marker == "uploads=180 collections=20":
                    self.assertEqual(probe(), "fixture")
                else:
                    with self.assertRaisesRegex(ValueError, "incorrect workload"):
                        probe()
                run.assert_called_with(self.root/"game", self.root, "Intro controls probe passed",
                                       "--intro-controls-probe", "--mesh-lifetime", project=None)

    @patch("check_archives.run_probe")
    def test_native_mesh_lifetime_gate(self, run):
        game = self.root/"game"
        for version, number in (("0.4", 73), ("0.5", 72)):
            check_mesh_lifetime(game, self.root, {"buildId": version+"-test", "buildNumber": number})
        run.assert_not_called()
        current = {"buildId": "0.5-test", "buildNumber": 73}
        log = "Mesh lifetime passed · uploads=180 collections=10"
        run.return_value = (log, "0.5-test")
        check_mesh_lifetime(game, self.root, current)
        run.assert_called_once_with(game, self.root/"mesh-lifetime", "Intro controls probe passed",
                                    "--intro-controls-probe", "--mesh-lifetime")
        for result in ((log, "0.5-other"), ("", "0.5-test")):
            run.return_value = result
            with self.assertRaisesRegex(ValueError, "mesh lifetime workload"):
                check_mesh_lifetime(game, self.root, current)

    @patch("check_archives.run_probe")
    def test_repairs_required_from_preview_77(self, run):
        manifest = {"buildId": "0.5-test", "buildNumber": 77}
        log = "Mesh lifetime passed · uploads=180 collections=10"
        for marker in ("", "Mesh repairs passed · setups=120 repairs=119"):
            run.return_value = (marker+"\n"+log, "0.5-test")
            with self.assertRaisesRegex(ValueError, "mesh repair workload"):
                check_mesh_lifetime(self.root/"game", self.root, manifest)
        run.return_value = ("Mesh repairs passed · setups=120 repairs=120\n"+log, "0.5-test")
        check_mesh_lifetime(self.root/"game", self.root, manifest)

    @patch("check_archives.run_probe")
    def test_covered_warmups_required_from_preview_87(self, run):
        manifest = {"buildId": "0.5-test", "buildNumber": 86}
        log = "Mesh lifetime passed · uploads=180 collections=10\nMesh repairs passed · setups=120 repairs=120\n"
        run.return_value = (log, "0.5-test")
        check_mesh_lifetime(self.root/"game", self.root, manifest)
        manifest["buildNumber"] = 87
        for marker in ("", "Intro lifetime passed · warmups=3 collections=10", "Intro lifetime passed · warmups=4 collections=0"):
            run.return_value = (log+marker, "0.5-test")
            with self.assertRaisesRegex(ValueError, "warm-up collection workload"):
                check_mesh_lifetime(self.root/"game", self.root, manifest)
        run.return_value = (log+"Intro lifetime passed · warmups=4 collections=57\n", "0.5-test")
        check_mesh_lifetime(self.root/"game", self.root, manifest)

    @patch("check_archives.run_probe")
    def test_display_lifetime_required_from_preview_90(self, run):
        manifest = {"buildId": "0.5-test", "buildNumber": 89}
        log = ("Mesh lifetime passed · uploads=180 collections=10\n"
               "Mesh repairs passed · setups=120 repairs=120\n"
               "Intro lifetime passed · warmups=4 collections=57\n")
        run.return_value = (log, "0.5-test")
        check_mesh_lifetime(self.root/"game", self.root, manifest)
        marker = "Display lifetime passed · direct=120 queued=120"
        for number in (90, 91):
            manifest["buildNumber"] = number
            for bad in ("", "noise "+marker, marker+"0", marker.replace("direct=120", "direct=119"),
                        marker.replace("queued=120", "queued=119")):
                run.return_value = (log+bad+"\n", "0.5-test")
                with self.subTest(build=number, bad=bad), self.assertRaisesRegex(ValueError, "display retirement workload"):
                    check_mesh_lifetime(self.root/"game", self.root, manifest)
            run.return_value = (log+marker+"\r\n", "0.5-test")
            check_mesh_lifetime(self.root/"game", self.root, manifest)

    @patch("check_archives.run_probe")
    def test_mac_repeats_strict_lifetime_in_a_new_profile_from_preview_90(self, run):
        game = self.root/"game"
        log = ("Mesh lifetime passed · uploads=180 collections=10\n"
               "Mesh repairs passed · setups=120 repairs=120\n"
               "Intro lifetime passed · warmups=4 collections=57\n"
               "Display lifetime passed · direct=120 queued=120\n")
        for platform, number, repeats in (("darwin", 89, 1), ("win32", 90, 1),
                                          ("darwin", 90, 2), ("darwin", 91, 2), ("darwin", 127, 2)):
            with self.subTest(platform=platform, number=number), patch("check_archives.sys.platform", platform):
                run.reset_mock()
                build = "0.6-test" if number == 127 else "0.5-test"
                run.return_value = (log, build)
                check_mesh_lifetime(game, self.root, {"buildId": build, "buildNumber": number})
                self.assertEqual(run.call_count, repeats)
                folders = ["mesh-lifetime", "mesh-lifetime-repeat"][:repeats]
                for call, folder in zip(run.call_args_list, folders):
                    self.assertEqual(call.args, (game, self.root/folder, "Intro controls probe passed",
                                                 "--intro-controls-probe", "--mesh-lifetime"))
        with patch("check_archives.sys.platform", "darwin"):
            for bad, reason in (((log.replace("queued=120", "queued=119"), "0.5-test"), "display retirement"),
                                ((log, "0.5-other"), "incorrect build"),
                                (ValueError("late engine error"), "late engine error")):
                run.side_effect = [(log, "0.5-test"), bad]
                with self.subTest(reason=reason), self.assertRaisesRegex(ValueError, reason):
                    check_mesh_lifetime(game, self.root, {"buildId": "0.5-test", "buildNumber": 90})

    @patch("check_fps.verify")
    def test_native_fps_preferences_from_preview_90(self, verify_fps):
        game = self.root/"game"
        for version, number in (("0.4", 90), ("0.5", 89)):
            check_fps_preferences(game, {"buildId": version+"-test", "buildNumber": number})
        verify_fps.assert_not_called()
        for platform, number in (("darwin", 90), ("win32", 90), ("darwin", 91), ("win32", 127)):
            with self.subTest(platform=platform, number=number), patch("check_archives.sys.platform", platform):
                verify_fps.reset_mock()
                build = "0.6-test" if number == 127 else "0.5-test"
                check_fps_preferences(game, {"buildId": build, "buildNumber": number})
                verify_fps.assert_called_once_with(game)
        verify_fps.side_effect = ValueError("FPS restart failed")
        with self.assertRaisesRegex(ValueError, "FPS restart failed"):
            check_fps_preferences(game, {"buildId": "0.5-test", "buildNumber": 90})

    def test_sqlite_required_per_runtime(self):
        for data, native in [(MAC_APP+"Resources/data_Kf.TrackLab_macos_arm64/","libe_sqlite3.dylib"),
                             (MAC_APP+"Resources/data_Kf.TrackLab_macos_x86_64/","libe_sqlite3.dylib"),
                             ("TrackLab/data_Kf.TrackLab_windows_x86_64/","e_sqlite3.dll")]:
            for dependency in [native,"Microsoft.Data.Sqlite.dll","SQLitePCLRaw.batteries_v2.dll",
                               "SQLitePCLRaw.core.dll","SQLitePCLRaw.provider.e_sqlite3.dll"]:
                missing = data+dependency
                self.candidates(omit=missing)
                with self.subTest(missing=missing), self.assertRaisesRegex(ValueError,"Missing or empty"):
                    verify_pair(self.root,self.manifest)

    @staticmethod
    def _synthetic_pe(file_version, product_version):
        """Build a minimal valid PE32+ executable with an RT_VERSION VS_FIXEDFILEINFO block."""
        def pack_ver(text):
            a, b, c, d = (int(x) for x in text.split("."))
            return ((a << 16) | b, (c << 16) | d)

        fv_ms, fv_ls = pack_ver(file_version)
        pv_ms, pv_ls = pack_ver(product_version)
        ffi = struct.pack("<IIIIIIIIIIIII", 0xFEEF04BD, 0x00010000, fv_ms, fv_ls, pv_ms, pv_ls,
                          0x3F, 0, 0x40004, 1, 0, 0, 0)
        rsrc_rva = 0x1000
        # Three resource directories (24 bytes each) + 16-byte data entry = 88 bytes before blob.
        dir1 = struct.pack("<IIHHHHII", 0, 0, 0, 0, 0, 1, 16, 0x80000000 | 24)
        dir2 = struct.pack("<IIHHHHII", 0, 0, 0, 0, 0, 1, 1, 0x80000000 | 48)
        dir3 = struct.pack("<IIHHHHII", 0, 0, 0, 0, 0, 1, 0x0409, 72)
        data_entry = struct.pack("<IIII", rsrc_rva + 88, len(ffi), 0, 0)
        rsrc = dir1 + dir2 + dir3 + data_entry + ffi

        pe_off = 0x80
        dos = bytearray(pe_off)
        dos[0:2] = b"MZ"
        struct.pack_into("<I", dos, 0x3C, pe_off)
        opt_size = 240  # PE32+ optional header with 16 data directories
        coff = struct.pack("<HHIIIHH", 0x8664, 1, 0, 0, 0, opt_size, 0x22)
        opt = bytearray(opt_size)
        struct.pack_into("<H", opt, 0, 0x20B)
        struct.pack_into("<II", opt, 112 + 16, rsrc_rva, len(rsrc))
        rsrc_file_off = 0x200
        sec = struct.pack("<8sIIIIIIHHI", b".rsrc\x00\x00\x00", len(rsrc), rsrc_rva, len(rsrc),
                          rsrc_file_off, 0, 0, 0, 0, 0x40000040)
        headers = bytes(dos) + b"PE\x00\x00" + coff + bytes(opt) + sec
        return headers.ljust(rsrc_file_off, b"\x00") + rsrc

    def test_windows_pe_file_version_matches_manifest(self):
        self.manifest["windows"] = {"fileVersion": "0.7.0.130", "productVersion": "0.7.0.130"}
        good_pe = self._synthetic_pe("0.7.0.130", "0.7.0.130")
        self.assertEqual(read_pe_version(good_pe), ("0.7.0.130", "0.7.0.130"))
        self.candidates(extra=("Windows", WIN_EXE))
        # Replace stub WIN_EXE with valid PE and update SHA256SUMS.
        def write_win_exe(blob):
            prefix = "TrackLab-" + self.manifest["buildId"] + "-"
            win_zip = self.root / (prefix + "Windows.zip")
            mac_zip = self.root / (prefix + "macOS.zip")
            with zipfile.ZipFile(win_zip) as old:
                items = [(info.filename, old.read(info.filename)) for info in old.infolist() if info.filename != WIN_EXE]
            with zipfile.ZipFile(win_zip, "w") as new:
                for name, payload in items:
                    new.writestr(name, payload)
                new.writestr(WIN_EXE, blob)
            sums = "\n".join(f"{sha256(p)}  {p.name}" for p in (mac_zip, win_zip)) + "\n"
            (self.root / (prefix + "SHA256SUMS.txt")).write_text(sums, encoding="utf-8")

        write_win_exe(good_pe)
        verify_pair(self.root, self.manifest)

        write_win_exe(self._synthetic_pe("0.7.0.129", "0.7.0.130"))
        with self.assertRaisesRegex(ValueError, "Windows FileVersion 0.7.0.129 does not match manifest 0.7.0.130"):
            verify_pair(self.root, self.manifest)

        write_win_exe(self._synthetic_pe("0.7.0.130", "0.7.0.999"))
        with self.assertRaisesRegex(ValueError, "Windows ProductVersion 0.7.0.999 does not match manifest 0.7.0.130"):
            verify_pair(self.root, self.manifest)

        write_win_exe(b"MZ" + b"\x00" * 128)
        with self.assertRaisesRegex(ValueError, "Missing PE version resource"):
            verify_pair(self.root, self.manifest)


if __name__ == "__main__":
    unittest.main()

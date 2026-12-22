"""Small fixture checks for the release gate. No executable is launched."""
import json
from pathlib import Path
import plistlib
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from check_archives import MAC_APP, MAC_EXE, WIN_EXE, run_probe, sha256, verify_pair, verify_mac_minimum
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
        if self.manifest["buildId"].startswith(("0.3-", "0.4-")):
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
            if self.manifest["buildId"].startswith("0.4-"):
                movie = self.film.read_bytes()
                if target == wrong_film:
                    movie = movie[:-1] + bytes([movie[-1] ^ 1])
                entries[("TrackLab/" if target=="Windows" else "")+"TrackLab-Intro.mp4"] = movie
            if extra and extra[0] == target:
                entries[extra[1]] = "private data"
            licences=("TrackLab/" if target=="Windows" else "")+"Licenses/"
            entries[licences+"SQLite-LICENSE.txt"]="licence"
            entries[licences+"Radio-LICENSE.txt"]="licence"
            file = self.root/(prefix+target+".zip")
            with zipfile.ZipFile(file,"w") as archive:
                for name, value in entries.items():
                    if name != omit:
                        archive.writestr(name,value)
            hashes.append(sha256(file)+"  "+file.name)
        (self.root/(prefix+"SHA256SUMS.txt")).write_text("\n".join(hashes)+"\n",encoding="utf-8")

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
        ]):
            probe = "intro-controls" if output.startswith("INTRO") else "vehicle-stress"
            launch.return_value.returncode = code
            launch.return_value.stdout = console
            args = (self.root/"godot", self.root, self.root/str(i), probe)
            with self.subTest(case=i):
                if failure:
                    with self.assertRaisesRegex(ValueError, failure):
                        verify(*args)
                else:
                    self.assertEqual(verify(*args), "0.4-20261222.021519")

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


if __name__ == "__main__":
    unittest.main()

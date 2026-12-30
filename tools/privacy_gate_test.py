"""Unit tests for tools/privacy_gate.py."""
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
import json
from pathlib import Path
import struct
import tempfile
import unittest
import zlib

from privacy_gate import DEFAULT_MAX_BYTES, main, scan_file, scan_paths, scan_payload, scan_text


def _minimal_png(extra_text: bytes = b"") -> bytes:
    """Create a tiny valid 1x1 PNG, optionally embedding a tEXt metadata chunk."""
    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    sig = b"\x89PNG\r\n\x1a\n"
    ihdr = chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
    idat = chunk(b"IDAT", zlib.compress(b"\x00\x00\x00\x00"))
    text = chunk(b"tEXt", extra_text) if extra_text else b""
    iend = chunk(b"IEND", b"")
    return sig + ihdr + text + idat + iend


class PrivacyGateTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="tracklab-privacy-")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)

    def test_clean_verify_and_benchmark_json_pass(self):
        verify_json = self.root / "verify.json"
        verify_json.write_text(json.dumps({
            "sha": "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678",
            "platform": "windows",
            "checks": [
                {"check": "smoke", "ok": True, "seconds": 4.12, "summary": "TrackLab editor smoke test passed"},
                {"check": "gamepad", "ok": True, "seconds": 2.45, "summary": "Gamepad probe passed"},
            ],
        }), encoding="utf-8")

        bench_json = self.root / "summary.json"
        bench_json.write_text(json.dumps([
            {
                "build": "0.7-20261229.141855",
                "venue": "Spa",
                "camera": "tv",
                "rain": 0,
                "car": "0",
                "profile": "balanced",
                "output": "1920x1080",
                "internal": "1920x1080",
                "renderer": "gl_compatibility",
                "avgFps": "60.0",
                "p95Ms": "16.8",
                "over50": 0,
                "valid": True,
                "device": {
                    "name": "NVIDIA GeForce RTX 4080/PCIe/SSE2",
                    "vendor": "NVIDIA Corporation",
                    "method": "gl_compatibility",
                    "api": "OpenGL 3.3",
                    "os": "Windows 11.0",
                    "driver": "560.94",
                    "status": "Rendering active · Windows reports no device problem",
                },
            }
        ]), encoding="utf-8")

        self.assertEqual(scan_paths([verify_json, bench_json]), [])

    def test_blocks_home_and_drive_paths_without_echoing_secret(self):
        samples = [
            ("win_c", r"Error at C:\Users\alice\Kf.TrackLab\save.json", "windows_drive_path"),
            ("win_d", r"D:\Dev\secret\build.bin", "windows_drive_path"),
            ("win_slash", "C:/Users/alice/Desktop/notes.txt", "windows_slash_path"),
            ("mac_home", "/Users/alice/Library/Application Support/TrackLab-0.7", "unix_home_path"),
            ("linux_home", "/home/bob/work/Kf.TrackLab", "unix_home_path"),
            ("unc", r"\\WORKSTATION01\share\logs", "unc_path"),
        ]
        for name, content, expected_rule in samples:
            with self.subTest(name=name):
                violations = scan_text(content, f"{name}.txt")
                rules = {v.rule for v in violations}
                self.assertIn(expected_rule, rules)
                for v in violations:
                    self.assertNotIn("alice", v.detail)
                    self.assertNotIn("bob", v.detail)
                    self.assertNotIn("WORKSTATION01", v.detail)

    def test_blocks_emails_uuids_and_pci_adapter_ids(self):
        cases = [
            ("email", "author: tester.one@example.org", "email_address", "tester.one@example.org"),
            ("uuid", "machine=550e8400-e29b-41d4-a716-446655440000", "uuid", "550e8400"),
            ("ven", "PCI\\VEN_10DE&DEV_2684&SUBSYS_12345678", "pci_adapter_id", "10DE"),
            ("dev", "dev_2684", "pci_adapter_id", "2684"),
            ("subsys", "subsys_8899aabb", "pci_adapter_id", "8899aabb"),
            ("deviceid", "DeviceID=12345", "device_identifier", "12345"),
            ("adapterid", "AdapterId: 99", "device_identifier", "99"),
            ("sid", "SID=S-1-5-21-1000", "device_identifier", "S-1-5-21"),
            ("private_tracks", "Loaded PrivateTracks/home-circuit", "private_tracks", "home-circuit"),
        ]
        for name, text, expected_rule, secret in cases:
            with self.subTest(name=name):
                violations = scan_text(text, f"{name}.txt")
                self.assertIn(expected_rule, {v.rule for v in violations})
                for v in violations:
                    self.assertNotIn(secret, v.detail)

    def test_blocks_forbidden_extensions_and_private_directories(self):
        for filename in (
            "run.jsonl",
            "godot.log",
            "telemetry.sqlite3",
            "telemetry.sqlite3-wal",
            "telemetry.sqlite3-shm",
            "lap.tlclip",
            "saved.tracklab",
            "preferences.cfg",
            "controller.cfg",
            "PrivateTracks_backup.json",
        ):
            target = self.root / filename
            target.write_text("clean content", encoding="utf-8")
            with self.subTest(filename=filename):
                violations = scan_file(target)
                self.assertTrue(violations, f"Expected {filename} to be blocked")

        private_dir = self.root / "PrivateTracks"
        private_dir.mkdir()
        nested = private_dir / "summary.json"
        nested.write_text("{}", encoding="utf-8")
        violations = scan_paths([self.root])
        self.assertTrue(any(v.rule == "forbidden_directory" for v in violations))

    def test_blocks_oversized_files(self):
        big = self.root / "oversized.json"
        big.write_bytes(b" " * (DEFAULT_MAX_BYTES + 1))
        violations = scan_file(big)
        self.assertEqual([v.rule for v in violations], ["file_too_large"])

        small = self.root / "small.txt"
        small.write_text("hello world", encoding="utf-8")
        self.assertEqual(scan_file(small, max_bytes=64), [])
        self.assertEqual([v.rule for v in scan_file(small, max_bytes=5)], ["file_too_large"])

    def test_binary_png_clean_vs_metadata_leak(self):
        clean_png = self.root / "clean.png"
        clean_png.write_bytes(_minimal_png(b"Software\x00TrackLab"))
        self.assertEqual(scan_file(clean_png), [])

        leaked_png = self.root / "leaked.png"
        leaked_png.write_bytes(_minimal_png(b"Comment\x00/Users/alice/PrivateTracks/shot.png"))
        rules = {v.rule for v in scan_file(leaked_png)}
        self.assertIn("unix_home_path", rules)
        self.assertIn("private_tracks", rules)

    def test_nested_json_payload_scanning(self):
        payload = {
            "meta": {"ok": True},
            "rows": [
                {"note": "clean"},
                {"nested": {"contact": "driver@private.example", "id": "123e4567-e89b-12d3-a456-426614174000"}},
            ],
        }
        violations = scan_payload(payload, "report.json")
        rules = {v.rule for v in violations}
        self.assertIn("email_address", rules)
        self.assertIn("uuid", rules)

    def test_cli_exit_codes_and_json_mode(self):
        clean = self.root / "ok.json"
        clean.write_text('{"ok": true}\n', encoding="utf-8")
        bad = self.root / "bad.json"
        bad.write_text('{"path": "/Users/secret/file"}\n', encoding="utf-8")

        out = StringIO()
        with redirect_stdout(out):
            code = main(["--json", str(clean)])
        self.assertEqual(code, 0)
        self.assertTrue(json.loads(out.getvalue())["ok"])

        out2 = StringIO()
        err2 = StringIO()
        with redirect_stdout(out2), redirect_stderr(err2):
            code2 = main(["--json", str(bad)])
        self.assertEqual(code2, 1)
        data = json.loads(out2.getvalue())
        self.assertFalse(data["ok"])
        self.assertEqual(data["violations"][0]["rule"], "unix_home_path")
        self.assertNotIn("secret", out2.getvalue())


if __name__ == "__main__":
    unittest.main()

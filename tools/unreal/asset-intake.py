"""Verify local CC0 candidates. Only --fetch may retrieve missing files."""
import argparse
import hashlib
import http.client
import json
from pathlib import Path
import re
import urllib.request
from urllib.parse import urlsplit


ROOT = Path(__file__).resolve().parents[2] / ".tools"
INVENTORY = Path(__file__).with_suffix(".json")
SOURCES = (
    "https://dl.polyhaven.org/file/ph-assets/",
    "https://bigsoundbank.com/UPLOAD/ogg/",
    "https://cdn.freesound.org/previews/",
    "https://raw.githubusercontent.com/JaronKBragg7337/spectral-gt-rs/",
    "https://kenney.nl/download-link/",
)
KENNEY = "https://kenney.nl/assets/input-prompts"


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        raise ValueError("unexpected redirect")


def destination(name):
    parts = name.split("/")
    if parts[0] not in ("asset-intake", "polyhaven-review") or len(parts) < 2:
        raise ValueError("unknown directory")
    path = ROOT
    for part in parts:
        if not re.fullmatch(r"[a-zA-Z0-9_-]+(?:\.[a-zA-Z0-9_-]+)*", part):
            raise ValueError("invalid path component")
        if re.fullmatch(r"CON|PRN|AUX|NUL|(?:COM|LPT)\d", part.split(".")[0], re.I):
            raise ValueError("reserved device name")
        if path.is_symlink() or path.resolve() != path:
            raise ValueError("linked directory")
        path /= part
    if path.is_symlink() or path.resolve() != path:
        raise ValueError("linked destination")
    return path


def download(item):
    opener = urllib.request.build_opener(NoRedirect, urllib.request.HTTPCookieProcessor())
    opener.addheaders = [("User-Agent", "TrackLab asset review (https://github.com/KodeFoxx-Projects/Kf.Tracklab)")]
    url = item["url"]
    if urlsplit(url).hostname == "kenney.nl":
        # The public download button returns an expiring link. Never persist it.
        with opener.open(KENNEY, timeout=30):
            pass
        request = urllib.request.Request(url, headers={"Referer": KENNEY})
        with opener.open(request, timeout=30) as reply:
            url = json.loads(reply.read(8192))["url"]
        if not url.startswith("https://kenney.nl/"):
            raise ValueError("unexpected archive host")
    with opener.open(url, timeout=60) as reply:
        return reply.read(item["bytes"] + 1)


def check(item, fetch):
    path = destination(item["path"])
    size = item["bytes"]
    if not 0 < size <= 128 * 1024**2 or not item["url"].startswith(SOURCES):
        raise ValueError("invalid size or source")
    if path.exists():
        if not path.is_file() or path.stat().st_size != size:
            raise ValueError("unexpected local file or size")
        with path.open("rb") as stream:
            digest = hashlib.sha256()
            for block in iter(lambda: stream.read(1024**2), b""):
                digest.update(block)
        if digest.hexdigest() != item["sha256"]:
            raise ValueError("local hash mismatch")
        return
    if not fetch:
        raise ValueError("missing")
    payload = download(item)
    if len(payload) != size or hashlib.sha256(payload).hexdigest() != item["sha256"]:
        raise ValueError("download size or hash mismatch")
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("xb") as stream:
        stream.write(payload)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--fetch", action="store_true", help="download missing candidates into .tools")
    parser.add_argument("--range", action="store_true", help="check only the driving range materials")
    parser.add_argument("--venue", action="store_true", help="check the driving range and Brands vegetation and rocks")
    args = parser.parse_args()
    files = json.loads(INVENTORY.read_text(encoding="utf-8"))["files"]
    files = [item for item in files if item.get("status") != "rejected"]
    if args.range or args.venue:
        names = {f"{material}_{layer}_2k.jpg" for material in ("grass_ground", "asphalt_01")
                 for layer in ("diff", "arm", "nor_dx")}
        names.update(("zwartkops_curve_afternoon_2k.hdr", "farmland_overcast_2k.hdr"))
        scenery = ("asset-intake/water/tree_small_02/", "asset-intake/water/rock_moss_set_01/",
                   "asset-intake/environment/grass_medium_01/")
        files = [item for item in files if Path(item["path"]).name in names or
                 (args.venue and item["path"].startswith(scenery))]
        if not names.issubset({Path(item["path"]).name for item in files}):
            parser.error("Incomplete driving range manifest")
    passed = 0
    for item in files:
        try:
            check(item, args.fetch)
            passed += 1
        except (ValueError, KeyError, OSError, http.client.HTTPException) as exc:
            print(item["path"], str(exc) if isinstance(exc, ValueError) else type(exc).__name__)
    print(f"Verified {passed}/{len(files)} CC0 candidate files")
    return int(passed != len(files))


if __name__ == "__main__":
    raise SystemExit(main())

"""Cross-platform TrackLab toolchain bootstrapper reading tools/toolchain.json.

Installs the pinned Godot .NET editor and only the required export templates into
.tools/sdk/, verifies SHA-256 checksums, wires portable _sc_ template paths, and
removes the ~1.18 GB .tpz archive after extracting required files.

Supports --check for offline verification without network access.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.error
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
TOOLCHAIN_PATH = Path(__file__).resolve().with_name("toolchain.json")


def load_toolchain() -> dict:
    return json.loads(TOOLCHAIN_PATH.read_text(encoding="utf-8"))


def read_dotnet_version(toolchain: dict) -> str:
    global_json = ROOT / toolchain.get("dotnetGlobalJson", "global.json")
    data = json.loads(global_json.read_text(encoding="utf-8"))
    version = data.get("sdk", {}).get("version")
    if not isinstance(version, str) or not version.strip():
        raise ValueError(f"Missing sdk.version in {global_json.name}")
    return version.strip()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def current_editor_key(toolchain: dict) -> str:
    editors = toolchain["godot"]["editors"]
    if sys.platform == "win32":
        return "win64"
    if sys.platform == "darwin":
        if editors.get("macos_universal", {}).get("sha256"):
            return "macos_universal"
        return "macos_x86_64"
    raise ValueError(f"Unsupported host platform for Godot toolchain: {sys.platform}")


def required_template_files(toolchain: dict, target: str) -> list[str]:
    tpl = toolchain["godot"]["templates"]
    if target == "all":
        return list(tpl["requiredFiles"])
    target_map = tpl.get("targetFiles", {})
    if target in target_map:
        return list(target_map[target])
    raise ValueError(f"Unknown template target: {target}")


def editor_paths(toolchain: dict, sdk_dir: Path, editor_key: str) -> tuple[Path, Path, Path]:
    """Return (install_dir, binary_path, template_install_dir) under sdk_dir."""
    godot = toolchain["godot"]
    spec = godot["editors"][editor_key]
    if editor_key == "win64":
        install_dir = sdk_dir / "godot-win64"
    else:
        install_dir = sdk_dir
    binary_path = install_dir / spec["binary"]
    template_dir = install_dir / "editor_data" / "export_templates" / godot["templateDir"]
    return install_dir, binary_path, template_dir


def legacy_editor_candidates(editor_key: str) -> list[Path]:
    tools = ROOT / ".tools"
    if editor_key == "win64":
        return [tools / "Godot_v4.8-stable_mono_win64" / "Godot_v4.8-stable_mono_win64_console.exe"]
    return [tools / "Godot_mono.app" / "Contents" / "MacOS" / "Godot"]


def template_search_dirs(sdk_dir: Path, editor_template_dir: Path, template_dir_name: str) -> list[Path]:
    tools = ROOT / ".tools"
    dirs = [
        editor_template_dir,
        sdk_dir / "templates",
        tools / "templates",
        tools / "editor_data" / "export_templates" / template_dir_name,
    ]
    if sys.platform == "darwin":
        dirs.append(Path.home() / "Library/Application Support/Godot/export_templates" / template_dir_name)
    elif sys.platform == "win32" and os.getenv("APPDATA"):
        dirs.append(Path(os.environ["APPDATA"]) / "Godot/export_templates" / template_dir_name)
    return dirs


def find_dotnet() -> tuple[Path | None, str | None]:
    local = ROOT / ".tools" / "dotnet" / ("dotnet.exe" if sys.platform == "win32" else "dotnet")
    candidate = local if local.is_file() else (Path(shutil.which("dotnet")) if shutil.which("dotnet") else None)
    if not candidate or not candidate.is_file():
        return None, None
    try:
        out = subprocess.check_output([str(candidate), "--version"], stderr=subprocess.DEVNULL,
                                      timeout=15, text=True).strip()
        return candidate, out
    except (OSError, subprocess.SubprocessError):
        return candidate, None


def verify_godot_version(binary: Path, expected_version: str) -> tuple[bool, str | None]:
    major_minor = ".".join(expected_version.split("-")[0].split(".")[:2])
    pattern = re.compile(rf"^{re.escape(major_minor)}\.[\w.]*mono\.[\w.]+$")
    try:
        version = subprocess.check_output([str(binary), "--version"], stderr=subprocess.DEVNULL,
                                          timeout=15, text=True).strip()
    except (OSError, subprocess.SubprocessError):
        return False, None
    return bool(pattern.fullmatch(version)), version


def check_installation(toolchain: dict, sdk_dir: Path, target: str, require_templates: bool) -> dict:
    godot = toolchain["godot"]
    expected_dotnet = read_dotnet_version(toolchain)
    dotnet_bin, dotnet_actual = find_dotnet()
    dotnet_ok = dotnet_actual is not None and (
        dotnet_actual == expected_dotnet or dotnet_actual.startswith(expected_dotnet.split(".")[0] + ".")
    )

    editor_key = current_editor_key(toolchain)
    _, sdk_binary, sdk_tpl_dir = editor_paths(toolchain, sdk_dir, editor_key)
    env_godot = os.getenv("GODOT")
    candidates = [sdk_binary, *legacy_editor_candidates(editor_key)]
    if env_godot:
        candidates.insert(0, Path(env_godot))
    found_binary = next((p for p in candidates if p.is_file()), None)
    editor_ok = False
    editor_version = None
    if found_binary:
        editor_ok, editor_version = verify_godot_version(found_binary, godot["version"])

    needed = required_template_files(toolchain, target) if require_templates else []
    search_dirs = template_search_dirs(sdk_dir, sdk_tpl_dir, godot["templateDir"])
    templates_status = {}
    for name in needed:
        located = next((d / name for d in search_dirs if (d / name).is_file() and (d / name).stat().st_size > 0), None)
        templates_status[name] = str(located.relative_to(ROOT)) if (located and ROOT in located.parents) else (
            str(located) if located else None
        )
    templates_ok = all(v is not None for v in templates_status.values())

    return {
        "ok": editor_ok and templates_ok and dotnet_ok,
        "platform": sys.platform,
        "editorKey": editor_key,
        "dotnet": {
            "expected": expected_dotnet,
            "actual": dotnet_actual,
            "binary": str(dotnet_bin) if dotnet_bin else None,
            "ok": dotnet_ok,
        },
        "godot": {
            "expected": godot["version"],
            "templateDir": godot["templateDir"],
            "actual": editor_version,
            "binary": str(found_binary) if found_binary else None,
            "ok": editor_ok,
        },
        "templates": {
            "required": needed,
            "found": templates_status,
            "ok": templates_ok,
        },
    }


def download_verified(url: str, expected_sha256: str, dest: Path) -> Path:
    if not expected_sha256:
        raise ValueError(f"Refusing to download unpinned archive without SHA-256: {url}")
    dest.parent.mkdir(parents=True, exist_ok=True)
    last_error: Exception | None = None
    for attempt in range(1, 4):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "TrackLab-Toolchain/1.0"})
            digest = hashlib.sha256()
            with urllib.request.urlopen(req, timeout=300) as resp, dest.open("wb") as out:
                while True:
                    chunk = resp.read(1024 * 1024)
                    if not chunk:
                        break
                    out.write(chunk)
                    digest.update(chunk)
            actual = digest.hexdigest().lower()
            if actual != expected_sha256.lower():
                dest.unlink(missing_ok=True)
                raise ValueError(f"SHA-256 mismatch for {dest.name}: expected {expected_sha256}, got {actual}")
            return dest
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            last_error = exc
            dest.unlink(missing_ok=True)
            if attempt == 3:
                break
    raise RuntimeError(f"Failed to download {url} after 3 attempts: {last_error}")


def install_editor(toolchain: dict, sdk_dir: Path, editor_key: str, force: bool) -> Path:
    spec = toolchain["godot"]["editors"][editor_key]
    install_dir, binary_path, _ = editor_paths(toolchain, sdk_dir, editor_key)
    stamp_path = sdk_dir / ".toolchain-stamp.json"
    stamp = json.loads(stamp_path.read_text(encoding="utf-8")) if stamp_path.is_file() else {}

    if not force and binary_path.is_file() and stamp.get("editorSha256") == spec["sha256"]:
        ok, _ = verify_godot_version(binary_path, toolchain["godot"]["version"])
        if ok:
            (install_dir / "_sc_").touch(exist_ok=True)
            return binary_path

    sdk_dir.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=sdk_dir, prefix=".tmp-editor-") as tmp:
        archive = Path(tmp) / spec["filename"]
        print(f"Downloading {spec['filename']}...", flush=True)
        download_verified(spec["url"], spec["sha256"], archive)
        if editor_key == "win64":
            extract_tmp = Path(tmp) / "unpacked"
            with zipfile.ZipFile(archive) as zf:
                zf.extractall(extract_tmp)
            # Flatten top-level Godot_v*_mono_win64 directory into .tools/sdk/godot-win64
            children = [p for p in extract_tmp.iterdir()]
            source_dir = children[0] if len(children) == 1 and children[0].is_dir() else extract_tmp
            if install_dir.exists():
                shutil.rmtree(install_dir)
            shutil.move(str(source_dir), str(install_dir))
        else:
            app_dir = install_dir / "Godot_mono.app"
            if app_dir.exists():
                shutil.rmtree(app_dir)
            subprocess.run(["ditto", "-x", "-k", str(archive), str(install_dir)], check=True)

    if not binary_path.is_file():
        raise RuntimeError(f"Expected Godot binary missing after extraction: {binary_path}")
    (install_dir / "_sc_").touch(exist_ok=True)
    stamp.update({
        "version": toolchain["godot"]["version"],
        "editorKey": editor_key,
        "editorSha256": spec["sha256"],
    })
    stamp_path.write_text(json.dumps(stamp, indent=2) + "\n", encoding="utf-8")
    return binary_path


def wire_templates(src_dir: Path, editor_tpl_dir: Path, files: list[str]) -> None:
    editor_tpl_dir.mkdir(parents=True, exist_ok=True)
    for name in files:
        src = src_dir / name
        dst = editor_tpl_dir / name
        if not src.is_file():
            raise RuntimeError(f"Missing extracted template {name}")
        if dst.exists() or dst.is_symlink():
            dst.unlink()
        if sys.platform == "win32":
            shutil.copy2(src, dst)
        else:
            os.symlink(os.path.relpath(src, dst.parent), dst)


def install_templates(toolchain: dict, sdk_dir: Path, editor_key: str, target: str, force: bool) -> list[Path]:
    tpl_spec = toolchain["godot"]["templates"]
    needed = required_template_files(toolchain, target)
    _, _, editor_tpl_dir = editor_paths(toolchain, sdk_dir, editor_key)
    shared_tpl_dir = sdk_dir / "templates"
    stamp_path = sdk_dir / ".toolchain-stamp.json"
    stamp = json.loads(stamp_path.read_text(encoding="utf-8")) if stamp_path.is_file() else {}

    if (not force and stamp.get("templatesSha256") == tpl_spec["sha256"]
            and all((shared_tpl_dir / n).is_file() and (shared_tpl_dir / n).stat().st_size > 0 for n in needed)):
        wire_templates(shared_tpl_dir, editor_tpl_dir, needed)
        return [editor_tpl_dir / n for n in needed]

    shared_tpl_dir.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=sdk_dir, prefix=".tmp-tpl-") as tmp:
        tpz = Path(tmp) / tpl_spec["filename"]
        print(f"Downloading {tpl_spec['filename']} (extracting {len(needed)} required file(s))...", flush=True)
        download_verified(tpl_spec["url"], tpl_spec["sha256"], tpz)
        with zipfile.ZipFile(tpz) as zf:
            for name in needed:
                member = f"templates/{name}"
                try:
                    info = zf.getinfo(member)
                except KeyError:
                    raise RuntimeError(f"Template archive missing {member}") from None
                out = shared_tpl_dir / name
                with zf.open(info) as src, out.open("wb") as dst:
                    shutil.copyfileobj(src, dst, length=1024 * 1024)
        # TemporaryDirectory cleanup removes the ~1.18 GB .tpz automatically.
    wire_templates(shared_tpl_dir, editor_tpl_dir, needed)
    stamp["templatesSha256"] = tpl_spec["sha256"]
    stamp_path.write_text(json.dumps(stamp, indent=2) + "\n", encoding="utf-8")
    return [editor_tpl_dir / n for n in needed]


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true",
                        help="verify installed toolchain offline without downloading")
    parser.add_argument("--target", choices=("all", "macos", "windows"), default="all",
                        help="export template subset to check or install (default: all)")
    parser.add_argument("--editor-only", action="store_true",
                        help="only check or install the Godot editor (skip export templates)")
    parser.add_argument("--sdk-dir", type=Path, default=ROOT / ".tools" / "sdk",
                        help="target SDK directory (default: .tools/sdk)")
    parser.add_argument("--force", action="store_true",
                        help="re-download and re-extract even if already cached")
    parser.add_argument("--json", action="store_true", dest="as_json",
                        help="emit machine-readable JSON status")
    args = parser.parse_args(argv)

    toolchain = load_toolchain()
    sdk_dir = args.sdk_dir.resolve()
    require_templates = not args.editor_only

    if args.check:
        status = check_installation(toolchain, sdk_dir, args.target, require_templates)
        if args.as_json:
            print(json.dumps(status, indent=2))
        else:
            d = status["dotnet"]
            g = status["godot"]
            t = status["templates"]
            print(f".NET SDK: {'OK' if d['ok'] else 'MISSING'} (expected {d['expected']}, found {d['actual'] or 'none'})")
            print(f"Godot .NET: {'OK' if g['ok'] else 'MISSING'} (expected {g['expected']}, found {g['actual'] or 'none'})")
            if require_templates:
                missing = [k for k, v in t["found"].items() if v is None]
                print(f"Templates ({args.target}): {'OK' if t['ok'] else 'MISSING ' + ', '.join(missing)}")
        return 0 if status["ok"] else 1

    editor_key = current_editor_key(toolchain)
    binary = install_editor(toolchain, sdk_dir, editor_key, force=args.force)
    extracted = []
    if require_templates:
        extracted = install_templates(toolchain, sdk_dir, editor_key, args.target, force=args.force)

    status = check_installation(toolchain, sdk_dir, args.target, require_templates)
    if args.as_json:
        print(json.dumps(status, indent=2))
    else:
        print(f"Godot ready: {binary}")
        if extracted:
            print(f"Templates ready ({len(extracted)}): {', '.join(p.name for p in extracted)}")
    return 0 if status["godot"]["ok"] and status["templates"]["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())

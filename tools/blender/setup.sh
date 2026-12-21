#!/usr/bin/env bash
# Optional development setup for macOS. Leave the game's runtime independent.
set -euo pipefail
[[ "$(uname -s)" == Darwin ]] || { echo "Use setup.ps1 on Windows." >&2; exit 1; }
command -v codex >/dev/null || { echo "Install the Codex CLI and add it to PATH first." >&2; exit 1; }
export HOMEBREW_NO_ANALYTICS=1
install_package() {
    command -v brew >/dev/null || { echo "Install Homebrew or provide $* manually." >&2; exit 1; }
    brew install "$@"
}
find_blender() {
    local app
    for app in /Applications/Blender.app "$HOME/Applications/Blender.app"; do
        if [[ -x "$app/Contents/MacOS/Blender" ]]; then
            echo "$app/Contents/MacOS/Blender"
            return
        fi
    done
    command -v blender
}
if [[ -z "${BLENDER_BIN:-}" ]]; then
    if ! BLENDER_BIN=$(find_blender); then
        install_package --cask blender
        BLENDER_BIN=$(find_blender)
    fi
fi
[[ -x "$BLENDER_BIN" ]] || { echo "BLENDER_BIN must point to a Blender executable." >&2; exit 1; }
uv="$HOME/Library/Application Support/TrackLab/BlenderMCP/uv-tools/bin/uv"
if [[ ! -x "$uv" ]]; then
    command -v uv >/dev/null || install_package uv
    uv=$(command -v uv)
fi
exec "$uv" run --no-project --python 3.12 --script "$(dirname "$0")/setup.py" "$BLENDER_BIN" "$uv"

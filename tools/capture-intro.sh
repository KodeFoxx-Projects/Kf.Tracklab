#!/usr/bin/env bash
# On macOS, run bash tools/capture-intro.sh [intro|broadcast|incident].
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/env.sh

mode=${1:-intro}
fps=30
if [[ $# -gt 1 || ( $mode != intro && $mode != broadcast && $mode != incident ) ]]; then
    echo "Usage: bash tools/capture-intro.sh [intro|broadcast|incident]" >&2
    exit 64
fi
require_godot_display
if [[ $mode == incident ]]; then
    frames=750
    movie=Builds/TrackLab-Incident.mp4
    gif=docs/media/incident.gif
elif [[ $mode == broadcast ]]; then
    # Four seconds in chase view followed by 28 seconds in TV mode.
    frames=$((32*fps))
    movie=Builds/TrackLab-Broadcast.mp4
    gif=docs/media/racing.gif
else
    # 2.4 seconds of KodeFoxx, 31.5 seconds of TrackLab, then 1.1 seconds of menu.
    frames=$((35*fps))
    movie=Builds/TrackLab-Intro.mp4
    gif=docs/media/design.gif
fi

# Preview recordings should not overwrite the published README loops.
if [[ -n "${TRACKLAB_CAPTURE_DIR:-}" ]]; then
    mkdir -p "$TRACKLAB_CAPTURE_DIR"
    movie="$TRACKLAB_CAPTURE_DIR/${movie##*/}"
    gif="$TRACKLAB_CAPTURE_DIR/${gif##*/}"
fi
mkdir -p .tools Builds docs/media
stage=$(mktemp -d "$PWD/.tools/$mode.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
xcrun swiftc -parse-as-library -O -target "$(uname -m)-apple-macosx13.0" \
    -module-cache-path "$PWD/.tools/swift-cache" tools/encode-intro.swift -o "$stage/encode"
dotnet build Kf.TrackLab.csproj --disable-build-servers -p:UseSharedCompilation=false
"$GODOT" --headless --path "$PWD" --import

# Capture the game viewport and its audio mix directly. Leave two frames of
# headroom for shutdown and trim both streams to the same timestamp below.
"$GODOT" --path "$PWD" --windowed --always-on-top --resolution 1280x800 --disable-vsync \
    --fixed-fps "$fps" --write-movie "$stage/frame.png" --quit-after "$((frames+2))" \
    -- "--record-$mode" --frame-clock
"$stage/encode" "$stage" "$mode" "$frames" "$fps"
mv -f "$stage/movie.mp4" "$movie"
mv -f "$stage/loop.gif" "$gif"
echo "Saved $movie and $gif"

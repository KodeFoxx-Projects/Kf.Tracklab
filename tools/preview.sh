#!/usr/bin/env bash
# Launch with optional Godot flags or use -- --smoke for an isolated test session.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/env.sh
require_godot_display "$@"
dotnet build Kf.TrackLab.csproj --disable-build-servers -p:UseSharedCompilation=false
"$GODOT" --headless --path "$PWD" --import
exec "$GODOT" --path "$PWD" "$@"

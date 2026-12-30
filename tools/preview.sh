#!/usr/bin/env bash
# Launch with optional Godot flags or use -- --smoke for an isolated test session.
# Pass --force-import as the first argument to force Godot asset re-import.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/env.sh

force_import=0
if [[ "${1:-}" == "--force-import" ]]; then
    force_import=1
    shift
fi

require_godot_display "$@"

build_args=()
if [[ "${TRACKLAB_NO_BUILD_SERVERS:-0}" == "1" || "${CI:-}" == "true" ]]; then
    build_args+=(--disable-build-servers -p:UseSharedCompilation=false)
fi
if [[ -f .godot/mono/temp/obj/project.assets.json ]] &&
   [[ .godot/mono/temp/obj/project.assets.json -nt Kf.TrackLab.csproj ]] &&
   [[ ! -f Directory.Build.props || .godot/mono/temp/obj/project.assets.json -nt Directory.Build.props ]] &&
   [[ ! -f Directory.Packages.props || .godot/mono/temp/obj/project.assets.json -nt Directory.Packages.props ]]; then
    build_args+=(--no-restore)
fi
dotnet build Kf.TrackLab.csproj "${build_args[@]}"

needs_import=$force_import
stamp=.godot/imported/.tracklab-import-stamp
if [[ $needs_import -eq 0 ]]; then
    if [[ ! -d .godot/imported || ! -f "$stamp" || project.godot -nt "$stamp" ]]; then
        needs_import=1
    elif [[ -n "$(find Assets -newer "$stamp" -print -quit 2>/dev/null)" ]]; then
        needs_import=1
    fi
fi
if [[ $needs_import -eq 1 ]]; then
    "$GODOT" --headless --path "$PWD" --import
    mkdir -p .godot/imported
    touch "$stamp"
fi
exec "$GODOT" --path "$PWD" "$@"

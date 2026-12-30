#!/usr/bin/env bash
# Stamp once per new release with node tools/version.mjs stamp.
# Thin wrapper delegating to the cross-platform tools/export.py exporter.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/env.sh

target=${1:-all}
case "$target" in
    all|macos|windows) shift || true ;;
    *) echo "Usage: bash tools/export.sh [all|macos|windows] [extra export.py args]" >&2; exit 2 ;;
esac

exec python3 -B tools/export.py --target "$target" "$@"

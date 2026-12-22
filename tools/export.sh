#!/usr/bin/env bash
# Stamp once per new release with node tools/version.mjs stamp.
# On macOS, run bash tools/export.sh [all|macos|windows] to export that stamp.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/env.sh

target=${1:-all}
case "$target" in
    all|macos|windows) ;;
    *) echo "Usage: bash tools/export.sh [all|macos|windows]" >&2; exit 2 ;;
esac
build_id=$(node tools/version.mjs check)
intro=docs/media/TrackLab-Intro.mp4
if [[ ! -s "$intro" ]] || ! head -c 8 "$intro" | LC_ALL=C grep -aq 'ftyp$'; then
    echo "Missing or invalid $intro. Check out the actual MP4 before exporting." >&2
    exit 1
fi

# Installed Godot editors resolve their own official .NET templates. The
# portable editor uses its isolated editor_data directory instead.
version=4.8.stable.mono
templates="$PWD/.tools/editor_data/export_templates/$version"
if [[ "$GODOT" = "$PWD/.tools/"* && -f .tools/_sc_ && ! -e "$templates" ]]; then
    mkdir -p "$(dirname "$templates")"
    if [[ -d .tools/templates ]]; then
        ln -s ../../templates "$templates"
    elif [[ -d "$HOME/Library/Application Support/Godot/export_templates/$version" ]]; then
        ln -s "$HOME/Library/Application Support/Godot/export_templates/$version" "$templates"
    fi
fi

out="${TRACKLAB_BUILD_DIR:-$PWD/Builds}"
mkdir -p "$out"
stage=$(mktemp -d "$out/.export.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
node tools/version.mjs manifest > "$stage/manifest.json"
echo "Exporting TrackLab $build_id"

verify_archive() {
    local platform=$1 manifest_path=$2
    local zip_file="$stage/TrackLab-$platform.zip"
    unzip -tq "$zip_file"
    unzip -p "$zip_file" "$manifest_path" | cmp - "$stage/manifest.json"
    unzip -p "$zip_file" "${manifest_path%manifest.json}TrackLab-Intro.mp4" | cmp - "$intro"
    cp -p "$zip_file" "$stage/TrackLab-$build_id-$platform.zip"
}

verify_data() {
    local directory=$1 runtime=$2 sqlite=$3 assembly
    for assembly in Kf.TrackLab.dll "$runtime" "$sqlite" Microsoft.Data.Sqlite.dll \
            SQLitePCLRaw.core.dll SQLitePCLRaw.batteries_v2.dll SQLitePCLRaw.provider.e_sqlite3.dll; do
        [[ -s "$directory/$assembly" ]] || {
            echo "Missing runtime file $directory/$assembly" >&2
            return 1
        }
    done
}

publish_archive() {
    local platform=$1
    mv "$stage/TrackLab-$build_id-$platform.zip" "$stage/TrackLab-$platform.zip" "$out/"
    echo "Created $out/TrackLab-$build_id-$platform.zip"
}

dotnet build Kf.TrackLab.csproj --nologo
"$GODOT" --headless --path "$PWD" --import

if [[ "$target" != windows ]]; then
    app="$stage/macOS/TrackLab.app"
    mkdir -p "$stage/macOS/Licenses"
    cp Assets/*-LICENSE.txt "$stage/macOS/Licenses/"
    cp LICENSE "$stage/macOS/Licenses/TrackLab-LICENSE.txt"
    cp docs/mac-gamepad.md "$stage/macOS/Xbox-controller.txt"
    "$GODOT" --headless --path "$PWD" --export-release "macOS" "$app"

    [[ "$(plutil -extract TrackLabBuildID raw -o - "$app/Contents/Info.plist")" = "$build_id" ]] ||
        { echo "macOS build ID does not match the release stamp" >&2; exit 1; }
    binary=$(plutil -extract CFBundleExecutable raw -o - "$app/Contents/Info.plist")
    lipo "$app/Contents/MacOS/$binary" -verify_arch arm64 x86_64
    for arch in arm64 x86_64; do
        data="$app/Contents/Resources/data_Kf.TrackLab_macos_$arch"
        verify_data "$data" libcoreclr.dylib libe_sqlite3.dylib
        lipo "$data/libe_sqlite3.dylib" -verify_arch "$arch"
    done
    codesign --verify --deep --strict "$app"
    cp "$stage/manifest.json" "$intro" "$stage/macOS/"
    ditto -c -k --norsrc "$stage/macOS" "$stage/TrackLab-macOS.zip"
    verify_archive macOS manifest.json
fi

if [[ "$target" != macos ]]; then
    win="$stage/TrackLab"
    mkdir -p "$win/Licenses"
    cp Assets/*-LICENSE.txt "$win/Licenses/"
    cp LICENSE "$win/Licenses/TrackLab-LICENSE.txt"
    "$GODOT" --headless --path "$PWD" --export-release "Windows Desktop" "$win/TrackLab.exe"
    test -s "$win/TrackLab.exe"
    test -s "$win/TrackLab.pck"
    verify_data "$win/data_Kf.TrackLab_windows_x86_64" coreclr.dll e_sqlite3.dll
    cp "$stage/manifest.json" "$intro" "$win/"
    cp "tools/TrackLab Forward Plus.cmd" "$win/"
    (cd "$stage" && zip -qr TrackLab-Windows.zip TrackLab)
    verify_archive Windows TrackLab/manifest.json
fi

# Publish only once every requested target has passed, using the original stamp.
node tools/version.mjs manifest | cmp - "$stage/manifest.json"
if [[ "$target" != windows ]]; then
    if [[ -e "$out/TrackLab.app" ]]; then
        previous=$(plutil -extract CFBundleIdentifier raw -o - "$out/TrackLab.app/Contents/Info.plist")
        [[ "$previous" = com.kf.tracklab ]] || { echo "Another app occupies Builds/TrackLab.app" >&2; exit 1; }
        mv "$out/TrackLab.app" "$stage/previous.app"
    fi
    mv "$app" "$out/"
    publish_archive macOS
fi
if [[ "$target" != macos ]]; then
    publish_archive Windows
fi

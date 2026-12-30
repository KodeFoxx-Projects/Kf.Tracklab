# Source from the repository root. Prefer the local toolchain when present.
if [ -x "$PWD/.tools/dotnet/dotnet" ]; then
    export DOTNET_ROOT="$PWD/.tools/dotnet"
    export PATH="$DOTNET_ROOT:$PATH"
    export DOTNET_CLI_HOME="$PWD/.tools/home"
fi
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ -x "$PWD/.tools/sdk/Godot_mono.app/Contents/MacOS/Godot" ]; then
    GODOT="${GODOT:-$PWD/.tools/sdk/Godot_mono.app/Contents/MacOS/Godot}"
elif [ -x "$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot" ]; then
    GODOT="${GODOT:-$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot}"
else
    GODOT="${GODOT:-godot}"
fi

# AppKit can abort in RegisterApplication before Godot opens its log. An
# Aqua launch manager alone does not mean this process can see the desktop.
require_godot_display() {
    [[ $OSTYPE == darwin* ]] || return 0
    local arg previous=
    for arg in "$@"; do
        [[ $arg == -- || $arg == ++ ]] && break
        [[ $arg == --headless || ( $previous == --display-driver && $arg == headless ) ]] && return 0
        previous=$arg
    done
    if ! python3 -B - <<'PY'
import ctypes
session = ctypes.CDLL("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics").CGSessionCopyCurrentDictionary
session.restype = ctypes.c_void_p
raise SystemExit(0 if session() else 1)
PY
    then
        echo "Cannot confirm access to the macOS desktop. Open a logged-in desktop terminal for a Godot window, or run a supported probe with --headless." >&2
        return 1
    fi
}

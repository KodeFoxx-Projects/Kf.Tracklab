# Source from the repository root. Prefer the local toolchain when present.
if [ -x "$PWD/.tools/dotnet/dotnet" ]; then
    export DOTNET_ROOT="$PWD/.tools/dotnet"
    export PATH="$DOTNET_ROOT:$PATH"
    export DOTNET_CLI_HOME="$PWD/.tools/home"
fi
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ -x "$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot" ]; then
    GODOT="${GODOT:-$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot}"
else
    GODOT="${GODOT:-godot}"
fi

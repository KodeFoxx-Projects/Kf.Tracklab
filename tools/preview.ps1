$ErrorActionPreference = 'Stop'
$previousPath = $env:PATH
$previousRoot = $env:DOTNET_ROOT
Push-Location (Join-Path $PSScriptRoot '..')
try {
    # Godot also needs to find the runtime that built the game.
    if (Test-Path -LiteralPath '.tools/dotnet/dotnet.exe') {
        $env:DOTNET_ROOT = Join-Path $PWD.Path '.tools\dotnet'
        $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
    }
    $localEditor = '.tools\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe'
    $editor = if ($env:GODOT) { $env:GODOT }
              elseif (Test-Path -LiteralPath $localEditor) { $localEditor }
              else { 'godot' }

    dotnet build Kf.TrackLab.csproj
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    & $editor --headless --path $PWD.Path --import
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    & $editor --path $PWD.Path @args
    exit $LASTEXITCODE
} finally {
    $env:PATH = $previousPath
    $env:DOTNET_ROOT = $previousRoot
    Pop-Location
}

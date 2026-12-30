# Dot-source from the repository root on Windows PowerShell: . .\tools\env.ps1
# Prefers the repo-local toolchain under .tools/ when present.
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

$localDotnet = Join-Path $repoRoot '.tools\dotnet'
if (Test-Path -LiteralPath (Join-Path $localDotnet 'dotnet.exe')) {
    $env:DOTNET_ROOT = $localDotnet
    $env:PATH = "$localDotnet;$env:PATH"
    $env:DOTNET_CLI_HOME = Join-Path $repoRoot '.tools\home'
}
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

if (-not $env:GODOT) {
    $candidates = @(
        (Join-Path $repoRoot '.tools\sdk\godot-win64\Godot_v4.8-stable_mono_win64_console.exe'),
        (Join-Path $repoRoot '.tools\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe')
    )
    $found = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $env:GODOT = if ($found) { $found } else { 'godot' }
}

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$editor = if ($env:GODOT) { $env:GODOT } else { 'godot' }
dotnet build Kf.TrackLab.csproj
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $editor --headless --path $PWD.Path --import
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $editor --path $PWD.Path @args
exit $LASTEXITCODE

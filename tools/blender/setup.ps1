# Optional development setup. WinGet installs only missing tools.
$ErrorActionPreference = 'Stop'
if (-not (Get-Command codex -ErrorAction SilentlyContinue)) {
    throw 'Install the Codex CLI and add it to PATH first.'
}
function Install-TrackLabTool([string]$Id) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw "Install App Installer or provide $Id manually."
    }
    winget install --source winget --id $Id --exact
    if ($LASTEXITCODE -ne 0) { throw "WinGet could not install $Id." }
}
function Find-TrackLabBlender {
    if ($env:BLENDER_BIN) {
        if (-not (Test-Path -LiteralPath $env:BLENDER_BIN -PathType Leaf)) {
            throw 'BLENDER_BIN must point to blender.exe.'
        }
        return $env:BLENDER_BIN
    }
    $installed = Get-Command blender.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($installed) { return $installed.Source }
    Get-ChildItem "$env:ProgramFiles\Blender Foundation\Blender *\blender.exe" -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
$blender = Find-TrackLabBlender
if (-not $blender) {
    Install-TrackLabTool 'BlenderFoundation.Blender'
    $blender = Find-TrackLabBlender
    if (-not $blender) { throw 'Set BLENDER_BIN to the installed blender.exe and rerun.' }
}
$uv = (Get-Command uv.exe -CommandType Application -ErrorAction SilentlyContinue).Source
if (-not $uv) {
    Install-TrackLabTool 'astral-sh.uv'
    $uv = "$env:LOCALAPPDATA\Microsoft\WinGet\Links\uv.exe"
    if (-not (Test-Path -LiteralPath $uv)) { throw 'Restart PowerShell to refresh PATH and rerun setup.' }
}
& $uv run --no-project --python 3.12 --script "$PSScriptRoot\setup.py" $blender $uv
if ($LASTEXITCODE -ne 0) { throw 'TrackLab Blender setup failed. Review the message above.' }

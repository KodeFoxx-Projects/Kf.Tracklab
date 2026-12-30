# Release branch CI. Uses tools/toolchain.json and tools/probes.json as the
# single source of truth for pinned binaries, hashes and Windows probe checks.
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_OS -ne 'Windows' -or !$env:RUNNER_TEMP) {
    throw 'Run this script on a Windows GitHub Actions runner.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$toolchain = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'toolchain.json') -Raw | ConvertFrom-Json
$probesConfig = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'probes.json') -Raw | ConvertFrom-Json

$root = Join-Path $env:RUNNER_TEMP ('tracklab-' + [guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null

function Get-VerifiedArchive([string]$url, [string]$filename, [string]$digest) {
    $archive = Join-Path $root $filename
    curl.exe --fail --location --silent --show-error --retry 3 $url -o $archive
    if ($LASTEXITCODE -or (Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $digest.ToLowerInvariant()) {
        throw "Download or checksum failure for $filename"
    }
    return $archive
}

$winSpec = $toolchain.godot.editors.win64
$tplSpec = $toolchain.godot.templates
$templateDirName = $toolchain.godot.templateDir
$requiredTemplates = @($tplSpec.targetFiles.windows)

# Reuse cached SDK under .tools/sdk/godot-win64 (installed by setup_toolchain.py) when present.
$cachedEditor = Join-Path $repoRoot ($winSpec.installDir + '\' + $winSpec.binary)
if ($env:GODOT -and (Test-Path -LiteralPath $env:GODOT)) {
    $editor = Get-Item -LiteralPath $env:GODOT
} elseif (Test-Path -LiteralPath $cachedEditor) {
    $editor = Get-Item -LiteralPath $cachedEditor
} else {
    $editorZip = Get-VerifiedArchive $winSpec.url $winSpec.filename $winSpec.sha256
    $extractDir = Join-Path $root 'godot-editor'
    [IO.Compression.ZipFile]::ExtractToDirectory($editorZip, $extractDir)
    Remove-Item -LiteralPath $editorZip -Force -ErrorAction SilentlyContinue
    $editor = Get-ChildItem $extractDir -Recurse -Filter '*_console.exe' | Select-Object -First 1
    if (!$editor) { throw 'No Godot console executable found.' }
}

New-Item (Join-Path $editor.DirectoryName '_sc_') -ItemType File -Force | Out-Null
$templates = Join-Path $editor.DirectoryName ("editor_data\export_templates\$templateDirName")
New-Item $templates -ItemType Directory -Force | Out-Null

$missingTemplates = @($requiredTemplates | Where-Object { !(Test-Path -LiteralPath (Join-Path $templates $_)) })
if ($missingTemplates.Count -gt 0) {
    $tpz = Get-VerifiedArchive $tplSpec.url $tplSpec.filename $tplSpec.sha256
    $zip = [IO.Compression.ZipFile]::OpenRead($tpz)
    try {
        foreach ($name in $missingTemplates) {
            $entry = $zip.GetEntry("templates/$name")
            if (!$entry) { throw "Missing template entry templates/$name" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $templates $name), $true)
        }
    } finally {
        $zip.Dispose()
        Remove-Item -LiteralPath $tpz -Force -ErrorAction SilentlyContinue
    }
}

$env:GODOT = $editor.FullName

# Build Debug, import assets, and run initial editor smoke in an isolated temp folder.
$smokeTmp = Join-Path $root 'editor-smoke-tmp'
New-Item $smokeTmp -ItemType Directory | Out-Null
$prevTemp = $env:TEMP
$prevTmp = $env:TMP
try {
    $env:TEMP = $smokeTmp
    $env:TMP = $smokeTmp
    $editorLog = Join-Path $smokeTmp 'editor-smoke.log'
    & ./tools/preview.ps1 --headless --audio-driver Dummy --log-file $editorLog --quit-after 600 '--' '--smoke'
    if ($LASTEXITCODE -or !(Select-String -Quiet -Path $editorLog -SimpleMatch 'TrackLab editor smoke test passed') -or
        (Select-String -Quiet -Path $editorLog -SimpleMatch 'Handle is not initialized')) {
        throw 'The Windows editor smoke test failed.'
    }
} finally {
    $env:TEMP = $prevTemp
    $env:TMP = $prevTmp
}

# Run all Windows CI probes declared in tools/probes.json via verify.py
# (enforces --audio-driver Dummy, isolated per-probe TEMP/TMP, marker checks, and clean JSONL shutdown).
$ciWinProbes = @()
foreach ($prop in $probesConfig.probes.PSObject.Properties) {
    if ($prop.Value.tiers -contains 'ci-win') {
        $ciWinProbes += $prop.Name
    }
}
if ($ciWinProbes.Count -eq 0) {
    throw 'No ci-win probes configured in tools/probes.json.'
}
Write-Host "Running $($ciWinProbes.Count) Windows CI probes via tools/verify.py..."
$failures = @()
python -B tools/verify.py --tier ci-win --jsonl --keep-going --jobs 2 | ForEach-Object {
    Write-Host $_
    $row = $_ | ConvertFrom-Json
    if (!$row.ok) { $failures += $row }
}
if ($LASTEXITCODE -or $failures.Count -gt 0) {
    $names = ($failures | ForEach-Object { $_.check }) -join ', '
    throw "Windows CI probes failed: $names"
}

# Test the exported runtime independently of the editor and its .godot directory.
$folder = Join-Path $root 'TrackLab Beta'
New-Item $folder -ItemType Directory | Out-Null
$game = Join-Path $folder 'TrackLab.exe'
& $env:GODOT --headless --path $PWD.Path --export-release 'Windows Desktop' $game
if ($LASTEXITCODE -or !(Test-Path "$folder/TrackLab.pck") -or !(Test-Path "$folder/data_*_x86_64/coreclr.dll")) {
    throw 'The Windows export failed or is missing its pack or .NET runtime.'
}
$data = Join-Path $folder 'data_Kf.TrackLab_windows_x86_64'
foreach ($file in 'Microsoft.Data.Sqlite.dll','SQLitePCLRaw.batteries_v2.dll','SQLitePCLRaw.core.dll','SQLitePCLRaw.provider.e_sqlite3.dll','e_sqlite3.dll') {
    if ((Get-Item -LiteralPath (Join-Path $data $file)).Length -eq 0) { throw "Empty package dependency $file" }
}
$pkgTmp = Join-Path $root 'exported-smoke'
python -B -c @"
import sys
from pathlib import Path
sys.path.insert(0, 'tools')
from check_archives import run_probe, require
output, _ = run_probe(Path(r'$game'), Path(r'$pkgTmp'), 'TrackLab editor smoke test passed', '--tyre-probe', '--archive-probe')
require('TRACKLAB_PACKAGED_CHECKS=radio-4,sqlite,save-reopen' in output, 'Missing packaged SQLite, save or speech checks')
print('Exported Windows smoke passed with clean JSONL shutdown.')
"@
if ($LASTEXITCODE) {
    throw 'The exported Windows game failed its smoke test.'
}

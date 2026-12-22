# Release branch CI. Install the pinned editor and template only under RUNNER_TEMP.
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_OS -ne 'Windows' -or !$env:RUNNER_TEMP) {
    throw 'Run this script on a Windows GitHub Actions runner.'
}
$root = Join-Path $env:RUNNER_TEMP ('tracklab-' + [guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null
$version = '4.8-stable'
function Get-GodotArchive([string]$suffix, [string]$digest) {
    $filename = "Godot_v${version}_mono_$suffix"
    $archive = Join-Path $root $filename
    $url = "https://github.com/godotengine/godot-builds/releases/download/$version/$filename"
    curl.exe --fail --location --silent --show-error --retry 3 $url -o $archive
    if ($LASTEXITCODE -or (Get-FileHash $archive -Algorithm SHA256).Hash -ne $digest) {
        throw "Download or checksum failure for $filename"
    }
    return $archive
}

$editorZip = Get-GodotArchive 'win64.zip' 'b541d52f0da14d4e568d1bea2a60f3d3d35fd3598d9ccf18c831ba5b276dadf6'
Expand-Archive $editorZip -DestinationPath $root
$editor = Get-ChildItem $root -Recurse -Filter '*_console.exe' | Select-Object -First 1
if (!$editor) { throw 'No Godot console executable found.' }
New-Item (Join-Path $editor.DirectoryName '_sc_') -ItemType File -Force | Out-Null
$templates = Join-Path $editor.DirectoryName 'editor_data/export_templates/4.8.stable.mono'
New-Item $templates -ItemType Directory -Force | Out-Null
$tpz = Get-GodotArchive 'export_templates.tpz' 'f2c760514f465d963bd50a213e3f13c8eac1dd225cd2ed1985f854e80ff79cfd'
$zip = [IO.Compression.ZipFile]::OpenRead($tpz)
try {
    foreach ($name in 'windows_release_x86_64.exe','windows_release_x86_64_console.exe') {
        $entry = $zip.GetEntry("templates/$name")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $templates $name))
    }
} finally { $zip.Dispose() }

$env:GODOT = $editor.FullName
# PowerShell consumes an unquoted -- when invoking another script. Godot
# needs the separator to pass --smoke through to OS.GetCmdlineUserArgs().
$editorLog = Join-Path $root 'editor-smoke.log'
& ./tools/preview.ps1 --headless --log-file $editorLog --quit-after 600 '--' '--smoke'
if ($LASTEXITCODE -or !(Select-String -Quiet -Path $editorLog -SimpleMatch 'TrackLab editor smoke test passed') -or
    (Select-String -Quiet -Path $editorLog -SimpleMatch 'Handle is not initialized')) {
    throw 'The Windows editor smoke test failed.'
}
$probes = @{
    gamepad = 'Gamepad probe passed'
    'intro-controls' = 'Intro controls probe passed'
    loading = 'Loading screen probe passed'
    development = 'Simulated human takeover, SQLite save, reload and recording opt-out passed'
    engine = 'Engine audio probe passed'
    engineer = 'Engineer checks passed'
    'hard-push' = 'Hard Push hotlap, cancellation, handover and rollback passed'
    'private-panel' = 'Private panel passed'
    'kerb-paint' = 'Circuit kerb paint passed'
    layouts = 'Venue layouts passed'
    flyover = 'Circuit flyover probe passed'
    workshop = 'Workshop probe passed'
    'vehicle-stress' = 'Vehicle stress PASS'
    cards = 'Circuit cards passed'
    club = 'Club cars passed'
    'auto-benchmark' = 'Auto tune probe passed'
    keyboard = 'Keyboard menus passed'
    session = 'Ghost states passed'
    'pit-crew' = 'Pit crew probe passed'
}
foreach ($probe in $probes.Keys) {
    $probeLog = Join-Path $root "$probe.log"
    $probeArgs = @('--', '--smoke', "--$probe-probe")
    if ($probe -eq 'pit-crew') { $probeArgs += '--crew-height=189' }
    if ($probe -eq 'development') { $probeArgs += '--delay-lessons' }
    & $env:GODOT --headless --path $PWD.Path --log-file $probeLog --quit-after 9000 @probeArgs
    if ($LASTEXITCODE -or !(Select-String -Quiet -Path $probeLog -SimpleMatch $probes[$probe]) -or
        (Select-String -Quiet -Path $probeLog -SimpleMatch 'Handle is not initialized')) {
        throw "The Windows $probe checks failed."
    }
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
$gameLog = Join-Path $folder 'smoke.log'
$gameArgs = '--headless --log-file "{0}" -- --smoke --tyre-probe --archive-probe' -f $gameLog
$process = Start-Process -FilePath $game -WorkingDirectory $folder -PassThru -ArgumentList $gameArgs
if (!$process.WaitForExit(90000)) {
    $process.Kill()
    throw 'Timed out waiting for the exported game.'
}
$log = Get-Content -Raw $gameLog
Write-Host $log
if ($process.ExitCode -ne 0 -or $log -match 'Handle is not initialized' -or $log -notmatch 'TrackLab editor smoke test passed' -or
    $log -notmatch 'TRACKLAB_PACKAGED_CHECKS=radio-4,sqlite,save-reopen') {
    throw 'The exported Windows game failed its smoke test.'
}

# Render a packaged Windows grid, or inspect a saved Godot log without starting the game.
[CmdletBinding(DefaultParameterSetName='Inspect')]
param(
    [Parameter(Mandatory, ParameterSetName='Inspect')] [string] $Log,
    [Parameter(Mandatory, ParameterSetName='Render')] [string] $Game,
    [Parameter(ParameterSetName='Render')] [ValidateRange(1,20)] [int] $Repeat = 1
)
$ErrorActionPreference = 'Stop'

function Test-GridLog([string] $File, [int] $Code) {
    if (!(Test-Path -LiteralPath $File -PathType Leaf)) { throw 'No grid log found.' }
    $lines = @(Get-Content -LiteralPath $File -Encoding UTF8)
    $stints = @()
    $captures = 0
    $complete = $false
    $inOrder = $true
    $failures = 0
    $phase = ''
    $circuits = 'Ardenne Park','Porto Mare','Silver Basin','Eifel GP','Spa-Francorchamps','Circuit Zolder','Highbank Oval','Meadow Club'
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^GRID_STAGE (switch|garage|launch|drive|capture|teardown|retired) ') {
            $phase = $Matches[1]
        }
        if ($line -match '^Grid (\d+) ') {
            $number = [int]$Matches[1]
            if ($number -ne $stints.Count + 1) { $inOrder = $false }
            # Only include known circuit and class names. Logs contain local paths and device details.
            $parts = $line -split '\s+\u00b7\s+'
            $label = "stint $number"
            if ($parts[1] -in $circuits -and $parts[2] -in 'Formula','GT','Truck') {
                $label += " ($($parts[1]) / $($parts[2]))"
            }
            $stints += $label
        }
        if ($line -match '^Captured Grid-\d+-(Formula|GT|Truck)$') { $captures++ }
        if ($line -match '^Grid probe passed\s+\u00b7\s+24 stints$') { $complete = $true }
        if ($line -match '^\s*((SCRIPT )?ERROR:|FATAL:|Unhandled exception)') {
            if ($failures++ -eq 0) { $first = $i; $before = $stints.Count; $failedPhase = $phase }
        }
    }
    $summary = "$($stints.Count)/24 stints, $captures captures, errors $failures"
    if ($failures) {
        $context = if ($before) { "after $($stints[$before-1])" } else { 'before the first stint report' }
        if ($before -lt $stints.Count) { $context += ", before $($stints[$before])" }
        if ($failedPhase) { $context += ", stage $failedPhase" }
        $block = $lines[$first..([Math]::Min($first+6,$lines.Count-1))] -join ' '
        $kind = if ($block -match 'Handle is not initialized.*ScriptManagerBridge\.SetGodotObjectPtr') {
            'Uninitialized Godot handle in SetGodotObjectPtr (#115)'
        } else { 'Engine error' }
        throw "$summary. $kind on line $($first+1), $context."
    }
    if ($Code -ne 0 -or !$complete -or !$inOrder -or $stints.Count -ne 24 -or $captures -ne 24) {
        throw "Grid check failed or incomplete. $summary. Exit code $Code."
    }
    Write-Output "Grid check passed. $summary."
}

if ($PSCmdlet.ParameterSetName -eq 'Inspect') {
    Test-GridLog $Log 0
    return
}

$exe = Get-Item -LiteralPath $Game
if ($exe.Name -ne 'TrackLab.exe') { throw 'Choose the extracted TrackLab.exe.' }
for ($run = 1; $run -le $Repeat; $run++) {
    $name = 'TrackLab-grid-' + [guid]::NewGuid().ToString('N') + '.log'
    $file = Join-Path ([IO.Path]::GetTempPath()) $name
    Write-Output "Run $run/$Repeat. Temporary log: $name"
    $options = '--windowed --resolution 1280x800 --audio-driver Dummy --log-file "{0}" -- --smoke --grid-probe' -f $file
    $process = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -PassThru -WindowStyle Hidden -ArgumentList $options
    try {
        if (!$process.WaitForExit(300000)) {
            $process.Kill()
            throw 'The packaged grid exceeded five minutes.'
        }
        Test-GridLog $file $process.ExitCode
    } finally { $process.Dispose() }
}

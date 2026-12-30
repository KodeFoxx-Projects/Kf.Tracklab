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
    $captures = @{}
    $declared = 0
    $inOrder = $true
    $failures = 0
    $phase = ''
    $circuits = 'Briarfall Park','Porto Mare','Silver Basin','Eifel GP','Spa-Francorchamps','Circuit Zolder','Highbank Oval','Meadow Club'
    $classes = 'Formula','GT','Truck','ClioCup','M2CS','MonsterTruck','StadiumTruck'
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^GRID_STAGE (switch|garage|launch|drive|capture|teardown|retired) ') {
            $phase = $Matches[1]
        }
        if ($line -match '^Grid (\d{1,2}) ') {
            $number = [int]$Matches[1]
            if ($declared -or $number -ne $stints.Count + 1) { $inOrder = $false }
            # Only include known circuit and class names. Logs contain local paths and device details.
            $parts = $line -split '\s+\u00b7\s+'
            $label = "stint $number"
            if ($parts[1] -cin $circuits -and $parts[2] -cin $classes) {
                $label += " ($($parts[1]) / $($parts[2]))"
            } else { $inOrder = $false }
            $stints += $label
        }
        if ($line -match '^Captured Grid-') {
            if ($line -cmatch '^Captured Grid-([0-9])-(Formula|GT|Truck|ClioCup|M2CS|MonsterTruck|StadiumTruck)$') {
                $key = "$($Matches[1])-$($Matches[2])"
                if ($declared -or $captures.ContainsKey($key)) { $inOrder = $false }
                $captures[$key] = $true
            } else { $inOrder = $false }
        }
        if ($line -match '^Grid probe passed\s+\u00b7\s+(24|40|56|58) stints$') {
            if ($declared) { $inOrder = $false }
            $declared = [int]$Matches[1]
        }
        if ($line -match '^\s*((SCRIPT )?ERROR:|FATAL:|Unhandled exception)') {
            if ($failures++ -eq 0) { $first = $i; $before = $stints.Count; $failedPhase = $phase }
        }
    }
    # Keep historical profiles explicit. A measured seven-class grid adds two
    # monster truck stints to cover all ten bodies on the eight circuits.
    if ($PSCmdlet.ParameterSetName -eq 'Inspect' -and $declared -eq 24) { $classes = $classes[0..2] }
    if ($declared -eq 40) { $classes = $classes[0..4] }
    $extra = if ($declared -eq 58) { 2 } else { 0 }
    $expected = $circuits.Count * $classes.Count + $extra
    $summary = "$($stints.Count)/$expected stints, $($classes.Count) classes, $($captures.Count) captures, errors $failures"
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
    if ($Code -ne 0 -or $declared -ne $expected -or !$inOrder -or $stints.Count -ne $expected -or $captures.Count -ne $expected) {
        throw "Grid check failed or incomplete. $summary. Exit code $Code."
    }
    $i = 0
    for ($circuit = 0; $circuit -lt $circuits.Count + $extra; $circuit++) {
        $round = if ($circuit -lt $circuits.Count) { $classes } else { 'MonsterTruck' }
        foreach ($class in $round) {
            if ($stints[$i] -cne "stint $($i+1) ($($circuits[$circuit % $circuits.Count]) / $class)" -or !$captures.ContainsKey("$circuit-$class")) {
                throw "Grid order or capture mismatch at stint $($i+1). $summary."
            }
            $i++
        }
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
        # The grid runs 56 stints plus 14 recoveries. Keep the previous
        # per-stint allowance with a little headroom for shader compilation.
        if (!$process.WaitForExit(780000)) {
            $process.Kill()
            throw 'The packaged grid exceeded thirteen minutes.'
        }
        Test-GridLog $file $process.ExitCode
    } finally { $process.Dispose() }
}

# Build the local Windows preview. Use -WhatIf to check inputs without running UAT.
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateRange(1, 64)] [int] $Jobs = 4,
    [string] $EngineRoot = $env:UE_ROOT
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Run this helper from Windows x64.' }
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $root 'Unreal\TrackLab.uproject'
$association = (Get-Content -LiteralPath $project -Raw | ConvertFrom-Json).EngineAssociation
if (-not $EngineRoot) {
    $EngineRoot = @("E:\EpicLibrary\UE_$association", "$env:ProgramFiles\Epic Games\UE_$association") |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'Engine\Build\BatchFiles\RunUAT.bat') } |
        Select-Object -First 1
}
if (-not $EngineRoot) { throw "Set UE_ROOT to the Unreal $association installation containing Engine." }
$uat = Join-Path $EngineRoot 'Engine\Build\BatchFiles\RunUAT.bat'
if (-not (Test-Path -LiteralPath $uat -PathType Leaf)) { throw 'UE_ROOT does not contain RunUAT.bat.' }
$engine = Get-Content -LiteralPath (Join-Path $EngineRoot 'Engine\Build\Build.version') -Raw | ConvertFrom-Json
if ("$($engine.MajorVersion).$($engine.MinorVersion)" -ne $association) {
    throw "Select Unreal $association to match TrackLab.uproject."
}

# Validate the public export before the expensive cook, using the bundle's own digest.
& python -B -c 'import sys; sys.path.insert(0,sys.argv[1]); from pathlib import Path; from bundle_preview import public_circuit; public_circuit(Path(sys.argv[2]))' $PSScriptRoot $root
if ($LASTEXITCODE -ne 0) { throw 'Check the Brands Hatch export. See docs/Unreal-Brands.md.' }

$idle = Join-Path $root 'Assets\Audio\GTIdle.ogg'
if (-not (Test-Path -LiteralPath $idle -PathType Leaf) -or
    (Get-FileHash -LiteralPath $idle -Algorithm SHA256).Hash -ne 'e315ac923fba4a610ac56a9c0e606e8bf1725c23ded4aa36e0c0605f1532433e') {
    throw 'Missing or unreviewed GT idle recording.'
}

$content = Join-Path $root 'Unreal\Content\Inspection'
foreach ($key in @('Range\DrivingRange.umap', 'Range\TrackSurface.uasset', 'Range\TrackVerge.uasset',
                   'Range\zwartkops_curve_afternoon_2k.uasset', 'Range\farmland_overcast_2k.uasset',
                   'Effects\Livery.uasset', 'Effects\RacePlate.uasset', 'Effects\LensRain.uasset', 'Effects\WetPaint.uasset', 'Effects\WetGlass.uasset', 'Range\WeatherSky.uasset', 'Range\WorkshopRoad.uasset', 'Range\WorkshopWater.uasset', 'Range\WorkshopGravel.uasset', 'Range\WorkshopKerbs.uasset',
                   'Range\Caps\StaticMeshes\Tyre.uasset', 'Range\Caps\StaticMeshes\Module.uasset',
                   'Range\WorkshopRubber.uasset', 'Range\WorkshopModuleRed.uasset', 'Range\WorkshopModuleWhite.uasset',
                   'Racers\Flatbed\StaticMeshes\Chassis.uasset', 'Racers\Flatbed\StaticMeshes\RatchetStrap.uasset',
                   'Racers\GT\pivots.csv', 'Racers\FunCup\pivots.csv', 'Racers\Brands\StaticMeshes\Tree.uasset')) {
    $inputPath = Join-Path $content $key
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf) -or (Get-Item -LiteralPath $inputPath).Length -eq 0) {
        throw "Missing or empty $key. Prepare the preview content with drive.py --prepare --all-cars first."
    }
}
# The packaging settings stage this entire directory as UFS. Reject stray source material and logs.
$files = Get-ChildItem -LiteralPath (Join-Path $content 'Racers') -Recurse -File -Force
foreach ($file in $files) {
    if ($file.Extension -notin '.uasset', '.ubulk', '.uexp' -and $file.Name -notin 'pivots.csv','paint.skin') {
        throw "Unexpected file in Racers ($($file.Name)). Check the staging inputs before packaging."
    }
}
& python -B (Join-Path $PSScriptRoot 'import_racer.py') --verify-skins
if ($LASTEXITCODE -ne 0) { throw 'Vehicle paint validation failed.' }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$output = Join-Path $root ('.tools\pkg-' + $stamp + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$archive = Join-Path $output 'Archive'
$uatArgs = @(
    '-NoCompileUAT', 'BuildCookRun', '-installed', '-unattended', '-NoP4', '-utf8output',
    "-project=$project", '-target=TrackLab', '-platform=Win64', '-clientconfig=Shipping',
    '-build', "-ubtargs=-MaxParallelActions=$Jobs", '-cook', '-map=/Game/Inspection/Range/DrivingRange',
    "-AdditionalCookerOptions=-corelimit=$Jobs -CookProcessCount=1", "-CookOutputDir=$output\Cooked\Windows",
    '-stage', "-stagingdirectory=$output\Stage", '-pak', '-iostore', '-compressed', '-prereqs',
    '-nodebuginfo', '-package', '-archive', "-archivedirectory=$archive"
)
if (-not $PSCmdlet.ShouldProcess($output, "Build, cook and archive TrackLab Win64 Shipping with $Jobs jobs")) { return }
& python -B (Join-Path $PSScriptRoot 'prepare_radio.py')
if ($LASTEXITCODE -ne 0) { throw 'Engineer radio validation failed.' }
New-Item -ItemType Directory -Path $output | Out-Null
Write-Host "Local workspace $output"
& $uat @uatArgs
if ($LASTEXITCODE -ne 0) { throw "BuildCookRun exited with code $LASTEXITCODE." }
$player = Join-Path $archive 'Windows\TrackLab.exe'
if (-not (Test-Path -LiteralPath $player -PathType Leaf)) { throw 'Archived TrackLab launcher missing.' }
$paks = Join-Path $archive 'Windows\TrackLab\Content\Paks'
foreach ($suffix in 'pak','ucas','utoc') {
    if (-not (Get-ChildItem -LiteralPath $paks -Filter "*.$suffix" -File | Where-Object Length -GT 0)) {
        throw "Missing archived .$suffix payload."
    }
}
Write-Output $player

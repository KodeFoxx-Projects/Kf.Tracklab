$ErrorActionPreference = 'Stop'
$previousPath = $env:PATH
$previousRoot = $env:DOTNET_ROOT
$previousCliHome = $env:DOTNET_CLI_HOME
$previousGodot = $env:GODOT
Push-Location (Join-Path $PSScriptRoot '..')
try {
    . .\tools\env.ps1

    $forceImport = $false
    $passArgs = @($args)
    if ($passArgs.Count -gt 0 -and $passArgs[0] -eq '--force-import') {
        $forceImport = $true
        $passArgs = if ($passArgs.Count -gt 1) { $passArgs[1..($passArgs.Count - 1)] } else { @() }
    }

    $buildArgs = @('Kf.TrackLab.csproj')
    $assetsJson = '.godot\mono\temp\obj\project.assets.json'
    if (Test-Path -LiteralPath $assetsJson) {
        $assetsTime = (Get-Item -LiteralPath $assetsJson).LastWriteTimeUtc
        $staleRestore = ((Get-Item -LiteralPath 'Kf.TrackLab.csproj').LastWriteTimeUtc -gt $assetsTime) -or
            ((Test-Path -LiteralPath 'Directory.Build.props') -and ((Get-Item -LiteralPath 'Directory.Build.props').LastWriteTimeUtc -gt $assetsTime)) -or
            ((Test-Path -LiteralPath 'Directory.Packages.props') -and ((Get-Item -LiteralPath 'Directory.Packages.props').LastWriteTimeUtc -gt $assetsTime))
        if (-not $staleRestore) { $buildArgs += '--no-restore' }
    }
    if ($env:TRACKLAB_NO_BUILD_SERVERS -eq '1' -or $env:CI -eq 'true') {
        $buildArgs += @('--disable-build-servers', '-p:UseSharedCompilation=false')
    }

    dotnet build @buildArgs
    if ($LASTEXITCODE) { exit $LASTEXITCODE }

    $stamp = '.godot\imported\.tracklab-import-stamp'
    $needsImport = $forceImport -or !(Test-Path -LiteralPath '.godot\imported') -or !(Test-Path -LiteralPath $stamp)
    if (-not $needsImport) {
        $stampTime = (Get-Item -LiteralPath $stamp).LastWriteTimeUtc
        if ((Get-Item -LiteralPath 'project.godot').LastWriteTimeUtc -gt $stampTime) {
            $needsImport = $true
        } else {
            $newerAsset = Get-ChildItem -LiteralPath 'Assets' -Recurse -File |
                Where-Object { $_.LastWriteTimeUtc -gt $stampTime } |
                Select-Object -First 1
            if ($newerAsset) { $needsImport = $true }
        }
    }
    if ($needsImport) {
        # Piping makes PowerShell wait even when GODOT points to the GUI executable.
        & $env:GODOT --headless --path $PWD.Path --import | ForEach-Object { $_ }
        if ($LASTEXITCODE) { exit $LASTEXITCODE }
        New-Item -ItemType Directory -Force -Path '.godot\imported' | Out-Null
        Set-Content -LiteralPath $stamp -Value '' -NoNewline
    }
    & $env:GODOT --path $PWD.Path @passArgs | ForEach-Object { $_ }
    exit $LASTEXITCODE
} finally {
    $env:PATH = $previousPath
    $env:DOTNET_ROOT = $previousRoot
    $env:DOTNET_CLI_HOME = $previousCliHome
    $env:GODOT = $previousGodot
    Pop-Location
}

# Windows counterpart of capture-intro.sh. Requires Python 3 and FFmpeg 7
# with libx264. Set TRACKLAB_CAPTURE_DIR for previews to keep README GIFs intact.
# Use -Frames <directory> to re-encode an existing frame*.png + frame.wav take.
param(
    [ValidateSet('intro', 'broadcast', 'incident')][string]$Mode = 'intro',
    [string]$Frames
)
$ErrorActionPreference = 'Stop'
$modeName = $Mode.ToLowerInvariant()
$count, $title, $loop = switch ($modeName) {
    'intro'     { 903, 'Intro',     'design' }
    'broadcast' { 960, 'Broadcast', 'racing' }
    'incident'  { 750, 'Incident',  'incident' }
}
if ($Frames) { $Frames = (Resolve-Path -LiteralPath $Frames).Path }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $local = '.tools/movie-encoder/imageio_ffmpeg/binaries'
    $ffmpeg = if ($env:FFMPEG) { $env:FFMPEG }
              elseif (Test-Path -LiteralPath $local) {
                  (Get-ChildItem -LiteralPath $local -Filter 'ffmpeg-*.exe' | Select-Object -First 1).FullName
              }
    if (!$ffmpeg) { $ffmpeg = (Get-Command ffmpeg -CommandType Application | Select-Object -First 1).Source }
    $python = (Get-Command python -CommandType Application | Select-Object -First 1).Source
    $scratch = [IO.Directory]::CreateDirectory((Join-Path $PWD.Path '.tools')).FullName
    $stage = Join-Path $scratch ('capture-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        if (!$Frames) {
            # Use Movie Maker's own audio mix. Leave two frames for shutdown.
            $Frames = $stage
            & ./tools/preview.ps1 --windowed --always-on-top --resolution 1280x800 --disable-vsync `
                --fixed-fps 30 --write-movie (Join-Path $stage 'frame.png') --quit-after ($count+2) `
                '--' "--record-$modeName" '--frame-clock'
            if ($LASTEXITCODE) { throw "Godot capture failed ($LASTEXITCODE)" }
        }
        & $python -B tools/encode-intro.py $ffmpeg $modeName $count $Frames $stage
        if ($LASTEXITCODE) { throw 'Movie encoding failed' }

        $movies, $loops = 'Builds', 'docs/media'
        if ($env:TRACKLAB_CAPTURE_DIR) { $movies = $loops = $env:TRACKLAB_CAPTURE_DIR }
        foreach ($folder in $movies, $loops) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
        $moviePath = Join-Path $movies "TrackLab-$title.mp4"
        $loopPath = Join-Path $loops "$loop.gif"
        Move-Item -LiteralPath (Join-Path $stage 'movie.mp4') -Destination $moviePath -Force
        Move-Item -LiteralPath (Join-Path $stage 'loop.gif') -Destination $loopPath -Force
        Write-Output "Saved $moviePath and $loopPath"
    } finally {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($stage)) -eq $scratch) {
            Remove-Item -LiteralPath $stage -Recurse -Force
        }
    }
} finally {
    Pop-Location
}

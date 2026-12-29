# Recapturing the 0.4 loading films

These are real game frames made in a disposable, offline TrackLab source copy using Godot 4.8 .NET in Compatibility mode. No audio, capture sources or third-party encoder libraries are needed by the player. Keep all capture tooling out of exports.

## Capture

Prepare an isolated, imported development checkout with a private Godot user-data directory, an empty loading/ output directory and 5 GB of free space. In this disposable copy only, copy Capture.cs.txt to Editor/TemporaryPoster.cs. Add the following hooks to Studio.

- At the start of the asynchronous smoke check in Editor/Verification.cs, before the other probes, add `if(OS.GetCmdlineUserArgs().Contains("--poster")) { await Poster(); BeginShutdown(); return; }`.
- In Editor/EditorHud.cs, add `if(renderingPoster) return;` at the start of _Draw.
- In Editor/Studio.cs, guard the regular flare update with `if(!renderingPoster) UpdateLensFlares();`.

Build and run with a display and working GPU. Use your Godot .NET executable in place of godot.

```sh
dotnet build -c Debug
godot --windowed --resolution 1280x800 --audio-driver Dummy --path . --quit-after 2000 -- --smoke --poster
```

Use the contact sheet loading/Contact.png to check crops. Raw outputs are 1280 × 800 RGB8, top row first. JPEGs at quality 0.93 come directly from the first presented frame. The first six scenes, next four and final panorama originally ran as three passes. This consolidated camera rig retains all three sets of paths. Clouds, crowd motion, spray and lighting can differ across GPU timings and game versions. For the last shot the camera adapts ground haze to altitude and extends the same sky shader to the finite terrain edge.

## Encode with Xiph

The original capture used [libogg 1.3.6](https://downloads.xiph.org/releases/ogg/libogg-1.3.6.tar.xz) and [libtheora 1.2.0](https://downloads.xiph.org/releases/theora/libtheora-1.2.0.tar.xz) on Apple Silicon. Install the two development packages or use the following build in a temporary directory after downloading and checking the archives. The SHA-256 values are `5c8253428e181840cd20d41f3ca16557a9cc04bad4a3d04cce84808677fa1061` for Ogg and `ebdf77a8f5c0a8f7a9e42323844fa09502b34eb1d1fece7b5f54da41fe2122ec` for Theora.

```sh
export PREFIX="$PWD/local"
mkdir -p "$PREFIX"
tar xf libogg-1.3.6.tar.xz
tar xf libtheora-1.2.0.tar.xz
(cd libogg-1.3.6 && ./configure --prefix="$PREFIX" --enable-static --disable-shared && make -j5 && make install)
(cd libtheora-1.2.0 && CPPFLAGS="-I$PREFIX/include" LDFLAGS="-L$PREFIX/lib" OGG_CFLAGS="-I$PREFIX/include" OGG_LIBS="-L$PREFIX/lib -logg" ./configure --prefix="$PREFIX" --enable-static --disable-shared --disable-examples --disable-doc --disable-spec --disable-asm --disable-oggtest --disable-vorbistest && make -j5 && make install)
```

Copy encode.c to the raw output directory and run there. This is a C99 authoring tool with standard file I/O. Use the same libraries with your local C compiler on Windows.

```sh
cc -std=c99 -O3 encode.c -I"$PREFIX/include" -L"$PREFIX/lib" -ltheoraenc -ltheoradec -logg -o encode
id=0
for quality in 31 31 27 36 31 36 30 30 24 30 30
do
    ./encode "shot$id.rgb" "shot$id.ogv" "$quality" || exit 1
    id=$((id+1))
done
```

Each silent Ogg Theora stream uses limited-range YCbCr 4:2:0 and contains 108 frames at 24 fps. For the moving cars, capture 120 source frames. Frames 12–119 play forward with a smooth half-second dissolve from the last 12 into frames 0–11. The next frame is naturally frame 12. The scenery cameras move on periodic arcs and use all 108 frames without a dissolve. Review at least two full repeats and verify the corresponding JPEG appears before the movie. Only copy the 11 JPEGs and 11 OGVs into the asset directory using the game's naming convention.

| ID | View |
| --- | --- |
| 0 | Briarfall Park Formula duel |
| 1 | Zolder GT in rain |
| 2 | Antwerp cathedral |
| 3 | Heathrow runway and apron |
| 4 | Spa Clio trackside sweep |
| 5 | Silver Basin lake |
| 6 | Highbank truck in rain |
| 7 | Porto Mare M2 after rain |
| 8 | Spa Formula duel from above |
| 9 | Meadow Club wet Formula |
| 10 | Briarfall Park sunrise panorama |

## Snetterton in 0.5

Shot 11 is a silent 108-frame orbit above Bentley Straight. Use the same isolated setup and hooks with `Snetterton.cs.txt` as `Editor/TemporaryPoster.cs`. It writes the JPEG, RGB frames and three quarter-turn stills to `loading/`. Encode the RGB frames from that directory with a Theora-enabled FFmpeg build.

```sh
ffmpeg -f rawvideo -pixel_format rgb24 -video_size 1280x800 -framerate 24 -i shot11.rgb -an -map_metadata -1 -pix_fmt yuv420p -c:v libtheora -q:v 6 shot11.ogv
```

Check that the bridge lettering stays legible, with no HUD or FPS overlay in the footage. Import `shot11.jpg` and `shot11.ogv` under `Assets/Loading`. Run `-- --smoke --loading-probe --hold-load` with a display to verify all 12 clips and the Snetterton loop.

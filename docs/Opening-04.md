# TrackLab 0.4 opening · Slipstream

This page records the 0.4 film and its original rehearsal. For the current opening, use the [0.7 shot timings and capture instructions](Release.md#07-opening-capture) and [live playback check](Release.md#real-time-intro-check).

Open a bend at Ardenne Park. Watch a Clio and an M2 converge under Heathrow's terminal, then dive past the cathedral at Antwerp. Back at Ardenne, one camera follows a pair of Formula cars from golden sunlight into rain. A GT rides the wet kerb. The next driver loses the rear.

![Twenty in-engine stills from the designer, M2 and Formula details, Heathrow, Antwerp, sunset, rain, impact and flatbed recovery](media/04-opening.jpg)

Godot stages this [0.4 opening](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/186) with the game's circuits, cars, liveries, lighting, weather and recovery equipment. These twenty frames come from the running game. The camera, animated plans and music follow a shared clock.

**29.00 seconds** of picture and sound follow the initial graphics warm-up. The 2.40 s KodeFoxx signature leads into **Slipstream**, an original 26.60 s score. The final credit reads “Designed by Yves Schelpe and Codex · KodeFoxx”.

## Loading a circuit

![A user-edited circuit with its radius, outline and length over a wet GT shot](media/04-loading.png)

Startup goes straight to the KodeFoxx signature. The first logo pose stays on screen while the engine prepares the scene. The chime starts the animated signature and the score follows. No venue film, progress overlay or menu music precedes the signature. Both desktop packages include a [standalone copy of the 0.4 film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-Intro.mp4).

Choosing a circuit can play one of eleven 1280 × 800 loading films. The library favours the selected venue. A matching still covers the first decoded frame. Each silent film lasts 4.5 seconds at 24 fps and loops over the player’s music. The overlay names the current operation. The music fades into the flyover and stays off during driving unless enabled.

![High view of Ardenne Park from the loading film](media/04-panorama.png)

The white route and turn marker use the actual fitted road, including alternate layouts and drafts. The background during library construction is stock game footage. Hotlap opens on the selected 3D world and descends toward its landmark or a numbered turn. Private test layouts omit the outline, measurements and title.

For a reproducible check, run the editor at 1280 × 800 with `-- --smoke --loading-probe --hold-load`. The probe renders all views, waits for one real loop, compares a 19 m edit against the original route, checks a draft and private preview and exercises both audio themes. Use `Builds/Loading-Boot.png` to inspect the opening logo separately from the venue reels. See the [capture and encoding recipe](../tools/loading/README.md).

## Shot list

The score starts at 0.00 on the first frame of the editor. Add 2.40 s to locate a cue relative to the studio signature.

| Score time | Shot | What to watch and hear |
| ---: | --- | --- |
| 0.00 | CornerEdit | The grid tightens around Turn 5 at Ardenne Park. A radius drag starts at 19 m and redraws the bend under the opening strings. |
| 2.40 | Livery | The M2 CS Racing keeps rolling as its paint changes twice on the beat at 3.075 and 3.750. Follow the wheels through all three designs. |
| 4.60 | Helmet | Sunlight crosses the moving Formula driver's helmet. |
| 5.75 | Braking | The nose dips under braking. A narrow band of brake heat builds and fades around a dark hub. |
| 6.55 | RunwayDive | Fly over Heathrow and tilt to a plan view. A projected edit moves Turn 3 and opens its 24 m radius. The guides settle on the actual kerbs as the grid fades. |
| 9.05 | RunwayPan | Pick up the same Clio Cup and M2 at track level as the gap closes. |
| 10.50 | CityOrbit | Swing past the west face of Antwerp's cathedral into a steep overhead. |
| 12.77 | StreetPass | Follow the truck through the same street from the roadside. |
| 14.02 | Approach | Start a continuous 4.20 s Formula pan. The lead car changes paint at 14.56, 15.11 and 15.65 as the shadows shift. Clouds build before first drops at 15.15, road wetting at 15.45 and spray at 15.70. |
| 17.04 | TracksidePass | Hold the pan through the closest pass at 17.36 and the green gantry. The rain grows throughout the move. Check for any flash or focus reset. |
| 18.22 | Kerb | Carry the rain into the GT shot. The tyres hit standing water at the apex at 19.42. |
| 20.62 | Contact | Start in the cockpit, then cut outside at 21.24. The score pulls back before the impact at 22.52. Watch for detached parts, dust and double yellow. |
| 23.49 | TitleBoom | Pull back over the live flatbed lift. The damaged Formula car stays on screen under the TrackLab title. The beacons catch the lens. |
| 25.60 | Menu reveal | Restore the player's graphics profile. Let the final second of music fade into the menu. |
| 26.60 | End | The menu owns the camera and sound. |

## Staging and rendering

[OpeningShots.cs](../Editor/OpeningShots.cs) sets the cut times. [Opening.cs](../Editor/Opening.cs) stages the cars and warms the venue cameras, menu lighting and graphics paths behind the slate. [OpeningRaster.cs](../Editor/OpeningRaster.cs) uses the editor's geometry solver on a temporary circuit copy for the runway drag. [OpeningLift.cs](../Editor/OpeningLift.cs) operates the recovery rig. The sweeps, grids and colour treatment belong to the film.

During playback the camera uses 18-sample focus, high lighting, shadows, full crowds, lens flares and rain, with a vignette and soft highlight roll-off. The world targets 3.69 megapixels with scale bounded between 0.25× and 1.25×. Multisampling uses 4× through 2.30 megapixels and 2× above that. Titles and controls stay at native resolution. Completion and skip restore the chosen graphics settings without writing new preferences.

## Timing reference

One 1440 × 900 rehearsal on an Apple M5 with Godot 4.8 Compatibility and the dummy audio driver reached the signature in 2.99 s. The signature lasted 2.404 s. Across 3,135 score frames, p95 was 10.35 ms, p99 was 15.21 ms and the slowest frame took 25.79 ms. The paired run and engine logs put the menu at 25.603 s, with a largest cue offset of 9 ms. This development run preceded the final decal contrast adjustment. Windows playback and audible transitions need separate checks.

## Rehearse on Windows

1. Run `./tools/preview.ps1 --headless '--' '--smoke' '--intro-controls-probe'`. Check pointer, Escape, Space, F6, music gain and persisted mute. Repeat a real skip in rain and during recovery. Check that the menu is free of droplets, debris, vehicles from the film and engine tails.
2. Keep the game visible and focused. With the local Builds folder present, run `./tools/preview.ps1 --windowed --resolution 1440x900 --log-file "$PWD/Builds/intro-probe.log" '--' '--smoke' '--intro-probe' '--hold-size'`. Repeat without `--hold-size` to exercise resizing. For the exported game use `-- --smoke --intro-probe --hold-size --package-display` without window overrides.
3. Pair the printed `TRACKLAB_RUN_LOG` path with that session's probe log and run `node tools/check-opening.mjs "<run.jsonl>" "<intro-probe.log>"`. The 13 cues after the opening frame must land within 50 ms. A recorded frame of 150 ms or longer fails the check.
4. Compare a cold start and a repeat on the same display. Check [rendering targets](Rendering-review.md) separately, with p95 frame time at or below 16.67 ms for Windows and 33.33 ms for Mac. Review the terminal edit, rain, lift and menu reveal in motion. Record missed sound events, stalls and settings in [the Windows test issue](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189).
5. Listen through the menu at normal music volume and muted. For this rehearsal, use the [0.4 checkout](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/v0.4) and its matching score and timing tools. The [current opening](Release.md#07-opening-capture) uses a different score and shot list.

For [#192](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/192), keep `fullscreen` startup, `fixed` window and `resize` results separate. In a resize run compare the maximize and fullscreen peaks individually against 150 ms. The timing checker exits with 0 for a pass, 1 for a failure or invalid evidence, and 3 for skipped playback. Repeat a skipped run without input. The first skip records only the input category and playback phase. It omits typed characters, button codes and device identifiers. Builds predating these diagnostics cannot identify why a run ended early.

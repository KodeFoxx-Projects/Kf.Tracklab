[![TrackLab 0.5. A GT slides across a wet kerb, a corner takes shape in the editor and a Formula car races past the Kyalami pits.](docs/media/05-hero.gif)](docs/media/TrackLab-Intro.mp4)

# TrackLab 0.5 · Can you teach the AI a faster line?

**[Get the game](#get-the-game) · [Watch the 30-second opening](docs/media/TrackLab-Intro.mp4) · [First drive](#first-drive) · [Controls](#controls) · [Build from source](#run-from-source)**

You’ve built a hairpin at the end of a long straight. The AI brakes early. You think you can brake later. **Take the wheel for one corner** and find out who’s ahead 80 metres past the exit.

Miss the next bend? You can lose the lap and still give the AI a clean corner to try. Or go back to the editor, move the apex and see if your idea works better in a racing truck.

Offline single-player · Windows x64 and macOS · Keyboard and Xbox controller · [Still banner](docs/media/05-hero.png) · [Changelog](CHANGELOG.md)

## In the 0.6 preview · Race yesterday’s lap on today’s track

| Follow the concrete onto Monza’s banking | Pick a ghost to beat |
| --- | --- |
| ![A Formula car rides the weathered concrete on Monza Oval.](docs/media/06-monza-slab.jpg) | ![Zolder ghost picker with a sunset lap selected and two faster alternatives.](docs/media/06-ghost-picker.jpg) |

[Build the preview](#run-from-source) to try these features. The packaged downloads below are still 0.5.

1. **Make a patch of road your own.** In Design, open **Surface** with **S** or D-pad Down. Pick a section on the map, repave one strip and shuffle the repairs. Try the [Zolder chicane](docs/media/06-zolder-repairs.jpg) or compare the asphalt GP course at Monza with the [transition onto the historic banks](docs/media/06-monza-transition.jpg).
2. **Leave a line.** Start a Hotlap on **Green**. Compare [the first pass](docs/media/06-green.jpg) with [the same view after repeated laps](docs/media/06-evolved.jpg). Rain gradually washes away the rubber. Start at sunset with the clock at **60×** and watch [the lights take over](docs/media/06-clock-night.jpg). Your lap timer still runs in real seconds.
3. **Choose your target.** In **Review hotlap → Ghost laps**, choose **Automatic best** and drive a complete, clean manual lap in fixed weather. Next time, filter by **Matching** or select a run from a different time, wetness or starting grip. That lap stays your target even if you beat it. Deleting a recording leaves your best time and telemetry intact. The game can recover earlier recordings that still exist, though older versions did not keep every lap.

4. **Listen for the shift.** Watch a GT light up the [damp road at Zolder](docs/media/06-exhaust-night.jpg), then try the [truck’s twin stacks](docs/media/06-exhaust-diesel.jpg). Hear the [six GT exhaust bursts](docs/media/06-afterfire-variants.wav) or compare the old and new mixes for [gear changes](docs/media/06-engine-ab.wav) and [gravel](docs/media/06-gravel-ab.wav). Each comparison plays the old mix first.

## First drive

### 01 Draw a corner worth racing twice

Choose **First drive · Teach the AI** for a copy of Meadow Club. Tighten the bend to **30 m**, keep it at **48 m** or open it to **72 m**. Select **Start recorded hotlap**. The AI runs at 4× and pauses after setting a timed lap.

[See the three Meadow Club choices](docs/media/05-first-drive.png)

![A four-turn circuit gains a chicane. The designer shows the new eight-turn layout and the truck braking guide.](docs/media/05-draw.gif)

Want to start from scratch? Choose **Open designer → New**. Place points and leave a long straight for the pits. Press **Enter** to close the loop, then **V** to select a point. Move it or change its **Radius**. Press **F5** to take your design to the garage.

### 02 Take the wheel

Choose **Take the wheel** when First drive pauses. In a regular hotlap, press **Tab** or **View** on Xbox before the braking zone. Try moving your braking point by a car length. Turn in late, straighten the car and get back on the power. Stay inside the limits through the exit and for another 80 metres.

![Two Formula cars run side by side past the Ardenne Park grandstand as the rain arrives in the opening film.](docs/media/05-drive.gif)

*Ardenne Park in the opening film.* For a solo run, choose **Hotlap**, pick a circuit and car, then leave **AI driver** on. Select **Next · Weather**, fixed dry conditions and automatic tyres. Choose the time of day on **Review hotlap** and start. Try all three Snetterton layouts with the same car.

### 03 Find the missing tenth

Open **Pause → First drive → Compare lines** when both passes are ready. Follow the cyan reference and the orange attempt. Where did the gap open up?

![A private Formula lesson at Zolder goes from selecting turn 5 to driving the reference and comparing both lines.](docs/media/05-teach.gif)

In [this private lesson at Zolder](docs/media/05-lesson-compare.png), the reference reaches the checkpoint **0.092 seconds sooner**. Move along the graph to see where the second line starts to lose time. Try a wider entry and run it again.

In a recorded session, **hand back with Tab or View**. The AI can evaluate a saved pass, try an uncertain line privately or stick with its old line if yours costs time. **Retry** shows what it kept. Choose **Practise privately** to experiment without saving a lesson.

### 04 Bring the rain to Kyalami

![Kyalami in Scene lab. The sun sets, the lights come on and the road stays wet after the rain stops.](docs/media/05-weather.gif)

Start a regular **Hotlap** at [Kyalami](docs/media/05-kyalami-crest.png) with rain at sunset. Open **Pause → Scene lab** or press **Ctrl + F3**. Choose **Drive live**, pin a patch of road and stop the rain. Watch how much water is left when you come past again. The clip speeds up the weather controls.

Live experiments and changing weather are untimed. Use fixed conditions for records and AI adoption.

### 05 Watch it back

| A clean stop | A wet exit |
| --- | --- |
| ![A Formula wheel change ends as the crew step back and the release signal turns green.](docs/media/05-pit.gif) | ![The view cuts from the cockpit to a slide across the gravel and a wheel separating at the barrier.](docs/media/05-impact.gif) |

*Two cuts from the [opening film](docs/media/TrackLab-Intro.mp4).* In a hotlap, press **P** to call for tyres. If you need a lift back, choose **Pause → Flatbed** and confirm. The garage crew checks the car and repairs the damage.

Caught a moment you want to keep? Open **Pause → Watch replay**. The 0.6 preview keeps the last five minutes of action in memory. The published 0.5 build keeps 30 seconds. **Space** pauses, **← / →** step a quarter second and **Page Up / Page Down** jump between events. Press **C** for a different angle. Choose **Set start**, **Set end** and **Save clip** to keep a local replay.

![Trimming a Zolder replay with the camera beside the pit wheel.](docs/media/05-replay92-PitWheel.png)

## Controls

| On track | Keyboard | Xbox defaults |
| --- | --- | --- |
| Take over or hand back | Tab | View |
| Steer | ← / → | Left stick |
| Accelerate / brake | ↑ / ↓ | RT / LT |
| Cycle cameras | C | Y |
| Request a pit stop | P | X |
| Call a flatbed | T, then confirm | LB, then confirm |
| Pause | Esc | Menu |

For a playtest, **F8** marks a moment and **Shift + F8** reveals the local log. [Review the run](logging.md) before sharing a result. Keep personal circuits and raw logs private.

## Get the game

**[TrackLab 0.5 · Build 126](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.5)** includes the game, runtime and opening film. Download your platform ZIP below and extract the entire archive into a new folder.

**Upgrading from 0.4?** Both versions use the same saves and settings. [Back up your profile](docs/Release-0.5.md#back-up-before-first-launch) before launching. Coming from a 0.5 preview? [Transfer your circuits](docs/Release-0.5.md#transfer-a-circuit) from the separate preview profile.

| Download | First launch |
| --- | --- |
| [Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.5/TrackLab-0.5-20261226.205758-Windows.zip) | Open **TrackLab → TrackLab.exe**. Keep the pack and data folder beside the unsigned executable. |
| [Mac · Apple silicon and Intel](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.5/TrackLab-0.5-20261226.205758-macOS.zip) | On macOS 14 or newer, open **TrackLab.app**. The app is ad hoc signed and unnotarized. macOS may block it. |

[0.5 checksums](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.5/TrackLab-0.5-20261226.205758-SHA256SUMS.txt) · [0.5 film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.5/TrackLab-Intro.mp4) · [Installation and known issues](docs/Release-0.5.md) · [Report a playtest](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195)

## Run from source

Install Git with SHA-256 support, [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/) and the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) specified by [global.json](global.json). Put `dotnet` on your PATH. For the preview scripts, put `godot` on your PATH or set `GODOT` to the editor executable. The first restore needs NuGet access.

```sh
git clone --branch release/0.6 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
dotnet build Kf.TrackLab.csproj -c Release
```

The preview scripts build the debug project, import assets and start the game. **Development 0.6** keeps its saves and logs in `Preview-0.6`. The [published 0.5 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/v0.5) uses the stable profile. Use the second command on each platform for a smoke test with temporary saves and a separate engine log.

**Windows x64 · PowerShell**

```powershell
.\tools\preview.ps1
.\tools\preview.ps1 --headless --log-file (New-TemporaryFile).FullName '--' --smoke
```

**macOS 14 or later · Terminal**

```bash
bash tools/preview.sh
bash tools/preview.sh --headless --log-file "$(mktemp)" -- --smoke
```

### Check a change

For isolated Godot checks in Codex, see the optional [Godot MCP setup](docs/Godot-MCP.md).

```sh
dotnet run -c Release --project Tests/GeometryTests.csproj
dotnet run -c Release --project Tests/Storage/StorageTests.csproj
dotnet run -c Release --project Tests/Racing/RacingTests.csproj
dotnet run -c Release --no-build --project Tests/Racing/RacingTests.csproj -- --teaching
```

### Export a player

Install the matching [4.8 .NET export templates](https://godotengine.org/download/archive/4.8-stable/). After the first import, run this in PowerShell with the Godot console executable available as `godot`. Use a fresh output folder.

```powershell
New-Item -ItemType Directory -Path Builds/Windows
godot --headless --path . --export-release "Windows Desktop" Builds/Windows/TrackLab.exe
```

For the versioned Windows and universal Mac archives, install Node.js and the Apple command line tools on macOS and run `bash tools/export.sh all`. Follow the [release checklist](docs/Release.md) to verify the pair. [Blender setup](tools/blender/README.md) is optional for artists. The game and build use the exported assets already in this repository.

## Credits and licences

**Designed by Yves Schelpe and Codex · KodeFoxx**

TrackLab source is available under the [MIT licence](LICENSE). The opening and About screen use the [KodeFoxx Projects](https://github.com/KodeFoxx-Projects) logo. See the [studio credits](Assets/Studio-LICENSE.txt) and [opening score credits](Assets/Intro-LICENSE.txt), including the Versilian Studios Chamber Orchestra samples.

The real-world circuits are editable approximations for play. Heights and turn radii are estimates. TrackLab generates the pit lanes, sectors and scenery.

<details>
<summary><strong>Circuit references, design research and third-party licences</strong></summary>

- The engine and data layer include [Godot](Assets/Godot-LICENSE.txt), [Godot third-party](Assets/GodotThirdParty-LICENSE.txt), [.NET](Assets/DotNet-LICENSE.txt), [.NET third-party](Assets/DotNetThirdParty-LICENSE.txt) and [SQLite provider](Assets/SQLite-LICENSE.txt) notices. Keep these with redistributed builds.
- [Inter](Assets/Inter-LICENSE.txt) and [Barlow](Assets/Barlow-LICENSE.txt) use the SIL Open Font License.
- The width controls draw on [FIA Appendix O, §7.3](https://www.fia.com/system/files/documents/appendix_o_2026_published_03112026_3.pdf#page=18). TrackLab applies one width throughout, including the grid.
- Flag colours and meanings draw on [Formula 1’s guide to flags](https://www.formula1.com/en/latest/article/the-beginners-guide-to-formula-1-flags.T5DqOqbWI6S4Va8Y5yMld). TrackLab uses simplified rules for a single car.
- Livery research included [Andy Werner on designing in 3D](https://prod.pdg-pcom-contenthub.pdcp.porsche.digital/stories/design/how-to-design-a-porsche-racecar-livery-with-andy-werner/) and [Andy Blackmore on fitting graphics around bodywork](https://www.fcpeuro.com/blog/qa-with-andy-blackmore-the-man-behind-fcp-euros-2019-livery). The fictional vehicles and patterns in TrackLab are original.
- Circuit references include the [Spa-Francorchamps map](https://www.spa-francorchamps.be/assets/e70cff50-ae5d-4aaa-896b-54c8a953a357/all-plan-acces.pdf#page=3), [Nürburgring GP profile for Eifel GP](https://overcut.gg/tracks/nurburgring), [Zolder elevation profile](https://overcut.gg/tracks/zolder), [Lotus on Track's Zolder guide](https://www.lotus-on-track.com/circuit-guides/zolder/) and [Gridtime's Zolder layout](https://gridtime.aluxzenlabs.com/en/circuits/be/circuit-zolder).
- For background on exit priority, trajectory planning and repeated-lap learning, see [Driver61](https://driver61.com/uni/different-corner-technique/), [Kapania, Subosits and Gerdes](https://arxiv.org/abs/1902.00606) and [Rosolia and Borrelli](https://arxiv.org/abs/1901.08184). TrackLab uses simpler rules for interactive editing and driving.
- [Kenney Interface Sounds](https://kenney.nl/assets/interface-sounds), [Racing Game Menu by MintoDog](https://opengameart.org/content/racing-game-menu) and the [garage recordings](Assets/Interface-LICENSE.txt) are CC0. The game also includes four original synchronized stems. See [team radio credits](Assets/Radio-LICENSE.txt) for the voices and [the generator](tools/radio/generate.py) for offline speech assembly.
- [vinish.dev](https://vinish.dev/free-sound-effects) supplied [engine, skid and shift sounds](Assets/Audio-LICENSE.txt) under CC BY 4.0. TrackLab loops, pitches and layers the clips. [Freesound recordings](Assets/SurfaceAudio-LICENSE.txt) and [Kenney trackside models](Assets/Trackside-LICENSE.txt) are CC0.
- [Joseph Sardin at BigSoundBank](Assets/Audio-LICENSE.txt) recorded the pneumatic wrench, falling metal and rain on a car roof. TrackLab uses edited excerpts under CC0.

</details>

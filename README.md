# TrackLab · Can you teach the AI a faster corner?

Draw a hairpin. Watch the AI brake for it, take the wheel and try a later apex. Compare your speed **80 metres past the exit**. Sometimes the quickest way down the straight starts with a slower turn.

**[Try 0.7 on Windows](#get-the-game) · [Stable 0.6](#stable-06) · [Build from source](#run-from-source) · [First drive](#first-drive) · [Controls](#controls) · [Watch the 0.6 opening](docs/media/TrackLab-Intro.mp4)**

[![TrackLab 0.6 in motion. Edit a bend, climb Monza’s banking, chase a ghost and call the pit crew.](docs/media/06-hero.gif)](docs/media/TrackLab-Intro.mp4)

Offline single-player · Windows x64 · macOS · Keyboard, mouse and Xbox controller

> **[0.7 Preview 130AG for Windows](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.7-preview.130AG)** lets you try Practice Day, generate terrain and race the new speedways. The screenshots follow 0.7. The animated clips come from earlier releases. **0.6 remains the stable version** for Windows and Mac.

## Two ways to spend a Sunday

| [Hotlap](docs/media/07-setup-hotlap.png) | [Practice Day](docs/media/07-setup-practice-day.png) |
| --- | --- |
| Pick your starting fuel and tyres. Fuel stays fixed and routine wear is off. Set a clean solo lap and chase your ghost. | Fuel burns off and each tyre wears separately. Watch the temperatures, decide when to pit and see what the next set can do. |

Damage matters in both modes. If you hit the wall, open **Pause → Pit wall** to [check the engine and coolant](docs/media/07-pit-repair.png). Press **P** to request a stop. If you can’t make it back, press **T** and confirm the flatbed.

| Call the crew | Miss the braking point |
| --- | --- |
| ![A Formula tyre change ends as the crew step back and signal green.](docs/media/05-pit.gif) | ![A car slides across the gravel and loses a wheel on impact.](docs/media/05-impact.gif) |

## First drive

1. Choose **First drive · Teach the AI**. Pick a [30, 48 or 72 m corner](docs/media/05-first-drive.png) on a copy of Meadow Club. Choose **Start recorded hotlap**. The AI runs at 4× and pauses after a clean timed lap.
2. Take the wheel before turn-in. Try braking a car length earlier so you can straighten the wheel sooner. Stay inside the limits through the exit and for another 80 m.
3. Open **Pause → First drive → Compare lines**. Look for the point where the gap opens. Hand back with **Tab** or **View** and watch the AI test your line.

![Circuit Zolder, turn one. The human pass is 0.150 s quicker with the same exit speed. The AI is retrying the lesson.](docs/media/07-line-review.png)

In this Zolder example the driver gained **0.150 s** and both passes ended at **153 km/h**. A quick corner can still cost time through the next bend. Watch for [a retry](docs/media/07-line-retry.png) or [a return to the previous line](docs/media/07-line-revert.png) after two consecutive slower or invalid trials. A shared lap can teach a clean corner. Solo records require a full lap under your control.

The coach compares your steering, braking, throttle and acceleration at 21 points through the corner. On linked turns, the AI can try your line first and then test a different pedal rhythm. It keeps the change only if it saves time past the exit and over the lap.

Prefer to experiment without saving a lesson? Choose **Practise privately**. [Compare two lines at Zolder](docs/media/05-lesson-compare.png) or read [how the AI evaluates a pass](docs/Corner-learning.md).

## Build a circuit around two lakes

| Choose the landscape | Turn a loop into a chicane |
| --- | --- |
| ![Terrain generator with two lakes, gentle hills and a grove.](docs/media/07-landscape.png) | ![A four-turn circuit gains a chicane and a braking guide.](docs/media/05-draw.gif) |

Choose **Open designer → New**. Copy `TL1-1200-00000029-21223` and select **Paste → Use this terrain** to start with the landscape above. The code shares the starting land. You decide where the road goes.

- Leave a long straight for the pits. Draw around the water or put both ends of a [bridge](docs/media/07-bridge-upper.png) on dry land. Press **Enter** to close the loop.
- Select a bend. Try [more banking](docs/media/07-bank-edit.png), widen the exit or [repave one strip](docs/media/07-paving-strip.png). Press **F5** to take the design to the garage.
- Compare the braking guide in [dry conditions](docs/media/07-brake-dry.png) and [on a drying track](docs/media/07-brake-drying.png). Listen for the change as your tyres [cross different surfaces](docs/media/07-road-comparison.wav).

### What happens if you make that hill steeper?

| Enter at 144 km/h | Enter at 234 km/h |
| --- | --- |
| ![The GT stays on the road as it passes the crest.](docs/media/07-crest-ground.png) | ![The same GT clears the road after the crest at higher speed.](docs/media/07-crest-flight.png) |

Same car, same hill. On this custom circuit the road rises 8 m in 70 m. In the faster run the tyres lose contact, the GT clears the road by 2.19 m and the [suspension compresses on landing](docs/media/07-crest-landing.png). The editor can add [gravel and barriers](docs/media/07-crest-protection.png) where the car could run wide.

## Find your circuit

[36 layouts at 19 venues](docs/Circuit-cards.md) · Formula · GT · Truck · Clio Cup · M2 CS

| Indianapolis · Yard of Bricks | Daytona · Infield kerbs |
| --- | --- |
| ![A GT car approaches the brick timing strip at sunset.](docs/media/07-bricks-chase.png) | ![Yellow kerbs and pale runoff mark a bend at Daytona.](docs/media/07-daytona-wider-entry.png) |

Cross the [weathered bricks](docs/media/07-clay-tyre-paths.png) heading south on the [Indianapolis oval](docs/media/07-picker-indianapolis.png), then head north on one of four road courses. At [Daytona](docs/media/07-daytona.png), try the 31° banking before tackling the Sports Car course. The 2021 route adds a frontstretch chicane. [Compare all eight routes](docs/Speedway-Layouts.md).

Choose **New layout** to edit a copy. Try the same car on [Monza’s concrete](docs/media/06-monza-slab.jpg) or crest the hill at [Kyalami](docs/media/05-kyalami-crest.png) as the sun drops.

## Run it again

![Kyalami in Scene lab. The sun sets, the lights come on and the road stays wet after the rain stops.](docs/media/05-weather.gif)

**Change the weather.** Open **Pause → Scene lab** or press **Ctrl + F3**. Choose **Drive live**, pin a patch of road and stop the rain. How much water is left when you come past again? Use fixed conditions for records and AI adoption.

**Set a target.** Choose a [ghost lap](docs/media/06-ghost-picker.jpg) in Hotlap. For a like-for-like comparison, match the layout, car, starting tyres, fuel and assists. Hotlap and Practice Day keep separate records.

**Watch the replay.** Choose **Pause → Watch replay**. Press **C** to change cameras, **Space** to pause and **← / →** to step a quarter second. [Trim the clip](docs/media/05-replay92-PitWheel.png) with **Set start** and **Set end**, then choose **Save clip**.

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

While the AI drives, press **F** or click [the speed control](docs/media/07-speed-20.png) to cycle from 1× up to 20×. Taking the wheel returns to 1×. The speed reached depends on your computer and the scene.

In the designer’s braking guide, use **Page Up / Page Down** or **D-pad ← / →** to change the car. In Hotlap setup, use **LB / RB** to switch car classes.

For a playtest, **F8** marks a moment and **Shift + F8** reveals the local log. [Review the run](logging.md) before sharing a result. Keep personal circuits and raw logs private.

## Get the game

### Try 0.7 on Windows

**[Download Preview 130AG · Windows x64 · 454 MB](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.7-preview.130AG/TrackLab-0.7-20261229.141855-Windows.zip)** · [Release notes](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.7-preview.130AG) · [SHA-256](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.7-preview.130AG/Windows.sha256)

Extract the entire ZIP into a new folder. Open **TrackLab → TrackLab.exe**. Look for **Development 0.7** in About. This build uses a [separate preview profile](docs/Release-0.7.md). Your 0.6 driver, circuits and ghosts stay where they are. Stable 0.7 will also start fresh.

[Report an issue](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/new) with the preview number and steps to reproduce it. Mac players can use the stable version below while preview testing continues.

### Stable 0.6

**[TrackLab 0.6 · Build 129](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.6)** · `0.6-20261229.014648`. Each ZIP includes the game, runtime and opening film. Extract the entire archive into a new folder.

**Upgrading from 0.4 or 0.5?** Release 0.6 shares your regular saves, settings and records. Close TrackLab and [back up the entire profile](docs/Release-0.6.md#back-up-before-first-launch) before the first launch, even if you install into a different folder. If you played a development build, [transfer your circuits](docs/Release-0.6.md#transfer-a-circuit) from the separate `Preview-0.6` profile.

| Download | First launch |
| --- | --- |
| [Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-Windows.zip) | Open **TrackLab → TrackLab.exe**. Keep the pack and data folder beside the unsigned executable. |
| [Mac · Apple silicon and Intel](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-macOS.zip) | On macOS 14 or newer, open **TrackLab.app**. The app is ad hoc signed and unnotarized. macOS may block it. |

[0.6 checksums](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-0.6-20261229.014648-SHA256SUMS.txt) · [Still from Monza](docs/media/06-film-269.jpg) · [Download the film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.6/TrackLab-Intro.mp4) · [Installation and known issues](docs/Release-0.6.md)

On Windows, the first driving view can take several seconds to appear. For timing measurements from wet driving in the Rear camera, see [the investigation in #141](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/141). [Hands-on checks for Windows and Mac](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195) continue in 0.7.

## Run from source

These instructions build the **0.7 preview**. For the exact source of a download, replace `release/0.7` in the clone command with `v0.7-preview.130AG` for the Windows preview or `v0.6` for the stable release.

Install Git with SHA-256 support, [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/) and the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) specified by [global.json](global.json). Put `dotnet` on your PATH. For the preview scripts, put `godot` on your PATH or set `GODOT` to the editor executable. The first restore needs NuGet access. The Mac preview script also uses Python 3 to check the desktop session.

```sh
git clone --branch release/0.7 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
dotnet build Kf.TrackLab.csproj -c Release
```

The preview scripts build the Debug project, import assets and start the game. Look for **Development 0.7** in About. [Find your profile and backup instructions](docs/Release-0.7.md#where-your-work-goes). Use the second command on each platform for a smoke test with temporary saves and a separate engine log.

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

[Changelog](CHANGELOG.md) · [Menu navigation](docs/Menu-navigation.md)

## Credits and licences

**Designed by Yves Schelpe and Codex · KodeFoxx**

TrackLab source is available under the [MIT licence](LICENSE). The opening and About screen use the [KodeFoxx Projects](https://github.com/KodeFoxx-Projects) logo. See the [studio credits](Assets/Studio-LICENSE.txt) and [opening score credits](Assets/Intro-LICENSE.txt), including the Versilian Studios Chamber Orchestra samples.

The real-world circuits are editable approximations for play. Heights and turn radii are estimates. TrackLab generates the pit lanes, sectors and scenery.

<details>
<summary><strong>Circuit references, design research and third-party licences</strong></summary>

- The engine and data layer include [Godot](Assets/Godot-LICENSE.txt), [Godot third-party](Assets/GodotThirdParty-LICENSE.txt), [.NET](Assets/DotNet-LICENSE.txt), [.NET third-party](Assets/DotNetThirdParty-LICENSE.txt) and [SQLite provider](Assets/SQLite-LICENSE.txt) notices. Keep these with redistributed builds.
- [Inter](Assets/Inter-LICENSE.txt) and [Barlow](Assets/Barlow-LICENSE.txt) use the SIL Open Font License.
- The width controls draw on [FIA Appendix O, §7.3](https://www.fia.com/system/files/documents/appendix_o_2026_published_03112026_3.pdf#page=18). In 0.7, road widths can vary along a circuit.
- Flag colours and meanings draw on [Formula 1’s guide to flags](https://www.formula1.com/en/latest/article/the-beginners-guide-to-formula-1-flags.T5DqOqbWI6S4Va8Y5yMld). TrackLab uses simplified rules for a single car.
- Livery research included [Andy Werner on designing in 3D](https://prod.pdg-pcom-contenthub.pdcp.porsche.digital/stories/design/how-to-design-a-porsche-racecar-livery-with-andy-werner/) and [Andy Blackmore on fitting graphics around bodywork](https://www.fcpeuro.com/blog/qa-with-andy-blackmore-the-man-behind-fcp-euros-2019-livery). The fictional vehicles and patterns in TrackLab are original.
- Circuit references include the [Spa-Francorchamps map](https://www.spa-francorchamps.be/assets/e70cff50-ae5d-4aaa-896b-54c8a953a357/all-plan-acces.pdf#page=3), [Nürburgring GP profile for Eifel GP](https://overcut.gg/tracks/nurburgring), [Zolder elevation profile](https://overcut.gg/tracks/zolder), [Lotus on Track's Zolder guide](https://www.lotus-on-track.com/circuit-guides/zolder/) and [Gridtime's Zolder layout](https://gridtime.aluxzenlabs.com/en/circuits/be/circuit-zolder).
- For background on exit priority, trajectory planning and repeated-lap learning, see [Driver61](https://driver61.com/uni/different-corner-technique/), [Kapania, Subosits and Gerdes](https://arxiv.org/abs/1902.00606) and [Rosolia and Borrelli](https://arxiv.org/abs/1901.08184). TrackLab uses simpler rules for interactive editing and driving.
- [Kenney Interface Sounds](https://kenney.nl/assets/interface-sounds), [Racing Game Menu by MintoDog](https://opengameart.org/content/racing-game-menu) and the [garage recordings](Assets/Interface-LICENSE.txt) are CC0. The game also includes four original synchronized stems. See [team radio credits](Assets/Radio-LICENSE.txt) for the voices and [the generator](tools/radio/generate.py) for offline speech assembly.
- [vinish.dev](https://vinish.dev/free-sound-effects) supplied [engine, skid and shift sounds](Assets/Audio-LICENSE.txt) under CC BY 4.0. TrackLab loops, pitches and layers the clips. [Freesound recordings](Assets/SurfaceAudio-LICENSE.txt) and [Kenney trackside models](Assets/Trackside-LICENSE.txt) are CC0.
- [Road and verge textures](Assets/Paving/License.txt) come from Poly Haven under CC0. See the [flag credits](Assets/Flags-LICENSE.txt) and [sponsor marks](Assets/Sponsors-LICENSE.txt) for individual sources.
- [BigSoundBank](Assets/Audio-LICENSE.txt) supplied CC0 recordings by Joseph Sardin (pneumatic wrench, sheet steel and rain on a car roof) and DenisChardonnet (iron bar).

</details>

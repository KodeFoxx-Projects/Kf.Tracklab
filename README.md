# TrackLab 0.5

**What if you opened up that last corner?** Change its radius, let the AI put down a lap, then take the wheel. Compare exit speeds, then see who was ahead 80 metres down the straight.

[![TrackLab in motion, from circuit design to the Kyalami pit straight and a Formula tyre change](docs/media/05-hero.gif)](docs/media/TrackLab-Intro.mp4)

[Watch the opening film](docs/media/TrackLab-Intro.mp4) · [Still image](docs/media/05-hero.png) · [Get the game](#get-the-game) · [Build from source](#run-from-source) · [Changelog](CHANGELOG.md)

## First drive

### Draw it

Choose **First drive · Teach the AI**. You get a copy of Meadow Club and one decision. Tighten the bend to 30 m, keep the original 48 m or open it to 72 m. Pick **Start recorded hotlap** and let the AI set a clean reference. It runs at 4× and pauses when it has a timed lap.

![Meadow Club with three corner radii to try in First drive](docs/media/05-first-drive.png)

Want a blank canvas? Choose **Open designer → New**. Place points, leaving a long straight for the pits. Press **Enter** or click the first point to close the loop. Press **V**, select a point, then move it or adjust **Radius**. **F5** opens the garage for your design.

### Drive it

For a ready-made circuit, start at **Hotlap**. Try Kyalami at sunset or pick one of Snetterton’s three layouts. Choose a car, leave **AI driver** on, select **Next · Weather** and try fixed, dry conditions. Choose automatic tyres, set the time of day on the review screen and start the hotlap. Watch how the road drops out of sight over a crest. Take over before the next bend.

![Chase view over the crest at Kyalami with the skyline lit at dusk](docs/media/05-kyalami-crest.png)

| On track | Keyboard | Xbox defaults |
| --- | --- | --- |
| Take over or hand back | Tab | View |
| Steer | ← / → | Left stick |
| Accelerate / brake | ↑ / ↓ | RT / LT |
| Cycle cameras | C | Y |
| Request a pit stop | P | X |
| Call a flatbed | T, then confirm | LB, then confirm |
| Pause | Esc | Menu |

### Teach it a corner

Back at Meadow Club, take the wheel **before** the turn. Try braking a little earlier and turning a little later. Keep the car inside the limits through the exit and for another 80 metres. Open **Pause → First drive → Compare lines** when a comparison is available.

![Zolder turns 5 and 6 with the reference and attempted lines, exit speeds and time difference](docs/media/05-lesson-compare.png)

At Zolder the reference wins this comparison by **0.092 seconds**. Look at where the lines separate and how fast each car leaves the corner. Try again with a wider entry. A faster apex can cost time all the way down the straight.

A clean corner can still count on a shared or invalid lap. Saving a pass gives the AI an example to evaluate. An uncertain line can go through a private trial, and a slower attempt can leave the old line in place. **Retry** lets you see what the AI kept. Changing weather pauses timed records and adoption. Choose **Practise privately** to experiment without saving a lesson.

### Watch it back

Open **Pause → Watch replay** while the moment is still in the last half minute of driving. Press **Space** to pause, use **← / →** to step a quarter second, or jump between events with **Page Up / Page Down**. Press **C** to change the view. Choose **Set start**, **Set end** and **Save clip**.

![Trimming a Zolder replay at the pit wheel with the clip controls open](docs/media/05-replay92-PitWheel.png)

For a playtest, **F8** marks a moment and **Shift + F8** reveals the local log. [Review the run](logging.md) before sharing a result. Keep personal circuits and raw logs private.

## Get the game

**0.5 is in review.** The tour above shows the preview. For a test build, sign in to GitHub, open a successful [0.5 checks run](https://github.com/KodeFoxx-Projects/Kf.Tracklab/actions/workflows/checks.yml?query=branch%3Arelease%2F0.5) and download the artifact whose name starts with `TrackLab-` while it’s available. Extract the artifact, then extract the ZIP for your platform into a fresh folder. Check **About** against the build in `manifest.json`. [Preview notes and save transfer](docs/Release-0.5.md) · [Report a playtest](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195)

**0.4 is the published release.** Both packages include the runtime. Extract the entire ZIP before starting.

| Download | First launch |
| --- | --- |
| [Windows x64](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-Windows.zip) | Open **TrackLab → TrackLab.exe**. Keep the pack and data folder beside the unsigned executable. |
| [Mac · Apple silicon and Intel](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-macOS.zip) | On macOS 14 or newer, open **TrackLab.app**. The app is ad hoc signed and unnotarized. macOS may block it. |

[0.4 checksums](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-0.4-20261222.021519-SHA256SUMS.txt) · [0.4 film](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.4/TrackLab-Intro.mp4)

## Run from source

Install Git with SHA-256 support, [Godot 4.8 .NET](https://godotengine.org/download/archive/4.8-stable/) and the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) specified by [global.json](global.json). Put `dotnet` on your PATH. For the preview scripts, put `godot` on your PATH or set `GODOT` to the editor executable. The first restore needs NuGet access.

```sh
git clone --branch release/0.5 https://github.com/KodeFoxx-Projects/Kf.Tracklab.git
cd Kf.Tracklab
dotnet build Kf.TrackLab.csproj -c Release
```

The preview scripts build the debug project, import assets and start the game. Use the second command on each platform for an isolated smoke test.

**Windows x64 · PowerShell**

```powershell
.\tools\preview.ps1
.\tools\preview.ps1 --headless '--' --smoke
```

**macOS 14 or later · Terminal**

```bash
bash tools/preview.sh
bash tools/preview.sh --headless -- --smoke
```

### Check a change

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

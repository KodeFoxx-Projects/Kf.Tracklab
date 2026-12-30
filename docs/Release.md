# Preparing a TrackLab release

Use one branch per release series, such as `release/0.1`, `release/0.7`, `release/0.7.1`, or `release/1.2.0.1`. Build IDs use Brussels time in the form `<version>-YYYYMMDD.HHMMSS`. Rebuilding from a stamped checkout keeps the ID. Both platform archives contain a matching manifest. See [Release-and-QA-Lifecycle.md](Release-and-QA-Lifecycle.md) for the single-source [`tools/release.json`](../tools/release.json) manifest, `tools/release_cut.py` version-bump automation, and per-version + `qa/main` QA branches.

1. Create the release branch from the reviewed development commit with `python3 -B tools/release_cut.py next <version> --create-branch --init-qa`. Keep every release branch. After publishing and verifying the downloads, lock the packaged branch read-only at the tagged commit. Leave deletion and force pushes disabled. Start the next series from that commit. Version and channel metadata live in [release.json](../tools/release.json) and are read by [version.mjs](../tools/version.mjs).
2. On the existing `release/0.7` branch, run `python3 -B tools/release_cut.py next 0.7 --channel Release --stamp` once to prepare the stable build. Use `python` on Windows. This stamps [BuildInfo.cs](../Editor/BuildInfo.cs), [project.godot](../project.godot) and the [export presets](../export_presets.cfg). Commit all three with [release.json](../tools/release.json). Run `python3 -B tools/release_cut.py check --strict-branch` and `node tools/version.mjs check`. Copy the exact build ID into the [release notes](Release-0.7.md) and update the [general changelog](../CHANGELOG.md) and [Antigravity changelog](../CHANGELOG-Antigravity.md).
3. Run the [isolated smoke test](../README.md#run-from-source) and [test suites](../README.md#check-a-change). Inspect the file printed after `TRACKLAB_RUN_LOG=` with `node tools/review-run.mjs <file>`. Confirm that normal smoke tests report a clean exit with no warnings or errors. Keep diagnostic probes separate from regular playtests. Verify the intro credit, pit launch, manual takeover, AI handover, sector timer and reloading the saved circuit.
4. Review the [intro shot list](../Editor/OpeningShots.cs). If the editor, car models, paint, HUD or cameras changed, [refresh the corresponding README media](#updating-the-gallery).
5. For local checks, export on Windows with `python -B tools/export.py --target windows --channel release` or on macOS with `python3 -B tools/export.py --target macos --channel release`. Extract each versioned ZIP into an empty directory, launch on the corresponding platform and compare the build ID with the manifest. Record any missing platform coverage as an open issue.
6. Review the staged files, excluding the SDK, local profiles, logs and export directory. Push the release branch and link checks to the relevant issues. For 0.7, fast-forward `main` to the same verified commit and check both remote branch heads. Integrate and retest concurrent work before syncing. Use a pull request if protection requires one. Keep signed distribution and publication separate from branch review.

## 0.7 profile check

Include the [fresh profile notice](Release-0.7.md) before the download links in the release notes. Check the stamped Preview or Release channel in both the project and exported build. On isolated profiles, save a new circuit, exit, relaunch in the same channel and confirm the circuit is present. Start the other channel separately and confirm a fresh driver and default library. Leave earlier profiles untouched. Record actual Windows and Mac results separately in #294.

## 0.7 opening capture

On Windows, run `$env:TRACKLAB_CAPTURE_DIR='Builds/Intro-review'` and `.\tools\capture-intro.ps1 intro` from the repository root in PowerShell. Use Python 3 and FFmpeg 7 with libx264 on PATH, or set `$env:FFMPEG` to the executable. On macOS, run `TRACKLAB_CAPTURE_DIR=Builds/Intro-review bash tools/capture-intro.sh intro`.

The film runs for **1,050 frames at 30 fps (35.00 s)**. The 2.40 s studio logo leads into 31.50 s of music and a further 1.10 s on the menu. Start the shot clock after the studio logo. Add 2.40 s to the times below when reviewing the MP4.

| Score time | What to check |
| ---: | --- |
| 0.00–8.21 | Edit the bend at Briarfall Park, follow the M2 livery changes, helmet and brake detail, then the banking and underpass at Monza. |
| 8.21 and 9.87 | Both Fun Cup cars appear at Brands Hatch and Donington Park. |
| 11.38 and 12.90 | Watch the Monster Truck lean into the turn at Porto Mare. The Stadium Truck clears the bar, extends its suspension and compresses on landing around 14.72 s. |
| 15.38 and 16.92 | Follow the ghost at Kyalami and the Formula pit service at Briarfall. |
| 18.92–23.12 | Watch the sunlight turn to rain. The camera follows the Formula pair through the green lights, then cuts to the wet GT. |
| 25.52–28.39 | Check the cockpit, slide, impact at 27.42 s, debris and double yellow. |
| 28.39 and 30.50 | Check the recovery lift behind the title and the music crossfade as the menu appears. |

Review the picture, transitions and stereo mix before replacing `docs/media/TrackLab-Intro.mp4`. Check [live playback](#real-time-intro-check) separately because fixed-frame capture cannot measure stutters.

## 0.5 candidate review

Download `TrackLab-<commit SHA>-<run attempt>` from the exact `release/0.5` run under review. Extract it into an empty folder. Keep the two original ZIPs together with their versioned checksum file. The [candidate notes](Release-0.5.md) and standalone film have a separate `REVIEW-SHA256SUMS.txt`. From that folder run `shasum -a 256 -c REVIEW-SHA256SUMS.txt` on macOS or compare both files with `Get-FileHash Release-0.5.md,TrackLab-Intro.mp4` on Windows.

From the matching checkout run `python tools/check_archives.py <folder>` on Windows or `python3 tools/check_archives.py <folder>` on macOS. This verifies the pair and launches the native package in an isolated profile. Record the run, commit, build ID and hardware results separately.

Development builds use the `Preview-0.5` profile. The `Release 0.5` candidate uses the stable profile. Follow the [backup instructions](Release-0.5.md#back-up-before-first-launch) before starting it. During review, the README links to the published 0.4 downloads. For publication, replace the review notice and the four download links with the exact staged version, update the release notes and run `node tools/release-media.mjs check` again. Promote the ZIP pair, checksums and film from the [successful checks run](#check-the-exact-release-candidates) for that exact commit. The workflow stages 0.5 for review only.

## Desktop interaction review for every release

Use the [desktop interaction checklist](Desktop-UX.md) in each release test issue. Preserve all menu details and game systems, record input coverage and name the screens that changed. Keep real Windows and Mac hardware results separate from simulated menu checks. TrackLab targets desktop computers only.

## 0.3 publication

Build 47 ships on Windows x64 only. Keep the two-platform verification bundle intact for QA. Publish only the verified Windows ZIP, its single line from the checksum file and the three game videos. The Windows ZIP was tested in [run 59](https://github.com/KodeFoxx-Projects/Kf.Tracklab/actions/runs/50077901840) and locally, including a live wet GT recovery. The release commit changes documentation and README validation only. Keep the Mac build and remaining checks for 0.4.

## 0.4 publication

Build 58 (`0.4-20261222.021519`) ships as a Windows x64 ZIP and a universal Mac ZIP. Check the [release notes](Release-0.4.md), run `python3 -B tools/radio/check_lessons.py` and verify the downloads and media with `node tools/release-media.mjs check`. Promote the two ZIPs and checksum file from the same successful checks run, plus the identical TrackLab-Intro.mp4 extracted from either ZIP, after synchronising `main` to `release/0.4`. Start `release/0.5` from the published commit. Keep hardware results in [#189](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189) and the optional Mac gamepad check in [#135](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/135).

Use the [CircuitDesigner lessons](CircuitDesigner.md) when changing racing lines, simulation timing or circuit geometry. The [spellbook notes](Spellbook.md) suggest ways to test an idea or turn playtest feedback into a reproducible case. The [Windows controller test](Controller-test.md) covers physical input.

### Windows listening check

Run `./tools/preview.ps1 --headless --audio-driver Dummy '--' --smoke --engine-probe` from PowerShell. Listen to the eight `Builds/Engine-*.wav` files at the same volume on headphones and speakers. Compare cruise and full throttle at matched RPM, then the shift and lift. Check the Monster 1→2 and Stadium 2→3 upshifts. The Clio Cup and M2 CS share recordings with Formula and GT, so check that pitch and shifts make each car recognisable. Repeat with `--radio-stint-probe` in place of `--engine-probe` for the full mix and subtitles in `.tools/radio-stint`. During a live drive, take over mid-reply. The driver should stop immediately and the engineer should remain audible over the engine.

## Updating the gallery

For stable 0.7, review the five looping GIFs in `docs/media` (`07-hero`, `07-cup`, `07-stunts`, `07-service`, `07-rain`) and the two stills `07-editor.jpg` and `07-driving.jpg`. Link them in the README. Replace the preview and earlier download links with one link each to `TrackLab-<buildId>-Windows.zip`, `TrackLab-<buildId>-macOS.zip`, `TrackLab-<buildId>-SHA256SUMS.txt` and `TrackLab-Intro.mp4` under `releases/download/v0.7/`. Run `node tools/release-media.mjs check` before pushing.

For 0.5, run the three probes below from the repository root with the window visible. Each uses an isolated profile. The editor saves `First-Shape.png`, `Lesson-Compare.png` and `Replay-PitWheel.png` in `Builds`. Review the captures before refreshing the README.

**Windows PowerShell**

```powershell
foreach ($probe in 'first-drive', 'practice-lesson', 'director-replay') {
    .\tools\preview.ps1 --windowed --resolution 1280x800 --audio-driver Dummy '--' --smoke "--$probe-probe"
    if ($LASTEXITCODE) { throw "Capture failed for $probe" }
}
```

**macOS Terminal**

```bash
(
    set -e
    for probe in first-drive practice-lesson director-replay; do
        bash tools/preview.sh --windowed --resolution 1280x800 --audio-driver Dummy -- --smoke "--$probe-probe"
    done
)
```

After all three pass, run `node tools/release-media.mjs refresh` in a fresh shell with `TRACKLAB_CAPTURE_DIR` unset or pointing to `Builds`. This copies the three screenshots. Choose the banner GIF, its still and the Kyalami chase view separately. Run `node tools/release-media.mjs check` and inspect the README on the release branch.

<details>
<summary>Earlier releases · gallery commands and timing references for their original checkouts</summary>

```bash
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --headless -- --smoke --intro-controls-probe
bash tools/preview.sh --headless -- --smoke --logbook-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --development-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --weather-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --circuit-probe --marshal-reel
swift -module-cache-path .tools/swift-cache tools/readme-reels.swift --marshals
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --design-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --gallery --brake-view
bash tools/capture-intro.sh intro
bash tools/capture-intro.sh broadcast
swift -module-cache-path .tools/swift-cache tools/verify-broadcast.swift --strict
bash tools/capture-intro.sh incident
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --workshop
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --garage-reel
swift -module-cache-path .tools/swift-cache tools/readme-reels.swift
node tools/release-media.mjs refresh
node tools/release-media.mjs check
```

To rebuild the 0.3 README banner, run `python3 tools/hero03.py Builds` with Pillow and FFmpeg installed. Pass the directory containing the 30 fps Intro and Broadcast MP4s. Set `FFMPEG` if the executable is outside your path. Check the first frame and all four camera captions before running `node tools/release-media.mjs check` again.

Leave the capture window visible. The encoder checks for repeated frames before it replaces a recording. The gallery uses a throwaway profile and refreshes the nine-car lineup. The recordings produce three loops. The Swift script combines the movies with the two 60-frame editor captures to produce the GT broadcast, workshop, garage and tow loops. Check the KodeFoxx logo, its 2.4-second music cue and the About panel. Count all shot times from the first blueprint frame. Check the second corner selection at 8.95 s, the wheel cut at 11.195 s and the two downshifts. Compare the narrow red band in the Intro-Brakes close-up with the Braking-zone frame from an AI lap. Ordinary braking should leave the disc dark. Listen for the pass at 13.86 s, watch the cars clear the green lights at 14.62 s and check the wet kerb splash at 15.92 s and contact at 19.02 s, then check the title at 19.99 s and the menu at 22.10 s. The full film includes the ident and menu tail and runs for 798 frames at 30 fps. Review the sun over the grandstand in `Intro-Pass`, the GT in `TV-Headlights` and the beacons in `Recovery-lights` and `Tow-pits`. Check the contrast readings at 8 m and 24 m. The selected subject should retain detail at each distance and the other should soften. Confirm the lens probe reads dark when blocked or facing away and lights again when restored. Check for dropped frames, readable timing, panel loss on impact and audible engine sound without music on track. Check the two voice selectors, F6 mix controls, impact replay, crane clearance and pit return. Compare the three decimal digits in `Builds/TrackLab-Radio.wav` against the gallery’s 1:18.568 test cue. Use the isolated 960 × 600 gallery before generating the final screenshots at 1280 × 800. Keep each GIF below 6 MiB. Check the README in the release branch before review.

### Ghost capture

The ghost still and loop come from a separate session. Stage a clean reference on the same layout, class and weather, enable **G** and choose a chase view where the two cars separate. Save the still as `Builds/Ghost.png` before refreshing the gallery and the animation as `docs/media/ghost.gif`. Check the HUD delta against the caption and look for a solid rectangle beneath the ghost. The 0.2 example compares two AI push laps at Zolder in an isolated profile. Normal player ghosts require a clean manual best.

</details>

## Graphics and pit wall checks

Use a native desktop window and keep the game visible for this check.

```bash
bash tools/preview.sh --windowed --resolution 1280x800 --audio-driver Dummy -- --smoke --display-probe
```

This changes display mode in a temporary profile, benchmarks the current scene, records a screenshot, checks the saved preference on return to a window and confirms the exit prompt. A run must complete all three views without resizing. Inspect the benchmark, the copy prompt and pit wall controls in the gallery. For a live run compare the AI confidence and planned pace at sector gates, listen to each of the four commands and confirm that the crash demonstration reaches the garage.

## Render each track and car class

Run the grid on Windows in a temporary profile with `./tools/preview.ps1 --resolution 960x600 --audio-driver Dummy '--' --smoke --grid-probe`. The default grid runs all eight classes on eight circuits and rotates through three graphics presets. Expect 64 stints and 64 captures in `Builds/Grid-*.png`. The grid covers 21 distinct models, including eight of the ten Monster Trucks. It calls for qualifying on the out lap, checks the first timed lap and tests TV framing. Inspect the 16 recoveries at Porto Mare and Circuit Zolder for replay angles, truck variety, wheel clearance and final placement in the pit bay. Check the log for resource warnings as well as lap results.

For all 23 models, append either `--quality=2` or `--low-power` to the grid command. Keep the rendered window focused and at a fixed size. Each run adds two Monster Truck stints. Look for `GRID_MODELS models=23` and 66 stints in the log.

Use `./tools/check-windows-grid.ps1 -Game .\TrackLab\TrackLab.exe` on an extracted Windows package. The checker allows 13 minutes per run and requires one capture per ordered stint. For a saved log, run `./tools/check-windows-grid.ps1 -Log .\Builds\grid.log`. It accepts the 64- and 66-stint grids and identifies older 24-, 40-, 56- and 58-stint grids by their class counts. Headless checks skip screenshots, so use a windowed run.

Run `./tools/preview.ps1 --headless --audio-driver Dummy '--' --smoke --session-probe` to test 32 forced crashes across eight classes, AI and manual control, and two circuit configurations. Look for the ghost reload check and the final crash count.

## Auto tune

On the start screen, open **Settings → Graphics → Auto tune**. Keep the game visible at its intended resolution. The benchmark drives a heavy-rain chase and checks average FPS and P95 frame time against 60 FPS on Windows and 30 FPS on Mac. It starts with your settings, then tries up to two lighter profiles when needed. A shared 52-second budget covers loading, warm-up and all three samples, leaving time to restore the previous settings. Esc and controller B cancel the test. Verify that only **Use recommended** changes saved settings, and **Restore my settings** undoes that change.

For an automated check, run `./tools/preview.ps1 --windowed --resolution 1280x800 --audio-driver Dummy '--' --smoke --auto-benchmark-probe`. Keep the window in front. A background smoke run validates the controls only. Use `--tv-test --chase --car=3` or `--tv-test --chase --car=4` after the engine separator for separate Clio Cup or M2 CS driving measurements.

## Hands-on checks

Use the [first-drive sheet](First-drive-test.md) with someone who has never used the Hotlap controls. Keep the facilitator section closed during the first attempt. The [Windows controller checks](Controller-test.md) with two physical pads are scheduled for 0.3. Keep simulated results separate from these observations.

## Real-time intro check

Keep the exported Mac game visible. The live probe maximizes the window and enters full screen during the film. The checker verifies the 17 shots and menu reveal and fails if either log reports an opening frame of 150 ms or longer.

```bash
folder=$(mktemp -d) &&
TMPDIR="$folder/" Builds/TrackLab.app/Contents/MacOS/Kf.TrackLab --windowed --resolution 1280x800 \
  --log-file "$folder/probe.log" -- --smoke --intro-probe &&
node tools/check-opening.mjs "$folder"/TrackLab-test-*/runs/*.jsonl "$folder/probe.log"
```

Add `--hold-size` after `--intro-probe` for a fixed-window comparison. Isolated tests keep the requested size. To test packaged startup, omit the engine window flags and use `-- --smoke --intro-probe --hold-size --package-display`. Check for `fullscreen=True`. The second file is optional for an existing `--record-intro` run, but JSONL sampling can pause during focus changes.

For the first recovery comparison, start at 1920 × 1080 with `-- --smoke --intro-probe --hold-size --tow --seconds=62 --track=5 --car=0 --quality=2 --filter=1`. This continues from the opening into Zolder in a Formula car with Native 80s TV. It skips the separate benchmark truck warm-up. The longer window includes the AI approach, impact replay, dispatch and tow. Check for `First recovery returned to garage=True` and inspect every `TV_SAMPLE` peak, including dispatch and unloading.

## Archives

The versioned files in `Builds/` have names like `TrackLab-0.1-20261215.223221-macOS.zip` and `TrackLab-0.1-20261215.223221-Windows.zip`. For checksums run the following command after export.

```bash
id=$(node tools/version.mjs check)
(cd Builds && shasum -a 256 "TrackLab-$id-macOS.zip" "TrackLab-$id-Windows.zip" > "TrackLab-$id-SHA256SUMS.txt")
```

Retain the licences and build manifests inside the archives. Do not describe the build as notarized or publisher-signed.

### Check the exact release candidates

Use the [C# checks](../.github/workflows/checks.yml) run from a push or manual dispatch on `release/0.7`. Windows and macOS runners export the Windows x64 and universal Mac ZIPs separately. One job combines them with their checksums into `TrackLab-<commit SHA>-<run attempt>`. This artifact expires after 14 days. A run on `main` skips packaging.

Check that the latest attempt passed all three staged ZIP smoke tests on Windows, Intel Mac and Apple Silicon, plus the circuit exchange from Mac to Windows and back. The smoke tests check manifests, checksums, packs and runtimes, then launch the native build in an isolated profile. They save and reopen a circuit, check packaged radio voices, read back SQLite telemetry samples and check for a clean shutdown.

To test a local pair, generate the checksum file above. Run `python3 tools/check_archives.py Builds` on macOS and `python tools/check_archives.py Builds` on Windows. The source checkout must match the candidate stamp. Append `--inspect-only` for structural checks without launching. Run `python3 -B tools/check_archives_test.py` to exercise bad manifests, altered bytes, missing packs and incomplete runtimes with small fixtures.

### Publish stable 0.7

Confirm that `main` and `release/0.7` both point to the tested commit. In GitHub Actions, open [Publish TrackLab release](../.github/workflows/publish.yml), choose **Run workflow** on `release/0.7` and supply these inputs.

| Input | Value |
| --- | --- |
| `run_id` | Numeric ID from the successful release branch run’s URL |
| `tag` | `v0.7` |
| `title` | TrackLab 0.7 |
| `notes_path` | `docs/Release-0.7.md` |
| `prerelease` | Leave unchecked |

The workflow checks both branch tips, the `Release 0.7` manifests, the ZIP checksums, the build ID in the notes and the identical intro film in both ZIPs. It downloads the four draft assets and compares them byte for byte before publishing the latest release. Verify the public downloads and tag against the tested commit, then record the promotion with `python3 -B tools/qa_sync.py promote --status released`.

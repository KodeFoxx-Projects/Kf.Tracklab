# Preparing a TrackLab release

Use one branch per release series, such as `release/0.1`. Build IDs use Brussels time in the form `0.X-YYYYMMDD.HHMMSS`. Rebuilding from a stamped checkout keeps the ID. Both platform archives contain a matching manifest.

1. Create the release branch from the reviewed development commit. Keep previous release branches intact. Update the series in [version.mjs](../tools/version.mjs) when the release number changes.
2. Run `node tools/version.mjs stamp` once for a new build. Commit the generated [BuildInfo.cs](../Editor/BuildInfo.cs), [project.godot](../project.godot) and [export presets](../export_presets.cfg) together. Verify with `node tools/version.mjs check`. Record the ID and user-facing changes in [the changelog](../CHANGELOG.md).
3. Run the [test suites and isolated game checks](../README.md#check-a-change). Inspect the file printed after `TRACKLAB_RUN_LOG=` with `node tools/review-run.mjs <file>`. Confirm that normal smoke tests report a clean exit with no warnings or errors. Keep diagnostic probes separate from regular playtests. Verify the intro credit, pit launch, manual takeover, AI handover, sector timer and reloading the saved circuit.
4. Review the [intro shot list](../Editor/OpeningShots.cs). If the editor, car models, paint, HUD or cameras changed, refresh the corresponding README media. On a Mac, run the commands below from the repository root.
5. Export on macOS with `bash tools/export.sh`. Extract each versioned ZIP into an empty directory, launch on the corresponding platform and compare the build ID with the manifest. Record any missing platform coverage as an open issue.
6. Review the staged files, excluding the SDK, local profiles, logs and export directory. Push the release branch and link checks to the relevant issues. For the initial 0.1 release, fast-forward `main` to the same tested commit and verify both branch heads. For later changes, open a pull request for review. Keep signed distribution and publication separate from branch review.

## Updating the gallery

```bash
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --headless -- --smoke --intro-controls-probe
bash tools/preview.sh --headless -- --smoke --logbook-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --development-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --weather-probe
bash tools/preview.sh --resolution 1280x800 --audio-driver Dummy -- --smoke --circuit-probe --marshal-reel
swift -module-cache-path .tools/swift-cache tools/readme-reels.swift --marshals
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

Leave the capture window visible. The encoder checks for repeated frames before it replaces a recording. The gallery uses a throwaway profile and refreshes the nine-car lineup. The recordings produce three loops. The Swift script combines the movies with the two 60-frame editor captures to produce the cover, workshop, garage and tow loops. Check the KodeFoxx logo, its 2.4-second music cue and the About panel. Count all shot times from the first blueprint frame. Check the camera cut at 9.195 s and the two downshifts. Compare the narrow red band in the Intro-Brakes close-up with the Braking-zone frame from an AI lap. Ordinary braking should leave the disc dark. Listen for the pass at 12.22 s and contact at 13.42 s, then check the title at 14.39 s and the menu at 16.50 s. Review the sun over the grandstand in `Intro-Pass`, the GT in `TV-Headlights` and the beacons in `Recovery-lights` and `Tow-pits`. Check the contrast readings at 8 m and 24 m. The selected subject should retain detail at each distance and the other should soften. Confirm the lens probe reads dark when blocked or facing away and lights again when restored. Check for dropped frames, readable timing, panel loss on impact and audible engine sound without music on track. Check the two voice selectors, F6 mix controls, impact replay, crane clearance and pit return. Compare the three decimal digits in `Builds/TrackLab-Radio.wav` against the gallery’s 1:18.568 test cue. Use the isolated 960 × 600 gallery before generating the final screenshots at 1280 × 800. Keep each GIF below 6 MiB. Check the README in the release branch before review.

## Graphics and pit wall checks

Use a native desktop window and keep the game visible for this check.

```bash
bash tools/preview.sh --windowed --resolution 1280x800 --audio-driver Dummy -- --smoke --display-probe
```

This changes display mode in a temporary profile, benchmarks the current scene, records a screenshot, checks the saved preference on return to a window and confirms the exit prompt. A run must complete all three views without resizing. Inspect the benchmark, the copy prompt and pit wall controls in the gallery. For a live run compare the AI confidence and planned pace at sector gates, listen to each of the four commands and confirm that the crash demonstration reaches the garage.

## Render each track and car class

Run `bash tools/preview.sh --resolution 960x600 --audio-driver Dummy -- --smoke --grid-probe`. This uses a temporary profile, rotating through all nine car models and the three graphics presets. It asks for qualifying on the out lap, checks each first timed lap, tests TV camera framing and saves 24 captures to `Builds/Grid-*.png`. The probe stages six recoveries across Porto Mare and Circuit Zolder. Compare the four replay angles, three truck designs and load clearances in the Lift screenshots. Check the final log for resource warnings as well as the reported lap results. The fixed-clock Spa recording runs for 32 seconds, including four seconds of chase and 28 seconds of TV.

## Real-time intro check

Play the complete film outside Movie Maker on the exported Mac build. The following commands create an isolated run log, check the timing of the 12 shots and check for stalls between music start and menu reveal. Keep the game in the foreground.

```bash
folder=$(mktemp -d)
TMPDIR="$folder/" Builds/TrackLab.app/Contents/MacOS/Kf.TrackLab --resolution 1440x900 --quit-after 2900 -- --record-intro
node tools/check-opening.mjs "$folder"/TrackLab-test-*/runs/*.jsonl
```

## Archives

The versioned files in `Builds/` have names like `TrackLab-0.1-20261215.223221-macOS.zip` and `TrackLab-0.1-20261215.223221-Windows.zip`. For checksums run the following command after export.

```bash
id=$(node tools/version.mjs check)
(cd Builds && shasum -a 256 "TrackLab-$id-macOS.zip" "TrackLab-$id-Windows.zip" > "TrackLab-$id-SHA256SUMS.txt")
```

Retain the licences and build manifests inside the archives. Do not describe the build as notarized or publisher-signed.

### Check the exact release candidates

The **C# checks** workflow runs on a release branch push or manual dispatch. The staging job exports both platforms once on a Mac. Three clean runners receive the same artifact by ID. They check both manifests, checksums, packs and runtimes before launching the native build from a new path containing spaces and an accented character. The isolated test saves and reopens a circuit, renders all four radio voices, reads back SQLite telemetry samples and checks for a clean shutdown. Separate jobs return an exported Mac circuit through a Windows import and re-export to another Mac.

Only promote the two versioned ZIPs and checksum file from that successful workflow run. The review artifact expires after 14 days. A failed check blocks promotion. The workflow has read-only repository access and does not publish releases.

To test a local pair, generate the checksum file above. Run `python3 tools/check_archives.py Builds` on macOS and `python tools/check_archives.py Builds` on Windows. The source checkout must match the candidate stamp. Append `--inspect-only` for structural checks without launching. Run `python3 -B tools/check_archives_test.py` to exercise bad manifests, altered bytes, missing packs and incomplete runtimes with small fixtures.

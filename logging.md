# TrackLab playtest logging

## During a test

Press **F9** in the start screen, designer or Hotlap. Choose **Pin live log** to keep the four newest entries in view while driving. Open the panel again to read the latest 500 events. Use the arrow buttons for previous launches, the wheel or paging buttons for older entries, and **Latest** to return to the newest entry. Click a row for detail. **Show file** opens the selected file's location. The JSONL file contains the full text if an entry exceeds the panel preview.

Press **F8** when something feels wrong. **Shift + F8** reveals the current launch in Finder or Explorer. Where the operating system reserves function keys, hold **Fn** as well.

## Rules for changes

1. Keep all diagnostics local. Never commit a profile, log, private path or a player's saved learning data. Share a small redacted excerpt only when authorised. Avoid personal details, free-form inputs, raw keys, microphone audio and video.
2. Use [RunLog](Storage/RunLog.cs) for one JSON object per line. Keep the UTC timestamp, monotonic elapsed milliseconds, lowercase event kind and message. Use kebab-case for multiword kinds. Keep machine-readable numbers in invariant culture. The writer strips line breaks and masks the user's home path. Messages are limited to 1,024 characters.
3. Record transitions and bounded samples. Do no string formatting or disk work on every simulation step. Poll the log revision before refreshing the UI. Let recording failures degrade to the in-memory feed. Preserve the final space for errors and exit.
4. Keep 20 launches, at most 4 MiB each, in the Godot user data folder under `Kf.TrackLab/runs/`. Leave unrelated files and active writers alone. Read older files off the render thread. A missing exit can mean a live process, forced quit or failure. Inspect context before drawing conclusions.
5. On each change, run the storage and racing tests, the review script tests and the isolated Godot smoke test. Use a throwaway profile for diagnostics. Confirm the relevant event appears in the live panel, JSONL and command-line report. Verify older logs remain readable.

## Events to check

| Kind | Purpose |
| --- | --- |
| startup, exit, error, warning | Build ID, platform, hardware, shutdown and problems |
| design, session, camera, driver | Layout, car and livery, run plan, view, AI or manual handover |
| sample, stall, marker | Ten-second frame samples, stalls of at least 150 ms, marked context |
| driver-error | One event per AI correction above the 0.15 m threshold, with a signed offset |
| sector, lap, pit | Gate times, split validity, learning and service |
| flag, flag-test, lights, radio | Real race signals, previews, launch lights and team messages |
| impact, board | Normal impact speed in m/s, damage, parts lost or the distance label struck |
| tyres, heat | Four-patch contact fractions, scrub, requested mix gains, mute and temperature transitions |

Driving context includes lateral and longitudinal G and the peak combined driving load since the last reset. Right and forward are positive. The instantaneous barrier correction is excluded. Audio gains describe the game's requests to the mixer. The tyre probe measures the isolated tyre bus after its limiter. Neither measures speaker output.

## Verification

Run the following from the checkout on macOS. The [build guide](README.md#run-from-source) includes Windows commands. Substitute the isolated path printed after `TRACKLAB_RUN_LOG=` to inspect a test. Running the reviewer without a filename reads the most recent normal launch.

```sh
node --test tools/review-run.test.mjs
node tools/review-run.mjs --last 3
bash tools/preview.sh --headless -- --smoke
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --headless --verbose -- --smoke --close-probe
```

The close probe sends the normal window-close notification during a moving stint. Check the engine output for unreleased playback and the log for a clean exit. Use `--log-probe` separately to verify a deliberate warning and managed exception. Exclude these synthetic events from player findings.

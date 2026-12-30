# TrackLab playtest logging

## macOS startup and shutdown

Use `bash tools/preview.sh` for desktop launches. For direct windowed tests run `source tools/env.sh && require_godot_display` in the same shell first. An isolated command can have an Aqua manager but no access to the desktop. Use the headless MCP for supported checks, or an approved graphical session for a real window. Never loop a launch that failed before the engine banner.

1. Match the launch time, binary and PID with the macOS crash report in Console, the engine log and the isolated session. A missing log alone does not identify a cause.
2. A main-thread abort at `_RegisterApplication` during `NSApplication` initialization happened before game startup in #276. Check desktop access first. A managed exception after the banner or a .NET finalizer fault on shutdown is a different failure. Capture the first failing stage and stack before changing code.
3. Check both output streams and the exit code after the last success marker. For a suspected teardown fault use `python3 tools/check_teardown.py "$GODOT" --project "$PWD"` after a Debug build and import. Record the workload, clean exits and any new report count. Keep identifiers, profiles and raw reports local.

## 0.7 profile isolation

TrackLab 0.7 starts fresh. It leaves older profiles untouched and imports nothing automatically. Development and Beta builds share `TrackLab-0.7/Preview`. Published builds use `TrackLab-0.7/Release`. Look under `%APPDATA%` on Windows or `~/Library/Application Support` on macOS. Saves persist across builds in the same channel.

The version stamp sets Godot's `user://` directory before the first log and cache access. Look there for `logs/godot.log`, `runs`, and the optional preview-only `PrivateTracks` folder. With no arguments, `node tools/review-run.mjs` reads only the checkout's stamped channel. Pass a specific file or folder to review a different run. Keep both sets of logs local.

## Scene lab

During a session use **Ctrl + F3** or **Pause → Scene lab**. Compare a frozen view first. Choose **Drive live** for an untimed experiment. This ends the timed stint and keeps the car, tyres and water in place. Close the panel to continue practice. Start a new timed session for records and AI lessons.

Use **Pin road** to hold a section of asphalt while the car moves. The pinned readings compare left, centre and right using the mounted tyre and its current condition. The tyre contact readout always follows the car. Blue represents water. Gold identifies where tyres have displaced water relative to the same road without traffic.

In 0.7, **Drive live** shows four tyre rows. **Load** is the vertical force in newtons. **Available** compares grip with a fresh, warm default tyre on dry asphalt at the same load. A softer compound can exceed 1×. **Used** estimates how much of the available grip the wheel is using. It reaches 100% at the limit and fades at very low speed. A tyre can have 98% of its life left and still use 100% of its grip while braking.

In an F8 sample, `FL=5840/0.880/0.840` means 5,840 N on the front left, 0.88× reference grip and 84% used. An unloaded or missing wheel shows its state instead. Pinning the road leaves these four readings attached to the car.

Press **F8** twice at different moments. **F9** opens this session’s **Marks** and closes the live panel. Compare the entries beginning with `Scene lab ·`. The detailed local rows include the simulation time, lap, camera, tyre temperatures, weather, lighting selections, renderer, grip and water. A queued sample can still be lost to a later disk failure. **Shift + F8** reveals the local report. Keep raw reports private.

For a repeatable comparison, run the player with `-- --smoke --scene-lab-probe`. The isolated run drives Kyalami, pins the road, varies time and rain, checks lighting and hands control to the player and back. Look for `Scene lab passed` and the `Scene-Live-` captures on a graphical run. The fixed simulation steps exercise controls and water evolution. Use a separate real-time run for performance.

## Readable session logs in 0.4

Each normal launch writes a dated UTF-8 text report alongside the detailed JSONL recording. Open **F9 → Show file** on the live log or press **Shift + F8**. The report includes session, timing, coaching, radio and performance events. It ends with totals on a clean shutdown.

The editor writes readable reports to `Builds/Logs/TrackLab-0.7/Preview`. Windows exports use `Logs/TrackLab-0.7/Preview` next to the executable if writable. For a stable build substitute `Release` for `Preview`. Other platforms and protected installations use `Logs/Sessions` under the TrackLab profile. Sort by filename to see the newest launch. Each folder retains the latest 20 reports and skips files in use. Automated tests and recordings keep their isolated profiles. Reports are local and may contain your track names.

## During a test

Press **F9** in the start screen, designer or Hotlap. Use the **Editor** tab to isolate `design` actions from driving telemetry. Choose **Pin live log** to keep the four newest entries in view while driving. Open the panel again to read the latest 500 events. Use the arrow buttons for previous launches, the wheel or paging buttons for older entries, and **Latest** to return to the newest entry. Click a row for detail. **Show file** opens the selected file's location. The JSONL file contains the full text if an entry exceeds the panel preview.

Press **F8** when something feels wrong. **Shift + F8** reveals the current launch in Finder or Explorer. Where the operating system reserves function keys, hold **Fn** as well.

Near the 4 MiB limit, a warning in the detailed and readable files marks where routine recording stopped. The log sets aside 64 KiB for later F8 marks and another 64 KiB for errors and shutdown. If an F8 mark cannot be saved, the game tells you it is in live history only. Restart the game to begin a full recording again.

In 0.5 the live feed updates immediately. A background writer records library timings, tyre contacts, radio calls, pauses, resumes, staged crashes, opening cues, frame statistics and benchmark samples in order. Up to 64 samples can wait behind one write. The writer drains pending samples before recording other events, generating a run report or closing a session. Revealing the file with Shift + F8 does not wait for pending writes. A full queue makes the next write wait. A forced stop can lose pending samples. Check for the final `exit` event before treating a run as complete.

## Reviewing a run

In 0.3, **F9 → Run report** previews totals for the selected launch, including controller takeovers, sector crossings, track limits, F8 marks and private AI trials. Counts describe logged events and cannot certify controller feel, audio or lap validity. **Recent events only** means a full launch history was unavailable. **Copy report** copies the preview locally. Add your observations once to [#116](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/116). Nothing is uploaded automatically.

On the start screen, **Run history** shows speed, pedals, front and rear temperatures, G loads, split times, path and engineering notes. Hover over the graph to identify the matching position. The local `telemetry.sqlite3` database holds up to 60 runs. The recording switch applies to the next run. Do not copy the database, sidecar files or the full log into an issue.

### Checking telemetry under load in 0.5

A successful exit can still have an incomplete run history. Search the isolated run log for telemetry warnings, even after a probe prints its success marker. Check the last lap and the next session in **Run history**. If the writer falls behind, gaps in samples or engineer notes can occur while lap records continue to save. A shutdown timeout means the final writes are unconfirmed.

For [#230](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/230), compare separate and concurrent launches of `--smoke --session-probe` and `--smoke --gamepad-probe`. Use a fresh temporary profile per process. After each exit, check database integrity and foreign keys locally. The session probe should preserve 43 run headers and 64 lap rows. The gamepad probe should preserve seven headers and two lap rows. Compare saved briefings in order with the same session's briefing events. Report the build, warning type, elapsed time and aggregate counts only.

### Reviewing damage and recovery in 0.4

1. Press **F8** near contact. In **F9 → Show file**, open the matching `.txt` report. Search for `Wall impact` near the marker and match the lap and sector. The report lists loose parts, wheels and hubs. A scrape can dent an attached panel without requiring a pit stop.
2. Read the nearby `Damage ·` briefing for the affected end or wheel, severity out of four, pit or tow decision, aerodynamic loss and cooling damage. FL, FR, RL and RR mean front left, front right, rear left and rear right from the driver’s seat. Compare these with the HUD and the following `flag` and `radio` entries. A sector caution may come between a driver request and the engineer’s answer.
3. Search `Coolant` for the engine warning and any subsequent cooling or shutdown. Hot tyres have separate `heat` messages. Look for `Pit repair` and service completion on a driveable car, or `Garage repair` after recovery. Confirm the next run starts with intact panels and no active warning.
4. The matching local `.jsonl` adds `normalMps` for velocity into the barrier, `crush` for accumulated deformation, `fragments`, `hubs` and `downforceLoss` as a fraction of the class’s simulated aerodynamic load. Use **F9 → Run report** for a privacy-reviewed summary. Keep raw logs local.

The F9 desk lets you preview a redacted report around an F8 marker. Review the text and copy it only on request. The game makes no automatic network submission.

- Check `sample`, `stall`, `display` and `tv-benchmark` together. Compare the same camera, output size and 3D scale. Unsupported GPU measurements are labelled unavailable.
- Use `telemetry`, `personal-best`, `preparation` and `briefing` to trace a stint. Match condition, class and layout before comparing laps.
- Match `board`, `flag` and `radio` to check caution timing, sector and clearance. For a recovery, read the final racing lap before the garage reset.

### Optional command-line review

Run `node tools/review-run.mjs "<path-to-run.jsonl>"` for a local summary of editor activity and the last three stints in a launch. Pass `--json` for a redacted machine-readable summary safe to share across machines. Pass the JSONL file from the relevant profile. The plain text report beside a build can be opened directly.

- **Hard Push** shows the matched private comparison, recent turns and fit decisions, then any logged live checks. In a row such as `Live AI 28.400 s · Private 28.311 s`, 28.400 s is the live lap. The private result is a simulation. Only lap events count towards the lap total.
- **Corner lessons** distinguishes a saved line awaiting a test from an adoption or a decision to keep the current line. Check **Line rollbacks** for later reversals. The reviewer keeps separate short lists so repeated turn changes or weather calls cannot displace a rollback.
- **Lowest sampled FPS** is the lowest ten-second average (`fps`) across the launch, including menus. Each stint also has its own summary when samples are available. In a raw `sample`, `minFps` and `maxFps` come from the longest and shortest individual frame intervals. The reviewer reports the worst window for each percentile. The histogram groups intervals of 500 ms or more together, while `maxFrameMs` keeps the full duration. Older logs may only contain FPS and a maximum frame time.
- **Frame timing** in the local report separates elapsed time in the game update (`processMs`) and HUD drawing (`uiMs`) from time outside those callbacks (`betweenMs`). That remainder can include input, engine work, presentation and waiting. It cannot establish GPU cost. Surface, trace, ghost and record queue measurements are already included in the update.
- **Hotlap startup** records one `pit-load` summary. `requestToLaunchMs` runs from the request until the session launch starts. It includes the loading cover, time between frames and any staged voice reads. `stagedVoices`, `stagedVoiceMs` and `slowestVoiceMs` count only newly loaded speakers. The separate `launchMs` includes the session's `voicesMs` cache check. Do not add these nested times twice. The `Control` frame marker follows the flyover or skip and can coincide with `Session` on direct starts.

## Rules for changes

1. Keep all diagnostics local. Never commit a profile, log, private path or a player's saved learning data. Share a small redacted excerpt only when authorised. Avoid personal details, free-form inputs, raw keys, microphone audio and video.
2. Use [RunLog](Storage/RunLog.cs) for one JSON object per line. Keep the UTC timestamp, monotonic elapsed milliseconds, lowercase event kind and message. Use kebab-case for multiword kinds. Keep machine-readable numbers in invariant culture. The writer strips line breaks and masks the user's home path. Messages are limited to 1,024 characters.
3. Record transitions and bounded samples. Do no string formatting or disk work on every simulation step. Poll the log revision before refreshing the UI. Let recording failures degrade to the in-memory feed. Preserve the final space for errors and exit.
4. Keep 20 launches, at most 4 MiB each, in `user://runs/`. Leave unrelated files and active writers alone. Read older files off the render thread. A missing exit can mean a live process, forced quit or failure. Inspect context before drawing conclusions.
5. On each change, run the storage and racing tests, the review script tests and the isolated Godot smoke test. Use a throwaway profile for diagnostics. Confirm the relevant event appears in the live panel, JSONL and command-line report. Verify older logs remain readable.

## Events to check

| Kind | Purpose |
| --- | --- |
| startup, exit, error, warning | Build ID, platform, hardware, shutdown and problems |
| design, session, camera, driver | Layout, editor mutations/rejections/undo/mode/view/dialog transitions, car and livery, run plan, view, AI or manual handover |
| controller | Selection, mapping, disconnect, connection and neutral release. Startup reports whether the settings file loaded. Save and selection report write success. Custom flags indicate a difference from defaults, without storing device identities, button codes or axis values. A reconnect means a pad matched the selection after a disconnect. Verify travel, exact bindings and two-pad isolation on the physical devices. |
| tv-cut | Each director transition gets a new ID, even between shots of the same type. The event records the station index (−1 for moving or unplanned views), cut reason, previous hold in viewer seconds and outgoing and incoming shots. |
| handover, speed | A pending screen takeover leaves the AI in control. Only a driver event records a completed handover. Incident speed changes include the previous multiplier. These events cannot establish player intent or fault. |
| graphics-device, benchmark-device | Active adapter, rendering API, operating system, available driver version and local device status. Each benchmark result follows its own device snapshot. Select GPU on the result row to see that snapshot. Auto tune records recommended=0 when devices differ between passes. A successful device check cannot establish whether a newer driver exists. |
| postcards, library | Startup count and load time of bundled previews. Per opening, compare saved-project scan, first UI draw, next process callback and engine post-draw with card readiness and the generated count. Post-draw does not measure physical display latency. |
| library · custom cards | Compare viewport setup, slowest individual rebuild step (phase 1–8 follows the yields in CircuitWorld.RebuildPhases, 9 finishes culling), terrain and mesh staging intervals, final preview interval and texture readback. The waits include scheduling and other rendering. Zero means no measured work for that field. |
| fps-dip, fps-recovery, sample | A focused frame taking at least 50 ms starts an episode, at most once per three seconds. Recovery requires 30 consecutive frames of 18 ms or less on Windows or 15 of 35 ms or less on Mac. Losing focus resets the episode and sampling window. Ten-second summaries continue when Show FPS is off. |
| sample, stall, marker | Ten-second frame samples, stalls of at least 150 ms, marked context |
| frame-time | Startup, session entry, weather, resume, lap crossing, first ghost frames, slow `editor-rebuild` passes (`>= 16 ms`, reporting `totalMs`, `geometryMs`, `worldMs`, `detailsMs`, `points`) and slow `autosave` writes (`>= 25 ms`), with throttled slow follow-ups |
| briefing | Weather and pit notes, damage and repair decisions, corner lessons, private Hard Push comparisons, live checks and line reversals |
| display, benchmark | Window mode, resolution, quality profile, 3D scale, enabled effects, benchmark FPS, 95th percentile frame time and number of frames at or above 50 ms |
| tv-benchmark | Moving laps in TV view. Each interval reports FPS, p95 and p99 frame times, maximum, frames ≥50 ms, camera cuts, scale, trees and CPU time. GPU time is marked unavailable when the renderer supplies no measurement. |
| pace | AI order, current lap, average confidence and learned pace, tyre warming and car state |
| stunt | Explicit confirmation of a staged crash. The collision itself produces a separate impact event |
| driver-error | One event per AI correction above the 0.15 m threshold, with a signed offset |
| sector, lap, pit | Gate times, split validity, learning and service |
| flag, flag-test, lights, radio | Real race signals, previews, launch lights and team messages |
| impact, board | Normal speed in m/s, side, severity, lost panels, wheel index, bare rims, detached wheels and hubs, deformation, aero loss, tow decision or marker distance |
| coaching | Earlier braking as a line correction starts and a second event when the line settles |
| recovery | Replay camera, truck variant and pose counts, flatbed dispatch, garage arrival or skip |
| audio | Eight channel levels, soundtrack index and race music state when the desk closes |
| tyres, heat | Four-patch contact fractions, scrub, requested mix gains, mute, tyre heat and engine coolant warning transitions |

Wheel indices run from 0 to 3 in front-left, front-right, rear-left, rear-right order. A value of −1 means the hit caused no new wheel damage. Compare a radio event’s cue sequence to the sector or lap that triggered it. Messages are logged when queued, even if a more urgent call interrupts them. Replay data stays in memory. The log contains no video or saved replay file.

A replay uses `scene=Replay` while playing or paused. Its saved-clip browser uses `scene=ReplayLibrary`. Closing either view restores the prior scene label. A ten-second window carries the scene at the time the summary was written. While reviewing footage, the driving fields describe the held live session.

The Windows source check based on preview 88 used six runs of 100,000 synthetic 16 ms frames. It exercised the sampler, frame timing and local JSONL and text writers with the counter enabled and disabled. Each run wrote 159 summaries. Ordinary frames allocated no managed memory on the calling thread. Mean time including summary writes ranged from 0.077 to 0.131 µs per frame. The 95th percentile for summary frames ranged from 37 to 76.1 µs. This measures elapsed time in the logging code during an isolated headless run and excludes display rendering.

TV samples include the director shot name and its age in viewer seconds. Driving samples include TV pan, pitch ratio, distance gain, reverb level and brake noise. The direct feed has centred pan, unit pitch and gain, and zero wet signal. Driving context includes lateral and longitudinal G and the peak combined driving load since the last reset. Right and forward are positive. The instantaneous barrier correction is excluded. Audio gains describe the game's requests to the mixer. The tyre probe measures the isolated tyre bus after its limiter. Neither measures speaker output.

### Editor `design` events and privacy

Editor commits, rejections, cancellations, mode/view transitions and dialog opens/cancels write structured `design` records on the deferred `RunLog` FIFO (zero per-frame logging during hover or mouse movement; map reference tweaks coalesce on flush/persist). Rejections include `rejected` plus a `reason=` or `conflict=` token so `ReadableRunLog`, **F9 → Run report**, F8 editor marker previews and `node tools/review-run.mjs` can aggregate totals, top rejection reasons and immediate undo churn (undos within 5 s of an edit).

- **F9 → Editor** filters the live and archived session desk to `kind == "design"`.
- **F8 marker preview** on non-driving views (`Plan`, `Orbit`, `Lap`) scans the 20 s pre-marker window and reports total editor actions, rejections, undos and up to 4 allow-listed category tokens (e.g. `Road edit`, `Bridge built`, `Barrier rejected`, `Terrain edit`, `Undo`).
- **Privacy**: Map reference actions never log file paths or filenames; `Circuit saved` logs geometry counts only; shareable `MarkerReport` outputs and `review-run.mjs --json` emit only allow-listed categories and redacted tokens — never personal circuit names or local paths.

## Opening film

Real-time playback records the soundtrack start, each cut with its intended and actual timestamp, and the menu reveal. The opening gets a fresh frame sample when the music starts. During playback every frame of 150 ms or longer gets a stall entry. Preloading before the music can generate a separate startup entry.

Use `node tools/check-opening.mjs <path-to-run.jsonl>` after a full real-time launch with the intro left running. It checks 16 cuts and the menu reveal against the film clock. For a live player comparison, use `-- --smoke --intro-probe --hold-size` and append `--low-power` or `--quality=2`. Pass the run file and the matching engine log to the checker. The fixed-clock movie capture and skipped intros omit timing events. The [release checklist](docs/Release.md) includes an isolated playback command.

## Verification

### Moving TV benchmark

For a ten-minute Formula run at Zolder with a pit call and a staged tow, start in a window and leave its size unchanged. The command uses a disposable profile. Use the same resolution for every comparison. Quality 2 is Native, 1 is Balanced and 0 is Performance.

```sh
bash tools/preview.sh --windowed --resolution 1920x1080 --disable-vsync -- --tv-test --track=5 --car=0 --filter=1 --quality=2 --seconds=600 --box --tow
node tools/review-run.mjs "<path printed after TRACKLAB_RUN_LOG=>"
```

In 0.5 the JSONL file records each `tv-benchmark` interval during the pass. Console `TV_SAMPLE` rows print together after timing stops, including completed intervals on cancellation. Confirm `TV_DONE` and a recorded exit. The review counts consecutive ten-second averages below 40 FPS, even if no frame took 50 ms. The reported p95 and p99 are each the worst interval for that measure. A shorter final interval still contributes its cuts and long frames. Check the pit, impact and recovery entries separately to confirm the events actually occurred.

For timing only, append `--stop-on-invalid` to the game arguments above or to `node tools/track-benchmark.mjs GAME 1280x800 balanced 10 0`. A focus timeout, loss of focus or resize stops the pass with `TV_REJECT`. The matrix runner keeps the partial summary and exits with a failure. Leave the option off to watch recovery through to the garage even if focus is lost. Exclude unfocused runs from performance comparisons.

In builds after Preview 130AG, the live opening probe reports `INTRO_REJECT` if focus pauses playback. With `--stop-on-invalid` the probe stops there. Otherwise it can resume and verify the audio and menu handoff. The Zolder runner excludes either interrupted result. A real timeout reports the phase, shot, active time and pause time. The probe allows 45 seconds of active time and limits total wall time to 90 seconds. These limits apply only to verification.

To check rendering headroom, repeat the matrix with `--disable-vsync`. The runner requires the player to report `vsync=Disabled` in `TV_RENDER`. Keep this comparison separate from the default run. The 120 FPS limit and the scoring thresholds stay in place. In game, use Settings → Graphics → GPU & FPS → VSync. Turning it off can cause tearing.

### Log and shutdown checks

Run the following from the checkout on macOS. The [build guide](README.md#run-from-source) includes Windows commands. Substitute the isolated path printed after `TRACKLAB_RUN_LOG=` to inspect a test. Running the reviewer without a filename reads the most recent normal launch.

```sh
node --test tools/review-run.test.mjs
node tools/review-run.mjs --last 3
bash tools/preview.sh --headless -- --smoke
bash tools/preview.sh --headless -- --smoke --tyre-probe
bash tools/preview.sh --headless --verbose -- --smoke --close-probe
```

The close probe sends the normal window-close notification during a moving stint. Check the engine output for unreleased playback and the log for a clean exit. Use `--log-probe` separately to verify a deliberate warning and managed exception. Exclude these synthetic events from player findings.

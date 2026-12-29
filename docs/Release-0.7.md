# TrackLab 0.7 · Before your first drive

**0.7 starts fresh.** Your driver, bindings, settings, circuits, times, saved lines, ghosts, telemetry and replays from 0.6 and earlier stay in their original folders. TrackLab 0.7 starts with a new driver and the built-in circuits. It does not import or delete your earlier profile.

This page covers development builds. The [published downloads](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases) are labelled by version. Check the version and platform before downloading.

## Where your work goes

Development and beta builds share a Preview folder. The first stable 0.7 build starts separately in Release. Subsequent builds in the same channel reuse that channel’s settings and files. A clean library when changing channels is expected.

| System | Preview | Release |
|---|---|---|
| Windows | `%APPDATA%\TrackLab-0.7\Preview` | `%APPDATA%\TrackLab-0.7\Release` |
| macOS | `~/Library/Application Support/TrackLab-0.7/Preview` | `~/Library/Application Support/TrackLab-0.7/Release` |

For a backup, close TrackLab and copy the entire folder for your channel. Keep each version’s backup separate. If the library looks empty after an update, check the channel and [local build report](../logging.md) before saving over anything.

## Pick a session

- **Hotlap** holds fuel and routine tyre wear fixed. A crash can still damage the car.
- **Practice Day** consumes fuel and wears each tyre. Open Pit wall to see which corner needs service and what a stop will repair.

For a quick comparison, run the same circuit in both modes with the same car and weather. Press **F** while the AI drives to cycle through 1×, 2×, 4×, 8×, 10×, 12× and 20×. Take over to return to real time. The higher settings request more simulation steps per frame, so the speed you reach depends on the computer and the scene.

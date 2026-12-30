# TrackLab 0.7 · Before your first drive

### Truck development builds after Preview 130AG

Pick **Monster** or **Stadium** in the garage. The racing semi remains under **Truck**. Try the same corner on the same tyres, then compare how quickly each truck settles after a crest.

On a closed circuit, press **R** for Road & Pit, then **Up** to reach the last row. **Left** makes a copy with the other surface. **Right** adds an editable jump to a new copy. The editor looks for a flat, unobstructed straight at least 180 m long, starting near the selected point. Change the three new height points or use Undo. Save the copy under its own name. The original course stays available.

**0.7 starts fresh.** Your driver, bindings, settings, circuits, times, saved lines, ghosts, telemetry and replays from 0.6 and earlier stay in their original folders. TrackLab 0.7 starts with a new driver and the built-in circuits. It does not import or delete your earlier profile.

**[Preview 130AG](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.7-preview.130AG)** · Windows x64 · `0.7-20261229.141855`. Extract the full ZIP and launch `TrackLab/TrackLab.exe`. Check the [published checksum](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/download/v0.7-preview.130AG/Windows.sha256) if you have another preview with the same build stamp.

The [current 0.6 downloads](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.6) use the earlier profile. Check the version and platform on the [releases page](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases) before downloading.

For a packaged build, open `manifest.json` in the extracted Windows `TrackLab` folder or beside the Mac app. Check `version` and `buildId` against **About** in the game. Even an optimized export can be a development build. Look for **Release 0.7** to identify the stable profile.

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

TrackLab keeps lap times and ghosts separate by session mode and physics revision. If your best lap is missing, check the session mode, car, starting tyres, fuel and assists before trying another profile.

For a quick comparison, run the same circuit in both modes with the same car and weather. Press **F** while the AI drives to cycle through 1×, 2×, 4×, 8×, 10×, 12× and 20×. Take over to return to real time. The higher settings request more simulation steps per frame, so the speed you reach depends on the computer and the scene.

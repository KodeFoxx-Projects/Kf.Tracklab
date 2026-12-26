# TrackLab 0.5 · Candidate review

**In development.** [TrackLab 0.4](https://github.com/KodeFoxx-Projects/Kf.Tracklab/releases/tag/v0.4) remains the published release. Watch Kyalami at dusk, the Formula crew at work and a wet recovery in the opening. The standalone `TrackLab-Intro.mp4` beside the game uses the same camera sequence.

## Install a preview

Extract the entire ZIP into a new folder. Both packages include the game engine and .NET runtime.

| Platform | How to start |
|---|---|
| Windows x64 | Open the **TrackLab** folder and run **TrackLab.exe**. Keep **TrackLab.pck** and the data folder alongside it. The executable is unsigned. |
| macOS 14 or later | Open **TrackLab.app** on Apple silicon or Intel. The universal app is ad hoc signed and unnotarized. macOS may block it. |

Check the build ID in **About** against `buildId` in the extracted `manifest.json`. Development builds keep saves and settings in a separate `Preview-0.5` profile. To bring over a circuit, **Export** it as a `.tracklab` file from the original game. In the preview’s circuit library, choose **Import** and then **Import a copy**.

## Try a lap

Choose **First drive · Teach the AI** to reshape a corner on a copy of Meadow Club. Watch the AI set a reference, then compare exit speeds and elapsed times through the checkpoint 80 metres beyond the corner.

For a full session, open **Hotlap** and pick Kyalami or one of Snetterton’s three layouts. Choose a car, leave **AI driver** on and select **Next · Weather**. Fixed conditions allow timed laps. Changing weather starts untimed practice.

Choose tyres, then try **Sunset** on **Review hotlap**. Select **Start hotlap** and let the AI drive out of the pits before you take over.

| On track | Keyboard | Xbox defaults |
|---|---|---|
| Take over or hand back | Tab | View |
| Steer | ← / → | Left stick |
| Accelerate / brake | ↑ / ↓ | RT / LT |
| Change camera | C | Y |
| Call for a stop | P | X |
| Request a flatbed | T | LB |
| Pause | Esc | Menu |

At a stop, watch the crew step clear before the green signal rises. To end a lap on track and return by truck, press **T** or **LB**, or choose **Pause → Flatbed…**. Select **Call flatbed** to confirm. The car stops before pickup. If the engineer has already dispatched recovery, the same truck takes you back. The garage crew checks the car and repairs any damage.

If Auto Tune reports VSync, your display may be limiting the frame rate. Compare another run with **Settings → Graphics → GPU & FPS → VSync** turned off. This can cause tearing. Turn it back on for synchronized playback.

## Review status

The [Windows package checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189) cover the preview. The [first driving view can take several seconds](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/141). [Frame pacing and Mac testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/193) remain under review.

Share [player feedback](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195) with the build ID, platform, circuit and steps. Keep private maps and logs local.

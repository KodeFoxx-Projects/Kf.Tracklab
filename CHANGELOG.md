# TrackLab release notes

## Beta 0.1 · 15 December 2026

Build `0.1-20261215.190654` on [release/0.1](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/release/0.1).

### Changes since build `0.1-20261215.190020`

- Prepare the car and menu graphics behind the opening logo. The music starts after this step, and the camera cuts use elapsed time to stay on beat.
- Check recording frames for freezes before replacing the intro or gameplay clips.

### Changes since build `0.1-20261215.183840`

- Recut the live intro with a Formula overtake, a truck close-up, a moving circuit trace, and a new score with stereo engine passes.
- Press F8 during a playtest to mark a moment. Shift + F8 reveals the local log. The [player guide](README.md#first-drive) explains how to review a session.
- Record untimed crossings separately so an invalid lap cannot inherit the last valid time in the log.
- Verify the exported game on a hosted Windows runner when a release branch changes.

### Build, watch and drive

- Create circuits in plan view. Move points, change the radius, edit elevations, place kerbs and choose the pit straight. Inspect the result in 3D.
- Start from Ardenne Park, Porto Mare, Silver Basin, Eifel GP, Spa-Francorchamps or Circuit Zolder. The longer Eifel layout is no longer in the library.
- Pick a Formula car, GT or truck. Each class offers three original models, six livery patterns and three paint channels.
- Watch the AI leave its box, warm up, run timed laps and return for service. Take over with the arrow keys and hand back with Tab.
- Follow sector times and tyre wear from four views. Choose clean, 1980s, 1990s or 2000s television colour grading. Press H for a clear view.
- Hear the engine under acceleration and overrun, tyre scrub, shifts, different surfaces and pit activity. Menu music stops on track.

### Beta scope

Sessions feature one car. The AI learns a pace adjustment for each section, and each class shares one handling model. Elevation changes the road and affects acceleration, braking and grip. The physics model omits suspension travel, damage and collisions with scenery beyond the mapped barriers. The real-world circuits use approximate plans and heights. Very steep neighbouring sections may create cliffs.

The macOS package is ad hoc signed. The Windows package is unsigned. Native Windows and Intel Mac playtests are tracked in [issue #4](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/4).

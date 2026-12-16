# TrackLab 0.3 · Lessons from CircuitDesigner

[Kf.Tracklab](https://github.com/KodeFoxx-Projects/Kf.Tracklab) is the source of truth for the game. [Kf.CircuitDesigner](https://github.com/KodeFoxx-Projects/Kf.CircuitDesigner) is an earlier experiment. Its [retrospective](https://github.com/KodeFoxx-Projects/Kf.CircuitDesigner/blob/main/docs/01-LESSONS-FROM-TRACKLAB.md) describes a different implementation. Use those failure cases to test changes against TrackLab 0.2. No second checkout or runtime is required.

## Suggested comparisons

- **Racing line.** The earlier planner could introduce abrupt lateral steps when one correction undid another. Compare [RaceLine](../Core/RaceLine.cs) on the Zolder chicane and across the start line. Plot lateral offset, curvature and target speed together. Investigate sudden speed drops against the actual path before changing speed limits.
- **Banking and grip.** Use the [physics notes](https://github.com/KodeFoxx-Projects/Kf.CircuitDesigner/blob/main/docs/03-RACING-LINE-AND-PHYSICS-SPEC.md) to review braking while turning. Extend [BankChecks](../Tests/Racing/BankChecks.cs) with mirrored turns and opposite banking signs. Compare entry, minimum and exit speed for the same car and tyres. Check that the kerb stays on the intended edge.
- **Replay speed.** Earlier playback code applied the speed multiplier twice. Compare the same AI run at 1× and 8× after an equal number of 120 Hz physics steps. Check position, sector times and tyre state, including after a pause. Keep rendering time out of the comparison.
- **Learning.** Use [PracticeChecks](../Tests/Racing/PracticeChecks.cs) and [LearningChecks](../Tests/Racing/LearningChecks.cs) to compare a clean run with a faster off-track attempt. Check which line the driver selects after reopening the circuit and whether a change of car class carries over unrelated results.

Record the build ID, circuit, vehicle, conditions and observed difference with each finding. Reproduce a failure in TrackLab before adopting a change from the experiment.

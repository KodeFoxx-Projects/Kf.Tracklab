using System;
using System.Collections.Generic;

namespace TrackLab;

// Zero means the sector was incomplete. A driver switch sets both owner bits.
public readonly record struct SectorTiming(int Owner, bool Clean);
public readonly record struct LapTiming(bool Flying, SectorTiming S1, SectorTiming S2, SectorTiming S3);

// Only the timing gates determine ownership and eligibility. Lower-rate
// telemetry is optional and is never used to certify a lap or a sector.
internal sealed class SessionComparison
{
    internal sealed class Driver
    {
        // Index 0 is the lap, then S1, S2, S3. Clean is sector-only and
        // can survive a handover or a mistake elsewhere on the lap.
        internal float[] Best { get; } = new float[4];
        internal float[] Clean { get; } = new float[4];
        internal float[] Observed { get; } = new float[4];
        internal TracePoint[] Trace { get; private set; } = [];
        internal int TraceLap { get; private set; } = -1;
        internal bool Partial { get; private set; }
        internal float TopSpeed { get; private set; }
        internal float AverageGas { get; private set; }
        internal float AverageBrake { get; private set; }
        float distance;

        internal void Capture(List<TracePoint> samples, float metres, bool partial)
        {
            if (partial && (Best[0] > 0 || Observed[0] > 0 || samples.Count < 2 ||
                metres < distance || metres == distance && samples.Count <= Trace.Length)) return;
            Trace = samples.ToArray();
            Partial = partial;
            distance = metres;
            TraceLap = Trace.Length > 0 ? Trace[0].Lap : -1;
            TopSpeed = AverageGas = AverageBrake = 0;
            foreach (var point in Trace)
            {
                TopSpeed = Math.Max(TopSpeed, point.Speed);
                AverageGas += point.Gas;
                AverageBrake += point.Brake;
            }
            if (Trace.Length == 0) return;
            AverageGas /= Trace.Length;
            AverageBrake /= Trace.Length;
        }
    }

    internal Driver AI { get; } = new();
    internal Driver You { get; } = new();
    // Keep the most recent invalidating pass separately. Even a faster
    // official lap later in the session must not hide the incident.
    internal Driver Incident { get; } = new();
    internal float? LimitAt { get; private set; }
    float? segmentLimit;
    internal float? FinishLimit => segment.Count >= 2 ? segmentLimit : null;
    readonly float[] sectors = new float[3];
    readonly SectorTiming[] gates = new SectorTiming[3];
    internal LapTiming Timing => new(flyingLap, gates[0], gates[1], gates[2]);
    internal float CompletedSector(int i)=>sectors[i];
    readonly List<TracePoint> segment = new();
    int sectorOwners, lapOwners, owner;
    bool clean = true, interrupted, flyingLap;
    float distance;

    Driver? Single(int mask) => mask switch { 1 => AI, 2 => You, _ => null };

    // Called at physics frequency. A switch even shorter than a sample
    // interval breaks both sector credit and the drawn telemetry line.
    internal void Step(bool ai, bool onTrack)
    {
        int next = ai ? 1 : 2;
        if (owner != 0 && owner != next) BreakTrace();
        owner = next;
        sectorOwners |= next;
        lapOwners |= next;
        clean &= onTrack;
    }

    internal void MarkLimit(float metres)
    {
        if (float.IsFinite(metres) && metres >= 0) segmentLimit ??= metres;
    }

    internal void Sample(TracePoint point)
    {
        if (owner != (point.AI ? 1 : 2)) return;
        if (segment.Count > 0)
        {
            var last = segment[^1];
            // Bound storage even if the driver parks indefinitely. Do not
            // present a gap, tow or truncated trace as a complete lap.
            float step = float.Hypot(point.X - last.X, point.Y - last.Y);
            if (point.BreakBefore || segment.Count >= 12_000 || point.Lap != last.Lap || point.Tick - last.Tick != 12 ||
                !float.IsFinite(step) || step > 15) BreakTrace();
            else distance += step;
        }
        if (point.LimitAt is {} limit) MarkLimit(limit);
        segment.Add(point);
    }

    internal void Pause()
    {
        Single(owner)?.Capture(segment, distance, true);
        CaptureIncident();
    }

    void CaptureIncident()
    {
        if (segmentLimit is not {} limit || segment.Count < 2) return;
        Incident.Capture(segment, distance, false);
        LimitAt = limit;
    }

    void BreakTrace()
    {
        Pause();
        segmentLimit = null;
        segment.Clear();
        distance = 0;
        interrupted = true;
    }

    static bool Improve(float[] times, int index, float seconds)
    {
        if (times[index] > 0 && seconds >= times[index]) return false;
        times[index] = seconds;
        return true;
    }

    internal void Split(int i, float seconds, bool complete, bool flying)
    {
        flyingLap = flying;
        sectors[i] = complete && seconds is > 0 and < 86400 ? seconds : 0;
        gates[i] = sectors[i] > 0 ? new(sectorOwners, flying && clean) : default;
        if (sectors[i] > 0 && Single(sectorOwners) is { } driver)
        {
            Improve(driver.Observed, i + 1, seconds);
            if (flying && clean) Improve(driver.Clean, i + 1, seconds);
        }
        clean = true;
        sectorOwners = 0;
    }

    internal void Finish(int owners, int lap, bool valid, bool flying, float lapTime)
    {
        if (flying && owners == lapOwners && Single(owners) is { } driver &&
            sectors[0] > 0 && sectors[1] > 0 && sectors[2] > 0)
        {
            // LastLap still holds the previous timed lap after a penalty.
            float elapsed = valid ? lapTime : sectors[0] + sectors[1] + sectors[2];
            if (elapsed is > 0 and < 86400)
            {
                bool selected = Improve(driver.Observed, 0, elapsed) && driver.Best[0] == 0;
                if (valid)
                {
                    selected = Improve(driver.Best, 0, elapsed);
                    for (int i = 0; i < sectors.Length; i++) Improve(driver.Best, i + 1, sectors[i]);
                }
                if (selected)
                {
                    if (interrupted || segment.Count > 0 && (owner != owners || segment[0].Lap != lap ||
                        Math.Abs(segment.Count * .1f - elapsed) > .15f))
                    {
                        CaptureIncident();
                        segment.Clear();
                    }
                    driver.Capture(segment, distance, false);
                }
            }
        }
        ResetLap();
    }

    internal void ResetLap()
    {
        BreakTrace();
        interrupted = false;
        owner = lapOwners = sectorOwners = 0;
        clean = true;
        flyingLap = false;
        Array.Clear(sectors);
        Array.Clear(gates);
    }

    internal static SessionComparison FromHistory(RunDetails run)
    {
        var result = new SessionComparison();
        if (run.Info.Plan?.StartsWith("Corner ", StringComparison.Ordinal) == true) return result;
        int next = 0;
        void ReadSample()
        {
            var point = run.Samples[next++];
            result.Step(point.AI, true);
            result.Sample(point);
        }
        foreach (var saved in run.Laps)
        {
            var lap = run.Info.ForReview(saved);
            while (next < run.Samples.Length && run.Samples[next].Lap <= lap.Number) ReadSample();
            if (lap.FinishLimit is {} limit && result.segment.Count >= 2 && result.segment[^1].Lap == lap.Number)
                result.MarkLimit(limit);
            int driver = lap.Driver switch { "AI" => 1, "Manual" => 2, "Assisted" => 3, _ => 0 };
            // Older runs lack per-gate ownership and validity. Do not infer
            // either from sparse samples. Only complete single-driver laps
            // after the pit exit can supply unverified observations.
            var fallback = new SectorTiming(lap.Valid || lap.Number > 0 ? driver : 0, lap.Valid);
            var timing = lap.Timing ?? new LapTiming(lap.Valid || lap.Number > 0, fallback, fallback, fallback);
            void Gate(int index, float seconds, SectorTiming gate)
            {
                result.sectorOwners = gate.Owner;
                result.clean = gate.Clean;
                result.Split(index, seconds, gate.Owner != 0, timing.Flying);
            }
            Gate(0, lap.S1, timing.S1);
            Gate(1, lap.S2, timing.S2);
            Gate(2, lap.S3, timing.S3);
            result.lapOwners = timing.S1.Owner | timing.S2.Owner | timing.S3.Owner;
            result.Finish(driver, lap.Number, lap.Valid, timing.Flying, lap.Seconds);
        }
        while (next < run.Samples.Length) ReadSample();
        result.Pause();
        return result;
    }
}

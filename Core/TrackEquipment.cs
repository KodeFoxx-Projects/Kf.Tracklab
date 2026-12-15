using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Road distance runs from sample zero. Corner is the target control point.</summary>
public readonly record struct DistanceBoard(V Position, V Forward, int Side, int Metres, float Distance, int Corner)
{
    public const float HalfWidth = 1.36f, HalfDepth = .095f;

    // Clip the car centre's swept segment against the four separating axes of
    // the car and board. A glancing impact can happen entirely between ticks.
    public bool Struck(V previous, V position, V forward, float halfWidth, float halfLength)
    {
        V relative = previous - Position, travel = position - previous;
        V normal = Forward, span = new(-normal.Y, normal.X), right = new(-forward.Y, forward.X);
        float enter = 0, leave = 1;
        bool Clip(V axis)
        {
            float radius = Math.Abs(V.Dot(axis, forward))*halfLength + Math.Abs(V.Dot(axis, right))*halfWidth
                + Math.Abs(V.Dot(axis, normal))*HalfDepth + Math.Abs(V.Dot(axis, span))*HalfWidth;
            float start = V.Dot(axis, relative), step = V.Dot(axis, travel);
            if (Math.Abs(step) < .00001f) return Math.Abs(start) <= radius;
            float a = (-radius - start)/step, b = (radius - start)/step;
            enter = Math.Max(enter, Math.Min(a,b));
            leave = Math.Min(leave, Math.Max(a,b));
            return enter <= leave;
        }
        return Clip(normal) && Clip(span) && Clip(forward) && Clip(right);
    }
}

public static class TrackEquipment
{
    // Inside the eight-metre rail line, clear of the 2.25 m kerbs.
    public const float Verge = 4.25f;

    public static DistanceBoard[] Markers(Circuit circuit, Layout layout)
    {
        int n = circuit.Points.Count;
        if (!circuit.Closed || n < 3 || layout.Intersects || layout.Length < 150 ||
            layout.Radii.Length != n || layout.Road.Length < 3) return [];
        var result = new List<DistanceBoard>();
        var road = layout.Road;
        var gantry = Gantry(layout);
        float half = circuit.Width * .5f;
        int last = -1;
        for (int j = 0; j < road.Length - 1; ++j)
        {
            int i = road[j].Segment;
            if (last == i) continue;
            last = i;
            // The first sample of a segment is the midpoint of the fitted arc.
            V knot = circuit.Points[i].Position;
            V approach = knot - circuit.Points[(i+n-1)%n].Position;
            V exit = circuit.Points[(i+1)%n].Position - knot;
            if (approach.LengthSquared() < .01f || exit.LengthSquared() < .01f) continue;
            V forward = V.Normalize(approach), right = new(-forward.Y, forward.X);
            float angle = MathF.Atan2(V.Dot(right, exit), V.Dot(forward, exit));
            if (Math.Abs(angle) < .35f || layout.Radii[i] <= 0) continue;
            float entry = road[j].Distance - .5f * Math.Abs(angle) * layout.Radii[i];
            var turn = At(road, entry);
            int side = -Math.Sign(angle);
            bool pitStraight = layout.Pit.Length > 1 && V.Dot(layout.Pit[0].Tangent, forward) > .9999f &&
                Math.Abs(V.Dot(layout.Pit[0].Position - turn.Position,right)) < .1f &&
                V.Dot(turn.Position - layout.Pit[^1].Position,forward) is >= 0 and < 500;
            if (pitStraight) side = -layout.PitSide;
            for (int metres = 300; metres >= 100; metres -= 100)
            {
                // Require a straight approach with 36 m to spare behind the sign.
                // Testing arc length against the chord also handles a split straight
                // across knot zero and does not rely on the number of samples.
                float span = metres + 36;
                if (span >= layout.Length) continue;
                var start = At(road, entry - span);
                if (V.DistanceSquared(start.Position, turn.Position - forward*span) > .05f ||
                    V.Dot(start.Tangent, forward) < .9999f) continue;
                var sample = At(road, entry - metres);
                if (sample.LeftKerb || sample.RightKerb || Math.Abs(sample.Grade) > .25f) continue;
                V position = sample.Position + right * (side * (half + Verge));
                if (V.DistanceSquared(gantry.Position, sample.Position) < 64 ||
                    Nearby(layout.Pit, position, 9) || Nearby(road, position, half + 3.9f)) continue;
                result.Add(new DistanceBoard(position, forward, side, metres, sample.Distance, i));
            }
        }
        return result.ToArray();
    }

    private static bool Nearby(Sample[] samples, V p, float clearance)
    {
        // A four-metre stride still includes a margin around the two-metre samples.
        float sq = clearance * clearance;
        for (int i = 0; i < samples.Length; i += 2)
            if (V.DistanceSquared(samples[i].Position, p) < sq) return true;
        return samples.Length != 0 && V.DistanceSquared(samples[^1].Position, p) < sq;
    }

    /// <summary>Short pit straights keep the bridge nearer the grid, before the exit ramp.</summary>
    public static Sample Gantry(Layout layout)
    {
        if (layout.Road.Length < 2 || layout.Length <= 0) return default;
        float offset = layout.Pit.Length < 2 ? 0 :
            Math.Min(24, .08f * V.Distance(layout.Pit[0].Position, layout.Pit[^1].Position));
        return At(layout.Road, layout.StartDistance + offset);
    }

    private static Sample At(Sample[] road, float d)
    {
        d %= road[^1].Distance;
        if (d < 0) d += road[^1].Distance;
        int lo = 0, hi = road.Length - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (road[mid].Distance <= d) lo = mid;
            else hi = mid;
        }
        var a = road[lo];
        var b = road[hi];
        float t = (d - a.Distance) / Math.Max(.001f, b.Distance - a.Distance);
        return a with { Position = V.Lerp(a.Position,b.Position,t), Tangent = V.Normalize(V.Lerp(a.Tangent,b.Tangent,t)),
            Height = float.Lerp(a.Height,b.Height,t), Grade = float.Lerp(a.Grade,b.Grade,t), Distance = d };
    }
}

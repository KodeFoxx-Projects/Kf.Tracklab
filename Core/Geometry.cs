using System;
using System.Collections.Generic;
using System.Numerics;

namespace TrackLab;

/// <summary>Converts a polygonal design into tangent straights and circular fillets.</summary>
public static class Geometry
{
    public const float MinPitStraight = 72f;
    const float Epsilon = 0.01f;
    const float BendThreshold = MathF.PI / 24f; // 7.5 degrees
    const float Step = 2f;

    struct Corner
    {
        public int Index;
        public Knot Knot;
        public Vector2 In, Out;
        public float Angle, HalfTan, Requested, Trim, Radius, ExitDistance, ApexDistance;
        public readonly Vector2 Entry => Knot.Position - Trim * In;
        public readonly Vector2 Exit => Knot.Position + Trim * Out;
    }

    readonly record struct Straight(int Index, Vector2 Start, Vector2 Tangent, float Length, float Distance);
    readonly record struct Run(int First, int Last, int Index);

    public static Layout Build(Circuit c)
    {
        var radii = new float[c.Points.Count];
        var corners = new Corner[c.Points.Count];
        int count = 0;
        for (int i = 0; i < c.Points.Count; ++i)
        {
            Knot knot = c.Points[i];
            if (!float.IsFinite(knot.X) || !float.IsFinite(knot.Y)) continue;
            if (count > 0 && Vector2.DistanceSquared(knot.Position, corners[count - 1].Knot.Position) < Epsilon * Epsilon)
                continue;
            corners[count++] = new Corner { Index = i, Knot = knot };
        }
        if (c.Closed && count > 1 &&
            Vector2.DistanceSquared(corners[0].Knot.Position, corners[count - 1].Knot.Position) < Epsilon * Epsilon)
            --count;
        if (count < 2) return new Layout { Radii = radii };

        bool closed = c.Closed && count >= 3;
        int spans = closed ? count : count - 1;
        float width = float.IsFinite(c.Width) ? MathF.Max(1f, c.Width) : 16f;
        float minRadius = width * .5f + .5f;
        float perimeter = 0f;
        int bends = 0;
        for (int i = 0; i < spans; ++i)
        {
            ref Corner a = ref corners[i];
            ref Corner b = ref corners[(i + 1) % count];
            Vector2 delta = b.Knot.Position - a.Knot.Position;
            float length = delta.Length();
            a.Out = b.In = delta / length;
            perimeter += length;
        }

        for (int i = closed ? 0 : 1; i < spans; ++i)
        {
            ref Corner k = ref corners[i];
            k.Angle = MathF.Atan2(Vector2.Dot(Right(k.In), k.Out), Vector2.Dot(k.In, k.Out));
            if (MathF.Abs(k.Angle) >= BendThreshold) ++bends;
            float radius = float.IsFinite(k.Knot.Radius) ? MathF.Max(minRadius, k.Knot.Radius) : minRadius;
            k.HalfTan = MathF.Tan(.5f * MathF.Min(MathF.Abs(k.Angle), MathF.PI - .0001f));
            float incoming = Vector2.Distance(k.Knot.Position, corners[(i + count - 1) % count].Knot.Position);
            float outgoing = Vector2.Distance(k.Knot.Position, corners[(i + 1) % count].Knot.Position);
            k.Requested = k.Trim = MathF.Min(radius * k.HalfTan, .995f * MathF.Min(incoming, outgoing));
        }

        // A circular fillet consumes r tan(angle / 2) of each neighbouring straight.
        // Fit each shared straight from the original requests. This keeps the result
        // independent of which knot happens to be first in a closed circuit.
        for (int i = 0; i < spans; ++i)
        {
            ref Corner a = ref corners[i];
            ref Corner b = ref corners[(i + 1) % count];
            float available = .995f * Vector2.Distance(a.Knot.Position, b.Knot.Position);
            float requested = a.Requested + b.Requested;
            if (requested <= available) continue;
            float minA = MathF.Min(a.Requested, minRadius * a.HalfTan);
            float minB = MathF.Min(b.Requested, minRadius * b.HalfTan);
            float minimum = minA + minB;
            float reserve = minimum > available ? available / minimum : 1f;
            float extra = minimum >= available ? 0f : (available - minimum) / (requested - minimum);
            a.Trim = MathF.Min(a.Trim, reserve * minA + extra * (a.Requested - minA));
            b.Trim = MathF.Min(b.Trim, reserve * minB + extra * (b.Requested - minB));
        }

        var runs = closed ? PitRuns(corners, count, c.PitSegment) : Array.Empty<Run>();
        ReservePitStraight(corners, runs, c.PitSegment, minRadius);
        bool folded = false;
        for (int i = 0; i < count; ++i)
        {
            ref Corner k = ref corners[i];
            if (k.HalfTan == 0f) continue;
            k.Radius = k.Trim / k.HalfTan;
            if (k.Radius <= width * .5f) folded = true;
            if (k.Radius * MathF.Abs(k.Angle) < 2f * Epsilon) k.Trim = k.Radius = 0f;
            radii[k.Index] = k.Radius;
        }

        // Keep interactive edits bounded even when a handle is dragged far off the map.
        float step = MathF.Max(MathF.Min(width, Step), perimeter / 160_000f);
        var road = new List<Sample>((int)(perimeter / step) + 32 * count + 1);
        float distance = 0f;
        for (int i = 0; i < spans; ++i)
        {
            ref Corner a = ref corners[i];
            ref Corner b = ref corners[(i + 1) % count];
            a.ApexDistance = distance;
            AddArc(road, ref distance, a, false, a.Index, c.AutoKerbs, step);
            float length = Vector2.Distance(a.Exit, b.Entry);
            var line = new Straight(a.Index, a.Exit, a.Out, length, distance);
            a.ExitDistance = distance;
            AddLine(road, line, a, b, c.AutoKerbs, step);
            distance += length;
            AddArc(road, ref distance, b, true, a.Index, c.AutoKerbs, step);
        }
        if (closed)
            road.Add(road[0] with { Distance = distance });
        else
            road.Add(new Sample(corners[count - 1].Knot.Position, corners[count - 1].In, distance,
                corners[spans - 1].Index, false, false));

        var samples = road.ToArray();
        Elevate(samples, corners, count, closed);
        bool overlap = folded || Overlaps(samples, width, closed);
        var (selected, side, pit, conflict) = PlanPit(c, corners, runs, samples, width, step, overlap);
        for (int i = 0; i < pit.Length; ++i)
        {
            var p = pit[i];
            float s = selected.Distance + Vector2.Dot(p.Position - selected.Start, selected.Tangent);
            var (h, grade) = ProfileAt(samples, s);
            pit[i] = p with { Height = h, Grade = grade * Vector2.Dot(p.Tangent, selected.Tangent) };
        }
        return new Layout
        {
            Road = samples,
            Radii = radii,
            Corners = bends,
            PitSegment = runs.Length == 0 ? -1 : selected.Index,
            PitSide = side,
            StartDistance = closed && distance > 0 ? (selected.Distance + .6f * selected.Length) % distance : 0f,
            Pit = pit,
            Intersects = overlap || conflict
        };
    }

    /// <summary>Height relative to the circuit datum, using wrapped plan distance from sample zero.</summary>
    public static float HeightAt(Layout layout, float roadDistance) => ProfileAt(layout.Road, roadDistance).height;

    static (float height, float grade) ProfileAt(Sample[] samples, float distance)
    {
        if (samples.Length < 2 || samples[^1].Distance <= 0f) return (0, 0);
        int lo = 0, hi = samples.Length-1;
        float length = samples[hi].Distance;
        if (samples[0].Position == samples[hi].Position)
        {
            distance %= length;
            if (distance < 0) distance += length;
        }
        else distance = Math.Clamp(distance, 0, length);
        while (hi > lo+1)
        {
            int m = (lo+hi)/2;
            if (samples[m].Distance <= distance) lo = m; else hi = m;
        }
        var a = samples[lo];
        var b = samples[hi];
        return Hermite(a.Height, b.Height, a.Grade, b.Grade, b.Distance-a.Distance, distance-a.Distance);
    }

    // PCHIP shares a slope on either side of every apex, including knot zero.
    // A crest or trough has zero slope so a segment cannot exceed its edited range.
    static void Elevate(Sample[] road, Corner[] corners, int count, bool closed)
    {
        int spans = closed ? count : count - 1;
        float length = road[^1].Distance;
        if (!closed) corners[count-1].ApexDistance = length;
        var rise = new float[count];
        var slope = new float[count];
        var span = new float[count];
        for (int i = 0; i < spans; ++i)
        {
            int j = (i+1)%count;
            span[i] = Math.Max(.0001f, (j == 0 ? length : corners[j].ApexDistance) - corners[i].ApexDistance);
            rise[i] = (corners[j].Knot.Elevation - corners[i].Knot.Elevation) / span[i];
        }
        if (!closed) { slope[0] = rise[0]; slope[count-1] = rise[spans-1]; }
        for (int i = closed ? 0 : 1; i < spans; ++i)
        {
            int p = (i+count-1)%count;
            if (rise[p]*rise[i] <= 0) continue;
            float a = 2*span[i] + span[p], b = span[i] + 2*span[p];
            slope[i] = (a+b) / (a/rise[p] + b/rise[i]);
        }
        int k = 0;
        for (int i = 0; i < road.Length-1; ++i)
        {
            var s = road[i];
            while (k+1 < spans && s.Distance >= corners[k+1].ApexDistance) ++k;
            int j = (k+1)%count;
            var (h, grade) = Hermite(corners[k].Knot.Elevation, corners[j].Knot.Elevation, slope[k], slope[j],
                span[k], s.Distance-corners[k].ApexDistance);
            road[i] = s with { Height = h, Grade = grade };
        }
        road[^1] = closed ? road[0] with { Distance = length }
            : road[^1] with { Height = corners[count-1].Knot.Elevation, Grade = slope[count-1] };
    }

    static (float height, float grade) Hermite(float y0, float y1, float m0, float m1, float width, float x)
    {
        if (width <= 0f) return (y0, m0);
        float t = Math.Clamp(x/width, 0f, 1f);
        float dy = y1-y0;
        float a = width*(m0+m1) - 2*dy;
        float b = 3*dy - width*(2*m0+m1);
        return (y0 + t*(width*m0 + t*(b+t*a)), m0 + t*(2*b+3*t*a)/width);
    }

    // Collinear editing handles split the road into pickable spans but must not
    // interrupt a pit straight, even when the straight wraps through knot zero.
    static Run[] PitRuns(Corner[] corners, int count, int segment)
    {
        var runs = new List<Run>(count);
        for (int i = 0; i < count; ++i)
        {
            if (MathF.Abs(corners[i].Angle) < .00001f) continue;
            int j = (i+1)%count, index = corners[i].Index;
            while (MathF.Abs(corners[j].Angle) < .00001f)
            {
                if (corners[j].Index == segment) index = segment;
                j = (j+1)%count;
            }
            runs.Add(new Run(i, j, index));
        }
        return runs.ToArray();
    }

    // On compact layouts the two end fillets can consume the whole pit straight.
    // Recover only the space needed, without changing the editable radius requests.
    static void ReservePitStraight(Corner[] corners, Run[] runs, int segment, float minRadius)
    {
        float space = MinPitStraight + .1f;
        Run chosen = default;
        foreach (var run in runs)
        {
            if (segment >= 0 && run.Index != segment) continue;
            ref Corner a = ref corners[run.First];
            ref Corner b = ref corners[run.Last];
            float span = Vector2.Distance(a.Knot.Position, b.Knot.Position);
            if (span - a.Trim - b.Trim >= MinPitStraight) return;
            float usable = span - Math.Min(a.Trim, minRadius*a.HalfTan) - Math.Min(b.Trim, minRadius*b.HalfTan);
            if (usable > space) { chosen = run; space = usable; }
        }
        if (chosen.First == chosen.Last) return;
        ref Corner first = ref corners[chosen.First];
        ref Corner last = ref corners[chosen.Last];
        float minA = Math.Min(first.Trim, minRadius*first.HalfTan);
        float minB = Math.Min(last.Trim, minRadius*last.HalfTan);
        float factor = (space-MinPitStraight-.1f) / (first.Trim-minA + last.Trim-minB);
        first.Trim = minA + (first.Trim-minA)*factor;
        last.Trim = minB + (last.Trim-minB)*factor;
    }

    static (Straight, int, Sample[], bool) PlanPit(Circuit c, Corner[] corners, Run[] runs,
        Sample[] road, float width, float step, bool invalidRoad)
    {
        if (runs.Length == 0) return (default, c.PitSide, Array.Empty<Sample>(), false);
        var lines = new Straight[runs.Length];
        for (int i = 0; i < runs.Length; ++i)
        {
            var run = runs[i];
            ref Corner a = ref corners[run.First];
            float length = Vector2.Distance(a.Exit, corners[run.Last].Entry);
            lines[i] = new Straight(run.Index, a.Exit, a.Out, length, a.ExitDistance);
        }
        Array.Sort(lines, static (a,b) => a.Length != b.Length
            ? b.Length.CompareTo(a.Length) : a.Index.CompareTo(b.Index));
        int manual = Array.FindIndex(lines, line => line.Index == c.PitSegment);
        var preferred = lines[Math.Max(0, manual)];
        if (preferred.Length < MinPitStraight) return (preferred, c.PitSide, Array.Empty<Sample>(), false);
        var pit = BuildPit(preferred, c.PitSide, width, step);
        if (invalidRoad || !PitOverlaps(road, pit, preferred, width)) return (preferred, c.PitSide, pit, false);
        // A manually pinned pit stays where it was placed and reports the conflict.
        if (manual < 0)
        {
            for (int i = 1; i < 2*lines.Length; ++i)
            {
                Straight line = lines[i/2];
                if (line.Length < MinPitStraight) break;
                int side = i%2 == 0 ? c.PitSide : -c.PitSide;
                var candidate = BuildPit(line, side, width, step);
                if (!PitOverlaps(road, candidate, line, width)) return (line, side, candidate, false);
            }
        }
        return (preferred, c.PitSide, pit, true);
    }

    static Vector2 Right(Vector2 t) => new(-t.Y, t.X);

    // Split each arc at its midpoint so picking the road maps directly to a knot span.
    static void AddArc(List<Sample> road, ref float distance, in Corner k, bool firstHalf, int segment,
        bool auto, float step)
    {
        float length = .5f * MathF.Abs(k.Angle) * k.Radius;
        if (length < Epsilon) return;
        int count = (int)MathF.Ceiling(MathF.Max(length / step, MathF.Abs(k.Angle) * 6f));
        Vector2 normal = Right(k.In);
        Vector2 entry = k.Entry;
        float radius = MathF.CopySign(k.Radius, k.Angle);
        for (int i = 0; i < count; ++i)
        {
            float u = (float)i / count;
            float t = (firstHalf ? 0f : .5f) + .5f * u;
            var (sin, cos) = MathF.SinCos(k.Angle * t);
            Vector2 tangent = cos * k.In + sin * normal;
            Vector2 pos = entry + radius * (sin * k.In + (1f - cos) * normal);
            KerbMode mode = k.Knot.Kerb;
            if (mode == KerbMode.Auto && auto && MathF.Abs(k.Angle) >= BendThreshold)
            {
                if (t >= .10f && t < .85f)
                    mode = k.Angle > 0 ? KerbMode.Right : KerbMode.Left;
                else if (t >= .85f && MathF.Abs(k.Angle) > .5f)
                    mode = k.Angle > 0 ? KerbMode.Left : KerbMode.Right;
            }
            road.Add(MakeSample(pos, tangent, distance + length * u, segment, mode));
        }
        distance += length;
    }

    static void AddLine(List<Sample> road, Straight line, in Corner a, in Corner b, bool auto, float step)
    {
        int count = Math.Max(1, (int)MathF.Ceiling(line.Length / step));
        for (int i = 0; i < count; ++i)
        {
            float d = line.Length * ((float)i / count);
            float mid = d + .5f * line.Length / count;
            KerbMode mode = KerbMode.None;
            if (a.Knot.Kerb != KerbMode.Auto && mid < (a.Radius > 0f ? 5f : 16f))
                mode = a.Knot.Kerb;
            else if (b.Knot.Kerb != KerbMode.Auto && line.Length - mid < (b.Radius > 0f ? 5f : 16f))
                mode = b.Knot.Kerb;
            else if (a.Knot.Kerb == KerbMode.Auto && auto && MathF.Abs(a.Angle) > .5f && mid < 18f)
                mode = a.Angle > 0 ? KerbMode.Left : KerbMode.Right;
            road.Add(MakeSample(line.Start + d * line.Tangent, line.Tangent, line.Distance + d, line.Index, mode));
        }
    }

    static Sample MakeSample(Vector2 pos, Vector2 tangent, float distance, int segment, KerbMode kerb)
        => new(pos, tangent, distance, segment, kerb is KerbMode.Left or KerbMode.Both,
            kerb is KerbMode.Right or KerbMode.Both);

    static Sample[] BuildPit(Straight line, int side, float width, float step)
    {
        float length = .9f * line.Length;
        float ramp = Math.Clamp(.30f * line.Length, 24.5f, 95f);
        float separation = MathF.Max(width*.5f+9f, MathF.Min(28f, .17f*line.Length));
        Vector2 offset = Right(line.Tangent) * separation * (side < 0 ? -1f : 1f);
        Vector2 start = line.Start + .05f * line.Length * line.Tangent;
        float maxSlope = 1.5f * offset.Length() / ramp;
        int count = (int)MathF.Ceiling(length * MathF.Sqrt(1f + maxSlope * maxSlope) / step);
        var pit = new Sample[count + 1];
        float distance = 0f;
        for (int i = 0; i <= count; ++i)
        {
            float x = length * ((float)i / count);
            // Cubic smoothstep joins the two lanes with matching tangents at each end.
            float t = MathF.Min(1f, MathF.Min(x, length - x) / ramp);
            float slope = 6f * t * (1f - t) / ramp * (x < .5f * length ? 1f : -1f);
            Vector2 pos = start + x * line.Tangent + t * t * (3f - 2f * t) * offset;
            Vector2 tangent = Vector2.Normalize(line.Tangent + slope * offset);
            if (i > 0) distance += Vector2.Distance(pit[i - 1].Position, pos);
            pit[i] = new Sample(pos, tangent, distance, line.Index, false, false);
        }
        return pit;
    }

    static bool PitOverlaps(Sample[] road, Sample[] pit, Straight line, float width)
    {
        if (pit.Length == 0) return false;
        var start = pit[0];
        float length = Vector2.Distance(start.Position, pit[^1].Position);
        float scale = (pit.Length - 1) / length;
        float clearance = width * .5f + 4f;
        foreach (var s in road)
        {
            float fromStart = s.Distance - line.Distance;
            if (fromStart < 0) fromStart += road[^1].Distance;
            if (fromStart <= line.Length) continue;
            Vector2 delta = s.Position - start.Position;
            float along = Vector2.Dot(delta, start.Tangent);
            if (along < 0f || along > length) continue;
            // Samples are spaced uniformly along the axis of the straight, even on the ramps.
            int first = Math.Max(0, (int)((along - clearance) * scale));
            int last = Math.Min(pit.Length - 1, (int)MathF.Ceiling((along + clearance) * scale));
            for (int i = first; i <= last; ++i)
                if (Vector2.DistanceSquared(s.Position, pit[i].Position) < clearance * clearance) return true;
        }
        return false;
    }

    readonly record struct Block(int Start, int End, Vector2 Min, Vector2 Max);

    // Sweep bounds of short runs of samples. Only nearby blocks need clearance checks.
    static bool Overlaps(Sample[] road, float width, bool closed)
    {
        const int run = 16;
        var blocks = new Block[(road.Length + run - 1) / run];
        for (int i = 0; i < blocks.Length; ++i)
        {
            int start = i * run, end = Math.Min(road.Length, start + run);
            Vector2 min = road[start].Position, max = min;
            for (int j = start + 1; j < end; ++j)
            {
                min = Vector2.Min(min, road[j].Position);
                max = Vector2.Max(max, road[j].Position);
            }
            blocks[i] = new Block(start, end, min, max);
        }
        Array.Sort(blocks, static (a, b) => a.Min.X.CompareTo(b.Min.X));
        // A semicircle of minimum radius spans pi * width / 2 along the road.
        float local = .5f * MathF.PI * width;
        for (int i = 0; i < blocks.Length; ++i)
        {
            var a = blocks[i];
            for (int j = i; j < blocks.Length; ++j)
            {
                var b = blocks[j];
                if (b.Min.X > a.Max.X + width) break;
                if (b.Min.Y > a.Max.Y + width || a.Min.Y > b.Max.Y + width) continue;
                for (int u = a.Start; u < a.End; ++u)
                for (int v = i == j ? u + 1 : b.Start; v < b.End; ++v)
                {
                    float separation = MathF.Abs(road[u].Distance - road[v].Distance);
                    if (separation <= local || closed && road[^1].Distance - separation <= local) continue;
                    if (Vector2.DistanceSquared(road[u].Position, road[v].Position) < width * width) return true;
                }
            }
        }
        return false;
    }
}

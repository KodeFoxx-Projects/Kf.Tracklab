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
            // A continuous bank across consecutive same-direction arcs
            // (the two halves of an oval) has no second braking approach.
            if (Math.Abs(turn.Banking)>.5f) continue;
            int side = -Math.Sign(angle);
            bool pitStraight = layout.Pit.Length > 1 && V.Dot(layout.Pit[0].Tangent, forward) > .9999f &&
                Math.Abs(V.Dot(layout.Pit[0].Position - turn.Position,right)) < .1f &&
                V.Dot(turn.Position - layout.Pit[^1].Position,forward) is >= 0 and < 500;
            if (pitStraight) side = -layout.PitSide;
            bool generalBend = layout.Radii[i] > 170 && Math.Abs(angle)<.8f;
            // Count back from turn-in along the fitted road, including kinks,
            // while stopping before the previous corner's braking zone.
            ReadOnlySpan<int> sequence = [300,200,100,50];
            foreach (int metres in sequence)
            {
                if (metres+32 >= layout.Length || generalBend && metres>100) continue;
                var sample = At(road, entry - metres);
                float half=(sample.Width>0?sample.Width:circuit.Width)*.5f;
                if (Math.Abs(sample.Grade) > .25f || !Approach(road,entry,metres,sample) ||
                    V.DistanceSquared(gantry.Position,sample.Position)<100) continue;
                V normal=new(-sample.Tangent.Y,sample.Tangent.X);
                for(int attempt=0;attempt<(pitStraight?1:2);attempt++)
                {
                    int facing=attempt==0?side:-side;
                    V position=sample.Position+normal*(facing*(half+Verge));
                    if (Nearby(layout.Pit,position,9) || Nearby(road,position,3.9f,half)) continue;
                    bool crowded=false;
                    foreach(var existing in result)
                        if(V.DistanceSquared(existing.Position,position)<22*22) { crowded=true; break; }
                    if (crowded) break;
                    result.Add(new DistanceBoard(position,sample.Tangent,facing,metres,sample.Distance,i));
                    break;
                }
            }
        }
        return result.ToArray();
    }

    static bool Approach(Sample[] road,float entry,int metres,Sample board)
    {
        // Absolute heading change catches a chicane even if its exit is
        // parallel to its entry. Never count down through a previous bend.
        var previous=At(road,entry);
        float heading=0;
        for(int d=5;d<=metres+30;d+=5)
        {
            var s=At(road,entry-d);
            heading+=V.Distance(previous.Tangent,s.Tangent);
            if(heading>.41f) return false;
            previous=s;
        }
        // Reject blind crests. This conservative sightline uses a low
        // cockpit eye and the centre of the printed number.
        var eye=At(road,board.Distance-32);
        for(int d=4;d<32;d+=4)
        {
            var crest=At(road,eye.Distance+d);
            if(crest.Height>float.Lerp(eye.Height+.91f,board.Height+.9f,d/32f)-.15f) return false;
        }
        return true;
    }

    private static bool Nearby(Sample[] samples, V p, float clearance,float fallback=0)
    {
        // The narrow parapets and portal rails leave no room for a verge
        // board. Include their approaches and the cone 8 m before a board.
        bool Blocks(Sample s)
        {
            float radius=(s.Deck != 0 || s.Covered ? clearance + 8 : clearance)
                +(fallback>0 && s.Width>0?s.Width*.5f:fallback);
            return V.DistanceSquared(s.Position, p) < radius * radius;
        }
        for (int i = 0; i < samples.Length; i += 2)
            if (Blocks(samples[i])) return true;
        return samples.Length != 0 && Blocks(samples[^1]);
    }

    /// <summary>Short pit straights keep the bridge nearer the grid, before the exit ramp.</summary>
    public static Sample Gantry(Layout layout)
    {
        if (layout.Road.Length < 2 || layout.Length <= 0) return default;
        float offset = layout.Pit.Length < 2 ? 0 :
            Math.Min(24, .08f * V.Distance(layout.Pit[0].Position, layout.Pit[^1].Position));
        return At(layout.Road, layout.StartDistance + offset);
    }

    internal static Sample At(Sample[] road, float d)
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
            Height = float.Lerp(a.Height,b.Height,t), Grade = float.Lerp(a.Grade,b.Grade,t),
            Width=a.Width==b.Width?a.Width:float.Lerp(a.Width,b.Width,t),
            Banking = float.Lerp(a.Banking,b.Banking,t), Distance = d };
    }
}

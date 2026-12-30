using System;
using System.Collections.Generic;
using System.Numerics;

namespace TrackLab;

/// <summary>Converts a polygonal design into tangent straights and circular fillets.</summary>
public static partial class Geometry
{
    public const float MinPitStraight = 72f;
    public const float MaxBanking = 31f;
    public const float BridgeClearance = 6f;
    public const float BridgeShoulder = 3f;
    const float Epsilon = 0.01f;
    const float BendThreshold = MathF.PI / 24f; // 7.5 degrees
    const float Step = 2f;

    struct Corner
    {
        public int Index;
        public Knot Knot;
        public Vector2 In, Out;
        public float Angle, HalfTan, Requested, Trim, Radius, ExitDistance, ApexDistance;
        public float Bank, EntryBank, ExitBank;
        public float Width, EntryWidth, ExitWidth;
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
        float maxWidth=width;
        for(int i=0;i<count;i++)
        {
            ref var k=ref corners[i];
            k.Width=k.Knot.Width is >=1 and <=100 ? k.Knot.Width.Value : width;
            maxWidth=Math.Max(maxWidth,k.Width);
            k.EntryWidth=k.ExitWidth=width;
        }
        float minRadius = maxWidth * .5f + .5f;
        float perimeter = 0f;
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

        // Legacy circuits still get a pit lane even if PitEnabled is false.
        var runs = closed && !Lommel.IsTestGround(c) ? PitRuns(corners, count, c.PitSegment) : Array.Empty<Run>();
        if(c.PitEntryDistance==null) ReservePitStraight(corners, runs, c.PitSegment, minRadius);
        int folded = -1;
        for (int i = 0; i < count; ++i)
        {
            ref Corner k = ref corners[i];
            if (k.HalfTan == 0f)
            {
                k.EntryWidth=k.ExitWidth=k.Width;
                if(float.IsFinite(k.Knot.Banking))
                    k.EntryBank=k.ExitBank=k.Bank=Math.Clamp(k.Knot.Banking,-MaxBanking,MaxBanking);
                continue;
            }
            k.Radius = k.Trim / k.HalfTan;
            if (k.Radius <= Math.Max(k.Width,width) * .5f && folded < 0) folded = i;
            if (k.Radius * MathF.Abs(k.Angle) < 2f * Epsilon) k.Trim = k.Radius = 0f;
            radii[k.Index] = k.Radius;
            // Limit the roll rate on a short fillet. It cannot safely carry
            // the same transition as an oval's long sweep.
            float maxRoll=MathF.Min(MaxBanking,.30f*k.Radius*MathF.Abs(k.Angle));
            if(float.IsFinite(k.Knot.Banking)) k.Bank=Math.Clamp(k.Knot.Banking,-maxRoll,maxRoll);
        }
        for(int i=0;i<spans;i++)
        {
            ref var a=ref corners[i];
            ref var b=ref corners[(i+1)%count];
            if(a.Radius==0 || b.Radius==0) continue;
            float gap=Vector2.Distance(a.Exit,b.Entry);
            float weight=1-Math.Clamp((gap-4)/24,0,1);
            if(a.Width!=width || b.Width!=width)
                a.ExitWidth=b.EntryWidth=float.Lerp(width,(a.Width+b.Width)*.5f,weight);
            if(a.Bank*b.Bank<=0) continue;
            // Hold the camber through a compound bend. The pit straight
            // always has at least 72 m of tangent, so both merges stay flat.
            a.ExitBank=b.EntryBank=MathF.CopySign(Math.Min(Math.Abs(a.Bank),Math.Abs(b.Bank))*weight,a.Bank);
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
                corners[spans - 1].Index, false, false)
                { Width=corners[count-1].Width, Banking=corners[count-1].Bank });

        var samples = road.ToArray();
        Elevate(samples, corners, count, closed);
        if(c.VenueId==Monza.Id && Array.Exists(samples,s=>s.Banking>10))
            for(int i=0;i<samples.Length;i++)
            {
                // Narrower asphalt approaches flare out to the full 12 m bank.
                // The original envelope still protects the pit and bridge clearances.
                float t=Math.Clamp((samples[i].Banking-1)/13,0,1);
                samples[i]=samples[i] with {EdgeInset=Math.Min(.6f,width*.05f)*(1-t*t*(3-2*t))};
            }
        bool bridge=false;
        TrackConflict? roadConflict = folded < 0 ? Overlap(samples, maxWidth, closed,out bridge)
            : new TrackConflict(ConflictKind.FoldedCorner, corners[folded].Index, corners[folded].Entry,
                corners[folded].Index, corners[folded].Exit);
        if (roadConflict==null && c.Props!=null && (c.Land!=null || c.Points.Exists(k=>k.WaterBridge)))
            roadConflict=WaterBridge.Apply(c,samples,ref bridge);
        if(c.VenueId==Monza.Id && !bridge)
            for(int i=0;i<samples.Length;i++)
                if(Monza.BelowHistoricSpan(samples[i])) samples[i]=samples[i] with {Covered=true};
        var (selected, side, pit, pitConflict) = PlanPit(c, corners, runs, samples, maxWidth, step, roadConflict.HasValue);
        float start=closed && distance>0 ? (c.StartDistance is >=0 && c.StartDistance<distance
            ? c.StartDistance.Value : (selected.Distance+.6f*selected.Length)%distance) : 0f;
        var numbers=new int[radii.Length];
        int bends=0, first=0;
        while(first<count && corners[first].ApexDistance<start) first++;
        for(int i=0;i<count;i++)
        {
            ref var corner=ref corners[(first+i)%count];
            if(MathF.Abs(corner.Angle)>=BendThreshold)
                numbers[corner.Index]=++bends;
        }
        var result = new Layout
        {
            Knots = c.Points.ToArray(),
            Objects = c.Props?.ToArray() ?? [],
            Rivers = c.Rivers?.ConvertAll(path=>path.ToArray()).ToArray() ?? [],
            VenueId = c.VenueId,
            Road = samples,
            HasBridge = bridge,
            Radii = radii,
            Corners = bends,
            TurnNumbers = numbers,
            PitSegment = runs.Length == 0 ? -1 : selected.Index,
            PitSide = side,
            StartDistance = start,
            PitEntryDistance = c.PitEntryDistance,
            PitExitDistance = c.PitExitDistance,
            Pit = pit,
            PitReference = (selected.Start, selected.Tangent, selected.Distance),
            Conflict = roadConflict ?? pitConflict
        };
        ElevatePit(result);
        if(IsZolder(c))
        {
            var bridges=ZolderBridges(result);
            foreach(var anchor in new[]{bridges.Main,bridges.Terlaemen,bridges.Limburg})
            {
                if(anchor is not { } centre) continue;
                for(int i=0;i<samples.Length;i++)
                    if(!samples[i].OnBridge && Vector2.DistanceSquared(samples[i].Position,centre.Position)<=2.1f*2.1f)
                        samples[i]=samples[i] with {Covered=true};
            }
        }
        result.JumpBars=FitJumpBars(c,samples,pit);
        return result;
    }

    internal static bool IsZolder(Circuit c) => (c.VenueName??c.Name)=="Circuit Zolder";

    internal static (float Left,float Right) ZolderFootings(int pitSide) =>
        (pitSide<0?-50:-24,pitSide>0?50:24);

    // Keep the 4.2 m footbridge roofs over the same samples as their
    // approaches and reflections, including on an edited venue layout.
    internal static (Sample? Main,Sample? Terlaemen,Sample? Limburg) ZolderBridges(Layout layout)
    {
        var pit=layout.Pit;
        if(pit.Length<2 || layout.Intersects) return default;
        Sample? Anchor(Vector2 target,int pitSide=0)
        {
            Sample? match=null;
            float nearest=12*12;
            foreach(var s in layout.Road)
            {
                float d=Vector2.DistanceSquared(s.Position,target);
                if(d>=nearest) continue;
                nearest=d;
                match=s;
            }
            if(match is not { OnBridge:false } road || Math.Abs(road.Grade)>.07f) return null;
            // A player object takes precedence over the whole span, including
            // its audio and approach protection. The pit bridge is asymmetric.
            var (left,right)=ZolderFootings(pitSide);
            var mid=road.Position+Right(road.Tangent)*((left+right)*.5f);
            foreach(var prop in layout.Objects)
                if(prop.Valid() && PropPlacement.Overlaps(prop,mid,road.Tangent,8,right-left+8)) return null;
            return road;
        }
        var centre=TrackEquipment.At(pit,pit[^1].Distance*.5f);
        var f=centre.Tangent;
        var straight=pit[0].Position+f*Vector2.Dot(centre.Position-pit[0].Position,f);
        return (Anchor(straight-f*177,layout.PitSide),Anchor(new(-391,0)),Anchor(new(377,0)));
    }

    static void ElevatePit(Layout layout)
    {
        if(layout.PitEntryDistance.HasValue) return;
        var reference = layout.PitReference;
        var pit = layout.Pit;
        for (int i = 0; i < pit.Length; ++i)
        {
            var p = pit[i];
            float s = reference.Distance + Vector2.Dot(p.Position - reference.Start, reference.Tangent);
            var (h, grade) = ProfileAt(layout.Road, s);
            pit[i] = p with { Height = h, Grade = grade * Vector2.Dot(p.Tangent, reference.Tangent) };
        }
    }

    // The top-down editor can change a height without touching the 2D
    // tessellation. If Build discarded a duplicate or the distance map is
    // missing, use a full rebuild rather than inferring a correspondence.
    internal static bool PreviewHeight(Circuit c, Layout layout, ReadOnlySpan<float> distance, int edited)
    {
        // A height edit can create or invalidate a crossing and move the pit.
        if(layout.HasBridge || layout.PitEntryDistance.HasValue || layout.Conflict is {Kind:ConflictKind.Overlap}) return false;
        int n = c.Points.Count;
        if (n is <2 or >256 || distance.Length != n || edited < 0 || edited >= n ||
            layout.Length <= 0 || distance[0] != 0 || c.Closed && n < 3) return false;
        Span<Corner> corners = stackalloc Corner[n];
        for (int i = 0; i < n; ++i)
        {
            if (i > 0 && distance[i] <= distance[i-1]) return false;
            corners[i].ApexDistance = distance[i];
            corners[i].Knot = c.Points[i];
        }
        Elevate(layout.Road,corners,n,c.Closed,edited);
        ElevatePit(layout);
        return true;
    }

    /// <summary>Height relative to the circuit datum, using wrapped plan distance from sample zero.</summary>
    public static float HeightAt(Layout layout, float roadDistance) => ProfileAt(layout.Road, roadDistance).height;

    public static float BankingAt(Layout layout,float roadDistance) => CrossSection(layout,roadDistance).Bank;
    public static float WidthAt(Layout layout,float roadDistance) => CrossSection(layout,roadDistance).Width;

    static (float Bank,float Width) CrossSection(Layout layout,float roadDistance)
    {
        var road=layout.Road;
        if(road.Length<2 || layout.Length<=0) return default;
        if(road[0].Position==road[^1].Position)
        {
            roadDistance%=layout.Length;
            if(roadDistance<0) roadDistance+=layout.Length;
        }
        else roadDistance=Math.Clamp(roadDistance,0,layout.Length);
        int lo=0,hi=road.Length-1;
        while(hi>lo+1)
        {
            int m=(lo+hi)/2;
            if(road[m].Distance<=roadDistance)lo=m; else hi=m;
        }
        float u=(roadDistance-road[lo].Distance)/Math.Max(.00001f,road[hi].Distance-road[lo].Distance);
        return (float.Lerp(road[lo].Banking,road[hi].Banking,u),float.Lerp(road[lo].Width,road[hi].Width,u));
    }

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
    static void Elevate(Sample[] road, Span<Corner> corners, int count, bool closed, int edited = -1)
    {
        int spans = closed ? count : count - 1;
        float length = road[^1].Distance;
        if (!closed) corners[count-1].ApexDistance = length;
        Span<float> rise = count<=1024 ? stackalloc float[count] : new float[count];
        Span<float> slope = count<=1024 ? stackalloc float[count] : new float[count];
        Span<float> span = count<=1024 ? stackalloc float[count] : new float[count];
        slope.Clear();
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
            // A moved knot only changes its own height and the derivatives
            // at itself and its two neighbours. At most four spans change.
            if (edited >= 0)
            {
                int offset = k-edited+2;
                if (closed) offset = (offset+count)%count;
                if (offset is < 0 or > 3) continue;
            }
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

    static (Straight, int, Sample[], TrackConflict?) PlanPit(Circuit c, Corner[] corners, Run[] runs,
        Sample[] road, float width, float step, bool invalidRoad)
    {
        if (runs.Length == 0) return (default, c.PitSide, Array.Empty<Sample>(), null);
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
        if(c.PitEntryDistance is { } entry && c.PitExitDistance is { } exit)
        {
            var lane=FollowRoad(road,entry,exit,c.PitSide,step,out var problem);
            return (preferred,c.PitSide,lane,problem ?? WaterBridge.PitConflict(c,lane,preferred.Index));
        }
        if (preferred.Length < MinPitStraight)
        {
            var run = Array.Find(runs, r => r.Index == preferred.Index);
            return (preferred, c.PitSide, [], new TrackConflict(ConflictKind.ShortPit,
                corners[run.First].Index, preferred.Start, corners[run.Last].Index, corners[run.Last].Entry));
        }
        var pit = BuildPit(preferred, c.PitSide, width, step);
        var conflict = invalidRoad ? null : PitConflict(road, pit, preferred, width) ?? WaterBridge.PitConflict(c,pit,preferred.Index);
        if (conflict == null) return (preferred, c.PitSide, pit, null);
        // A manually pinned pit stays where it was placed and reports the conflict.
        if (manual < 0)
        {
            for (int i = 1; i < 2*lines.Length; ++i)
            {
                Straight line = lines[i/2];
                if (line.Length < MinPitStraight) break;
                int side = i%2 == 0 ? c.PitSide : -c.PitSide;
                var candidate = BuildPit(line, side, width, step);
                if (PitConflict(road, candidate, line, width) == null && WaterBridge.PitConflict(c,candidate,line.Index)==null)
                    return (line, side, candidate, null);
            }
        }
        return (preferred, c.PitSide, pit, conflict);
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
            float edge=firstHalf?k.EntryBank:k.ExitBank;
            float ramp=Math.Min(length,Math.Max(24,Math.Abs(k.Bank-edge)*4));
            float blend=Math.Clamp(length*(firstHalf?u:1-u)/ramp,0,1);
            float bank=float.Lerp(edge,k.Bank,blend*blend*(3-2*blend));
            float shoulder=firstHalf?k.EntryWidth:k.ExitWidth;
            float widthBlend=Math.Clamp(length*(firstHalf?u:1-u)/Math.Max(.001f,Math.Min(length,Math.Max(24,Math.Abs(k.Width-shoulder)*6))),0,1);
            float width=shoulder==k.Width?shoulder:float.Lerp(shoulder,k.Width,widthBlend*widthBlend*(3-2*widthBlend));
            road.Add(MakeSample(pos, tangent, distance + length * u, segment, mode) with { Banking=bank, Width=width });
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
            float t=d/Math.Max(.001f,line.Length);
            t=t*t*(3-2*t);
            road.Add(MakeSample(line.Start + d * line.Tangent, line.Tangent, line.Distance + d, line.Index, mode)
                with { Banking=a.ExitBank==b.EntryBank?a.ExitBank:float.Lerp(a.ExitBank,b.EntryBank,t),
                    Width=a.ExitWidth==b.EntryWidth?a.ExitWidth:float.Lerp(a.ExitWidth,b.EntryWidth,t) });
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

    static TrackConflict? PitConflict(Sample[] road, Sample[] pit, Straight line, float width)
    {
        if (pit.Length == 0) return null;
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
                if (Vector2.DistanceSquared(s.Position, pit[i].Position) < clearance * clearance)
                    return new(ConflictKind.PitLane, line.Index, pit[i].Position, s.Segment, s.Position);
        }
        return null;
    }

    readonly record struct Block(int Start, int End, Vector2 Min, Vector2 Max);

    // Sweep bounds of short runs of samples. Only nearby blocks need clearance checks.
    static TrackConflict? Overlap(Sample[] road, float width, bool closed,out bool bridge)
    {
        bridge=false;
        byte[]? levels=null;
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
                    float clearance=.5f*(road[u].Width+road[v].Width);
                    float local=.5f*MathF.PI*clearance;
                    if (separation <= local || closed && road[^1].Distance - separation <= local) continue;
                    if (Vector2.DistanceSquared(road[u].Position, road[v].Position) >= clearance * clearance) continue;
                    int top=road[u].Height>road[v].Height?u:v, bottom=top==u?v:u;
                    var upper=road[top]; var lower=road[bottom];
                    // Test every non-local pair in the footprint, including
                    // the high edge below and low edge above on banked roads.
                    static float Roll(Sample p)=>MathF.Tan(MathF.Abs(p.Banking)*MathF.PI/180);
                    float gap=upper.Height-lower.Height-(upper.Width*.5f+BridgeShoulder)*Roll(upper)
                        -(lower.Width*.5f+BridgeShoulder)*Roll(lower);
                    if(!(gap>=BridgeClearance) || Math.Abs(Vector2.Dot(upper.Tangent,lower.Tangent))>.94f ||
                       levels!=null && (levels[top]==2 || levels[bottom]==1))
                        return new(ConflictKind.Overlap, road[u].Segment, road[u].Position, road[v].Segment, road[v].Position);
                    levels??=new byte[road.Length];
                    levels[top]=1;
                    levels[bottom]=2;
                    float roof=upper.Width*.5f+BridgeShoulder;
                    if(!lower.Covered && Vector2.DistanceSquared(upper.Position,lower.Position)<=roof*roof)
                        road[bottom]=lower with { Covered=true };
                }
            }
        }
        if(levels!=null)
        {
            // Continue both decks past the footprint for parapets and
            // abutments. Use metres, including across the lap seam.
            int n=closed?road.Length-1:road.Length;
            for(int i=0;i<n;i++)
            {
                if(levels[i]==0) continue;
                bool top=levels[i]==1;
                for(int direction=-1;direction<=1;direction+=2)
                for(int d=0;d<n;d++)
                {
                    int j=i+d*direction;
                    if(!closed && (j<0 || j>=n)) break;
                    j=(j+n)%n;
                    float distance=Math.Abs(road[j].Distance-road[i].Distance);
                    if(closed) distance=Math.Min(distance,road[^1].Distance-distance);
                    if(distance>15 || d>0 && levels[j]==levels[i]) break;
                    if(top?road[j].UnderBridge:road[j].OnBridge)
                        return new(ConflictKind.Overlap,road[i].Segment,road[i].Position,road[j].Segment,road[j].Position);
                    road[j]=road[j] with {OnBridge=top,UnderBridge=!top};
                }
            }
            if(closed) road[^1]=road[0] with {Distance=road[^1].Distance};
            bridge=true;
        }
        return null;
    }
}

using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum Surface { Asphalt, WhiteLine, Kerb, Grass, Gravel, Pit }

internal readonly record struct Contact(int Index, float Fraction, float Distance, float Offset, V Forward)
{
    internal float Width { get; init; }
    internal float HalfWidth(float fallback) => Width > 0 ? Width * .5f : fallback;
}

/// <summary>Road, runoffs and pit walls use the same metre coordinates as the rendered meshes.</summary>
public sealed class SurfaceMap
{
    // Both paint edges are inset from the edge of the road mesh, in metres.
    internal const float WhiteLineInner = .71f, WhiteLineOuter = .05f;
    // Allow one millimetre for float projection at kilometre-scale coordinates.
    internal static float TrackEdge(float halfWidth) => halfWidth - WhiteLineOuter + .001f;
    internal static float HalfWidth(in Sample sample,float fallback) => sample.Width>0 ? sample.Width*.5f : fallback;
    // Recorded lines span multiple cross-sections. Validate the storage
    // envelope here, and actual legality at the wheel contacts.
    internal static float MaxHalfWidth(Layout layout,float fallback)
    {
        float width=0;
        foreach (ref readonly var sample in layout.Road.AsSpan()) width=Math.Max(width,sample.Width);
        return width>0 ? width*.5f : fallback;
    }
    private readonly ClearanceMap _clearance = new();
    private readonly Layout _layout;
    private readonly bool _pad;
    private readonly float _half;
    private readonly V _pitCenter, _pitNormal, _pitAxis;
    private readonly float _pitAcross, _pitAlong;
    internal BarrierGrid Barriers { get; }=new();
    internal PitBay Bay { get; }

    public SurfaceMap(Circuit track, Layout layout)
    {
        _layout = layout;
        _half = track.Width / 2;
        _pad=Lommel.IsTestGround(track);
        if(_pad) return;
        _clearance.Build(layout, _half, track.Forest,track.VenueId==Antwerp.Id);
        void RoadWall(int i,int side)
        {
            var face=_clearance.Face(i,side);
            if(face.Material==BarrierMaterial.Open) return;
            // Same road-edge datum and visible wall tops as Facilities.DrawBarrier.
            float height=face.Material switch
            {
                BarrierMaterial.SteelRail=>.91f,
                BarrierMaterial.SteelFoam=>1.22f,
                BarrierMaterial.Modular=>1.24f,
                BarrierMaterial.PitEnd=>1.18f,
                BarrierMaterial.Concrete when _clearance.Street=>3.41f, // catch fence
                _=>1.12f
            };
            float Top(int k)=>layout.Road[k].HeightAtOffset(side*_clearance.Edge(k,side).Offset)+height;
            Barriers.Add(face,Top(i),Top(i+1));
        }
        for(int i=0;i<layout.Road.Length-1;i++)
        {
            RoadWall(i,-1);
            RoadWall(i,1);
        }
        foreach(var wall in _clearance.PitWalls) Barriers.Add(wall);
        Barriers.AddStructures(track,layout,_clearance);
        if (layout.Pit.Length < 2) return;
        Bay = PitBay.For(layout);
        float length = layout.Pit[^1].Distance;
        _pitCenter = AtDistance(layout.Pit, length * .5f);
        _pitAxis = layout.PitEntryDistance.HasValue ? Bay.Forward : layout.Pit[0].Tangent;
        _pitNormal = Right(_pitAxis) * layout.PitSide;
        _pitAlong=length*.5f+6;
        _pitAcross=65;
        // A curved pit can turn outside the straight lane's projection.
        // Reserve the entire lane and service apron in the bay's frame.
        if(layout.PitEntryDistance.HasValue)
            foreach(var p in layout.Pit)
            {
                var rel=p.Position-_pitCenter;
                _pitAcross=Math.Max(_pitAcross,Math.Abs(V.Dot(rel,_pitNormal))+12);
                _pitAlong=Math.Max(_pitAlong,Math.Abs(V.Dot(rel,_pitAxis))+12);
            }
    }

    internal static V Right(V tangent) => new(-tangent.Y, tangent.X);

    internal static int Interval(Sample[] path, float d)
    {
        int lo = 0, hi = path.Length - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (path[mid].Distance <= d) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    internal static V AtDistance(Sample[] path, float d, V[]? line = null)
    {
        int i = Interval(path, d);
        float span = path[i + 1].Distance - path[i].Distance;
        float t = Math.Clamp((d - path[i].Distance) / Math.Max(.0001f, span), 0, 1);
        return line == null ? V.Lerp(path[i].Position, path[i + 1].Position, t)
            : V.Lerp(line[i], line[i + 1], t);
    }

    // At 120 Hz the car travels less than one metre per tick. Scan near the
    // previous segment, falling back to a global search at seams or large jumps.
    internal static Contact Project(Sample[] path, V point, int hint = -1,int deck=0)
    {
        if (path.Length < 2) return new(0, 0, 0, float.PositiveInfinity, V.UnitX);
        if((uint)hint<(uint)path.Length) deck=path[hint].Deck;
        int first = hint < 0 ? 0 : Math.Max(0, hint - 6);
        int last = hint < 0 ? path.Length - 2 : Math.Min(path.Length - 2, hint + 6);
        int best = first;
        float fraction = 0, closest = float.PositiveInfinity;
        for (int i = first; i <= last; ++i)
        {
            if(deck!=0 && path[i].Deck==-deck) continue;
            V delta = path[i + 1].Position - path[i].Position;
            V rel = point - path[i].Position;
            float t = Math.Clamp(V.Dot(rel, delta) / Math.Max(1e-8f, delta.LengthSquared()), 0, 1);
            float dist = (rel - t * delta).LengthSquared();
            if (dist >= closest) continue;
            best = i;
            closest = dist;
            fraction = t;
        }
        if (hint >= 0 && ((best == first && first > 0) || (best == last && last < path.Length - 2)
            || (best == 0 && fraction == 0) || (best == path.Length - 2 && fraction == 1)))
            return Project(path, point,deck:deck);
        var a = path[best];
        var b = path[best + 1];
        V tangent = V.Normalize(V.Lerp(a.Tangent, b.Tangent, fraction));
        float sign = V.Dot(point - a.Position, Right(b.Position - a.Position));
        return new(best, fraction, a.Distance + (b.Distance - a.Distance) * fraction,
            MathF.CopySign(MathF.Sqrt(closest), sign), tangent) { Width=a.Width+(b.Width-a.Width)*fraction };
    }

    internal Contact PitContact(V p, int hint = -1)
    {
        var lane = _layout.Pit;
        if (lane.Length < 2 || Math.Abs(V.Dot(p - _pitCenter, _pitNormal)) > _pitAcross
            || Math.Abs(V.Dot(p - _pitCenter, _pitAxis)) > _pitAlong)
            return new(-1, 0, 0, float.PositiveInfinity, V.UnitX);
        return Project(lane, p, hint);
    }

    public Surface At(V point) => _pad
        ? V.DistanceSquared(point,Lommel.PadCenter)<=Lommel.PadRadius*Lommel.PadRadius?Surface.Asphalt:Surface.Grass
        : At(Project(_layout.Road, point), PitContact(point));

    private (float start, float stop) Gravel(Contact road, int side)
    {
        var a = _clearance.Gravel(road.Index, side);
        var b = _clearance.Gravel(road.Index + 1, side);
        if (a.stop == 0 && b.stop == 0) return default;
        float edge = road.HalfWidth(_half) + 1.5f;
        if (a.stop == 0) a = (edge, edge);
        if (b.stop == 0) b = (edge, edge);
        return (a.start + (b.start - a.start) * road.Fraction, a.stop + (b.stop - a.stop) * road.Fraction);
    }

    internal static float Inset(Layout layout,Contact road)=>
        float.Lerp(layout.Road[road.Index].EdgeInset,layout.Road[road.Index+1].EdgeInset,road.Fraction);

    internal Surface At(Contact road, Contact pit, float wheel = 0)
    {
        if(_pad) return Surface.Asphalt;
        float signed = road.Offset + wheel, offset = Math.Abs(signed);
        float half=road.HalfWidth(_half);
        float edge=half-Inset(_layout,road);
        if (offset <= edge)
            return offset >= edge - WhiteLineInner && offset <= edge - WhiteLineOuter ? Surface.WhiteLine : Surface.Asphalt;
        float pitOffset = pit.Offset + wheel;
        if (Math.Abs(pitOffset) <= 4 || (Math.Abs(pit.Distance - Bay.Distance) <= Bay.Reach + 8 &&
            pitOffset * Bay.Side > 4 && pitOffset * Bay.Side <= Bay.Offset + 2.8f)) return Surface.Pit;
        var segment = _layout.Road[road.Index];
        bool kerb = signed < 0 ? segment.LeftKerb : segment.RightKerb;
        if (kerb && offset <= edge + 2.25f) return Surface.Kerb;
        if(_clearance.Street) return Surface.Asphalt;
        var gravel = Gravel(road, Math.Sign(signed));
        if (offset >= gravel.start && offset <= gravel.stop) return Surface.Gravel;
        if (offset<=half+3 && _clearance.Edge(road.Index,Math.Sign(signed)).Portal) return Surface.Asphalt;
        if (offset <= half + (kerb ? 4.4f : 1.5f) || offset < gravel.start) return Surface.Asphalt;
        return Surface.Grass;
    }

    // The protected shoulder follows the road plane up to the barrier (Facilities.DrawBarrier).
    // Open ground blends out over the next 8 m as in TerrainHeightField.HeightAt.
    internal float VergeBank(Contact road,float bank)
    {
        int side=Math.Sign(road.Offset),i=road.Index;
        float inner=road.HalfWidth(_half)+3;
        var a=_clearance.Edge(i,side);
        var b=_clearance.Edge(i+1,side);
        float edge=float.Lerp(a.Material==BarrierMaterial.Open?inner:Math.Max(inner,a.Offset),
            b.Material==BarrierMaterial.Open?inner:Math.Max(inner,b.Offset),road.Fraction);
        float u=(Math.Abs(road.Offset)-edge)/8;
        if(u<=0) return bank;
        if(u>=1) return 0;
        return bank*(1-u*u*(3-2*u));
    }

    internal V Collision(V previous,V next,Contact road,float halfWidth)=>
        Barriers.Sweep(previous,next,halfWidth,out var hit,_layout.Road[road.Index].Deck)?-hit.Normal*hit.Depth:default;
}

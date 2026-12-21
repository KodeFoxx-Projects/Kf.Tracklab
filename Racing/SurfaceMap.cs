using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum Surface { Asphalt, WhiteLine, Kerb, Grass, Gravel, Pit }

internal readonly record struct Contact(int Index, float Fraction, float Distance, float Offset, V Forward);

/// <summary>Road, runoffs and pit walls use the same metre coordinates as the rendered meshes.</summary>
public sealed class SurfaceMap
{
    // Both paint edges are inset from the edge of the road mesh, in metres.
    internal const float WhiteLineInner = .71f, WhiteLineOuter = .05f;
    // Allow one millimetre for float projection at kilometre-scale coordinates.
    internal static float TrackEdge(float halfWidth) => halfWidth - WhiteLineOuter + .001f;
    private readonly ClearanceMap _clearance = new();
    private readonly Layout _layout;
    private readonly float _half;
    private readonly V _pitCenter, _pitNormal, _pitAxis;
    private readonly float _pitWallHalfLength;
    internal PitBay Bay { get; }

    public SurfaceMap(Circuit track, Layout layout)
    {
        _layout = layout;
        _half = track.Width / 2;
        _clearance.Build(layout, _half, track.Forest,track.VenueId==Antwerp.Id);
        if (layout.Pit.Length < 2) return;
        Bay = PitBay.For(layout);
        float length = layout.Pit[^1].Distance;
        _pitCenter = AtDistance(layout.Pit, length * .5f);
        _pitAxis = layout.Pit[0].Tangent;
        _pitNormal = Right(_pitAxis) * layout.PitSide;
        int bays = Math.Min(18, (int)(length * .46f / 12));
        if (bays >= 2 && _clearance.Fits(_pitCenter - _pitNormal * 6.5f, _pitAxis, bays * 12 + 16, .7f))
            _pitWallHalfLength = bays * 6 + 8;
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
    internal static Contact Project(Sample[] path, V point, int hint = -1)
    {
        if (path.Length < 2) return new(0, 0, 0, float.PositiveInfinity, V.UnitX);
        int first = hint < 0 ? 0 : Math.Max(0, hint - 6);
        int last = hint < 0 ? path.Length - 2 : Math.Min(path.Length - 2, hint + 6);
        int best = first;
        float fraction = 0, closest = float.PositiveInfinity;
        for (int i = first; i <= last; ++i)
        {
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
            return Project(path, point);
        var a = path[best];
        var b = path[best + 1];
        V tangent = V.Normalize(V.Lerp(a.Tangent, b.Tangent, fraction));
        float sign = V.Dot(point - a.Position, Right(b.Position - a.Position));
        return new(best, fraction, a.Distance + (b.Distance - a.Distance) * fraction,
            MathF.CopySign(MathF.Sqrt(closest), sign), tangent);
    }

    internal Contact PitContact(V p, int hint = -1)
    {
        var lane = _layout.Pit;
        if (lane.Length < 2 || Math.Abs(V.Dot(p - _pitCenter, _pitNormal)) > 65
            || Math.Abs(V.Dot(p - _pitCenter, _pitAxis)) > lane[^1].Distance * .5f + 6)
            return new(-1, 0, 0, float.PositiveInfinity, V.UnitX);
        return Project(lane, p, hint);
    }

    public Surface At(V point) => At(Project(_layout.Road, point), PitContact(point));

    private (float start, float stop) Gravel(Contact road, int side)
    {
        var a = _clearance.Gravel(road.Index, side);
        var b = _clearance.Gravel(road.Index + 1, side);
        if (a.stop == 0 && b.stop == 0) return default;
        if (a.stop == 0) a = (_half + 1.5f, _half + 1.5f);
        if (b.stop == 0) b = (_half + 1.5f, _half + 1.5f);
        return (a.start + (b.start - a.start) * road.Fraction, a.stop + (b.stop - a.stop) * road.Fraction);
    }

    internal Surface At(Contact road, Contact pit, float wheel = 0)
    {
        float signed = road.Offset + wheel, offset = Math.Abs(signed);
        if (offset <= _half)
            return offset >= _half - WhiteLineInner && offset <= _half - WhiteLineOuter ? Surface.WhiteLine : Surface.Asphalt;
        float pitOffset = pit.Offset + wheel;
        if (Math.Abs(pitOffset) <= 4 || (Math.Abs(pit.Distance - Bay.Distance) <= Bay.Reach + 8 &&
            pitOffset * Bay.Side > 4 && pitOffset * Bay.Side <= Bay.Offset + 2.8f)) return Surface.Pit;
        var segment = _layout.Road[road.Index];
        bool kerb = signed < 0 ? segment.LeftKerb : segment.RightKerb;
        if (kerb && offset <= _half + 2.25f) return Surface.Kerb;
        if(_clearance.Street) return Surface.Asphalt;
        var gravel = Gravel(road, Math.Sign(signed));
        if (offset >= gravel.start && offset <= gravel.stop) return Surface.Gravel;
        if (offset <= _half + (kerb ? 4.4f : 1.5f) || offset < gravel.start) return Surface.Asphalt;
        return Surface.Grass;
    }

    // Return the penetration vector of a disc swept through a wall this tick.
    internal V Collision(V previous, V next, Contact road, float halfWidth)
    {
        if (_pitWallHalfLength > 0 && Math.Abs(V.Dot(next - _pitCenter, _pitAxis)) < _pitWallHalfLength)
        {
            float before = V.Dot(previous - _pitCenter, _pitNormal) + 6.5f;
            float now = V.Dot(next - _pitCenter, _pitNormal) + 6.5f;
            float margin = .35f + halfWidth;
            if (Math.Abs(now) < margin && Math.Abs(before) > Math.Abs(now))
                return _pitNormal * (now - MathF.CopySign(margin, before));
        }
        if (Math.Abs(road.Offset) < _half + _clearance.WallGap - Math.Max(1.5f,halfWidth)) return default;
        int side = Math.Sign(road.Offset);
        float wall = _half + _clearance.WallGap - halfWidth;
        if (!_clearance.Guardrail(road.Index, side))
        {
            float a = _clearance.Gravel(road.Index, side).stop;
            float b = _clearance.Gravel(road.Index + 1, side).stop;
            if (Math.Min(a, b) <= _half + 8.5f) return default;
            wall = a + (b - a) * road.Fraction + 2f - halfWidth;
        }
        float depth = Math.Abs(road.Offset) - wall;
        V normal = Right(road.Forward) * side;
        return depth > 0 && depth < 1.8f && V.Dot(next - previous, normal) > 0 ? normal * depth : default;
    }
}

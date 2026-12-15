using System;
using System.Numerics;

namespace TrackLab;

/// <summary>A reversible drag on the fitted straight. The source circuit stays
/// untouched until the editor commits the four ordinary knots together.</summary>
internal readonly record struct Chicane(int After, Sample Centre, float Stride)
{
    internal const float MinimumStraight = 90;
    public Vector2 Right => new(-Centre.Tangent.Y, Centre.Tangent.X);
    public float Limit => .6f * Stride;

    public static bool TryStart(Circuit circuit, Layout layout, int index, out Chicane result, out string message)
    {
        result = default;
        message = "Start on a straight of at least 90 m";
        var road = layout.Road;
        if (index < 0 || index >= road.Length - 1) return false;
        int segment = road[index].Segment;
        var a = circuit.Points[segment].Position;
        var b = circuit.Points[(segment+1)%circuit.Points.Count].Position;
        if (Vector2.DistanceSquared(a,b) < MinimumStraight*MinimumStraight) return false;
        var direction = Vector2.Normalize(b-a);
        bool Straight(int i) => road[i].Segment == segment && Vector2.Dot(road[i].Tangent, direction) > .999999f;
        if (!Straight(index)) return false;
        int first = index, last = index;
        while (first > 0 && Straight(first-1)) --first;
        while (last+1 < road.Length && Straight(last+1)) ++last;
        float usable = road[last].Distance-road[first].Distance;
        if (usable < MinimumStraight-.01f) return false;
        if (circuit.Points.Count > 252) { message = "A chicane needs four free control points"; return false; }
        // A pin can be on any collinear span, including across the lap seam.
        bool ReachesPin(int step)
        {
            int n = circuit.Points.Count, i = segment;
            for (int j = 0; j < n; ++j)
            {
                Vector2 dir = circuit.Points[(i+1)%n].Position - circuit.Points[i].Position;
                if (dir.LengthSquared() < .0001f || Vector2.Dot(Vector2.Normalize(dir),direction) < .999999f) break;
                if (i == circuit.PitSegment) return true;
                i = (i+n+step)%n;
            }
            return false;
        }
        if (circuit.PitSegment >= 0 && (ReachesPin(1) || ReachesPin(-1)))
        {
            message = "Pinned pit straight  ·  Reset the start straight first";
            return false;
        }
        // Reserve room on either side for entry and exit fillets. A click
        // close to an end slides the centre inward instead of moving a bend.
        float stride = Math.Min(72, (usable-24)/4);
        float margin = 2*stride+12;
        float offset = Math.Clamp(road[index].Distance-road[first].Distance,margin,Math.Max(margin,usable-margin));
        result = new(segment, road[first] with
        {
            Distance = road[first].Distance + offset,
            Position = road[first].Position + direction * offset,
            Tangent = direction
        },stride);
        message = "";
        return true;
    }

    public Circuit? Preview(Circuit source, Layout layout, float pull)
    {
        if (Math.Abs(pull) < 3 || !float.IsFinite(pull)) return null;
        pull = Math.Clamp(pull,-Limit,Limit);
        var edit = source.Copy();
        if (edit.PitSegment > After) edit.PitSegment += 4;
        for (int i = 0; i < 4; ++i)
        {
            float along = Stride * (i switch { 0 => -1.75f, 1 => -.75f, 2 => .75f, _ => 1.75f });
            float lateral = i switch { 1 => pull, 2 => -pull, _ => 0 };
            var p = Centre.Position + along*Centre.Tangent + lateral*Right;
            if (Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) > 6000 ||
                edit.Points.Exists(k => Vector2.DistanceSquared(p,k.Position) < 36)) return null;
            float radius = Math.Max(12, MathF.Round(Stride * (i is 1 or 2 ? .82f : 1)));
            float height = Geometry.HeightAt(layout,Centre.Distance+along);
            edit.Points.Insert(After+1+i, new Knot(p.X,p.Y,radius,Elevation:height));
        }
        return edit;
    }
}

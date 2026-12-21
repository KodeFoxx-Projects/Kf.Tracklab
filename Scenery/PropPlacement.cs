using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Oriented footprints in metres for both the designer and the rendered circuit.</summary>
public static class PropPlacement
{
    public const int Limit = 64;

    public static (float Width, float Depth) Size(PropKind kind) => kind switch
    {
        PropKind.Aircraft => (60,66),
        PropKind.Hangar => (136,76),
        PropKind.Tower => (38,38),
        PropKind.Grandstand => (52,24),
        PropKind.Tree => (12,12),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // Godot yaw from -Z, in map coordinates. X points right, Y down.
    public static V Forward(float angle)
    {
        var (sin,cos) = MathF.SinCos(angle * (MathF.PI / 180));
        return new V(-sin,-cos);
    }

    public static bool Fits(TrackProp prop, ClearanceMap clearance, Layout layout)
    {
        if (!Enum.IsDefined(prop.Kind) || prop.Angle is not (>= -360 and <= 360)
            || prop.X is not (>= -100_000 and <= 100_000) || prop.Y is not (>= -100_000 and <= 100_000))
            return false;
        var (width,depth) = Size(prop.Kind);
        var position = new V(prop.X,prop.Y);
        // ClearanceMap already reserves the road and shoulders. Also protect
        // signs and fencing on the verges, and both sides of the pit complex.
        if (!clearance.Fits(position,Forward(prop.Angle),depth+16,width+16)) return false;
        var pit = layout.Pit;
        if (pit.Length < 2) return true;
        V along = pit[0].Tangent, outwards = new V(-along.Y,along.X) * layout.PitSide;
        V centre = (pit[0].Position+pit[^1].Position)*.5f + outwards*19;
        float length = Math.Min(216,pit[^1].Distance*.46f) + 90;
        return !Overlaps(prop,centre,along,length,132);
    }

    public static bool ClearOfObjects(TrackProp candidate, Circuit circuit, int except = -1)
    {
        if (circuit.Props is not { } props) return true;
        for (int i=0; i<props.Count; i++)
        {
            if (i==except) continue;
            TrackProp other = props[i];
            var (width,depth) = Size(other.Kind);
            if (Overlaps(candidate,new V(other.X,other.Y),Forward(other.Angle),depth+3,width+3))
                return false;
        }
        return true;
    }

    // Separating-axis test. A rotated stand may sit close to an apron while
    // its axis-aligned bounding box would unnecessarily block the placement.
    public static bool Overlaps(TrackProp prop, V centre, V axis, float length, float width)
    {
        var (across,depth) = Size(prop.Kind);
        V delta = centre - new V(prop.X,prop.Y);
        V forward = Forward(prop.Angle), right = new(-forward.Y,forward.X), normal = new(-axis.Y,axis.X);
        float c = Math.Abs(V.Dot(forward,axis)), s = Math.Abs(V.Dot(forward,normal));
        return 2*Math.Abs(V.Dot(delta,forward)) < depth+c*length+s*width &&
               2*Math.Abs(V.Dot(delta,right)) < across+s*length+c*width &&
               2*Math.Abs(V.Dot(delta,axis)) < length+c*depth+s*across &&
               2*Math.Abs(V.Dot(delta,normal)) < width+s*depth+c*across;
    }
}

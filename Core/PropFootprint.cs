using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Oriented footprints in metres for both the designer and the rendered circuit.</summary>
public static partial class PropPlacement
{
    public static bool IsWater(PropKind kind) => kind is PropKind.Pond or PropKind.Lake;

    public static V Shore(PropKind kind,float angle)
    {
        var (s,c)=MathF.SinCos(angle);
        float phase=kind==PropKind.Lake ? 1.65f : -.62f;
        float radius=.86f+.09f*MathF.Sin(3*angle+phase)+.043f*MathF.Sin(5*angle-phase);
        return new V(c,s)*radius;
    }

    public static (float Width,float Depth) Size(TrackProp prop)
    {
        var (width,depth)=Size(prop.Kind);
        return (prop.Width??width,prop.Length??depth);
    }

    public static (float Width, float Depth) Size(PropKind kind) => kind switch
    {
        PropKind.Aircraft => (60,66),
        PropKind.Hangar => (136,76),
        PropKind.Tower => (38,38),
        PropKind.Grandstand => (52,24),
        PropKind.Tree => (12,12),
        PropKind.Pond => (46,32),
        PropKind.Lake => (152,94),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // Godot yaw from -Z, in map coordinates. X points right, Y down.
    public static V Forward(float angle)
    {
        var (sin,cos) = MathF.SinCos(angle * (MathF.PI / 180));
        return new V(-sin,-cos);
    }

    // Separating-axis test. A rotated stand may sit close to an apron while
    // its axis-aligned bounding box would unnecessarily block the placement.
    public static bool Overlaps(TrackProp prop, V centre, V axis, float length, float width)
    {
        var (across,depth) = Size(prop);
        V delta = centre - new V(prop.X,prop.Y);
        V forward = Forward(prop.Angle), right = new(-forward.Y,forward.X), normal = new(-axis.Y,axis.X);
        float c = Math.Abs(V.Dot(forward,axis)), s = Math.Abs(V.Dot(forward,normal));
        return 2*Math.Abs(V.Dot(delta,forward)) < depth+c*length+s*width &&
               2*Math.Abs(V.Dot(delta,right)) < across+s*length+c*width &&
               2*Math.Abs(V.Dot(delta,axis)) < length+c*depth+s*across &&
               2*Math.Abs(V.Dot(delta,normal)) < width+s*depth+c*across;
    }
}

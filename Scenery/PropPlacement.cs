using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Oriented footprints in metres for both the designer and the rendered circuit.</summary>
public static class PropPlacement
{
    public const int Limit = 64;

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

    public static bool IsWater(PropKind kind) => kind is PropKind.Pond or PropKind.Lake;

    // Both the 2D editor and the 3D banks use this bounded shoreline.
    public static V Shore(PropKind kind,float angle)
    {
        var (s,c)=MathF.SinCos(angle);
        float phase=kind==PropKind.Lake ? 1.65f : -.62f;
        float radius=.86f+.09f*MathF.Sin(3*angle+phase)+.043f*MathF.Sin(5*angle-phase);
        return new V(c,s)*radius;
    }

    // Sample the whole rectangle in the prop's frame, not just the centre
    // and banks. Reject steep sites instead of levelling the driving surface.
    public static bool WaterLevel(TrackProp prop,Func<V,float> ground,out float surface)
    {
        surface=0;
        if (!IsWater(prop.Kind)) return false;
        V p=new(prop.X,prop.Y), f=Forward(prop.Angle), r=new(-f.Y,f.X);
        if(!prop.Valid()) return false;
        var (width,depth)=Size(prop);
        int nx=(int)MathF.Ceiling(width/6),ny=(int)MathF.Ceiling(depth/6);
        float low=float.MaxValue,high=float.MinValue;
        for(int y=0;y<=ny;y++)
        for(int x=0;x<=nx;x++)
        {
            float h=ground(p+r*(width*(x/(float)nx-.5f))+f*(depth*(y/(float)ny-.5f)));
            if (!float.IsFinite(h)) return false;
            low=Math.Min(low,h);
            high=Math.Max(high,h);
            if (high-low>(prop.Kind==PropKind.Pond?.58f:1.04f)) return false;
        }
        // The grass mesh sits 0.5 m below the heightfield datum. Keep enough
        // depth separation for the orthographic editor at its widest zoom.
        surface=high-.26f;
        return true;
    }

    // Godot yaw from -Z, in map coordinates. X points right, Y down.
    public static V Forward(float angle)
    {
        var (sin,cos) = MathF.SinCos(angle * (MathF.PI / 180));
        return new V(-sin,-cos);
    }

    public static bool Fits(TrackProp prop, ClearanceMap clearance, Layout layout)
    {
        if (!prop.Valid()) return false;
        var (width,depth) = Size(prop);
        var position = new V(prop.X,prop.Y);
        // ClearanceMap already reserves the road and shoulders. Also protect
        // signs and fencing on the verges, and both sides of the pit complex.
        float margin=IsWater(prop.Kind) ? 70 : 16;
        if (!clearance.Fits(position,Forward(prop.Angle),depth+margin,width+margin)) return false;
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
            var (width,depth) = Size(other);
            if (Overlaps(candidate,new V(other.X,other.Y),Forward(other.Angle),depth+3,width+3))
                return false;
        }
        return true;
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

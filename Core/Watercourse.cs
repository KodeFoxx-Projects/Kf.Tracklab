using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Limits and smooth, bounded centreline used by editing, storage and scenery.</summary>
public static class Watercourse
{
    public const int Paths=16, Points=1024, MaxLength=24000;
    public const float Minimum=2, Maximum=120;

    public static string? Error(List<List<RiverPoint>>? rivers)
    {
        if (rivers==null) return null;
        if (rivers.Count>Paths) return $"Choose up to {Paths} rivers.";
        int points=0;
        double length=0;
        foreach(var path in rivers)
        {
            if(path==null || path.Count<2) return "A river needs at least two points.";
            if((points+=path.Count)>Points) return $"Use up to {Points} river points in total.";
            for(int i=0;i<path.Count;i++)
            {
                var point=path[i];
                if(point.X is not (>= -100_000 and <= 100_000) || point.Y is not (>= -100_000 and <= 100_000))
                    return "Keep river points within 100 km of the origin.";
                if(point.Width is not (>= Minimum and <= Maximum)) return $"River width must be {Minimum}–{Maximum} m.";
                if(i==0) continue;
                float span=V.Distance(point.Position,path[i-1].Position);
                if(span<1) return "Space river points at least 1 m apart.";
                length+=span;
                if(length>MaxLength) return "Choose up to 24 km of rivers in total.";
            }
        }
        return null;
    }

    // Limit each tangent by the shorter neighbouring chord to prevent a
    // narrowly spaced pair from swinging out across a distant bend.
    public static IEnumerable<RiverPoint> Sample(IReadOnlyList<RiverPoint> path,float step=5)
    {
        if(path.Count==0) yield break;
        yield return path[0];
        V Tangent(int i)
        {
            var a=path[i].Position-path[Math.Max(0,i-1)].Position;
            var b=path[Math.Min(i+1,path.Count-1)].Position-path[i].Position;
            if(i==0) return b;
            if(i==path.Count-1) return a;
            float left=a.Length(),right=b.Length();
            if(Math.Min(left,right)<.001f) return V.Zero;
            return (a/left+b/right)*(.5f*Math.Min(left,right));
        }
        for(int i=1;i<path.Count;i++)
        {
            var a=path[i-1];
            var b=path[i];
            var u=Tangent(i-1);
            var v=Tangent(i);
            int count=Math.Max(4,(int)MathF.Ceiling(V.Distance(a.Position,b.Position)/Math.Max(step,1)));
            for(int j=1;j<count;j++)
            {
                float t=j/(float)count,s=1-t;
                var p=V.Lerp(a.Position,b.Position,t*t*(3-2*t))+t*s*(s*u-t*v);
                yield return new(p.X,p.Y,a.Width*s+b.Width*t);
            }
            yield return b;
        }
    }
}

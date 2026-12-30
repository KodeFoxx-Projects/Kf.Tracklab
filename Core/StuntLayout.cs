using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public static partial class Geometry
{
    // One editable jump on a clear straight. Its ordinary elevation handles
    // are the actual road used by the mesh, contacts, AI, replay and undo.
    internal static Circuit? JumpCopy(Circuit source,Layout plan,int preferred)
    {
        if(!source.Closed || plan.Conflict!=null || source.Points.Count>253 || plan.Pit.Length<2 || plan.Road.Length<2) return null;
        int n=source.Points.Count;
        for(int pass=0;pass<n;pass++)
        {
            int i=(preferred+pass+n)%n;
            var a=source.Points[i];
            var b=source.Points[(i+1)%n];
            if(i==plan.PitSegment || a.WaterBridge || a.Banking!=0 || b.Banking!=0 ||
                a.Width!=b.Width || (a.Width??source.Width)<10 || Math.Abs(a.Elevation-b.Elevation)>.5f) continue;
            var delta=b.Position-a.Position;
            float length=delta.Length();
            if(length<180) continue;
            V axis=delta/length;
            float start=float.PositiveInfinity,end=float.NegativeInfinity;
            foreach(var s in plan.Road)
            {
                if(s.Segment!=i || V.Dot(s.Tangent,axis)<.999999f || s.OnBridge || s.UnderBridge) continue;
                float along=V.Dot(s.Position-a.Position,axis);
                start=Math.Min(start,along);
                end=Math.Max(end,along);
            }
            // Reserve 60 m approach, 60 m flight and 60 m of straight runout.
            if(end-start<180) continue;
            float crest=(start+end)*.5f-20;
            var centre=a.Position+(crest+20)*axis;
            bool Blocked(Sample s) => Math.Abs(V.Dot(s.Position-centre,axis))<90 &&
                Math.Abs(V.Dot(s.Position-centre,new(-axis.Y,axis.X)))<(a.Width??source.Width)*.5f+6;
            if(Array.Exists(plan.Pit,Blocked) || Array.Exists(plan.Road,s=>Blocked(s) &&
                (s.Segment!=i || s.OnBridge || s.UnderBridge || s.Covered || Math.Abs(s.Banking)>1 || Math.Abs(s.Grade)>.02f)) ||
                source.Props?.Exists(p=>PropPlacement.Overlaps(p,centre,axis,180,(a.Width??source.Width)+8))==true) continue;

            var copy=source.Copy();
            Knot Handle(float d,float lift)
            {
                var point=a.Position+d*axis;
                return a with { X=point.X,Y=point.Y,Radius=10,Kerb=KerbMode.None,
                    Elevation=float.Lerp(a.Elevation,b.Elevation,d/length)+lift };
            }
            copy.Points.InsertRange(i+1,[Handle(crest-14,0),Handle(crest,1.1f),Handle(crest+16,0)]);
            if(copy.PitSegment>i) copy.PitSegment+=3;
            var result=Build(copy);
            if(result.Conflict==null && result.Pit.Length>1 && ProfileError(copy,result)==null &&
                Math.Abs(result.Length-plan.Length)<.1f &&
                V.Distance(result.Pit[0].Position,plan.Pit[0].Position)<.25f) return copy;
        }
        return null;
    }
}

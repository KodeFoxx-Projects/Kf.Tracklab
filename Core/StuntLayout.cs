using System;
using System.Collections.Generic;
using V=System.Numerics.Vector2;

namespace TrackLab;

public static partial class Geometry
{
    // One editable jump on a clear straight. Its ordinary elevation handles
    // are the actual road used by the mesh, contacts, AI, replay and undo.
    internal static Circuit? JumpCopy(Circuit source,Layout plan,int preferred,bool withBar=false)
    {
        if(!source.Closed || plan.Conflict!=null || source.Points.Count>253 || plan.Pit.Length<2 || plan.Road.Length<2) return null;
        int n=source.Points.Count;
        for(int pass=0;pass<n;pass++)
        {
            int i=(preferred+pass+n)%n;
            var a=source.Points[i];
            var b=source.Points[(i+1)%n];
            if(i==plan.PitSegment || a.WaterBridge || a.JumpBar || b.JumpBar || a.Banking!=0 || b.Banking!=0 ||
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
            a=RoadPaving.Split(copy,i,a);
            Knot Handle(float d,float lift)
            {
                var point=a.Position+d*axis;
                return a with { X=point.X,Y=point.Y,Radius=10,Kerb=KerbMode.None,
                    Elevation=float.Lerp(a.Elevation,b.Elevation,d/length)+lift };
            }
            copy.Points.InsertRange(i+1,[Handle(crest-14,0),Handle(crest,1.1f) with {JumpBar=withBar},Handle(crest+16,0)]);
            if(copy.PitSegment>i) copy.PitSegment+=3;
            var result=Build(copy);
            if(result.Conflict==null && result.Pit.Length>1 && ProfileError(copy,result)==null &&
                Math.Abs(result.Length-plan.Length)<.1f &&
                V.Distance(result.Pit[0].Position,plan.Pit[0].Position)<.25f) return copy;
        }
        return null;
    }

    // A bar belongs to a crest, never to an arbitrary screen point. Revalidate
    // after edits so moving or flattening the ramp cannot leave a hidden wall.
    static JumpBar[] FitJumpBars(Circuit c,Sample[] road,Sample[] pit)
    {
        if(!c.Closed || road.Length<2 || !c.Points.Exists(p=>p.JumpBar)) return [];
        List<JumpBar> bars=[];
        for(int i=0;i<c.Points.Count;i++)
        {
            var crest=c.Points[i];
            if(!crest.JumpBar) continue;
            var entry=c.Points[(i+c.Points.Count-1)%c.Points.Count];
            var exit=c.Points[(i+1)%c.Points.Count];
            var span=exit.Position-crest.Position;
            if(span.Length()<12 || V.Distance(entry.Position,crest.Position)<10 ||
                crest.Elevation-Math.Max(entry.Elevation,exit.Elevation)<.4f) continue;
            V axis=V.Normalize(span);
            if(V.Dot(V.Normalize(crest.Position-entry.Position),axis)<.99999f) continue;
            V center=crest.Position+8*axis;
            // Leave a bypass on each side. The widest trucks need four metres.
            float width=crest.Width??c.Width;
            if(width<12) continue;
            float half=Math.Min(3,width*.5f-4);
            bool Nearby(Sample s)=>Math.Abs(V.Dot(s.Position-center,axis))<12 &&
                Math.Abs(V.Dot(s.Position-center,Right(axis)))<width*.5f+2;
            if(Array.Exists(pit,Nearby) || Array.Exists(road,s=>Nearby(s) &&
                (s.OnBridge || s.UnderBridge || s.Covered || Math.Abs(s.Banking)>.01f ||
                 s.Width<2*half+8 || V.Dot(s.Tangent,axis)<.99999f)) ||
                c.Props?.Exists(p=>PropPlacement.Overlaps(p,center,axis,24,width+4))==true) continue;
            int index=Array.FindIndex(road,s=>s.Segment==i && V.DistanceSquared(s.Position,center)<9);
            if(index<0) continue;
            var sample=road[index];
            float station=sample.Distance+V.Dot(center-sample.Position,axis);
            var profile=ProfileAt(road,station);
            bars.Add(new(center,axis,half,.14f,profile.grade){BaseHeight=profile.height});
        }
        return bars.ToArray();
    }
}

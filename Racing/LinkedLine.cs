using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Plan in world space. A straight path through a chicane can cross most of
// the track width when expressed as offsets from the winding centreline.
internal static class LinkedLine
{
    const float Link=145, Fade=75, Step=12;

    internal static V[] Plan(Layout layout,V[] source,float halfWidth)
    {
        var groups=CornerGroups.Find(layout);
        float length=layout.Length;
        if(groups.Length==0 || length<2*Link || halfWidth<=1.45f) return source;
        var road=layout.Road;
        int n=road.Length-1;
        var apex=new int[layout.Radii.Length];
        for(int i=n-1;i>=0;i--) apex[road[i].Segment]=i;
        var blend=new float[n];
        var entries=new List<int>();
        float Wrap(float d)=>d<0?d+length:d>=length?d-length:d;
        bool linked=false;
        foreach(var group in groups)
        for(int j=0;j+1<group.Length;j++)
        {
            int first=apex[group[j]],next=apex[group[j+1]];
            float start=road[first].Distance,gap=Wrap(road[next].Distance-start);
            // A 24 m preview spans more than 38 degrees on a radius below
            // 36 m. Keep the dedicated tight chicane and V-line targets
            // there instead of smoothing across the rotation point.
            if(gap is <10 or >Link || Math.Min(layout.Radii[group[j]],layout.Radii[group[j+1]])<Step*3) continue;
            linked=true;
            if(j==0 || Wrap(start-road[apex[group[j-1]]].Distance)>Link) entries.Add(first);
            // Taper both ends so the steering target joins the unmodified
            // approach and following straight without a step at the seam.
            int i=SurfaceMap.Interval(road,Wrap(start-Fade));
            for(int k=0;k<n;k++,i=(i+1)%n)
            {
                float d=Wrap(road[i].Distance-start+Fade);
                if(k>0 && d>gap+2*Fade) break;
                float t=Math.Clamp(Math.Min(d,gap+2*Fade-d)/Fade,0,1);
                blend[i]=Math.Max(blend[i],t*t*(3-2*t));
            }
        }
        if(!linked) return source;

        var path=source;
        var a=new V[n+1];
        var b=new V[n+1];
        for(int pass=0;pass<3;pass++)
        {
            var result=pass==1?b:a;
            V At(float d)=>SurfaceMap.AtDistance(road,Wrap(d),path);
            for(int i=0;i<n;i++)
            {
                var p=path[i];
                if(blend[i]==0) { result[i]=p; continue; }
                float d=road[i].Distance;
                var right=SurfaceMap.Right(road[i].Tangent);
                // The second difference scales with distance squared on a
                // steady bend. Remove that component and damp only the excess
                // change in curvature, using the next 24 m of the route.
                float Bend(float h)=>V.Dot(.5f*(At(d-h)+At(d+h))-p,right);
                float shift=Math.Clamp(.4f*(4*Bend(Step)-Bend(2*Step))/3,-.8f,.8f);
                float offset=V.Dot(p-road[i].Position,right);
                float limit=Math.Max(Math.Abs(offset),SurfaceMap.HalfWidth(road[i],halfWidth)-1.45f);
                float target=Math.Clamp(offset+shift,-limit,limit);
                result[i]=p+right*(blend[i]*(target-offset));
            }
            result[n]=result[0];
            path=result;
        }

        // After an open approach, a tight first bend can leave the line
        // stranded on the outside for the entire turn. Use the spare inside
        // asphalt to shorten that arc, unwinding before the following exit.
        foreach(int i in entries)
        {
            if(layout.Radii[road[i].Segment]>65) continue;
            float centre=road[i].Distance;
            V RoadAt(float d)=>SurfaceMap.AtDistance(road,Wrap(d));
            var bend=RoadAt(centre-42)+RoadAt(centre+42)-2*road[i].Position;
            float side=Math.Sign(V.Dot(bend,SurfaceMap.Right(road[i].Tangent)));
            float offset=V.Dot(path[i]-road[i].Position,SurfaceMap.Right(road[i].Tangent))*side;
            if(side==0 || offset>2) continue;
            float amplitude=Math.Min(8,SurfaceMap.HalfWidth(road[i],halfWidth)-1.25f-offset);
            if(amplitude<=0) continue;
            int j=SurfaceMap.Interval(road,Wrap(centre-90));
            for(int k=0;k<n;k++,j=(j+1)%n)
            {
                float u=MathF.IEEERemainder(road[j].Distance-centre,length)/90;
                if(k>0 && u>=1) break;
                if(Math.Abs(u)>=1) continue;
                var inside=side*SurfaceMap.Right(road[j].Tangent);
                float room=SurfaceMap.HalfWidth(road[j],halfWidth)-1.2f-V.Dot(path[j]-road[j].Position,inside);
                path[j]+=inside*Math.Clamp(amplitude*(1-u*u)*(1-u*u),0,Math.Max(0,room));
            }
        }
        path[n]=path[0];
        return path;
    }
}

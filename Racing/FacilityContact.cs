using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

internal sealed partial class BarrierGrid
{
    // Vertical ground-level faces only. Elevated galleries, painted service
    // marks and the canopy do not obstruct a car passing underneath.
    void Edge(V a,V b)=>Add(new(a,b,BarrierMaterial.Concrete,Deck:-1));
    void Box(V p,V x,V y)
    {
        Edge(p-x-y,p+x-y);
        Edge(p+x-y,p+x+y);
        Edge(p+x+y,p-x+y);
        Edge(p-x+y,p-x-y);
    }

    internal void AddStructures(Circuit track,Layout layout,ClearanceMap map)
    {
        foreach(var prop in layout.Objects)
        {
            if(prop.Kind is not (PropKind.Hangar or PropKind.Tower or PropKind.Tree)) continue;
            V p=new(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle),r=SurfaceMap.Right(f);
            var (width,depth)=PropPlacement.Size(prop);
            // An overlapping decorative prop must not close a racing or pit lane.
            if(!map.Fits(p,f,depth,width)) continue;
            if(prop.Kind==PropKind.Hangar)
                Box(p+f*(depth/152),r*(66*width/136),f*(36.5f*depth/76));
            else
            {
                float radius=prop.Kind==PropKind.Tower?18f/38:.63f/12;
                V Corner(int i)=>p+radius*(r*(width*MathF.Cos(i*MathF.Tau/12))+f*(depth*MathF.Sin(i*MathF.Tau/12)));
                for(int i=0;i<12;i++) Edge(Corner(i),Corner(i+1));
            }
        }

        if(layout.Pit.Length<2) return;
        var mid=TrackEquipment.At(layout.Pit,layout.Pit[^1].Distance*.5f);
        V axis=mid.Tangent,outward=SurfaceMap.Right(axis)*layout.PitSide;
        int bays=map.GarageBays(mid.Position,axis,outward);
        if(bays==0) return;
        // Same odd 12 m bays and 19 m building centre as DrawGarages.
        // Coordinates below are along the pit and out from its centreline.
        V At(float x,float y)=>mid.Position+axis*x+outward*y;
        bool snet=bays>=7 && track.VenueId==Snetterton.Id && !Snetterton.IsInfield(track);
        bool hall=bays>=15 && track.VenueId==Kyalami.Id;
        float end=bays*6, front=hall?10.42f:snet?10.72f:10.5f;
        float rear=snet?27.09f:27.5f;
        float opening=hall?end*6/114:snet?5.38f:5;
        float back=hall?17.77f:17;
        // Snetterton replaces the last two modules with a gap and a
        // freestanding control tower. Keep the gap open on both sides.
        float finish=snet?end-24:end;
        if(snet) Box(At(end-6,19),axis*5.175f,outward*7.2f);
        Edge(At(-end,rear),At(finish,rear));
        Edge(At(-opening,back),At(opening,back));
        for(int s=-1;s<=1;s+=2)
        {
            float outside=s<0?-end:finish;
            Edge(At(outside,front),At(outside,rear));
            Edge(At(s*opening,front),At(s*opening,back));
            Edge(At(s*opening,front),At(s*6,front));
            if(hall) continue;
            Box(At(s*(snet?5.23f:4.85f),snet?10.54f:10.4f),axis*.12f,outward*.16f);
            Box(At(s*3.48f,16),axis*1.415f,outward*.86f);
        }
        for(int i=0;i<(snet?bays-2:bays);i++)
        {
            float x=(i-bays/2)*12;
            if(i!=bays/2)
            {
                float door=hall?11.9f:snet?10.8f:11;
                Edge(At(x-6,door),At(x+6,door));
                for(int s=-1;s<=1;s+=2)
                    Box(At(x+s*5.5f,(front+door)*.5f),axis*.5f,outward*((door-front)*.5f));
            }
            if(i%4!=0)
                Box(At(x+1.05f,33),axis*5.05f,outward*1.35f);
        }
    }

    // These are populated only when the corresponding structure fits
    // and is drawn for this layout. Never reuse another circuit's list.
    bool installed;
    internal void Install(ClearanceMap source,Layout layout)
    {
        if(installed || !source.Matches(layout)) return;
        installed=true;
        foreach(var (p,span,depth) in source.Grandstands)
            if(source.Fits(p,V.Normalize(span),2*span.Length(),2*depth.Length())) Box(p,span,depth);
        foreach(var face in source.Fixtures) Add(face);
    }
}

public sealed partial class HotLap
{
    internal void InstallTrackside(ClearanceMap source)=>_map.Barriers.Install(source,_layout);
}

using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Short, checked drives for the recovery rig. All coordinates are in track metres.</summary>
internal readonly record struct RecoveryPath(V Park,V Forward,V Inward,float Curve,float Arrival,float Departure)
{
    internal readonly record struct Pose(V Point,V Heading);
    // The carrier extends 5.67 m ahead of its pivot. Include the rear
    // overhang, mirrors and a half-metre sweep margin between samples.
    private const float Length=6.2f, Width=2.06f;
    public const float DeckOffset=1.25f;
    internal bool Available => Forward!=default;

    // Signed metres along a circular arc with its tangent through the stop.
    internal Pose At(float travel)
    {
        if(Math.Abs(Curve)<.0001f) return new(Park+Forward*travel,Forward);
        var side=SurfaceMap.Right(Forward);
        var (s,c)=MathF.SinCos(Curve*travel);
        return new(Park+(Forward*s+side*(1-c))/Curve,Forward*c+side*s);
    }

    // Keep the entire bed on the straight until it pulls over. The deck
    // stops alongside the service square, with space for a truck to land.
    internal static Pose PitStop(Sample[] pit,PitBay bay,float travel,float leave,float run=22)
    {
        float approach=Math.Min(run,Math.Max(1,bay.Distance-1));
        float d=bay.Distance-approach*(1-travel)*(1-travel)*(1+.5f*travel);
        V Centre(float metres)
        {
            float t=Math.Clamp((metres-bay.Distance+approach)/Math.Max(1,approach-2),0,1);
            float across=(bay.Offset-3.24f)*t*t*(3-2*t);
            return SurfaceMap.AtDistance(pit,metres)+SurfaceMap.Right(bay.Forward)*bay.Side*across;
        }
        var f=travel>=1?bay.Forward:V.Normalize(Centre(d+.5f)-Centre(d-.5f));
        return new(Centre(d)+f*(1.2f*leave*leave),f);
    }

    // Trace the complete loaded vehicle and sliding tail before dispatch.
    // On a short pit straight, shorten the shot instead of crossing a return
    // wall. Zero means the garage transition must omit the carrier.
    internal static float PitApproach(Layout layout,ClearanceMap map,float trackWidth,PitBay bay)
    {
        if(layout.Pit.Length<2) return 0;
        var obstacles=Nearby(layout,map,trackWidth*.5f,bay.Position);
        foreach(float run in (ReadOnlySpan<float>)[22,16,11,7])
        {
            bool clear=true;
            for(int i=0;i<=108 && clear;i++)
            {
                var (deck,f)=PitStop(layout.Pit,bay,Math.Min(1,i*.01f),Math.Max(0,(i-100)*.125f),run);
                var rig=new Pose(deck+f*DeckOffset,f);
                foreach(var obstacle in obstacles)
                    if(obstacle.Touches(rig,1.81f,5.91f)) { clear=false; break; }
            }
            if(clear) return run;
        }
        return 0;
    }

    private readonly record struct Wall(V A,V B,float Padding)
    {
        // Separating axes of the two rectangle edges and the wall segment.
        internal bool Touches(Pose rig,float halfWidth=Width,float halfLength=Length)
        {
            V a=A-rig.Point,b=B-rig.Point,f=rig.Heading,r=SurfaceMap.Right(f);
            float x=V.Dot(a,r),y=V.Dot(b,r);
            if(Math.Min(x,y)>halfWidth+Padding || Math.Max(x,y)<-halfWidth-Padding) return false;
            x=V.Dot(a,f); y=V.Dot(b,f);
            if(Math.Min(x,y)>halfLength+Padding || Math.Max(x,y)<-halfLength-Padding) return false;
            var n=SurfaceMap.Right(b-a);
            return Math.Abs(V.Dot(n,a))<=(halfLength+Padding)*Math.Abs(V.Dot(n,f))+
                (halfWidth+Padding)*Math.Abs(V.Dot(n,r));
        }

        internal bool BlocksLift(V wreck,V heading,V deck,V forward,float halfWidth,float halfLength)
        {
            if(Separates(wreck,deck)) return true;
            // A corner can already touch the wall. Move straight away first.
            // Once clear, neither the tail nor the rotating nose may re-enter.
            bool free=!Touches(new(wreck,heading),halfWidth,halfLength);
            float turn=MathF.Atan2(V.Dot(forward,SurfaceMap.Right(heading)),V.Dot(forward,heading));
            for(int i=1;i<=16;i++)
            {
                float t=i/16f, s=Math.Clamp((t-.32f)/.64f,0,1);
                var (sin,cos)=MathF.SinCos(turn*s*s*(3-2*s));
                var pose=new Pose(V.Lerp(wreck,deck,t),heading*cos+SurfaceMap.Right(heading)*sin);
                if(!Touches(pose,halfWidth,halfLength)) free=true;
                else if(free || i==16) return true;
            }
            return false;
        }

        internal bool Separates(V a,V b)
        {
            var n=SurfaceMap.Right(B-A);
            if(V.Dot(a-A,n)*V.Dot(b-A,n)>=0) return false;
            n=SurfaceMap.Right(b-a);
            return V.Dot(A-a,n)*V.Dot(B-a,n)<=0;
        }
    }

    // Match the barriers rendered in DrawFacilities and DrawPaddock. Check
    // adjacent stretches too, especially across hairpins and the pit wall.
    private static List<Wall> Nearby(Layout layout,ClearanceMap map,float half,V wreck,int deck=0)
    {
        var walls=new List<Wall>(96);
        var road=layout.Road;
        for(int i=0;i<road.Length-1;i++)
        {
            var a=road[i]; var b=road[i+1];
            if(V.DistanceSquared(a.Position,wreck)>(half+74)*(half+74)) continue;
            for(int side=-1;side<=1;side+=2)
            {
                var face=map.Face(i,side);
                if(deck!=0 && face.Deck==-deck) continue;
                if(face.Material!=BarrierMaterial.Open && V.DistanceSquared(face.A,wreck)<41*41)
                    walls.Add(new(face.A,face.B,face.Material==BarrierMaterial.SteelRail?.25f:.6f));
            }
        }
        foreach(var face in map.Fixtures)
        {
            if(deck!=0 && face.Deck==-deck) continue;
            V edge=face.B-face.A;
            float t=Math.Clamp(V.Dot(wreck-face.A,edge)/Math.Max(.0001f,edge.LengthSquared()),0,1);
            if(V.DistanceSquared(face.A+t*edge,wreck)<41*41)
                walls.Add(new(face.A,face.B,face.Radius));
        }
        foreach(var (centre,span,depth) in map.Grandstands)
        {
            if(V.Distance(wreck,centre)>42+span.Length()+depth.Length()) continue;
            // Fill the stand with five padded segments. This also excludes
            // stopping completely inside a stand after crossing an open verge.
            for(int i=-2;i<=2;i++)
            {
                var row=centre+depth*(.4f*i);
                walls.Add(new(row-span,row+span,.2f*depth.Length()));
            }
        }
        var pit=layout.Pit;
        if(pit.Length<2) return walls;
        var sample=TrackEquipment.At(pit,pit[^1].Distance*.5f);
        var center=sample.Position;
        var axis=sample.Tangent;
        var outwards=SurfaceMap.Right(axis)*layout.PitSide;
        foreach(var wall in map.PitWalls) walls.Add(new(wall.A,wall.B,wall.Radius));
        int bays=map.GarageBays(center,axis,outwards);
        if(bays>0)
        {
            var doors=center+outwards*9.85f;
            var end=axis*(bays*6);
            walls.Add(new(doors-end,doors+end,.55f));
            // GarageBay puts a post and a workbench at each side of the
            // working door. Include their finite width even on low detail.
            for(int sign=-1;sign<=1;sign+=2)
            {
                var pillar=center+outwards*10.4f+axis*(sign*4.85f);
                walls.Add(new(pillar-axis*.12f,pillar+axis*.12f,.16f));
                var bench=center+outwards*16+axis*(sign*3.48f);
                walls.Add(new(bench-axis*1.415f,bench+axis*1.415f,.86f));
            }
        }
        return walls;
    }

    internal static RecoveryPath Plan(Layout layout,ClearanceMap map,float trackWidth,V wreck,
        V heading,float halfWidth,float halfLength,int fleet,int roadIndex=-1)
    {
        var road=SurfaceMap.Project(layout.Road,wreck,roadIndex);
        var walls=Nearby(layout,map,trackWidth*.5f,wreck,layout.Road[road.Index].Deck);
        var pit=SurfaceMap.Project(layout.Pit,wreck);
        bool inPit=Math.Abs(pit.Offset)<Math.Min(Math.Abs(road.Offset),11);
        var location=inPit?pit:road;
        // Different dispatch points can reach an incident from opposite
        // directions. In a pit lane keep the normal direction of travel.
        int direction=!inPit && (fleet&1)!=0?-1:1;
        var tangent=location.Forward*direction;
        int towardCenter=location.Offset>0?-1:1;
        float wanted=14+fleet*1.45f;
        var before=layout.Road[Math.Max(0,road.Index-4)].Tangent;
        var after=layout.Road[Math.Min(layout.Road.Length-1,road.Index+4)].Tangent;
        float turn=inPit?0:Math.Clamp(V.Dot(after-before,SurfaceMap.Right(tangent))/16,-.062f,.062f);

        bool Clear(Pose rig)
        {
            foreach(var wall in walls) if(wall.Touches(rig)) return false;
            var relative=wreck-rig.Point;
            float facing=Math.Abs(V.Dot(rig.Heading,heading));
            float sideways=Math.Abs(V.Dot(SurfaceMap.Right(rig.Heading),heading));
            return Math.Abs(V.Dot(relative,rig.Heading))>Length+facing*halfLength+sideways*halfWidth ||
                Math.Abs(V.Dot(relative,SurfaceMap.Right(rig.Heading)))>Width+sideways*halfLength+facing*halfWidth;
        }
        RecoveryPath best=default;
        float score=0;
        ReadOnlySpan<float> angles=[0,.18f,-.18f,.39f,-.39f,.68f,-.68f,1.08f,-1.08f,1.57f];
        // A vehicle can come to rest facing a return wall. Try a wider
        // pickup before accepting a truncated approach through the bend.
        for(int extension=0;extension<=1;++extension)
        foreach(float yaw in angles)
        {
            var (sin,cos)=MathF.SinCos(yaw);
            var f=tangent*cos+SurfaceMap.Right(tangent)*sin;
            for(int sign=1;sign>=-1;sign-=2)
            {
                var inside=SurfaceMap.Right(f)*(towardCenter*sign*direction);
                float spread=halfLength*Math.Abs(V.Dot(inside,heading))+halfWidth*Math.Abs(V.Dot(f,heading));
                float reach=Math.Min(6.32f,Math.Max(4.1f+.18f*fleet,spread+2.44f)+extension*1.5f);
                var deck=wreck+inside*reach;
                var stop=new Pose(deck+f*DeckOffset,f);
                if(!Clear(stop) || walls.Exists(w=>w.BlocksLift(wreck,heading,deck,f,halfWidth,halfLength))) continue;
                // Prefer a line parallel to the circuit. A splayed approach
                // or a shorter run is better than clipping a bend or a fence.
                ReadOnlySpan<float> curves=[turn*direction,0,.033f,-.033f,.06f,-.06f];
                foreach(float curvature in curves)
                {
                    var route=new RecoveryPath(stop.Point,f,inside,curvature,0,0);
                    float Run(float direction,float max)
                    {
                        float d=0;
                        while(d<max)
                        {
                            float next=Math.Min(max,d+.65f);
                            if(!Clear(route.At(next*direction))) break;
                            d=next;
                        }
                        return d;
                    }
                    float arrival=Run(-1,wanted),departure=Run(1,10);
                    float quality=Math.Min(arrival,departure)*2+arrival+departure-6*Math.Abs(yaw);
                    if(Math.Min(arrival,departure)>=2) quality+=40;
                    if(quality>score)
                    {
                        best=route with { Arrival=arrival,Departure=departure };
                        score=quality;
                    }
                    if(arrival==wanted && departure==10) return best;
                }
            }
        }
        return best;
    }
}

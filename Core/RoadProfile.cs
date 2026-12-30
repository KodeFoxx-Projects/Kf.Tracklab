using System;
using System.Collections.Generic;
using System.Numerics;

namespace TrackLab;

public static partial class Geometry
{
    internal const string PitBankAdvice="Move pit entry and exit to flatter sections.";

    // Match the fastest fitted fillet: .30 degrees per metre over half the
    // arc, times smoothstep's 1.5 peak slope. Check the pit's own distance
    // too, since its apron can flatten much faster than the main circuit.
    static bool AbruptBank(Sample a,Sample b) =>
        Math.Abs(a.Banking-b.Banking)>.9f*(b.Distance-a.Distance)+.001f;

    // The automatic layout still uses the original straight. Explicit anchors
    // are measured from knot zero, so a change of timing line cannot move a bay.
    public static string? ProfileError(Circuit c,Layout layout)
    {
        int bars=0;
        foreach(var knot in c.Points) if(knot.JumpBar) bars++;
        if(bars!=layout.JumpBars.Length)
            return "Keep the jump bar on a straight crest at least 12 m wide, or remove it.";
        if(c.StartDistance is { } start && (!c.Closed || !(start>=0 && start<layout.Length)))
            return "Place the timing line on the closed circuit.";
        if(c.PitEntryDistance.HasValue || c.PitExitDistance.HasValue)
        {
            if(!c.Closed || c.PitEntryDistance==null || c.PitExitDistance==null)
                return "Place both pit entry and exit on the closed circuit.";
            if(layout.Conflict is { Kind: ConflictKind.PitBank }) return PitBankAdvice;
            if(layout.Pit.Length<2 || layout.Conflict is { Kind: ConflictKind.PitLane or ConflictKind.ShortPit })
                return "Leave at least 72 m between pit entry and exit and keep the lane clear.";
        }
        bool tapered=c.Points.Exists(p=>p.Width.HasValue);
        if(tapered && layout.Intersects) return "The selected widths leave too little clearance.";
        if(tapered || c.Points.Exists(p=>p.Banking!=0))
        {
            for(int i=1;i<layout.Road.Length;i++)
            {
                var a=layout.Road[i-1];
                var b=layout.Road[i];
                float span=b.Distance-a.Distance;
                if(AbruptBank(a,b))
                    return "Allow a longer run for the change in banking.";
                // A maximum 1:6 taper per edge. Short fillets can otherwise
                // consume the entire shoulder in a single mesh interval.
                if(tapered && Math.Abs(a.Width-b.Width)>span/3+.001f)
                    return "Allow a longer run for the change in road width.";
            }
        }
        return null;
    }

    /// <summary>Signed plan offset of a custom pit lane, or null outside its two merges.</summary>
    public static float? PitOffset(Layout layout,float roadDistance)
    {
        if(layout.PitEntryDistance is not { } entry || layout.PitExitDistance is not { } exit ||
            layout.Pit.Length<2 || layout.Length<=0) return null;
        float distance=(roadDistance-entry)%layout.Length;
        if(distance<0) distance+=layout.Length;
        float span=exit-entry;
        if(span<0) span+=layout.Length;
        if(distance>span) return null;
        return PitOffset(distance,span,layout.PitSide,WidthAt(layout,roadDistance)*.5f);
    }

    static float PitOffset(float distance,float span,int side,float half)
    {
        float ramp=Math.Clamp(.3f*span,24.5f,95);
        float t=Math.Clamp(Math.Min(distance,span-distance)/ramp,0,1);
        return side*Math.Max(Math.Min(28,.17f*span),half+9)*t*t*(3-2*t);
    }

    static Sample[] FollowRoad(Sample[] road,float entry,float exit,int side,float step,out TrackConflict? problem)
    {
        problem=null;
        float lap=road[^1].Distance;
        float length=exit-entry;
        if(length<0) length+=lap;
        if(!(entry>=0 && entry<lap && exit>=0 && exit<lap && length>=MinPitStraight && length<=lap-2*MinPitStraight))
        {
            problem=new(ConflictKind.ShortPit,road[0].Segment,road[0].Position,road[^1].Segment,road[^1].Position);
            return [];
        }
        int count=(int)MathF.Ceiling(1.5f*length/step);
        var pit=new Sample[count+1];
        int index=0;
        float previous=0;
        for(int i=0;i<=count;i++)
        {
            float travelled=length*((float)i/count);
            float station=i==count?exit:(entry+travelled)%lap;
            if(station<previous) index=0;
            previous=station;
            while(index+2<road.Length && road[index+1].Distance<=station) ++index;
            var a=road[index];
            var b=road[index+1];
            float u=(station-a.Distance)/Math.Max(.00001f,b.Distance-a.Distance);
            var along=Vector2.Normalize(Vector2.Lerp(a.Tangent,b.Tangent,u));
            float half=float.Lerp(a.Width,b.Width,u)*.5f;
            float offset=PitOffset(travelled,length,side,half);
            var centre=Vector2.Lerp(a.Position,b.Position,u);
            var p=centre+Right(along)*offset;
            float distance=i==0?0:pit[i-1].Distance+Vector2.Distance(p,pit[i-1].Position);
            // Match the roadway through the merge, then ease the slope out
            // over the apron rather than projecting a steep bank into the box.
            float apron=Math.Clamp(Math.Abs(offset)-half,0,4);
            float bank=float.Lerp(a.Banking,b.Banking,u);
            float roll=MathF.Tan(bank*(MathF.PI/180));
            float height=float.Lerp(a.Height,b.Height,u)-side*roll*(Math.Min(Math.Abs(offset),half)+apron*(1-apron/8));
            float tilt=apron==0?bank:MathF.Atan(roll*(1-apron/4))*(180/MathF.PI);
            pit[i]=new(p,along,distance,a.Segment,false,false) { Height=height, Banking=tilt, Grade=float.Lerp(a.Grade,b.Grade,u) };
            if(a.OnBridge || a.UnderBridge || i>0 && Vector2.Dot(p-pit[i-1].Position,along)<=0)
            {
                problem=new(ConflictKind.PitLane,a.Segment,p,b.Segment,centre);
                return [];
            }
            if(i>0 && AbruptBank(pit[i-1],pit[i]))
            {
                problem=new(ConflictKind.PitBank,a.Segment,p,b.Segment,centre);
                return [];
            }
        }
        for(int i=1;i<count;i++)
        {
            var a=pit[i-1];
            var b=pit[i+1];
            pit[i]=pit[i] with { Tangent=Vector2.Normalize(b.Position-a.Position),
                Grade=(b.Height-a.Height)/(b.Distance-a.Distance) };
        }
        problem=LaneClearance(road,pit,entry,exit);
        return pit;
    }

    static TrackConflict? LaneClearance(Sample[] road,Sample[] pit,float entry,float exit)
    {
        // Check remote roads, including a parallel return that is close in
        // plan but unrelated to either merge. Also reject self-crossing lanes.
        const int cell=16;
        static int Tile(float axis)=>(int)MathF.Floor(axis/cell);
        var tiles=new Dictionary<(int,int),List<int>>();
        TrackConflict? Check(Sample p,float radius,bool lane)
        {
            for(int x=Tile(p.Position.X-radius);x<=Tile(p.Position.X+radius);x++)
            for(int y=Tile(p.Position.Y-radius);y<=Tile(p.Position.Y+radius);y++)
            {
                if(!tiles.TryGetValue((x,y),out var indices)) continue;
                foreach(int i in indices)
                {
                    var q=pit[i];
                    if(lane && p.Distance-q.Distance<MathF.PI*radius*.5f) continue;
                    if(Vector2.DistanceSquared(p.Position,q.Position)<radius*radius)
                        return new(ConflictKind.PitLane,p.Segment,p.Position,q.Segment,q.Position);
                }
            }
            return null;
        }
        for(int i=0;i<pit.Length;i++)
        {
            var p=pit[i];
            if(Check(p,8,true) is { } conflict) return conflict;
            var key=(Tile(p.Position.X),Tile(p.Position.Y));
            if(!tiles.TryGetValue(key,out var indices)) tiles[key]=indices=[];
            indices.Add(i);
        }
        float lap=road[^1].Distance;
        foreach(var p in road)
        {
            float from=(p.Distance-entry+lap)%lap;
            float span=(exit-entry+lap)%lap;
            float clearance=p.Width*.5f+4;
            if(from<=span+clearance*2 || lap-from<=clearance*2) continue;
            if(Check(p,clearance,false) is { } conflict) return conflict;
        }
        return null;
    }
}

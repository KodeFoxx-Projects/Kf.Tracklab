using System;
using System.Collections.Generic;

namespace TrackLab;

/// <summary>Lake crossings mark only the upper road. No fake lower samples
/// are added to the AI line, collision search, or banked road profile.</summary>
public static class WaterBridge
{
    static IEnumerable<LandRecipe.Basin> Lakes(Circuit c)
    {
        if(c.Props==null) yield break;
        foreach(var prop in c.Props)
            if(PropPlacement.IsWater(prop.Kind)) yield return new(c,prop);
    }

    static bool HasSpan(Circuit c,int segment)=>segment>=0 && segment<c.Points.Count-(c.Closed?0:1);

    public static bool Crosses(Circuit c,int segment)
    {
        if(!HasSpan(c,segment) || c.Props==null) return false;
        var road=Geometry.Build(c).Road;
        foreach(var lake in Lakes(c))
            if(Array.Exists(road,s=>s.Segment==segment && lake.CrossedBy(s))) return true;
        return false;
    }

    public static bool TryBuild(Circuit c,int segment,out Circuit result,out string error)
    {
        result=c;
        error="Select a span that crosses a lake or pond";
        if(!HasSpan(c,segment) || c.Props==null) return false;
        int next=(segment+1)%c.Points.Count;
        var a=c.Points[segment];
        var b=c.Points[next];
        float target=float.NegativeInfinity;
        var original=Geometry.Build(c);
        foreach(var lake in Lakes(c))
        {
            if(!Array.Exists(original.Road,s=>s.Segment==segment && lake.CrossedBy(s))) continue;
            float margin=Math.Max(a.Width??c.Width,b.Width??c.Width)*.5f+16;
            if(lake.Covers(a.Position,margin) || lake.Covers(b.Position,margin))
            {
                error="Move both bridge ends onto dry land or shrink the lake";
                return false;
            }
            target=Math.Max(target,lake.Level+Geometry.BridgeClearance+2);
        }
        if(!float.IsFinite(target)) return false;
        var candidate=c.Copy();
        candidate.Points[segment]=a with {WaterBridge=true,Elevation=Math.Max(a.Elevation,target)};
        candidate.Points[next]=b with {Elevation=Math.Max(b.Elevation,target)};
        var layout=Geometry.Build(candidate);
        if(layout.Conflict is {} conflict && !(conflict.Kind==ConflictKind.WaterSpan && conflict.First!=segment))
        {
            error=conflict.Kind==ConflictKind.PitLane ? "Move the pit lane off the lake" :
                "Check the crossing and raise both bridge ends for clearance";
            return false;
        }
        int previous=(segment+c.Points.Count-1)%c.Points.Count;
        if(Array.Exists(layout.Road,s=>(s.Segment==segment || s.Segment==next ||
            (segment>0 || c.Closed) && s.Segment==previous) && Math.Abs(s.Grade)>.15f))
        {
            error="Bridge ramp too steep. Lengthen the approaches or raise nearby points";
            return false;
        }
        if(!Array.Exists(layout.Road,s=>s.OnBridge && s.Segment==segment)) return false;
        result=candidate;
        error="";
        return true;
    }

    internal static TrackConflict? Apply(Circuit c,Sample[] road,ref bool bridge)
    {
        // More than one span can need attention. Keep the valid upper decks
        // while the editor offers the next unresolved crossing.
        TrackConflict? pending=null;
        foreach(var lake in Lakes(c))
        {
            for(int i=0;i<road.Length;i++)
            {
                var s=road[i];
                if(!c.Points[s.Segment].WaterBridge)
                {
                    if(c.Land!=null && pending==null && !s.OnBridge && lake.CrossedBy(s))
                    {
                        int end=(s.Segment+1)%c.Points.Count;
                        pending=new(ConflictKind.WaterSpan,s.Segment,s.Position,end,c.Points[end].Position);
                    }
                    continue;
                }
                float margin=s.Width*.5f+Geometry.BridgeShoulder;
                if(!lake.Covers(s.Position,margin+10)) continue;
                float edge=s.Height-MathF.Abs(MathF.Tan(s.Banking*(MathF.PI/180)))*margin;
                int next=(s.Segment+1)%c.Points.Count;
                if(s.UnderBridge || edge<lake.Level+Geometry.BridgeClearance ||
                    lake.Covers(c.Points[s.Segment].Position,margin+10) ||
                    lake.Covers(c.Points[next].Position,margin+10))
                    return new(ConflictKind.WaterSpan,s.Segment,s.Position,next,c.Points[next].Position);
                road[i]=s with {OnBridge=true};
                bridge=true;
            }
        }
        return pending;
    }

    internal static TrackConflict? PitConflict(Circuit c,Sample[] pit,int segment)
    {
        // Legacy decorative water simply clips away at the pit as before.
        if(c.Props==null || c.Land==null && !c.Points.Exists(k=>k.WaterBridge)) return null;
        foreach(var lake in Lakes(c))
            foreach(var s in pit)
                if(lake.Covers(s.Position,12))
                    return new(ConflictKind.PitLane,segment,s.Position,segment,s.Position);
        return null;
    }
}

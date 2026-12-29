using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Lake crossings mark only the upper road. No fake lower samples
/// are added to the AI line, collision search, or banked road profile.</summary>
public static class WaterBridge
{
    const float MaxBridgeElevation = 120f;
    const float TargetRampGrade = .115f;

    static IEnumerable<LandRecipe.Basin> Lakes(Circuit c)
    {
        if(c.Props==null) yield break;
        foreach(var prop in c.Props)
            if(prop.Valid() && PropPlacement.IsWater(prop.Kind)) yield return new(c,prop);
    }

    static bool HasSpan(Circuit c,int segment)=>segment>=0 && segment<c.Points.Count-(c.Closed?0:1);

    static bool ChordCrosses(LandRecipe.Basin lake,V a,V b,float width)
    {
        V delta=b-a;
        float length=delta.Length();
        if(length<1e-3f) return lake.Wet(a);
        V tangent=delta/length;
        V side=new V(-tangent.Y,tangent.X)*(width*.5f);
        int steps=Math.Max(4,(int)MathF.Ceiling(length/8f));
        for(int i=0;i<=steps;i++)
        {
            V p=V.Lerp(a,b,i/(float)steps);
            if(lake.Wet(p) || lake.Wet(p-side) || lake.Wet(p+side)) return true;
        }
        return false;
    }

    public static bool CrossesLine(Circuit c,V a,V b,float width,out string? warning)
    {
        warning=null;
        if(c.Props==null) return false;
        bool crossed=false;
        float margin=width*.5f+16f;
        foreach(var lake in Lakes(c))
        {
            if(!ChordCrosses(lake,a,b,width)) continue;
            crossed=true;
            if(lake.Covers(a,margin)) { warning="Start point is too close to water · Move onto dry shore"; return true; }
            if(lake.Covers(b,margin)) { warning="Landing point is too close to water · Move further onto dry shore"; return true; }
        }
        return crossed;
    }

    public static bool Crosses(Circuit c,int segment)
    {
        if(!HasSpan(c,segment) || c.Props==null) return false;
        int next=(segment+1)%c.Points.Count;
        var a=c.Points[segment];
        var b=c.Points[next];
        float width=Math.Max(a.Width??c.Width,b.Width??c.Width);
        var road=Geometry.Build(c).Road;
        foreach(var lake in Lakes(c))
            if(Array.Exists(road,s=>s.Segment==segment && lake.CrossedBy(s)) ||
               ChordCrosses(lake,a.Position,b.Position,width))
                return true;
        return false;
    }

    public static bool TryBuild(Circuit c,int segment,out Circuit result,out string error) =>
        TryBuild(c,segment,out result,out error,out _);

    public static bool TryBuild(Circuit c,int segment,out Circuit result,out string error,out int adjustedPoints)
    {
        result=c;
        adjustedPoints=0;
        error="Select a span that crosses a lake or pond";
        if(!HasSpan(c,segment) || c.Props==null) return false;
        int count=c.Points.Count;
        int next=(segment+1)%count;
        var a=c.Points[segment];
        var b=c.Points[next];
        float spanWidth=Math.Max(a.Width??c.Width,b.Width??c.Width);
        float margin=spanWidth*.5f+16f;
        float maxBank=Math.Max(Math.Abs(a.Banking),Math.Abs(b.Banking));
        float bankDrop=MathF.Tan(maxBank*(MathF.PI/180f))*(spanWidth*.5f+Geometry.BridgeShoulder);
        float target=float.NegativeInfinity;
        var original=Geometry.Build(c);
        foreach(var lake in Lakes(c))
        {
            if(!Array.Exists(original.Road,s=>s.Segment==segment && lake.CrossedBy(s)) &&
               !ChordCrosses(lake,a.Position,b.Position,spanWidth)) continue;
            if(lake.Covers(a.Position,margin))
            {
                error=$"Move point {segment+1:00} onto dry land further from the shore";
                return false;
            }
            if(lake.Covers(b.Position,margin))
            {
                error=$"Move point {next+1:00} onto dry land further from the shore";
                return false;
            }
            target=Math.Max(target,lake.Level+Geometry.BridgeClearance+2f+bankDrop);
        }
        if(!float.IsFinite(target)) return false;
        target=MathF.Ceiling(target*2f)*.5f;
        if(target>MaxBridgeElevation)
        {
            error="Bridge deck exceeds maximum elevation · Lower the terrain or choose another crossing";
            return false;
        }
        var candidate=c.Copy();
        // Preserve any higher existing road elevation while guaranteeing clearance.
        float elevA=Math.Max(a.Elevation,target);
        float elevB=Math.Max(b.Elevation,target);
        candidate.Points[segment]=a with {WaterBridge=true,Elevation=elevA};
        candidate.Points[next]=b with {Elevation=elevB};
        var touched=new HashSet<int>();
        if(elevA>a.Elevation || !a.WaterBridge) touched.Add(segment);
        if(elevB>b.Elevation) touched.Add(next);

        // Ease adjacent approaches smoothly so repairing a low deck or short bank
        // does not force manual elevation edits across neighbouring points.
        void EaseChain(int startIdx,int step)
        {
            int cur=startIdx;
            for(int hop=0;hop<3;hop++)
            {
                int prev=cur+step;
                if(c.Closed) prev=(prev+count)%count;
                else if(prev<0 || prev>=count) break;
                if(prev==segment || prev==next) break;
                float run=V.Distance(candidate.Points[cur].Position,candidate.Points[prev].Position);
                if(run<1f) break;
                float need=candidate.Points[cur].Elevation-TargetRampGrade*run;
                need=MathF.Ceiling(need*2f)*.5f;
                if(need<=candidate.Points[prev].Elevation) break;
                if(need>MaxBridgeElevation) break;
                candidate.Points[prev]=candidate.Points[prev] with {Elevation=need};
                touched.Add(prev);
                cur=prev;
            }
        }
        EaseChain(segment,-1);
        EaseChain(next,1);

        // One refinement pass if corner fillet smoothing leaves a steep approach edge.
        var layout=Geometry.Build(candidate);
        for(int pass=0;pass<2;pass++)
        {
            bool nudged=false;
            for(int i=0;i<layout.Road.Length;i++)
            {
                var s=layout.Road[i];
                if(Math.Abs(s.Grade)<=.148f) continue;
                int s0=s.Segment, s1=(s0+1)%count;
                if(s0==segment && s1==next) continue;
                if(!touched.Contains(s0) && !touched.Contains(s1)) continue;
                int low=candidate.Points[s0].Elevation<candidate.Points[s1].Elevation?s0:s1;
                if(low==segment || low==next) continue;
                float high=Math.Max(candidate.Points[s0].Elevation,candidate.Points[s1].Elevation);
                float nextElev=Math.Min(high,candidate.Points[low].Elevation+1.5f);
                if(nextElev<=candidate.Points[low].Elevation || nextElev>MaxBridgeElevation) continue;
                candidate.Points[low]=candidate.Points[low] with {Elevation=nextElev};
                touched.Add(low);
                nudged=true;
            }
            if(!nudged) break;
            EaseChain(segment,-1);
            EaseChain(next,1);
            layout=Geometry.Build(candidate);
        }

        if(layout.Conflict is {} conflict && !(conflict.Kind==ConflictKind.WaterSpan && conflict.First!=segment))
        {
            error=conflict.Kind switch {
                ConflictKind.PitLane => "Move the pit lane off the lake",
                ConflictKind.PitBank => Geometry.PitBankAdvice,
                ConflictKind.Overlap => "Raised approach overlaps another road · Adjust crossing clearance",
                ConflictKind.FoldedCorner => "Corner too tight near the crossing · Open the turn or lengthen the bank",
                _ => "Check both bridge ends are on dry land with 6 m clearance above water"
            };
            return false;
        }
        int previous=(segment+count-1)%count;
        if(Array.Exists(layout.Road,s=>(s.Segment==segment || s.Segment==next ||
            (segment>0 || c.Closed) && s.Segment==previous || touched.Contains(s.Segment)) && Math.Abs(s.Grade)>.15f))
        {
            error="Bridge ramp too steep · Lengthen the approaches or move bridge ends back from the shore";
            return false;
        }
        if(!Array.Exists(layout.Road,s=>s.OnBridge && s.Segment==segment))
        {
            error="Check both bridge ends are on dry land and clear of the water";
            return false;
        }
        adjustedPoints=touched.Count;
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

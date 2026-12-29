using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace TrackLab;

internal static partial class HardPush
{
    // Test the driver's actual positions, including combinations where a
    // slower first apex is repaid at the exit. Never replay human velocity.
    static Result ChaseSearch(Circuit circuit, Layout layout, RaceLine guide, Setup start,
        CancellationToken cancel, Action<Progress>? report, SortedDictionary<int,CornerPass> source)
    {
        var choices=start.Lines.Choices;
        var baseline=RunPair(circuit,layout,guide,start,cancel,choices);
        float half=Vehicle.For(start.Lines.Car).TrackLimit(SurfaceMap.MaxHalfWidth(layout,circuit.Width*.5f));
        var turns=source.Where(p=>layout.TurnNumber(p.Key)>0 && p.Value.Valid(half))
            .OrderBy(p=>layout.TurnNumber(p.Key)).ToArray();
        if(!baseline.Clean || turns.Length==0) return new(baseline,baseline,[],0,0,0);
        var winner=baseline;
        var best=new SortedDictionary<int,CornerPass>();
        int tried=0,invalid=0,linked=0;
        void Try(SortedDictionary<int,CornerPass> candidate)
        {
            if(tried>=LineBudget || candidate.Count==0) return;
            var pair=RunPair(circuit,layout,guide,start,cancel,choices,chase:candidate);
            tried++;
            if(candidate.Count>1) linked++;
            if(!pair.Clean) invalid++;
            else if(pair.Improves(winner)) { best=candidate; winner=pair; }
            report?.Invoke(new(tried,winner.Best));
            cancel.ThrowIfCancellationRequested();
        }
        // The entire clean portion, then shorter sequences, then single
        // additions/removals. A failed group never discards its good turns.
        Try(new(turns.ToDictionary()));
        // A poor turn elsewhere can sink the full lap. Give each complete
        // section a trial together before breaking it into pairs and singles.
        foreach(var group in CornerGroups.Find(layout))
        {
            if(tried>=LineBudget/2) break;
            if(group.Length<3 || group.Length==turns.Length || group.All(best.ContainsKey)) continue;
            var candidate=new SortedDictionary<int,CornerPass>(best);
            foreach(int k in group)
                if(source.TryGetValue(k,out var pass) && pass.Valid(half)) candidate[k]=pass;
            if(group.All(candidate.ContainsKey)) Try(candidate);
        }
        for(int i=0;i<turns.Length-1 && tried<LineBudget/2;i++)
        {
            if(layout.TurnNumber(turns[i+1].Key)!=layout.TurnNumber(turns[i].Key)+1) continue;
            if(best.ContainsKey(turns[i].Key) && best.ContainsKey(turns[i+1].Key)) continue;
            Try(new(best){[turns[i].Key]=turns[i].Value,[turns[i+1].Key]=turns[i+1].Value});
        }
        foreach(var (k,pass) in turns)
        {
            if(tried>=LineBudget || turns.Length==1) break;
            var next=new SortedDictionary<int,CornerPass>(best);
            if(!next.Remove(k)) next.Add(k,pass);
            Try(next);
        }
        return new(baseline,winner,[],tried,invalid,linked){Chase=best};
    }
}

public sealed partial class HotLap
{
    SortedDictionary<int,CornerPass>? _chase;
    internal void SetChase(SortedDictionary<int,CornerPass>? passes)
    {
        if(ReferenceEquals(_chase,passes)) return;
        _chase=passes;
        _linesChanged=true;
    }

    // Apply the same bounded steering targets in private trials and live laps.
    // Braking is recalculated by PlannedTrajectory after blending.
    void BlendChase(Vector2[] line)
    {
        if(_chase==null) return;
        var road=_layout.Road;
        int n=road.Length-1;
        var sum=new float[n];
        var weight=new float[n];
        foreach(var (k,pass) in _chase)
        {
            float apex=Array.Find(road,p=>p.Segment==k).Distance;
            float reach=LineCoach.Reach(_layout,k);
            for(int i=0;i<n;i++)
            {
                float x=MathF.IEEERemainder(road[i].Distance-apex,_layout.Length)/reach;
                if(Math.Abs(x)>=1) continue;
                float u=(x+1)*(.5f*CornerPass.Steps);
                int j=Math.Min((int)u,CornerPass.Steps-1);
                float t=u-j, b=1-t;
                var a=pass.Offsets;
                float offset=(b*b*b*a[Math.Max(0,j-1)]+(4-6*t*t+3*t*t*t)*a[j]+
                    (4-6*b*b+3*b*b*b)*a[j+1]+t*t*t*a[Math.Min(CornerPass.Steps,j+2)])/6;
                float w=(1-x*x)*(1-x*x);
                sum[i]+=w*offset;
                weight[i]+=w;
            }
        }
        for(int i=0;i<n;i++)
        {
            if(weight[i]<=0) continue;
            float limit=LineLimit(i);
            var right=SurfaceMap.Right(road[i].Tangent);
            float original=Vector2.Dot(line[i]-road[i].Position,right);
            float delta=Math.Clamp(sum[i]/weight[i]-original,-4,4);
            line[i]=road[i].Position+right*Math.Clamp(original+delta*.9f*Math.Min(1,weight[i]),-limit,limit);
        }
        line[n]=line[0];
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace TrackLab;

// Browser rows are independent of record eligibility. Only the original gates
// can award an official lap. A complete practice run may still be compared.
internal sealed class ReviewLap(int stint,LapResult result,ReadOnlyMemory<TracePoint> trace)
{
    internal int Stint {get;}=stint;
    internal LapResult Lap {get;}=result;
    internal ReadOnlyMemory<TracePoint> Trace {get;set;}=trace;
    internal string Driver=>Lap.Driver switch { "Manual"=>"You","AI"=>"AI","Assisted"=>"Shared",_=>"—" };
    internal string Tyre {get;}=result.Tyre??(trace.IsEmpty?null:trace.Span[0].Compound)??"—";
    internal string Weather {get;}=result.Weather??(trace.IsEmpty?"":trace.Span[0].Rainfall switch {
        null=>"", >.65f=>"Heavy rain", >0=>"Rain", _=>trace.Span[0].LocalWater>.1f?"Damp":"Dry" });
    internal string Status=>Lap.Status??(Driver=="Shared"?"Shared":Lap.Valid?"Timed":
        Lap.Timing is {Flying:false}?(Lap.Number==0?"Out lap":"Warm-up"):
        Lap.Timing==null && Lap.S1<=0?"Partial":"Untimed");
    internal float Time(int i)=>i switch {
        1=>Lap.S1,2=>Lap.S2,3=>Lap.S3,
        _ when Lap.Valid=>Lap.Seconds,
        _ when Lap.S1>0 && Lap.S2>0 && Lap.S3>0 && Lap.Timing is not {Flying:false}=>Lap.S1+Lap.S2+Lap.S3,
        _=>0 };
    internal float Progress=>Lap.Progress??(Trace.IsEmpty?0:Trace.Span[^1].Metres);
    internal string Key=>$"S{Stint}  L{Lap.Number}";
}

internal sealed class LapReview
{
    // Keep every timing row. Retain up to 3h20 of recent live samples plus
    // both pinned laps. Saved history uses slices of its existing arrays.
    internal const int PerLap=12_000;
    const int Budget=120_000;
    readonly List<TracePoint> samples=new();
    readonly List<ReviewLap> rows=new();
    int retained,oldest;
    bool snapshot,pinned;
    internal int Stint {get;private set;}=1;
    internal IReadOnlyList<ReviewLap> Rows=>rows;
    internal int A {get;private set;}=-1;
    internal int B {get;private set;}=-1;
    internal ReviewLap? Left=>A<0?null:rows[A];
    internal ReviewLap? Right=>B<0?null:rows[B];
    internal void Sample(in TracePoint point)
    {
        if(samples.Count<PerLap) samples.Add(point);
    }
    internal void NextStint()=>Stint++;
    internal void Add(LapResult lap,bool current=false)
    {
        var row=new ReviewLap(Stint,lap,samples.ToArray());
        if(snapshot) rows[^1]=row;
        else rows.Add(row);
        snapshot=current;
        if(current) return;
        retained+=samples.Count;
        samples.Clear();
        while(retained>Budget && oldest<rows.Count)
        {
            var old=rows[oldest++];
            retained-=old.Trace.Length;
            if(old!=Left && old!=Right) old.Trace=default;
        }
    }

    internal static LapReview FromHistory(RunDetails run,Dictionary<int,ReadOnlyMemory<TracePoint>> groups)
    {
        var result=new LapReview();
        var times=new Dictionary<int,LapResult>();
        foreach(var lap in run.Laps) times[lap.Number]=lap;
        foreach(int n in groups.Keys.Union(times.Keys).Order())
        {
            var points=groups.GetValueOrDefault(n);
            if(!times.TryGetValue(n,out var lap))
            {
                int owners=0;
                foreach(ref readonly var p in points.Span) owners|=p.AI?1:2;
                lap=new(n,owners==1?"AI":owners==2?"Manual":"Assisted",0,false,0,0,0){Status="Partial"};
            }
            if(lap.Status==null && run.Info.Plan?.StartsWith("Changing weather",StringComparison.Ordinal)==true)
                lap=lap with {Status="Weather"};
            result.Stint=Math.Max(result.Stint,lap.Stint??1);
            result.rows.Add(new(result.Stint,lap,points));
        }
        result.Reset();
        return result;
    }

    internal void Reset()
    {
        int oldA=A,oldB=B;
        pinned=false;
        // Prefer valid solo laps, then completed observations, then the
        // latest partial. A solo run can compare two laps by the same driver.
        int Pick(string? driver,int skip=-1)=>Enumerable.Range(0,rows.Count)
            .Where(i=>i!=skip && (driver==null || rows[i].Driver==driver))
            .OrderByDescending(i=>rows[i].Lap.Valid)
            .ThenBy(i=>rows[i].Time(0)>0?rows[i].Time(0):float.MaxValue)
            .ThenByDescending(i=>i).FirstOrDefault(-1);
        A=Pick("You");
        B=Pick("AI");
        if(A<0) { A=B<0?Pick(null):B; B=-1; }
        if(B<0) B=Pick(null,A);
        Unpin(oldA);
        Unpin(oldB);
    }
    internal void EnsureSelection()
    {
        if(!pinned || B<0 && rows.Count>1) Reset();
    }
    void Unpin(int index)
    {
        if(index>=0 && index<oldest && index!=A && index!=B) rows[index].Trace=default;
    }
    internal void Swap()
    {
        if(B<0) return;
        pinned=true;
        (A,B)=(B,A);
    }
    internal void Assign(bool right,int index)
    {
        if(index<0 || index>=rows.Count) return;
        int old=right?B:A;
        pinned=true;
        if(index==(right?A:B)) Swap();
        else if(right) B=index;
        else A=index;
        Unpin(old);
    }
}

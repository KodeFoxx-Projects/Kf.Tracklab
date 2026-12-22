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
    // A schedule's final sky can be different from the weather on approach.
    // Old traces have no sunlight measurement, so never infer sunshine.
    internal string WeatherAt(TracePoint? sample)
    {
        if(Status!="Weather" && Lap.Weather!=null) return Lap.Weather;
        if(sample?.Rainfall is {} rain)
            return rain switch { >.74f=>"Heavy rain", >.24f=>"Rain", >.01f=>"Drizzle", _=>"No rain" };
        return Status=="Weather"?"Variable":Lap.Weather??"";
    }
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
    // Default to a complete clean observation over a faster compromised
    // one. Both remain selectable even when there are no official timings.
    internal int Priority
    {
        get
        {
            if(Lap.Valid) return 3;
            if(Time(0)<=0) return 0;
            if(Lap.FinishLimit!=null || Status=="Invalid" || Driver=="Shared") return 1;
            if(Lap.Timing is {} t && (!t.S1.Clean || !t.S2.Clean || !t.S3.Clean ||
                t.S1.Owner is not (1 or 2) || t.S1.Owner!=t.S2.Owner || t.S2.Owner!=t.S3.Owner)) return 1;
            return 2;
        }
    }

    // Physics gates retain ownership across handovers shorter than a sample.
    // Telemetry can explain a problem, never promote a split to clean.
    internal readonly record struct Part(string Label,bool Compromised=false);
    internal Part[] Inspect(float[]? gates)
    {
        var parts=new Part[4];
        int Sector(float m)=>gates is {Length:2} ? m<gates[0]?1:m<gates[1]?2:3 : 0;
        void Flag(float m,string reason)
        {
            int i=Sector(m);
            if(!parts[i].Compromised || reason=="Track limits") parts[i]=new(reason,true);
            parts[0]=new("Compromised",true);
        }
        foreach(ref readonly var p in Trace.Span)
        {
            if(p.Surface=="Pit") Flag(p.Metres,"Pit");
            if(p.WithinTrackLimits==false) Flag(p.Metres,"Track limits");
            if(p.LimitAt is {} limit) Flag(limit,"Track limits");
        }
        if(Lap.FinishLimit is {} end) Flag(end,"Track limits");
        bool shared=Driver=="Shared";
        for(int i=1;i<=3;i++)
        {
            var gate=i==1?Lap.Timing?.S1:i==2?Lap.Timing?.S2:Lap.Timing?.S3;
            string owner=gate?.Owner switch {1=>"AI",2=>"You",3=>"Shared",_=>Driver};
            shared|=owner=="Shared" || owner!=Driver;
            Part part=parts[i];
            if(!part.Compromised)
            {
                if(Time(i)<=0 || gate?.Owner==0) part=new("Incomplete",true);
                else if(owner=="Shared") part=new("Shared",true);
                else if(Lap.Timing is {Flying:false}) part=new("Warm-up",true);
                else if(gate?.Clean==false) part=new("Compromised",true);
                else part=new(gate?.Clean==true || Lap.Valid?"Clean":"Observed");
            }
            if(part.Compromised) parts[0]=new("Compromised",true);
            if(owner!=Driver && owner!="Shared") part=part with {Label=owner+" · "+part.Label};
            parts[i]=part;
        }
        if(shared) parts[0]=new("Shared",true);
        else if(Time(0)<=0) parts[0]=new("Incomplete",true);
        else if(Status=="Invalid") parts[0]=new("Invalid",true);
        else if(!parts[0].Compromised) parts[0]=new(Lap.Valid?"Timed":Lap.Timing!=null?"Clean · review":"Observed");
        return parts;
    }

    internal string Differences(ReviewLap other,TracePoint? a,TracePoint? b)
    {
        string text="";
        void Add(string field)=>text+=(text==""?"":", ")+field;
        string tyreA=a?.Compound??Tyre,tyreB=b?.Compound??other.Tyre;
        if(tyreA!="—" && tyreB!="—" && tyreA!=tyreB) Add("compound");
        string skyA=WeatherAt(a),skyB=other.WeatherAt(b);
        bool differentSky=skyA!="" && skyB!="" && skyA!=skyB;
        if(differentSky) Add("weather");
        if(Stint!=other.Stint) Add("stint");
        if(a is {} first && b is {} second)
        {
            if(!differentSky && Math.Abs((first.Rainfall-second.Rainfall)??0)>.01f) Add("rain");
            if(Math.Abs((first.LocalWater-second.LocalWater)??0)>.01f) Add("surface water");
            if(Math.Abs((first.TrackTempC-second.TrackTempC)??0)>.5f) Add("track temp");
            if(Math.Abs(first.FrontC-second.FrontC)>5 || Math.Abs(first.RearC-second.RearC)>5) Add("tyre temp");
            if(Math.Abs(first.Wear-second.Wear)>.01f) Add("wear");
            if(Math.Abs(first.Fuel-second.Fuel)>.01f) Add("fuel");
        }
        return text==""?"":"Different "+text;
    }
}

internal sealed class LapReview
{
    // Keep every timing row. Retain up to 3h20 of recent live samples plus
    // both pinned laps. Saved history uses slices of its existing arrays.
    internal const int PerLap=12_000;
    const int Budget=120_000;
    readonly List<TracePoint> samples=new();
    readonly List<ReviewLap> rows=new();
    readonly Dictionary<(int Stint,int Lap,int Knot),string> decisions=new();
    internal bool HasDecisions=>decisions.Count>0;
    internal void Remember(TurnVerdict verdict)=>
        decisions[(verdict.Stint,verdict.Lap,verdict.Knot)]=verdict.Text;
    internal string Decision(ReviewLap? row,int knot)=>row==null?"":decisions.GetValueOrDefault((row.Stint,row.Lap.Number,knot),"");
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
        // A crash can leave a trace and decisions on disk before the first
        // LapResult of a new stint. Only infer a stint for such partial rows.
        var partialStints=new Dictionary<int,int>();
        foreach(var verdict in run.Verdicts)
        {
            result.Remember(verdict);
            if(!times.ContainsKey(verdict.Lap) && groups.ContainsKey(verdict.Lap) &&
                verdict.Stint>partialStints.GetValueOrDefault(verdict.Lap))
                partialStints[verdict.Lap]=verdict.Stint;
        }
        foreach(int n in groups.Keys.Union(times.Keys).Order())
        {
            var points=groups.GetValueOrDefault(n);
            if(!times.TryGetValue(n,out var lap))
            {
                int owners=0;
                foreach(ref readonly var p in points.Span) owners|=p.AI?1:2;
                lap=new(n,owners==1?"AI":owners==2?"Manual":"Assisted",0,false,0,0,0){Status="Partial"};
                if(partialStints.TryGetValue(n,out int stint)) lap=lap with {Stint=stint};
            }
            result.Stint=Math.Max(result.Stint,lap.Stint??1);
            result.rows.Add(new(result.Stint,run.Info.ForReview(lap),points));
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
            .OrderByDescending(i=>rows[i].Priority)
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

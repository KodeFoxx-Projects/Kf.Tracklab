using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TrackLab;

// One continuous piece of driving from a single stored run. The two drivers
// can be on different lap numbers, especially after service. Never connect
// across a takeover, a reset, a missing sample batch or a timing line.
internal sealed record HistoryPass(int Lap,Vector2[] Path,string Status,float Distance,float Seconds)
{
    public ReadOnlyMemory<TracePoint> Trace { get; init; }
    public bool Timed=>Seconds>0;
    public static (HistoryPass[] human,HistoryPass[] ai) Read(RunDetails run)
    {
        List<HistoryPass> human=[],ai=[];
        var data=run.Samples;
        var results=run.Laps.ToLookup(l=>l.Number);
        for(int start=0,end;start<data.Length;start=end)
        {
            var first=data[start];
            float distance=0;
            end=start+1;
            for(;end<data.Length;end++)
            {
                var p=data[end]; var prev=data[end-1];
                if(p.BreakBefore || p.AI!=first.AI || p.Lap!=first.Lap || p.Tick-prev.Tick!=12) break;
                float step=new Vector2(p.X-prev.X,p.Y-prev.Y).Length();
                if(!float.IsFinite(step) || step>15) break;
                distance+=step;
            }
            if(distance<1) continue;
            var result=results[first.Lap].LastOrDefault();
            bool mixed=result.Driver=="Assisted" || start>0 && data[start-1].Lap==first.Lap && data[start-1].AI!=first.AI
                || end<data.Length && data[end].Lap==first.Lap && data[end].AI!=first.AI;
            bool timed=!mixed && result.Valid && result.Driver==(first.AI?"AI":"Manual") &&
                !run.Info.Plan.StartsWith("Corner ",StringComparison.Ordinal) &&
                Math.Abs(result.Seconds-(end-start)*.1f)<.15f;
            string status=mixed?"Assisted · partial":timed?$"{LapClock.Seconds(result.Seconds)} s":"Partial / untimed";
            var path=new Vector2[end-start];
            for(int i=start;i<end;i++) path[i-start]=new(data[i].X,data[i].Y);
            (first.AI?ai:human).Add(new(first.Lap,path,status,distance,timed?result.Seconds:0)
                { Trace=data.AsMemory(start,end-start) });
        }
        return (human.ToArray(),ai.ToArray());
    }

    public static int Initial(HistoryPass[] choices)
    {
        int best=0;
        for(int i=1;i<choices.Length;i++)
            if(choices[i].Timed ? !choices[best].Timed || choices[i].Seconds<choices[best].Seconds
                : !choices[best].Timed && choices[i].Distance>choices[best].Distance)
                best=i;
        return best;
    }
}

// Coordinates are local to the fixed-size plot and map. Moving the pointer
// or resizing the window never changes the paths or the selected reference.
internal sealed class HistoryChart
{
    public const int Columns=480,Height=118;
    const int MapLimit=1024;
    readonly RunDetails run;
    readonly int index,mode;
    readonly Vector2 centre;
    readonly float scale;
    readonly ReadOnlyMemory<TracePoint> selected,reference;
    public ReadOnlySpan<TracePoint> Samples=>selected.Span;
    public readonly LapResult Lap,Reference;
    public readonly record struct Path(Vector2[] Map,Vector2[] Primary,Vector2[] Secondary);
    public readonly Path[] Parts=[];
    public readonly record struct Band(float Left,float Right,string State,bool Sky);
    public readonly Band[] Weather=[];
    public Vector2[] Map=>Parts.Length==0?[]:Parts[0].Map;
    public Vector2[] Primary=>Parts.Length==0?[]:Parts[0].Primary;
    public Vector2[] Secondary=>Parts.Length==0?[]:Parts[0].Secondary;
    public readonly Vector2[] GreyMap=[],Grey=[];
    ReadOnlySpan<TracePoint> Comparison=>reference.Span;
    public readonly bool ByDistance;
    public readonly float Span,Top,Bottom;
    public readonly string Metric="",SecondMetric="",Unit="";

    public static Dictionary<int,ReadOnlyMemory<TracePoint>> Group(TracePoint[] data)
    {
        // Chronological laps and start-line trims share the run's sample buffer.
        // Only non-contiguous lap numbers require a fallback copy.
        var groups=new Dictionary<int,ReadOnlyMemory<TracePoint>>();
        for(int start=0;start<data.Length;)
        {
            int lap=data[start].Lap,end=start+1;
            while(end<data.Length && data[end].Lap==lap) end++;
            if(groups.ContainsKey(lap))
                return data.GroupBy(p=>p.Lap).ToDictionary(g=>g.Key,g=>(ReadOnlyMemory<TracePoint>)g.ToArray());
            groups.Add(lap,data.AsMemory(start,end-start));
            start=end;
        }
        return groups;
    }

    public bool Matches(RunDetails current,int lap,int plot) =>
        ReferenceEquals(run,current) && index==lap && mode==plot;

    // Older runs have no surface channels. Missing rain is not a reading of zero.
    public static bool HasWater(TracePoint[] data) => data.Length>0 &&
        Array.TrueForAll(data,p=>p.LocalWater is >=0 and <=1 && p.Rainfall is >=0 and <=1);

    public static string SkyState(float rain)=>rain>=.75f?"Heavy rain":rain>=.01f?"Rain":"No rain";
    public static string RoadState(float water)=>water>=.4f?"Wet":water>=.05f?"Damp":"Dry";

    // Keep precipitation independent of standing water. Build each band
    // within a recorded segment so a gap never appears to be dry weather.
    void AddWeather(List<Band> bands,ReadOnlySpan<TracePoint> chunk,bool sky)
    {
        string State(TracePoint p)=>sky?SkyState(p.Rainfall!.Value):RoadState(p.LocalWater!.Value);
        float left=X(chunk[0]);
        string state=State(chunk[0]);
        for(int i=1;i<chunk.Length;i++)
        {
            string next=State(chunk[i]);
            if(state==next) continue;
            float edge=(X(chunk[i-1])+X(chunk[i]))*.5f;
            bands.Add(new(left,edge,state,sky));
            left=edge;
            state=next;
        }
        bands.Add(new(left,X(chunk[^1]),state,sky));
    }

    static bool Gap(in TracePoint a,in TracePoint b) =>
        b.BreakBefore || b.Tick-a.Tick!=12 || a.AI!=b.AI || (a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)>225;

    // TickTelemetry samples before closing the lap. A sample from the
    // crossing tick can already be just past zero in the next lap.
    static bool Complete(LapResult lap,ref ReadOnlyMemory<TracePoint> trace)
    {
        var data=trace.Span;
        if(!lap.Valid || lap.Driver is not ("AI" or "Manual") || data.Length<3 ||
            data[0].AI!=(lap.Driver=="AI") || data[0].Metres>15 ||
            Math.Abs(lap.Seconds-data.Length*.1f)>.15f) return false;
        bool wrapped=data[^1].Metres<15 && data[^2].Metres>30;
        int end=wrapped?data.Length-1:data.Length;
        for(int i=1;i<end;i++)
            if(Gap(data[i-1],data[i]) || data[i].Metres-data[i-1].Metres is <=0 or >20) return false;
        if(wrapped) trace=trace[..^1];
        return true;
    }

    public HistoryChart(RunDetails current,Dictionary<int,ReadOnlyMemory<TracePoint>> groups,int lap,int plot)
    {
        run=current; index=lap; mode=plot;
        selected=groups.GetValueOrDefault(lap);
        Lap=current.Laps.LastOrDefault(l=>l.Number==lap);
        ByDistance=!current.Info.Plan.StartsWith("Corner ",StringComparison.Ordinal) && Complete(Lap,ref selected);
        if(Samples.Length<2) return;
        // Prefer a complete lap by the other driver. Never overlay a
        // partial trace and stretch it to match a full lap.
        if(ByDistance && mode!=4) foreach(var result in current.Laps.Where(l=>l.Number!=lap && l.Valid)
            .OrderBy(l=>l.Driver==Lap.Driver).ThenBy(l=>l.Seconds))
        {
            if(!groups.TryGetValue(result.Number,out var trace) || !Complete(result,ref trace) ||
                Math.Abs(trace.Span[^1].Metres-Samples[^1].Metres)>15) continue;
            Reference=result;
            reference=trace;
            break;
        }
        Span=ByDistance?Math.Max(Samples[^1].Metres,Comparison.IsEmpty?0:Comparison[^1].Metres):
            Math.Max(.1f,(Samples[^1].Tick-Samples[0].Tick)/120f);
        (Metric,SecondMetric,Unit,Top,Bottom)=mode switch {
            0=>("Speed","","km/h",400f,0f), 1=>("Throttle","Brake","%",100f,0f),
            2=>("Front","Rear","°C",160f,0f), 4=>("Water at tyres","Rainfall","%",100f,0f),
            _=>("Lateral","Longitudinal","G",6f,-6f)
        };
        float x0=Samples[0].X,y0=Samples[0].Y,x1=x0,y1=y0;
        void Bounds(ReadOnlySpan<TracePoint> data)
        {
            foreach(ref readonly var p in data)
            {
                x0=Math.Min(x0,p.X); y0=Math.Min(y0,p.Y);
                x1=Math.Max(x1,p.X); y1=Math.Max(y1,p.Y);
            }
        }
        Bounds(Samples); Bounds(Comparison);
        centre=new((x0+x1)*.5f,(y0+y1)*.5f);
        scale=Math.Min(249/Math.Max(1,x1-x0),150/Math.Max(1,y1-y0));
        List<Path> paths=[];
        List<Band>? weather=mode==4?new():null;
        for(int start=0,end;start<Samples.Length;start=end)
        {
            end=start+1;
            while(end<Samples.Length && !Gap(Samples[end-1],Samples[end])) end++;
            if(end-start<2) continue;
            var chunk=Samples[start..end];
            paths.Add(new(Route(chunk),Plot(chunk,false),mode>0?Plot(chunk,true):[]));
            if(weather!=null) { AddWeather(weather,chunk,true); AddWeather(weather,chunk,false); }
        }
        Parts=paths.ToArray();
        if(weather!=null) Weather=weather.ToArray();
        if(Reference.Valid)
        {
            GreyMap=Route(Comparison);
            Grey=Plot(Comparison,false);
        }
    }

    public Vector2 Project(in TracePoint p)=>(new Vector2(p.X,p.Y)-centre)*scale;
    public float Value(in TracePoint p,bool secondary=false)=>mode switch {
        0=>p.Speed*3.6f, 1=>(secondary?p.Brake:p.Gas)*100, 2=>secondary?p.RearC:p.FrontC,
        4=>(secondary?p.Rainfall:p.LocalWater)!.Value*100,
        _=>secondary?p.LongitudinalG:p.LateralG
    };
    float Axis(in TracePoint p)=>ByDistance?p.Metres:(p.Tick-Samples[0].Tick)/120f;
    public float X(in TracePoint p)=>Columns*Axis(p)/Span;
    public float Y(float value)=>-Height*Math.Clamp((value-Bottom)/(Top-Bottom),0,1);

    int Search(ReadOnlySpan<TracePoint> data,float axis)
    {
        int lo=0,hi=data.Length-1;
        while(lo<hi)
        {
            int mid=(lo+hi)/2;
            if(Axis(data[mid])<axis) lo=mid+1; else hi=mid;
        }
        return lo;
    }
    public TracePoint? AtGraph(float x)
    {
        x=Math.Clamp(x,0,Columns);
        int i=Search(Samples,x/Columns*Span);
        if(i>0 && Math.Abs(X(Samples[i-1])-x)<Math.Abs(X(Samples[i])-x)) i--;
        if(!ByDistance && Math.Abs(X(Samples[i])-x)*Span/Columns>.06f) return null;
        return Samples[i];
    }
    public TracePoint AtMap(Vector2 local)
    {
        float best=float.MaxValue;
        TracePoint result=Samples[0];
        foreach(ref readonly var p in Samples)
        {
            float d=local.DistanceSquaredTo(Project(p));
            if(d<best) { best=d; result=p; }
        }
        return result;
    }
    public TracePoint? ReferencePoint(float metres)
    {
        var comparison=Comparison;
        if(!Reference.Valid || metres<comparison[0].Metres || metres>comparison[^1].Metres) return null;
        int i=Math.Max(1,Search(comparison,metres));
        var a=comparison[i-1]; var b=comparison[i];
        return Interpolate(a,b,metres);
    }
    internal static TracePoint Interpolate(in TracePoint a,in TracePoint b,float metres)
    {
        float t=(metres-a.Metres)/(b.Metres-a.Metres);
        float? Blend(float? first,float? last)=>first is {} u && last is {} v?float.Lerp(u,v,t):null;
        return a with { Metres=metres,X=float.Lerp(a.X,b.X,t),Y=float.Lerp(a.Y,b.Y,t),
            LapSeconds=Blend(a.LapSeconds,b.LapSeconds),LocalWater=Blend(a.LocalWater,b.LocalWater),
            Rainfall=Blend(a.Rainfall,b.Rainfall),TrackTempC=Blend(a.TrackTempC,b.TrackTempC),
            Wear=float.Lerp(a.Wear,b.Wear,t),Fuel=float.Lerp(a.Fuel,b.Fuel,t),
            Speed=float.Lerp(a.Speed,b.Speed,t),Gas=float.Lerp(a.Gas,b.Gas,t),
            Brake=float.Lerp(a.Brake,b.Brake,t),FrontC=float.Lerp(a.FrontC,b.FrontC,t),
            RearC=float.Lerp(a.RearC,b.RearC,t),LateralG=float.Lerp(a.LateralG,b.LateralG,t),
            LongitudinalG=float.Lerp(a.LongitudinalG,b.LongitudinalG,t) };
    }
    public float? ReferenceAt(float metres)=>ReferencePoint(metres) is {} p?Value(p):null;

    internal static void Verify(Action<bool,string> check)
    {
        TracePoint Point(int lap,int tick,float d,bool ai)=>new TracePoint{
            Lap=lap,Tick=tick,AI=ai,Metres=d,X=d,Speed=d
        };
        TracePoint[] human=[Point(1,12,1,false),Point(1,24,7,false),Point(1,36,19,false),Point(1,48,31,false),Point(1,60,0,false)];
        TracePoint[] ai=[Point(2,72,2,true),Point(2,84,12,true),Point(2,96,23,true),Point(2,108,32,true)];
        RunDetails run=new(new("probe","layout","Track","GT","Push","",""),[..human,..ai],
            [new(1,"Manual",.5f,true,0,0,0),new(2,"AI",.4f,true,0,0,0)],[]);
        var groups=Group(run.Samples);
        check(groups[1].Equals(run.Samples.AsMemory(0,human.Length)) &&
            groups[2].Equals(run.Samples.AsMemory(human.Length,ai.Length)),
            "chronological laps share the stored sample array");
        var chart=new HistoryChart(run,groups,1,0);
        check(chart.ByDistance && chart.Samples.Length==4 && chart.Reference.Number==2 &&
            chart.ReferenceAt(1)==null && chart.ReferenceAt(7) is float speed && Math.Abs(speed-25.2f)<.01f,
            "progress alignment, start-line wrap and no reference extrapolation");
        check(chart.AtGraph(chart.X(human[1]))==human[1] && chart.AtMap(chart.Project(human[1]))==human[1],
            "history cursor links graph and map");
        var wet=run with { Samples=run.Samples.Select(p=>p with {LocalWater=p.Metres/40,Rainfall=.8f}).ToArray() };
        check(!HasWater(run.Samples) && HasWater(wet.Samples) && !HasWater([wet.Samples[0],human[1]]),
            "show water only for complete channels");
        var water=new HistoryChart(wet,Group(wet.Samples),1,4);
        check(water.Value(wet.Samples[1])==17.5f && water.Value(wet.Samples[1],true)==80 &&
            water.Weather.Select(b=>b.State).SequenceEqual(["Heavy rain","Dry","Damp","Wet"]),
            "road transitions and rainfall use independent bands");
        var broken=run with {Samples=[human[0],human[1],human[2] with {Tick=48},human[3] with {Tick=60},..ai]};
        var partial=new HistoryChart(broken,Group(broken.Samples),1,0);
        check(!partial.ByDistance && !partial.Reference.Valid && partial.Parts.Length==2 &&
            partial.AtGraph(Columns*.5f)==null,"no chart or reference across a missing batch");
        var clearing=broken with { Samples=broken.Samples.Select(p=>p with {LocalWater=.3f,Rainfall=0}).ToArray() };
        var timeline=new HistoryChart(clearing,Group(clearing.Samples),1,4);
        check(timeline.Weather.Length==4 && timeline.Weather.All(b=>b.State is "No rain" or "Damp" &&
            (b.Right<Columns*.5f || b.Left>Columns*.5f)),"no invented weather in a recording gap");
    }

    Vector2[] Route(ReadOnlySpan<TracePoint> data)
    {
        int count=Math.Min(data.Length,MapLimit);
        var path=new Vector2[count];
        path[0]=Project(data[0]); path[^1]=Project(data[^1]);
        // Keep the strongest deviation from the local chord in each interval,
        // so an apex between regularly spaced samples still appears on the map.
        int start=1;
        for(int i=1;i<count-1;i++)
        {
            int end=1+i*(data.Length-2)/(count-2);
            var origin=path[i-1];
            var chord=Project(data[end])-origin;
            float best=-1;
            for(int j=start;j<end;j++)
            {
                var p=Project(data[j]);
                var delta=p-origin;
                float score=chord==Vector2.Zero ? delta.LengthSquared() : Math.Abs(chord.Cross(delta));
                if(score>best) { best=score; path[i]=p; }
            }
            start=end;
        }
        return path;
    }

    Vector2[] Plot(ReadOnlySpan<TracePoint> data,bool secondary)
    {
        int last=data.Length-1,n=0;
        var path=new Vector2[Math.Min(data.Length,Columns*2+2)];
        void Add(in TracePoint point)=>path[n++]=new(X(point),Y(Value(point,secondary)));
        if(path.Length==data.Length)
        {
            for(int i=0;i<data.Length;i++) Add(data[i]);
            return path;
        }
        // Preserve both endpoints and each pixel's actual low and high sample
        // in time order. Narrow braking spikes must survive downsampling.
        Add(data[0]);
        int start=1;
        for(int column=1;column<=Columns;column++)
        {
            int end=(column*last+Columns-1)/Columns;
            int low=start,high=start;
            float min=Value(data[start],secondary),max=min;
            for(int i=start+1;i<end;i++)
            {
                float v=Value(data[i],secondary);
                if(v<min) { min=v; low=i; }
                if(v>max) { max=v; high=i; }
            }
            Add(data[Math.Min(low,high)]);
            if(low!=high) Add(data[Math.Max(low,high)]);
            start=end;
        }
        Add(data[last]);
        Array.Resize(ref path,n);
        return path;
    }
}

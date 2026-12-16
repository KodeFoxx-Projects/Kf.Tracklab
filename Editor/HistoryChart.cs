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
                if(p.AI!=first.AI || p.Lap!=first.Lap || p.Tick-prev.Tick!=12) break;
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
            string status=mixed?"Assisted · partial":timed?$"{result.Seconds:F3} s":"Partial / untimed";
            var path=new Vector2[end-start];
            for(int i=start;i<end;i++) path[i-start]=new(data[i].X,data[i].Y);
            (first.AI?ai:human).Add(new(first.Lap,path,status,distance,timed?result.Seconds:0));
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
    public const int Columns=518;
    const int MapLimit=1024;
    readonly RunDetails run;
    readonly int index,mode;
    readonly Vector2 centre;
    readonly float scale;
    public readonly TracePoint[] Samples;
    public readonly LapResult Lap,Reference;
    public readonly Vector2[] Map=[],GreyMap=[],Primary=[],Secondary=[],Grey=[];
    public readonly string Legend="";

    public static Dictionary<int,TracePoint[]> Group(TracePoint[] data)
    {
        // Runs arrive chronologically. Copy each continuous lap only once,
        // and reuse the original array for a single-lap session.
        var groups=new Dictionary<int,TracePoint[]>();
        for(int start=0;start<data.Length;)
        {
            int lap=data[start].Lap,end=start+1;
            while(end<data.Length && data[end].Lap==lap) end++;
            if(groups.ContainsKey(lap))
                return data.GroupBy(p=>p.Lap).ToDictionary(g=>g.Key,g=>g.ToArray());
            groups.Add(lap,start==0 && end==data.Length ? data : data[start..end]);
            start=end;
        }
        return groups;
    }

    public bool Matches(RunDetails current,int lap,int plot) =>
        ReferenceEquals(run,current) && index==lap && mode==plot;

    public HistoryChart(RunDetails current,Dictionary<int,TracePoint[]> groups,int lap,int plot)
    {
        run=current; index=lap; mode=plot;
        Samples=groups.GetValueOrDefault(lap,Array.Empty<TracePoint>());
        TracePoint[] previous=[];
        foreach(var result in current.Laps)
        {
            if(result.Number==lap) Lap=result;
            else if(result.Valid && (!Reference.Valid || result.Seconds<Reference.Seconds) &&
                groups.TryGetValue(result.Number,out var trace) && trace.Length>=2)
            {
                Reference=result;
                previous=trace;
            }
        }
        if(Samples.Length<2) return;
        float x0=Samples[0].X,y0=Samples[0].Y,x1=x0,y1=y0;
        void Bounds(TracePoint[] data)
        {
            foreach(ref readonly var p in data.AsSpan())
            {
                x0=Math.Min(x0,p.X); y0=Math.Min(y0,p.Y);
                x1=Math.Max(x1,p.X); y1=Math.Max(y1,p.Y);
            }
        }
        Bounds(Samples); Bounds(previous);
        centre=new((x0+x1)*.5f,(y0+y1)*.5f);
        scale=Math.Min(249/Math.Max(1,x1-x0),150/Math.Max(1,y1-y0));
        Map=Route(Samples);
        Primary=Plot(Samples,false);
        if(mode>0) Secondary=Plot(Samples,true);
        if(Reference.Valid)
        {
            GreyMap=Route(previous);
            Grey=Plot(previous,false);
        }
        Legend=mode switch {
            0=>$"Peak {Samples.Max(p=>p.Speed)*3.6f:F0} km/h",
            1=>"Throttle / brake",
            2=>$"Front {Samples.Max(p=>p.FrontC):F0}°   /   Rear {Samples.Max(p=>p.RearC):F0}°",
            _=>$"Lateral {Samples.Max(p=>Math.Abs(p.LateralG)):F1} G   /   Longitudinal {Samples.Max(p=>Math.Abs(p.LongitudinalG)):F1} G"
        };
    }

    public Vector2 Project(in TracePoint p)=>(new Vector2(p.X,p.Y)-centre)*scale;

    Vector2[] Route(TracePoint[] data)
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

    Vector2[] Plot(TracePoint[] data,bool secondary)
    {
        float Value(in TracePoint p)=>mode switch {
            0=>p.Speed/105, 1=>secondary?p.Brake:p.Gas, 2=>(secondary?p.RearC:p.FrontC)/155,
            _=>.5f+(secondary?p.LongitudinalG:p.LateralG)/12
        };
        int last=data.Length-1,n=0;
        var path=new Vector2[Math.Min(data.Length,Columns*2+2)];
        void Add(int i)=>path[n++]=new((float)Columns*i/last,-150*Math.Clamp(Value(data[i]),0,1));
        if(path.Length==data.Length)
        {
            for(int i=0;i<data.Length;i++) Add(i);
            return path;
        }
        // Preserve both endpoints and each pixel's actual low and high sample
        // in time order. Narrow braking spikes must survive downsampling.
        Add(0);
        int start=1;
        for(int column=1;column<=Columns;column++)
        {
            int end=(column*last+Columns-1)/Columns;
            int low=start,high=start;
            float min=Value(data[start]),max=min;
            for(int i=start+1;i<end;i++)
            {
                float v=Value(data[i]);
                if(v<min) { min=v; low=i; }
                if(v>max) { max=v; high=i; }
            }
            Add(Math.Min(low,high));
            if(low!=high) Add(Math.Max(low,high));
            start=end;
        }
        Add(last);
        Array.Resize(ref path,n);
        return path;
    }
}

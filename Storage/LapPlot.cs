using System;
using System.Collections.Generic;

namespace TrackLab;

internal enum LapChannel { Speed,Throttle,Brake,Lateral,SpeedGap,TimeGap }

internal sealed class LapPlot
{
    internal readonly record struct Segment(float From,float To,float Start,float End,bool B);
    internal readonly List<Segment> Lines=new();
    internal readonly TracePoint[] A,B;
    internal readonly ReviewLap.Part[] PartsA,PartsB;
    internal readonly LapChannel Channel;
    internal readonly bool Full,Estimated;
    internal readonly string Message="",Unit;
    internal readonly float Min,Max;
    readonly float? finishA,finishB;
    readonly float length;
    TurnGate? inspected;
    (string A,string B) issues;

    internal static bool Connected(in TracePoint a,in TracePoint b)=>!b.BreakBefore && a.AI==b.AI &&
        a.Lap==b.Lap && b.Tick-a.Tick==12 && b.Metres-a.Metres is >0 and <=20 &&
        float.Hypot(b.X-a.X,b.Y-a.Y)<=15;

    internal readonly record struct Passage(float Time,float Distance,float Entry,float Exit,bool Verified);

    // Measure between two common distance gates, once. Shorter paths and
    // carry-over speed from the previous bend both affect this interval.
    internal Passage? Measure(bool right,float from,float to)
    {
        var points=right?B:A;
        if(!(to>from) || (right?finishB:finishA) is {} end && end>=from && end<=to) return null;
        float covered=from,seconds=0,distance=0,entry=0,exit=0;
        bool known=true;
        for(int i=1;i<points.Length;i++)
        {
            ref readonly var a=ref points[i-1];
            ref readonly var b=ref points[i];
            if(b.LimitAt is {} limit && limit>=from && limit<=to) return null;
            if(Math.Max(a.Metres,b.Metres)<=from || Math.Min(a.Metres,b.Metres)>=to) continue;
            if(!Connected(a,b) || a.Metres>covered || a.Surface=="Pit" || b.Surface=="Pit" ||
                a.WithinTrackLimits==false || b.WithinTrackLimits==false) return null;
            known&=a.WithinTrackLimits.HasValue && b.WithinTrackLimits.HasValue;
            float span=b.Metres-a.Metres;
            float l=(covered-a.Metres)/span,h=Math.Min(1,(to-a.Metres)/span);
            if(covered==from) entry=float.Lerp(a.Speed,b.Speed,l);
            exit=float.Lerp(a.Speed,b.Speed,h);
            distance+=float.Hypot(b.X-a.X,b.Y-a.Y)*(h-l);
            seconds+=(b.Tick-a.Tick)*(h-l)/120;
            covered=b.Metres;
            if(covered>=to) return new(seconds,distance,entry*3.6f,exit*3.6f,known);
        }
        return null;
    }

    // Review only. Mirror the coach's clean approach and follow the same
    // driver's exit. An unrelated mistake elsewhere on the lap is harmless.
    internal (string A,string B) TurnIssues(TurnGate turn)
    {
        if(inspected==turn) return issues;
        inspected=turn;
        float start=turn.Apex-turn.Reach,end=turn.Apex+turn.Reach;
        float approach=start-Math.Min(25,length*.05f),through=end+80;
        string Where(float m)=>m<start?" on approach":m<=end?" in turn":" on exit";
        bool Inside(float m)=>m>=approach && m<=through;
        string Inspect(TracePoint[] points,float? finishLimit)
        {
            if(points.Length<2) return "Missing trace";
            string gap="";
            for(int i=0;i<points.Length;i++)
            {
                ref readonly var p=ref points[i];
                if(p.LimitAt is {} limit && Inside(limit)) return "Track limits"+Where(limit);
                if(Inside(p.Metres))
                {
                    if(p.WithinTrackLimits==false) return "Track limits"+Where(p.Metres);
                    if(p.Surface=="Pit") return "Pit"+Where(p.Metres);
                }
                if(i==0 || gap!="") continue;
                ref readonly var prev=ref points[i-1];
                if(Math.Min(prev.Metres,p.Metres)>through || Math.Max(prev.Metres,p.Metres)<approach || Connected(prev,p)) continue;
                gap=(prev.AI!=p.AI || p.BreakBefore?"Handover":"Trace gap")+Where(Math.Max(approach,prev.Metres));
            }
            if(finishLimit is {} last && Inside(last)) return "Track limits"+Where(last);
            if(gap!="") return gap;
            if(points[0].Metres>approach) return "Missing approach";
            if(points[^1].Metres<end) return "Incomplete turn";
            return "";
        }
        return issues=(Inspect(A,finishA),Inspect(B,finishB));
    }

    // Legacy runs lack per-sample clocks. Estimate the short interval from
    // the timing stripe only when the first sample is actually near it.
    static TracePoint[] Samples(ReviewLap? row,out bool estimated)
    {
        estimated=false;
        if(row==null || row.Trace.IsEmpty) return [];
        var span=row.Trace.Span;
        if(span.Length>1 && span[^1].Metres<span[^2].Metres-20 && span[^1].Metres<15)
            span=span[..^1];
        var data=span[..Math.Min(span.Length,LapReview.PerLap)].ToArray();
        var first=data[0];
        if(first.LapSeconds==null && first.Speed>1 && first.Metres>=0 && first.Metres/first.Speed<=.12f)
        {
            estimated=true;
            for(int i=0;i<data.Length;i++)
                data[i]=data[i] with {LapSeconds=(data[i].Tick-first.Tick)/120f+first.Metres/first.Speed};
        }
        return data;
    }
    internal float Value(in TracePoint p)=>Channel switch {
        LapChannel.Throttle=>p.Gas*100,LapChannel.Brake=>p.Brake*100,LapChannel.Lateral=>p.LateralG,
        LapChannel.TimeGap=>p.LapSeconds??float.NaN,_=>p.Speed*3.6f };
    // A positive gap always favours A.
    internal float Gap(float a,float b)=>Channel==LapChannel.TimeGap?b-a:a-b;
    internal LapPlot(ReviewLap? left,ReviewLap? right,LapChannel channel,bool full,float[]? sectors=null,float length=0)
    {
        this.length=length;
        finishA=left?.Lap.FinishLimit;
        finishB=right?.Lap.FinishLimit;
        PartsA=left?.Inspect(sectors)??new ReviewLap.Part[4];
        PartsB=right?.Inspect(sectors)??new ReviewLap.Part[4];
        A=Samples(left,out bool ae);
        B=Samples(right,out bool be);
        Estimated=ae || be;
        Channel=channel;
        Full=full;
        Unit=channel switch { LapChannel.Throttle or LapChannel.Brake=>"%",LapChannel.Lateral=>"g",LapChannel.TimeGap=>"s",_=>"km/h" };
        float low=float.MaxValue,high=float.MinValue;
        void Add(float from,float to,float start,float end,bool second)
        {
            if(!float.IsFinite(start+end)) return;
            Lines.Add(new(from,to,start,end,second));
            low=Math.Min(low,Math.Min(start,end));
            high=Math.Max(high,Math.Max(start,end));
        }
        void Single(TracePoint[] data,bool second)
        {
            for(int i=1;i<data.Length;i++)
                if(Connected(data[i-1],data[i]))
                    Add(data[i-1].Metres,data[i].Metres,Value(data[i-1]),Value(data[i]),second);
        }
        if(channel is LapChannel.TimeGap or LapChannel.SpeedGap)
        {
            // Intersect individual continuous segments. Never draw across a
            // gap in either source, even if the other driver drove through it.
            for(int i=1,j=1;i<A.Length && j<B.Length;)
            {
                ref readonly var a=ref A[i-1]; ref readonly var b=ref B[j-1];
                ref readonly var c=ref A[i]; ref readonly var d=ref B[j];
                if(!Connected(a,c)) { i++; continue; }
                if(!Connected(b,d)) { j++; continue; }
                float start=Math.Max(a.Metres,b.Metres),end=Math.Min(c.Metres,d.Metres);
                if(start<end)
                {
                    float At(in TracePoint p,in TracePoint q,float m)=>float.Lerp(Value(p),Value(q),(m-p.Metres)/(q.Metres-p.Metres));
                    Add(start,end,Gap(At(a,c,start),At(b,d,start)),Gap(At(a,c,end),At(b,d,end)),false);
                }
                if(c.Metres<=d.Metres) i++;
                if(d.Metres<=c.Metres) j++;
            }
        }
        else { Single(A,false); Single(B,true); }
        if(Lines.Count==0)
        {
            Message=channel is LapChannel.TimeGap or LapChannel.SpeedGap?"No overlapping samples for this comparison":"No continuous samples for these laps";
            low=high=0;
        }
        else if(channel==LapChannel.Brake && high==0 && low==0)
        {
            bool WholeLap(TracePoint[] data,float seconds)
            {
                // Gate times survive a truncated recording. Check both ends
                // of the 10 Hz trace before making a claim about a whole lap.
                if(data.Length<2 || seconds<=0) return false;
                const float cadence=.1f+1f/120;
                if(data[0].LapSeconds is {} first && data[^1].LapSeconds is {} last)
                {
                    if(first<0 || first>cadence || Math.Abs(seconds-last)>cadence) return false;
                }
                else if(length<=0 || data[0].Metres>20 || length-data[^1].Metres>20) return false;
                if(Math.Abs(seconds-(data[^1].Tick-data[0].Tick)/120f)>cadence*2) return false;
                for(int i=1;i<data.Length;i++) if(!Connected(data[i-1],data[i])) return false;
                return true;
            }
            Message=WholeLap(A,left?.Time(0)??0) && WholeLap(B,right?.Time(0)??0)?
                "Neither driver braked":"No brake input in recorded sections";
        }
        else if(high==low) Message=$"Constant   {high:0.##} {Unit}";
        if(channel==LapChannel.Speed)
        {
            float step=full?50:high-low>75?25:high-low>20?5:1;
            float margin=Math.Max(.25f,(high-low)*.04f);
            Min=full?0:Math.Max(0,MathF.Floor(Math.Min(low-margin,(low+high-6)/2)/step)*step);
            Max=Math.Max(Min+(full?50:6),MathF.Ceiling((high+margin)/step)*step);
        }
        else if(channel is LapChannel.Throttle or LapChannel.Brake) (Min,Max)=(0,100);
        else
        {
            float step=channel==LapChannel.TimeGap?.1f:channel==LapChannel.Lateral?.5f:1;
            Max=Math.Max(2,MathF.Ceiling(Math.Max(Math.Abs(low),Math.Abs(high))/step))*step;
            Min=-Max;
        }
    }
}

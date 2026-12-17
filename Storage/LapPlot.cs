using System;
using System.Collections.Generic;

namespace TrackLab;

internal enum LapChannel { Speed,Throttle,Brake,Lateral,SpeedGap,TimeGap }

internal sealed class LapPlot
{
    internal readonly record struct Segment(float From,float To,float Start,float End,bool B);
    internal readonly List<Segment> Lines=new();
    internal readonly TracePoint[] A,B;
    internal readonly LapChannel Channel;
    internal readonly bool Full,Estimated;
    internal readonly string Message="",Unit;
    internal readonly float Min,Max;

    internal static bool Connected(in TracePoint a,in TracePoint b)=>!b.BreakBefore && a.AI==b.AI &&
        a.Lap==b.Lap && b.Tick-a.Tick==12 && b.Metres-a.Metres is >0 and <=20 &&
        float.Hypot(b.X-a.X,b.Y-a.Y)<=15;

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
    internal LapPlot(ReviewLap? left,ReviewLap? right,LapChannel channel,bool full)
    {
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
            static bool Unbroken(TracePoint[] data)
            {
                if(data.Length<2) return false;
                for(int i=1;i<data.Length;i++) if(!Connected(data[i-1],data[i])) return false;
                return true;
            }
            Message=Unbroken(A) && Unbroken(B) && left!.Time(0)>0 && right!.Time(0)>0?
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

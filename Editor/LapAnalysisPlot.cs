using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    (TracePoint?,TracePoint?) DrawLapPlot(float x,float r,float top,float bottom,LapPlot data)
    {
        float w=r-x,mapWidth=Math.Clamp(w*.25f,230,390);
        bool showDecisions=Browser.HasDecisions && !RangeActive;
        // Reserve stable space while scrubbing. A linked rollback includes
        // both measured times and the gap at the very end of the sentence.
        bool stack=showDecisions && w<1500 && Browser.Left!=null && Browser.Right!=null;
        if(showDecisions) bottom-=stack?38:20;
        if(rangeDragging) mapWidth=w-plotArea.Size.X-89;
        else if(RangeActive) mapWidth=Math.Min(w*.38f,660);
        var map=LapMap;
        var graph=new Rect2(x,top+45,w-mapWidth-12,bottom-top-105);
        var inset=new Rect2(graph.End.X+12,graph.Position.Y,mapWidth,graph.Size.Y);
        var area=new Rect2(x+60,graph.Position.Y+34,graph.Size.X-77,graph.Size.Y-67);
        plotArea=area;
        Choice(new(x,top,graph.Size.X,35),["Speed","Throttle","Brake","Lat G","Speed Δ","Time Δ"],(int)lapChannel,
            i=>{lapChannel=(LapChannel)i; RefreshPair();});
        float mx=inset.Position.X;
        if(lapChannel==LapChannel.Speed)
            Choice(new(mx,top,mapWidth-90,35),["Detail","Full"],lapFull?1:0,i=>{lapFull=i==1; RefreshPair();});
        else Label(data.Unit,mx,top+18,15,Dim,bold);
        Button(new(r-79,top,35,35),"‹",()=>StepLapTurn(-1),hint:"Previous corner");
        Button(new(r-35,top,35,35),"›",()=>StepLapTurn(1),hint:"Next corner");
        Box(graph,LapBg,8); Box(inset,LapBg,8);
        var road=map.Fit(inset.Grow(-7));
        if(map.Mouse)
        {
            if(graph.HasPoint(pointer)) map.Inspect((pointer.X-area.Position.X)/area.Size.X*map.Length);
            if(!RangeActive && inset.HasPoint(pointer)) map.InspectMap(pointer,data.A,data.B);
        }
        if(RangeActive) DrawLapRange(inset,data);
        float cursor=map.Cursor;
        var turn=map.TurnAt(cursor);
        float X(float m)=>area.Position.X+Math.Clamp(m/map.Length,0,1)*area.Size.X;
        float Y(float v)=>area.End.Y-(v-data.Min)/(data.Max-data.Min)*area.Size.Y;
        TurnTicks(map,area.Position.X,graph.Position.Y+4,area.Size.X,area.Size.Y+30,map.Length,turn?.Number??0,13);
        Label(data.Unit,x+49,graph.Position.Y+13,12,Soft,bold,1);
        for(int i=0;i<5;i++)
        {
            float value=float.Lerp(data.Min,data.Max,i/4f);
            float y=Y(value);
            Line(area.Position.X,y,area.End.X,y,i==2 && data.Min<0?Soft:LapGrid);
            Label(Number(value,"0.##"),x+49,y,12,Soft,medium,1);
        }
        if(map.Sectors is {Length:2} gates)
        {
            float l=area.Position.X;
            for(int i=0;i<3;i++)
            {
                float end=i==2?area.End.X:X(gates[i]);
                if(end>l)
                {
                    Box(new(l,area.End.Y+11,end-l,16),new Color(SectorColours[i],.24f),3);
                    if(end-l>24) Label($"S{i+1}",(l+end)/2,area.End.Y+19,12,White,bold,.5f);
                }
                l=end;
            }
        }
        if(RangeActive)
        {
            float left=X(rangeFrom),right=X(rangeTo);
            DrawRect(new(left,area.Position.Y,right-left,area.Size.Y),new Color(AiPaint,.13f));
            Line(left,area.Position.Y,left,area.End.Y,AiPaint,1.5f);
            Line(right,area.Position.Y,right,area.End.Y,AiPaint,1.5f);
        }
        bool difference=lapChannel is LapChannel.TimeGap or LapChannel.SpeedGap;
        foreach(var line in data.Lines)
        {
            float start=X(line.From),end=X(line.To);
            if(end<=start) continue;
            var col=difference?line.Start+line.End>=0?HumanPaint:AiPaint:line.B?AiPaint:HumanPaint;
            float y1=Y(line.Start),y2=Y(line.End);
            if(!line.B) Line(start,y1,end,y2,col,2.4f);
            else
            {
                // Screen-space dash period remains stable at every velocity.
                for(float left=MathF.Floor(start/13)*13;left<end;left+=13)
                {
                    float l=Math.Max(left,start),h=Math.Min(left+8,end);
                    if(h>l) Line(l,float.Lerp(y1,y2,(l-start)/(end-start)),h,float.Lerp(y1,y2,(h-start)/(end-start)),col,2.6f);
                }
            }
        }
        if(!RangeActive && road.Length>=2)
        {
            DrawPolyline(road,new Color("435162"),8,true);
            DrawPolyline(road,new Color("8998AC"),2,true);
        }
        if(!RangeActive && turn is {} corner && map.At(corner.Apex) is {} at) DrawCircle(at,11,White,false,1.5f,true);
        if(!RangeActive) Label(turn is {} gate?$"T{gate.Number}   ·   {cursor:0} m":$"{cursor:0} m",inset.Position.X+11,inset.Position.Y+12,13,White,bold);
        void Mark(float metres,bool b)
        {
            float pos=X(metres);
            var alert=new Color("ff5864");
            Line(pos,area.Position.Y,pos,area.End.Y,alert,2);
            Dot(new(pos,area.End.Y),5,alert);
            if(!RangeActive && map.At(metres) is {} location) Dot(location,5,alert);
            Label(b?"B":"A",pos,area.Position.Y+10,12,White,bold,.5f);
        }
        void Route(TracePoint[] points,bool b,ReviewLap? row)
        {
            for(int i=0;i<points.Length;i++)
            {
                ref readonly var p=ref points[i];
                if(p.LimitAt is {} limit) Mark(limit,b);
                if(i==0 || !Connected(points[i-1],p)) continue;
                ref readonly var prev=ref points[i-1];
                if(!RangeActive && road.Length==0) DrawLine(map.Project(new(prev.X,prev.Y)),map.Project(new(p.X,p.Y)),b?AiPaint:HumanPaint,1,true);
            }
            if(row?.Lap.FinishLimit is {} end) Mark(end,b);
        }
        Route(data.A,false,Browser.Left);
        Route(data.B,true,Browser.Right);
        float pos=X(cursor);
        if(cursor>=0) Line(pos,area.Position.Y,pos,area.End.Y+5,White,1.5f);
        var a=AtMetres(data.A,cursor);
        var b=AtMetres(data.B,cursor);
        string Read(TracePoint? p,bool right)
        {
            string key=right?"B":"A";
            if(p is not {} sample) return key+"   —";
            Color color=right?AiPaint:HumanPaint;
            float value=data.Value(sample);
            if(!difference) Dot(new(pos,Y(value)),4,color);
            var car=map.Project(new(sample.X,sample.Y));
            if(!RangeActive && inset.HasPoint(car))
            {
                if(right) DrawCircle(car,7,color,false,3,true);
                else Dot(car,4,color);
            }
            string shortValue=float.IsFinite(value)?$"{value:F2} {data.Unit}":"—";
            return $"{key}   {(sample.AI?"AI":"You")}   {shortValue}";
        }
        Label(Read(a,false),x,bottom-41,15,LapColor(false),bold,0,.255f*w);
        Label(Read(b,true),x+.265f*w,bottom-41,15,LapColor(true),bold,0,.255f*w);
        string delta=data.Message;
        if(difference && a.HasValue && b.HasValue)
        {
            float gap=data.Gap(data.Value(a.Value),data.Value(b.Value));
            if(float.IsFinite(gap))
            {
                Dot(new(pos,Y(gap)),4,White);
                string estimated=data.Estimated && lapChannel==LapChannel.TimeGap?" (est.)":"";
                string kind=lapChannel==LapChannel.TimeGap?"ahead":"faster";
                delta=Math.Abs(gap)<.0005f?"Even":$"{(gap>0?"A":"B")} {kind} by {Math.Abs(gap):F3} {data.Unit}{estimated}";
            }
        }
        if(delta=="" && difference) delta="Positive favours A   ·   Negative favours B";
        Label(delta,r,bottom-41,14,Text,bold,1,.46f*w);
        string summary="Drag across the graph to compare both lines through a section.";
        if(RangeActive) summary=RangeSummary(data);
        else if(turn is {} t)
        {
            summary=$"T{t.Number}   ·   Two continuous passes needed";
            var issues=data.TurnIssues(t);
            if(issues.A!="" || issues.B!="")
                summary=$"T{t.Number}   ·   No comparison"+(issues.A!=""?"   /   A   "+issues.A:"")+(issues.B!=""?"   /   B   "+issues.B:"");
            else if(MeasureTurn(data.A,t,Browser.Left?.Lap.Valid) is {} first && MeasureTurn(data.B,t,Browser.Right?.Lap.Valid) is {} second)
            {
                float gain=second.Time-first.Time;
                string result=Math.Abs(gain)<.005f?"Even":$"{(gain>0?"A":"B")} quicker by {Math.Abs(gain):F2} s";
                summary=$"T{t.Number}   ·   {result} (est.)";
                if(AtMetres(data.A,t.Apex-t.Reach) is {} enterA && AtMetres(data.B,t.Apex-t.Reach) is {} enterB)
                    summary+=$"   ·   A entry {(enterA.Speed-enterB.Speed)*3.6f:+0;-0;0} km/h";
                summary+=$"   ·   A exit {first.Exit-second.Exit:+0;-0;0} km/h";
                if(first.LimitsUnknown || second.LimitsUnknown)
                    summary+="   ·   Track limits unverified";
                else if(second.ThroughTime-first.ThroughTime is {} through)
                    summary+=$"   ·   At +80 m   A {through:+0.00;-0.00;0.00} s";
                else summary+="   ·   +80 m unverified";
            }
            if(showDecisions)
            {
                string left=Browser.Decision(Browser.Left,t.Knot),right=Browser.Decision(Browser.Right,t.Knot);
                bool both=left!="" && right!="";
                float width=both && !stack?w*.49f:w;
                if(left!="") Label("A   "+left,x,bottom+4,13,LapColor(false),bold,0,width);
                if(right!="") Label("B   "+right,both && !stack?x+w*.51f:x,
                    bottom+(both && stack?22:4),13,LapColor(true),bold,0,width);
            }
        }
        Label(summary,x,bottom-16,14,Dim,medium,0,w);
        return (a,b);
    }
}

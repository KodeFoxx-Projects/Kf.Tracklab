using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    Rect2 plotArea;
    bool rangeDragging;
    float anchorMetres,rangeFrom,rangeTo;
    bool RangeActive=>rangeTo>rangeFrom;

    void ClearLapRange()
    {
        rangeDragging=false;
        rangeFrom=rangeTo=0;
        plotArea=default;
        QueueRedraw();
    }
    void BackFromLapRange()
    {
        if(!LapListOnly && (rangeDragging || RangeActive)) ClearLapRange();
        else CloseLapReview();
    }
    float PointerDistance=>Math.Clamp((pointer.X-plotArea.Position.X)/plotArea.Size.X,0,1)*LapMap.Length;
    bool HandleLapRange(InputEventMouseButton click)
    {
        if(LapListOnly || click.ButtonIndex!=MouseButton.Left) return false;
        if(click.Pressed)
        {
            if(!plotArea.HasPoint(pointer)) return false;
            anchorMetres=PointerDistance;
            rangeDragging=true;
            LapMap.Inspect(anchorMetres);
        }
        else
        {
            if(!rangeDragging) return false;
            MoveLapRange();
            rangeDragging=false;
            LapMap.Scrub(0); // Keep the cursor in place through the panel resize.
        }
        return true;
    }
    void MoveLapRange()
    {
        float m=PointerDistance;
        if(Math.Abs(m-anchorMetres)>=Math.Max(12,5*LapMap.Length/plotArea.Size.X))
        {
            rangeFrom=Math.Min(m,anchorMetres);
            rangeTo=Math.Max(m,anchorMetres);
        }
        else rangeFrom=rangeTo=0;
        LapMap.Inspect(m);
    }
    void StepLapTurn(int direction)
    {
        LapMap.Step(direction);
        if(RangeActive) ZoomAtCursor();
    }
    void ToggleLapRange()
    {
        if(LapListOnly) return;
        if(RangeActive || rangeDragging) ClearLapRange();
        else ZoomAtCursor();
    }
    void ZoomAtCursor()
    {
        float m=Math.Max(0,LapMap.Cursor);
        float span=Math.Min(LapMap.Length,2*(LapMap.TurnAt(m)?.Reach??75)+50);
        rangeFrom=Math.Clamp(m-span*.5f,0,Math.Max(0,LapMap.Length-span));
        rangeTo=rangeFrom+span;
        LapMap.Inspect(m);
        LapMap.Scrub(0);
        QueueRedraw();
    }

    string RangeSummary(LapPlot data)
    {
        int first=0,last=0;
        foreach(var turn in LapMap.Turns)
            if(turn.Apex>=rangeFrom && turn.Apex<=rangeTo)
            {
                if(first==0) first=turn.Number;
                last=turn.Number;
            }
        string name=first==0?"Section":first==last?$"T{first}":$"T{first}–T{last}";
        if(data.Measure(false,rangeFrom,rangeTo) is not {} a || data.Measure(true,rangeFrom,rangeTo) is not {} b)
            return name+"   ·   Need two uninterrupted passes within track limits.";
        float time=b.Time-a.Time,path=b.Distance-a.Distance;
        string gain=Math.Abs(time)<.001f?"Even":$"{(time>0?"A":"B")} quicker by {Math.Abs(time):F3} s";
        string line=Math.Abs(path)<.1f?"Same distance":$"{(path>0?"A":"B")} drove {Math.Abs(path):F1} m less";
        return $"{name}   ·   {gain}   ·   {line}   ·   A entry {a.Entry-b.Entry:+0;-0;0}   /   exit {a.Exit-b.Exit:+0;-0;0} km/h   ·   Est."+
            (a.Verified && b.Verified?"":"   ·   Limits unknown");
    }

    // One world-to-pixel transform for the road and both recorded paths.
    // Clip each segment in distance space. Missing samples stay visible as gaps.
    void DrawLapRange(Rect2 inset,LapPlot data)
    {
        var map=LapMap;
        float start=rangeFrom,end=rangeTo;
        var bounds=new Rect2(inset.Position+new Vector2(12,29),inset.Size-new Vector2(24,41));
        // Orient the selected run left to right to make use of the wide
        // display, especially when a straight runs vertically on the map.
        Vector2 axis=Vector2.Right;
        if(map.RoadAt(start) is {} first && map.RoadAt(end) is {} last &&
            first.DistanceTo(last)>(end-start)*.25f) axis=(last-first).Normalized();
        Vector2 Local(Vector2 point)=>new(point.Dot(axis),axis.Cross(point));
        Vector2 min=new(float.MaxValue,float.MaxValue),max=-min;
        void Include(Vector2 v) { v=Local(v); min=min.Min(v); max=max.Max(v); }
        int count=Math.Clamp((int)Math.Ceiling((end-start)/3),24,512);
        var road=map.RoadAt(start)!=null?new Vector2[count+1]:Array.Empty<Vector2>();
        for(int i=0;i<road.Length;i++)
        {
            road[i]=map.RoadAt(float.Lerp(start,end,(float)i/count))!.Value;
            Include(road[i]);
        }
        void Fit(TracePoint[] points)
        {
            foreach(ref readonly var p in points.AsSpan())
                if(p.Metres>=start && p.Metres<=end) Include(new(p.X,p.Y));
            if(AtMetres(points,start) is {} a) Include(new(a.X,a.Y));
            if(AtMetres(points,end) is {} b) Include(new(b.X,b.Y));
        }
        Fit(data.A); Fit(data.B);
        if(min.X>max.X) { Center("No recorded positions",inset,14,Dim,medium); return; }
        var span=max-min+Vector2.One*Math.Max(1,map.Width);
        float scale=Math.Min(bounds.Size.X/span.X,bounds.Size.Y/span.Y);
        Vector2 Project(Vector2 p)=>bounds.GetCenter()+(Local(p)-(min+max)*.5f)*scale;
        float nearest=22*22;
        void Inspect(Vector2 a,Vector2 b,float from,float to)
        {
            if(!map.Mouse || rangeDragging || !bounds.HasPoint(pointer)) return;
            Vector2 v=b-a;
            float t=Math.Clamp((pointer-a).Dot(v)/Math.Max(v.LengthSquared(),.00001f),0,1);
            float d=pointer.DistanceSquaredTo(a+v*t);
            if(d>=nearest) return;
            nearest=d;
            map.Inspect(float.Lerp(from,to,t));
        }
        if(road.Length>0)
        {
            for(int i=0;i<road.Length;i++)
            {
                road[i]=Project(road[i]);
                if(i>0) Inspect(road[i-1],road[i],float.Lerp(start,end,(i-1f)/count),float.Lerp(start,end,(float)i/count));
            }
            float width=Math.Max(4,map.Width*scale);
            DrawPolyline(road,new Color("758398"),width+2,true);
            DrawPolyline(road,new Color("354354"),width,true);
            float previous=inset.Position.X-32;
            foreach(var turn in map.Turns)
            {
                if(turn.Apex<start || turn.Apex>end || map.RoadAt(turn.Apex) is not {} centre) continue;
                var at=Project(centre);
                if(at.X-previous<34) continue;
                previous=at.X;
                float sign=at.Y<bounds.GetCenter().Y?1:-1;
                float dy=sign*(width*.5f+14);
                var label=at+new Vector2(0,dy);
                if(label.Y<bounds.Position.Y+5 || label.Y>bounds.End.Y-4) continue;
                Line(at.X,at.Y+sign*width*.5f,label.X,label.Y-sign*7,Soft);
                Label($"T{turn.Number}",label.X,label.Y,12,Soft,bold,.5f);
            }
        }
        void Path(TracePoint[] points,bool right)
        {
            float phase=0;
            for(int i=1;i<points.Length;i++)
            {
                ref readonly var a=ref points[i-1];
                ref readonly var b=ref points[i];
                if(a.Metres>=end || b.Metres<=start || !Connected(a,b)) continue;
                float from=Math.Max(a.Metres,start),to=Math.Min(b.Metres,end);
                Vector2 p=new(a.X,a.Y),q=new(b.X,b.Y);
                var l=Project(p.Lerp(q,(from-a.Metres)/(b.Metres-a.Metres)));
                var h=Project(p.Lerp(q,(to-a.Metres)/(b.Metres-a.Metres)));
                Inspect(l,h,from,to);
                if(!right) DrawLine(l,h,HumanPaint,3,true);
                else
                {
                    float d=l.DistanceTo(h);
                    for(float k=-phase;k<d;k+=12)
                        if(k+7>0 && d>.001f) DrawLine(l.Lerp(h,Math.Max(0,k)/d),l.Lerp(h,Math.Min(d,k+7)/d),AiPaint,2.6f,true);
                    phase=(phase+d)%12;
                }
            }
        }
        Path(data.A,false); Path(data.B,true);
        map.Inspect(Math.Clamp(map.Cursor,start,end));
        if(AtMetres(data.A,map.Cursor) is {} left) Dot(Project(new(left.X,left.Y)),4,HumanPaint);
        if(AtMetres(data.B,map.Cursor) is {} right) DrawCircle(Project(new(right.X,right.Y)),7,AiPaint,false,2,true);
        Label($"{start:0}–{end:0} m",inset.Position.X+12,inset.Position.Y+14,13,White,bold);
        Label($"{map.Cursor:0} m",inset.End.X-12,inset.Position.Y+14,13,Soft,bold,1);
    }
}

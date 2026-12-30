using System;
using Godot;

namespace TrackLab;
public partial class Studio
{
    bool profile;
    float[] knotDistance=Array.Empty<float>();
    float lowHeight,highHeight,maxGrade;
    float graphLow,graphHigh;
    float dragHeight, metresPerPixel;
    const float MinElevation=-50f, MaxElevation=150f;
    void ProfileBounds()
    {
        lowHeight=highHeight=layout.Road.Length>0?layout.Road[0].Height:
            track.Points.Count>0?track.Points[0].Elevation:0;
        maxGrade=0;
        foreach(var sample in layout.Road)
        {
            lowHeight=Math.Min(lowHeight,sample.Height);
            highHeight=Math.Max(highHeight,sample.Height);
            maxGrade=Math.Max(maxGrade,Math.Abs(sample.Grade));
        }
        if (drag==Drag.Graph)
        {
            // Keep the scale fixed during drags unless a handle moves off the plot.
            graphLow=Math.Min(graphLow,lowHeight);
            graphHigh=Math.Max(graphHigh,highHeight);
            return;
        }
        float margin=Math.Max(4,(highHeight-lowHeight)*.1f);
        graphLow=lowHeight-margin;graphHigh=highHeight+margin;
    }

    static string GradeText(float grade) => Number(grade*100,"+0.0;-0.0;0.0")+"%";

    // At a crest the instantaneous slope is zero. Show the average gradient to
    // the next knot instead, so moving either end of the span gives clear feedback.
    string PointReadout(int k)
    {
        string info=$"Point {k+1:00}   ·   {Number(track.Points[k].Elevation,"0.0")} m";
        if (layout.Length<=0) return info;
        bool last=k==track.Points.Count-1;
        int a=last && !track.Closed?k-1:k, b=(a+1)%track.Points.Count;
        float run=(b==0?layout.Length:knotDistance[b])-knotDistance[a];
        if (run<=0) return info;
        float grade=(track.Points[b].Elevation-track.Points[a].Elevation)/run;
        return info+"   ·   "+GradeText(grade)+(a==k?$" to {b+1:00}":$" from {a+1:00}");
    }

    int ProfileSample(float distance)
    {
        var road=layout.Road;
        int a=0,b=road.Length-1;
        while (a+1<b)
        {
            int m=(a+b)/2;
            if (road[m].Distance<distance) a=m; else b=m;
        }
        return distance-road[a].Distance < road[b].Distance-distance ? a : b;
    }

    void ToggleElevation()
    {
        profile=!profile;
        if(profile) { hidePoints=false; if(!Selected && track.Points.Count>0) selected=0; }
        Fit();
    }
    void DrawElevation()
    {
        float width=MapWidth-124;
        var panel=new Rect2(95,Size.Y-Footer-212,width,132);
        FloatBox(panel);
        Register(panel);
        float left=panel.Position.X+22,y=panel.Position.Y;
        Label("Elevation profile",left,y+24,16,Text,bold);
        Label(Number(lowHeight)+" to "+Number(highHeight)+" m",left+165,y+24,14,Dim);
        Label("Max grade   "+Number(maxGrade*100)+"%",left+311,y+24,14,maxGrade>.2f?Warning:Dim);
        IconButton(new(panel.End.X-40,y+6,32,32),"close",ToggleElevation,"Hide elevation profile  ·  E");
        if(layout.Length<=0)
        {
            Center("Place two points to begin the elevation profile.",new(left,y+47,width-44,67),14,Dim);
            return;
        }
        Rect2 graph=new(left,y+47,width-44,67);
        Vector2 At(float distance,float elevation) => new(left+graph.Size.X*distance/layout.Length,
            graph.End.Y-graph.Size.Y*Math.Clamp((elevation-graphLow)/(graphHigh-graphLow),0,1));
        for (int j=0;j<=2;j++) {
            float yy=graph.Position.Y+graph.Size.Y*j/2;
            Line(left,yy,graph.End.X,yy,Divider);
        }
        int hover=-1;
        float best=10*10;
        if (dialog==Dialog.None && drag==Drag.None && graph.Grow(10).HasPoint(pointer))
        {
            for (int i=0;i<track.Points.Count;i++)
            {
                float d=At(knotDistance[i],track.Points[i].Elevation).DistanceSquaredTo(pointer);
                if (d<best) { best=d; hover=i; }
            }
        }
        bool inspect=hover<0 && Hot(graph);
        int focus=hover>=0?hover:selected;
        string readout="Drag a point vertically to change its height";
        Vector2 cursor=default;
        if (inspect)
        {
            var sample=layout.Road[ProfileSample((pointer.X-left)*layout.Length/graph.Size.X)];
            cursor=At(sample.Distance,sample.Height);
            readout=Number(sample.Distance/1000,"0.00")+" km   ·   "+Number(sample.Height,"0.0")+" m   ·   "+GradeText(sample.Grade);
            Vector2 map=Project(sample.Position);
            if (Canvas.HasPoint(map) && !panel.Grow(9).HasPoint(map))
            {
                Dot(map,8,Ink);
                Dot(map,5,High);
            }
        }
        else if (focus>=0 && focus<track.Points.Count)
        {
            cursor=At(knotDistance[focus],track.Points[focus].Elevation);
            readout=PointReadout(focus);
        }
        if (inspect || focus>=0) Line(cursor.X,graph.Position.Y,cursor.X,graph.End.Y,new Color(High,.55f));
        Label(readout,panel.End.X-56,y+24,14,inspect||focus>=0?Text:Dim,medium,1,width-548);
        int count=Math.Max(2,(int)Math.Min(graph.Size.X,layout.Road.Length));
        var points=new Vector2[count];
        for(int i=0;i<count;i++)
        {
            var s=layout.Road[(int)((long)i*(layout.Road.Length-1)/(count-1))];
            points[i]=At(s.Distance,s.Height);
        }
        DrawPolyline(points,High,2.4f,true);
        void Marker(int k)
        {
            var p=At(knotDistance[k],track.Points[k].Elevation);
            bool active=k==selected || k==hover;
            Dot(p,active?8:5,Ink);
            Dot(p,active?6:3.4f,active?High:Text);
            Register(new Rect2(p-new Vector2(10,10),new(20,20)),()=>
            {
                selected=k; slider=graph; BeginDrag(Drag.Graph);
            },"Drag vertically   ·   Hold Shift for fine control");
        }
        // Keep the nearest dot on top, including its hit target on dense sections.
        for (int i=0;i<track.Points.Count;i++) if(i!=hover && i!=selected) Marker(i);
        if (Selected && selected!=hover) Marker(selected);
        if (hover>=0) Marker(hover);
        if (inspect) { Dot(cursor,5,Ink); Dot(cursor,3,High); }
    }

    void StartHeightDrag()
    {
        dragHeight=track.Points[selected].Elevation;
        if (drag==Drag.Graph)
        {
            metresPerPixel=(graphHigh-graphLow)/slider.Size.Y;
            return;
        }
        metresPerPixel=(MaxElevation-MinElevation)/slider.Size.X;
        float thumb=slider.Position.X+(dragHeight-MinElevation)/metresPerPixel;
        // Grabbing the edge of the thumb should not alter the value. Clicking
        // the rest of the rail still jumps directly to the chosen height.
        if (Math.Abs(pointer.X-thumb)>9)
        {
            dragHeight=Math.Clamp(MinElevation+(pointer.X-slider.Position.X)*metresPerPixel,MinElevation,MaxElevation);
            ChangeHeight(MathF.Round(dragHeight*2)/2);
        }
    }

    void MoveHeight(float pixels,bool fine)
    {
        if (pixels==0) return;
        // Accumulate unsnapped deltas so Shift can be toggled mid-gesture.
        float scale=fine?Math.Min(.05f,metresPerPixel*.25f):metresPerPixel;
        dragHeight=Math.Clamp(dragHeight+pixels*scale,MinElevation,MaxElevation);
        ChangeHeight(fine?dragHeight:MathF.Round(dragHeight*2)/2);
    }

    void NudgeHeight(int direction,bool fine)
    {
        if (!Selected) return;
        var k=track.Points[selected];
        float height=Math.Clamp(MathF.Round(k.Elevation*10+direction*(fine?1:5))/10,MinElevation,MaxElevation);
        if (height!=k.Elevation)
            Change("Road edit",()=>track.Points[selected]=k with { Elevation=height },
                $"elevation · point={selected+1} elev={Number(height,"0.0")}m fine={fine}");
    }
    void ChangeHeight(float height)
    {
        height=Math.Clamp(MathF.Round(height*10)/10,MinElevation,MaxElevation);
        if (!Selected || height==track.Points[selected].Elevation) return;
        track.Points[selected]=track.Points[selected] with {Elevation=height};
        draggingChanged=true;
        Rebuild(true);
    }
}

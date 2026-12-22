using Godot;
using System;
using Pair = TrackLab.CornerPractice.Pair;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    Vector2 scrubbedAt;
    readonly Vector2[] leftEdge=new Vector2[Pair.Steps+1], rightEdge=new Vector2[Pair.Steps+1],
        lessonA=new Vector2[Pair.Steps+1], lessonB=new Vector2[Pair.Steps+1],
        speedsA=new Vector2[Pair.Steps+1], speedsB=new Vector2[Pair.Steps+1];

    void DrawLessonGraphs(Pair pair,Rect2 map,Rect2 graph,bool reveal=true)
    {
        var layout=example?.Course??this.layout;
        var track=example?.Track??this.track;
        var a=pair.Reference!.Path;
        var b=reveal?pair.Other?.Path:null;
        Color first=LapColor(true),second=LapColor(false);
        Box(map,Ink,8);
        Box(graph,Ink,8);
        var plot=graph.GrowIndividual(-37,-39,-18,-27);
        Vector2 min=Vector2.Inf,max=-Vector2.Inf;
        float low=float.MaxValue,high=0;
        int knot=example==null?practice!.Knot:1;
        int apexIndex=Array.FindIndex(layout.Road,s=>s.Segment==knot);
        float centre=layout.Road[apexIndex].Distance;
        for(int i=0;i<=Pair.Steps;i++)
        {
            float d=(centre+pair.Metres(i)+layout.Length)%layout.Length;
            var p=SurfaceMap.AtDistance(layout.Road,d);
            var normal=SurfaceMap.Right(layout.Road[SurfaceMap.Interval(layout.Road,d)].Tangent);
            Vector2 Point(V pos)=>new(pos.X,pos.Y);
            leftEdge[i]=Point(p-normal*track.Width*.5f);
            rightEdge[i]=Point(p+normal*track.Width*.5f);
            lessonA[i]=Point(a[i].Position);
            lessonB[i]=Point((b??a)[i].Position);
            min=min.Min(leftEdge[i]).Min(rightEdge[i]).Min(lessonA[i]).Min(lessonB[i]);
            max=max.Max(leftEdge[i]).Max(rightEdge[i]).Max(lessonA[i]).Max(lessonB[i]);
            low=Math.Min(low,Math.Min(a[i].Speed,(b??a)[i].Speed)*3.6f);
            high=Math.Max(high,Math.Max(a[i].Speed,(b??a)[i].Speed)*3.6f);
        }
        low=MathF.Floor(low/10)*10;
        high=Math.Max(low+10,MathF.Ceiling(high/10)*10);
        var scale=(map.Size-Vector2.One*32)/(max-min).Max(Vector2.One);
        Vector2 FitPoint(Vector2 p)=>map.GetCenter()+(p-(min+max)*.5f)*Math.Min(scale.X,scale.Y);
        float X(int i)=>plot.Position.X+plot.Size.X*i/Pair.Steps;
        float Y(float kmh)=>plot.End.Y-plot.Size.Y*(kmh-low)/(high-low);
        bool follow=ReviewingCorner && pointer!=scrubbedAt;
        scrubbedAt=pointer;
        if(follow && Hot(graph))
            lessonCursor=Math.Clamp((int)MathF.Round((pointer.X-X(0))*Pair.Steps/plot.Size.X),0,Pair.Steps);
        float nearest=18*18;
        for(int i=0;i<=Pair.Steps;i++)
        {
            leftEdge[i]=FitPoint(leftEdge[i]);
            rightEdge[i]=FitPoint(rightEdge[i]);
            lessonA[i]=FitPoint(lessonA[i]);
            lessonB[i]=FitPoint(lessonB[i]);
            speedsA[i]=new(X(i),Y(a[i].Speed*3.6f));
            speedsB[i]=new(X(i),Y((b??a)[i].Speed*3.6f));
            if(follow && Hot(map))
            {
                float dist=Math.Min(pointer.DistanceSquaredTo(lessonA[i]),pointer.DistanceSquaredTo(lessonB[i]));
                if(dist<nearest) {nearest=dist;lessonCursor=i;}
            }
        }
        DrawPolyline(leftEdge,Dim,1.3f,true);
        DrawPolyline(rightEdge,Dim,1.3f,true);
        foreach(float kmh in new[]{low,(low+high)*.5f,high})
        {
            Line(X(0),Y(kmh),plot.End.X,Y(kmh),Divider);
            Label(kmh.ToString("F0"),X(0)-7,Y(kmh),11,Dim,bold,1);
        }
        void Gate(int index,string label,Color color,float align)
        {
            float x=X(index);
            Line(x,plot.Position.Y,x,plot.End.Y,color);
            Label(label,x,plot.End.Y+14,11,color,bold,align);
            DrawLine(leftEdge[index],rightEdge[index],color,2,true);
        }
        int exit=pair.Index(pair.Exit);
        Gate(pair.Index(0),"0 m",Dim,.5f);
        // Keep the first corner's measured inside point in the table.
        // Mark subsequent geometric midpoints separately on a linked run.
        int count=layout.Road.Length-1;
        float last=X(pair.Index(0));
        for(int k=1;k<count;k++)
        {
            int i=(apexIndex+k)%count;
            var sample=layout.Road[i];
            float d=(sample.Distance-centre+layout.Length)%layout.Length;
            if(d>=pair.Exit) break;
            if(sample.Segment==layout.Road[(i+count-1)%count].Segment) continue;
            int turn=layout.TurnNumber(sample.Segment);
            if(turn==0) continue;
            int index=pair.Index(d);
            float xGate=X(index);
            bool fits=xGate-last>32 && X(exit)-xGate>32;
            Gate(index,fits?$"T{turn}":"",Dim,.5f);
            if(fits) last=xGate;
        }
        if(X(exit)-X(pair.Index(0))>34 && plot.End.X-X(exit)>54) Gate(exit,"Exit",Dim,.5f);
        Gate(Pair.Steps,pair.Short?"Gate":"+80 m",High,1);
        int n=lessonCursor;
        Line(X(n),plot.Position.Y,X(n),plot.End.Y,Text,1.5f);
        void Trace(Vector2[] positions,Vector2[] speeds,Color color,float radius)
        {
            DrawPolyline(positions,color,radius*.61f,true);
            DrawPolyline(speeds,color,radius*.56f,true);
            Dot(positions[n],radius+1,Ink); Dot(positions[n],radius,color);
            Dot(speeds[n],radius+1,Ink); Dot(speeds[n],radius,color);
        }
        Trace(lessonA,speedsA,first,6);
        if(b!=null) Trace(lessonB,speedsB,second,3.2f);
        float x=graph.Position.X+14,y=graph.Position.Y+17;
        Label($"A   {a[n].Speed*3.6f:F0} km/h",x,y,13,first,bold);
        if(b!=null)
        {
            Label($"B   {b[n].Speed*3.6f:F0} km/h",x+123,y,13,second,bold);
            Label("B − A   "+LessonGap(b[n].Time-a[n].Time),x+240,y,13,Text,bold);
        }
        Label(LessonMetres(pair.Metres(n))+" m",graph.End.X-16,y,13,Text,bold,1);
    }
}

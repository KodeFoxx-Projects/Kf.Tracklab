using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    Chicane chicane;
    Circuit? previewEdit;
    Layout? previewLayout;
    float chicanePull;

    void PreviewChicane()
    {
        float offset=V.Dot(Data(pointer-grab)/zoom,chicane.Right);
        float pull=Math.Clamp(MathF.Round(offset*2)/2,-chicane.Limit,chicane.Limit);
        if (chicanePull==pull) return;
        chicanePull=pull;
        previewEdit=chicane.Preview(track,layout,pull);
        previewLayout=previewEdit==null?null:Geometry.Build(previewEdit);
    }

    void FinishChicane(bool cancel)
    {
        if (!cancel && previewEdit!=null && previewLayout is { Conflict:null })
        {
            track=previewEdit;
            selected=chicane.After+2;
            draggingChanged=true;
            SetMode(Mode.Edit);
            playtest?.Write("design",$"Inserted chicane · span {chicane.After+1} · offset {Number(chicanePull)} m");
        }
        else if (!cancel && previewLayout?.Conflict is { } problem)
            Notify(ConflictAdvice(problem));
        else if (!cancel) Notify("Drag farther sideways, away from other corners");
        previewEdit=null;
        previewLayout=null;
        chicanePull=0;
        QueueRedraw();
    }

    static string ConflictAdvice(TrackConflict problem) => problem.Kind switch
    {
        ConflictKind.PitLane => "Pit crosses road  ·  Flip the pit side or move the start",
        ConflictKind.FoldedCorner => "Folded corner  ·  Open the turn or narrow the track",
        ConflictKind.ShortPit => "Pit needs 72 m  ·  Lengthen or change the straight",
        _ => "Road overlap  ·  Move these two stretches apart"
    };

    // Include a handle as well as the actual clash in the focused viewport.
    // Zooming to the centre of a long crossing alone can leave no draggable point.
    void FocusConflict(TrackConflict problem,int knot)
    {
        SetMode(Mode.Edit);
        selected=knot;
        V low=V.Min(V.Min(problem.A,problem.B),apex[knot]);
        V high=V.Max(V.Max(problem.A,problem.B),apex[knot]);
        centre=(low+high)*.5f;
        zoom=Math.Clamp(Math.Min((MapWidth-195)/(high.X-low.X+75),
            (Canvas.Size.Y-(profile?320:196))/(high.Y-low.Y+75)),.045f,4);
        UpdateCamera();
        QueueRedraw();
    }

    void ConflictBanner(TrackConflict problem)
    {
        bool both=problem.First!=problem.Second;
        string advice=ConflictAdvice(problem);
        float w=Measure(advice,13,bold)+(both?155:95);
        Rect2 panel=new(MapCentre.X-w/2,Header+16,w,44);
        FloatBox(panel);
        Label(advice,panel.Position.X+14,panel.GetCenter().Y,13,Warning,bold);
        void Focus(int knot,int offset)
        {
            Button(new(panel.End.X-65-offset,panel.Position.Y+6,58,32),$"→ {knot+1:00}",
                ()=>FocusConflict(problem,knot),hint:$"Focus point {knot+1:00}");
        }
        Focus(problem.First,both?63:0);
        if (both) Focus(problem.Second,0);
    }

    void MarkConflict(TrackConflict problem)
    {
        // Ring both locations and mark their source handles. The rings stay
        // visible on top of the road even when the two ribbons touch.
        Vector2 a=Project(problem.A), b=Project(problem.B);
        DrawLine(a,b,Shade,5,true);
        DrawLine(a,b,Warning,2,true);
        foreach (var p in new[] {a,b})
        {
            DrawCircle(p,13,Shade,false,5,true);
            DrawCircle(p,13,Warning,false,2.4f,true);
        }
        if (drag==Drag.Chicane) return;
        foreach (var k in new[] {problem.First,problem.Second})
        {
            var p=Project(apex[k]);
            DrawCircle(p,21,Shade,false,4,true);
            DrawCircle(p,21,Warning,false,2,true);
        }
    }

    void DrawDesignGuides()
    {
        if (drag==Drag.Chicane)
        {
            if (previewLayout!=null) DrawChicane(previewLayout);
            return;
        }
        if (layout.Conflict is { } problem) { MarkConflict(problem); return; }
        if (mode==Mode.Chicane)
        {
            if (drag==Drag.None && Canvas.HasPoint(pointer) &&
                Chicane.TryStart(track,layout,PickRoad(pointer),out var candidate,out _))
            {
                V arm=candidate.Centre.Tangent*(candidate.Stride*1.75f);
                var a=Project(candidate.Centre.Position-arm);
                var b=Project(candidate.Centre.Position+arm);
                DrawLine(a,b,Ink,5,true);
                DrawLine(a,b,High,2,true);
                Dot((a+b)*.5f,6,High);
            }
            return;
        }
        if (showGuide && guide!=null && mode==Mode.Edit && drag==Drag.None && toastTime<=0)
            EstimatePanel(guide);
    }

    void DrawChicane(Layout preview)
    {
        // Only redraw the new spans in 2D. Keep the existing road visible
        // underneath as a reference and avoid rebuilding the world per event.
        var points=new List<Vector2>();
        var road=preview.Road;
        for (int i=0;i<road.Length-1;i++)
        {
            var s=road[i];
            if (s.Segment<chicane.After || s.Segment>chicane.After+4 ||
                Math.Abs(V.Dot(s.Position-chicane.Centre.Position,chicane.Centre.Tangent))>chicane.Stride*2.15f) continue;
            points.Add(Project(s.Position));
        }
        if (points.Count<2) return;
        var path=points.ToArray();
        float width=Math.Max(4,track.Width*zoom);
        DrawPolyline(path,preview.Conflict==null?High:Warning,width+4,true);
        DrawPolyline(path,Shade,width,true);
        for (int i=0;i<road.Length-1;i++)
        {
            var a=road[i];
            if (a.Segment<chicane.After || a.Segment>chicane.After+4 || !(a.LeftKerb||a.RightKerb) ||
                Math.Abs(V.Dot(a.Position-chicane.Centre.Position,chicane.Centre.Tangent))>chicane.Stride*2.15f) continue;
            var b=road[i+1];
            float edge=track.Width*.5f;
            void Edge(int side) => DrawLine(Project(a.Position+side*edge*SurfaceMap.Right(a.Tangent)),
                Project(b.Position+side*edge*SurfaceMap.Right(b.Tangent)),(int)(a.Distance/4)%2==0?Colors.White:SlowColor,
                Math.Max(2,zoom*1.8f),true);
            if (a.LeftKerb) Edge(-1);
            if (a.RightKerb) Edge(1);
        }
        var mid=chicane.Centre;
        V arm=mid.Tangent*(chicane.Stride*1.75f);
        DrawDashedLine(Project(mid.Position-arm),Project(mid.Position+arm),Colors.White,1.8f,6);
        if (preview.Conflict is { } problem) MarkConflict(problem);
    }

    void ChicaneReadout()
    {
        if (previewLayout==null || previewEdit==null)
        {
            Banner(Math.Abs(chicanePull)<3?"Drag sideways to choose the first turn":"Move away from the boundary or nearby points",High);
            return;
        }
        if (previewLayout.Conflict is { } problem) { Banner(ConflictAdvice(problem),Warning); return; }
        int a=chicane.After+2,b=a+1;
        string direction=chicanePull<0?"Left–right":"Right–left";
        string Radius(int i)=>"R"+Number(previewLayout.Radii[i])+" m";
        string Elevation(int i)=>Number(previewEdit.Points[i].Elevation)+" m";
        Banner($"{direction}   ·   {Radius(a)} / {Radius(b)}   ·   Height {Elevation(a)} → {Elevation(b)}",High);
    }

    void SelectEstimateCar(CarClass type)
    {
        if(carClass!=type) selectedTyres=null;
        carClass=type;
        SavePreferences();
        if (guide==null) return;
        bool visible=route.Visible;
        BuildLine();
        route.Visible=visible;
        QueueRedraw();
    }

    void EstimatePanel(RaceLine line)
    {
        var panel=new Rect2(MapCentre.X-253,Header+15,506,46);
        FloatBox(panel);
        Register(panel);
        Choice(new(panel.Position+new Vector2(6,5),new(194,36)),CarNames,(int)carClass,
            n=>SelectEstimateCar((CarClass)n));
        string caption="Select a bend for braking estimates";
        if (Selected && layout.Radii[selected]>0)
        {
            int target=ProfileSample(knotDistance[selected]);
            int point=BrakeModel.BrakePoint(layout,brakeSpeeds,target);
            string zone="No heavy braking";
            if (point>=0)
            {
                float distance=Mathf.PosMod(knotDistance[selected]-layout.Road[point].Distance,layout.Length);
                zone=$"Brake {Number(distance,"0")} m prior";
                Vector2 marker=Project(line.Positions[point]);
                if (Canvas.HasPoint(marker))
                {
                    Dot(marker,8,Shade); Dot(marker,6,SlowColor); Dot(marker,2.5f,Colors.White);
                }
            }
            caption=$"Est. apex {Number(brakeSpeeds[target]*3.6f,"0")} km/h   ·   {zone}";
        }
        Label(caption,panel.Position.X+213,panel.GetCenter().Y,13,Text,bold,0,284);
    }
}

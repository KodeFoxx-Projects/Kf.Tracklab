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
        {
            LogDesign($"Road edit rejected · chicane · span={chicane.After+1} offset={Number(chicanePull)}m · conflict={problem.Kind}");
            Notify(ConflictAdvice(problem));
        }
        else if (!cancel)
        {
            LogDesign($"Road edit rejected · chicane · span={chicane.After+1} offset={Number(chicanePull)}m · reason=insufficient offset");
            Notify("Drag farther sideways, away from other corners");
        }
        else if (chicanePull != 0)
        {
            LogDesign($"Road edit cancelled · chicane · span={chicane.After+1} offset={Number(chicanePull)}m");
        }
        previewEdit=null;
        previewLayout=null;
        chicanePull=0;
        QueueRedraw();
    }

    static string ConflictAdvice(TrackConflict problem) => problem.Kind switch
    {
        ConflictKind.WaterSpan => "Water crossing  ·  Build or repair the bridge for 6 m clearance",
        ConflictKind.PitLane => "Pit crosses road  ·  Flip the pit side or move the start",
        ConflictKind.PitBank => Geometry.PitBankAdvice,
        ConflictKind.FoldedCorner => "Folded corner  ·  Open the turn or narrow the track",
        ConflictKind.ShortPit => "Pit needs 72 m  ·  Lengthen or change the straight",
        _ => "Overlap  ·  Separate roads or bridge with 6 m clearance"
    };

    bool BridgeKey(Key code)
    {
        if(!Plan || profile || drag!=Drag.None || toastTime>0) return false;
        if(layout.Conflict is {Kind:ConflictKind.WaterSpan} water && code is Key.J or Key.Enter or Key.KpEnter)
        {
            BridgeLake();
            return true;
        }
        if(!track.Closed || layout.Conflict is not {Kind:ConflictKind.Overlap} clash || clash.First==clash.Second) return false;
        if(code is Key.Left or Key.Right)
        {
            selected=code==Key.Left?clash.First:clash.Second;
            QueueRedraw();
            return true;
        }
        if(code is not (Key.Enter or Key.KpEnter) || selected!=clash.First && selected!=clash.Second) return false;
        BuildBridge(selected,selected==clash.First?clash.Second:clash.First);
        return true;
    }

    void BuildBridge(int upper,int lower)
    {
        int next=(upper+1)%track.Points.Count, opposite=(lower+1)%track.Points.Count;
        var points=track.Points;
        float target=Math.Max(points[lower].Elevation,points[opposite].Elevation)+Geometry.BridgeClearance+2;
        if(target>MaxElevation || upper==opposite || next==lower)
        {
            string reason="Use separate spans with room to raise both ends";
            LogDesign($"Flyover bridge rejected · upper={upper+1} over={lower+1} · reason={reason}");
            Notify(reason);
            return;
        }
        var candidate=track.Copy();
        foreach(int k in new[]{upper,next})
            candidate.Points[k]=points[k] with {Elevation=Math.Max(target,points[k].Elevation)};
        var proposed=Geometry.Build(candidate);
        if(proposed.Intersects || !proposed.HasBridge)
        {
            string reason=proposed.Conflict is {Kind:ConflictKind.PitLane or ConflictKind.PitBank} pit?ConflictAdvice(pit):
                "Open the crossing angle or adjust elevations for 6 m clearance";
            LogDesign($"Flyover bridge rejected · upper={upper+1} over={lower+1} · reason={reason}");
            Notify(reason);
            return;
        }
        int before=(upper+points.Count-1)%points.Count;
        if(Array.Exists(proposed.Road,s=>(s.Segment==before || s.Segment==upper || s.Segment==next) &&
            Math.Abs(s.Grade)>.15f))
        {
            string reason="Bridge ramp too steep  ·  Lengthen the approaches or raise nearby points";
            LogDesign($"Flyover bridge rejected · upper={upper+1} over={lower+1} · reason={reason}");
            Notify(reason);
            return;
        }
        history.Push(track);
        track=candidate;
        selected=upper;
        Commit(proposed);
        BridgeCue();
        LogDesign($"Flyover bridge built · span={upper+1}-{next+1} over={lower+1} · deck={Number(track.Points[upper].Elevation)}m");
        Notify($"Bridge {upper+1:00}–{next+1:00}  ·  Adjust heights in the elevation profile");
    }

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
        if(both && problem.Kind==ConflictKind.Overlap)
        {
            FlyoverChoices(problem);
            return;
        }
        if(problem.Kind==ConflictKind.WaterSpan)
        {
            bool repair=problem.First>=0 && problem.First<track.Points.Count && track.Points[problem.First].WaterBridge;
            string title=repair?"Lake bridge needs clearance":"Road crosses water";
            string action=repair?"Repair bridge":"Build bridge";
            float actionW=Measure(action,13,bold)+28;
            float bannerW=Math.Max(Measure(title,13,bold)+actionW+172,380);
            Rect2 banner=new(MapCentre.X-bannerW/2,Header+16,bannerW,44);
            FloatBox(banner);
            Register(banner);
            Label(title,banner.Position.X+14,banner.GetCenter().Y,13,Warning,bold);
            Button(new(banner.End.X-130-actionW,banner.Position.Y+6,actionW,32),action,BridgeLake,primary:true,
                hint:repair?"Raise deck and ease approaches in one undo step (J / Enter)":"Auto-elevate crossing and ease approaches (J / Enter)");
            Button(new(banner.End.X-124,banner.Position.Y+6,58,32),$"→ {problem.First+1:00}",
                ()=>FocusConflict(problem,problem.First),hint:$"Focus point {problem.First+1:00}");
            Button(new(banner.End.X-62,banner.Position.Y+6,56,32),$"→ {problem.Second+1:00}",
                ()=>FocusConflict(problem,problem.Second),hint:$"Focus point {problem.Second+1:00}");
            return;
        }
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

    void FlyoverChoices(TrackConflict crossing)
    {
        Rect2 panel=new(MapCentre.X-266,Header+12,532,62);
        FloatBox(panel);
        Register(panel);
        float x=panel.Position.X,y=panel.Position.Y;
        Label("Build a flyover",x+14,y+16,15,Text,bold);
        Label("6 m min. clearance",x+14,y+33,11,Dim);
        string keys=track.Closed && !profile ? usingPad?"← →   /   A":"← →   /   Enter":"Choose upper road";
        Label(keys,x+14,y+48,11,High,bold);

        // Use the bearing of each actual span. The continuous rail and labels
        // still explain the choice when the two colours are hard to distinguish.
        Vector2 Bearing(int k) => Screen(track.Points[(k+1)%track.Points.Count].Position-
            track.Points[k].Position).Normalized();
        void Option(int upper,int lower,float left)
        {
            var area=new Rect2(left,y+6,144,50);
            if(selected==upper || Hot(area)) Box(area.Grow(2),High,8);
            Box(area,Hot(area)?Divider:Hover,6);
            var c=new Vector2(left+26,y+31);
            Dot(c,21,Shade);
            var a=Bearing(upper);
            var b=Bearing(lower);
            DrawLine(c-b*17,c+b*17,new Color("ffc068"),5,true);
            DrawLine(c-a*17,c+a*17,Shade,11,true);
            DrawLine(c-a*17,c+a*17,AiPaint,6,true);
            DrawDashedLine(c-a*16,c+a*16,Shade,1,3);
            Label($"Raise {upper+1:00}–{(upper+1)%track.Points.Count+1:00}",left+54,y+22,13,Text,bold);
            Label($"Over span {lower+1:00}",left+54,y+40,11,Dim);
            Register(area,()=>BuildBridge(upper,lower),$"Raise span from point {upper+1:00} · 6 m clearance required",PadFocus.Item);
            Button(new(left+148,y+6,42,50),$"→{upper+1:00}",()=>FocusConflict(crossing,upper),
                hint:$"Focus point {upper+1:00}");
        }
        Option(crossing.First,crossing.Second,x+136);
        Option(crossing.Second,crossing.First,x+336);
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
        if (EstimateVisible) EstimatePanel(guide!);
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

    bool EstimateVisible=>Plan && showGuide && guide!=null && mode==Mode.Edit && drag==Drag.None && toastTime<=0;
    void StepEstimate(int step)=>SelectEstimateCar(ClassOrder[(ClassTab+step+ClassOrder.Length)%ClassOrder.Length]);

    void SelectEstimateCar(CarClass type)
    {
        if(carClass!=type)
        {
            selectedTyres=null;
            // A second button can arrive before redraw. The previous body's
            // variant and pattern indices need not exist in this class.
            if(dialog==Dialog.Setup) targets.Clear();
        }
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
        var panel=new Rect2(MapCentre.X-388,Header+15,776,46);
        FloatBox(panel);
        Register(panel);
        Choice(new(panel.Position+new Vector2(6,5),new(512,36)),ClassLabels,ClassTab,
            n=>SelectEstimateCar(ClassOrder[n]));
        string caption=usingPad?"D-pad ← → Car  ·  LB/RB Bend":"PgUp/PgDn Car  ·  ← → Bend";
        if (Selected && layout.Radii[selected]>0)
        {
            int target=ProfileSample(knotDistance[selected]);
            int point=BrakeModel.BrakePoint(layout,brakeSpeeds,target);
            string zone="No hard braking";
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
            caption=$"Apex {Number(brakeSpeeds[target]*3.6f,"0")} km/h  ·  {zone}";
        }
        Label(caption,panel.Position.X+528,panel.GetCenter().Y,13,Text,bold,0,240);
    }
}

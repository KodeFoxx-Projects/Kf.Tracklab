using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Keep the latest traversal of each short stretch for each driver. These
    // are measured positions, independent of lap times, ghosts and AI plans.
    readonly record struct Stroke(V From,V To,bool AI,int Slot,float Station);
    sealed class ComparisonTrace(float length)
    {
        readonly int cells=Math.Clamp((int)(length/2),1,16384);
        public readonly Dictionary<int,Stroke> Strokes=new();
        public int Capacity=>2*cells;
        public bool HasAI,HasHuman;
        V previous,gate;
        float progress;
        bool continuous,previousAI,haveGate;

        public void Break() => continuous=haveGate=false;

        // Interpolate at fixed road distances so a later lap replaces the
        // same section even if it is faster. Never link unrelated endpoints.
        public Stroke? Sample(float d,V position,bool ai,float station=0)
        {
            float step=d-progress;
            if(step< -length*.5f) step+=length;
            float spacing=length/cells;
            if(previousAI!=ai || step<0 || step>=spacing || V.DistanceSquared(previous,position)>4)
                Break();
            Stroke? result=null;
            if(continuous && step>0)
            {
                int cell=Math.Min(cells-1,(int)(progress/spacing));
                if(cell!=Math.Min(cells-1,(int)(d/spacing)))
                {
                    float end=cell==cells-1?length:(cell+1)*spacing;
                    var point=V.Lerp(previous,position,Math.Clamp((end-progress)/step,0,1));
                    // The cell cap stretches each interval beyond 6 m on very long circuits.
                    float maxChord=Math.Max(6,1.5f*spacing);
                    float chord2=V.DistanceSquared(gate,point);
                    if(haveGate && chord2>.01f && chord2<maxChord*maxChord)
                    {
                        int key=cell*2+(ai?1:0);
                        int slot=Strokes.TryGetValue(key,out var old)?old.Slot:Strokes.Count;
                        var stroke=new Stroke(gate,point,ai,slot,station);
                        Strokes[key]=stroke;
                        HasAI|=ai;
                        HasHuman|=!ai;
                        result=stroke;
                    }
                    gate=point;
                    haveGate=true;
                }
            }
            previous=position;
            progress=d;
            previousAI=ai;
            continuous=true;
            return result;
        }
    }

    ComparisonTrace? comparison;
    readonly MultiMeshInstance3D comparisonMesh=new()
    {
        Name="DriverComparison",Visible=false,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
    };
    static readonly Color HumanPaint=new("ff8733"), AiPaint=new("02dcff");

    void ClearComparison()
    {
        if(comparison==null) return;
        comparison=null;
        comparisonMesh.Visible=false;
        comparisonMesh.Multimesh.VisibleInstanceCount=0;
        comparisonMesh.Multimesh.InstanceCount=0;
        if(view==View.Race && practice==null) route.Visible=CurrentGuide;
    }

    void ComparisonStep()
    {
        if(comparison==null) return;
        if(!recordTelemetry || runId.Length==0) { ClearComparison(); return; }
        // Use the same legal boundary as the coach. One tyre can still
        // hold the painted line while the outside pair touches grass.
        if(race.SectorStatus==SplitStatus.Empty ||
            race.StagingCrash || race.NeedsRecovery || race.Gear<0 || race.Speed<1 ||
            race.Surface==Surface.Pit || !race.WithinTrackLimits)
        { comparison.Break(); return; }
        if(comparison.Sample(race.Progress,race.Position,race.AutoDrive,race.SceneStation) is { } stroke && comparisonMesh.Visible)
            PaintStroke(stroke);
    }

    void PaintStroke(Stroke stroke)
    {
        var mesh=comparisonMesh.Multimesh;
        var delta=stroke.To-stroke.From;
        var mid=(stroke.From+stroke.To)*.5f;
        // The narrow orange stroke leaves both cyan edges visible on overlap.
        var across=V.Normalize(SurfaceMap.Right(delta))*(stroke.AI?.85f:.43f);
        // Paint may be switched on a lap later, on the other deck of a crossing.
        int road=layout.HasBridge?SurfaceMap.Interval(layout.Road,stroke.Station):-1;
        float start=DrivingHeight(stroke.From,road),end=DrivingHeight(stroke.To,road);
        float slope=DrivingHeight(mid+across*.5f,road)-DrivingHeight(mid-across*.5f,road);
        var basis=new Basis(World(across,slope),Vector3.Up,World(-delta,start-end)*1.03f);
        mesh.SetInstanceTransform(stroke.Slot,new Transform3D(basis,World(mid,(start+end)*.5f+(stroke.AI?.13f:.16f))));
        mesh.SetInstanceColor(stroke.Slot,stroke.AI?AiPaint:HumanPaint);
        if(mesh.VisibleInstanceCount<=stroke.Slot) mesh.VisibleInstanceCount=stroke.Slot+1;
    }

    void ToggleComparison()
    {
        if(comparison==null || !recordTelemetry || runId.Length==0)
        { Notify("Enable telemetry before starting a run to compare lines"); return; }
        comparisonMesh.Visible=!comparisonMesh.Visible;
        route.Visible=CurrentGuide;
        if(comparisonMesh.Visible)
        {
            var mesh=comparisonMesh.Multimesh;
            mesh.InstanceCount=comparison.Capacity;
            mesh.VisibleInstanceCount=0;
            foreach(var stroke in comparison.Strokes.Values) PaintStroke(stroke);
            string human=comparison.HasHuman?"You · orange":"Awaiting you · orange";
            string ai=comparison.HasAI?"AI · cyan":"Awaiting AI · cyan";
            Notify($"{human}  /  {ai}  /  J hides lines only · still recording");
        }
        else Notify("Comparison hidden · still recording");
        QueueRedraw();
    }

    void VerifyComparisonOverlay(Action<bool,string> check)
    {
        if(!isolated) throw new InvalidOperationException("Comparison checks require a test profile");
        check(comparison is {HasAI:true,HasHuman:false},"recorded live AI sections");
        bool guideWasVisible=route.Visible;
        using var toggle=new InputEventKey{Keycode=Key.J,Pressed=true};
        RaceInput(toggle);
        check(comparisonMesh.Visible && !route.Visible &&
            comparisonMesh.Multimesh.VisibleInstanceCount==comparison!.Strokes.Count,"comparison paint visible");
        ToggleComparison();
        check(!comparisonMesh.Visible && route.Visible==guideWasVisible,"guide restored");
        var test=new ComparisonTrace(100);
        void Pass(int start,int end,bool ai)
        {
            for(int i=start;i<=end;i++) test.Sample(i%100,new V(i,ai?1:0),ai);
        }
        Pass(95,102,false);
        check(test.HasHuman && test.Strokes.Count==3,"partial human path across finish");
        Pass(103,104,true);
        test.Break();
        Pass(105,106,true);
        Pass(154,156,true);
        check(!test.HasAI,"handoff, pit and jump leave gaps");
        Pass(157,158,true);
        Pass(195,202,true);
        Pass(295,302,false);
        check(test.HasAI && test.Strokes.Count==7,"independent drivers and bounded replacement");
        GD.Print("Live comparison paint, partial laps, gaps and guide restore passed");
    }
}

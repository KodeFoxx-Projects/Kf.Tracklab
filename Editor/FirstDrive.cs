using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    // Keep the designer, undo stack, reference map and garage intact. Only
    // ordinary hotlaps record progress, using the edited layout's own key.
    sealed class FirstDriveState(Studio game)
    {
        public readonly Circuit Original=game.track;
        public readonly int Selection=game.selected,Conditions=game.conditions;
        public readonly TyreCompound? Tyres=game.selectedTyres;
        public readonly RunPlan Plan=game.program;
        public readonly bool Pilot=game.autopilot;
        public bool Ready;
        public float Baseline;
        public int Knot=-1,Interrupted=-1;
        public string Reason="",LapStatus="";
        public CornerPass? Attempt;
        public float Through;
        public readonly Dictionary<int,(CornerPass Pass,float Through)> Targets=new();

        public void Observe(LineCoach coach)
        {
            coach.MeasuredExit+=(k,pass,seconds,ai)=>
            {
                if(ai)
                {
                    if(Baseline==0 && game.race.FlyingLap) Targets[k]=(pass,seconds);
                    return;
                }
                Knot=k;
                Attempt=pass;
                Through=seconds;
                Interrupted=-1;
                LapStatus="";
            };
            coach.Interrupted+=(k,why)=>{ Interrupted=k; Reason=why; };
        }

        public void Crossing(bool valid,int owners,float seconds,int lap)
        {
            if(Baseline==0)
            {
                if(valid && owners==1) { Baseline=seconds; Ready=true; }
                else Targets.Clear();
            }
            if(Attempt?.SourceLap==lap)
                LapStatus=!valid?"Invalid lap · Clean corner kept":owners==3?
                    "Shared lap · Clean corner kept":"Solo lap · Clean corner";
        }
    }

    FirstDriveState? firstDrive;
    Rect2 firstDriveButton;
    int firstShape=1;
    Circuit firstCopy=null!;
    Layout firstLayout=null!;
    static readonly int[] firstRadii=[30,48,72];
    static readonly string[] firstShapes=["Tight   30 m","Original   48 m","Open   72 m"];

    void OpenFirstDrive()
    {
        FirstShape(firstShape);
        Open(Dialog.FirstDrive);
    }

    void FirstShape(int i)
    {
        firstShape=i;
        firstCopy=examples.Single(c=>c.Name=="Meadow Club").Copy();
        firstCopy.Name=$"First drive · Meadow Club · {firstRadii[i]} m";
        firstCopy.PreviewTitle=firstCopy.Name;
        firstCopy.Points[1]=firstCopy.Points[1] with {Radius=firstRadii[i]};
        firstLayout=Geometry.Build(firstCopy);
        QueueRedraw();
    }

    void BeginFirstDrive(bool drill)
    {
        if(!home || firstDrive!=null) return;
        FlushSession(force:false);
        if(saveFailed) return;
        EnterStudio();
        Open(Dialog.None);
        firstDrive=new(this);
        track=firstCopy;
        selected=1;
        Rebuild(prepared:firstLayout);
        if(drill) { StartGuidedCorner(); return; }
        autopilot=true;
        program=RunPlan.Push;
        selectedTyres=TyreOptions.Default(carClass);
        conditions=0;
        StartSession();
        if(runId=="") { EndSession(); Notify("Recording unavailable. Check local storage."); return; }
        FastForward(); FastForward();
    }

    void LeaveFirstDrive(bool drill)
    {
        if(firstDrive is not {} state || keepStint) return;
        firstDrive=null;
        track=state.Original;
        selected=state.Selection;
        program=state.Plan;
        conditions=state.Conditions;
        selectedTyres=state.Tyres;
        autopilot=state.Pilot;
        Rebuild();
        UpdateCamera();
        if(drill) { Welcome(); OpenFirstDrive(); }
    }

    void CheckFirstDrive()
    {
        if(firstDrive is not {Ready:true} state || racePaused || !race.AutoDrive ||
            race.PitRequested || race.NeedsRecovery || race.StagingCrash || deskOpen || mixOpen ||
            confirmExit || dialog!=Dialog.None) return;
        state.Ready=false;
        multiplier=1;
        PauseRace(true);
        Open(Dialog.FirstDrive);
    }

    void DrawFirstDrive()
    {
        var area=new Rect2((Size-new Vector2(740,504))*.5f,new(740,504));
        Register(area);
        FloatBox(area,16);
        Box(area,Panel,16);
        float x=area.Position.X+28,y=area.Position.Y;
        Label("First drive",x,y+40,26,Text,bold);
        Label(CarNames[ClassId]+"    /    Dry    /    Push",x+684,y+40,14,Dim,bold,1);
        Line(x,y+64,x+684,y+64,Divider);
        if(firstDrive is {} state) { FirstDriveReview(state,x,y); return; }
        Label("Shape a turn on a copy of Meadow Club",x,y+96,20,Text,bold);
        Label("Your current circuit stays in the designer. Try a different radius and watch the bend change.",x,y+126,14,Dim);
        var map=new Rect2(x,y+150,272,169);
        Box(map,Ink,10);
        Vector2 Plot(System.Numerics.Vector2 p)=>map.GetCenter()+new Vector2(p.X,p.Y)*.45f;
        var path=firstLayout.Road.Select(p=>Plot(p.Position)).ToArray();
        DrawPolyline(path,Soft,4,true);
        var point=Plot(Array.Find(firstLayout.Road,p=>p.Segment==1).Position);
        Dot(point,10,High);
        Label($"T{firstLayout.TurnNumber(1)}",point.X-26,point.Y-14,13,High,bold);
        Label("1     Watch the AI",x+298,y+171,16,Text,bold);
        Label("The car runs at 4× and pauses after a clean timed lap.",x+298,y+196,14,Dim);
        Label("2     Try a different line",x+298,y+238,16,Text,bold);
        Label("Take the wheel before entry and stay in bounds",x+298,y+262,14,Dim);
        Label("until 80 m past the exit. Pause to review the result.",x+298,y+284,14,Dim);
        Choice(new(x,y+333,684,42),firstShapes,firstShape,FirstShape);
        Label(recordTelemetry?"Hotlap saves local runs and lessons. Private practice leaves both untouched.":
            "Recording is off. Enable local run history to teach the AI, or practise privately.",x,y+406,15,Dim);
        Button(new(x,y+436,110,42),"Back",CancelDialog);
        Button(new(x+124,y+436,246,42),"Practise privately",()=>BeginFirstDrive(true),hint:"Compare lines without teaching");
        Button(new(x+384,y+436,300,42),recordTelemetry?"Start recorded hotlap":"Enable recording",
            recordTelemetry?()=>BeginFirstDrive(false):ToggleRecording,primary:true,padDefault:true,hint:"First drive recording");
    }

    void FirstDriveReview(FirstDriveState state,float x,float y)
    {
        Label(state.Baseline>0?$"AI baseline    {LapClock.Seconds(state.Baseline)} s":"Waiting for a clean AI lap",
            x,y+102,21,Text,bold);
        Label($"Hand over with Tab or {PadButtonName(padButtons[3])}. Open this page from Pause → First drive.",x,y+134,15,Dim);
        Box(new(x,y+158,684,194),Ink,10);
        float l=x+19;
        int k=state.Knot;
        var lesson=k<0?null:coach?.Lesson(k);
        bool review=Reviewable(lesson) && sessionMap!=null;
        if(state.Attempt is {} pass)
        {
            int turn=layout.TurnNumber(k);
            Label($"T{turn}    /    Your clean pass    {pass.Seconds:F3} s",l,y+189,18,Text,bold);
            string note=state.LapStatus!=""?state.LapStatus:!race.LapValid?"Invalid lap · Clean corner kept":
                owners==3?"Shared control · Clean corner kept":"Clean through the extra 80 m";
            Label(note,l,y+217,14,Text,bold);
            if(state.Targets.TryGetValue(k,out var ai))
                Label($"You − AI    /    Exit speed   {(pass.Exit-ai.Pass.Exit)*3.6f:+0.0;-0.0;0.0} km/h     ·     Exit +80 m   {LessonGap(state.Through-ai.Through)}",
                    l,y+249,15,Text,bold);
            else Label("No matching AI baseline for this turn.",l,y+249,15,Dim);
            string decision=FirstDriveDecision(turn,lesson,pass);
            Label(decision,l,y+281,15,Text,medium,0,644);
            Label("Compare shows the saved passes. A slower try can leave an earlier line in place.",l,y+316,14,Dim);
        }
        else
        {
            Label($"Try T{layout.TurnNumber(1)}   /   Change one thing",l,y+196,18,Text,bold);
            Label("Brake in a straight line. Turn in, then unwind as you feed in power.",l,y+233,16,Text);
            Label("Stay in control from before the entry to 80 m past the exit.",l,y+267,16,Text);
            Label("A shared or invalid lap can still contain a usable clean corner.",l,y+310,14,Dim);
        }
        string info=state.Interrupted>=0?$"T{layout.TurnNumber(state.Interrupted)} excluded · {state.Reason}. Try a clean approach and exit.":
            "A shared lap never counts as a solo record.";
        Label(info,x,y+383,15,state.Interrupted>=0?Warning:Dim,medium,0,684);
        Button(new(x,y+430,124,44),"Leave",()=>{Open(Dialog.None);EndSession();Welcome();},hint:"Leave first drive");
        Button(new(x+135,y+430,132,44),"Retry",()=>{Open(Dialog.None);RestartFirstDrive();},hint:"Retry first drive");
        Button(new(x+278,y+430,154,44),"Compare lines",review?()=>{
            Open(Dialog.None);sessionMap!.OpenLesson(sessionMap.Turns.First(t=>t.Knot==k));
        }:null,hint:"Compare taught lines");
        bool switchNow=state.Baseline>0 && race.AutoDrive && !race.PitRequested && !race.NeedsRecovery && !race.StagingCrash;
        Button(new(x+443,y+430,241,44),switchNow?"Take the wheel":"Resume",()=>{
            Open(Dialog.None);
            if(switchNow) SwitchDriver("first-drive");
            PauseRace(false);
        },primary:true,padDefault:true,hint:"Resume first drive");
    }

    string FirstDriveDecision(int turn,CornerLesson? lesson,CornerPass pass)
    {
        if(lesson is {Pending:true} && lessonTrials!=null)
            return "Saved · Testing the exit and lap with a private AI run";
        if(lesson is {Active:true} && !ReferenceEquals(pass,lesson.Human))
            return $"T{turn} · AI kept your earlier line. This attempt did not replace it.";
        if(lesson is {Active:false,Pending:false,Simulated:false,Regressions:<2,Reference:{} ai})
        {
            string reason=pass.Entry>ai.Entry+Math.Max(2,ai.Entry*.05f)?"Try matching the entry speed.":
                pass.Seconds>ai.Seconds?"The AI was faster through the turn.":
                pass.Seconds>=ai.Seconds-.02f?"The gain did not exceed 0.020 s.":
                pass.Exit<ai.Exit-1.5f?"Too much speed was lost on exit.":"No confirmed exit gain.";
            return $"T{turn} · AI kept its line. {reason}";
        }
        return LessonDetail(turn,lesson);
    }

    void RestartFirstDrive()
    {
        EndSession();
        FirstShape(firstShape);
        Welcome();
        BeginFirstDrive(false);
    }
}

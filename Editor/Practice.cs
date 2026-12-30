using Godot;
using System;
using System.Text.Json;

namespace TrackLab;
public partial class Studio
{
    sealed record LineMemory(LineChoice Winner,LineEvidence[] Evidence);
    static readonly string[] LineNames=["Reference","Late apex","Wide entry","Compromise","V-line","Kerb"];
    static readonly string[] UnpaintedLines=LineNames[..^1];
    static readonly string[] LineCues=["reference","lateapex","wideentry","compromise","vline","linecoach"];
    CornerPractice? practice;
    bool wantManual;
    void StartCornerPractice()=>StartCornerPractice(false);
    void StartCornerPractice(bool guided)
    {
        if(!Selected || !track.Closed || !CornerPractice.CanStart(layout,selected))
        { Notify("Choose a rounded corner on a clear circuit."); return; }
        PrepareDrivingRoad();
        if(guide==null) BuildLine();
        example=null;
        practice=new(track,layout,guide!,carClass,selected,driveAssist);
        if(guided) practice.Guide();
        wantManual=false;
        StartSession();
        SetDrill(LineChoice.Reference);
    }
    void SetDrill(LineChoice choice)
    {
        if(practice==null) return;
        coach?.FinishDrill(false,false);
        practice.Retry(choice,wantManual);
        runLap++;
        ClearRecovery(); ResetRadio();
        damage=mistakes=impacts=mark=0;
        stamping=false;
        rubber.Multimesh.VisibleInstanceCount=0;
        livePlume.Clear();
        model.Repair(); details.ResetEquipment();
        pendingTicks=0; multiplier=1;
        racePaused=false;
        sound.Silence(muted);
        facing=race.Forward;
        ResetDirector(); UpdateVehicle(0); FollowCar(0);
        DrawRoute(practice.Path);
        route.Visible=true;
        Brief($"Turn {layout.TurnNumber(practice.Knot)} · {LineNames[(int)choice]} · "+(wantManual?"Manual":"AI"));
        Radio("",LineCues[(int)choice]);
        Radio("","tryline",true);
        QueueRedraw();
    }
    void FinishDrill()
    {
        var p=practice!;
        if(p.Lesson is {} pair)
        {
            if(p.Valid && !pair.Rejected) playtest?.Write("corner-markers",p.MarkerReport());
            lessonCursor=pair.Index(0);
            sound.PauseDriving();
            QueueRedraw();
            return;
        }
        coach?.FinishDrill(p.Valid,p.Manual);
        FlushTelemetry();
        if(runId.Length>0) telemetry?.Lap(runId,new(runLap,p.Manual?"Manual":"AI",p.Time,p.Valid,0,0,0));
        if(!p.Manual && p.Valid && runId.Length>0)
            telemetry?.SaveLine(lineKey,p.Knot,JsonSerializer.Serialize(new LineMemory(p.LearnedLine,p.ExportEvidence())));
        if(p.Valid) playtest?.Write("corner-markers",p.MarkerReport());
        Brief(p.Valid ? $"Turn {layout.TurnNumber(p.Knot)} · {LineNames[(int)p.Choice]} {p.Time:F3} s · exit {p.ExitSpeed*3.6f:F1} km/h":"Invalid attempt · retry");
        if(p.HasReference && p.Valid && !p.Manual && p.Choice!=LineChoice.Reference)
        {
            if(p.LearnedLine==p.Choice || p.Delta>=0)
            {
                Radio("",p.LearnedLine==p.Choice?"linewin":"lineback");
                Radio("","heard",true);
            }
        }
        sound.PauseDriving();
        QueueRedraw();
    }
    void PracticeHud()
    {
        var p=practice!;
        if(p.Lesson is {} pair)
        {
            if(p.Finished) DrawLessonReview(p,pair);
            else DrawGuidedDrive(p);
            return;
        }
        float x=Size.X/2-331,y=Size.Y-157;
        Glass(x,20,662,64,.9f,.78f);
        Label($"TURN {layout.TurnNumber(p.Knot)}    /    {CarNames[ClassId]}    /    "+(p.Finished?p.Valid?"RESULT":"INVALID":p.Running?race.AutoDrive?"AI RUN":"YOUR TURN":"ROLLING START"),x+16,41,14,White,bold);
        Label($"Learned   /   {LineNames[(int)p.LearnedLine]}",x+646,41,14,GoColor,bold,1);
        Label("Entry    "+Kmh(p.EntrySpeed)+"      Min    "+Kmh(p.MinSpeed)+"      Exit    "+Kmh(p.ExitSpeed)+"   km/h",x+16,67,15,White,medium);
        Label(p.Time.ToString("0.000")+" s",x+646,67,17,White,bold,1);
        Glass(x,y,662,137,.92f,.85f);
        string info=p.Finished ? !p.Valid?"Attempt invalid. Retry from the same approach.":p.HasReference?
            $"Against reference   {p.Delta:+0.000;-0.000;0.000} s    /    Repeat a faster line twice to learn it.":"Run an AI reference for a comparison.":
            p.Manual?"Take the wheel at the gate. Beat the AI through the exit to teach your line.":"Pick a line to restart from the same approach.";
        if(p.Manual && p.Finished && p.Valid)
            info=coach==null?"Recording off. Enable it in Run history to teach the AI.":
                coach.LastSplit.Length==0?"No clean corner split. Stay within track limits and try again.":
                coach.LastSplit+"    /    "+(coach.Learned(p.Knot)?"Your best line is ready for hotlaps.":"Beat the AI with a clean, fast exit.");
        Label(info,x+17,y+20,14,White,medium);
        var lines=p.HasInsideKerb?LineNames:UnpaintedLines;
        Choice(new(x+14,y+38,634,37),lines,(int)p.Choice,i=>SetDrill((LineChoice)i));
        Button(new(x+14,y+86,145,36),wantManual?"Drive myself":"AI driver",()=>{wantManual=!wantManual;SetDrill(p.Choice);});
        Button(new(x+167,y+86,147,36),"Retry   R",()=>SetDrill(p.Choice),primary:true);
        Button(new(x+322,y+86,159,36),CameraNames[(int)angle]+"   C",CycleRaceCamera);
        Button(new(x+489,y+86,159,36),"Designer   Esc",EndSession);
        if(!p.Finished) Dash(Size.X/2,Size.Y-226);
        DrawRadio(24,105);
        static string Kmh(float s)=>s>0?Number(s*3.6f,"0"):"–";
    }
    void PracticeInput(Key key)
    {
        if(practice==null) return;
        if(example!=null)
        {
            if(key==Key.Escape) CloseExamples();
            return;
        }
        if(practice.Lesson is {} pair && key==Key.Tab)
        {
            if(pair.Reference!=null) StartLessonPass(!practice.Manual);
            return;
        }
        switch(key)
        {
            case Key.Escape: EndSession(); break;
            case Key.R: SetDrill(practice.Choice); break;
            case Key.Tab: wantManual=!wantManual; SetDrill(practice.Choice); break;
            case Key.C: CycleRaceCamera(); break;
            case Key.V: NextBroadcast(); break;
            case Key.M: SoundToggle(); break;
        }
    }
}

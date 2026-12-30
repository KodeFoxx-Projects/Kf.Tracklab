using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    enum PauseView { Timing, Telemetry, Memory }
    PauseView pauseView;
    bool pauseHelp, pauseTools;
    int comparisonChannel;
    float PauseLeft => (Size.X-Math.Min(Size.X-32,1010))/2;
    float PauseTop => (Size.Y-532)/2;
    Rect2 PauseBoxButton => new(PauseLeft+22,PauseTop+148,105,46);
    Rect2 PauseTowButton => new(PauseLeft+137,PauseTop+148,105,46);
    Rect2 PauseWeatherButton => new(PauseLeft+22,PauseTop+314,105,46);
    Rect2 PauseLabButton => new(PauseLeft+137,PauseTop+314,105,46);
    Rect2 PauseToolsButton => new(PauseLeft+22,PauseTop+414,220,50);
    Rect2 PauseCrashButton => new(PauseLeft+22,PauseTop+280,220,42);
    Rect2 PauseHomeButton => new(PauseLeft+22,PauseTop+417,220,40);
    Rect2 PauseExitButton => new(PauseLeft+22,PauseTop+467,220,40);
    Rect2 PauseTabs => new(PauseLeft+457,PauseTop+76,Size.X-2*PauseLeft-483,46);

    PauseView ActivePauseView => sessionMap is {ShowLesson:true} ? PauseView.Telemetry : pauseView;

    void SelectPauseView(PauseView tab)
    {
        if(sessionMap is {ShowLesson:true} or {ShowIncident:true}) sessionMap.ResetCursor();
        pauseView=tab;
    }

    void RevealTrace()
    {
        if(pauseView==PauseView.Timing) pauseView=PauseView.Telemetry;
    }

    void PauseToolbox(float x,float y)
    {
        Button(new(x,y+24,220,44),"‹   Back to session",()=>pauseTools=false,padDefault:true);
        Label("REPLAY",x,y+98,12,Dim,bold);
        Button(new(x,y+115,116,42),"Watch replay",CanReplay?WatchReplay:null);
        Button(new(x+126,y+115,94,42),"Saved clips",practice==null?()=>OpenReplayLibrary(false):null);
        Label("RACE TOOLS",x,y+194,12,Dim,bold);
        Button(new(x,y+212,78,42),"Flags",()=>Desk(1),"flag");
        Button(new(x+86,y+212,62,42),"Log",()=>Desk(0));
        Button(new(x+156,y+212,64,42),"Mix",ToggleMix);
        Button(PauseCrashButton,"Force crash…",CanStageCrash?AskCrash:null,
            hint:CanStageCrash?"Stage a crash and recovery":"Unavailable during practice or recovery");
        Line(x,y+344,x+220,y+344,Divider);
        Button(new(x,y+367,220,40),"Exit to editor",EndSession);
        Button(PauseHomeButton,"Start screen",GoHome);
        Button(PauseExitButton,"Exit game",RequestExit,"power");
    }

    void PauseActions(float x,float y)
    {
        if(firstDrive!=null && practice==null)
        {
            firstDriveButton=new(x,y+20,134,38);
            Button(firstDriveButton,"First drive",()=>Open(Dialog.FirstDrive),hint:"Review your corner");
        }
        else Label("Paused",x,y+40,26,Text,bold);
        IconButton(new(x+141,y+20,38,38),"settings",GraphicsOptions,"Graphics, captions and controller setup   ·   F10");
        IconButton(new(x+182,y+20,38,38),DisplayIcon,ToggleFullScreen,DisplayHint);
        Button(new(x,y+76,105,56),"Resume",()=>PauseRace(false),"play",true,padDefault:!pauseHelp);
        Button(new(x+115,y+76,105,56),"Pit wall",practice==null?TogglePitPanel:null);
        Button(PauseBoxButton,"Pit now",practice==null?()=>{RecoverCar();PauseRace(false);}:null,
            hint:"Return to the pit box immediately");
        Button(PauseTowButton,"Flatbed…",CanCallTow?AskTow:null,
            hint:CanCallTow?$"On track   ·   T or {PadHint(padButtons[5])} to request a flatbed":"Available on track during a Hotlap");
        Label("SETUP",x,y+229,13,Dim,bold);
        Button(new(x,y+252,220,46),pauseHelp?"Back to session":"Driving controls",practice==null?()=>pauseHelp=!pauseHelp:null);
        Button(PauseWeatherButton,"Weather",CanChangeWeather?()=>PreviewWeather(conditions):null,
            hint:CanChangeWeather?"Plan weather changes on this lap or restart in different conditions":
                "Unavailable during practice or recovery");
        Button(PauseLabButton,"Scene lab",CanOpenLab?OpenLab:null,
            hint:"Compare lighting and weather   ·   Ctrl+F3");
        Line(x,y+387,x+220,y+387,Divider);
        Button(PauseToolsButton,"More options   ›",()=>pauseTools=true,
            hint:"Replay, clips, flags, log, sound mix, crash and exit options");
        Center("Replay, race tools and exit",new Rect2(x,y+468,220,38),14,Dim);
    }

    static string SplitLabel(float value) => value<=0?"—":LapClock.Seconds(value);

    void PauseDashboard()
    {
        if(dialog==Dialog.FirstDrive) { DrawFirstDrive(); return; }
        if(lapScreen) { DrawLapReview(); return; }
        float left=PauseLeft,y=PauseTop,right=Size.X-left;
        var panel=new Rect2(left,y,right-left,532);
        Box(new(Vector2.Zero,Size),new Color("070913aa"));
        if(weatherChoice>=0) { WeatherPanel(); return; }
        FloatBox(panel,16);
        Box(panel,Panel,16);
        Line(left+264,y+22,left+264,y+510,Divider);
        float x=left+22;
        if(pauseTools) PauseToolbox(x,y);
        else PauseActions(x,y);
        float l=left+290,r=right-26;
        float badge=TrackBadge(l,y+38);
        Label(track.DisplayTitle,l+badge,y+38,23,Text,bold,0,r-l-335-badge);
        if(practice==null)
            Button(new(r-319,y+19,137,32),"Tyres · "+TyreDisplay,CycleTyres,
                hint:"Cycle Off, Compact and Detail for "+(race.FixedConsumables?"Hotlap":"Practice Day"));
        Label($"{CarNames[ClassId]}   /   LAP {race.Lap:00}",r,y+39,13,Dim,bold,1);
        if(pauseHelp || practice!=null)
        {
            DrivingControls(l,y,r);
            return;
        }
        var tab=ActivePauseView;
        void Tab(PauseView choice,string title)
        {
            float width=PauseTabs.Size.X/3;
            var area=new Rect2(PauseTabs.Position+new Vector2((int)choice*width,0),new(width,PauseTabs.Size.Y));
            if(Hot(area)) Box(area,Hover,6);
            bool active=choice==tab;
            Center(title,area,16,active?Text:Dim,bold);
            Line(area.Position.X,area.End.Y,area.End.X,area.End.Y,active?High:Divider,active?3:1);
            Register(area,()=>SelectPauseView(choice),pad:PadFocus.Item);
        }
        Tab(PauseView.Timing,"Session times");
        Tab(PauseView.Telemetry,"Telemetry");
        Tab(PauseView.Memory,"AI memory");
        var ghost=GhostStatus();
        bool canToggle=!changingWeather || ghostEnabled;
        string label=ghost.Phase==GhostPhase.Off ? "Off" : ghost.Phase.ToString();
        if(changingWeather && !ghostEnabled) label="Unavailable";
        Button(new(l,y+78,149,42),"Ghost · "+label+(usingPad || label.Length>5?"":"   G"),
            canToggle?ToggleGhost:null,hint:GhostStatusText+"   ·   "+GhostHelp(ghost));
        if(tab==PauseView.Timing)
        {
            DrawComparisonTimes(sessionTimes,l,y+154,r,false);
            Line(l,y+416,r,y+416,Divider);
            PauseOrders(l,y+449);
            Button(new(r-158,y+447,158,44),AllLapsTitle,OpenLapReview,
                hint:"Compare any pair of laps, including untimed laps and earlier stints");
        }
        else
        {
            LinkedTelemetry(sessionTimes,sessionMap,l,y+148,r,false,
                paletteIndex==3?new("ac4300"):HumanPaint,paletteIndex==3?new("007184"):AiPaint);
            PauseLearning(l,y,r);
        }
    }

    void PauseOrders(float l,float top)
    {
        bool chasing=pushTest?.SourceLap!=null;
        Button(new(l,top,134,40),HardPushActive && !chasing?"Stop push":"Hard Push",
            !chasing?PauseHardPush:null,hint:HardPushStatus);
        Button(new(l+146,top,152,40),chasing?"Stop chase":"Chase my line",
            !HardPushActive || chasing?PauseChase:null,hint:ChaseHint());
    }

    void PauseLearning(float l,float y,float r)
    {
        PauseOrders(l,y+395);
        Line(l,y+449,r,y+449,Divider);
        string status=changingWeather?"Weather practice":runId.Length==0?"Recording off or unavailable":coach==null || pendingLessons!=null?"Loading lines…":
            $"{race.DemonstrationCount} active   ·   {coach.PendingCount} pending";
        string summary=sessionMap?.Summary??"";
        var turn=sessionMap is {Cursor:>=0} map?map.TurnAt(map.Cursor):null;
        bool lessons=coach!=null && sessionMap!=null &&
            Array.Exists(sessionMap.Turns,t=>Reviewable(coach.Lesson(t.Knot)));
        if(summary=="") summary=PendingLessonStatus;
        if(pushReport.Length>0 && sessionMap?.ShowLesson!=true && turn==null) summary=pushReport;
        Label(summary==""?"AI LEARNING":summary,l,y+470,13,summary==""?High:Text,bold,0,r-l-(lessons?282:216));
        if(lessons && !sessionMap!.ShowLesson && turn is {} selected && Reviewable(coach!.Lesson(selected.Knot)))
            Button(new(r-270,y+454,270,32),$"Compare saved lines   /   T{selected.Number}",()=>sessionMap.OpenLesson(selected));
        else if(lessons) Button(new(r-270,y+454,270,32),status+"   /   Next lesson ›",()=>sessionMap!.NextLesson(coach!),
            hint:"Review accepted lines, pending tests and corners where the AI kept its line");
        else Label(status,r,y+470,13,Dim,bold,1);
        string tip=changingWeather && turn is {} observed && observationDecisions.TryGetValue(observed.Knot,out var decision)?decision:
            changingWeather && runId.Length==0?"Recording off · No replay candidates. Restart in fixed weather to resume timing.":
            changingWeather?"All laps for review. Restart in Dry on the same compound for tests. Session times reset.":
            sessionMap?.ShowIncident==true?"Red marks the track limit. Open Session times to see your best splits.":
            turn is {} t?LessonDetail(t.Number,coach?.Lesson(t.Knot)):
            coach?.Lesson(latestLearned) is {Active:true} lesson?LessonDetail(layout.TurnNumber(latestLearned),lesson):
            techniqueNote.Length>0?techniqueNote:
              lessonTrials!=null?"Testing your saved corners on a private AI lap…":
              WatchingPlan?"The AI beat both private laps by over 0.020 s each. Cyan dashes mark the original line on attack.":
              referenceKeptAt!=null?"AI kept the original line. A new line must beat both private laps by over 0.020 s each.":
              runId.Length==0?"Enable recording in Run history before starting your next session.":
              "Clean corners can teach the AI even when the lap is invalid.";
        if(CanTestMyCorners)
            Button(new(r-173,y+395,173,40),"Test my corners",()=>TestMyCorners(),hint:"Run a private AI test with your saved lines");
        Label(tip,l,y+501,14,Dim,medium,0,r-l);
    }

    // The plotted laps and the coach's saved 120 Hz evidence can come from
    // different passes. Keep the two verdicts distinct.
    string LessonDetail(int turn,CornerLesson? lesson)
    {
        string prefix=$"T{turn}   ·   ";
        if(lesson is {FromPractice:true,Pending:true})
            return prefix+(testingTurns.Count>0?"Testing weather observation · Two dry laps":"Weather observation · Awaiting dry replay");
        if(lesson is {FromPractice:true,Active:false,Regressions:0,Simulated:true})
            return prefix+"AI kept its line · No repeatable gain through the exit and lap.";
        if(lesson is {Active:true,Regressions:1})
            return prefix+"One miss. A second in a row restores the previous line.";
        if(lesson is {Active:true,Linked:not null}) return prefix+lesson.TrialVerdict(layout);
        if(lesson?.Proposal is {} link) return prefix+link.Label(layout)+" saved · Waiting for a private AI push";
        if(lesson is {Active:true})
        {
            if(lesson.ExitVerified) return prefix+$"AI using your exit   ·   Test lap {lesson.VerifiedLapGain:F3} s faster";
            if(lesson.Simulated && lesson.VerifiedLapGain>.01f)
                return prefix+$"AI using your line   ·   AI test lap {lesson.VerifiedLapGain:F3} s faster";
            return prefix+"AI using your saved line   ·   Full-lap gain unverified";
        }
        if(lesson is {Pending:true}) return prefix+(lesson.Reference==null?"Your line is saved   ·   Waiting for an AI reference":
            lesson.ExitChecked?"Faster exit saved   ·   Waiting for an AI lap test":"Saved line   ·   Waiting for an AI exit check");
        if(lesson is {Regressions:>=2}) return prefix+"AI reverted after two slower or invalid attempts.";
        if(lesson is {Simulated:true,Human:not null}) return prefix+lesson.TrialVerdict(layout);
        if(lesson?.ManualBest!=null || lesson?.Human!=null) return prefix+"Clean pass recorded   ·   AI kept its line.";
        return prefix+"Take control before entry and stay on track through the exit to teach this turn.";
    }

    // The session board never writes estimates to the player's record or ghost.
    static (float time,string mark) SessionCell(SessionComparison.Driver d,int i)
    {
        if(d.Best[i]>0) return (d.Best[i],"");
        if(d.Clean[i]>0) return (d.Clean[i],"†");
        return (d.Observed[i],d.Observed[i]>0?"*":"");
    }

    void DrawComparisonTimes(SessionComparison data,float x,float y,float right,bool history)
    {
        float w=right-x, row=history?23:46;
        Color human=paletteIndex==3?new("ac4300"):HumanPaint, ai=paletteIndex==3?new("007184"):AiPaint;
        float a=x+.405f*w,b=x+.646f*w;
        Label("BEST",x+10,y+11,12,Dim,bold);
        Label("YOU",a,y+11,12,human,bold,1);
        Label("AI",b,y+11,12,ai,bold,1);
        Label("QUICKER BY",right-10,y+11,12,Dim,bold,1);
        bool hasClean=false,hasObserved=false;
        for(int i=0;i<4;i++)
        {
            float cy=y+24+(i+.5f)*row;
            var u=SessionCell(data.You,i);
            var v=SessionCell(data.AI,i);
            hasClean|=u.mark=="†" || v.mark=="†";
            hasObserved|=u.mark=="*" || v.mark=="*";
            if(i%2==0) Box(new(x,cy-row/2,w,row),Dark,4);
            Label(i==0?"Lap":"S"+i,x+10,cy,14,Text,bold);
            void Show((float time,string mark) cell,float col)
            {
                string value=cell.time<=0?"—":i==0?TimeLabel(cell.time):SplitLabel(cell.time);
                Label(value,col,cy,15,Text,bold,1);
                if(cell.mark!="") Label(cell.mark=="†"?"Clean":"Untimed",col-Measure(value,15,bold)-7,cy,11,Dim,bold,1);
            }
            Show(u,a);
            Show(v,b);
            long ms=ClockMs(u.time)-ClockMs(v.time);
            bool both=u.time>0 && v.time>0;
            string gap=!both?"—":ms==0?"Even":(ms<0?"You  ":"AI  ")+Number(Math.Abs(ms)/1000f,"0.000")+" s";
            bool unofficial=u.mark=="*" || v.mark=="*";
            Label(gap,right-10,cy,14,
                !both || ms==0 || unofficial?Dim:ms<0?human:ai,bold,1);
        }
        float top=y+24+4*row;
        string guide=hasClean?"Clean sectors can count on shared laps.  ":"";
        guide+=hasObserved?"Untimed laps are excluded from records.":"";
        if(!history)
        {
            guide=TimingStatusText+"   ·   "+TimingReasonText;
            // A ghost, a strategy test or a marshal flag must not hide the
            // location and reason for the lap decision.
            if(race.LapLimit==null)
            {
                if(fastestDriver==3) guide="Shared best "+TimeLabel(race.BestLap)+"   ·   "+guide;
                if(ghostEnabled && !changingWeather) guide=TimingStatusText+"   ·   "+GhostStatusText;
                if(HardPushActive) guide=TimingStatusText+"   ·   "+HardPushStatus;
            }
        }
        if(guide=="") guide="Solo laps only. Each sector can come from a different lap.";
        Label(guide,x+4,top+14,12,Dim,medium,0,w-8);
        if(history) LinkedTelemetry(data,historyMap,x,top+32,right,true,human,ai);
    }
}

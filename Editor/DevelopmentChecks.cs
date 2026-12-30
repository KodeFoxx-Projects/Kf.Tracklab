using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;

namespace TrackLab;
public partial class Studio
{
    async Task VerifyDevelopment(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Run development checks only in a test profile");
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Development · "+label);
        }
        Task Shot(string name)=>DisplayServer.GetName()=="headless"?frame():capture("Dev-"+name);
        void KeyPress(Key key)=>_Input(new InputEventKey{Keycode=key,Pressed=true});
        // Headless frames can complete long before SQLite or a private trial.
        // Keep pumping gameplay so TickTelemetry can consume the finished reads.
        async Task WaitFor(Func<bool> busy, Func<Task> advance, string operation)
        {
            ulong until=Time.GetTicksMsec()+15000;
            while(busy())
            {
                if(Time.GetTicksMsec()>=until)
                    throw new TimeoutException($"Development · {operation} pending · lines {pendingLines?.Status} lessons {pendingLessons?.Status} observations {pendingObservations?.Status}");
                await advance();
            }
        }
        async Task WaitForReads(string expectedKey, Func<Task> advance)
        {
            var lines=pendingLines;
            var lessons=pendingLessons;
            var observations=pendingObservations;
            bool Loading()
            {
                Check(lessonKey==expectedKey,"mismatched teaching session");
                Check(lines?.IsFaulted!=true && lessons?.IsFaulted!=true && observations?.IsFaulted!=true,"teaching read faulted");
                Check(lines?.IsCanceled!=true && lessons?.IsCanceled!=true && observations?.IsCanceled!=true,"teaching read cancelled");
                return pendingLines!=null || pendingLessons!=null || pendingObservations!=null;
            }
            await WaitFor(Loading,advance,"teaching read");
        }
        async Task CheckLapFocus()
        {
            var before=(Browser.A,Browser.B,reviewTab,racePaused);
            using var mouse=new InputEventMouseMotion{Position=Vector2.Zero,Relative=new(8,0)};
            _Input(mouse);
            _GuiInput(mouse);
            await frame();
            Check(!keyboardFocus && !usingPad,"mouse releases lap focus");
            KeyPress(Key.Tab);
            await frame();
            var first=padArea;
            Check(keyboardFocus && first!=default && FocusedTarget().Pad==PadFocus.Initial &&
                FocusedTarget().Hint=="Choose another lap for A","Tab reveals lap A after mouse input");
            KeyPress(Key.Tab);
            await frame();
            Check(keyboardFocus && padArea!=first && FocusedTarget().Hint=="Choose another lap for B",
                "Tab advances to lap B");
            _Input(new InputEventKey{Keycode=Key.Tab,ShiftPressed=true,Pressed=true});
            await frame();
            Check(keyboardFocus && padArea==first && before==(Browser.A,Browser.B,reviewTab,racePaused),
                "Shift+Tab returns to A without changing laps or underlying screen");
        }
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        selected=5;
        StartCornerPractice();
        Check(practice!=null && race.IsPractice,"drill entered");
        string key=lineKey;
        await WaitForReads(lessonKey,frame);
        void Complete()
        {
            for(int i=0;i<1200 && !practice!.Finished;i++) TickSession(.1);
            Check(practice!.Finished && practice.Valid,"valid rolling attempt");
        }
        Complete();
        Check(practice!.HasReference && race.BestLap==0,"reference stays outside leaderboard");
        string traceKey=lessonKey;
        var stored=await telemetry!.Lines(traceKey);
        Check(stored.ContainsKey(5),"practice reference recorded at the teaching gates");
        var baseline=JsonSerializer.Deserialize<CornerLesson>(stored[5])!.Reference!;
        KeyPress(Key.Tab);
        Check(practice.Manual && activeCue=="reference" && radioQueue.All(c=>!c.Driver),
            "manual practice approach has no driver replies");
        KeyPress(Key.Tab);
        SetDrill(LineChoice.Compromise); Complete();
        KeyPress(Key.R); Complete();
        await Shot("Practice");
        Check(practice.ExportEvidence().Any(e=>e.Choice==LineChoice.Compromise&&e.Runs>=2),"duplicate attempt evidence");
        var expected=practice.LearnedLine;
        EndSession();
        Check(!System.IO.File.Exists(timingFile),"practice did not write lap records");
        var results=await telemetry!.Lines(key);
        Check(results.ContainsKey(5),"saved lines");
        Check(JsonSerializer.Deserialize<LineMemory>(results[5])?.Winner==expected,"winner mismatch");
        GD.Print($"Practice persistence passed · {expected}");
        StartSession();
        await WaitForReads(lessonKey,frame);
        Check(expected==LineChoice.Reference || learnedLines.GetValueOrDefault(5)==expected,"recalled line");
        CameraMode(Chase.Director);
        KeyPress(Key.E);
        Check(pitPanel && racePaused,"pit wall visible");
        await Shot("PitWall");
        planType=0; planLaps=2; ScheduleStint();
        Check(race.Order==PaceOrder.Qualifying && remainingLaps==2 && !racePaused,"qualifying order");
        multiplier=8;
        for(int i=0;i<1200&&race.Phase!="SERVICE";i++) TickSession(.1);
        Check(race.Phase=="SERVICE"&&race.BestLap>0&&remainingLaps==0,"automatic box after two laps");
        VerifyComparisonOverlay(Check);
        Check(times.ByOwner![1][0]>0 && times.ByOwner[2][0]==0,"AI record isolated");
        for(int i=0;i<20&&race.Phase=="SERVICE";i++) TickSession(.1);
        Check(race.Wear<.01f && race.Fuel>.5f,"tyres and fuel restored");
        multiplier=1;
        PauseRace(true);
        Check(sessionTimes.AI.Best[0]==race.BestLap && sessionTimes.AI.Trace.Length>500 &&
            sessionTimes.You.Best[0]==0 && fastestDriver==1,"session comparison survives pit service");
        // A simulated invalid manual lap exercises the fallback display. Keep
        // this fixture entirely out of player history and official records.
        var saved=sessionTimes;
        var solo=saved.AI.Trace;
        sessionTimes=new();
        foreach(bool ai in new[]{true,false})
        {
            bool flagged=false;
            foreach(var p in solo)
            {
                sessionTimes.Step(ai,true);
                bool lost=!ai && !flagged && p.Metres>=2440;
                flagged|=lost;
                sessionTimes.Sample(p with {AI=ai,Speed=ai?p.Speed:p.Speed*(1+.08f*MathF.Sin(p.Metres*.012f)),
                    LimitAt=lost?2440:null});
            }
            for(int i=0;i<3;i++)
            {
                sessionTimes.Step(ai,ai || i!=1);
                sessionTimes.Split(i,race.LastSectors[i]+(ai?0:i==1?-.24f:.1f),true,true);
            }
            sessionTimes.Finish(ai?1:2,solo[0].Lap,ai,true,race.LastLap);
        }
        Check(SessionCell(sessionTimes.You,0).mark=="*" && SessionCell(sessionTimes.You,1).mark=="†" &&
            SessionCell(sessionTimes.You,2).mark=="*" && sessionTimes.AI.Best[0]>0 && times.ByOwner![2][0]==0,
            "untimed lap separated from clean sectors and records");
        Check(sessionMap!=null && sessionMap.Turns.Length>5 && PadMenuButton(JoyButton.RightShoulder),
            "session map ready and reachable by controller");
        var turn=sessionMap!.Turns[0];
        Check(sessionMap.Cursor==turn.Apex && sessionMap.TurnAt(turn.Apex)?.Number==turn.Number,
            "controller snaps to turn");
        ScrubTelemetry(.15f,.1f);
        Check(sessionMap.Cursor==turn.Apex,"right-stick drift moved the cursor");
        ScrubTelemetry(1,.1f);
        Check(sessionMap.Cursor>turn.Apex && !sessionMap.Mouse,"right stick scrubs session traces");
        sessionMap.Inspect(turn.Apex);
        sessionMap.Fit(new(0,0,180,120));
        sessionMap.InspectMap(sessionMap.At(turn.Apex)!.Value,sessionTimes.You.Trace,sessionTimes.AI.Trace);
        Check(Math.Abs(sessionMap.Cursor-turn.Apex)<.1f,"map projects back to chart");
        var at=solo[20];
        var after=solo[21];
        float between=(at.Metres+after.Metres)*.5f;
        Check(AtMetres(solo,between) is {} midpoint && Math.Abs(midpoint.X-(at.X+after.X)*.5f)<.001f &&
            AtMetres([at,after with {Tick=at.Tick+24}],between)==null &&
            AtMetres([at,after with {AI=false}],between)==null &&
            AtMetres([at,after],at.Metres-1)==null,"aligned traces, gaps and no extrapolation");
        KeyPress(Key.Left);
        Check(sessionMap.Cursor==sessionMap.Turns[^1].Apex,"turn cursor wraps backwards");
        sessionMap.Inspect(sessionMap.Turns.First(t=>t.Number==9).Apex);
        toastTime=0;
        await Shot("Session");
        var target=sessionMap.Turns.First(t=>t.Number==9);
        Check(TurnSummary(target,solo,solo).Contains("Even") &&
            MeasureTurn(solo.Where(p=>Math.Abs(p.Metres-target.Apex)>15).ToArray(),target)==null,
            "compare full gate windows without estimating across a gap");
        Check(sessionTimes.LimitAt==2440 && sessionTimes.Incident.Trace.Length==solo.Length,"incident survives lap end");
        sessionMap.ToggleIncident(sessionTimes.LimitAt!.Value);
        Check(sessionMap.ShowIncident && sessionMap.Cursor==2440,"focus exact limit crossing");
        await Shot("Limits");
        sessionMap.ToggleIncident(2440);
        Check(!sessionMap.ShowIncident && sessionMap.Cursor<0,"return from incident");
        GD.Print("Linked turn labels, graph, map and both drivers passed");
        sessionTimes=saved;
        var savedLaps=liveLaps;
        int savedRunLap=runLap;
        runLap=8;
        liveLaps=new();
        for(int lap=0;lap<8;lap++)
        {
            bool ai=lap==6 || lap<3;
            foreach(var p in solo)
            {
                // Give the synthetic driver a distinct path through the
                // chicane so both the inset scale and gaps are reviewable.
                float offset=ai?0:2.5f*MathF.Sin((p.Metres-target.Apex)*.035f);
                liveLaps.Sample(p with {Lap=lap,AI=lap==5?p.Metres>1800:ai,Y=p.Y+offset,
                    Speed=ai?p.Speed:p.Speed*(1+.08f*MathF.Sin(p.Metres*.012f)),
                    BreakBefore=lap==5 && p.Metres>1800 && p.Metres<1805});
            }
            liveLaps.Add(new(lap,lap==5?"Assisted":ai?"AI":"Manual",0,false,
                race.LastSectors[0]+(ai?.12f:0),race.LastSectors[1]+(ai?0:.18f),race.LastSectors[2]+(ai?.34f:0))
                {Status=lap==5?"Shared":"Untimed"});
        }
        liveLaps.Remember(new(1,4,target.Knot,"Observed · Review only · Awaiting dry replay"));
        KeyPress(Key.L);
        PinLap(4,false); PinLap(6,true);
        lapOffset=4;
        LapMap.Inspect(target.Apex);
        Check(lapScreen && Browser.Left!.Lap.Number==4 && Browser.Right!.Lap.Number==6 && plot!.Lines.Count>200 &&
            Browser.Decision(Browser.Left,target.Knot).StartsWith("Observed") && Browser.Decision(Browser.Right,target.Knot)=="",
            "select two untimed laps without changing bests");
        await Shot("LapTrace");
        await CheckLapFocus();
        KeyPress(Key.Right);
        Check(LapMap.Cursor>target.Apex && racePaused,"arrows scrub without resuming");
        float cursor=LapMap.Cursor;
        ScrubTelemetry(-1,.03f);
        Check(LapMap.Cursor<cursor,"right stick scrubs lap analysis");
        if(DisplayServer.GetName()!="headless")
        {
            _GuiInput(new InputEventMouseMotion{Position=new(185,390),Relative=Vector2.One});
            await frame();
            Check(LapMap.Cursor<LapMap.Length*.3f,"point at graph to move the shared cursor");
            pointer=Vector2.Zero;
            LapMap.Inspect(target.Apex);
        }
        KeyPress(Key.Z);
        Check(RangeActive && rangeFrom<target.Apex && rangeTo>target.Apex,"zoom around turn");
        await frame();
        KeyPress(Key.Tab);
        await frame();
        var graphFocus=padArea;
        var graphState=(Browser.A,Browser.B,LapMap.Cursor,rangeFrom,rangeTo);
        KeyPress(Key.Y);
        await frame();
        KeyPress(Key.Tab);
        await frame();
        var pickerFocus=padArea;
        KeyPress(Key.Y);
        await frame();
        Check(!lapList && padArea==graphFocus && graphState==(Browser.A,Browser.B,LapMap.Cursor,rangeFrom,rangeTo),
            "trace focus, pair, cursor and zoom survive a list round trip");
        KeyPress(Key.Y);
        await frame();
        Check(lapList && padArea==pickerFocus && racePaused,"list restores its own focus");
        KeyPress(Key.Y);
        await frame();
        KeyPress(Key.Escape);
        Check(!RangeActive && lapScreen,"back out of zoom only");
        PadMenuButton(JoyButton.RightStick);
        Check(RangeActive,"stick click zooms");
        PadMenuButton(JoyButton.B);
        Check(!RangeActive && lapScreen,"pad back exits zoom only");
        await frame();
        if(plotArea.Size.X>0)
        {
            Vector2 Point(float m)=>new(plotArea.Position.X+plotArea.Size.X*m/LapMap.Length,plotArea.GetCenter().Y);
            var start=Point(target.Apex+150);
            var end=Point(target.Apex-125);
            _GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=start,Pressed=true});
            _GuiInput(new InputEventMouseMotion{Position=end,Relative=end-start});
            _GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=end});
            Check(!rangeDragging && Math.Abs(rangeTo-rangeFrom-275)<.1f &&
                Browser.A==4 && Browser.B==6,"reverse range drag keeps pair");
            await Shot("LapZoom");
            KeyPress(Key.Escape);
        }
        PadMenuButton(JoyButton.X);
        Check(Browser.A==6 && Browser.B==4,"swap the pinned pair");
        KeyPress(Key.X);
        KeyPress(Key.B);
        Check(lapList && chooseB,"choose second lap by keyboard");
        await Shot("LapList");
        PinLap(5,true);
        Check(Browser.Right!.Driver=="Shared" && Browser.A==4,"pin the shared lap independently");
        PadMenuButton(JoyButton.B);
        Check(!lapScreen && racePaused,"controller back preserves pause");
        PadMenuButton(JoyButton.Y);
        Check(Browser.B==5 && PadMenuButton(JoyButton.Start) && racePaused &&
            Browser.Decision(Browser.Left,target.Knot).StartsWith("Observed"),"selection and verdict survive return and start");
        KeyPress(Key.Escape);
        Check(!lapScreen && racePaused,"escape returns only to pause");
        liveLaps=savedLaps;
        runLap=savedRunLap;
        GD.Print("All laps, shared comparison, keyboard and controller passed");
        GD.Print("Session comparison, clean sectors and untimed fallback passed");
        AskCrash();
        Check(recoveryPrompt==RecoveryPrompt.Crash,"force crash visible");
        DismissRecoveryPrompt(); Check(!ConfirmingRecovery && racePaused,"force crash cancelled");
        GoHome(); Check(returnToStart && confirmExit,"start confirmation");
        CancelExit(); Check(view==View.Race && racePaused,"cancel preserves paused run");
        GoHome(); KeyPress(Key.Enter);
        Check(!closing && home && opening>=Sting && !confirmExit,"start without replay or exit");
        await Shot("Home");
        KeyPress(Key.R);
        Check(dialog==Dialog.Telemetry,"home run history shortcut");
        for(int i=0;i<180&&loadingHistory;i++) await frame();
        Check(detail!=null && detail.Samples.Length>500 && detail.Laps.Count(l=>l.Valid)==2 &&
            detail.Briefings.Length>0,"recorded trace, timed laps and engineering notes");
        lapIndex=detail!.Laps.First(l=>l.Valid).Number;
        await Shot("History");
        KeyPress(Key.L);
        Check(lapScreen && Browser.Left!.Driver=="AI" && Browser.Right!.Driver=="AI" &&
            Browser.Left.Lap.Valid && Browser.Right.Lap.Valid,"history with only AI timed laps");
        await frame();
        await CheckLapFocus();
        KeyPress(Key.Enter);
        await frame();
        Check(lapScreen && lapList && !chooseB && keyboardFocus && padArea!=default,
            "Enter opens the focused saved lap picker");
        KeyPress(Key.Escape);
        Check(!lapScreen && dialog==Dialog.Telemetry,"back to history");
        VerifyHistoryLines(Check);
        HistoryChart.Verify(Check);
        Check(hasWaterTrace && detail.Samples.All(p=>p.Rainfall==0 && p.LocalWater==0) &&
            historyGraphCursor<0,"dry weather is recorded without a stale cursor");
        KeyPress(Key.Right);
        KeyPress(Key.Right);
        Check(historyGraphCursor==10,"keyboard steps through recorded samples");
        _Input(new InputEventKey{Keycode=Key.Left,ShiftPressed=true,Pressed=true});
        Check(historyGraphCursor==9,"fine keyboard scrub");
        ScrubTelemetry(1,.05f);
        Check(historyGraphCursor>9 && usingPad,"right stick scrubs history graph");
        await Shot("HistoryCursor");
        plotMode=4;
        await Shot("HistoryDry");
        Check(historyChart?.Weather.Select(b=>b.State).SequenceEqual(["No rain","Dry"])==true &&
            detail.Samples[0].TrackTempC!=null && detail.Samples[0].Compound!=null,
            "weather graph with recorded track temperature and tyres");
        plotMode=0;
        usingPad=false;
        _GuiInput(new InputEventMouseMotion{Position=Vector2.Zero,Relative=Vector2.One});
        Check(historyGraphCursor<0,"mouse takes over the graph");
        KeyPress(Key.Tab);
        Check(reviewTab==ReviewTab.Corners && reviews.Length>1 && reviews.All(t=>t.Gain==null),
            "single-driver review has no fictional deltas");
        Check(reviewTurns.Length>0 && ReviewCourse(detail.Info with {Turns=null,Centreline=null},track).Turns!.SequenceEqual(reviewTurns),
            "stored turn gates agree with pre-upgrade Zolder layout");
        Check(ReviewTurnLabels("Turn 13 · T11–T13 · T14",[new(2,373,60,10),new(4,525,60,12)])==
            "Turn 4 · T2–T4 · Point 14","only genuine bends receive turn numbers");
        NextSource(true);
        for(int i=0;i<180 && loadingHistory;i++) await frame();
        Check(!loadingHistory && aiSource!=runIndex && aiPasses.Length>0,"switch AI trace to matching practice run");
        NextSource(true);
        for(int i=0;i<180 && loadingHistory;i++) await frame();
        Check(!loadingHistory && aiSource==runIndex && aiPasses[aiPass].Timed,"return to fastest same-run AI pass");
        var source=aiPasses[aiPass];
        var samples=source.Trace.ToArray();
        // Make an independent, shorter replay of a timed AI pass for UI
        // checks. Never write the simulated human data to history.
        var replay=samples.Select((s,i)=>{
            var p=new Vector2(s.X,s.Y);
            // Separate paths in the comparison fixture so a missing or
            // misaligned line is visible in the rendered regression check.
            if(historyMap?.RoadAt(s.Metres) is {} road) p=p.Lerp(road,.6f);
            return s with {Tick=(i+1)*12,AI=false,Speed=s.Speed*1.05f,X=p.X,Y=p.Y};
        }).ToList();
        int skip=replay.FindIndex(10,s=>s.Speed<40);
        if(skip>0) replay.RemoveAt(skip);
        for(int i=0;i<replay.Count;i++) replay[i]=replay[i] with {Tick=(i+1)*12};
        var human=HistoryPass.Read(detail with { Samples=replay.ToArray(),Laps=[] }).human;
        SelectPasses(human,aiPasses);
        Check(reviews.Any(t=>t.Gain>.01f),"faster human passage across shared gates");
        VerifyCornerReview(Check);
        int selectedTurn=turnIndex;
        KeyPress(Key.Right);
        Check(turnIndex!=selectedTurn,"next turn from keyboard");
        KeyPress(Key.Left);
        await Shot("Corners");
        Check(PadMenuButton(JoyButton.RightShoulder) && reviewTab==ReviewTab.Lines,"review by pad");
        await Shot("Comparison");
        Check(PadMenuButton(JoyButton.RightShoulder) && reviewTab==ReviewTab.Times &&
            historyTimes.AI.Trace.Length>500 && historyTimes.AI.Best[0]>0 && historyTimes.You.Best[0]==0,
            "You vs AI uses the selected run");
        KeyPress(Key.Right);
        Check(historyMap!=null && historyMap.Cursor==reviewTurns[0].Apex,"history turn from keyboard");
        ScrubTelemetry(1,.05f);
        Check(historyMap!.Cursor>reviewTurns[0].Apex,"right stick scrubs recorded traces");
        historyMap.Inspect(reviewTurns[0].Apex);
        await Shot("Times");
        Check(PadMenuButton(JoyButton.LeftShoulder) && reviewTab==ReviewTab.Lines,"back to lines");
        Check(PadMenuButton(JoyButton.LeftShoulder) && reviewTab==ReviewTab.Corners,"back to turns");
        SetReview(ReviewTab.Graphs);
        GD.Print("Corner review, graph alignment, keyboard and gamepad tabs passed");
        int count=runHistory.Length;
        ToggleRecording();
        CancelDialog();
        EnterStudio();
        StartSession();
        VerifyControllerMappings(Check);
        EndSession();
        Check((await telemetry.Runs()).Length==count,"recording off");
        foreach(var type in Enum.GetValues<CarClass>())
        {
            PrepareRace();
            ShowCar(type);
            SelectRunPlan(RunPlan.Qualifying);
            var expectedSet=type is CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck
                ? TyreCompound.Standard : TyreCompound.Soft;
            Check(SelectedCompound==expectedSet && previewCar!.Compound==expectedSet,"qualifying default "+type);
            OpenTyreSetup();
            conditions=3; ChooseRubber(null);
            Check(SelectedCompound==TyreCompound.Wet && previewCar!.Compound==TyreCompound.Wet,"automatic wet qualifying "+type);
            ChooseRubber(expectedSet);
            Check(SelectedCompound==expectedSet && SuggestedCompound==TyreCompound.Wet && previewCar!.Compound==expectedSet,
                "explicit dry override in rain "+type);
            ChooseRubber(null);
            if(type==CarClass.Formula) await Shot("Tyres");
            KeyPress(Key.Escape);
            Check(dialog==Dialog.Setup && SelectedCompound==TyreCompound.Wet,"garage return");
            if(type==CarClass.Formula) await Shot("Garage");
            StartSession();
            Check(rainLevel==1 && race.Wetness==1 && race.Compound==TyreCompound.Wet && model.Compound==race.Compound &&
                lineKey.EndsWith("100",StringComparison.Ordinal),"wet launch "+type);
            if(type==CarClass.Formula)
            {
                TogglePitPanel();
                PickStopTyres(expectedSet);
                Check(racePaused && race.Compound==expectedSet && model.Compound==expectedSet,"paused FIT NOW");
                PickStopTyres(TyreCompound.Wet);
                Check(race.Compound==TyreCompound.Wet && model.Compound==race.Compound,"paused wet refit");
                await Shot("FitNow");
                TogglePitPanel();
            }
            EndSession();
            Check(rainLevel==0,"dry editor");
            conditions=0;
        }
        ToggleRecording();
        PrepareRace();
        ShowCar(CarClass.Formula);
        SelectRunPlan(RunPlan.Push);
        ChooseRubber(TyreCompound.Medium);
        autopilot=true;
        int sessions=0;
        async Task BeginLesson()
        {
            StartSession();
            bool delay=++sessions==3 && OS.GetCmdlineUserArgs().Contains("--delay-lessons");
            var read=pendingLessons ?? throw new InvalidOperationException("Missing lesson read");
            // Exercise the real saved-pass round trip beyond the old frame budget.
            if(delay) pendingLessons=new TaskCompletionSource<Dictionary<int,string>>().Task;
            int frames=0;
            async Task Advance()
            {
                await frame();
                if(delay && ++frames==121)
                {
                    Check(pendingLessons is {IsCompleted:false} && lessonKey==traceKey,"delayed session replaced");
                    GD.Print("Teaching read pending after 121 frame pairs");
                    pendingLessons=read;
                }
            }
            await WaitForReads(traceKey,Advance);
            Check(pendingLessons==null && lessonKey==traceKey,"matching session loaded");
        }
        await BeginLesson();
        // Replay the measured approach with a simulated quicker exit. Only
        // the telemetry samples are synthetic. Use the actual handoff,
        // persistence and subsequent session load.
        float reach=LineCoach.Reach(layout,5);
        float apex=Array.Find(layout.Road,s=>s.Segment==5).Distance;
        float ToEntry()=>(apex-reach-layout.StartDistance-race.Progress+layout.Length*2)%layout.Length;
        for(int i=0;i<1800 && ToEntry()>30;i++) TickSession(.1);
        KeyPress(Key.Tab);
        Check(!race.AutoDrive && coach!=null,"manual demonstration armed");
        Check(TeachingStatus() is {State:TeachingState.Approach,Knot:5},"upcoming teaching gate");
        foreach(float height in new float[]{600,616,720,1080})
            Check(228+TeachingHeight(height)+6+56<=height-253,"teaching, warning and G meter fit");
        async Task LessonShot(string name)
        {
            if(DisplayServer.GetName()=="headless") return;
            // Hold the isolated simulation steady while the viewport renders.
            SetProcess(false);
            try { await Shot(name); }
            finally { SetProcess(true); }
        }
        bool seen=false;
        for(float d=-reach-1;d<=reach+82;)
        {
            float t=Math.Clamp((d/reach+1)*.5f,0,1);
            float u=t*CornerPass.Steps;
            int j=Math.Min((int)u,CornerPass.Steps-1);
            float speed=float.Lerp(baseline.Speeds[j],baseline.Speeds[j+1],u-j)*(1+.12f*t);
            float offset=float.Lerp(baseline.Offsets[j],baseline.Offsets[j+1],u-j)*.9f;
            coach!.Sample(apex+d,offset,speed,race.AutoDrive,StepTime);
            if(!seen && t>=.25f)
            {
                Check(TeachingStatus() is {State:TeachingState.Showing,Knot:5,Progress:>0 and <1},
                    "human teaching progress");
                seen=true;
                await LessonShot("Teaching");
            }
            d+=speed*StepTime;
        }
        coach!.Break();
        Check(TeachingStatus() is {State:TeachingState.Learned,Knot:5} && coach.Lesson(5) is {Gain:>.02f},
            "faster exit still credited after continuity breaks");
        var simulated=coach.Lesson(5)! with {Simulated=true,VerifiedLapGain=.03f};
        Check(LearnedTitle(simulated)=="AI LAP TEST PASSED" &&
            LearnedTitle(simulated with {VerifiedLapGain=0})=="LINE LEARNED" &&
            LessonDetail(5,new(Human:baseline,CheckExit:true)).Contains("Waiting for an AI reference"),
            "only a measured lap gain earns the test badge");
        await LessonShot("Learned");
        KeyPress(Key.Tab);
        Check(race.AutoDrive && race.DemonstrationCount>0,"AI accepted faster manual exit");
        for(float d=-reach-1;d< -reach*.5f;d+=40*StepTime)
            coach.Sample(apex+d,0,40,true,StepTime);
        Check(TeachingStatus() is {State:TeachingState.Trying,Knot:5},"AI trying the saved line");
        GD.Print("Teaching HUD approach, progress, retained gain and AI attempt passed");
        EndSession();
        Check(JsonSerializer.Deserialize<CornerLesson>((await telemetry.Lines(traceKey))[5])!.Active,"saved human line");
        await BeginLesson();
        Check(race.DemonstrationCount>0 && times.ByOwner![2][0]==0,"recalled line without a manual record");
        // Restore a second turn in memory only. Its human pass still needs
        // an AI reference and must not count as another accepted line.
        int learned=race.DemonstrationCount;
        Check(coach!.Restore(4,new(Human:baseline)) && !coach.Learned(4) &&
            TeachingStatus() is {State:TeachingState.Pending,Pending:1},"one pending line beside accepted line");
        PauseRace(true);
        sessionMap!.NextLesson(coach);
        int firstLesson=sessionMap.TurnAt(sessionMap.Cursor)!.Value.Number;
        var savedGate=sessionMap.TurnAt(sessionMap.Cursor)!.Value;
        var (centre,normal)=LessonGate(layout,savedGate,CornerPass.Steps/2);
        var roadPoint=Array.Find(layout.Road,s=>s.Segment==savedGate.Knot);
        Check(centre.DistanceTo(new(roadPoint.Position.X,roadPoint.Position.Y))<.01f &&
            normal.Dot(new(-roadPoint.Tangent.Y,roadPoint.Tangent.X))>.999f,"project signed offsets at the recorded gate");
        for(int i=0;i<8;i++) ScrubTelemetry(-1,.1f);
        Check(sessionMap.LessonIndex==0 && sessionMap.Cursor==savedGate.Apex,"scrub to entry without changing lesson");
        for(int i=0;i<15;i++) ScrubTelemetry(1,.1f);
        Check(sessionMap.LessonIndex==CornerPass.Steps && sessionMap.Cursor==savedGate.Apex,"exit stays in this lesson");
        await Shot("LessonExit");
        Check(PadMenuButton(JoyButton.RightShoulder) && sessionMap.ShowLesson,"controller steps through saved lessons");
        int secondLesson=sessionMap.TurnAt(sessionMap.Cursor)!.Value.Number;
        Check(sessionMap.LessonIndex==CornerPass.Steps/2 && firstLesson!=secondLesson &&
            firstLesson+secondLesson==layout.TurnNumber(4)+layout.TurnNumber(5) &&
            LessonDetail(5,coach.Lesson(4)).Contains("Waiting") && LessonDetail(6,coach.Lesson(5)).Contains("using"),
            "step through pending and active lines without inventing a session split");
        await Shot("Lessons");
        KeyPress(Key.Left);
        Check(sessionMap.TurnAt(sessionMap.Cursor)?.Number==firstLesson,"step back to first lesson");
        sessionMap.ResetCursor();
        Check(!sessionMap.ShowLesson && sessionMap.Cursor<0,"return to session traces after lesson review");
        PauseRace(false);
        for(int i=0;i<600 && race.SectorStatus==SplitStatus.Empty;i++) TickSession(.1);
        KeyPress(Key.Tab);
        race.RequestPit();
        Check(!race.AutoDrive && race.PitRequested && TeachingBlock=="In lap · paused" &&
            TeachingStatus().State==TeachingState.Pending,"in lap blocks teaching and preserves pending count");
        await LessonShot("Pending");
        Check(coach.Restore(4,new(Reference:baseline,Human:baseline)) && coach.PendingCount==0 &&
            !coach.Learned(4) && race.DemonstrationCount==learned,"matched equal time clears pending without teaching");
        GD.Print("Pending AI references and in-lap teaching pause passed");
        EndSession();
        // A saved human split without a reference should be compared by
        // the private driver before the first timed lap. Queue the write
        // through the normal isolated database and verify the round trip.
        var slow=new CornerLesson(Human:baseline with {Seconds=20});
        var comparisonOnly=new CornerLesson(Reference:baseline,ManualBest:slow.Human);
        Check(Reviewable(comparisonOnly) && LessonWinner(comparisonOnly).winner<0 &&
            !comparisonOnly.Active && !comparisonOnly.Pending,"an AI-winning saved pass is visible without teaching");
        Check(LessonWinner(new(baseline,baseline)).winner==0 && LessonWinner(slow).winner==0 &&
            LessonWinner(new(slow.Human,baseline)).winner>0,"corner winner, equality and missing reference");
        telemetry.SaveLine(traceKey,4,JsonSerializer.Serialize(slow));
        await BeginLesson();
        await WaitFor(()=>coach!.PendingCount>0,frame,"private comparison");
        Check(coach!.Lesson(4) is {Simulated:true,Active:false,Reference:not null} &&
            race.BestLap==0 && race.DemonstrationCount==learned,"private trial cannot award a lap or teach a slow line");
        Check(JsonSerializer.Deserialize<CornerLesson>((await telemetry.Lines(traceKey))[4])!.Simulated,
            "simulated reference provenance survives storage");
        PauseRace(true);
        sessionMap!.NextLesson(coach);
        if(sessionMap.TurnAt(sessionMap.Cursor)?.Knot!=4) sessionMap.NextLesson(coach);
        Check(sessionMap.ShowLesson && sessionMap.TurnAt(sessionMap.Cursor)?.Knot==4 &&
            LessonDetail(5,coach.Lesson(4)).Contains("Simulated AI"),"retained AI line remains reviewable with its decision");
        await Shot("Retained");
        GD.Print("Private AI comparison and simulated reference persistence passed");
        EndSession();
        ChooseRubber(TyreCompound.Soft);
        StartSession();
        PauseRace(true);
        PreviewWeather(conditions);
        OpenForecast(true);
        draft.Slots=[0,0,0];
        ApplyForecast();
        Check(changingWeather && coach==null && race.DemonstrationCount==0 && toast==WeatherPracticeNotice,
            "Sunshine to Sunshine pauses lessons even on a dry track");
        PauseRace(false);
        if(race.AutoDrive) SwitchDriver();
        ObserveWeatherLine();
        Check(weatherRecorder!=null && observationTyre==TyreCompound.Soft,"manual dry practice recorder");
        // Synthetic steering trace into the real observation sink. Limits,
        // handovers and the two-lap acceptance rule have physics fixtures.
        for(float d=-reach-115;d<reach+81;d+=30*StepTime)
            weatherRecorder!.Sample(apex+d,0,30,false,StepTime);
        PauseRace(true);
        Check(observations.ContainsKey((TyreCompound.Soft,5)) && (await telemetry.Lines(observationKey)).ContainsKey(5) &&
            coach==null && race.DemonstrationCount==0 && times.Best[0]==0,
            "observations persist separately without teaching or official times");
        var savedObservation=observationDecisions[5];
        liveLaps.Add(OpenLap("Weather"));
        var firstObservation=liveLaps.Rows[^1];
        runLap++;
        weatherRecorder!.SourceLap=runLap;
        weatherRecorder.Break();
        for(float d=-reach-115;d<0;d+=30*StepTime)
            weatherRecorder.Sample(apex+d,0,30,false,StepTime);
        weatherRecorder.Break(reason:"Driver changed");
        liveLaps.Add(OpenLap("Weather"),true);
        Check(observationDecisions[5]==savedObservation &&
            liveLaps.Decision(firstObservation,5).StartsWith("Observed") &&
            liveLaps.Decision(liveLaps.Rows[^1],5)=="Skipped · Driver changed",
            "a later handoff keeps the earlier weather observation and both lap decisions");
        FlushTelemetry();
        var practiceRun=(await telemetry.Runs()).Single(r=>r.Id==runId);
        Check((await telemetry.Load(practiceRun)).Verdicts.Count(v=>v.Knot==5)>=2,"weather verdicts saved by source lap");
        EndSession();
        ChooseRubber(TyreCompound.Medium);
        await BeginLesson();
        Check(coach!.Lesson(5)?.FromPractice==false,"other compounds cannot use the observation");
        EndSession();
        ChooseRubber(TyreCompound.Soft);
        StartSession();
        await WaitForReads(lessonKey,frame);
        Check(!changingWeather && pendingLessons==null && coach?.Lesson(5) is {FromPractice:true,Active:false} &&
            race.BestLap==0,"matching dry replay cannot promote the observation directly");
        EndSession();
        GD.Print("Sunshine observation, SQLite isolation and matching dry compound passed");
        ToggleRecording();
        StartSession();
        RememberTurn(5,0,"Opt-out check");
        Check(!liveLaps.HasDecisions && turnBatch.Count==0,"recording off excludes turn decisions");
        Check(coach==null && comparison==null && race.DemonstrationCount==0,"recording off excludes demonstrations and paint");
        EndSession();
        ToggleRecording();
        GD.Print("Simulated human takeover, SQLite save, reload and recording opt-out passed");
        GD.Print("Garage selection, rain and qualifying defaults passed");
        GD.Print("Telemetry storage, service, AI records, navigation and pit wall passed");
        var retina=new Vector2I(3456,2234);
        SetPowerProfile(true);
        Check(renderLimit==720 && economyScenery && quality==0 && !useShadows && !useFlares && !useFocus &&
            RequestedSamples==Viewport.Msaa.Disabled && Mathf.IsEqualApprox(SceneScale(retina)*retina.Y,720),
            "low power bounds only 3D on a Retina display");
        renderLimit=540;
        useShadows=true;
        ChangeGraphics();
        Check(Mathf.IsEqualApprox(SceneScale(new(2880,1800)),.30f) &&
            SceneScale(new(5120,2880))==.25f && SceneScale(new(800,500))<1,"height cap, minimum scale and small window");
        renderLimit=0; economyScenery=useShadows=false;
        Preferences(System.IO.Path.GetDirectoryName(configPath)!);
        Check(renderLimit==540 && economyScenery && useShadows && !useFocus,"independent scenery, scale and effects persist");
        PrimeGraphics();
        int oldWarmup=warmupFrames;
        warmupFrames=3;
        UpdateLensFlares();
        Check(!focusScreen.Visible,"low power skips focus shader warm-up");
        useFocus=true;
        UpdateLensFlares();
        Check(focusScreen.Visible && currentFocusTaps==8,"manual override primes only the selected low-power lens");
        useFocus=false;
        warmupFrames=oldWarmup;
        EndGraphicsWarmup();
        Check(GetWindow().Msaa3D==Viewport.Msaa.Disabled,"low power survives intro warm-up");
        GraphicsOptions(); settingsPage=2;
        await Shot("LowPower");
        GraphicsPage(3);
        SetWind(Array.IndexOf(WindHeadings,"W"),2);
        var velocity=CircuitWorld.CloudWind;
        var tick=Time.GetTicksUsec();
        Check(velocity.Normalized().IsEqualApprox(Vector2.Left) && Mathf.IsEqualApprox(CircuitWorld.WindStrength,2) &&
            (CircuitWorld.CloudOffset(tick+1000000)-CircuitWorld.CloudOffset(tick)).DistanceTo(velocity)<.00001f,
            "strong wind moves the sky toward west at twice breeze speed");
        ChooseAttendance(3);
        await Shot("Wind");
        SetWind(windHeading,0);
        tick=Time.GetTicksUsec();
        var still=CircuitWorld.CloudOffset(tick);
        Check(CircuitWorld.CloudWind==Vector2.Zero && CircuitWorld.CloudOffset(tick+60000000)==still,
            "calm freezes the sky");
        crowdLevel=0;
        windHeading=DefaultHeading;
        windLevel=1;
        Preferences(System.IO.Path.GetDirectoryName(configPath)!);
        Check(crowdLevel==3,"race weekend attendance persists");
        ChooseAttendance(2);
        Check(windHeading==Array.IndexOf(WindHeadings,"W") && windLevel==0,"wind heading and calm persist");
        tick=Time.GetTicksUsec();
        SetWind(Array.IndexOf(WindHeadings,"N"),1);
        ulong resumed=Time.GetTicksUsec();
        Check(CircuitWorld.CloudWind.Normalized().IsEqualApprox(Vector2.Up) &&
            CircuitWorld.CloudOffset(resumed).DistanceTo(still)<=
                CircuitWorld.DefaultCloudWind.Length()*(resumed-tick)*.000001f+.00001f,
            "changing wind resumes at the same position");
        SetWind(DefaultHeading,1);
        Check(CircuitWorld.CloudWind==CircuitWorld.DefaultCloudWind,"restore default wind");
        GD.Print("Cloud heading, shared velocity, calm, continuous restart and saved wind passed");
        GraphicsOptions();
        SetPowerProfile(false);
        Check(renderLimit==0 && !economyScenery && quality==1 && edgeMode==0 && useFocus && useFlares && useShadows &&
            SceneScale(new(1920,1080))==1 && RequestedSamples==Viewport.Msaa.Msaa2X,"restore original Balanced graphics");
        GD.Print("Low power, Retina scaling, preferences and Balanced restore passed");
        Check(TargetFps(true)==30 && TargetFps(false)==60 &&
            MeasuredFps(603,10_050_000)==60 && MeasuredFps(1800,30_000_001)<60 &&
            MeetsFrameBudget(FrameMilliseconds(16_667),60) && !MeetsFrameBudget(FrameMilliseconds(16_668),60) &&
            MeetsFrameBudget(FrameMilliseconds(33_334),30) && !MeetsFrameBudget(FrameMilliseconds(33_335),30) &&
            BenchmarkVerdict(59.99f,14,60,"Try lower").Contains("below target") &&
            BenchmarkVerdict(45,34,30,"Try lower").Contains("P95 exceeds") &&
            BenchmarkVerdict(100,14,60,"Try lower").Contains("P95 within"),
            "Mac and Windows performance goals distinguish mean and P95 at microsecond resolution");
        GD.Print("Windows 60 FPS and Mac 30 FPS benchmark goals passed");
        CheckGraphicsDevice(Check);
        if(dialog!=Dialog.Graphics) GraphicsOptions();
        GraphicsPage(DevicePage);
        await Shot("GPU");
        GD.Print("Graphics device · "+device.Summary);
        GraphicsOptions();
        await CheckMenuAccess(frame,Check);
        GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        BeginShutdown();
    }

    async Task CheckMenuAccess(Func<Task> frame,Action<bool,string> check)
    {
        SetProcessInput(false);
        selectedPad=3;
        usingPad=true;
        int pages=0,controls=0;
        async Task Inspect(string name)
        {
            QueueRedraw();
            await frame();
            var live=targets.Skip(FirstMenuTarget()).Where(t=>t.Pad!=PadFocus.None).ToArray();
            var screen=new Rect2(Vector2.Zero,Size);
            check(live.Length>0 && live.All(t=>screen.Encloses(t.Area)),name+" focus areas inside the canvas");
            // Every button must be reachable AND have a path back. The two
            // horizontal arrows in a voice list switch lists instead.
            var edges=live.ToDictionary(t=>t.Area,_=>new List<Rect2>());
            var reverse=live.ToDictionary(t=>t.Area,_=>new List<Rect2>());
            foreach(var area in edges.Keys)
            foreach(var direction in new[]{Vector2.Up,Vector2.Down,Vector2.Left,Vector2.Right})
            {
                if(voiceList!=VoiceList.Closed && direction.X!=0) continue;
                var next=NextMenuFocus(area,direction);
                edges[area].Add(next);
                reverse[next].Add(area);
            }
            void Walk(Dictionary<Rect2,List<Rect2>> paths)
            {
                var visited=new HashSet<Rect2>();
                var pending=new Stack<Rect2>();
                pending.Push(live[0].Area);
                while(pending.TryPop(out var cell))
                    if(visited.Add(cell)) foreach(var next in paths[cell]) pending.Push(next);
                check(visited.Count==live.Length,name+" directional focus "+visited.Count+"/"+live.Length);
            }
            Walk(edges);
            Walk(reverse);
            pages++;
            controls+=live.Length;
        }
        void Press(Key key)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            using var e=new InputEventJoypadButton{Device=3,ButtonIndex=button,Pressed=true};
            check(HandlePad(e),"gamepad "+button);
        }
        Welcome();
        await Inspect("Start");
        EnterStudio();
        Open(Dialog.Library);
        saved=Enumerable.Range(1,8).Select(i=>"Saved "+i).ToArray();
        await Inspect("Library");
        using var pan=new InputEventPanGesture{Position=menuList.GetCenter(),Delta=new(0,2)};
        _GuiInput(pan);
        check(page==0,"fractional pan stays on the page");
        _GuiInput(pan);
        check(page==1 && targets.Count==0,"pan advances one page and retires old actions");
        await frame();
        using var wheel=new InputEventMouseButton{Position=menuList.GetCenter(),ButtonIndex=MouseButton.WheelDown,Pressed=true};
        _GuiInput(wheel); await frame();
        check(page==2,"wheel reaches last partial page");
        Press(Key.Pageup); await frame();
        Pad(JoyButton.LeftShoulder); await frame();
        check(page==0,"keyboard and controller page backwards");
        revisions=Enumerable.Repeat(new ProjectStore.Revision(DateTime.UtcNow,track),RevisionsPerPage+1).ToArray();
        revisionPage=0;
        await Inspect("Autosaves");
        Press(Key.Pagedown); await frame();
        check(revisionPage==1,"page through autosaves");
        Press(Key.Escape); await frame();
        check(dialog==Dialog.Library && revisions==null,"autosaves back to library");
        ShowVenue(airfield[0]); await Inspect("Layouts"); CancelDialog();
        foreach(var panel in new[]{Dialog.Themes,Dialog.Help,Dialog.About,Dialog.TestTracks,Dialog.KerbPaint})
        {
            Open(panel);
            await Inspect(panel.ToString());
        }
        Open(Dialog.None);
        var savedPoints=track.Points.ToArray();
        Press(Key.J); await Inspect("Barriers");
        check(dialog==Dialog.Barriers,"keyboard reaches protection preview");
        SetBarrier(-1,1);
        Press(Key.Escape); await frame();
        check(dialog==Dialog.None && track.Points.SequenceEqual(savedPoints),"cancel pending open verge");
        Pad(JoyButton.X); await frame();
        check(dialog==Dialog.Barriers,"controller reaches protection preview");
        SetBarrier(1,1+(int)BarrierMaterial.Modular);
        ApplyBarriers(); await frame();
        check(track.Points[barrierKnot].RightBarrier==BarrierMaterial.Modular,"apply protection");
        Undo(); await frame();
        check(track.Points.SequenceEqual(savedPoints),"undo one protection edit");
        PrepareRace(); await Inspect("Garage");
        SetVoiceList(VoiceList.Engineer); await Inspect("Voices");
        SetVoiceList(VoiceList.Closed);
        OpenWorkshop(); await Inspect("Designs");
        groupOpen=true; await Inspect("Groups"); CloseGroup();
        EditTab(1); await Inspect("Sponsors");
        groupOpen=true; await Inspect("Partner groups"); CloseGroup();
        ChangeCollection(CollectionCount-1); await Inspect("Last sponsor page");
        BrandAt(54); await Inspect("Sponsor colours");
        EditTab(2); await Inspect("Number");
        ChangeSurface(1); await Inspect("Helmet");
        CloseWorkshop(); OpenTyreSetup(); await Inspect("Tyres");
        Open(Dialog.None); GraphicsOptions();
        for(int i=0;i<4;i++) { GraphicsPage(i); await Inspect("Graphics "+i); }
        Press(Key.Escape); await frame();
        check(dialog==Dialog.Graphics && settingsPage==0,"Escape from wind settings");
        GraphicsPage(2); await frame(); Pad(JoyButton.B); await frame();
        check(dialog==Dialog.Graphics && settingsPage==0,"B from power settings");
        GraphicsPage(DevicePage); await Inspect("GPU and FPS");
        Pad(JoyButton.B); await frame();
        check(dialog==Dialog.Graphics && settingsPage==0,"B from device details");
        ControllerOptions(); await Inspect("Controller"); ControllerOptions();
        GraphicsOptions();
        Desk(0); await Inspect("Log");
        report="Private preview"; await Inspect("Report");
        Pad(JoyButton.B); await frame();
        check(deskOpen && !InLogReport,"B closes only report");
        Desk(1); await Inspect("Flags"); Desk(1);
        RequestExit(); await Inspect("Exit"); CancelExit();
        GD.Print($"Menu navigation passed · {controls} control positions on {pages} pages, canvas {Size}");
    }

    void VerifyControllerMappings(Action<bool,string> check)
    {
        // Isolated profiles suppress physical pad events. Feed the same handler
        // used by the setup panel and the live car with two synthetic devices.
        const int chosen=3,other=2;
        bool Send(JoyButton button,int device=chosen,bool pressed=true)
        {
            using var e=new InputEventJoypadButton {Device=device,ButtonIndex=button,Pressed=pressed};
            bool handled=HandlePad(e);
            if(pressed) { e.Pressed=false; HandlePad(e); }
            return handled;
        }
        GraphicsOptions();
        ControllerOptions();
        // The real pad may be connected during a rendered test. Use a
        // distinct model identity so reload cannot match the physical pad.
        SelectPad(1,new(chosen,"probe-selected",true));
        stickDead=.25f; triggerRest=new(.125f,.25f); triggerFull=new(.875f,1);
        bindAction=2; // Pause swaps with Camera.
        check(!Send(JoyButton.Y,other) && !Send(JoyButton.Y,pressed:false) && bindAction==2,
            "wrong controller or release consumed a binding");
        check(Send(JoyButton.Y) && bindAction==-1,"capture Pause");
        bindAction=1; // Pit request swaps with AI / manual.
        check(Send(JoyButton.Back) && bindAction==-1,"capture Pit request");
        bindAction=4;
        check(Send(JoyButton.LeftShoulder) && bindAction==-1,"capture Ghost");
        ControllerOptions();
        GraphicsOptions();

        // Re-run the production loader with fresh defaults and a single listener.
        DefaultButtons.CopyTo(padButtons,0);
        selectedPad=padSlot=-1;
        padGuid="";
        stickDead=.14f; triggerRest=Vector2.Zero; triggerFull=Vector2.One;
        Input.JoyConnectionChanged-=PadConnection;
        InitController();
        ConnectPad([new(other,"probe-other",true),new(chosen,"probe-selected",true)]);
        check(selectedPad==chosen && padGuid=="probe-selected" && padSlot==1 &&
            stickDead==.25f && PadValues(.22f,new(.125f,.25f))==Vector3.Zero &&
            PadValues(1,new(.875f,1))==Vector3.One,"saved pad slot, dead zone and trigger endpoints");
        check(padButtons.SequenceEqual(new[]{JoyButton.Start,JoyButton.Back,JoyButton.Y,JoyButton.X,JoyButton.LeftShoulder,JoyButton.RightShoulder}),
            "six remapped buttons after reloading");
        check(racePaused && Send(JoyButton.Y) && !racePaused,"remapped resume");
        FastForward(); FastForward(); FastForward();
        for(int i=0;i<100 && !race.CanRequestFlatbed;i++) TickSession(.1);
        check(race.CanRequestFlatbed && race.SectorStatus!=SplitStatus.Empty && race.AutoDrive && multiplier==8 &&
            !race.PitRequested && angle==Chase.Chase,"AI on track for controller actions");
        foreach(var button in padButtons)
            check(!Send(button,other) && !Send(button,pressed:false),"ignore alternate pad and release "+button);
        check(Send(JoyButton.RightShoulder) && racePaused && recoveryPrompt==RecoveryPrompt.Tow &&
            Send(JoyButton.B) && !ConfirmingRecovery && racePaused && Send(JoyButton.Y) && !racePaused &&
            !race.DriverRequestedTow,"swapped flatbed shortcut cancels without dispatch");
        check(Send(JoyButton.LeftShoulder) && ghostEnabled &&
            race.AutoDrive && multiplier==8 && !race.PitRequested && !racePaused,"remapped ghost while spectating");
        check(Send(JoyButton.LeftShoulder) && !ghostEnabled && ghostCar==null,"remapped ghost off");
        check(Send(JoyButton.Start) && angle==Chase.Aerial && !racePaused,"remapped camera");
        check(Send(JoyButton.Y) && racePaused && !Send(JoyButton.Back) && !Send(JoyButton.X) &&
            race.AutoDrive && !race.PitRequested,"pause blocks pit request and driver change");
        check(Send(JoyButton.Y) && !racePaused && Send(JoyButton.X) && !race.AutoDrive && multiplier==1,
            "remapped takeover at 1×");
        check(Send(JoyButton.X) && race.AutoDrive && multiplier==1 && !race.PitRequested,
            "remapped return to AI");
        check(Send(JoyButton.Back) && race.PitRequested && pitCalled && race.AutoDrive,
            "remapped pit request leaves the AI driving");
        check(Send(JoyButton.X) && !race.AutoDrive,"manual control before disconnect");
        GoHome();
        check(confirmExit && racePaused,"return prompt pauses the car");
        PadConnection(chosen,false);
        CancelExit();
        check(!confirmExit && racePaused && selectedPad==-1,"cancel cannot undo disconnect pause");
        GD.Print("Simulated controller mappings passed · reload, camera, pause, handoff, pit request and disconnect");
    }
}

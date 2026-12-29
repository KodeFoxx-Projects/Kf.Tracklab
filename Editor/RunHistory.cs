using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    TelemetryStore? telemetry;
    string runId="", lineKey="";
    int runTick, runLap, runCrossings, owners;
    bool mixedWeatherSector;
    (int Lap,bool AI,float Metres)? limitEvent;
    bool recordTelemetry=true;
    readonly List<TracePoint> traceBatch=new(50);
    RunInfo[] runHistory=[];
    RunDetails? detail;
    int runIndex, lapIndex, briefIndex, plotMode;
    int noteTurn;
    Dictionary<int,ReadOnlyMemory<TracePoint>> lapTraces=new();
    int[] recordedLaps=[];
    float historyGraphCursor=-1;
    bool hasWaterTrace;
    HistoryChart? historyChart;
    enum ReviewTab { Graphs, Corners, Lines, Times }
    SessionComparison sessionTimes=new(), historyTimes=new();
    LapReview liveLaps=new(),historyLaps=new();
    bool keepStint,breakBefore;
    int lastOwner;
    int lastDriver, fastestDriver;
    int liftSamples,liftGear,liftLap=-1,liftReported=-1,liftTick;
    ReviewTab reviewTab;
    HistoryPass[] humanPasses=[],aiPasses=[];
    int humanPass,aiPass;
    bool loadingHistory;
    CancellationTokenSource? historyRead;
    Task<Dictionary<int,string>>? pendingLines;
    readonly Dictionary<int,LineChoice> learnedLines=new();

    void InitTelemetry(string directory)
    {
        if(tvTest || captureLeft>0 || !recordTelemetry) return;
        telemetry??=new TelemetryStore(directory,s=>playtest?.Write("warning",s));
    }
    void ToggleRecording()
    {
        recordTelemetry=!recordTelemetry;
        if(!recordTelemetry) EndTelemetry();
        else InitTelemetry(Path.GetDirectoryName(configPath)!);
        SavePreferences();
        QueueRedraw();
    }
    void BeginTelemetry()
    {
        if(keepStint) liveLaps.NextStint();
        else liveLaps=new();
        keepStint=breakBefore=false;
        lastOwner=0;
        runTick=runLap=runCrossings=owners=0;
        Array.Clear(recentSlip);
        liftSamples=liftTick=0;
        liftLap=liftReported=-1;
        // A live forecast can begin halfway through a sector. The simulation
        // keeps its clock, but the new recording did not see the whole gate.
        mixedWeatherSector=changingWeather && race.SectorTime>0 && race.SectorStatus!=SplitStatus.Empty;
        limitEvent=null;
        sessionTimes=new();
        Array.Clear(timingResults);
        Array.Clear(timingLeaders);
        sessionMap=null;
        lastDriver=fastestDriver=0;
        learnedLines.Clear();
        traceBatch.Clear();
        lineKey=Path.GetFileNameWithoutExtension(timingFile);
        if(practice?.Lesson!=null) return;
        if(changingWeather) lineKey+="-variable-"+Guid.NewGuid().ToString("N");
        pendingLines=recordTelemetry && !tvTest && !changingWeather ? telemetry?.Lines(lineKey):null;
        StartLineTrials();
        if(!recordTelemetry || telemetry==null || !telemetry.Available || tvTest || captureLeft>0) return;
        runId=Guid.NewGuid().ToString("N");
        if(!changingWeather) BeginCoaching();
        var metadata=new RunInfo(runId,lineKey,track.Name,CarNames[ClassId],changingWeather?"Changing weather · Practice":
            practice!=null?$"Corner {layout.TurnNumber(practice.Knot)}":PlanNames[(int)program]+" · "+TyreSetupLabel,
            DateTimeOffset.UtcNow.ToString("O"),BuildInfo.Id){Turns=Gates(layout),Length=layout.Length,Width=track.Width,
                StartConditions=sessionStartLabel,
                Sectors=guide?.Sectors.ToArray(),Centreline=CoursePoints(layout)};
        sessionMap=new(metadata);
        telemetry.Start(metadata);
        playtest?.Write("telemetry","Recording at 10 Hz · "+carClass);
    }
    readonly List<TurnVerdict> turnBatch=new();
    void FlushTelemetry()
    {
        if(runId.Length!=0 && traceBatch.Count>0) telemetry?.Sample(runId,traceBatch.ToArray());
        if(runId.Length!=0 && turnBatch.Count>0) telemetry?.Verdicts(runId,turnBatch.ToArray());
        turnBatch.Clear();
        traceBatch.Clear();
    }
    void EndTelemetry()
    {
        ClearComparison();
        StopLessonTrials();
        FlushTelemetry();
        if(practice==null && owners!=0 && view==View.Race)
        {
            var partial=OpenLap(keepStint?"Weather":"Partial");
            if(runId.Length!=0) telemetry?.Lap(runId,partial);
            if(keepStint) liveLaps.Add(partial);
        }
        if(!keepStint) liveLaps=new();
        ReleaseLapReview();
        if(runId.Length!=0) playtest?.Write("telemetry",$"Run ended · {runTick/120} s · {runCrossings} crossings");
        runId="";
        pendingLines=null;
        StopLineTrials();
    }
    void Brief(string message)
    {
        if(runId.Length>0) telemetry?.Brief(runId,message);
        playtest?.Write("briefing",message);
    }

    LapResult OpenLap(string status)=>new(runLap,owners==0?(race.AutoDrive?"AI":"Manual"):Ownership,
        0,false,sessionTimes.CompletedSector(0),sessionTimes.CompletedSector(1),sessionTimes.CompletedSector(2))
    {
        Timing=sessionTimes.Timing,Status=status,Weather=race.TimeOfDay==TrackTime.Day?SkyLabel:SkyLabel+" · "+race.TimeOfDay,Tyre=race.Compound.ToString(),
        FinishLimit=limitEvent?.Metres,Stint=liveLaps.Stint,Progress=race.Progress
    };

    void ResetTelemetryLap()
    {
        StopAutomaticLines();
        mixedWeatherSector=false;
        var partial=OpenLap("Pit / reset");
        if(practice==null) liveLaps.Add(partial);
        sessionTimes.ResetLap();
        coach?.Break();
        coach?.FinishLap(false);
        weatherRecorder?.Break(reason:"Pit or reset");
        if(practice==null) liveLaps.NextStint();
        taughtThisLap=0;
        if(runId.Length>0) telemetry?.Lap(runId,partial);
        runLap++; owners=0;
        ResetStrategy();
    }

    void RecordLimit()
    {
        if(runId.Length!=0) limitEvent=(runLap,race.AutoDrive,race.Progress);
        Brief(FormattableString.Invariant($"Track limits · Lap {runLap} S{race.Sector} · all tyres outside at {race.Progress:F1} m · {race.Surface}"));
    }

    void TickTelemetry(bool crossed)
    {
        if(pendingLines is {IsCompleted:true} result)
        {
            pendingLines=null;
            foreach(var pair in result.Result)
            {
                if(!CornerPractice.CanStart(layout,pair.Key)) continue;
                try
                {
                    var pack=JsonSerializer.Deserialize<LineMemory>(pair.Value);
                    if(pack?.Evidence==null || pack.Evidence.Length>LineNames.Length || pack.Evidence.Any(x=>x.Knot!=pair.Key)) continue;
                    if(practice!=null)
                    {
                        if(practice.Knot==pair.Key) practice.LoadEvidence(pack.Evidence);
                    }
                    else if(pack.Winner==CornerPractice.Winner(pair.Key,pack.Evidence) && pack.Winner!=LineChoice.Reference && Enum.IsDefined(pack.Winner) &&
                        pack.Evidence.Any(e=>e.Choice==pack.Winner && e.Runs>=2) && race.UseLine(pair.Key,pack.Winner))
                    {
                        learnedLines[pair.Key]=pack.Winner;
                        Brief($"Turn {layout.TurnNumber(pair.Key)} · recalled {LineNames[(int)pack.Winner]}");
                    }
                }
                catch(JsonException) { playtest?.Write("warning","Invalid corner history ignored"); }
            }
        }
        ulong learningAt=crossed?Time.GetTicksUsec():0;
        TickLineLearning(crossed);
        if(crossed) frameTimings.Current.Teaching+=Time.GetTicksUsec()-learningAt;
        runTick++;
        int owner=race.AutoDrive?1:2;
        breakBefore|=lastOwner!=0 && lastOwner!=owner;
        lastOwner=owner;
        owners|=owner;
        if(practice==null)
            sessionTimes.Step(race.AutoDrive,!race.PitRequested && !race.NeedsRecovery && !race.StagingCrash &&
                race.SectorStatus!=SplitStatus.Empty && race.Flag is (TrackFlag.None or TrackFlag.Green) &&
                race.WithinTrackLimits && race.Surface!=Surface.Pit && race.Damage==0 && race.Gear>=0);
        if(limitEvent is {} incident && (incident.Lap!=runLap || incident.AI!=race.AutoDrive)) limitEvent=null;
        if(limitEvent is {} pending) sessionTimes.MarkLimit(pending.Metres);
        if(runTick%12!=0) return;
        if(practice==null) SampleCoaching();
        if(runId.Length==0) return;
        traceBatch.Add(new(runTick,runLap,race.Progress,race.Position.X,race.Position.Y,
            race.Speed,race.Throttle,race.Brake,race.Steering,race.FrontTyreTemp,race.RearTyreTemp,
            race.Fuel,race.Wear,race.TyreGripFactor,race.Slip,race.LateralG,race.LongitudinalG,race.AutoDrive)
        {
            PadBrake=race.GamepadDriving && !race.AutoDrive?race.AppliedBrake:null,
            PadGas=race.GamepadDriving && !race.AutoDrive?race.AppliedThrottle:null,
            PadStick=race.GamepadDriving && !race.AutoDrive?race.PadStick:null,
            Rainfall=race.Rainfall,LocalWater=race.LocalWetness,TrackTempC=trackTempC,Compound=race.Compound.ToString(),
            Surface=race.Surface.ToString(),WithinTrackLimits=race.WithinTrackLimits,LimitAt=limitEvent?.Metres,
            BreakBefore=breakBefore,LapSeconds=race.LapTime
        });
        breakBefore=false;
        limitEvent=null;
        if(practice==null)
        {
            sessionTimes.Sample(traceBatch[^1]);
            liveLaps.Sample(traceBatch[^1]);
            CompareStraight(traceBatch[^1]);
        }
        if(traceBatch.Count==50) FlushTelemetry();
    }

    // Compare pedals at the same distance. Eleven uninterrupted 10 Hz samples
    // span one second. This is a difference to review, not a proven time gain.
    bool StraightEligible=>race.AutoDrive && owners==1 && race.SectorStatus==SplitStatus.Provisional &&
        !race.FinishRequested && !race.NeedsRecovery && !race.StagingCrash &&
        multiplier==1 && !changingWeather && race.Damage==0 && race.DebrisSeconds==0 &&
        race.Flag is (TrackFlag.None or TrackFlag.Green) && !race.ManagingHeat && !race.BrakeHot &&
        !race.CoachingActive && !race.CorrectingLine && !race.TractionLimited && !race.BrakeLimited &&
        (race.Order is PaceOrder.Push or PaceOrder.Qualifying || race.Order==PaceOrder.Plan && program!=RunPlan.LongRun);

    void CompareStraight(in TracePoint ai)
    {
        var you=sessionTimes.You;
        if(liftReported==runLap || liftTick>0 && runTick-liftTick<28*120 || you.Best[0]<=0 || you.Partial ||
            !StraightEligible || !ai.AI || ai.BreakBefore || ai.LimitAt!=null || ai.Surface!="Asphalt" || ai.WithinTrackLimits!=true ||
            ai.Speed<20 || ai.Gas>.8f || ai.Brake>.01f || Math.Abs(ai.Steering)>.08f || Math.Abs(ai.LateralG)>.18f ||
            ai.Slip>.1f || race.TargetSpeed<=ai.Speed+.25f || sessionMap?.TurnAt(ai.Metres)!=null ||
            AtMetres(you.Trace,ai.Metres) is not {AI:false,Gas:>=.995f,Brake:<=.01f,Surface:"Asphalt",
                WithinTrackLimits:true,BreakBefore:false,LimitAt:null,Slip:<=.1f} human ||
            Math.Abs(human.LateralG)>.18f || human.Speed<=ai.Speed || human.Speed-ai.Speed>5 ||
            human.Compound!=ai.Compound || Math.Abs(human.Grip-ai.Grip)>.03f || Math.Abs(human.Fuel-ai.Fuel)>.05f ||
            Math.Abs(human.Wear-ai.Wear)>.05f || Math.Abs(human.LocalWater.GetValueOrDefault()-race.LocalWetness)>.02f)
        {
            liftSamples=0;
            return;
        }
        if(liftLap!=runLap || liftGear!=race.Gear) liftSamples=0;
        liftGear=race.Gear;
        liftLap=runLap;
        // Check the driver's actual targets, even when the guide is hidden.
        float decel=Math.Max(2,Vehicle.For(carClass).Grip*ai.Grip*race.BrakeEfficiency*.68f+Vehicle.Gravity*Math.Min(0,race.Grade));
        float horizon=ai.Speed*.35f+ai.Speed*ai.Speed/(2*decel);
        for(float d=16;d<horizon+16;d+=16)
            if(race.SpeedAt(layout.StartDistance+ai.Metres+d)<race.TargetSpeed)
            {
                liftSamples=0;
                return;
            }
        if(++liftSamples<11 || !ClearRadio || hudHidden) return;
        liftTick=runTick;
        liftReported=runLap;
        Brief(Invariant($"Straight at {ai.Metres:F0} m · Your solo lap held full throttle · AI at or below 80% for 1 s"));
    }

    string Ownership=>owners switch { 1=>"AI", 2=>"Manual", 3=>"Assisted", _=>"Unclassified" };
    void FinishTraceLap()
    {
        // A pit reset also advances the history index, without crossing the line.
        runCrossings++;
        bool valid=!changingWeather && race.LastCrossingTimed;
        firstDrive?.Crossing(valid,owners,race.LastLap,runLap);
        if(valid)
        {
            timingResults[0]=GateResult(0,race.LastLap,owners);
            if(owners==3) Array.Clear(timingResults);
            lastDriver=owners;
            if(fastestDriver==0 || ClockMs(race.BestLap)<ClockMs(timingLeaders[0]))
                fastestDriver=owners;
            timingLeaders[0]=race.BestLap;
            race.BestSectors.CopyTo(timingLeaders,1);
        }
        string status=changingWeather?"Weather":owners==3?"Shared":valid?"Timed":
            race.PitRequested?"Pit":race.LastCrossingFlying?"Invalid":race.Lap==1?"Out lap":"Warm-up";
        var completed=OpenLap(status) with {Seconds=valid?race.LastLap:0,Valid=valid,Progress=layout.Length};
        liveLaps.Add(completed);
        if(runId.Length!=0)
        {
            FlushTelemetry();
            telemetry?.Lap(runId,completed);
        }
        sessionTimes.Finish(owners,runLap,valid,race.LastCrossingFlying,race.LastLap);
        float aiBest=times.ByOwner?[1][0]??0;
        bool beatAI=valid && owners==2 && race.LastLap>0 && aiBest>0 && ClockMs(race.LastLap)<ClockMs(aiBest);
        ulong learningAt=Time.GetTicksUsec();
        coach?.FinishLap(beatAI);
        winningLap=beatAI ? runLap : null;
        frameTimings.Current.Teaching+=Time.GetTicksUsec()-learningAt;
        if(valid)
        {
            if (beatAI && coach!=null && (times.ByOwner![2][0]==0 || ClockMs(race.LastLap)<ClockMs(times.ByOwner[2][0])))
            {
                string margin=$"{LapClock.Gain(aiBest,race.LastLap)} s faster than AI";
                string report=$"Manual best · {margin} · {taughtThisLap} new lines";
                Brief(report); Notify(report);
            }
            RecordOwnership();
        }
        taughtThisLap=0;
        owners=0; runLap++;
    }

    // HistoryPass.Trace is a slice that keeps its entire run alive. Release
    // comparison sources as well as the visible run before opening another.
    void ClearRunDetails()
    {
        ReleaseLapReview();
        historyLaps=new();
        detail=null;
        historyMap=null;
        historyChart=null;
        historyTimes=new();
        lapTraces.Clear();
        recordedLaps=[];
        humanPasses=aiPasses=[];
        reviews=[];
        reviewTurns=[];
        turnLeft=turnRight=turnHuman=turnAI=[];
    }

    void CloseHistory()
    {
        historyRead?.Cancel();
        historyRead?.Dispose();
        historyRead=null;
        loadingHistory=false;
        runHistory=[];
        ClearRunDetails();
    }

    bool HistoryActive(CancellationToken token) =>
        !token.IsCancellationRequested && GodotObject.IsInstanceValid(this) && IsInsideTree();

    async void OpenHistory()
    {
        if(loadingHistory || historyRead!=null) return;
        toastTime=0;
        reviewTab=ReviewTab.Graphs;
        historyRead=new();
        var token=historyRead.Token;
        loadingHistory=true;
        detail=null;
        Open(Dialog.Telemetry);
        FlushTelemetry();
        var folder=Path.GetDirectoryName(configPath)!;
        if(recordTelemetry) InitTelemetry(folder);
        else telemetry??=TelemetryStore.OpenExisting(folder,s=>playtest?.Write("warning",s));
        if(telemetry==null)
        {
            runHistory=[];
            loadingHistory=false;
            QueueRedraw();
            return;
        }
        var runs=await telemetry.Runs(token);
        if(!HistoryActive(token)) return;
        runHistory=runs;
        loadingHistory=false;
        SelectRun(0);
    }
    async void SelectRun(int index)
    {
        if(loadingHistory || historyRead==null || runHistory.Length==0 || telemetry==null) { QueueRedraw(); return; }
        var token=historyRead.Token;
        runIndex=Math.Clamp(index,0,runHistory.Length-1);
        loadingHistory=true;
        ClearRunDetails();
        var loaded=await telemetry.Load(runHistory[runIndex],token);
        if(!HistoryActive(token)) return;
        int mode=plotMode;
        var currentTrack=track.Copy();
        // Only immutable trace data crosses threads. All canvas work stays with Godot.
        var prepared=await Task.Run(()=>
        {
            var groups=HistoryChart.Group(loaded.Samples);
            int first=loaded.Laps.Where(l=>l.Valid && groups.ContainsKey(l.Number)).OrderBy(l=>l.Seconds)
                .Select(l=>l.Number).FirstOrDefault(loaded.Samples.LastOrDefault().Lap);
            var course=ReviewCourse(loaded.Info,currentTrack);
            if(loaded.Info.Turns is {Length:>0} old && old.Any(t=>t.Knot<0) &&
               course.Turns is {Length:>0} gates && gates.All(t=>t.Knot>=0))
                loaded=loaded with {Info=course,
                    Briefings=Array.ConvertAll(loaded.Briefings,n=>ReviewTurnLabels(n,gates))};
            bool water=HistoryChart.HasWater(loaded.Samples);
            int channel=mode==4 && !water?0:mode;
            return (groups,first,water,channel,chart:new HistoryChart(loaded,groups,first,channel),lines:HistoryPass.Read(loaded),
                map:new TraceMap(course,loaded.Samples),times:SessionComparison.FromHistory(loaded),
                laps:LapReview.FromHistory(loaded,groups));
        });
        if(!HistoryActive(token)) return;
        detail=loaded;
        historyTimes=prepared.times;
        historyLaps=prepared.laps;
        lapTraces=prepared.groups;
        recordedLaps=lapTraces.Keys.Order().ToArray();
        historyGraphCursor=-1;
        hasWaterTrace=prepared.water;
        plotMode=prepared.channel;
        historyChart=prepared.chart;
        historyMap=prepared.map;
        noteTurn=0;
        reviewTurns=historyMap.Turns;
        humanSource=aiSource=runIndex;
        briefIndex=Math.Max(0,loaded.Briefings.Length-1);
        SelectPasses(prepared.lines.human,prepared.lines.ai);
        lapIndex=prepared.first;
        loadingHistory=false;
        padArea=default;
        QueueRedraw();
    }

    static string HistoryStart(RunInfo info)
    {
        if(!string.IsNullOrEmpty(info.StartConditions)) return "Start  "+info.StartConditions;
        string key=info.Layout??"";
        bool prepared=key.Contains("-rubbered",StringComparison.Ordinal);
        string time=key.Contains("-Morning",StringComparison.Ordinal)?"Morning":
            key.Contains("-Sunset",StringComparison.Ordinal)?"Sunset":
            key.Contains("-Night",StringComparison.Ordinal)?"Night":prepared?"Day":"";
        return time==""?"Earlier run   ·   Start unknown":
            "Start  "+time+(prepared?" · Rubbered in":" · Grip unknown");
    }

    void HistoryPanel()
    {
        if(lapScreen) { DrawLapReview(); return; }
        var b=new Rect2((Size-new Vector2(882,548))/2,new(882,548));
        Register(b); FloatBox(b,16); Box(b,Panel,16);
        float x=b.Position.X+24,y=b.Position.Y,r=b.End.X-24;
        Label("Run history",x,y+34,24,Text,bold);
        // Focus the review tabs first. Repeating A after opening a run must
        // never disable recording for the next drive.
        if(!loadingHistory && detail!=null)
            Choice(new(x+156,y+14,440,40),["Graphs","Corners","Compare lines","You vs AI"],(int)reviewTab,i=>SetReview((ReviewTab)i));
        IconButton(new(r-37,y+15,36,36),"close",CancelDialog,"Close  ·  Esc");
        Button(new(r-199,y+15,151,36),recordTelemetry?"Recording on":"Recording off",ToggleRecording,
            hint:"Collect driving data and AI lessons during your next session");
        Label(detail==null?"LOCAL TELEMETRY":$"LOCAL / {detail.Info.Build} / 10 Hz",x,y+66,12,Dim,bold,0,234);
        if(detail!=null && !loadingHistory)
            Button(new(r-152,y+55,152,29),AllLapsTitle,historyLaps.Rows.Count>0?OpenLapReview:null);
        if(loadingHistory || detail==null)
        {
            Center(loadingHistory?"Loading telemetry…":telemetry?.Available==false?"Local telemetry is unavailable. Check F9.":"Complete a run with recording on to see your telemetry.",b,18,Dim);
            return;
        }
        var info=detail.Info;
        Label(HistoryStart(info),x+346,y+66,13,Text,bold,.5f,208);
        Label(usingPad?"LB / RB   Switch view":"Tab   Switch view     ↑ ↓   Controls",r-169,y+66,12,Dim,medium,1,206);
        string stamp=DateTimeOffset.TryParse(info.Started,out var when)?when.ToLocalTime().ToString("dd MMM  HH:mm"):"";
        menuList=new(x,y+88,r-x,36);
        Button(new(x,y+88,98,36),"Newer",runIndex==0?null:()=>SelectRun(runIndex-1),hint:"Newer run  ·  PgUp");
        Button(new(r-98,y+88,98,36),"Older",runIndex+1==runHistory.Length?null:()=>SelectRun(runIndex+1),hint:"Older run  ·  PgDn");
        string title=$"{runIndex+1}/{runHistory.Length}  ·  {stamp}  /  {info.Track}  /  {info.Car}  /  {info.Plan}";
        Label(title,x+416,y+106,Measure(title,16,bold)>612?14:16,Text,bold,.5f,612);
        if(reviewTab==ReviewTab.Times) DrawComparisonTimes(historyTimes,x,y+135,r,true);
        else if(reviewTab==ReviewTab.Graphs) DrawHistoryGraphs(x,y,r,detail);
        else DrawHistoryLines(x,y,r);
        Line(x,y+444,r,y+444,Divider);
        int count=detail.Briefings.Length;
        if(reviewTab==ReviewTab.Times && historyMap!=null)
        {
            int turn=historyMap.Cursor>=0?historyMap.TurnAt(historyMap.Cursor)?.Number??0:0;
            if(turn>0 && turn!=noteTurn && !historyMap.ShowIncident) FocusTurnNote(turn);
            noteTurn=turn;
            Label(historyMap.Summary,r,y+463,13,Text,bold,1,510);
        }
        else noteTurn=0;
        Label($"RUN {runIndex+1}   /   ENGINEER NOTES"+(count>0?$"     {briefIndex+1} / {count}":""),x,y+463,12,High,bold);
        if(reviewTab is ReviewTab.Corners or ReviewTab.Lines && (humanSource!=runIndex || aiSource!=runIndex))
            Label($"You   {runHistory[humanSource].Plan}     /     AI   {runHistory[aiSource].Plan}",r,y+463,12,Dim,medium,1,535);
        else if(reviewTab is ReviewTab.Corners or ReviewTab.Lines)
            Label(info.Layout?.Contains("-variable-",StringComparison.Ordinal)==true?"Changing weather limits comparisons to this run.":
                "Only runs with the same layout, car class and starting conditions can be compared.",r,y+463,12,Dim,medium,1,535);
        string note=count>0?detail.Briefings[briefIndex]:"No notes for this run";
        int cut=note.Length;
        while(cut>0 && Measure(note[..cut],15,medium)>716) cut=Math.Max(0,note.LastIndexOf(' ',cut-1));
        if(cut==0) cut=note.Length;
        Label(note[..cut],x,y+487,15,Text,medium,0,716);
        if(cut<note.Length) Label(note[cut..].TrimStart(),x,y+509,15,Text,medium,0,716);
        Button(new(r-97,y+478,44,36),"‹",briefIndex>0?()=>briefIndex--:null,hint:"Previous engineer note");
        Button(new(r-45,y+478,44,36),"›",briefIndex+1<count?()=>briefIndex++:null,hint:"Next engineer note");
    }

    void StepHistoryGraph(int direction,bool fine) => MoveHistoryGraph(direction*(fine?1:10));

    void MoveHistoryGraph(float samples)
    {
        if(historyChart is not { Parts.Length:>0 } chart || detail==null || !chart.Matches(detail,lapIndex,plotMode)) return;
        int last=chart.Samples.Length-1;
        if(historyGraphCursor<0) historyGraphCursor=samples<0?last:0;
        else historyGraphCursor=Math.Clamp(historyGraphCursor+samples,0,last);
        QueueRedraw();
    }

    void DrawHistoryGraphs(float x,float y,float r,RunDetails detail)
    {
        if(historyChart==null || !historyChart.Matches(detail,lapIndex,plotMode))
            historyChart=new HistoryChart(detail,lapTraces,lapIndex,plotMode);
        var chart=historyChart;
        var lap=chart.Lap;
        // A weather change can start a recording halfway through a stint.
        // Skip lap numbers with no recorded samples.
        int current=Array.BinarySearch(recordedLaps,lapIndex);
        void SelectLap(int index) { lapIndex=recordedLaps[index]; historyGraphCursor=-1; }
        Button(new(x,y+138,37,32),"−",current>0?()=>SelectLap(current-1):null,hint:"Previous recorded lap");
        Button(new(x+129,y+138,37,32),"+",current>=0 && current+1<recordedLaps.Length?()=>SelectLap(current+1):null,
            hint:"Next recorded lap");
        Label($"Lap {lapIndex}",x+83,y+155,15,Text,bold,.5f);
        Label(lap.Driver==null?"Incomplete":$"{lap.Driver}   /   "+(lap.Valid?TimeLabel(lap.Seconds):"Untimed"),x+184,y+155,15,Text,bold);
        Choice(new(x+459,y+138,375,32),hasWaterTrace?["Speed","Pedals","Tyres","G load","Weather"]:
            ["Speed","Pedals","Tyres","G load"],plotMode,i=>plotMode=i);
        var reference=chart.Reference;
        bool weather=plotMode==4;
        var graph=new Rect2(x,y+187,542,weather?189:180);
        var map=new Rect2(x+555,y+187,279,180);
        Color bg=new("101820"),grid=new("344350"),axis=new("C4D0DC");
        Color main=new(weather?"58D7FF":"50EDB0"),second=new("FF9666"),grey=new("9EABBF");
        Box(graph,bg,10); Box(map,bg,10);
        if(chart.Parts.Length==0)
        {
            Center("No continuous samples for this lap",graph,15,White);
            Center("Try another lap",map,15,axis);
            return;
        }
        var origin=new Vector2(x+46,y+324);
        for(int i=0;i<=4;i++)
        {
            float value=float.Lerp(chart.Bottom,chart.Top,i*.25f);
            float row=origin.Y+chart.Y(value);
            Line(origin.X,row,origin.X+HistoryChart.Columns,row,grid);
            if(i%2==0 && (i>0 || !weather)) Label($"{value:0}",origin.X-8,row,12,axis,medium,1);
        }
        if(weather)
        {
            Label("Sky",origin.X-8,y+333,11,axis,medium,1);
            Label("Road",origin.X-8,y+347,11,axis,medium,1);
            foreach(var band in chart.Weather)
            {
                var area=new Rect2(origin.X+band.Left,y+(band.Sky?327:341),band.Right-band.Left,13);
                Color fill=new(band.State switch {
                    "Heavy rain"=>"973B22", "Rain"=>"6A4629", "Wet"=>"115996",
                    "Damp"=>"3E536E", "Dry"=>"185744", _=>"33404B"
                });
                Box(area,fill);
                if(area.Size.X>Measure(band.State,11,bold)+12) Center(band.State,area,11,White,bold);
            }
        }
        float axisY=y+(weather?364:349);
        Label("0",origin.X,axisY,12,axis);
        Label(chart.ByDistance?"Distance from start (m)":"Time since first sample (s)",x+286,axisY,13,axis,medium,.5f);
        Label($"{chart.Span:0.#}",x+526,axisY,12,axis,medium,1);
        DrawSetTransform(map.GetCenter());
        if(reference.Valid) DrawPolyline(chart.GreyMap,grey,3.8f,true);
        foreach(var part in chart.Parts) DrawPolyline(part.Map,main,2,true);
        DrawSetTransform(origin);
        if(reference.Valid) DrawPolyline(chart.Grey,grey,1.9f,true);
        foreach(var part in chart.Parts)
        {
            DrawPolyline(part.Primary,main,2,true);
            if(plotMode>0) DrawPolyline(part.Secondary,second,1.8f,true);
        }
        DrawSetTransform(Vector2.Zero);
        TracePoint? sample=historyGraphCursor>=0?chart.Samples[Math.Min(chart.Samples.Length-1,Mathf.RoundToInt(historyGraphCursor))]:
            usingPad?null:map.HasPoint(pointer)?chart.AtMap(pointer-map.GetCenter()):
            graph.HasPoint(pointer)?chart.AtGraph(pointer.X-origin.X):null;
        var active=sample is {} here?historyMap?.TurnAt(here.Metres):null;
        if(chart.ByDistance && historyMap!=null)
            TurnTicks(historyMap,origin.X,graph.Position.Y+1,HistoryChart.Columns,136,chart.Span,active?.Number??0);
        string info=lap.Valid?$"S1  {TimeLabel(lap.S1)}     S2  {TimeLabel(lap.S2)}     S3  {TimeLabel(lap.S3)}":
            "Partial or untimed lap   ·   No reference";
        string hint=usingPad?"Right stick   Inspect graph and map":graph.HasPoint(pointer)?"Gap in recorded samples":
            "Hover or use ← → to inspect   ·   Shift for one sample";
        if(sample is {} p)
        {
            float mx=origin.X+chart.X(p);
            Line(mx,origin.Y-HistoryChart.Height,mx,origin.Y,axis);
            var spot=map.GetCenter()+chart.Project(p);
            Dot(spot,8,bg); Dot(spot,6,main);
            void Mark(float value,Color color)
            {
                var at=new Vector2(mx,origin.Y+chart.Y(value));
                Dot(at,5,bg); Dot(at,3.5f,color);
            }
            info=(active is {} turn?$"T{turn.Number}   ·   ":"")+$"{(p.AI?"AI":"Manual")}   ·   {p.Metres:F0} m   ·   {(p.Tick-chart.Samples[0].Tick)/120f:F1} s from first sample";
            hint=$"{p.Speed*3.6f:F0} km/h   ·   Grip {p.Grip:P0}   ·   Wear {p.Wear:P0}";
            if(chart.ReferencePoint(p.Metres) is {} otherPoint)
            {
                var match=map.GetCenter()+chart.Project(otherPoint);
                Dot(match,4,bg); Dot(match,3,grey);
                float other=chart.Value(otherPoint);
                Mark(other,grey);
                float difference=chart.Value(p)-other;
                string unit=plotMode==1?"percentage points":chart.Unit;
                hint=$"{chart.Metric} {difference:+0.00;-0.00;0.00} {unit} vs lap {reference.Number}";
            }
            if(plotMode>0) Mark(chart.Value(p,true),second);
            Mark(chart.Value(p),main);
        }
        void KeyLabel(float left,Color color,string text)
        {
            Box(new(left,y+384,18,10),bg,3);
            Line(left+3,y+389,left+15,y+389,color,3);
            Label(text,left+24,y+389,14,Text,bold);
        }
        string Reading(bool secondary)
        {
            if(sample is not {} point) return chart.Unit;
            if(weather) return secondary && point.Rainfall is >0 and <.01f?"<1%":$"{chart.Value(point,secondary):0.#}%";
            return $"{chart.Value(point,secondary):0.##} {chart.Unit}";
        }
        KeyLabel(x,main,$"{chart.Metric}  {Reading(false)}");
        if(plotMode>0) KeyLabel(x+205,second,$"{chart.SecondMetric}  {Reading(true)}");
        if(weather)
        {
            var point=sample??chart.Samples[0];
            string tyre=point.Compound is { Length:>0 } set ? set+" tyres" : "Tyres unavailable";
            string heat=point.TrackTempC is {} temp ? $"Track {temp:0.#} °C" : "Track temp unavailable";
            Label((sample==null?"At start   ·   ":"")+tyre+"   ·   "+heat,r,y+389,14,Text,bold,1,411);
            if(sample!=null)
                hint=$"{HistoryChart.SkyState(point.Rainfall!.Value)}   ·   {HistoryChart.RoadState(point.LocalWater!.Value)} road   ·   Grip {point.Grip:P0}";
            else info="Sky and road conditions across the recorded lap";
        }
        else if(reference.Valid)
            KeyLabel(x+449,grey,$"{chart.Metric}   ·   {reference.Driver} lap {reference.Number}   ·   {TimeLabel(reference.Seconds)}");
        else Label(chart.ByDistance?"No matching timed lap":"Time view   ·   No lap comparison",r,y+389,14,Dim,medium,1);
        Label(info,x,y+422,14,Text,medium,0,412);
        if(plotMode==1 && sample is {PadBrake: {} applied,PadGas: {} power})
            hint=$"Pad applied   ·   Gas {power:P0}   ·   Brake {applied:P0}";
        Label(hint,r,y+422,14,Dim,medium,1,410);
    }

    void DrawHistoryLines(float x,float y,float r)
    {
        Color orange=new("FF993D"),cyan=new("44DFFF"),background=new("101820");
        bool moreRuns=Enumerable.Range(0,runHistory.Length).Any(i=>i!=runIndex && CompatibleRun(i));
        Vector2[] Pick(float left,bool aiDriver,Color color,HistoryPass[] passes,int index,Action<int> change)
        {
            int source=aiDriver?aiSource:humanSource;
            string driver=aiDriver?"AI":"You";
            var run=runHistory[source];
            Button(new(left,y+138,85,32),$"Run {source+1}  ↻",moreRuns?()=>NextSource(aiDriver):null,
                hint:$"Cycle matching runs for {driver}   ·   {run.Track}   /   {run.Plan}   /   {run.Build}");
            Button(new(left+91,y+138,32,32),"‹",index>0?()=>{change(index-1);ReviewPasses();}:null,hint:"Previous trace");
            Button(new(left+378,y+138,32,32),"›",index+1<passes.Length?()=>{change(index+1);ReviewPasses();}:null,hint:"Next trace");
            var pass=passes.ElementAtOrDefault(index);
            string title=pass==null?$"{driver} · No trace":$"{driver}   ·   Lap {pass.Lap}   ·   {pass.Status}";
            if(pass!=null && passes.Length>1 && !pass.Timed)
                title=$"{driver} {index+1}/{passes.Length}  ·  Lap {pass.Lap}  ·  {(pass.Status.StartsWith("Assisted",StringComparison.Ordinal)?"Assisted":"Partial")}";
            Box(new(left+128,y+138,245,32),background,7);
            Label(title,left+250,y+154,13,color,bold,.5f,239);
            return pass?.Path??[];
        }
        var human=Pick(x,false,orange,humanPasses,humanPass,i=>humanPass=i);
        var ai=Pick(r-410,true,cyan,aiPasses,aiPass,i=>aiPass=i);
        var map=new Rect2(x,y+183,366,218);
        var zoom=new Rect2(x+378,y+183,456,218);
        Box(map,background,10); Box(zoom,background,10);
        var main=human.Length>0?human:ai;
        if(main.Length==0) { Center("No driving samples",map,15,White); return; }
        var bounds=new Rect2(main[0],Vector2.Zero);
        foreach(var p in human) bounds=bounds.Expand(p);
        foreach(var p in ai) bounds=bounds.Expand(p);
        float scale=Math.Min(338/Math.Max(1,bounds.Size.X),190/Math.Max(1,bounds.Size.Y));
        Vector2 origin=map.GetCenter()-bounds.GetCenter()*scale;
        DrawSetTransform(origin,0,Vector2.One*scale);
        if(ai.Length>1) DrawPolyline(ai,cyan,4/scale,true);
        if(human.Length>1) DrawPolyline(human,orange,2/scale,true);
        DrawSetTransform(Vector2.Zero);
        if(reviewTab==ReviewTab.Corners)
        {
            Register(map,()=>
            {
                if(reviews.Length>0) SelectTurn(Enumerable.Range(0,reviews.Length)
                    .MinBy(i=>(origin+reviews[i].Position*scale).DistanceSquaredTo(pointer)));
            });
            DrawTurnReview(zoom,origin,scale);
            Label(usingPad?"Use ‹ › to select a turn":"Click a turn or use the arrow keys",x,y+422,14,Text,medium);
            string source=humanSource==aiSource?"Same run":runHistory[humanSource].Build==runHistory[aiSource].Build?
                "Different runs":"Different builds";
            Label($"{source}   ·   10 Hz estimates   ·   Includes untimed traces",r,y+422,13,Dim,medium,1);
            return;
        }
        Vector2 focus=reviews.Length>0?reviews[turnIndex].Position:main[main.Length/2];
        if(map.HasPoint(pointer))
        {
            Vector2 target=(pointer-origin)/scale;
            float best=float.MaxValue;
            void Snap(Vector2[] path)
            {
                foreach(var p in path)
                    if(p.DistanceSquaredTo(target)<best) { best=p.DistanceSquaredTo(target); focus=p; }
            }
            Snap(human); Snap(ai);
        }
        DrawArc(origin+focus*scale,8,0,Mathf.Tau,28,White,1.5f,true);
        // Same orientation as the overview. Four pixels per metre makes
        // sub-car-width differences visible without distorting either path.
        var inside=zoom.Grow(-10);
        void Detail(Vector2[] path,Color color,float width)
        {
            Vector2 last=default;
            float travel=0;
            for(int i=0;i<path.Length;i++)
            {
                Vector2 pos=zoom.GetCenter()+4*(path[i]-focus);
                if(i>0 && inside.HasPoint(last) && inside.HasPoint(pos))
                {
                    DrawLine(last,pos,color,width,true);
                    var delta=pos-last;
                    travel+=delta.Length();
                    if(travel>=75 && delta.LengthSquared()>.01f)
                    {
                        travel=0;
                        var dir=delta.Normalized();
                        var side=dir.Orthogonal()*5;
                        DrawLine(pos-dir*7+side,pos,color,2.4f,true);
                        DrawLine(pos-dir*7-side,pos,color,2.4f,true);
                    }
                }
                last=pos;
            }
        }
        Detail(ai,cyan,4); Detail(human,orange,2);
        Label(usingPad?"Use Corners to select a turn":"Move over the map to inspect a corner",x,y+422,14,Text,medium);
        Label("Recorded paths   ·   10 Hz",x+389,y+422,14,Dim,medium);
        Label("10 m",r-49,y+422,13,Dim,medium,1);
        Line(r-40,y+422,r,y+422,Text,2);
    }

    static void VerifyHistoryLines(Action<bool,string> check)
    {
        TracePoint Point(int tick,int lap,bool ai,float x)=>new TracePoint{Tick=tick,Lap=lap,AI=ai,X=x,Y=7};
        RunDetails run=new(new("probe","layout","Track","GT","Push","",""),
            [Point(12,0,true,1),Point(24,0,true,5),Point(36,0,false,9),Point(48,0,false,13),
             Point(96,0,false,17),Point(108,0,false,21),Point(120,4,true,1),Point(132,4,true,9)],
            [new(0,"Assisted",0,false,0,0,0),new(4,"AI",.2009f,true,0,0,0)],[]);
        var (human,ai)=HistoryPass.Read(run);
        check(human.Length==2 && human.All(p=>p.Lap==0 && !p.Timed && p.Path.Length==2 && p.Status.Contains("Assisted")),
            "assisted human samples split at missing ticks");
        check(ai.Length==2 && ai[HistoryPass.Initial(ai)] is {Lap:4,Timed:true} && ai[0].Path[^1].X==5,
            "same-run post-service AI trace and handoff boundary");
        check(ai[1].Status=="0.200 s" && ai[1].Seconds==.2009f,
            "replay caption uses full elapsed milliseconds without quantizing the stored lap");
        check(HistoryPass.Initial([..ai,ai[1] with {Seconds=.18f}])==2,"fastest timed pass selected");
        check(HistoryPass.Read(run with {Samples=[]}).ai.Length==0,"no traces carried between runs");
    }
}

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    TelemetryStore? telemetry;
    string runId="", lineKey="";
    int runTick, runLap, owners;
    bool recordTelemetry=true;
    readonly List<TracePoint> traceBatch=new(50);
    RunInfo[] runHistory=[];
    RunDetails? detail;
    int runIndex, lapIndex, briefIndex, plotMode;
    Dictionary<int,TracePoint[]> lapTraces=new();
    HistoryChart? historyChart;
    bool loadingHistory;
    int historyToken;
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
        runTick=runLap=owners=0;
        learnedLines.Clear();
        traceBatch.Clear();
        lineKey=Path.GetFileNameWithoutExtension(timingFile);
        pendingLines=recordTelemetry && !tvTest ? telemetry?.Lines(lineKey):null;
        StartLineTrials();
        if(!recordTelemetry || telemetry==null || !telemetry.Available || tvTest || captureLeft>0) return;
        runId=Guid.NewGuid().ToString("N");
        BeginCoaching();
        telemetry.Start(new(runId,lineKey,track.Name,CarNames[ClassId],practice!=null?$"Corner {practice.Knot+1}":PlanNames[(int)program]+" · "+TyreSetupLabel,
            DateTimeOffset.UtcNow.ToString("O"),BuildInfo.Id));
        playtest?.Write("telemetry","Recording at 10 Hz · "+carClass);
    }
    void FlushTelemetry()
    {
        if(runId.Length!=0 && traceBatch.Count>0) telemetry?.Sample(runId,traceBatch.ToArray());
        traceBatch.Clear();
    }
    void EndTelemetry()
    {
        FlushTelemetry();
        if(runId.Length!=0) playtest?.Write("telemetry",$"Run ended · {runTick/120} s · {runLap} crossings");
        runId="";
        pendingLines=null;
        StopLineTrials();
    }
    void Brief(string message)
    {
        if(runId.Length>0) telemetry?.Brief(runId,message);
        playtest?.Write("briefing",message);
    }

    void ResetTelemetryLap()
    {
        coach?.Break();
        coach?.FinishLap(false);
        taughtThisLap=0;
        if(runId.Length>0) telemetry?.Lap(runId,new(runLap,Ownership,0,false,0,0,0));
        runLap++; owners=0;
        ResetStrategy();
    }

    void TickTelemetry()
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
                    if(pack?.Evidence==null || pack.Evidence.Length>4 || pack.Evidence.Any(x=>x.Knot!=pair.Key)) continue;
                    if(practice!=null)
                    {
                        if(practice.Knot==pair.Key) practice.LoadEvidence(pack.Evidence);
                    }
                    else if(pack.Winner==CornerPractice.Winner(pair.Key,pack.Evidence) && pack.Winner!=LineChoice.Reference && Enum.IsDefined(pack.Winner) &&
                        pack.Evidence.Any(e=>e.Choice==pack.Winner && e.Runs>=2) && race.UseLine(pair.Key,pack.Winner))
                    {
                        learnedLines[pair.Key]=pack.Winner;
                        Brief($"Turn {pair.Key+1} · recalled {LineNames[(int)pack.Winner]}");
                    }
                }
                catch(JsonException) { playtest?.Write("warning","Invalid corner history ignored"); }
            }
        }
        TickLineLearning();
        runTick++;
        owners|=race.AutoDrive?1:2;
        if(runTick%12!=0) return;
        if(practice==null) SampleCoaching();
        if(runId.Length==0) return;
        traceBatch.Add(new(runTick,runLap,race.Progress,race.Position.X,race.Position.Y,
            race.Speed,race.Throttle,race.Brake,race.Steering,race.FrontTyreTemp,race.RearTyreTemp,
            race.Fuel,race.Wear,race.TyreGripFactor,race.Slip,race.LateralG,race.LongitudinalG,race.AutoDrive));
        if(traceBatch.Count==50) FlushTelemetry();
    }

    string Ownership=>owners switch { 1=>"AI", 2=>"Manual", 3=>"Assisted", _=>"Unclassified" };
    void FinishTraceLap()
    {
        bool valid=race.LastCrossingTimed;
        if(runId.Length!=0)
        {
            FlushTelemetry();
            telemetry?.Lap(runId,new(runLap,Ownership,valid?race.LastLap:0,valid,
                race.LatestSectors[0],race.LatestSectors[1],race.LatestSectors[2]));
        }
        float aiBest=times.ByOwner?[1][0]??0;
        bool beatAI=valid && owners==2 && aiBest>0 && race.LastLap<aiBest;
        coach?.FinishLap(beatAI);
        if(valid)
        {
            if (beatAI && coach!=null && (times.ByOwner![2][0]==0 || race.LastLap<times.ByOwner[2][0]))
            {
                string report=$"Manual best · {aiBest-race.LastLap:F3} s faster than AI · {taughtThisLap} new lines";
                Brief(report); Notify(report);
            }
            RecordOwnership();
        }
        taughtThisLap=0;
        owners=0; runLap++;
    }

    async void OpenHistory()
    {
        if(loadingHistory) return;
        int token=++historyToken;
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
        runHistory=await telemetry.Runs();
        if(token!=historyToken || !IsInsideTree()) return;
        loadingHistory=false;
        SelectRun(0);
    }
    async void SelectRun(int index)
    {
        if(runHistory.Length==0 || telemetry==null) { QueueRedraw(); return; }
        int token=++historyToken;
        runIndex=Math.Clamp(index,0,runHistory.Length-1);
        loadingHistory=true; detail=null; historyChart=null;
        var loaded=await telemetry.Load(runHistory[runIndex]);
        if(token!=historyToken || !IsInsideTree()) return;
        int first=loaded.Laps.Length==0 ? loaded.Samples.LastOrDefault().Lap : loaded.Laps[^1].Number;
        int mode=plotMode;
        // Only immutable trace data crosses threads. All canvas work stays with Godot.
        var prepared=await Task.Run(()=>
        {
            var groups=HistoryChart.Group(loaded.Samples);
            return (groups,chart:new HistoryChart(loaded,groups,first,mode));
        });
        if(token!=historyToken || !IsInsideTree()) return;
        detail=loaded;
        lapTraces=prepared.groups;
        historyChart=prepared.chart;
        lapIndex=first;
        briefIndex=Math.Max(0,loaded.Briefings.Length-1);
        loadingHistory=false;
        QueueRedraw();
    }

    void HistoryPanel()
    {
        var b=new Rect2((Size-new Vector2(882,548))/2,new(882,548));
        Register(b); FloatBox(b,16); Box(b,Panel,16);
        float x=b.Position.X+24,y=b.Position.Y,r=b.End.X-24;
        Label("Run history",x,y+34,24,Text,bold);
        Button(new(r-256,y+15,205,36),recordTelemetry?"Recording on":"Recording off",ToggleRecording,primary:recordTelemetry);
        IconButton(new(r-37,y+15,36,36),"close",CancelDialog,"Close  ·  Esc");
        Label("LOCAL TELEMETRY    /    LAST 60 RUNS",x,y+66,12,High,bold);
        Label("Changes apply to your next run",r,y+66,12,Dim,medium,1);
        if(loadingHistory || detail==null)
        {
            Center(loadingHistory?"Loading telemetry…":telemetry?.Available==false?"Local telemetry is unavailable. Check F9.":"Complete a run with recording on to see your telemetry.",b,18,Dim);
            return;
        }
        var info=detail.Info;
        string stamp=DateTimeOffset.TryParse(info.Started,out var when)?when.ToLocalTime().ToString("dd MMM  HH:mm"):"";
        Button(new(x,y+88,98,36),"Newer",runIndex==0?null:()=>SelectRun(runIndex-1));
        Button(new(r-98,y+88,98,36),"Older",runIndex+1==runHistory.Length?null:()=>SelectRun(runIndex+1));
        Label($"{runIndex+1}/{runHistory.Length}   ·   {stamp}   /   {info.Track}   /   {info.Car}   /   {info.Plan}",x+416,y+106,16,Text,bold,.5f,612);
        if(historyChart==null || !historyChart.Matches(detail,lapIndex,plotMode))
            historyChart=new HistoryChart(detail,lapTraces,lapIndex,plotMode);
        var chart=historyChart;
        var lap=chart.Lap;
        int last=detail.Samples.Length==0 ? 0:detail.Samples[^1].Lap;
        Button(new(x,y+138,37,32),"−",lapIndex>0?()=>lapIndex--:null);
        Button(new(x+129,y+138,37,32),"+",lapIndex<last?()=>lapIndex++:null);
        Label($"Lap {lapIndex}",x+83,y+155,15,Text,bold,.5f);
        Label(lap.Driver==null?"Incomplete":$"{lap.Driver}   /   "+(lap.Valid?TimeLabel(lap.Seconds):"Untimed"),x+184,y+155,15,Text,bold);
        Choice(new(x+459,y+138,375,32),["Speed","Pedals","Tyres","G load"],plotMode,i=>plotMode=i);
        var samples=chart.Samples;
        var reference=chart.Reference;
        var graph=new Rect2(x,y+187,542,180);
        var map=new Rect2(x+555,y+187,279,180);
        Box(graph,Ink,10); Box(map,Ink,10);
        if(samples.Length>=2)
        {
            for(int i=1;i<4;i++) Line(x+12,y+201+37.5f*i,x+530,y+201+37.5f*i,Divider);
            DrawSetTransform(map.GetCenter());
            if(reference.Valid) DrawPolyline(chart.GreyMap,Dim,2,true);
            DrawPolyline(chart.Map,GoColor,2,true);
            DrawSetTransform(new Vector2(x+12,y+351));
            if(reference.Valid) DrawPolyline(chart.Grey,Dim,1.8f,true);
            DrawPolyline(chart.Primary,GoColor,1.8f,true);
            if(plotMode>0) DrawPolyline(chart.Secondary,SlowColor,1.8f,true);
            DrawSetTransform(Vector2.Zero);
            string legend=chart.Legend;
            if(graph.HasPoint(pointer))
            {
                float t=Math.Clamp((pointer.X-x-12)/HistoryChart.Columns,0,1);
                var p=samples[(int)Math.Round((samples.Length-1)*t)];
                float mx=x+12+t*HistoryChart.Columns;
                Line(mx,y+195,mx,y+359,Text);
                var spot=map.GetCenter()+chart.Project(p);
                Dot(spot,7,Ink); Dot(spot,5,High);
                legend=$"{(p.Tick-samples[0].Tick)/120f:0.0} s    ·    {p.Speed*3.6f:F0} km/h    ·    "+(plotMode switch {
                    1=>$"Gas {p.Gas:P0}    Brake {p.Brake:P0}",
                    2=>$"Front {p.FrontC:F0}°   Rear {p.RearC:F0}°",
                    3=>$"Lat {p.LateralG:F2}   Long {p.LongitudinalG:F2} G",
                    _=>$"Grip {p.Grip:P0}    Wear {p.Wear:P0}"
                });
            }
            Label(legend,x,y+389,14,Text,bold);
            Label(reference.Valid?$"Grey   /   Lap {reference.Number}   ·   {TimeLabel(reference.Seconds)}":"Green   /   Selected lap",r,y+389,14,Dim,medium,1);
        }
        else Center("No samples for this lap",graph,15,Dim);
        Label($"S1   {TimeLabel(lap.S1)}      S2   {TimeLabel(lap.S2)}      S3   {TimeLabel(lap.S3)}",x,y+422,14,Text,medium);
        Label("10 Hz   /   "+info.Build,r,y+422,13,Dim,medium,1);
        Line(x,y+444,r,y+444,Divider);
        int count=detail.Briefings.Length;
        Label(count>0?$"ENGINEER NOTES     {briefIndex+1} / {count}":"ENGINEER NOTES",x,y+470,12,High,bold);
        Label(count>0?detail.Briefings[briefIndex]:"No notes for this run",x,y+503,15,Text,medium,0,716);
        Button(new(r-97,y+478,44,36),"‹",briefIndex>0?()=>briefIndex--:null);
        Button(new(r-45,y+478,44,36),"›",briefIndex+1<count?()=>briefIndex++:null);
    }
}

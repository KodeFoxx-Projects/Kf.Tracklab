using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    sealed class PushExperiment(HotLap driver,HardPush.Setup setup)
    {
        internal readonly HotLap Driver=driver;
        internal readonly HardPush.Setup Setup=setup;
        internal readonly PaceOrder Prior=driver.Order;
        internal int? SourceLap;
        internal string Title=>SourceLap is int lap?lap<0?"Saved lines":$"Chase L{lap}":"Hard Push";
        internal CancellationTokenSource? Stop=new();
        internal Task<HardPush.Result>? Work;
        internal HardPush.Progress? Progress;
        internal HardPush.Result? Result;
        internal int Reported=-1,Lap=-1,Misses;
        internal bool Applied,Restore;
        internal void Cancel()
        {
            Stop?.Cancel();
            Stop?.Dispose();
            Stop=null;
            Work=null;
        }
    }

    PushExperiment? pushTest;
    // Keep only clean, continuous human observations from this stint. The
    // recorded pass includes 21 distance samples, independent of HUD sampling.
    readonly SortedDictionary<int,SortedDictionary<int,CornerPass>> chaseLines=new();
    void RememberChase(int knot,CornerPass pass)
    {
        if(practice!=null || changingWeather || !recordTelemetry || pass.SourceLap is not int lap) return;
        if(!chaseLines.TryGetValue(lap,out var samples)) chaseLines.Add(lap,samples=new());
        samples[knot]=pass;
        if(chaseLines.Count>32) chaseLines.Remove(chaseLines.Keys.First());
    }

    string ChaseHint()=>sessionTimes.You.TraceLap is int lap && lap>=0?
        $"Test your orange L{lap} line on private laps · Pick another lap in All laps":
        "Test saved human lines from this circuit, car, weather and tyre compound";

    void PauseHardPush()
    {
        if(!ToggleHardPush()) Notify(PushBlock);
    }

    void PauseChase()=>ChaseLap(sessionTimes.You.TraceLap);
    void ChaseLap(int lap)
    {
        if(HardPushActive)
        {
            if(pushTest?.SourceLap!=null) ToggleHardPush();
            else Notify("Stop Hard Push before starting a chase");
            return;
        }
        if(!CanHardPush) { Notify(PushBlock); return; }
        if(!recordTelemetry || coach==null) { Notify("Enable telemetry and drive a clean corner first"); return; }
        var samples=new SortedDictionary<int,CornerPass>();
        if(lap<0)
        {
            for(int k=0;k<layout.Radii.Length;k++)
                if(coach.Lesson(k) is {} lesson && (lesson.ManualBest??lesson.Human) is {} pass && lesson.ExitChecked)
                    samples[k]=pass;
        }
        else if(chaseLines.TryGetValue(lap,out var saved)) samples=new(saved);
        if(lapScreen && RangeActive)
        {
            var selectedTurns=new SortedDictionary<int,CornerPass>();
            foreach(var turn in LapMap.Turns)
                if(turn.Apex>=rangeFrom && turn.Apex<=rangeTo && samples.TryGetValue(turn.Knot,out var pass))
                    selectedTurns[turn.Knot]=pass;
            samples=selectedTurns;
            if(samples.Count==0)
            {
                Notify("Select a clean human turn on the current tyres");
                return;
            }
        }
        if(samples.Count==0)
        {
            Notify("No clean human turns on these tyres · Choose another lap");
            return;
        }
        if(lapScreen) CloseLapReview();
        StartPushTest(samples,lap);
    }
    string pushReport="";
    bool HardPushActive=>pushTest!=null;
    bool CanHardPush=>pushTest==null && OrderAvailable && remainingLaps==0 && resumePace==null &&
        !changingWeather && !tvTest && !recordRace && captureLeft<=0 && race.LapValid &&
        race.Flag is TrackFlag.None or TrackFlag.Green && pendingLines==null && pendingLessons==null &&
        lessonTrials==null && !requestedTest && coach?.HasStaged!=true;
    string HardPushStatus=>pushReport.Length>0?pushReport:
        CanHardPush?"Compare AI lines and pace on private laps":PushBlock;
    string PushBlock=>
        changingWeather?"Fixed conditions needed":!race.AutoDrive?"Return control to the AI":
        !OrderAvailable?"Finish recovery or pit service first":
        lessonTrials!=null || requestedTest?"Wait for the corner test":
        remainingLaps>0 || resumePace!=null?"Finish the current stint order":
        !race.LapValid?"Wait for a clean lap":coach?.HasStaged==true?"Wait for the next crossing":
        pendingLessons!=null || pendingLines!=null?"Loading your lines…":"Wait for a clear track";

    bool ToggleHardPush()
    {
        if(pushTest!=null)
        {
            EndHardPush("Cancelled");
            return true;
        }
        if(!CanHardPush) return false;
        StartPushTest(null,null);
        return true;
    }
    void StartPushTest(SortedDictionary<int,CornerPass>? source,int? lap)
    {
        // The explicit search supersedes the automatic dry preset scan.
        // It must not be fitted against a moving preset baseline.
        trialStop?.Cancel();
        trialStop?.Dispose();
        trialStop=null;
        trials=null;
        var test=pushTest=new PushExperiment(race,race.SnapshotForHardPush()){SourceLap=lap};
        var token=test.Stop!.Token;
        var circuit=track.Copy();
        var course=layout;
        var line=guide!;
        test.Work=Task.Run(()=>HardPush.Search(circuit,course,line,test.Setup,token,
            p=>Volatile.Write(ref test.Progress,p),source),token);
        pushReport=test.Title+" · Testing the current line";
        Brief($"{test.Title} · Matched private laps · {carClass} / {race.Compound} / {SkyLabel} / {race.Fuel:P1} fuel");
        if(source!=null) Brief($"{test.Title} · Testing {source.Count} human turns");
        QueueRedraw();
    }

    void EndHardPush(string reason)
    {
        if(pushTest is not {} test) return;
        test.Cancel();
        test.Restore=test.Applied && test.Driver==race &&
            !race.RestoreHardPush(test.Setup,test.Result!,test.Prior);
        if(!test.Restore) pushTest=null;
        pushReport=test.Restore?"Previous line queued for the next crossing":reason;
        if(reason.Length>0) Brief(test.Title+" · "+reason);
        QueueRedraw();
    }

    void TickHardPush()
    {
        if(pushTest is not {} test) return;
        if(test.Driver!=race) { EndHardPush(""); return; }
        if(test.Restore)
        {
            if(race.HardPushBoundary) EndHardPush("Previous line restored");
            return;
        }
        if(!OrderAvailable || changingWeather || remainingLaps>0 || resumePace!=null ||
            race.Compound!=test.Setup.Lines.Compound || race.CompletedStops!=test.Setup.Stops ||
            race.Order!=(test.Applied?PaceOrder.Push:test.Prior) ||
            !race.LapValid || race.Flag is not (TrackFlag.None or TrackFlag.Green))
        {
            EndHardPush(test.Applied?"Run changed · Reverting":"Run changed · Test cancelled");
            return;
        }
        if(test.Work is {} work)
        {
            if(!work.IsCompleted)
            {
                if(Volatile.Read(ref test.Progress) is {} p && p.Tested!=test.Reported)
                {
                    test.Reported=p.Tested;
                    pushReport=$"{test.Title} · {p.Tested} tested · Best {LapClock.Seconds(p.Best)} s";
                    QueueRedraw();
                }
                return;
            }
            if(!work.IsCompletedSuccessfully)
            {
                if(work.IsFaulted) playtest?.Write("warning","Hard Push · "+work.Exception?.GetBaseException().Message);
                EndHardPush("Test stopped · Current line kept");
                return;
            }
            test.Result=work.Result;
            test.Cancel();
            var report=test.Result;
            if(!report.Baseline.Clean) { EndHardPush("No clean pair · Current line kept"); return; }
            Brief($"{test.Title} · Private AI {LapClock.Seconds(report.Baseline.Best)} → {LapClock.Seconds(report.Winner.Best)} s · {report.Tested} tests, {report.Linked} linked, {report.Invalid} invalid");
            if(report.PaceTests>0) Brief($"Hard Push · {report.PaceTests} pace tests · {report.PaceLabel} · {report.PaceGain:F3} s gained");
            if(!report.Improved) { EndHardPush($"{test.Title} · {report.Tested} tested · Current line wins"); return; }
            if(report.Chase!=null)
                Brief(test.Title+" · Selected "+string.Join(", ",report.Chase.Keys.Select(layout.TurnNumber).Order().Select(n=>"T"+n)));
            foreach(var move in report.Changes)
                Brief($"Hard Push · T{layout.TurnNumber(move.Knot)} · {LineNames[(int)move.Choice]}");
            pushReport=$"{test.Title} · Private −{LapClock.Gain(report.Baseline.Best,report.Winner.Best)} s · Next crossing";
            QueueRedraw();
        }
        var result=test.Result!;
        if(!race.HardPushBoundary) return;
        if(!test.Applied)
        {
            if(!race.FitHardPush(test.Setup,result)) { EndHardPush("Setup changed · Current line kept"); return; }
            test.Applied=true;
            test.Lap=race.Lap;
            int fitted=result.Chase?.Count??result.Changes.Length;
            string action=result.Chase!=null?$"{test.Title} · {fitted} turns":
                result.PaceTests>0?result.PaceLabel:$"{fitted} turns fitted";
            pushReport=$"{action} · Private −{LapClock.Gain(result.Baseline.Best,result.Winner.Best)} s";
            Brief(test.Title+" · "+pushReport);
            QueueRedraw();
            return;
        }
        if(test.Lap==race.Lap) return;
        test.Lap=race.Lap;
        if(!race.LastCrossingFlying) return;
        if(!race.LastCrossingTimed) { EndHardPush("Invalid lap · Previous line restored"); return; }
        test.Misses=race.LastLap>result.Baseline.Best+.06f?test.Misses+1:0;
        if(test.Misses>=2) { EndHardPush("Two slower laps · Previous line restored"); return; }
        pushReport=$"Live AI {LapClock.Seconds(race.LastLap)} s · Private {LapClock.Seconds(result.Winner.Best)} s";
        Brief(test.Title+" · "+pushReport);
    }

    async Task VerifyHardPush(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Hard Push · "+detail);
        }
        Check(isolated,"test profile required");
        Switch(examples.Single(c=>c.Name=="Meadow Club").Copy());
        carClass=CarClass.Formula;
        program=RunPlan.Push;
        conditions=0;
        selectedTyres=TyreCompound.Soft;
        autopilot=true;
        StartSession();
        for(int i=0;i<600 && !CanHardPush;i++) await frame();
        TogglePitPanel();
        Check(racePaused && pitPanel && CanHardPush,"Pit Wall action available");
        var before=(race.Fuel,race.Wear,race.Compound,race.Lap,race.BestLap,race.Position);
        var example=new CornerPass(15,35,35,new float[CornerPass.Steps+1],
            Enumerable.Repeat(35f,CornerPass.Steps+1).ToArray());
        RememberChase(1,example with {SourceLap=5});
        ChaseLap(5);
        Check(pushTest is { SourceLap:5 } && !CanHardPush,"chase selects the requested manual lap");
        ChaseLap(5);
        Check(!HardPushActive && CanHardPush,"stop chase releases the private driver");
        Check(coach!.Restore(1,new(Human:example,ExitChecked:true)) && CanTestMyCorners,"saved turn eligible");
        Check(ToggleHardPush() && !CanTestMyCorners && !TestMyCorners() && ToggleHardPush() &&
            !HardPushActive && CanTestMyCorners,"explicit cancellation releases corner tests");
        Check(ToggleHardPush(),"start handover test");
        SwitchDriver();
        PollPausedLessons();
        Check(!HardPushActive && !CanHardPush && !race.AutoDrive,"handover cancels private work");
        Check(TestMyCorners() && !CanHardPush,"start private corner test");
        SwitchDriver();
        Check(!CanHardPush && !ToggleHardPush(),"corner test owns the private driver");
        for(int i=0;i<600 && lessonTrials!=null;i++) await frame();
        Check(coach.PendingCount==0 && coach.Lesson(1) is {Simulated:true,Active:false},
            "paused corner test resolved before Hard Push");
        Check(ToggleHardPush(),"start matched test");
        for(int i=0;i<1800 && pushTest?.Work!=null;i++) await frame();
        Check(pushTest is {Result.Improved:true,Work:null},"verified line available");
        Check(before==(race.Fuel,race.Wear,race.Compound,race.Lap,race.BestLap,race.Position),
            "private work changed the live car or timing");
        await capture("Hard-Push");
        PauseRace(false);
        for(int i=0;i<1500 && race.BestLap==0;i++) TickSession(.1);
        Check(race.BestLap>0 && pushTest is {Applied:true} && race.Order==PaceOrder.Push,
            "verified line fitted for a real AI hotlap");
        TogglePitPanel();
        await capture("Hard-Push-live");
        Check(ToggleHardPush(),"cancel live experiment");
        PauseRace(false);
        for(int i=0;i<1000 && HardPushActive;i++) TickSession(.1);
        Check(!HardPushActive && race.Order==PaceOrder.Plan,"prior order restored at crossing");
        EndSession();
        Godot.GD.Print("Hard Push hotlap, cancellation, handover and rollback passed");
    }
}

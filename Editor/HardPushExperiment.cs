using System;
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
    string pushReport="";
    bool HardPushActive=>pushTest!=null;
    bool CanHardPush=>pushTest==null && OrderAvailable && remainingLaps==0 && resumePace==null &&
        !changingWeather && !tvTest && !recordRace && captureLeft<=0 && race.LapValid &&
        race.Flag is TrackFlag.None or TrackFlag.Green && pendingLines==null && pendingLessons==null &&
        lessonTrials==null && !requestedTest && coach?.HasStaged!=true;
    string HardPushStatus=>pushReport.Length>0?pushReport:
        changingWeather?"Fixed conditions needed":!race.AutoDrive?"Return control to the AI":
        lessonTrials!=null || requestedTest?"Wait for the corner test":
        remainingLaps>0 || resumePace!=null?"Finish the current stint order":
        !race.LapValid?"Wait for a clean lap":"Compare AI lines on private push laps";

    bool ToggleHardPush()
    {
        if(pushTest!=null)
        {
            EndHardPush("Cancelled");
            return true;
        }
        if(!CanHardPush) return false;
        // The explicit search supersedes the automatic dry preset scan.
        // It must not be fitted against a moving preset baseline.
        trialStop?.Cancel();
        trialStop?.Dispose();
        trialStop=null;
        trials=null;
        var test=pushTest=new PushExperiment(race,race.SnapshotForHardPush());
        var token=test.Stop!.Token;
        var circuit=track.Copy();
        var course=layout;
        var line=guide!;
        test.Work=Task.Run(()=>HardPush.Search(circuit,course,line,test.Setup,token,
            p=>Volatile.Write(ref test.Progress,p)),token);
        pushReport="Private AI · Testing the current line";
        Brief($"Hard Push · Matched private laps · {carClass} / {race.Compound} / {SkyLabel} / {race.Fuel:P1} fuel");
        QueueRedraw();
        return true;
    }

    void EndHardPush(string reason)
    {
        if(pushTest is not {} test) return;
        test.Cancel();
        test.Restore=test.Applied && test.Driver==race &&
            !race.RestoreHardPush(test.Setup,test.Result!,test.Prior);
        if(!test.Restore) pushTest=null;
        pushReport=test.Restore?"Previous line queued for the next crossing":reason;
        if(reason.Length>0) Brief("Hard Push · "+reason);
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
                    pushReport=$"Private AI · {p.Tested} tested · Best {p.Best:F3} s";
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
            Brief($"Hard Push · Private AI {report.Baseline.Best:F3} → {report.Winner.Best:F3} s · {report.Tested} tests, {report.Linked} linked, {report.Invalid} invalid");
            if(!report.Improved) { EndHardPush($"{report.Tested} tested · Current line wins"); return; }
            foreach(var move in report.Changes)
                Brief($"Hard Push · T{move.Knot+1} · {LineNames[(int)move.Choice]}");
            pushReport=$"Private AI −{report.Gain:F3} s · At next crossing";
            QueueRedraw();
        }
        var result=test.Result!;
        if(!race.HardPushBoundary) return;
        if(!test.Applied)
        {
            if(!race.FitHardPush(test.Setup,result)) { EndHardPush("Setup changed · Current line kept"); return; }
            test.Applied=true;
            test.Lap=race.Lap;
            pushReport=$"{result.Changes.Length} turns fitted · Private AI −{result.Gain:F3} s";
            Brief("Hard Push · "+pushReport);
            QueueRedraw();
            return;
        }
        if(test.Lap==race.Lap) return;
        test.Lap=race.Lap;
        if(!race.LastCrossingFlying) return;
        if(!race.LastCrossingTimed) { EndHardPush("Invalid lap · Previous line restored"); return; }
        test.Misses=race.LastLap>result.Baseline.Best+.06f?test.Misses+1:0;
        if(test.Misses>=2) { EndHardPush("Two slower laps · Previous line restored"); return; }
        pushReport=$"Live AI {race.LastLap:F3} s · Private {result.Winner.Best:F3} s";
        Brief("Hard Push · "+pushReport);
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

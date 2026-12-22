using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Run after the isolated Meadow Club session has closed its recorder.
    // Release a real result at a known physics tick, independent of CPU speed.
    void VerifyAutomaticLines()
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Automatic line · "+detail);
        }
        Check(isolated && runId.Length==0 && trials==null && learnedLines.Count==0,"isolated start");
        var saved=race;
        var line=new RaceLine(track,layout);
        HotLap Driver()=>new(track,layout,line,CarClass.Formula,RunPlan.Push);
        var result=LineTrials.Evaluate(track,layout,line,CarClass.Formula);
        Check(result.Choices.Count>0 && result.Trial<result.Baseline,"dry winner");
        int knot=result.Choices.Keys.First();
        void Release()
        {
            testingPlan=new(race,race.SnapshotForHardPush(),"");
            trials=Task.FromResult(result);
        }
        try
        {
            var control=Driver();
            race=Driver();
            void Step()
            {
                int lap=race.Lap;
                control.Step(StepTime,0,0,0);
                race.Step(StepTime,0,0,0);
                TickLineLearning(race.Lap>lap);
            }
            for(int i=0;i<120*180 && !(race.FlyingLap && race.LapTime>1);i++) Step();
            Check(race.FlyingLap,"first attack");
            var path=race.DrivingLine;
            Release();
            Step();
            Check(trials!=null && race.DrivingLine==path,"late result lost or fitted mid-lap");
            int before=race.Lap;
            for(int i=0;i<120*90 && race.Lap==before;i++) Step();
            Check(race.Lap==before+1 && race.LastCrossingTimed && race.LastLap==control.LastLap &&
                trials==null && !path.SequenceEqual(race.DrivingLine),"timing stripe");
            float separation=0;
            for(int i=0;i<120*90 && (race.Lap==before+1 || control.Lap==before+1);i++)
            {
                Step();
                separation=Math.Max(separation,System.Numerics.Vector2.Distance(race.Position,control.Position));
            }
            Check(race.Lap==before+2 && control.Lap==race.Lap && race.LastCrossingTimed &&
                control.LastCrossingTimed && separation>.1f,"changed next AI lap");
            Godot.GD.Print($"Automatic line · next AI lap {control.LastLap:F3} → {race.LastLap:F3} s");

            void Reject(string reason)
            {
                var previous=race.PlannedTrajectory();
                Release();
                TickLineLearning(false);
                Check(trials==null && race.PlannedTrajectory().Line==previous.Line,reason);
            }
            race=control;
            race.AutoDrive=false;
            Reject("takeover");
            race.AutoDrive=true;
            Release();
            TickLineLearning(false);
            Check(trials!=null,"deferred before reset");
            ResetTelemetryLap();
            race.ResetCar();
            TickLineLearning(false);
            Check(trials==null && race.SnapshotForTrials().Choices.Count==0,"reset");

            race=Driver();
            pendingLines=Task.FromResult(new System.Collections.Generic.Dictionary<int,string>());
            Release();
            TickLineLearning(false);
            Check(trials!=null && race.SnapshotForTrials().Choices.Count==0,"wait for saved lines");
            pendingLines=null;
            learnedLines[knot]=LineChoice.WideEntry;
            Reject("saved practice winner");
            learnedLines.Clear();
            var pass=new CornerPass(5,35,35,new float[CornerPass.Steps+1],
                Enumerable.Repeat(35f,CornerPass.Steps+1).ToArray());
            race.UseDemonstration(knot,new(pass,pass with {Seconds=4},Active:true));
            Check(race.DemonstrationCount==1,"player lesson");
            Reject("player priority");
            race=Driver();
            race.SetRain(.2f);
            Reject("weather");
            race=Driver();
            Release();
            StopLineTrials();
            TickLineLearning(false);
            Check(trials==null && race.SnapshotForTrials().Choices.Count==0,"session cancellation");
            race.AutoDrive=false;
            Release();
            TickLineLearning(false);
            Check(trials==null && race.SnapshotForTrials().Choices.Count==result.Choices.Count,"initial manual guide");
        }
        finally
        {
            StopLineTrials();
            learnedLines.Clear();
            pendingLines=null;
            race=saved;
        }
    }

    async Task VerifyStoredAutomaticLines()
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Automatic line storage · "+detail);
        }
        Check(isolated && recordTelemetry && telemetry is {Available:true} && runId=="","isolated recorder");
        Switch(examples.Single(c=>c.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        program=RunPlan.Push;
        if(guide==null) BuildLine();
        async Task<AppliedPlan> Prepare(bool recalled)
        {
            race=new(track,layout,guide!,carClass,program);
            Check(race.ConfigureTyres(TyreCompound.Wet,1),"wet starting set");
            ReadRecords();
            BeginTelemetry();
            var proposal=await trials!;
            Check(proposal.Choices.Count>0 && proposal.Recalled==recalled,"private comparison or reload");
            await telemetry!.Runs();
            TickTelemetry(false);
            TickTelemetry(false);
            Check(appliedPlan!=null && race.SnapshotForTrials().Choices.Count==proposal.Choices.Count,"fitted");
            return appliedPlan!;
        }
        void Fly()
        {
            for(int i=0;i<120*300;i++)
            {
                int lap=race.Lap;
                race.Step(StepTime,0,0,0);
                bool crossed=race.Lap!=lap;
                TickAutomaticLines(crossed);
                if(crossed && race.LastCrossingTimed) return;
            }
            throw new InvalidOperationException("Automatic line storage · timed lap");
        }
        var first=await Prepare(false);
        var path=race.PlannedTrajectory().Line;
        Fly();
        Check(first.Saving!=null && await first.Saving,"proposal committed");
        Check(first.Stored && race.LastLap==first.Result.Trial,"AI drove the retained line");
        EndTelemetry();
        await telemetry!.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        telemetry=null;
        InitTelemetry(System.IO.Path.GetDirectoryName(configPath)!);
        var again=await Prepare(true);
        Check(again.Plan.Key==first.Plan.Key && race.PlannedTrajectory().Line.SequenceEqual(path),"reopened trajectory");
        Fly();
        Check(race.LastLap==first.Result.Trial,"same timed lap after reopen");
        // A deliberately unattainable baseline forces two live misses.
        appliedPlan=new(again.Plan,again.Result with {Baseline=1,SecondBaseline=1});
        Fly();
        Check(appliedPlan is {Misses:1},"first miss held");
        Fly();
        Check(appliedPlan==null && race.SnapshotForTrials().Choices.Count==0 &&
            (await telemetry!.Lines(again.Plan.Key))[0]=="{}","second miss rolled back");
        EndTelemetry();
        Godot.GD.Print($"Automatic line · Zolder Wet {first.Result.Baseline:F3} → {first.Result.Trial:F3} s · fitted, reopened, revalidated and rolled back");
    }
}

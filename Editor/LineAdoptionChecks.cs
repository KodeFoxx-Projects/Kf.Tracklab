using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Take split readings in road metres. Use the same exit and downstream
    // gates as the player lesson. Start the stopwatch 90 m before the apex.
    sealed class LineSplit(float apex,float exit,float gate)
    {
        float start,previous,seconds,speed,driveOn,driveTime;
        public float? Pickup;
        public float ExitSpeed,GateSpeed,Elapsed;

        public void Observe(HotLap driver)
        {
            if(!driver.FlyingLap || Elapsed>0) return;
            float at=driver.Progress-apex;
            float Mix(float a,float b,float target)=>float.Lerp(a,b,(target-previous)/(at-previous));
            if(previous< -90 && at>= -90) start=Mix(seconds,driver.LapTime,-90);
            if(previous<exit && at>=exit) ExitSpeed=Mix(speed,driver.Speed,exit);
            if(previous<gate && at>=gate)
            {
                GateSpeed=Mix(speed,driver.Speed,gate);
                Elapsed=Mix(seconds,driver.LapTime,gate)-start;
            }
            if(at>=0 && driver.Throttle>=.5f && driver.Brake<.02f)
            {
                if(driveTime==0) driveOn=Math.Max(0,previous);
                driveTime+=previous<0?StepTime*at/(at-previous):StepTime;
                if(driveTime>=.1f) Pickup??=driveOn;
            }
            else driveTime=0;
            previous=at;seconds=driver.LapTime;speed=driver.Speed;
        }
    }

    // Optional slow test. A real StartSession and TickSession drive both
    // launches. Independent fixed-step drivers check the car and pace data
    // at each batch boundary and supply the 120 Hz gate samples.
    async Task VerifyLineAdoption(Action<bool,string> check,Func<Task> frame)
    {
        check(isolated && recordTelemetry && telemetry is {Available:true},"private adoption profile");
        var custom=new Circuit
        {
            Name="Alder Bend",Closed=true,Width=16,PitSegment=0,
            Points=[new(-510,280,72),new(440,280,54),new(530,60,55),new(230,-65,38),
                new(234,-130,36),new(475,-205,28),new(200,-350,64),new(-275,-355,44),
                new(-70,-95,27),new(-505,-50,60)]
        };
        program=RunPlan.Push;
        muted=true;
        mechanicalTrouble=false;
        var keys=new HashSet<string>();
        int fitted=0,recalled=0,rejected=0,reverted=0;
        foreach(var circuit in new[]{examples.Single(t=>t.Name=="Circuit Zolder").Copy(),custom})
        {
            Switch(circuit);
            check(layout.Conflict==null && layout.Pit.Length>0,"clear drawing and pit lane");
            foreach(var car in Enum.GetValues<CarClass>())
            foreach(int sky in new[]{0,3})
            {
                string key="";
                Dictionary<int,LineChoice>? stored=null;
                foreach(int rate in new[]{1,8})
                {
                    carClass=car;
                    conditions=sky;
                    selectedTyres=sky==0?TyreOptions.Default(car):TyreCompound.Wet;
                    autopilot=true;
                    StartSession();
                    FinishCircuitFlyover(true);
                    if(rate==8) { FastForward(); FastForward(); FastForward(); }
                    var plan=testingPlan!;
                    var test=await trials!;
                    await telemetry!.Runs();
                    if(rate==1) { key=plan.Key; check(keys.Add(key),"unique proposal key"); }
                    var setup=plan.Setup with {Automatic=true};
                    if(rate==8)
                    {
                        check(key==plan.Key,"proposal key after reopen");
                        var rows=await telemetry.Lines(key);
                        if(stored==null) check(!test.Recalled && !rows.ContainsKey(0),"no invented recall");
                        else
                        {
                            var saved=System.Text.Json.JsonSerializer.Deserialize<Dictionary<int,LineChoice>>(rows[0]);
                            bool Same(Dictionary<int,LineChoice>? other)=>other!=null && other.Count==stored.Count &&
                                stored.All(p=>other.TryGetValue(p.Key,out var value) && value==p.Value);
                            check(Same(saved),"saved line survived reopen");
                            if(test.Recalled) check(Same(test.Choices),"recalled exactly the saved choices");
                            else
                            {
                                // Pace memory can change between launches. A rejected proposal
                                // must genuinely fail the two-lap test at the new pace.
                                var beforePair=HardPush.RunPair(track,layout,guide!,setup,default,new());
                                var savedPair=HardPush.RunPair(track,layout,guide!,setup,default,new(stored));
                                check(beforePair.Clean && !savedPair.Improves(beforePair) && !Same(test.Choices),
                                    "rejected plan failed revalidation");
                                GD.Print(FormattableString.Invariant($"Rejected|{track.Name}|{car}|{sky}|{beforePair.First:F4}|{beforePair.Second:F4}|{savedPair.First:F4}|{savedPair.Second:F4}"));
                                rejected++;
                            }
                        }
                    }
                    HotLap Driver()=>HotLap.PrivatePushCar(track,layout,guide!,setup)!;
                    var baseline=Driver();
                    var target=Driver();
                    foreach(var (k,choice) in test.Choices) check(target.UseLine(k,choice),"fit target");
                    bool changed=test.Choices.Count!=0;
                    int knot=-1;
                    LineSplit a=null!,b=null!;
                    foreach(int k in test.Choices.Keys.Concat(Enumerable.Range(0,layout.Radii.Length)).Distinct())
                    {
                        if(!CornerPractice.CanStart(layout,k)) continue;
                        var station=Array.Find(layout.Road,p=>p.Segment==k).Distance;
                        float apex=(station-layout.StartDistance+layout.Length)%layout.Length;
                        var (exit,gate)=new CornerPractice(track,layout,guide!,car,k).DistancesFromApex;
                        if(apex<100 || apex+gate>=layout.Length-1 || gate-exit<79.9f) continue;
                        knot=k;
                        a=new(apex,exit,gate);
                        b=new(apex,exit,gate);
                        break;
                    }
                    check(knot>=0,"usable matched gate");
                    int samples=0;
                    while((race.BestLap==0 || baseline.BestLap==0) && samples<120*450)
                    {
                        int before=runTick;
                        TickSession(.1);
                        check(multiplier==rate && runTick>before,"real multiplier");
                        for(int i=before;i<runTick;i++)
                        {
                            baseline.Step(StepTime,0,0,0);
                            target.Step(StepTime,0,0,0);
                            a.Observe(baseline);
                            b.Observe(target);
                            samples++;
                        }
                        check(race.AutoDrive && race.Position==target.Position && race.Brake==target.Brake &&
                            race.Steering==target.Steering && race.Throttle==target.Throttle &&
                            race.AppliedThrottle==target.AppliedThrottle && race.Gear==target.Gear &&
                            race.Speed==target.Speed && race.LapValid && race.ImpactCount==0 && !race.PitRequested,
                            "actual AI controls and position match the chosen plan");
                    }
                    if(appliedPlan?.Saving is {} write) check(await write,"proposal commit failed");
                    check(a.Elapsed>0 && b.Elapsed>0 && race.LastCrossingTimed && baseline.LastCrossingTimed &&
                        baseline.ImpactCount==0 && !baseline.PitRequested &&
                        race.PlannedTrajectory().Line.SequenceEqual(target.PlannedTrajectory().Line) &&
                        changed!=race.PlannedTrajectory().Line.SequenceEqual(baseline.PlannedTrajectory().Line) &&
                        changed==(appliedPlan!=null) && (!changed || race.LastLap==test.Trial &&
                        baseline.LastLap==test.Baseline && appliedPlan!.Stored),"first flying lap and storage");
                    string verdict=test.Recalled?"recalled":changed?"fitted":"reference";
                    GD.Print(FormattableString.Invariant($"Adoption|{track.Name}|{car}|{sky}|{rate}|{verdict}|{baseline.LastLap:F3}|{race.LastLap:F3}|{layout.TurnNumber(knot)}|{test.Choices.GetValueOrDefault(knot)}|{a.Pickup:F1}|{b.Pickup:F1}|{a.ExitSpeed:F1}|{b.ExitSpeed:F1}|{a.GateSpeed:F1}|{b.GateSpeed:F1}|{b.Elapsed-a.Elapsed:+0.000;-0.000;0.000}|{samples}"));
                    if(rate==1)
                    {
                        stored=changed?new(test.Choices):null;
                        if(changed) fitted++;
                    }
                    else if(changed)
                    {
                        if(test.Recalled) recalled++;
                        // Deliberately impossible target exercises the rollback
                        // path without modifying the live physics or lap times.
                        appliedPlan=new(plan,test with {Baseline=1,SecondBaseline=1,Recalled=true});
                        int lap=race.Lap;
                        for(int i=0;i<120*450 && race.Lap<lap+2;i++)
                        {
                            int last=race.Lap;
                            race.Step(StepTime,0,0,0);
                            TickAutomaticLines(last!=race.Lap);
                            if(last==lap && last!=race.Lap) check(appliedPlan is {Misses:1},"first miss held");
                        }
                        check(appliedPlan==null && race.SnapshotForTrials().Choices.Count==0 &&
                            (await telemetry.Lines(key))[0]=="{}","two misses cleared the proposal");
                        reverted++;
                    }
                    EndSession();
                    if(rate==8 && car==CarClass.Formula && sky==3 && circuit!=custom)
                        await CheckInterruptedPlan(check);
                    if(rate==1)
                    {
                        await telemetry.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
                        telemetry=null;
                        InitTelemetry(System.IO.Path.GetDirectoryName(configPath)!);
                    }
                    await frame();
                }
            }
        }
        int combinations=2*Garage.Cars*2; // Two circuits, dry and wet.
        check(keys.Count==combinations && fitted>0 && fitted<combinations && recalled>0 && recalled+rejected==fitted && reverted>=recalled,
            "both decisions, reopen and rollback");
        GD.Print($"Line adoption passed · {keys.Count} combinations · {fitted} first choices · {recalled} recalled · {rejected} rejected on reopen · {reverted} forced rollbacks");
    }

    async Task CheckInterruptedPlan(Action<bool,string> check)
    {
        StartSession();
        FinishCircuitFlyover(true);
        var plan=testingPlan!;
        var test=await trials!;
        StopAutomaticLines();
        check(test.Choices.Count!=0 && !test.Recalled && appliedPlan==null,"rollback cleared the recalled line");
        void Release()
        {
            testingPlan=plan;
            trials=Task.FromResult(test);
            TickAutomaticLines(false);
            check(trials!=null,"plan queued until stripe");
        }
        void Rejected(string detail)
        {
            TickAutomaticLines(false);
            check(trials==null && appliedPlan==null && race.SnapshotForTrials().Choices.Count==0,detail);
        }
        FastForward(); FastForward(); FastForward();
        for(int i=0;i<500 && !(race.FlyingLap && race.LapTime>1);i++) TickSession(.1);
        check(race.FlyingLap,"timed challenge");
        Release();
        int lap=race.Lap;
        SwitchDriver();
        TickSession(.02);
        check(!race.AutoDrive && multiplier==1,"actual manual ticks");
        SwitchDriver();
        FastForward(); FastForward(); FastForward();
        for(int i=0;i<500 && race.Lap==lap;i++) TickSession(.1);
        check(race.AutoDrive && race.Lap>lap && multiplier==8,"AI resumed at 8×");
        Rejected("handover");
        Release();
        race.BoardHit();
        Rejected("caution board");
        for(int i=0;i<7;i++) TickSession(.1);
        Release();
        race.SetRain(0);
        Rejected("changing sky");
        race.SetRain(1);
        Release();
        race.RequestPit();
        check(race.PitRequested,"real pit call");
        Rejected("pit call");
        check((await telemetry!.Lines(plan.Key))[0]=="{}","no interrupted plan persisted");
        EndSession();
        foreach(bool crash in new[]{false,true})
        {
            race=HotLap.PrivatePushCar(track,layout,guide!,plan.Setup with {Automatic=true})!;
            plan=new(race,race.SnapshotForHardPush(),plan.Key);
            for(int i=0;i<120*240 && !(race.FlyingLap && race.LapTime>1);i++) race.Step(StepTime,0,0,0);
            Release();
            if(crash)
            {
                check(race.TryStageCrash(17),"stage impact");
                for(int i=0;i<120*30 && race.StagingCrash;i++) race.StepCrash(StepTime);
                check(race.ImpactCount>0,"impact");
            }
            else
            {
                race.AutoDrive=false;
                for(int i=0;i<120*5 && race.LapValid;i++) race.Step(StepTime,1,1,0);
                race.AutoDrive=true;
                check(!race.LapValid && race.ImpactCount==0,"track limits only");
            }
            Rejected(crash?"impact":"invalid lap");
        }
        GD.Print("Automatic line handover, caution, changing sky, pit, impact and track limits exclusions passed");
    }
}

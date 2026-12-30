using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    async Task VerifyTimingHud(Action<bool,string> check,Func<string,Task> capture)
    {
        check(isolated,"Timing HUD requires an isolated profile");
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        var codes=new[]{"S","M","H","I","W","ST"};
        foreach(var set in Enum.GetValues<TyreCompound>())
        {
            carClass=set==TyreCompound.Standard?CarClass.Truck:CarClass.Formula;
            program=RunPlan.Push;
            autopilot=set!=TyreCompound.Hard;
            PrepareRace();
            conditions=set==TyreCompound.Wet?3:set==TyreCompound.Intermediate?2:0;
            selectedTyres=set;
            StartSession();
            muted=true;
            sound.Silence(true);
            controlsTime=0;
            check(race.Compound==set && model.Compound==set && CompoundCode(set)==codes[(int)set],
                $"wrong fitted badge for {set}");
            check(timingResults.All(t=>t==TimingResult.None) && timingLeaders.All(t=>t==0),"session colours reset");
            if(set==TyreCompound.Medium)
            {
                foreach(int rate in new[]{2,4,8,10,12,20,1})
                {
                    FastForward();
                    check(multiplier==rate,"AI speed cycle");
                }
                multiplier=20;
                for(int i=0;i<650 && race.BestLap==0;i++) TickSession(.05);
                check(race.BestLap>0 && fastestDriver==1 && timingResults.All(t=>t==TimingResult.Fastest),
                    "first eligible AI lap and each sector lead");
                check(GateResult(0,race.LastLap,1)==TimingResult.Equal &&
                    GateResult(0,race.LastLap-1,3)==TimingResult.None,"tie or shared fastest");
                check(race.QueueTyres(TyreCompound.Soft) && race.NextCompound==TyreCompound.Soft &&
                    race.Compound==set && model.Compound==set,"selection is not a fitted set");
                race.UseAutomaticTyres();
                check(!race.ManualStopTyres && race.Compound==set,"cancelled selection");
                multiplier=1;
                ResetRadio();
            }
            await capture("Timing-"+set);
            if(set==TyreCompound.Medium)
            {
                var previous=(float[])timingLeaders.Clone();
                int lap=race.Lap;
                multiplier=8;
                for(int i=0;i<350 && race.Lap==lap;i++) TickSession(.05);
                check(race.Lap==lap+1 && race.LastCrossingTimed,"second timed crossing");
                for(int i=0;i<4;i++)
                {
                    float value=i==0?race.LastLap:race.LastSectors[i-1];
                    check(timingResults[i]==LapClock.Compare(value,previous[i],previous[i]),
                        $"repeat result {i} uses the previous session");
                    float saved=sessionTimes.You.Best[i];
                    sessionTimes.You.Best[i]=previous[i]+1;
                    check(GateResult(i,previous[i]+.5f,2)==TimingResult.Personal &&
                        GateResult(i,previous[i]+2,2)==TimingResult.Slower &&
                        GateResult(i,timingLeaders[i]-.5f,2)==TimingResult.Fastest &&
                        GateResult(i,timingLeaders[i],2)==TimingResult.Equal,"manual result priority");
                    sessionTimes.You.Best[i]=saved;
                }
                foreach(var status in Enum.GetValues<SplitStatus>())
                {
                    check(VisibleResult(status,TimingResult.Fastest,true)==TimingResult.None,"weather or practice excluded");
                    check(VisibleResult(status,TimingResult.Fastest,false)==
                        (status is SplitStatus.Provisional or SplitStatus.Valid ? TimingResult.Fastest : TimingResult.None),
                        $"eligibility {status}");
                }
                multiplier=1;
                ResetRadio();
                await capture("Timing-Repeat");
            }
            EndSession();
        }
        GD.Print("Timing HUD passed · 6 compounds, first session best, all splits, tie, shared, queue, cancel, reset");
    }

    // --headless -- --smoke --session-probe. No changes to player records,
    // settings, audio output or the garage used by the normal executable.
    async Task VerifySessions(Func<Task> frame)
    {
        if(!isolated) throw new InvalidOperationException("Run the session probe in a test profile");
        var history=telemetry??throw new InvalidOperationException("Session probe needs telemetry");
        muted=true;
        mechanicalTrouble=true;
        program=RunPlan.Push;
        carClass=CarClass.Formula;
        autopilot=true;
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        StartSession();
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Session · "+label+" · "+DrivingContext());
        }
        void DriveUntil(Func<bool> done,int frames)
        {
            for(int i=0;i<frames && !done();i++) TickSession(.1);
            Check(done(),"timed out");
        }
        // The probe compresses entire stints into a few seconds. A queued
        // read drains prior writes while the simulation is between sessions.
        // Derive sample and lap counts from the run, independent of lap time.
        var expected=new List<(string Id,int Samples,int Laps,string? Last)>();
        int verified=0,savedLaps=0,savedSamples=0;
        void ExpectRun(bool weatherChange=false)
        {
            Check(history.Available && runId.Length>0,"telemetry unavailable during session");
            string? last=owners==0?null:weatherChange?"Weather":"Partial";
            expected.Add((runId,runTick/12,runLap+(last==null?0:1),last));
        }
        async Task CheckTelemetry(int headers)
        {
            var runs=await history.Runs();
            // The expanded garage produces more runs than the rolling history holds.
            int retained=Math.Min(headers,TelemetryStore.Limit);
            Check(history.Available && expected.Count==headers && runs.Length==retained &&
                runs[^1].Id==expected[headers-retained].Id,
                $"telemetry saved {runs.Length} of {retained} retained runs after {headers} sessions");
            for(;verified<headers;verified++)
            {
                var want=expected[verified];
                var run=runs[headers-1-verified]; // Newest first.
                Check(run.Id==want.Id && run.Build==BuildInfo.Id,$"telemetry run {verified+1} header");
                var saved=await history.Load(run);
                Check(history.Available && saved.Samples.Length==want.Samples &&
                    !saved.Samples.Where((point,i)=>point.Tick!=(i+1)*12).Any(),
                    $"telemetry run {verified+1} saved {saved.Samples.Length} of {want.Samples} samples");
                Check(saved.Laps.Length==want.Laps && !saved.Laps.Where((lap,i)=>lap.Number!=i).Any() &&
                    (want.Last==null || saved.Laps[^1].Status==want.Last),
                    $"telemetry run {verified+1} saved {saved.Laps.Length} of {want.Laps} laps");
                savedSamples+=saved.Samples.Length;
                savedLaps+=saved.Laps.Length;
            }
        }
        Check(race.TyreReadiness=="Preparing tyres" && race.FrontTyreTemp==52 && race.RearTyreTemp==52,"cold start");
        GiveOrder(PaceOrder.Push);
        Check(activeCue=="pacepush" && !race.FlyingLap && !race.QualifyingQueued,"pace change does not start clock");
        GiveOrder(PaceOrder.Qualifying);
        Check(activeCue=="pacenext" && race.QualifyingQueued && OfferPreparation,"offer extra prep");
        AddPreparation();
        multiplier=8;
        DriveUntil(()=>race.Lap==1,500);
        Check(!race.FlyingLap && race.QualifyingQueued && race.WeaveSeconds>0 && race.PeakWeaveMetres>0,
            "extra untimed preparation, ready to try at next line");
        GD.Print($"Out lap · {race.TyreTemp:F1}°C · {race.WeaveSeconds:F1} s of preparation · {race.PeakWeaveMetres:F2} m lateral");
        DriveUntil(()=>race.Lap==2,500);
        Check(race.FlyingLap && race.BestLap==0 && !race.LastCrossingTimed && race.TyreReadiness=="Ready",
            "flying lap follows warm-up");
        multiplier=1;
        CheckClocks(Check);
        CheckReadiness(Check);
        CameraMode(Chase.Director);
        multiplier=8;
        ScreenDriver();
        Check(race.AutoDrive && ConfirmingTakeover && multiplier==1 && angle==Chase.Director,
            "first screen press retains AI and TV at 1x");
        ScreenDriver();
        Check(race.AutoDrive && angle==Chase.Director,"ignore immediate double-click");
        confirmTakeoverUntil=Time.GetTicksMsec()+1800;
        ScreenDriver();
        Check(!race.AutoDrive && !ConfirmingTakeover && angle==Chase.Chase,"confirmed takeover leaves TV for Chase");
        ResetRadio();
        ScreenDriver();
        Check(race.AutoDrive && activeCue=="check" && radioQueue.Single().Cue=="readback","AI accepts control");
        RadioFrame(3);
        Check(speaker=="DRIVER" && activeCue=="readback","AI answers engineer");
        CameraMode(Chase.Onboard);
        using(var tab=new InputEventKey{Keycode=Key.Tab,Pressed=true})
        {
            RaceInput(tab);
            Check(!race.AutoDrive && angle==Chase.Onboard,"manual takeover preserves onboard");
            RaceInput(tab);
            Check(race.AutoDrive && angle==Chase.Onboard,"AI handback preserves onboard");
        }
        CameraMode(Chase.Chase);
        GD.Print("Screen handover passed · 8x guard, double click, manual confirmation and AI readback");
        ExpectRun();
        EndSession();
        await CheckTelemetry(1);
        await frame();

        var stock=examples.Single(t=>t.Name=="Circuit Zolder").Copy();
        var edited=examples.Single(t=>t.Name=="Briarfall Park").Copy();
        edited.Name="Session probe · altered geometry";
        var k=edited.Points[2];
        edited.Points[2]=k with { X=k.X+12, Radius=k.Radius+4, Elevation=k.Elevation+1 };
        int tests=0;
        var shots=new HashSet<int>();
        var trucks=new HashSet<int>();
        var circuits=new[]{stock,edited};
        foreach(var circuit in circuits)
        {
            Switch(circuit);
            Check(!layout.Intersects,"valid circuit");
            string design=JsonSerializer.Serialize(track);
            foreach(var type in Enum.GetValues<CarClass>())
            foreach(bool manual in new[]{false,true})
            {
                carClass=type;
                autopilot=!manual;
                StartSession();
                if(!manual)
                {
                    multiplier=8;
                    DriveUntil(()=>race.BestLap>0,1600);
                }
                else
                {
                    // Start a distinct manual session with the existing records.
                    for(int i=0;i<180;i++) race.Step(StepTime,0,1,0);
                    Check(race.Speed>0 && !race.AutoDrive && race.Phase=="OUT LAP","manual launch");
                }
                WriteRecords();
                var memory=race.ExportLearning();
                var records=JsonSerializer.Serialize(times);
                Check(race.Learned>0 && times.Best[0]>0 && times.ByOwner![1][0]>0,"real timing and learning to protect");
                RaceInput(new InputEventKey{Keycode=Key.Escape});
                AskCrash();
                Check(recoveryPrompt==RecoveryPrompt.Crash && racePaused,"stunt confirmation");
                var position=race.Position;
                RaceInput(new InputEventKey{Keycode=Key.Escape});
                Check(racePaused && !ConfirmingRecovery && !race.StagingCrash && race.Position==position,"cancel stunt");
                int shot=recoveryShot, truck=recoveryFleet;
                AskCrash(); ConfirmCrash();
                Check(!racePaused && race.StagingCrash && race.AutoDrive!=manual && !race.LapValid,"explicit staged crash");
                Check(LapNotice=="Crash demo  ·  Untimed","demo must not blame track limits");
                if(!manual)
                {
                    Check(race.ApproachingCrash && race.Position==position,"stunt continues from live lap");
                    Check(toastTime>0 && toast==CrashApproachNotice,"missing approach notice");
                    if(tests==0) Notify("Moment marked");
                }
                multiplier=(tests%5) switch {0=>20,1=>12,2=>10,3=>8,_=>1};
                int incidentSpeed=multiplier;
                DriveUntil(()=>race.ImpactCount>0,350);
                Check(multiplier==1 && pendingTicks<1 && (incidentSpeed==1 || coastCount<=1),
                    "return to 1x at first contact without extra accelerated ticks");
                DriveUntil(()=>inRecovery,350);
                Check(manual ? !radioQueue.Any(call=>call.Driver || call.Cue=="takecare") :
                    radioQueue.Any(call=>call.Driver && call.Cue is "impactreply" or "okay"),
                    "only AI drivers answer a welfare call");
                PauseRace(true);
                float heldRadio=radioTime;
                TickSession(.1);
                Check(radioTime==heldRadio,"pause freezes the welfare check");
                PauseRace(false);
                Check(toastTime<=0 || toast!=CrashApproachNotice,"approach notice visible during recovery");
                if(tests==0) Check(toastTime>0 && toast=="Moment marked","recovery cleared a newer notice");
                Check(race.NeedsRecovery && race.ImpactCount>0 && historyCount>0 && doubleCar!=null,"real impact and replay");
                Check(doubleCar!.Compound==race.Compound && model.Compound==race.Compound,"replay keeps the fitted tyres");
                var tyres=(race.Compound,race.NextCompound,race.PitRequested,race.AutoDrive);
                PitAction();
                RaceInput(new InputEventKey{Keycode=Key.P,Pressed=true});
                Check(inRecovery && !backInPit && !pitPanel && !racePaused &&
                    tyres==(race.Compound,race.NextCompound,race.PitRequested,race.AutoDrive),
                    "pit shortcut cannot interrupt recovery or change tyres");
                Check(shot!=recoveryShot && truck!=recoveryFleet,"vary camera and flatbed");
                shots.Add(recoveryShot); trucks.Add(recoveryFleet);
                Check(memory.SequenceEqual(race.ExportLearning()) && JsonSerializer.Serialize(times)==records,"impact cannot teach or score");
                if(OS.GetCmdlineUserArgs().Contains("--skip-recovery"))
                {
                    float target=(tests%5) switch
                    {
                        0=>0,1=>TruckCut+.4f,2=>LiftCut+2,3=>DriveCut+.5f,_=>UnloadCut+.7f
                    };
                    DriveUntil(()=>reel>=target,300);
                    Check(!backInPit,"skip before automatic return");
                    // Exercise the blocked custom-pit cut after dispatch.
                    if(tests==1) pitApproach=0;
                    RecoveryInput(Key.Space);
                    Check(backInPit && model.Visible && doubleCar==null && rig!=null && !rig.Secured &&
                        !rig.SlingsAttached && model.DetachedWheelCount==0 && !race.EngineCut,"skip restores vehicle");
                    var bay=race.Bay.Position;
                    Check(model.Position.DistanceTo(World(bay,world.HeightAt(bay)))<.01f &&
                        (tests!=1 || !rig!.Visible),"garage landing including blocked return");
                    var parked=model.Transform;
                    RecoveryInput(Key.Space);
                    Check(parked==model.Transform && backInPit,"repeated skip leaves garage stable");
                    GD.Print($"Skip recovery · class {type} · fleet {recoveryFleet} · phase {tests%5}");
                }
                else
                {
                    // Delay the welfare check once to exercise slower voice takes.
                    if(tests==0) radioTime+=4;
                    DriveUntil(()=>rig!=null,150);
                    var calls=playtest!.Snapshot().Where(e=>e.Kind=="radio").Select(e=>e.Message).ToArray();
                    int ask=Array.FindLastIndex(calls,s=>s.Contains("impactcheck") || s.Contains("checkdriver"));
                    int dispatch=ask+(manual?1:2);
                    Check(ask>=0 && dispatch<calls.Length && calls[dispatch].Contains("flatbed") &&
                        (manual || calls[ask+1].StartsWith("DRIVER") &&
                        (calls[ask+1].Contains("impactreply") || calls[ask+1].Contains("okay"))),
                        "only an AI reply may intervene before dispatch");
                    GD.Print($"Incident response · {(manual?"manual":"AI")} {incidentSpeed}x to 1x · welfare, {(manual?"":"reply, ")}dispatch");
                    Check(replayedHit && reel>=TruckCut && !radioQueue.Any(call=>call.Cue=="flatbed"),
                        "replay and radio dispatch before the truck arrives");
                    VerifyCarrierDrive(rig!,Check);
                    if(manual) Check(speaker!="DRIVER" && !radioQueue.Any(call=>call.Driver),
                        "no driver reply at the garage after manual recovery");
                }
                Check(race.Damage==0 && !race.NeedsRecovery && race.Position==race.Bay.Position && rig!=null,
                    "tow, repair and garage placement");
                ExpectRun();
                RecoveryInput(Key.Enter);
                Check(!inRecovery && rig==null && race.Phase=="PIT BOX" && race.AutoDrive!=manual,"restart and ownership");
                Check(JsonSerializer.Serialize(track)==design && memory.SequenceEqual(race.ExportLearning()) &&
                    JsonSerializer.Serialize(times)==records,"preserved design, driver memory and records after reload");
                GD.Print($"Force crash {++tests} · {circuit.Name} · {type} · {(manual?"manual":"AI")} · camera {recoveryShot} · fleet {recoveryFleet}");
                ExpectRun();
                EndSession();
                await CheckTelemetry(1+2*tests);
                await frame();
            }
        }
        Check(tests==circuits.Length*Garage.Cars*2 && shots.Count>1 && trucks.Count>1,"complete crash coverage");
        CheckCrashBodies();
        await CheckGhostSession(frame,Check,ExpectRun);
        await CheckTelemetry(1+2*tests+2);
        GD.Print($"Session telemetry passed · {verified} runs · {savedLaps} laps · {savedSamples} samples");
        GD.Print($"Session checks passed · {tests} crashes · {shots.Count} replay angles · {trucks.Count} flatbeds");
        GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        BeginShutdown();
    }

    void CheckCrashBodies()
    {
        static Vector3[] Points(Mesh mesh)
        {
            using var arrays=mesh.SurfaceGetArrays(0);
            using var positions=arrays[(int)Mesh.ArrayType.Vertex];
            return positions.AsVector3Array();
        }
        static float Displacement(Vector3[] a,Vector3[] b)
        {
            float delta=0;
            for(int i=0;i<a.Length;i++) delta=Math.Max(delta,a[i].DistanceTo(b[i]));
            return delta;
        }
        var car=new RaceCar { Visible=false };
        AddChild(car);
        using var chassis=new NodePath("Chassis");
        using var front=new NodePath("Front");
        using var rear=new NodePath("Rear");
        using var internals=new NodePath("NoseBay");
        int models=0;
        foreach(var type in Enum.GetValues<CarClass>())
        for(int variant=0;variant<Garage.ModelCount((int)type);variant++)
        {
            void Check(bool success,string label)
            {
                if(!success) throw new InvalidOperationException($"Crash body · {type} {variant} · {label}");
            }
            car.Setup(type,variant);
            var shell=car.GetNode<MeshInstance3D>(chassis);
            var nose=car.GetNode<MeshInstance3D>(front);
            var tail=car.GetNode<MeshInstance3D>(rear);
            var intact=shell.Mesh;
            var bumper=nose.Mesh;
            car.Crush(.2f,8,1);
            var dent=Points(shell.Mesh);
            float first=car.CrushAmount;
            Check(Displacement(Points(intact),dent)>.01f && Displacement(Points(bumper),Points(nose.Mesh))>.01f &&
                !nose.TopLevel && car.DetachedPartCount==0,"nose and attached panel dent");
            car.Crush(1,7,1);
            car.Crush(1,8,3);
            car.Animate(5,.1f,false);
            Check(Displacement(dent,Points(shell.Mesh))>.01f && car.CrushAmount>first &&
                car.DetachedPartCount==0,"persistent side dents");
            car.Repair();
            Check(shell.Mesh==intact && nose.Mesh==bumper && car.CrushAmount==0,"dents restored");
            foreach(int corner in new[]{1,3})
            {
                car.Crush(.54f,60,corner);
                Check(car.Fragments==2,"left and right shell fragments");
                for(int side=0;side<2;side++)
                {
                    var sheet=car.GetNode<MeshInstance3D>("TornPanel"+side);
                    var bounds=sheet.GetAabb();
                    Check(bounds.Size.X>.02f && (side==0?bounds.End.X<=.0001f:bounds.Position.X>=-.0001f),
                        "torn shell crossed the centreline");
                }
                car.Repair();
            }
            int repairedChildren=0;
            for(int pass=0;pass<2;pass++)
            {
                car.BreakParts(1,60);
                car.Crush(.54f,60,1);
                car.DamageSuspension(1,true,60);
                car.DamageWheel(1,true,60);
                car.TickDebris(.16f);
                Check(car.DetachedWheelCount==1 && car.DetachedHubCount==1 && car.DetachedLinkCount==1 &&
                    nose.TopLevel && tail.TopLevel && car.Fragments is >=2 and <=6 &&
                    shell.GetNode<MeshInstance3D>(internals).Visible,"hub, suspension and shell separate");
                car.ClearDebris();
                car.Repair();
                Check(car.DetachedPartCount==0 && car.DetachedHubCount==0 && car.Fragments==0 &&
                    !nose.TopLevel && shell.Mesh==intact && nose.Mesh==bumper &&
                    !shell.GetNode<MeshInstance3D>(internals).Visible,"garage restores intact meshes");
                if(pass==0) repairedChildren=car.GetChildCount();
                else Check(car.GetChildCount()==repairedChildren,"no debris buildup");
            }
            models++;
        }
        car.QueueFree();
        GD.Print($"Crash bodies passed · {models} models · progressive dents, separation, repair and repeat");
    }

    async Task CheckPauseGhost(Func<Task> frame,Action<bool,string> check)
    {
        void Press(Key key)
        {
            using var input=new InputEventKey{Keycode=key,Pressed=true};
            _Input(input);
        }
        selectedPad=-1;
        usingPad=false;
        Press(Key.Escape);
        int previousChannel=comparisonChannel;
        comparisonChannel=2; // Preserve a non-default graph through every toggle.
        sessionMap?.Scrub(.25f);
        var map=sessionMap;
        var cursor=map?.Cursor;
        var timesBefore=sessionTimes;
        var frozen=(race.Lap,race.LapTime,race.Position,runTick,race.NextLapTimed);
        await frame();
        check(racePaused && !pitPanel && targets.Count(t=>t.Click==ToggleGhost)==1,
            "one ghost control on normal pause");

        async Task Verify(bool enabled,string input)
        {
            await frame();
            check(ghostEnabled==enabled && (enabled?ghostCar is {Visible:false}:ghostCar==null),
                input+" toggles ghost on pause");
            check(racePaused && !pitPanel && !lapScreen && !pauseHelp && weatherChoice<0 &&
                frozen==(race.Lap,race.LapTime,race.Position,runTick,race.NextLapTimed) &&
                ReferenceEquals(timesBefore,sessionTimes) && comparisonChannel==2 &&
                ReferenceEquals(map,sessionMap) && cursor==sessionMap?.Cursor,
                input+" keeps timing, selected graph and cursor paused");
        }
        foreach(bool enabled in new[]{true,false})
        {
            Press(Key.G);
            await Verify(enabled,"G shortcut");
        }
        for(int i=0;i<=targets.Count && FocusedTarget().Click!=ToggleGhost;i++) Press(Key.Tab);
        check(keyboardFocus && FocusedTarget().Click==ToggleGhost,"Tab reaches pause ghost");
        foreach(bool enabled in new[]{true,false})
        {
            Press(Key.Enter);
            await Verify(enabled,"Enter");
            check(FocusedTarget().Click==ToggleGhost,"keyboard retains ghost focus");
        }
        foreach(bool enabled in new[]{true,false})
        {
            var centre=targets.Single(t=>t.Click==ToggleGhost).Area.GetCenter();
            foreach(bool down in new[]{true,false})
            {
                using var click=new InputEventMouseButton{Position=centre,ButtonIndex=MouseButton.Left,Pressed=down};
                _Input(click);
                _GuiInput(click);
            }
            await Verify(enabled,"mouse");
        }
        selectedPad=3;
        usingPad=true;
        QueueRedraw();
        await frame();
        check(FocusedTarget().Pad==PadFocus.Initial,"pad starts at Resume");
        for(int i=0;i<3 && FocusedTarget().Click!=ToggleGhost;i++) PadMenuButton(JoyButton.DpadRight);
        check(FocusedTarget().Click==ToggleGhost,"D-pad reaches pause ghost");
        foreach(bool enabled in new[]{true,false})
        {
            PadMenuButton(JoyButton.A);
            await Verify(enabled,"A");
            check(FocusedTarget().Click==ToggleGhost,"pad retains ghost focus");
        }
        comparisonChannel=previousChannel;
    }

    async Task CheckGhostSession(Func<Task> frame,Action<bool,string> check,Action<bool> expectRun)
    {
        Switch(examples.Single(t=>t.Name=="Highbank Oval").Copy());
        program=RunPlan.Push;
        carClass=CarClass.Formula;
        autopilot=true;
        ghostEnabled=false;
        StartSession();
        check(GhostStatus().Phase==GhostPhase.Off && race.NextLapTimed,"fresh profile");
        RaceInput(new InputEventKey{Keycode=Key.G});
        check(GhostStatus().Phase==GhostPhase.Waiting && ghostCar is {Visible:false},"G prepares hidden ghost before driving");
        RaceInput(new InputEventKey{Keycode=Key.G});
        await CheckPauseGhost(frame,check);
        TogglePitPanel();
        await frame();
        check(FocusedTarget().Click==ToggleFirstLap,"first-lap option reachable in pit wall");
        PadMenuButton(JoyButton.A);
        await frame();
        check(!race.NextLapTimed && racePaused,"pad chooses warm-up");
        var timing=FocusedTarget().Area.GetCenter();
        foreach(bool down in new[]{true,false})
            _GuiInput(new InputEventMouseButton{Position=timing,ButtonIndex=MouseButton.Left,Pressed=down});
        await frame();
        check(race.NextLapTimed && racePaused,"mouse chooses immediate timing");
        usingPad=true;
        for(int i=0;i<8;i++) PadMenuButton(JoyButton.DpadDown);
        if(FocusedTarget().Click!=ToggleGhost) PadMenuButton(JoyButton.DpadLeft);
        check(FocusedTarget().Click==ToggleGhost,"D-pad reaches ghost");
        PadMenuButton(JoyButton.A);
        await frame();
        check(ghostEnabled && ghostCar is {Visible:false} && racePaused,"pad toggle stays in pit wall");
        selectedPad=-1;
        usingPad=false;
        TogglePitPanel();

        // Feed a deterministic trajectory through the same recorder as a
        // human lap without depending on controller hardware or saved inputs.
        bool oldGuide=raceGuide;
        raceGuide=false;
        displayedLine=null;
        RefreshRaceRoute();
        check(displayedLine==null,"hidden line defers upload");
        raceGuide=true;
        RefreshRaceRoute();
        check(displayedLine==race.DrivingLine,"showing guide catches up to current trajectory");
        raceGuide=oldGuide;
        route.Visible=CurrentGuide;
        var prepared=ghostCar;
        void Cross(int lap)
        {
            for(int i=0;i<120*180 && race.Lap<lap;i++)
            {
                race.AutoDrive=true;
                race.Step(StepTime,0,0,0);
                race.AutoDrive=false;
                owners=2;
                GhostStep();
            }
            check(race.Lap==lap,"manual ghost crossing");
        }
        Cross(1);
        check(GhostStatus().Phase==GhostPhase.Recording,"starts on first timed crossing");
        owners=3;
        race.AutoDrive=true;
        GhostStep();
        check(GhostStatus().Reason=="Shared lap" && !ghostRecorder.Recording,"hand-off cancels capture");
        owners=2;
        Cross(2);
        check(ghostRecorder.Candidate==null && ghostRecorder.Recording,"next clean crossing retries");
        Cross(3);
        RecordOwnership();
        RenderGhost();
        check(GhostStatus().Phase==GhostPhase.Playing && ghostBest!=null &&
            ReferenceEquals(prepared,ghostCar) && ghostCar is {Visible:false} &&
            Math.Abs(GhostDelta)<10,"reuses prepared car and retains delta even at overlap");
        WriteRecords();
        race.ResetCar();
        ReadRecords();
        check(GhostStatus().Phase==GhostPhase.Ready && ghostBest?.Seconds==times.ByOwner![2][0],
            "saved replay ready after reload");
        expectRun(true);
        BeginVariableWeather();
        check(GhostStatus().Reason=="Changing weather" && ghostCar==null && ghostBest==null,
            "mixed conditions clear playback and meshes");
        expectRun(false);
        EndSession();
        GD.Print("Ghost states passed · controls, preparation, recording, handoff, overlap and reload");
    }

    void VerifyCarrierDrive(RecoveryRig carrier,Action<bool,string> check)
    {
        var tyres=carrier.Wheels.ToArray();
        check(tyres.Length==6,"six recovery wheels");
        static float Roll(Node3D wheel)=>MathF.Atan2(-wheel.Basis.Z.Y,wheel.Basis.Y.Y);
        float left=0,right=0,contactError=0;
        int rolling=0;
        bool stopped=false,cut=false,tilted=false,secured=false,raised=false,lowered=false;
        float hookPeak=0,loadPeak=0,roadPeak=0;
        var old=new float[tyres.Length];
        const float dt=1f/30;
        for(int frame=0;frame<540 && !backInPit;frame++)
        {
            float before=reel;
            var oldHook=carrier.HookPosition;
            var oldLoad=model.Position;
            var oldCab=carrier.Position;
            for(int i=0;i<tyres.Length;i++) old[i]=Roll(tyres[i]);
            TickSession(dt);
            bool transit=before<PitCut && reel>=PitCut;
            bool loading=before>=LiftCut && reel<DriveCut;
            bool unloading=before>=UnloadCut && reel<UnloadCut+(GarageCut-UnloadCut)*.76f;
            cut|=transit;
            stopped|=loading;
            if(!transit)
            {
                hookPeak=Math.Max(hookPeak,oldHook.DistanceTo(carrier.HookPosition)/dt);
                loadPeak=Math.Max(loadPeak,oldLoad.DistanceTo(model.Position)/dt);
                roadPeak=Math.Max(roadPeak,oldCab.DistanceTo(carrier.Position)/dt);
            }
            if(carrier.SlingsAttached)
            {
                raised|=loading;
                lowered|=unloading;
                var hook=carrier.ToGlobal(carrier.HookPosition);
                float height=carClass switch { CarClass.MonsterTruck=>4.20f, CarClass.Truck=>3.89f, _=>2.71f };
                check(hook.DistanceTo(model.Position+Vector3.Up*height)<.01f,"sling follows load");
            }
            tilted|=loading && carrier.BedPose.Basis.Z.Y<-.02f;
            if(before>=DriveCut && reel<PitCut)
            {
                check(carrier.Secured && carrier.BedPose.IsEqualApprox(Transform3D.Identity) &&
                    model.Position.DistanceTo(OnDeck().Origin)<.01f,"load secured before departure");
                secured=true;
            }
            float a=tyres[0].Basis.X.Z,b=tyres[1].Basis.X.Z;
            left=Math.Min(left,a);
            right=Math.Max(right,b);
            check(a<=b+.00001f && a*b>=0,"inside front wheel should steer more");
            for(int i=0;i<tyres.Length;i++)
            {
                var wheel=tyres[i];
                var axis=wheel.Basis.X;
                check(Math.Abs(wheel.Position.X)+.192f*Math.Abs(axis.X)+.527f*Math.Abs(axis.Z)<1.6f,
                    "steered tyre outside the carrier clearance envelope");
                var foot=carrier.Transform*(wheel.Position-Vector3.Up*.527f);
                float height=world.HeightAt(new V(foot.X,foot.Z))-(reel>=PitCut?.1f:0);
                contactError=Math.Max(contactError,Math.Abs(foot.Y-height));
                if(i>=2) check(wheel.Basis.X.IsEqualApprox(Vector3.Right),"rear axle must stay straight");
                float turn=Mathf.AngleDifference(old[i],Roll(wheel));
                if(transit || loading || unloading) check(Math.Abs(turn)<.0001f,"wheel spin during cut or lift");
                if(turn<-.02f) rolling|=1<<i;
            }
        }
        check(backInPit && cut && stopped && rolling==63 && tilted && secured && !carrier.Secured,
            "six wheels roll, stationary lift, bed tilt, secure and pit return");
        for(int i=0;i<50 && garageTime<RaceCar.GarageRepairTime;i++) TickSession(.05);
        check(!race.EngineCut && model.DetachedWheelCount+model.HangingCount+model.BrokenRimCount+
            model.LooseTyreCount+model.TornTyreCount==0 && model.Compound==race.Compound,"all components restored");
        check(left<-.01f && right>.01f,"pit steering must reverse through the offset");
        check(contactError<.01f,"wheel contact on recovery route");
        check(raised && lowered && hookPeak<18 && loadPeak<25 && roadPeak<25,
            $"discontinuous recovery · hook {hookPeak:F2} · load {loadPeak:F2} · cab {roadPeak:F2} m/s");
        GD.Print($"Carrier sweep · fleet {carrier.Fleet} · peak m/s hook {hookPeak:F2} load {loadPeak:F2} cab {roadPeak:F2}");
        GD.Print(FormattableString.Invariant($"Carrier wheels · fleet {carrier.Fleet} · steering {Mathf.RadToDeg(MathF.Asin(left)):F1}° to {Mathf.RadToDeg(MathF.Asin(right)):F1}° · contact error {contactError:F3} m"));
    }

    void CheckClocks(Action<bool,string> check)
    {
        var clocks=new (string Cue,float Seconds,string Label,string Spoken,bool Lap)[]{
            ("lapbest",27.99151f,"0:27.991","0 27 point 9 9 1",true),
            ("sector1",24.9203f,"0:24.920","24 point 9 2 0",false),
            ("strong2",60.0001f,"1:00.000","1 0 0 point 0 0 0",false),
            ("slow3",9.0061f,"0:09.006","9 point 0 0 6",false)
        };
        var voices=new HashSet<string>();
        for(int engineer=0;engineer<RadioNames.Length;engineer++)
        for(int driver=0;driver<SharedVoices.Length;driver++)
        {
            femaleDriver=driver>=2; alternateDriverVoice=driver%2!=0;
            SelectEngineer(engineer);
            WarmRadio();
            check(EngineerSpeaker==engineer && DriverSpeaker==driver,"independent voices");
            using var reply=sound.RenderSpeech("heard",DriverSpeaker);
            check(reply.GetLength()>.25,"driver reply PCM");
            foreach(var item in clocks)
            {
                ResetRadio();
                Radio("","asktime",true);
                ReadClock(item.Cue,item.Seconds,item.Lap);
                var queued=radioQueue.Single();
                check(queued.Reading==item.Spoken && queued.Text==item.Label && !queued.Driver,"exact spoken clock");
                RadioFrame(2);
                check(activeCue==item.Cue && speaker=="PIT WALL" && transmission.EndsWith(item.Label,StringComparison.Ordinal),
                    "clock matches caption");
                using var audio=sound.RenderSpeech(item.Cue+" "+queued.Reading,EngineerSpeaker);
                check(audio.GetLength()>1.5 && audio.Data.Length>48000,"complete engineer clock PCM");
                if(item.Lap) voices.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(audio.Data)));
            }
        }
        check(voices.Count==RadioNames.Length,"distinct engineer recordings");
        ResetRadio();
        GD.Print("Radio clocks · 24 voice pairings · 96 lap and sector readings match captions and render to PCM");
    }

    void CheckReadiness(Action<bool,string> check)
    {
        // Wide isolated asphalt pad. Bring real rubber over temperature
        // using opposite steering locks, then hand it to the AI.
        var session=race;
        var pad=new Circuit {Width=96,Closed=true,
            Points=[new(0,0,150),new(5000,0,150),new(5000,600,150),new(0,600,150)]};
        var straight=new Layout {Road=Geometry.Build(pad).Road,StartDistance=250};
        race=new HotLap(pad,straight,new RaceLine(pad,straight),CarClass.Formula,RunPlan.Push){AutoDrive=false};
        float steer=1;
        for(int i=0;i<120*35 && race.TyreTemp<133;i++)
        {
            float ahead=race.Position.Y+race.Forward.Y*race.Speed*.65f;
            if(Math.Abs(ahead)>10) steer=-Math.Sign(ahead);
            race.Step(StepTime,i>240?steer:0,1,0);
            if(i==240) check(race.RearTyreTemp>race.FrontTyreTemp,"rear heating on traction");
        }
        check(race.ManagingHeat && race.TyreReadiness=="Cool down","hot return");
        float bias=race.FrontTyreTemp-race.RearTyreTemp;
        race.Step(StepTime,0,0,1);
        check(race.FrontTyreTemp-race.RearTyreTemp>bias,"braking transfers heat to front");
        race.AutoDrive=true;
        TyreReport(true); RadioFrame(.01f);
        check(activeCue=="heat","hot tyre warning");
        RadioFrame(1);
        GiveOrder(PaceOrder.Qualifying);
        check(OfferPreparation && activeCue=="tyrehold" && radioQueue.Single().Cue=="holdreply","hot qualification is held");
        AddPreparation();
        check(race.Order==PaceOrder.Conserve && resumePace==PaceOrder.Qualifying,"cooling preserves desired pace");
        Radio("","red",priority:3);
        GiveOrder(PaceOrder.Qualifying);
        check(messagePriority==3 && activeCue=="red" && radioQueue.Count==0,"urgent call wins");
        float hot=race.TyreTemp;
        race.AutoDrive=false;
        for(int i=0;i<120*40 && race.TyreReadiness=="Cool down";i++) race.Step(StepTime,0,0,.4f);
        check(race.TyreReadiness=="Ready" && race.TyreTemp<hot,"hot car recovers grip");
        GD.Print($"Tyres · {hot:F1} → {race.TyreTemp:F1}°C · hot qualifying held · urgent call retained");

        // A straight with no barriers exercises the rejection path without
        // depending on a random collision angle on a normal circuit.
        var open=new Layout { Road=[
            new Sample(V.Zero,V.UnitX,0,0,false,false),
            new Sample(new V(500,0),V.UnitX,500,0,false,false),
            new Sample(new V(1000,0),V.UnitX,1000,0,false,false)] };
        race=new HotLap(pad,open,new RaceLine(pad,open),CarClass.Formula,RunPlan.Push);
        PauseRace(true); AskCrash(); ConfirmCrash();
        check(!race.StagingCrash && racePaused && toastTime>0 && toast.Contains("barrier",StringComparison.Ordinal),
            "impossible stunt keeps session paused and explains why");
        race=session; ResetRadio(); PauseRace(false);
    }
}

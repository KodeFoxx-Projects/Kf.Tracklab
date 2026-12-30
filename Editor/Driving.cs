using Godot;
using System;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Persisted replay IDs. Pit cameras occupy 0–3 only during a stop.
    enum Chase { Chase=0, Aerial=1, Circuit=2, Director=3, Onboard=4 }
    bool reduceOnboardMotion;
    Garage garage=null!;
    static readonly string[] PlanNames = { "Long run", "Push lap", "Qualifying" };
    readonly TrackAudio sound = new();
    readonly SubViewport showroom = new();
    RaceCar? previewCar;
    RaceCar model=null!;
    readonly Mechanic.Library pitAssets=new();
    HotLap race=null!;
    CarClass carClass;
    RunPlan program=RunPlan.Push;
    Chase angle;
    View returnView;
    bool autopilot=true, racePaused, muted;
    int multiplier=1, lastRacingLap;
    double pendingTicks;
    V facing;
    float altitude;
    const int SimulationHz=120;
    const float StepTime=1f/SimulationHz;

    void InitSession()
    {
        InitRoutes();
        AddChild(sound);
        showroom.Size=new Vector2I(1080,554);
        showroom.OwnWorld3D=true;
        showroom.TransparentBg=true;
        showroom.Msaa3D=Viewport.Msaa.Msaa4X;
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        AddChild(showroom);
        var lens=new Camera3D{ Current=true };
        showroom.AddChild(lens);
        lens.LookAtFromPosition(new Vector3(6,3,-7),new Vector3(0,.72f,0));
    }
    void ShowCar(CarClass type)
    {
        sound.Prepare(type);
        if(carClass!=type) SelectEstimateCar(type);
        // Setup replaces geometry only when the class or body changes.
        // Keep the showroom root and its materials across garage visits.
        var driver=DriverIdentity;
        if(previewCar==null)
        {
            previewCar=new RaceCar();
            showroom.AddChild(previewCar);
            previewCar.SetDriver(driver);
        }
        previewCar.Setup(type,Variant,driver.Female);
        previewCar.SetCompound(SelectedCompound);
        ApplyPaint(previewCar);
        AimShowroom();
        SyncPaint();
        QueueRedraw();
    }
    // A session borrows a class-specific surface. Keep the saved design and
    // undo stack intact, then return to the full editable road on exit.
    void PrepareDrivingRoad()
    {
        var road=HotLap.DrivingLayout(track,layout,carClass);
        if(road!=layout) Rebuild(prepared:road);
    }

    void RestoreDesignRoad()
    {
        if(layout.StuntsOmitted) Rebuild();
    }

    void PrepareRace()
    {
        if (!track.Closed || layout.Length<10) { Notify("Close the circuit before starting a hotlap"); return; }
        if (layout.Conflict is { } problem) { Notify(ConflictAdvice(problem)); return; }
        if (layout.Pit.Length<2) { Notify("Give the pit lane a straight of at least 72 m"); return; }
        autopilot=true;
        Open(Dialog.Setup);
        inspectDriver=false;
        showroomYaw=.85f; showroomPitch=.40f;
        ShowCar(carClass);
    }
    void StartSession(TrackTime time=TrackTime.Day,int clockRate=0,bool? rubberedIn=null,
        SessionMode mode=SessionMode.PracticeDay,float? fuel=null)
    {
        var plan=dialog==Dialog.StartReview?hotlapPlan:null;
        if(plan!=null)
        {
            mode=plan.Session;
            fuel=plan.Fuel;
            chosenMode=mode;
        }
        float water=plan?.Water??wetness;
        var set=plan==null?SelectedCompound:plan.Manual??SuggestedAt(water);
        if(practice==null && !Vehicle.CanLaunch(layout,carClass,program,set,water,mode,fuel))
        {
            RestoreDesignRoad();
            Notify("Pit lane too steep. Flatten the pit straight or choose another car.");
            return;
        }
        PrepareDrivingRoad();
        ulong sessionStart=Time.GetTicksUsec();
        frameTimings.NewSession();
        liveTape?.Clear();
        if (guide==null) BuildLine();
        toastTime=0;
        lastRacingLap=0;
        returnView=view==View.Lap?beforeLap:view;
        if(plan!=null)
        {
            conditions=plan.Variable?Math.Max(0,plan.FirstSky-1):plan.Condition;
            selectedTyres=plan.Manual;
        }
        Open(Dialog.None);
        race=practice?.Race??new HotLap(track,layout,guide!,carClass,program,mode,fuel){Assist=driveAssist,AutoDrive=autopilot, ExternalRecovery=true,MechanicalTrouble=mechanicalTrouble};
        race.InstallTrackside(world.Clearance);
        if(practice==null && !race.ConfigureTyres(set,water))
            throw new InvalidOperationException("Cannot fit selected tyres at session start");
        ulong prepared=Time.GetTicksUsec();
        race.StartClimate(plan?.Time??time);
        StartSessionClock(plan?.ClockMultiplier??clockRate);
        if((plan?.RubberedIn??rubberedIn) is {} preparedSurface) race.StartRubber(preparedSurface);
        StartSurface();
        if(plan is { Variable:true }) StartPlannedWeather(plan);
        ulong surfaceReady=Time.GetTicksUsec();
        ResetStrategy();
        StartGhostRun(plan);
        ReadRecords();
        ulong recordsReady=Time.GetTicksUsec();
        BeginTelemetry();
        ulong telemetryReady=Time.GetTicksUsec();
        if(practice==null && runId.Length!=0 && recordTelemetry) comparison=new(layout.Length);
        view=View.Race;
        MixAmbience(0);
        SetBroadcast(broadcast);
        ResetDirector();
        controlsTime=6; hudHidden=false;
        BuildRaceMap();
        angle=Chase.Chase;
        route.Visible=CurrentGuide;
        model=new RaceCar { PitAssets=pitAssets };
        serviceView=null;
        beforeService=null;
        releaseTick=activeStop=-1;
        pitDeparture=false;
        AddChild(model);
        // Fit the selected pilot once, before the cockpit builds its meshes.
        model.SetDriver(DriverIdentity);
        model.Setup(carClass,Variant);
        model.SetCompound(race.Compound);
        model.DebrisHeight=DebrisGround;
        ApplyPaint(model);
        multiplier=1; pendingTicks=0; stamping=false; mark=0;
        confirmTakeoverUntil=0;
        rubber.Multimesh.VisibleInstanceCount=0;
        livePlume.Clear();
        ulong carReady=Time.GetTicksUsec();
        // Driving benchmarks stay muted throughout. A normal muted session
        // can be unmuted mid-lap, so keep its voices ready before the start.
        if(!tvTest || !muted) WarmRadio();
        ulong voicesReady=Time.GetTicksUsec();
        sound.Start(carClass);
        ulong soundReady=Time.GetTicksUsec();
        facing=race.Forward;
        altitude=-.1f;
        PauseRace(false);
        if(practice==null && layout.Pit.Length>1)
        {
            var bay=race.Bay;
            model.ServiceBay=new Transform3D(Basis.FromEuler(RoadRotation(bay.Position,bay.Forward)),
                World(bay.Position,world.HeightAt(bay.Position)-.10f));
        }
        UpdateVehicle(0);
        if(practice==null && layout.Pit.Length>1 && DisplayServer.GetName()!="headless" &&
            !(isolated && OS.GetCmdlineUserArgs().Contains("--cold-crew")))
            model.WarmService(layout.PitSide,quality==0);
        details.WarmVenueMaterials(!(isolated && OS.GetCmdlineUserArgs().Contains("--cold-flags")));
        FollowCar(0);
        LogStint();
        if(!BeginCircuitFlyover()) StartControl();
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"session setupMs={(prepared-sessionStart)*.001:F2} surfaceMs={(surfaceReady-prepared)*.001:F2} recordsMs={(recordsReady-surfaceReady)*.001:F2} telemetryMs={(telemetryReady-recordsReady)*.001:F2} sceneMs={(carReady-telemetryReady)*.001:F2} voicesMs={(voicesReady-carReady)*.001:F2} audioMs={(soundReady-voicesReady)*.001:F2} controlMs={(Time.GetTicksUsec()-soundReady)*.001:F2}"));
        store.Log($"Started {race.Mode} with {race.Assist} aids at {race.StartingFuel:P0} / {carClass} / {program} / {(autopilot?"AI":"manual")} / {track.Name}");
    }
    void RestartTrack(int? weather=null)
    {
        var time=race.TimeOfDay;
        var mode=race.Mode;
        float fuel=race.StartingFuel;
        int rate=SessionClockRate;
        bool? prepared=race.RubberActive?race.StartedRubberedIn:null;
        EndSession(); // Flush the old recording, records and lessons under the original conditions.
        if(weather is {} next)
        {
            conditions=next;
            ChooseRubber(SuggestedCompound);
        }
        StartSession(time,rate,prepared,mode,fuel);
    }
    void EndSession()
    {
        if(race.FreeDrive) { LeaveTestGround(); return; }
        if(sceneLab!=null) CloseLab(false);
        FinishSessionSave();
        CancelCircuitFlyover();
        recoveryPrompt=RecoveryPrompt.None;
        string result=changingWeather?"weather practice · untimed":$"fastest {TimeLabel(race.BestLap)}";
        store.Log($"Finished {carClass} / lap {(backInPit?lastRacingLap:race.Lap)} / {result}", "end");
        if(practice==null) WriteRecords();
        CloseGhost();
        EndTelemetry();
        bool drill=practice!=null;
        practice=null;
        if(guide!=null && displayedLine!=guide.Positions) DrawRoute(guide.Positions);
        ClearRecovery();
        ResetRadio();
        SetWeather(0);
        model.StopExhaust();
        world.ClearTrackWater();
        SessionClockRate=0;
        world.SetTimeOfDay(TrackTime.Day);
        changingWeather=clearingSky=false;
        model.QueueFree();
        sound.Stop();
        details.ResetEquipment();
        deskOpen=false;
        StopBroadcast();
        rubber.Multimesh.VisibleInstanceCount=0;
        livePlume.Clear();
        route.Visible=showGuide;
        view=returnView;
        RestoreDesignRoad();
        UpdateCamera();
        LeaveFirstDrive(drill);
        QueueRedraw();
    }
    void PauseRace(bool value)
    {
        if(value && sceneLab is { Live:true }) CloseLab(false);
        if(value && sceneLab!=null) sceneLab.Resume=false;
        ulong resumeAt=racePaused && !value?Time.GetTicksUsec():0;
        // A later focus loss or pad disconnect owns the pause even if
        // the player subsequently cancels the return-to-start prompt.
        resumeOnCancel=false;
        if (racePaused != value)
        {
            if(value)
            {
                if(ConfirmingTakeover) toastTime=0;
                confirmTakeoverUntil=0;
                model.StopExhaust();
                sessionTimes.Pause();
                sessionMap?.ResetCursor();
            }
            pauseTools=pauseHelp=false;
            pauseView=PauseView.Timing;
            weatherChoice=-1;
            forecastOpen=false;
            playtest?.Write("event", value ? "Paused" : "Resumed");
            nextDriverCheck = Time.GetTicksMsec()+15000;
        }
        // A fresh start and every resume need a new neutral sample before
        // a pedal held in a menu can take the wheel from the AI.
        if(!value) { recoveryPrompt=RecoveryPrompt.None; pitPanel=padArmed=false; }
        racePaused=value;
        if(!value) controlsTime=Math.Max(controlsTime,3.5f);
        sound.Silence(value||muted||firstChaseDraw!=null);
        QueueRedraw();
        if(resumeAt!=0)
        {
            frameTimings.Mark(FrameEvent.Resume);
            playtest?.Write("frame-time",FormattableString.Invariant(
                $"resume callbackMs={(Time.GetTicksUsec()-resumeAt)*.001:F2} focused={focused} variable={changingWeather}"));
        }
    }
    ulong confirmTakeoverUntil;
    bool ConfirmingTakeover => race.AutoDrive && Time.GetTicksMsec()<confirmTakeoverUntil;

    void ScreenDriver()
    {
        if(racePaused || race.NeedsRecovery || inRecovery || race.StagingCrash) return;
        if(race.AutoDrive && (ConfirmingTakeover || multiplier>1 || race.Speed>1))
        {
            ulong now=Time.GetTicksMsec();
            if(!ConfirmingTakeover)
            {
                int previous=multiplier;
                multiplier=1;
                confirmTakeoverUntil=now+3000;
                controlsTime=3.6f;
                Notify("AI still driving at 1×  ·  Click again to take over");
                playtest?.Write("handover",$"Awaiting confirmation · source=screen previousSpeed={previous}x · {DrivingContext()}");
                return;
            }
            // A double click must not hand a moving car to an idle driver.
            if(confirmTakeoverUntil>now+2600) return;
        }
        SwitchDriver("screen");
    }

    void SwitchDriver()=>SwitchDriver("simulation");

    void SwitchDriver(string source)
    {
        int previousSpeed=multiplier;
        confirmTakeoverUntil=0;
        padArmed=false;
        StopStrategy();
        if(race.AutoDrive && race.Order!=PaceOrder.Plan) race.SetPaceOrder(PaceOrder.Plan);
        race.AutoDrive=autopilot=!race.AutoDrive;
        race.GamepadDriving=false;
        if(!race.AutoDrive) SilenceDriver();
        coach?.SwitchDriver();
        comparison?.Break();
        multiplier=1;
        if(source!="simulation")
        {
            if(!race.AutoDrive && angle==Chase.Director)
            {
                // Pit TV temporarily borrows Director. Keep the service shot
                // and change only a broadcast return view to Chase.
                if(beforeService==null) CameraMode(Chase.Chase);
                else if(beforeService==Chase.Director) beforeService=Chase.Chase;
            }
            Notify(race.AutoDrive?"AI driving  ·  1×":"You are driving  ·  1×");
            if(DriverOnRadio && messagePriority<2 && pendingMarshal.Length==0 && !race.PitRequested)
            {
                // A handback just after the stripe must let the engineer
                // finish the flying-lap call before the routine exchange.
                bool startQueued=radioQueue.Any(c=>c.Cue=="startlap" && c.Lap==race.Lap);
                if(activeCue=="startlap" || startQueued)
                {
                    radioQueue.Clear();
                    if(activeCue!="startlap") Radio("","startlap");
                }
                else ResetRadio();
                Radio("","check");
                Radio("","readback",true);
            }
        }
        nextDriverCheck = Time.GetTicksMsec()+15000;
        playtest?.Write("driver",$"{DrivingContext()} source={source} previousSpeed={previousSpeed}x");
        QueueRedraw();
    }
    void RefreshRaceRoute()
    {
        // AI changes can arrive at the very same crossing as a manual
        // best. A hidden guide needs no brake estimate or mesh upload.
        if(practice!=null || recordRace || tvTest || !CurrentGuide) return;
        var active=race.DrivingLine;
        var reference=WatchingPlan?race.DrivingReference:null;
        bool samePath=displayedLine==active && displayedReference==reference;
        if(samePath && guideLap==race.Lap && guideOrder==race.Order &&
            guideCompound==race.Compound && guideDamage==race.Damage &&
            runTick>=guideTick && runTick-guideTick<120) return;
        guideTick=runTick;
        guideLap=race.Lap;
        guideOrder=race.Order;
        guideCompound=race.Compound;
        guideDamage=race.Damage;
        ulong started=Time.GetTicksUsec();
        DrawRoute(active,reference,race,samePath);
        frameTimings.First(FrameEvent.Guide);
        frameTimings.Current.Guide+=Time.GetTicksUsec()-started;
    }

    void CameraMode(Chase mode)
    {
        // A direct driving-camera request supersedes the TV cut. The
        // temporary pit lenses below never change the return view.
        serviceView=null;
        beforeService=null;
        pitDeparture=false;
        angle=mode;
        if(mode!=Chase.Director) sound.ResetBroadcastSound();
        playtest?.Write("camera",DrivingContext());
        route.Visible=!race.FreeDrive && CurrentGuide;
        ResetDirector();
        FollowCar(0);
        QueueRedraw();
    }
    void Box()
    {
        if (!race.PitRequested) race.RequestPit();
        CallPit();
        QueueRedraw();
    }
    void SoundToggle()
    {
        muted=!muted;
        // A paused lap can resume a call. A muted lap continues on the clock.
        if(muted) sound.CancelOneShots();
        sound.Silence(muted||racePaused||firstChaseDraw!=null);
        if(practice is {Finished:true}) sound.PauseDriving();
        SavePreferences();
        QueueRedraw();
    }
    void RecoverCar()
    {
        if (race.NeedsRecovery || inRecovery) { FinishTow(true); return; }
        padArmed=false;
        ResetRadio();
        ClearRecovery();
        playtest?.Write("pit", "Reset to box · "+DrivingContext());
        bool cancelledService=race.ServiceRemaining>0;
        pitDeparture=false;
        model.CancelService();
        sound.CancelPitAudio();
        ResetTelemetryLap(); race.ResetCar(); stamping=false; livePlume.Clear(); ResetDirector();
        model.Repair();
        model.SetCompound(race.Compound);
        damage=mistakes=lamps=0;
        warnedCooling=false;
        lastFlag=TrackFlag.None;
        pitCalled=false;
        latG=longG=previewTime=0;
        phaseBefore=race.Phase;
        if(!cancelledService) Radio("Back in the box. Car ready.","ready");
        facing=race.Forward;
        UpdateVehicle(0); FollowCar(0);
        QueueRedraw();
    }
    void FastForward()
    {
        if (!race.AutoDrive || race.NeedsRecovery || inRecovery) return;
        if(ConfirmingTakeover) toastTime=0;
        confirmTakeoverUntil=0;
        multiplier=multiplier switch
        {
            1=>2, 2=>4, 4=>8, 8=>10, 10=>12, 12=>20, _=>1
        };
        model.StopExhaust();
    }
    void RaceInput(InputEventKey key,bool fromPad=false)
    {
        if(race.FreeDrive) { TestGroundInput(key.Keycode,fromPad); return; }
        if(racePaused && pauseTools && key.Keycode==Key.Escape && !ConfirmingRecovery && weatherChoice<0 && !pitPanel)
        {
            pauseTools=false;
            QueueRedraw();
            return;
        }
        if(practice!=null)
        {
            if(racePaused) { if(key.Keycode==Key.Escape) PauseRace(false); return; }
            PracticeInput(key.Keycode);
            return;
        }
        if (ConfirmingRecovery) { if(key.Keycode==Key.Escape) DismissRecoveryPrompt(); return; }
        if(racePaused && weatherChoice>=0 && forecastOpen)
        {
            if(key.Keycode==Key.Escape) OpenForecast(false);
            return;
        }
        if(racePaused && weatherChoice>=0)
        {
            switch(key.Keycode)
            {
                case Key.Left: StepWeather(-1); break;
                case Key.Right: StepWeather(1); break;
                case Key.Enter: case Key.KpEnter: RestartWeather(); break;
                case Key.Escape: PreviewWeather(-1); break;
            }
            return;
        }
        if(racePaused && !pitPanel && !pauseHelp && key.Keycode is Key.Left or Key.Right)
        {
            RevealTrace();
            int direction=key.Keycode==Key.Left?-1:1;
            if(key.ShiftPressed) sessionMap?.Scrub(direction*(sessionMap.ShowLesson?1f/CornerPass.Steps:.001f));
            else sessionMap?.Step(direction,coach);
            QueueRedraw();
            return;
        }
        if (race.StagingCrash && key.Keycode is not (Key.Escape or Key.C or Key.V or Key.H or Key.M)) return;
        if (inRecovery || race.NeedsRecovery)
        {
            if(!racePaused) RecoveryInput(key.Keycode);
            else if(key.Keycode==Key.Escape) PauseRace(false);
            return;
        }
        switch(key.Keycode)
        {
            case Key.Up: case Key.Left: case Key.Right: case Key.Down: case Key.Space:
            case Key.A: case Key.S: case Key.D: case Key.W:
                if (!racePaused && race.AutoDrive) SwitchDriver("keyboard");
                break;
            case Key.Key1: case Key.Kp1: GiveOrder(PaceOrder.Plan); break;
            case Key.Key2: case Key.Kp2: GiveOrder(PaceOrder.Conserve); break;
            case Key.Key3: case Key.Kp3: GiveOrder(PaceOrder.Push); break;
            case Key.Key4: case Key.Kp4: GiveOrder(PaceOrder.Qualifying); break;
            case Key.Escape: PauseRace(!racePaused); break;
            case Key.C:
                CycleRaceCamera();
                controlsTime=2.2f;
                break;
            case Key.V: NextBroadcast(); break;
            case Key.H: ToggleHud(); break;
            case Key.B: ToggleGuide(); break;
            case Key.M: SoundToggle(); break;
            case Key.P:
                PitAction();
                if(pitPanel && focusPitTyres && !fromPad) keyboardFocus=true;
                break;
            case Key.X: if(!racePaused) FinishThisLap(); break;
            case Key.T:
                if(!key.CtrlPressed && !key.AltPressed && !key.MetaPressed && !key.ShiftPressed) TowShortcut();
                break;
            case Key.R: RecoverCar(); break;
            case Key.F: FastForward(); break;
            case Key.G: ToggleGhost(); break;
            case Key.J: ToggleComparison(); break;
            case Key.E: TogglePitPanel(); break;
            case Key.Tab: SwitchDriver(fromPad?"pad-button":"keyboard"); break;
        }
    }
    static float KeyAxis(Key key, Key alternate) => Input.IsKeyPressed(key)||Input.IsKeyPressed(alternate)?1:0;
    void TickSession(double delta)
    {
        if(racePaused) { if(!race.FreeDrive) PollPausedLessons(); return; }
        if(practice is {Finished:true})
        {
            RadioFrame((float)delta);
            QueueRedraw();
            return;
        }
        controlsTime=Math.Max(0,controlsTime-(float)delta);
        float dt=(float)Math.Min(delta,.1);
        if (inRecovery) { TickRecovery(dt); RecordDirector(dt); return; }
        float steer=KeyAxis(Key.D,Key.Right)-KeyAxis(Key.A,Key.Left);
        bool gasKey=KeyAxis(Key.W,Key.Up)>0, brakeKey=KeyAxis(Key.S,Key.Down)>0 || Input.IsKeyPressed(Key.Space);
        float padGas=0,padBrake=0;
        race.GamepadDriving=false;
        race.PadStick=0;
        if (selectedPad>=0 && !tvTest && !isolated && !recordRace && !race.StagingCrash && !race.NeedsRecovery && !mixOpen)
            DriveWithPad(CalibratedValues(Input.GetJoyAxis(selectedPad,JoyAxis.LeftX),RawTriggers()),ref steer,ref padGas,ref padBrake);
        if (recordIncident && !race.AutoDrive)
        {
            // Repeatable high-speed run-off demonstration, only in the isolated movie profile.
            steer=0;
            padGas=1;
            padBrake=0;
            gasKey=brakeKey=false;
        }
        // Accumulate fractional ticks once. Subtracting a float duration
        // up to 240 times per frame can lose a step at high playback rates.
        pendingTicks+=Math.Min(delta,.1)*SimulationHz*multiplier;
        if(race.FreeDrive)
        {
            DriveTestGround(dt,steer,gasKey,brakeKey,padGas,padBrake);
            return;
        }
        int previous=race.Lap;
        TyreContact peaks=default;
        int rimOnset=0;
        int steps=0;
        while(pendingTicks>=1)
        {
            var oldPosition=race.Position;
            if(practice==null && !race.NeedsRecovery) SampleReplay();
            int lapBeforeStep=race.Lap;
            bool validBeforeStep=race.LapValid;
            if(changingWeather) AdvanceSky();
            var (throttle,brake)=race.Pedals(StepTime,gasKey,brakeKey,padGas,padBrake);
            if(practice!=null) practice.Step(StepTime,steer,throttle,brake);
            else if (race.StagingCrash) StepCrashDemo();
            else race.Step(StepTime,steer,throttle,brake);
            bool crossed=race.Lap>lapBeforeStep;
            bool outside=practice==null && !race.WithinTrackLimits && !race.PitRequested && !race.LapValid;
            // Timing consumes this tick on the finishing lap. A position just
            // past the stripe belongs to the new lap's map and first sector.
            if(outside && validBeforeStep && !crossed) RecordLimit();
            ulong crossingStart=crossed?Time.GetTicksUsec():0;
            TickTelemetry(crossed);
            if(crossed) frameTimings.Current.Trace+=Time.GetTicksUsec()-crossingStart;
            if(practice==null)
            {
                if(crossed) crossingStart=Time.GetTicksUsec();
                GhostStep();
                if(crossed) frameTimings.Current.Ghost+=Time.GetTicksUsec()-crossingStart;
                ComparisonStep();
                // A short touch and lift can fall within one accelerated frame.
                // Retain the attack separately from sustained contact.
                int previousRims=model.RimContacts;
                ControlStep(oldPosition);
                rimOnset|=model.RimContacts&~previousRims;
            }
            if(race.NeedsRecovery) CaptureCoast();
            var contact=race.Tyres;
            peaks=peaks.Peak(contact);
            steps++;
            LeaveMarks(contact);
            bool split=race.SplitCount!=recordedGates;
            if(split) RecordSplit();
            if(crossed)
            {
                frameTimings.Mark(FrameEvent.Crossing);
                crossingStart=Time.GetTicksUsec();
                FinishTraceLap();
                frameTimings.Current.Trace+=Time.GetTicksUsec()-crossingStart;
                if(outside) RecordLimit();
                AdvanceStrategy();
            }
            if(split && outside) sessionTimes.Step(race.AutoDrive,false);
            if(race.Lap<lapBeforeStep) ResetTelemetryLap();
            pendingTicks--;
            if(practice is {Finished:true}) { FinishDrill(); break; }
        }
        AdvanceSessionClock(steps);
        RefreshSurface(dt);
        if (practice==null && race.Lap!=previous)
        {
            ulong recordsAt=Time.GetTicksUsec();
            WriteRecords();
            frameTimings.Current.Records+=Time.GetTicksUsec()-recordsAt;
        }
        RefreshRaceRoute();
        ObserveStint(previous);
        if(model.Compound!=race.Compound)
        {
            model.SetCompound(race.Compound);
            Brief($"Tyre change · {race.Compound}");
        }
        UpdateVehicle(dt*multiplier);
        ControlFrame(dt);
        if(practice==null)
        {
            ulong ghostAt=ghostEnabled?Time.GetTicksUsec():0;
            RenderGhost();
            if(ghostEnabled) frameTimings.Current.Ghost+=Time.GetTicksUsec()-ghostAt;
        }
        FollowCar(dt*multiplier);
        RecordDirector(dt,rimOnset);
        if (steps==0) peaks=race.Tyres;
        if (!muted)
        {
            float crowd=details.CrowdGain(race.Position);
            sound.Follow(race,dt,crowd,peaks,multiplier,model.RimContacts,rimOnset,track.DirtCourse);
            var road=layout.Road;
            bool covered=road[SurfaceMap.Interval(road,race.SceneStation)].Covered ||
                world.BeneathSceneryBridge(track,race.Position,model.Position.Y);
            sound.FollowBridge(covered,model.InCabin,dt);
            bool tv=angle==Chase.Director;
            float enclosure=tv ? Surroundings(crowd) : 0;
            sound.BroadcastSound(race,camera,model.Position,dt*multiplier,tv,enclosure,model.InCabin);
            sound.FollowStands(details,camera,tv,dt);
        }
        else
        {
            sound.FollowMutedShift(race,dt,multiplier);
            sound.FollowPitAudio(race,muted:true);
        }
        model.FollowExhaust(race,multiplier==1?dt:0,world,sound.ExhaustPulse,sound.ExhaustVariant);
        ObserveTyres(peaks);
        if (practice==null && race.NeedsRecovery && race.Flag==TrackFlag.Red && race.Speed==0 && race.YawRate==0) BeginRecovery();
        QueueRedraw();
    }
    // Estimate how much sound comes back to the microphone. Grandstands,
    // a garage wall and a wooded bend are more reflective than open run-off.
    float Surroundings(float crowd)
    {
        var eye=new V(camera.Position.X,camera.Position.Z);
        float stand=Math.Max(crowd,details.CrowdGain(eye));
        float nearPit=race.Surface==Surface.Pit ? 1 :
            1-Mathf.SmoothStep(12,65,V.Distance(race.Position,layout.Pit[layout.Pit.Length/2].Position));
        float bank=Mathf.SmoothStep(1,10,world.HeightAt(eye)-model.Position.Y);
        return Math.Clamp(.06f+stand*.66f+.56f*nearPit+.2f*bank+(track.Forest?.18f:0),0,1);
    }
    void UpdateVehicle(float dt)
    {
        float roadHeight=race.Surface switch
        {
            Surface.Pit=>-.10f, Surface.Kerb=>.08f, Surface.Grass=>-.42f, Surface.Gravel=>-.315f, _=>0
        };
        altitude=Mathf.Lerp(altitude,roadHeight,dt==0?1:1-MathF.Exp(-34*dt));
        PlaceDriverCar(model,race.Position,race.Forward,altitude,VehicleRoadIndex,race.Lift,race.FlightPitch,race.FlightRoll);
        model.ShowFlight(race.Lift>.06f);
        model.DriveWheels(dt*race.Speed*(race.Gear<0?-1:1),race.Steering,race.Speed,race.Brake>.1f);
        model.ApplyRecordedSpin(model.WheelAngles(race),default,0);
        model.PoseSuspension(race.PitchLoad,race.CabRoll,race.Compression);
        model.SetRevLights(RaceCar.LightCount(race.Rpm));
        model.BrakeHeat(dt,race.Gear<0?0:race.Brake,race.Speed);
        if(dt<=0) model.PrepareExhaust();
        if(race.FreeDrive) return;
        model.ServiceVariation=race.CompletedStops%3;
        if(practice==null && race.Bay.Offset>0)
        {
            model.StaffGarage(layout.PitSide,quality==0,race.Bay.Offset,runTick,radioTime>0 && speaker=="PIT WALL");
            model.UpdateGarageScreens(layout,guide,race,runTick);
        }
        if(race.ArrivingAtPit && V.DistanceSquared(race.Position,race.Bay.Position)<80*80)
            model.StageService(model.ServiceBay,layout.PitSide,quality==0,race.NextCompound,runTick*StepTime);
        else model.ServicePose(race.LastService,race.ServiceRemaining,layout.PitSide,quality==0,
            race.CompletedStops,runTick,race.Bay.Offset);
    }
    int VehicleRoadIndex=>layout.HasBridge && !race.FreeDrive?SurfaceMap.Interval(layout.Road,race.SceneStation):-1;
    float DebrisGround(V point)=>DrivingHeight(point,VehicleRoadIndex);
    // On a short hop the centre can still be airborne when the leading tyres
    // reach the landing slope. Fit both axles to the road near contact and
    // progressively release the pose to free flight. Physics owns airtime.
    void PlaceDriverCar(RaceCar body,V p,V forward,float offset,int road,float lift=0,float flightPitch=0,float flightRoll=0)
    {
        if(carClass is not (CarClass.MonsterTruck or CarClass.StadiumTruck))
        {
            PlaceCar(body,p,forward,offset+lift,road);
            if(lift>0) body.Rotation=new Vector3(flightPitch,body.Rotation.Y,flightRoll);
            return;
        }
        var spec=Vehicle.For(carClass);
        var axle=forward*(spec.Wheelbase*.5f);
        var side=SurfaceMap.Right(forward)*spec.HalfTrack;
        float front=DrivingHeight(p+axle,road), rear=DrivingHeight(p-axle,road);
        float centre=DrivingHeight(p,road);
        float pitch=MathF.Atan2(front-rear,spec.Wheelbase);
        float roll=MathF.Atan2(DrivingHeight(p+side,road)-DrivingHeight(p-side,road),2*spec.HalfTrack);
        float free=Mathf.SmoothStep(0,.35f,lift);
        float support=Math.Max(0,(front+rear)*.5f-centre)*(1-free);
        body.Position=World(p,centre+support+offset+lift);
        body.Rotation=new Vector3(Mathf.LerpAngle(pitch,flightPitch,free),
            MathF.Atan2(-forward.X,-forward.Y),Mathf.LerpAngle(roll,flightRoll,free));
    }

    float DrivingHeight(V position,int road)
    {
        if(road<0) return world.HeightAt(position);
        // Terrain describes only one surface at an XY coordinate. Project
        // wheels and the camera onto the same branch as the current car.
        var contact=SurfaceMap.Project(layout.Road,position,road);
        var a=layout.Road[contact.Index];
        var b=layout.Road[contact.Index+1];
        if(a.Deck==0 && b.Deck==0) return world.HeightAt(position);
        return Mathf.Lerp(a.Height,b.Height,contact.Fraction)+contact.Offset*
            Mathf.Lerp(CircuitWorld.BankGrade(a),CircuitWorld.BankGrade(b),contact.Fraction);
    }
    void PlaceCar(RaceCar body,V position,V direction,float offset=0,int road=-1)
    {
        body.Position=World(position,DrivingHeight(position,road)+offset);
        body.Rotation=RoadRotation(position,direction,road);
    }
    Vector3 RoadRotation(V position,V direction,int road=-1)
    {
        float rise=DrivingHeight(position+direction*1.6f,road)-DrivingHeight(position-direction*1.6f,road);
        V right=SurfaceMap.Right(direction);
        float crossfall=DrivingHeight(position+right,road)-DrivingHeight(position-right,road);
        return new Vector3(MathF.Atan2(rise,3.2f),MathF.Atan2(-direction.X,-direction.Y),MathF.Atan2(crossfall,2));
    }
    float chaseSpeed;
    Chase? beforeService;
    enum PitView { Wide, Wheel, Onboard, Overhead }
    static readonly string[] PitViews=["TV pan","Wheel","Onboard","Overhead"];
    PitView? serviceView;
    int releaseTick=-1,activeStop=-1;
    bool pitDeparture;
    int ActiveRaceCamera=>race.ServiceRemaining<=0?(int)angle:
        serviceView.HasValue?(int)serviceView.Value:-1;

    // The driving camera belongs to the rest of the lap. Temporary service
    // choices must not change its selection or steal it after a restart.
    int RaceCameraCount=>race.ServiceRemaining>0?PitViews.Length:CameraNames.Length;
    void CycleRaceCamera()
    {
        if(!inRecovery && !race.NeedsRecovery) SelectRaceCamera((ActiveRaceCamera+1)%RaceCameraCount);
    }
    void SelectRaceCamera(int index)
    {
        if(race.ServiceRemaining<=0) { CameraMode((Chase)index); return; }
        serviceView=(PitView)index;
        playtest?.Write("camera","Pit "+serviceView);
        FollowCar(0);
        QueueRedraw();
    }

    void FramePitWheel(RaceCar body)
    {
        int side=-layout.PitSide;
        var hub=body.ServiceWheel(side);
        // The fitter kneels behind this axle. Look down from the front
        // quarter, above the handoff, with space below for replay controls.
        float scale=carClass switch {
            CarClass.MonsterTruck=>1.77f,CarClass.StadiumTruck=>1.14f,
            CarClass.Truck=>1.22f,_=>1
        };
        var eye=hub+new Vector3(side*1.35f,2.1f,-1.34f)*scale;
        var aim=hub+new Vector3(side*.42f,-.08f,0)*scale;
        camera.SetPerspective(54,.045f,3000);
        camera.LookAtFromPosition(body.ToGlobal(eye),body.ToGlobal(aim),body.Basis.Y);
    }

    void FrameService(PitView view,PitService work,float remaining)
    {
        if(view==PitView.Wide) { PanService(work,remaining); return; }
        bool truck=carClass==CarClass.Truck;
        int side=-layout.PitSide;
        Vector3 eye,aim;
        float fov;
        switch(view)
        {
            case PitView.Wheel:
                FramePitWheel(model);
                return;
            case PitView.Onboard:
                // Look over the wheel in the open cockpit. On closed cars,
                // a roof-rail mount sees the exchange past the door pillars.
                if(carClass==CarClass.Formula)
                {
                    eye=model.DriverHead+new Vector3(.026f,model.DriverHead.Y<.84f?.085f:.018f,-.206f);
                    aim=new Vector3(0,.81f,-4.25f);
                    fov=72;
                }
                else
                {
                    var axle=model.ServiceWheel(side);
                    var (outward,rise)=carClass switch {
                        CarClass.MonsterTruck=>(1.31f,.82f),CarClass.StadiumTruck=>(1.15f,.51f),
                        _=>truck?(1.06f,.68f):(.72f,.42f)
                    };
                    eye=new Vector3(side*outward,model.DriverHead.Y+rise,
                        model.DriverHead.Z-.33f);
                    aim=axle+new Vector3(side*.71f,.38f,-.42f);
                    fov=77;
                }
                break;
            default:
                eye=new Vector3(0,carClass==CarClass.MonsterTruck?15.6f:truck?12.4f:10.6f,1);
                aim=Vector3.Zero;
                fov=51;
                break;
        }
        camera.SetPerspective(fov,.045f,3000);
        camera.LookAtFromPosition(model.ToGlobal(eye),model.ToGlobal(aim),model.Basis.Y);
    }
    // One continuous shot per stop. Time comes from the same clock as the
    // hands and wheels, so pausing or seeking a pose cannot advance the pan.
    readonly record struct PitLens(Vector3 Eye,Vector3 Aim,float Fov);
    static PitLens ServiceLens(CarClass type,int side,int take,float duration,float remaining)
    {
        float routine=PitService.RoutineSeconds(type);
        float elapsed=duration-remaining;
        float phase=Mathf.SmoothStep(0,duration,elapsed);
        float exchange=Mathf.SmoothStep(0,.35f*routine,elapsed)*(1-Mathf.SmoothStep(.43f*routine,.76f*routine,elapsed));
        float work=Mathf.SmoothStep(0,.34f*routine,elapsed)*Mathf.SmoothStep(0,.28f*routine,remaining);
        float repair=Mathf.SmoothStep(.42f*routine,.77f*routine,elapsed)*Mathf.SmoothStep(0,.3f*routine,remaining)
            *Mathf.SmoothStep(0,2,duration-routine);
        // Keep the lens on the lane side. The first shot passes the front
        // jack, the second tracks low from the rear and the third descends
        // from the crane to see both crews during the exchange.
        var (scale,height,lead)=type switch
        {
            CarClass.Formula=>(1.05f,0f,.45f),
            CarClass.GT=>(1.05f,.24f,.06f),
            CarClass.Truck=>(1.21f,.54f,.38f),
            CarClass.MonsterTruck=>(1.49f,1.18f,.31f),
            CarClass.StadiumTruck=>(1.13f,.39f,.08f),
            CarClass.ClioCup or CarClass.FunCup=>(1.01f,.31f,-.37f),
            _=>(1.05f,.14f,-.16f)
        };
        var (reach,rise,along,focus)=take switch
        {
            1=>(8.75f-.25f*work,3.55f-.48f*exchange,5.75f-11.9f*phase,1.1f-1.96f*phase+.61f*exchange),
            2=>(7.2f+.65f*work,7.9f-3.8f*work,3.3f-9.4f*phase-1.86f*exchange,.8f-1.78f*phase-.54f*exchange),
            _=>(8.15f-.16f*work,4.24f+.29f*exchange,-6.47f+12.1f*phase,-1.13f+2.01f*phase-.44f*exchange)
        };
        var eye=new Vector3(-side*reach,rise+height,along-lead)*scale;
        var aim=new Vector3(-side*(.25f+.78f*work),.62f+height*.56f,focus-lead*.5f-1.2f*repair);
        return new(eye,aim,46+4*work+2*repair+(take==1?3:0));
    }

    void FramePitLens(PitLens lens,RaceCar body)
    {
        camera.SetPerspective(lens.Fov,.12f,3000);
        camera.LookAtFromPosition(body.ToGlobal(lens.Eye),body.ToGlobal(lens.Aim),body.Basis.Y);
    }

    void PanService(PitService work,float remaining)=>
        FramePitLens(ServiceLens(carClass,layout.PitSide,model.ServiceVariation,work.Duration,remaining),model);

    // Only the TV director sees the approach and pull-away. Other driving
    // views retain control until lock and return immediately on release.
    bool PitTransit()
    {
        bool entry=race.ArrivingAtPit;
        if(!entry && (!pitDeparture || releaseTick<0 || runTick-releaseTick is <0 or >216)) return false;
        float distance=V.Distance(race.Position,race.Bay.Position);
        if(distance>(entry?52:22)) return false;
        // Give the approaching car room to travel into the shot. Ease back
        // to the exact opening service pose as the car settles on its marks.
        float blend=Mathf.SmoothStep(0,entry?30:14,distance);
        int take=entry?model.ServiceVariation:(race.CompletedStops+2)%3;
        float duration=PitService.RoutineSeconds(carClass);
        var lens=ServiceLens(carClass,layout.PitSide,take,duration,entry?duration:0);
        var track=entry?new Vector3(-layout.PitSide*10.4f,6.6f,-11):new Vector3(-layout.PitSide*8.6f,4.6f,7);
        var aim=entry?new Vector3(0,.8f,-6):new Vector3(0,.8f,-2.5f);
        FramePitLens(new(lens.Eye.Lerp(track,blend),lens.Aim.Lerp(aim,blend),lens.Fov+(entry?12:5)*blend),model);
        return true;
    }

    void FrameCircuit(float lift=32)
    {
        var (low,high)=Bounds(layout);
        float scale=Math.Min((Size.X-520)/(high.X-low.X+70),(Size.Y-266)/(high.Y-low.Y+130));
        camera.SetOrthogonal(Size.Y/scale,1,6500);
        camera.Position=World((low+high)*.5f+new V(0,lift/scale),2000);
        camera.Rotation=new Vector3(-Mathf.Pi/2,0,0);
    }

    void FollowCar(float dt)
    {
        if(race.ServiceRemaining<=0)
        {
            if(activeStop>=0 && race.CompletedStops>activeStop)
            {
                releaseTick=runTick;
                pitDeparture=beforeService==Chase.Director && serviceView==PitView.Wide;
            }
            activeStop=-1;
            serviceView=null;
            if(beforeService is { } restore)
            {
                beforeService=null;
                angle=restore;
                if(angle!=Chase.Director) sound.ResetBroadcastSound();
                route.Visible=CurrentGuide;
                ResetDirector();
                playtest?.Write("camera","Pit TV ended · "+angle);
            }
        }
        else
        {
            model.CabinView(false);
            // Only a locked service cuts to TV. Keep the driver's view
            // through the entry, and do not alter ownership or controls.
            if(activeStop!=race.CompletedStops)
            {
                activeStop=race.CompletedStops;
                releaseTick=-1;
                pitDeparture=false;
                if(!hudHidden) controlsTime=Math.Max(controlsTime,3.2f);
                beforeService=angle;
                angle=Chase.Director;
                route.Visible=CurrentGuide;
                serviceView=PitView.Wide;
                tvShot=TvShot.Pit;
                tvFocusPhase=0;
                playtest?.Write("camera","Pit TV · from "+beforeService);
            }
            if(serviceView is { } view)
            {
                tvAge=race.LastService.Duration-race.ServiceRemaining;
                FrameService(view,race.LastService,race.ServiceRemaining);
                return;
            }
        }
        model.CabinView(angle==Chase.Onboard);
        if(angle==Chase.Onboard)
        {
            model.MountLens(camera,reduceOnboardMotion?default:RaceCar.MountLoad(latG,longG,altitude));
            return;
        }
        if (angle==Chase.Director) { if(!PitTransit()) DirectCar(dt); return; }
        if (angle==Chase.Circuit) { FrameCircuit(); return; }
        V f=V.Lerp(facing,race.Forward,dt<=0?1:1-MathF.Exp(-10*dt));
        facing=f.LengthSquared()<.0001f ? race.Forward : V.Normalize(f);
        // Widen the lens over each car's own useful speed range. Damping keeps
        // downshifts, kerbs and hard braking from jolting the horizon.
        float speed=Mathf.SmoothStep(4,Vehicle.For(carClass).TopSpeed*.89f,race.Speed);
        chaseSpeed=Mathf.Lerp(chaseSpeed,speed,dt<=0?1:1-MathF.Exp(-5*dt));
        if (angle==Chase.Aerial)
        {
            camera.SetOrthogonal(72+chaseSpeed*26,.8f,1800);
            var focus=World(race.Position+facing*(8+chaseSpeed*7),model.Position.Y);
            camera.LookAtFromPosition(focus+Vector3.Up*160,focus,World(facing));
        }
        else
        {
            var (distance,rise,aim)=carClass switch
            {
                CarClass.MonsterTruck=>(11.8f,5.76f,.48f),
                CarClass.StadiumTruck=>(9.2f,4.19f,.11f),
                CarClass.Truck=>(10.5f,4.48f,-.15f),
                CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup=>(7.8f,3.5f,-.29f),
                _=>(8.4f,3.26f,-.51f)
            };
            // Climb with a jump while keeping some landing area in sight.
            float lift=carClass is CarClass.MonsterTruck or CarClass.StadiumTruck?race.Lift:0;
            camera.SetPerspective(59+chaseSpeed*17,.24f,4000);
            var eye=race.Position-facing*(distance-.74f*chaseSpeed);
            var look=race.Position+facing*(6+3*chaseSpeed)+race.Forward*3;
            float height=rise-.64f*chaseSpeed+lift;
            int road=VehicleRoadIndex;
            camera.LookAtFromPosition(World(eye,DrivingHeight(eye,road)+height),
                World(look,DrivingHeight(look,road)+aim+.53f*lift));
        }
    }
}

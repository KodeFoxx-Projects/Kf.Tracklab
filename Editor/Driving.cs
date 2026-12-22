using Godot;
using System;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    enum Chase { Chase, Aerial, Circuit, Director }
    static readonly string[] CarNames = { "Formula", "GT", "Truck", "Clio Cup", "M2 CS" };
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
    float accumulator;
    V facing;
    float altitude;
    const float StepTime=1f/120;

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
        if(previewCar==null)
        {
            previewCar=new RaceCar();
            showroom.AddChild(previewCar);
        }
        previewCar.Setup(type,Variant,femaleDriver);
        previewCar.SetCompound(SelectedCompound);
        ApplyPaint(previewCar);
        AimShowroom();
        SyncPaint();
        QueueRedraw();
    }
    void PrepareRace()
    {
        if (!track.Closed || layout.Length<10) { Notify("Close the circuit before starting a hotlap"); return; }
        if (layout.Intersects) { Notify("Resolve the road or pit overlap before driving"); return; }
        if (layout.Pit.Length<2) { Notify("Give the pit lane a straight of at least 72 m"); return; }
        autopilot=true;
        Open(Dialog.Setup);
        inspectDriver=false;
        showroomYaw=.85f; showroomPitch=.40f;
        ShowCar(carClass);
    }
    void StartSession()
    {
        var plan=dialog==Dialog.StartReview?hotlapPlan:null;
        float water=plan?.Water??wetness;
        var set=plan==null?SelectedCompound:plan.Manual??SuggestedAt(water);
        if(practice==null && !Vehicle.CanLaunch(layout,carClass,program,set,water))
        {
            Notify("Pit lane too steep. Flatten the pit straight or choose another car.");
            return;
        }
        ulong sessionStart=Time.GetTicksUsec();
        frameTimings.NewSession();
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
        race=practice?.Race??new HotLap(track,layout,guide!,carClass,program){AutoDrive=autopilot, ExternalRecovery=true,MechanicalTrouble=mechanicalTrouble};
        if(practice==null && !race.ConfigureTyres(set,water))
            throw new InvalidOperationException("Cannot fit selected tyres at session start");
        ulong prepared=Time.GetTicksUsec();
        StartSurface();
        if(plan is { Variable:true }) StartPlannedWeather(plan);
        ulong surfaceReady=Time.GetTicksUsec();
        ResetStrategy();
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
        AddChild(model);
        model.Setup(carClass,Variant,femaleDriver);
        model.SetCompound(race.Compound);
        model.DebrisHeight=world.HeightAt;
        ApplyPaint(model);
        multiplier=1; accumulator=0; stamping=false; mark=0;
        confirmTakeoverUntil=0;
        rubber.Multimesh.VisibleInstanceCount=0;
        ulong carReady=Time.GetTicksUsec();
        WarmRadio();
        ulong voicesReady=Time.GetTicksUsec();
        sound.Start(carClass);
        ulong soundReady=Time.GetTicksUsec();
        facing=race.Forward;
        altitude=-.1f;
        PauseRace(false);
        UpdateVehicle(0);
        details.WarmVenueMaterials();
        FollowCar(0);
        LogStint();
        if(!BeginCircuitFlyover()) StartControl();
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"session setupMs={(prepared-sessionStart)*.001:F2} surfaceMs={(surfaceReady-prepared)*.001:F2} recordsMs={(recordsReady-surfaceReady)*.001:F2} telemetryMs={(telemetryReady-recordsReady)*.001:F2} sceneMs={(carReady-telemetryReady)*.001:F2} voicesMs={(voicesReady-carReady)*.001:F2} audioMs={(soundReady-voicesReady)*.001:F2} controlMs={(Time.GetTicksUsec()-soundReady)*.001:F2}"));
        store.Log($"Started {carClass} / {program} / {(autopilot?"AI":"manual")} / {track.Name}");
    }
    void EndSession()
    {
        FinishRaceSave();
        CancelCircuitFlyover();
        confirmCrash=false;
        string result=changingWeather?"weather practice · untimed":$"fastest {TimeLabel(race.BestLap)}";
        store.Log($"Finished {carClass} / lap {(backInPit?lastRacingLap:race.Lap)} / {result}", "end");
        if(practice==null) WriteRecords();
        CloseGhost();
        EndTelemetry();
        practice=null;
        if(guide!=null && displayedLine!=guide.Positions) DrawRoute(guide.Positions);
        ClearRecovery();
        ResetRadio();
        SetWeather(0);
        world.ClearTrackWater();
        changingWeather=clearingSky=false;
        model.QueueFree();
        sound.Stop();
        details.ResetEquipment();
        deskOpen=false;
        StopBroadcast();
        rubber.Multimesh.VisibleInstanceCount=0;
        route.Visible=showGuide;
        view=returnView;
        UpdateCamera();
        QueueRedraw();
    }
    void PauseRace(bool value)
    {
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
                sessionTimes.Pause();
                sessionMap?.ResetCursor();
            }
            pauseHelp=false;
            weatherChoice=-1;
            forecastOpen=false;
            playtest?.Write("event", value ? "Paused" : "Resumed");
            nextDriverCheck = Time.GetTicksMsec()+15000;
        }
        // A fresh start and every resume need a new neutral sample before
        // a pedal held in a menu can take the wheel from the AI.
        if(!value) confirmCrash=pitPanel=padArmed=false;
        racePaused=value;
        if(!value) controlsTime=Math.Max(controlsTime,3.5f);
        sound.Silence(value||muted);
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
            Notify(race.AutoDrive?"AI driving  ·  1×":"You are driving  ·  1×");
            if(DriverOnRadio && messagePriority<2 && pendingMarshal.Length==0 && !race.PitRequested)
            {
                ResetRadio();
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
        if(practice!=null || recordRace || tvTest || !CurrentGuide || displayedLine==race.DrivingLine) return;
        ulong started=Time.GetTicksUsec();
        DrawRoute(race.DrivingLine);
        frameTimings.First(FrameEvent.Guide);
        frameTimings.Current.Guide+=Time.GetTicksUsec()-started;
    }

    void CameraMode(Chase mode)
    {
        // A direct driving-camera request supersedes the TV cut. The
        // temporary pit lenses below never change the return view.
        serviceView=null;
        beforeService=null;
        angle=mode;
        if(mode!=Chase.Director) sound.ResetBroadcastSound();
        playtest?.Write("camera",DrivingContext());
        route.Visible=CurrentGuide;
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
        sound.Silence(muted||racePaused);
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
        sound.CancelPitAudio();
        ResetTelemetryLap(); race.ResetCar(); stamping=false; ResetDirector();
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
        multiplier=multiplier>=8?1:multiplier*2;
    }
    void RaceInput(InputEventKey key,bool fromPad=false)
    {
        if(practice!=null)
        {
            if(racePaused) { if(key.Keycode==Key.Escape) PauseRace(false); return; }
            PracticeInput(key.Keycode);
            return;
        }
        if (confirmCrash) { if(key.Keycode==Key.Escape) CancelCrash(); return; }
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
            int direction=key.Keycode==Key.Left?-1:1;
            if(key.ShiftPressed) sessionMap?.Scrub(direction*(sessionMap.ShowLesson?1f/CornerPass.Steps:.001f));
            else sessionMap?.Step(direction,coach);
            QueueRedraw();
            return;
        }
        if (race.StagingCrash && key.Keycode is not (Key.Escape or Key.C or Key.V or Key.H or Key.M)) return;
        if (!racePaused && (inRecovery || race.NeedsRecovery)) { RecoveryInput(key.Keycode); return; }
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
                SelectRaceCamera((ActiveRaceCamera+1)%4);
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
        if(racePaused) { PollPausedLessons(); return; }
        if(practice is {Finished:true})
        {
            RadioFrame((float)delta);
            QueueRedraw();
            return;
        }
        controlsTime=Math.Max(0,controlsTime-(float)delta);
        float dt=(float)Math.Min(delta,.1);
        if (inRecovery) { TickRecovery(dt); return; }
        float steer=KeyAxis(Key.D,Key.Right)-KeyAxis(Key.A,Key.Left);
        float throttle=KeyAxis(Key.W,Key.Up), brake=Math.Max(KeyAxis(Key.S,Key.Down),Input.IsKeyPressed(Key.Space)?1:0);
        race.GamepadDriving=false;
        if (selectedPad>=0 && !tvTest && !isolated && !recordRace && !race.StagingCrash && !race.NeedsRecovery && !mixOpen)
            DriveWithPad(CalibratedValues(Input.GetJoyAxis(selectedPad,JoyAxis.LeftX),RawTriggers()),ref steer,ref throttle,ref brake);
        if (recordIncident && !race.AutoDrive)
        {
            // Repeatable high-speed run-off demonstration, only in the isolated movie profile.
            steer=0;
            throttle=1;
            brake=0;
        }
        accumulator+=dt*multiplier;
        int previous=race.Lap;
        TyreContact peaks=default;
        bool stepped=false;
        while(accumulator>=StepTime)
        {
            var oldPosition=race.Position;
            if(practice==null && !race.NeedsRecovery) SampleReplay();
            int lapBeforeStep=race.Lap;
            bool validBeforeStep=race.LapValid;
            if(changingWeather) AdvanceSky();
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
                ControlStep(oldPosition);
            }
            if(race.NeedsRecovery) CaptureCoast();
            var contact=race.Tyres;
            peaks=peaks.Peak(contact);
            stepped=true;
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
            accumulator-=StepTime;
            if(practice is {Finished:true}) { FinishDrill(); break; }
        }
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
        if (!stepped) peaks=race.Tyres;
        if (!muted)
        {
            float crowd=details.CrowdGain(race.Position);
            sound.Follow(race,dt,crowd,peaks);
            bool tv=angle==Chase.Director;
            float enclosure=tv ? Surroundings(crowd) : 0;
            sound.BroadcastSound(race,camera,model.Position,dt*multiplier,tv,enclosure);
            sound.FollowStands(details,camera,tv,dt);
        }
        else sound.FollowPitAudio(race,muted:true);
        ObserveTyres(peaks);
        if (practice==null && race.NeedsRecovery && race.Flag==TrackFlag.Red && race.Speed<.15f) BeginRecovery();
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
        PlaceCar(model,race.Position,race.Forward,altitude);
        model.Animate(dt*race.Speed*(race.Gear<0?-1:1),race.Steering*.39f,race.Brake>.1f);
        model.ApplyRecordedSpin(model.WheelAngles(race),default,0);
        model.BrakeHeat(dt,race.Gear<0?0:race.Brake,race.Speed);
        model.ServiceVariation=race.CompletedStops%3;
        if(race.ArrivingAtPit && V.DistanceSquared(race.Position,race.Bay.Position)<80*80)
        {
            var bay=race.Bay;
            var parked=new Transform3D(Basis.FromEuler(RoadRotation(bay.Position,bay.Forward)),
                World(bay.Position,world.HeightAt(bay.Position)-.10f));
            model.StageService(parked,layout.PitSide,quality==0,race.NextCompound);
        }
        else model.ServicePose(race.LastService,race.ServiceRemaining,layout.PitSide,quality==0);
    }
    void PlaceCar(RaceCar body,V position,V direction,float offset=0)
    {
        body.Position=World(position,world.HeightAt(position)+offset);
        body.Rotation=RoadRotation(position,direction);
    }
    Vector3 RoadRotation(V position,V direction)
    {
        float rise=world.HeightAt(position+direction*1.6f)-world.HeightAt(position-direction*1.6f);
        V right=SurfaceMap.Right(direction);
        float crossfall=world.HeightAt(position+right)-world.HeightAt(position-right);
        return new Vector3(MathF.Atan2(rise,3.2f),MathF.Atan2(-direction.X,-direction.Y),MathF.Atan2(crossfall,2));
    }
    float chaseSpeed;
    Chase? beforeService;
    enum PitView { Wide, Wheel, Onboard, Overhead }
    static readonly string[] PitViews=["TV pan","Wheel","Onboard","Overhead"];
    PitView? serviceView;
    int releaseTick=-1,activeStop=-1;
    int ActiveRaceCamera=>race.ServiceRemaining<=0?(int)angle:
        serviceView.HasValue?(int)serviceView.Value:-1;

    // The driving camera belongs to the rest of the lap. Temporary service
    // choices must not change its selection or steal it after a restart.
    void SelectRaceCamera(int index)
    {
        if(race.ServiceRemaining<=0) { CameraMode((Chase)index); return; }
        serviceView=(PitView)index;
        playtest?.Write("camera","Pit "+serviceView);
        FollowCar(0);
        QueueRedraw();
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
                var hub=model.ServiceWheel(side);
                // Look forwards from the sill, between the two wheel teams.
                eye=hub+new Vector3(side*(truck?.69f:.58f),truck?.4f:.34f,truck?1.44f:1.26f);
                aim=hub+new Vector3(side*.48f,.11f,0);
                fov=61;
                break;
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
                    eye=new Vector3(side*(truck?1.06f:.72f),model.DriverHead.Y+(truck?.68f:.42f),
                        model.DriverHead.Z-.33f);
                    aim=axle+new Vector3(side*.71f,.38f,-.42f);
                    fov=77;
                }
                break;
            default:
                eye=new Vector3(0,truck?12.4f:10.6f,1);
                aim=Vector3.Zero;
                fov=51;
                break;
        }
        camera.SetPerspective(fov,.045f,3000);
        camera.LookAtFromPosition(model.ToGlobal(eye),model.ToGlobal(aim),model.Basis.Y);
    }
    // Keep the lens on the lane side. Follow the front axle into the
    // change, pan towards the rear, then widen to show the release.
    void PanService(PitService work,float remaining)
    {
        float u=1-Math.Clamp(remaining/work.Duration,0,1);
        int take=model.ServiceVariation;
        float pan=Mathf.SmoothStep(0,1,take==1?1-u:u);
        float exchange=Mathf.Sin(MathF.PI*pan);
        float size=carClass switch { CarClass.Formula=>1.04f, CarClass.Truck=>1.22f, _=>1.16f };
        var eye=new Vector3(-layout.PitSide*(6.35f-.48f*exchange),4.15f+1.18f*exchange+(take==2?2.45f:0),
            Mathf.Lerp(-5.65f,5.95f,pan))*size;
        var aim=new Vector3(-layout.PitSide*.35f,.48f,Mathf.Lerp(-.86f,.72f,pan));
        camera.SetPerspective(48+3*exchange,.12f,3000);
        camera.LookAtFromPosition(model.ToGlobal(eye),model.ToGlobal(aim),model.Basis.Y);
    }

    void FollowCar(float dt)
    {
        if(race.ServiceRemaining<=0)
        {
            if(activeStop>=0 && race.CompletedStops>activeStop) releaseTick=runTick;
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
            // Only a locked service cuts to TV. Keep the driver's view
            // through the entry, and do not alter ownership or controls.
            if(activeStop!=race.CompletedStops)
            {
                activeStop=race.CompletedStops;
                releaseTick=-1;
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
        if (angle==Chase.Director) { DirectCar(dt); return; }
        if (angle==Chase.Circuit)
        {
            var (low,high)=Bounds(layout);
            float scale=Math.Min((Size.X-520)/(high.X-low.X+70),(Size.Y-266)/(high.Y-low.Y+130));
            camera.SetOrthogonal(Size.Y/scale,1,6500);
            camera.Position=World((low+high)*.5f+new V(0,32/scale),2000);
            camera.Rotation=new Vector3(-Mathf.Pi/2,0,0);
            return;
        }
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
            bool truck=carClass==CarClass.Truck;
            bool cup=carClass is CarClass.ClioCup or CarClass.M2CS;
            camera.SetPerspective(59+chaseSpeed*17,.24f,4000);
            var eye=race.Position-facing*((truck?10.5f:cup?7.8f:8.4f)-.74f*chaseSpeed);
            var look=race.Position+facing*(6+3*chaseSpeed)+race.Forward*3;
            float height=(truck?4.48f:cup?3.5f:3.26f)-.64f*chaseSpeed;
            camera.LookAtFromPosition(World(eye,world.HeightAt(eye)+height),
                World(look,world.HeightAt(look)+(truck?-.15f:cup?-.29f:-.51f)));
        }
    }
}

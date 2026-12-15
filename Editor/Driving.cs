using Godot;
using System;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    enum Chase { Chase, Aerial, Circuit, Director }
    static readonly string[] CarNames = { "Formula", "GT", "Truck" };
    Garage garage=null!;
    static readonly string[] PlanNames = { "Long run", "Push lap", "Qualifying" };
    readonly TrackAudio sound = new();
    readonly SubViewport showroom = new();
    RaceCar? previewCar;
    RaceCar model=null!;
    HotLap race=null!;
    CarClass carClass;
    RunPlan program=RunPlan.Push;
    Chase angle;
    View returnView;
    bool autopilot=true, racePaused, muted;
    int multiplier=1;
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
        if(carClass!=type) { carClass=type; SavePreferences(); }
        previewCar?.QueueFree();
        previewCar=new RaceCar();
        showroom.AddChild(previewCar);
        previewCar.Setup(type,Variant);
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
        if(!Vehicle.CanLaunch(layout,carClass,program))
        {
            Notify("Pit lane too steep. Flatten the pit straight or choose another car.");
            return;
        }
        if (guide==null) BuildLine();
        returnView=view==View.Lap?beforeLap:view;
        Open(Dialog.None);
        race=new HotLap(track,layout,guide!,carClass,program){AutoDrive=autopilot, ExternalRecovery=true};
        ReadRecords();
        view=View.Race;
        MixAmbience(0);
        SetBroadcast(broadcast);
        ResetDirector();
        controlsTime=6; hudHidden=false;
        BuildRaceMap();
        angle=Chase.Chase;
        route.Visible=CurrentGuide;
        model=new RaceCar();
        AddChild(model);
        model.Setup(carClass,Variant);
        model.DebrisHeight=world.HeightAt;
        ApplyPaint(model);
        multiplier=1; accumulator=0; stamping=false; mark=0;
        rubber.Multimesh.VisibleInstanceCount=0;
        sound.Start(carClass);
        facing=race.Forward;
        altitude=-.1f;
        PauseRace(false);
        UpdateVehicle(0);
        FollowCar(0);
        LogStint();
        StartControl();
        store.Log($"Started {carClass} / {program} / {(autopilot?"AI":"manual")} / {track.Name}");
    }
    void EndSession()
    {
        confirmCrash=false;
        store.Log($"Finished {carClass} / lap {race.Lap} / fastest {TimeLabel(race.BestLap)}", "end");
        WriteRecords();
        ClearRecovery();
        ResetRadio();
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
        if (racePaused != value)
        {
            playtest?.Write("event", value ? "Paused" : "Resumed");
            nextDriverCheck = Time.GetTicksMsec()+15000;
        }
        if(!value) confirmCrash=false;
        racePaused=value;
        if(!value) controlsTime=Math.Max(controlsTime,3.5f);
        sound.Silence(value||muted);
        QueueRedraw();
    }
    void SwitchDriver()
    {
        if(race.AutoDrive && race.Order!=PaceOrder.Plan) race.SetPaceOrder(PaceOrder.Plan);
        race.AutoDrive=autopilot=!race.AutoDrive;
        multiplier=1;
        nextDriverCheck = Time.GetTicksMsec()+15000;
        playtest?.Write("driver",DrivingContext());
        QueueRedraw();
    }
    void CameraMode(Chase mode)
    {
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
        SavePreferences();
        QueueRedraw();
    }
    void RecoverCar()
    {
        if (race.NeedsRecovery || inRecovery) { FinishTow(true); return; }
        ResetRadio();
        ClearRecovery();
        playtest?.Write("pit", "Reset to box · "+DrivingContext());
        race.ResetCar(); stamping=false; ResetDirector();
        model.Repair();
        damage=mistakes=lamps=0;
        lastFlag=TrackFlag.None;
        pitCalled=false;
        latG=longG=previewTime=0;
        phaseBefore=race.Phase;
        Radio("Back in the box. Car ready.","ready");
        facing=race.Forward;
        UpdateVehicle(0); FollowCar(0);
        QueueRedraw();
    }
    void FastForward()
    {
        if (race.AutoDrive) multiplier=multiplier>=8?1:multiplier*2;
    }
    void RaceInput(InputEventKey key)
    {
        if (confirmCrash) { if(key.Keycode==Key.Escape) CancelCrash(); return; }
        if (race.StagingCrash && key.Keycode is not (Key.Escape or Key.C or Key.V or Key.H or Key.M)) return;
        if (!racePaused && (inRecovery || race.NeedsRecovery)) { RecoveryInput(key.Keycode); return; }
        switch(key.Keycode)
        {
            case Key.Up: case Key.Left: case Key.Right: case Key.Down: case Key.Space:
            case Key.A: case Key.S: case Key.D: case Key.W:
                if (!racePaused && race.AutoDrive) SwitchDriver();
                break;
            case Key.Key1: case Key.Kp1: GiveOrder(PaceOrder.Plan); break;
            case Key.Key2: case Key.Kp2: GiveOrder(PaceOrder.Conserve); break;
            case Key.Key3: case Key.Kp3: GiveOrder(PaceOrder.Push); break;
            case Key.Key4: case Key.Kp4: GiveOrder(PaceOrder.Qualifying); break;
            case Key.Escape: PauseRace(!racePaused); break;
            case Key.C: CameraMode((Chase)(((int)angle+1)%4)); controlsTime=2.2f; break;
            case Key.V: NextBroadcast(); break;
            case Key.H: ToggleHud(); break;
            case Key.B: ToggleGuide(); break;
            case Key.M: SoundToggle(); break;
            case Key.P: Box(); break;
            case Key.X: if(!racePaused) FinishThisLap(); break;
            case Key.R: RecoverCar(); break;
            case Key.F: FastForward(); break;
            case Key.Tab: SwitchDriver(); break;
        }
    }
    static float KeyAxis(Key key, Key alternate) => Input.IsKeyPressed(key)||Input.IsKeyPressed(alternate)?1:0;
    void TickSession(double delta)
    {
        if (racePaused) return;
        controlsTime=Math.Max(0,controlsTime-(float)delta);
        float dt=(float)Math.Min(delta,.1);
        if (inRecovery) { TickRecovery(dt); return; }
        float steer=KeyAxis(Key.D,Key.Right)-KeyAxis(Key.A,Key.Left);
        float throttle=KeyAxis(Key.W,Key.Up), brake=Math.Max(KeyAxis(Key.S,Key.Down),Input.IsKeyPressed(Key.Space)?1:0);
        float stick=Input.GetJoyAxis(0,JoyAxis.LeftX);
        if (Math.Abs(stick)>.12f) steer=MathF.CopySign((Math.Abs(stick)-.12f)/.88f,stick);
        throttle=Math.Max(throttle,Input.GetJoyAxis(0,JoyAxis.TriggerRight));
        brake=Math.Max(brake,Input.GetJoyAxis(0,JoyAxis.TriggerLeft));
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
            if(!race.NeedsRecovery) SampleReplay();
            if (race.StagingCrash) race.StepCrash(StepTime);
            else race.Step(StepTime,steer,throttle,brake);
            ControlStep(oldPosition);
            if(race.NeedsRecovery) CaptureCoast();
            var contact=race.Tyres;
            peaks=peaks.Peak(contact);
            stepped=true;
            LeaveMarks(contact);
            if (race.SplitCount!=recordedGates) RecordSplit();
            accumulator-=StepTime;
        }
        if (race.Lap!=previous) WriteRecords();
        ObserveStint(previous);
        UpdateVehicle(dt*multiplier);
        ControlFrame(dt);
        FollowCar(dt*multiplier);
        if (!stepped) peaks=race.Tyres;
        if (!muted)
        {
            float crowd=details.CrowdGain(race.Position);
            sound.Follow(race,dt,crowd,peaks);
            bool tv=angle==Chase.Director;
            float enclosure=tv ? Surroundings(crowd) : 0;
            sound.BroadcastSound(race,camera,model.Position,dt*multiplier,tv,enclosure);
        }
        ObserveTyres(peaks);
        if (race.NeedsRecovery && race.Flag==TrackFlag.Red && race.Speed<.15f) BeginRecovery();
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
        model.BrakeHeat(dt,race.Gear<0?0:race.Brake,race.Speed);
    }
    void PlaceCar(RaceCar body,V position,V direction,float offset=0)
    {
        float rise=world.HeightAt(position+direction*1.6f)-world.HeightAt(position-direction*1.6f);
        body.Position=World(position,world.HeightAt(position)+offset);
        body.Rotation=new Vector3(MathF.Atan2(rise,3.2f),MathF.Atan2(-direction.X,-direction.Y),0);
    }
    void FollowCar(float dt)
    {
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
        if (angle==Chase.Aerial)
        {
            camera.SetOrthogonal(84+race.Speed*.53f,.8f,1800);
            var focus=World(race.Position+facing*12,model.Position.Y);
            camera.LookAtFromPosition(focus+Vector3.Up*160,focus,World(facing));
        }
        else
        {
            bool truck=carClass==CarClass.Truck;
            camera.SetPerspective(61+Math.Min(race.Speed*.115f,9),.24f,4000);
            var eye=race.Position-facing*(truck?10.7f:8.6f);
            var look=race.Position+facing*6+race.Forward*3;
            camera.LookAtFromPosition(World(eye,world.HeightAt(eye)+(truck?4.65f:3.55f)),
                World(look,world.HeightAt(look)+(truck?-.15f:-.68f)));
        }
    }
}

using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // One short pose history at physics frequency. Replays never step the
    // vehicle, lap clock, learning model, or a second set of timing gates.
    readonly record struct Pose(V Point,V Heading,float Speed,float Steering,float Brake,float Lateral,float Longitudinal,float Height);
    readonly Pose[] historyFrames=new Pose[182];
    readonly Pose[] afterContact=new Pose[84];
    int historyNext,historyCount,coastCount,shotNumber;
    int recoveryShot=-1, recoveryFleet=-1;
    bool inRecovery,backInPit,replayedHit;
    RaceCar? doubleCar;
    RecoveryRig? rig;
    Transform3D wreckAt;
    V incidentPoint,approach,inward;
    float reel,previousTravel;
    const float ContactCut=1.77f,TruckCut=2.58f,LiftCut=4.43f,DriveCut=7.85f,PitCut=9.36f,GarageCut=11.42f;

    Pose LivePose()=>new(race.Position,race.Forward,race.Gear<0?-race.Speed:race.Speed,race.Steering,race.Brake,
        race.LateralG,race.LongitudinalG,altitude);
    void SampleReplay()
    {
        historyFrames[historyNext]=LivePose();
        historyNext=(historyNext+1)%historyFrames.Length;
        historyCount=Math.Min(historyCount+1,historyFrames.Length);
    }
    Pose Sample(int i)=>historyFrames[(historyNext+historyFrames.Length-historyCount+Math.Clamp(i,0,historyCount-1))%historyFrames.Length];

    void CaptureCoast()
    {
        if(coastCount<afterContact.Length) afterContact[coastCount++]=LivePose();
    }

    void BeginRecovery()
    {
        sound.ResetBroadcastSound();
        inRecovery=true; backInPit=replayedHit=false;
        reel=accumulator=previousTravel=0;
        multiplier=1;
        model.Visible=route.Visible=false;
        wreckAt=model.Transform;
        incidentPoint=race.Position;
        var road=SurfaceMap.Project(layout.Road,incidentPoint);
        approach=road.Forward;
        inward=SurfaceMap.Right(approach)*(road.Offset<0?1:-1);
        // Vary the very first call-out too. Use reproducible cuts in captures.
        int seed=(int)layout.Length+7*(int)carClass+layout.Road[road.Index].Segment;
        if(!isolated && !recordIncident) seed+=Random.Shared.Next(65536);
        recoveryShot=recoveryShot<0?seed%4:(recoveryShot+1+seed%3)%4;
        recoveryFleet=recoveryFleet<0?seed%3:(recoveryFleet+1+seed%2)%3;
        shotNumber++;
        doubleCar=new RaceCar { DebrisHeight=world.HeightAt };
        AddChild(doubleCar);
        doubleCar.Setup(carClass,Variant);
        ApplyPaint(doubleCar);
        playtest?.Write("recovery",$"Replay · camera={recoveryShot} fleet={recoveryFleet} frames={historyCount}+{coastCount} · "+DrivingContext());
        ReplayShot(0);
    }
    // SampleReplay records each pre-step pose. Coast frame zero is the
    // result of the impact step, exactly one tick after the last approach pose.
    float ReplayFrame(float seconds)=>ProgressAt(seconds,0,ContactCut)*historyCount
        +ProgressAt(seconds,ContactCut,TruckCut)*Math.Max(0,coastCount-1);

    void ReplayShot(float dt)
    {
        var car=doubleCar!;
        float from=ReplayFrame(reel-dt), to=ReplayFrame(reel);
        float index=Math.Min(to,historyCount-1);
        var a=Sample((int)index);
        var b=Sample((int)index+1);
        float amount=index-(int)index;
        var p=V.Lerp(a.Point,b.Point,amount);
        var f=V.Normalize(V.Lerp(a.Heading,b.Heading,amount));
        if(reel>=ContactCut && coastCount>0)
        {
            float t=Math.Clamp(to-historyCount,0,coastCount-1);
            a=afterContact[(int)t]; b=afterContact[Math.Min((int)t+1,coastCount-1)];
            amount=t-(int)t;
            p=V.Lerp(a.Point,b.Point,amount);
            f=V.Normalize(V.Lerp(a.Heading,b.Heading,amount));
        }
        // Consume every physics interval that this rendered frame spans,
        // including short pedal inputs. Reverse uses the brake as throttle.
        float approachTravel=0,coastTravel=0;
        for(int tick=(int)from+1;tick<=MathF.Ceiling(to);tick++)
        {
            float seconds=(Math.Min(to,tick)-Math.Max(from,tick-1))*StepTime;
            var pose=tick<historyCount || coastCount==0 ? Sample(tick) : afterContact[tick-historyCount];
            if(tick<=historyCount) approachTravel+=seconds*pose.Speed;
            else coastTravel+=seconds*pose.Speed;
            car.BrakeHeat(seconds,pose.Speed<0?0:pose.Brake,Math.Abs(pose.Speed));
        }
        float steering=Mathf.Lerp(a.Steering,b.Steering,amount);
        float brake=Mathf.Lerp(a.Brake,b.Brake,amount);
        if(!replayedHit && reel>=ContactCut && coastCount>0)
        {
            replayedHit=true;
            var hit=afterContact[0];
            PlaceCar(car,hit.Point,hit.Heading,hit.Height);
            car.Animate(approachTravel,hit.Steering*.39f,hit.Brake>.1f);
            DamageBody(car);
            if(!muted) sound.Impact(true,race.ImpactSpeed,HitWheel);
        }
        PlaceCar(car,p,f,Mathf.Lerp(a.Height,b.Height,amount));
        car.Animate(replayedHit?coastTravel:approachTravel,steering*.39f,brake>.1f);
        car.PoseDriver(steering,a.Lateral,a.Longitudinal,(to-from)*StepTime);
        if(replayedHit) car.TickDebris((to-Math.Max(from,historyCount))*StepTime);
        float arc=reel/TruckCut;
        var tangent=SurfaceMap.Project(layout.Road,p);
        var side=SurfaceMap.Right(tangent.Forward)*Math.Sign(V.Dot(inward,SurfaceMap.Right(approach)));
        // Keep the lens over the track, on the safe side of the barrier.
        var (across,along,h,fov)=recoveryShot switch
        {
            1=>(11f,-6+arc*14,9-arc*5,33f),               // crane descending
            2=>(5+arc*6,-12+arc*6,3.8f+arc*3,35f),       // trailing dolly
            3=>(8-arc*4,7-arc*11,15-arc*5,30f),          // high crossing
            _=>(7.4f,8-arc*12,2.45f+arc,37f)             // trackside pass
        };
        V eye=p+side*across+tangent.Forward*along;
        bool truck=carClass==CarClass.Truck;
        var target=car.Position+Vector3.Up*(truck?1.26f:.66f);
        Shot(World(eye,Math.Max(world.HeightAt(eye),car.Position.Y)+h),target,truck?fov+6:fov);
    }
    void Shot(Vector3 eye,Vector3 target,float fov)
    {
        // A small push through the middle of each shot. The pass and the
        // overhead opening views have their own lens movement.
        if(inRecovery)
        {
            float tighten=Mathf.SmoothStep(.68f,1.3f,RecoveryAperture());
            fov*=1.02f-.067f*tighten;
        }
        camera.SetPerspective(fov,.17f,4100);
        camera.LookAtFromPosition(eye,target);
        float clock=home?opening:reel;
        camera.RotateObjectLocal(Vector3.Up,.00072f*MathF.Sin(clock*3.1f));
        camera.RotateObjectLocal(Vector3.Right,.00054f*MathF.Sin(clock*4.3f));
    }
    static float ProgressAt(float t,float from,float to)=>Math.Clamp((t-from)/(to-from),0,1);
    void SetupRig()
    {
        sound.ShutDownWreck();
        doubleCar?.QueueFree(); doubleCar=null;
        model.ClearDebris(); model.Visible=true;
        rig=new RecoveryRig{Fleet=Math.Max(0,recoveryFleet)};
        AddChild(rig);
        playtest?.Write("recovery","Flatbed dispatched · fleet="+rig.Fleet);
    }
    void TruckPose(V p,V f,float offset=0)
    {
        float rise=world.HeightAt(p+f*2.7f)-world.HeightAt(p-f*2.7f);
        rig!.Position=World(p,world.HeightAt(p)+offset);
        rig.Rotation=new(MathF.Atan2(rise,5.4f),MathF.Atan2(-f.X,-f.Y),0);
    }
    Transform3D OnDeck()=>rig!.Transform*new Transform3D(Basis.Identity,new Vector3(0,RecoveryRig.Deck,1.25f));

    void TowShot(float dt)
    {
        if(rig==null) SetupRig();
        bool truck=carClass==CarClass.Truck;
        bool high=recoveryShot is 1 or 3;
        float approachT=ProgressAt(reel,TruckCut,LiftCut);
        float lift=ProgressAt(reel,LiftCut,DriveCut);
        float exit=ProgressAt(reel,DriveCut,PitCut);
        float distance=14+recoveryFleet*2;
        float travel=distance*(1-MathF.Pow(1-approachT,2))+10*exit*exit;
        float step=travel-previousTravel;
        previousTravel=travel;
        var park=incidentPoint+inward*(truck?5.5f:4.85f)+approach*1.25f;
        float curve=(1-approachT)*(1-approachT);
        float bend=recoveryFleet switch { 1=>1.35f, 2=>2.45f, _=>0f };
        TruckPose(park+approach*(travel-distance)+inward*(bend*curve*curve),
            V.Normalize(approach-inward*(2*bend*curve/distance)));
        var deck=OnDeck();
        float raise=Mathf.SmoothStep(0,.35f,lift);
        float slide=Mathf.SmoothStep(.25f+recoveryFleet*.024f,.76f,lift);
        float lower=Mathf.SmoothStep(.7f,.97f,lift);
        var transform=wreckAt.InterpolateWith(deck,slide);
        float height=Math.Max(wreckAt.Origin.Y,deck.Origin.Y)+(truck?1.42f:1.04f)+.17f*recoveryFleet;
        var point=transform.Origin;
        point-=World(approach)*(.32f*recoveryFleet*MathF.Sin(slide*Mathf.Pi));
        point.Y=Mathf.Lerp(Mathf.Lerp(wreckAt.Origin.Y,height,raise),deck.Origin.Y,lower);
        transform.Origin=point;
        float sway=MathF.Sin(lift*Mathf.Tau*2)*.036f*raise*(1-lower);
        transform.Basis=transform.Basis.Rotated(World(approach),sway);
        model.Transform=transform;
        float sling=truck?3.58f:2.4f;
        var hook=lift>0 && lift<.997f ? rig!.ToLocal(point+Vector3.Up*(sling+.31f)):Vector3.Zero;
        rig!.Animate(dt,step,hook,carHalfWidth*.93f,carHalfLength*.60f,sling,rig.Transform.AffineInverse()*transform);
        model.BrakeHeat(dt,0,0);
        if(!muted) sound.TowEngine(Math.Max(0,step/Math.Max(.001f,dt)),true);
        sound.CraneMotion(lift,muted);
        var centre=World(incidentPoint+inward*2.6f,point.Y);
        if(reel<LiftCut)
        {
            float along=recoveryShot==2?-16+approachT*6:high?9:10;
            var lens=centre+World(approach*along+inward*(8-approachT*3),high?9.5f:4.15f);
            Shot(lens,centre+World(-approach*(1-approachT)*7,1.27f),48);
        }
        else if(reel<DriveCut)
        {
            // The camera is on the roadway and above the cabin roof, with
            // the suspended shell, amber lamps and slings all in frame.
            float along=recoveryShot==3?-8+lift*10:-10.6f+lift*3;
            var lens=centre+World(approach*along+inward*(5.6f+lift*3),recoveryShot==3?11:high?6.35f:8.25f-lift*2);
            Shot(lens,centre+World(approach*.8f,1.58f),truck?50:43);
        }
        else
        {
            var lens=rig.Position+World(-approach*(10+exit*4)+inward*4.1f,high?4.6f:2.48f);
            Shot(lens,model.Position+Vector3.Up*.85f,42);
        }
    }
    void PitShot(float dt)
    {
        float t=ProgressAt(reel,PitCut,GarageCut);
        float end=layout.Pit[^1].Distance*.5f;
        float length=Math.Min(end-1,18);
        float d=end-length*(1-t)*(1-t);
        var p=SurfaceMap.AtDistance(layout.Pit,d);
        var f=V.Normalize(SurfaceMap.AtDistance(layout.Pit,d+.5f)-SurfaceMap.AtDistance(layout.Pit,d-.5f));
        TruckPose(p,f,-.1f);
        model.Transform=OnDeck();
        model.BrakeHeat(dt,0,0);
        float velocity=length*2*(1-t)/(GarageCut-PitCut);
        rig!.Animate(dt,velocity*dt,Vector3.Zero,1,1);
        if(!muted) sound.TowEngine(velocity,!backInPit);
        V side=-layout.PitSide*SurfaceMap.Right(f);
        var lens=rig.Position+World(side*(6+3*t)+f*(recoveryShot%2==0?10:-10),recoveryShot>=2?9-3*t:6+2*t);
        Shot(lens,rig.Position+Vector3.Up*1.22f,42);
    }
    void TickRecovery(float dt)
    {
        RadioFrame(dt);
        if(!backInPit)
        {
            float prev=reel;
            reel+=dt;
            details.UpdateEquipment(dt,0,false,"red");
            if(reel<TruckCut) ReplayShot(dt);
            else if(reel<PitCut) TowShot(dt);
            else PitShot(dt);
            if(prev<DriveCut && reel>=DriveCut) Radio("Car secured. Heading for the pits.","loaded",priority:3);
            if(reel>=GarageCut) FinishTow(false);
        }
        else rig?.Animate(dt,0,Vector3.Zero,1,1);
        QueueRedraw();
    }
    void FinishTow(bool skip)
    {
        if(backInPit) return;
        inRecovery=backInPit=true;
        reel=GarageCut;
        ResetRadio();
        if(rig==null) SetupRig();
        route.Visible=false;
        PitShot(0);
        sound.Stop();
        WriteRecords();
        race.ResetCar();
        playtest?.Write("recovery",skip?"Skipped to garage":"Back in garage");
        Radio("Back in the garage. Ready?","pitready",priority:3);
        QueueRedraw();
    }
    void ClearRecovery()
    {
        rig?.QueueFree(); doubleCar?.QueueFree();
        rig=null; doubleCar=null;
        inRecovery=backInPit=false;
        historyNext=historyCount=coastCount=0;
        reel=0;
    }
    void RestartSession()
    {
        EndSession();
        StartSession();
    }
    void RecoveryInput(Key key)
    {
        if(key==Key.M) SoundToggle();
        else if(key==Key.Escape) { if(backInPit) EndSession(); else PauseRace(true); }
        else if(backInPit) { if(key is Key.Enter or Key.KpEnter) RestartSession(); }
        else if(key is Key.Space or Key.Enter or Key.R) FinishTow(true);
    }
    void RecoveryHud()
    {
        float w=Size.X,h=Size.Y,cx=w/2;
        Box(new(0,0,w,54),FilmBlack);
        Box(new(0,h-51,w,51),FilmBlack);
        Icon("mark",new(42,27),SignalRed,34);
        string title=backInPit?"PIT LANE":reel<TruckCut?"IMPACT REPLAY":reel<LiftCut?"RECOVERY":reel<DriveCut?"VEHICLE LIFT":"RETURN TO PITS";
        Label(title,77,27,23,White,display);
        Label(track.Name.ToUpperInvariant(),w-28,27,14,White,bold,1);
        Box(new(0,h-53,w*reel/GarageCut,3),SignalRed);
        DrawRadio(24,h-126);
        Label("RED FLAG    /    SESSION STOPPED",25,h-24,13,White,bold);
        if(!backInPit)
        {
            Button(new(w-206,h-46,186,38),"Skip    /    Space",()=>FinishTow(true));
            foreach(float cut in recoveryCuts) Wipe(cut,.33f,reel);
        }
        else
        {
            float top=h*.49f;
            Glass(cx-264,top-115,528,230,.95f,.89f,8);
            Label("CAR RECOVERED",cx,top-80,14,SignalRed,bold,.5f);
            Label("Start another session?",cx,top-33,35,White,display,.5f);
            Button(new(cx-232,top+9,464,45),"Start again    /    Enter",RestartSession,"play",true);
            Button(new(cx-232,top+65,226,36),"Hotlap setup",()=>{EndSession();PrepareRace();});
            Button(new(cx+6,top+65,226,36),"Exit to editor",EndSession);
        }
        MouseDefaultCursorShape=Hit(pointer)?.Click!=null?CursorShape.PointingHand:CursorShape.Arrow;
    }
    static readonly float[] recoveryCuts=[0,TruckCut,PitCut];
}

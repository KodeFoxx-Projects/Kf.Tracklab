using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // One short pose history at physics frequency. Replays never step the
    // vehicle, lap clock, learning model, or a second set of timing gates.
    readonly record struct Pose(V Point,V Heading,float Speed,float Steering,float Brake,float Lateral,float Longitudinal,float Height,int WheelFrame,Vector4 Angles,int MarkTick,byte RevLights,float PitchLoad,float CabRoll,int RoadIndex,ReadOnlyMemory<RaceCar.ShellStrike> Strikes,float Compression,float Pitch,float Roll,float Lift);
    const int ApproachFrames=182, CoastFrames=300;
    // Keep twelve seconds at physics frequency. For exceptionally long
    // slides on custom tracks double the sample interval, retaining both
    // the impact and the most recent pose in the same fixed memory budget.
    const int CoastCapacity=12*SimulationHz+1;
    int coastTicks,coastStride=1;
    readonly Pose[] historyFrames=new Pose[ApproachFrames];
    readonly Pose[] afterContact=new Pose[CoastCapacity];
    Transform3D[]? panelReplay;
    RaceCar.WheelPose[]? wheelReplay;
    int historyNext,historyCount,coastCount,shotNumber;
    int recoveryShot=-1, recoveryFleet=-1,clearAngle,clearPhase;
    const int RecoveryShots=7;
    bool inRecovery,backInPit,replayedHit,skipDriverTow;
    bool garageDamage,garageReadyCall;
    float garageTime;
    const float GarageReady=3.5f;
    RaceCar? doubleCar;
    (float Steering,bool Brake,Vector4 Angles,float Speed) replayControls;
    RecoveryRig? rig, stagedRig, carrierPreview;
    ulong previewStarted, firstCarrierDraw;
    Transform3D wreckAt;
    PitBay recoveryBay;
    float pitApproach;
    RecoveryPath carrierPath;
    MeshInstance3D? wreckShadow;
    Transform3D originalShadow;
    V incidentPoint,approach,inward;
    float reel;
    // Let the impact settle and the welfare check play before the truck
    // enters. The tow, lift, transit and unload all use this same clock.
    const float ContactCut=3.1f,TruckCut=6.4f,LiftCut=9.1f,DriveCut=13.3f,PitCut=15.4f,
        UnloadCut=17.9f,GarageCut=20.4f;

    Pose LivePose(int frame)
    {
        // Approach is sampled before the physics step. The coast sample
        // belongs to the completed step, immediately before LeaveMarks.
        int tick=frame>=ApproachFrames?markTick+1:markTick;
        if(race.Damage>0)
        {
            wheelReplay??=new RaceCar.WheelPose[(ApproachFrames+CoastCapacity)*4];
            model.RecordWheels(wheelReplay.AsSpan(4*frame,4));
            if(model.DetachedPartCount>0)
            {
                panelReplay??=new Transform3D[(ApproachFrames+CoastCapacity)*RaceCar.PanelLimit];
                model.RecordPanels(panelReplay.AsSpan(frame*RaceCar.PanelLimit,RaceCar.PanelLimit));
            }
        }
        else frame=-1;
        return new(race.Position,race.Forward,race.Gear<0?-race.Speed:race.Speed,race.Steering,race.Brake,
            race.LateralG,race.LongitudinalG,altitude,frame,model.WheelAngles(race),tick,RaceCar.LightCount(race.Rpm),race.PitchLoad,race.CabRoll,VehicleRoadIndex,model.StrikeSnapshot,race.Compression,race.FlightPitch,race.FlightRoll,race.Lift);
    }
    void SampleReplay()
    {
        historyFrames[historyNext]=LivePose(historyNext);
        historyNext=(historyNext+1)%historyFrames.Length;
        historyCount=Math.Min(historyCount+1,historyFrames.Length);
    }
    Pose Sample(int i)=>historyFrames[(historyNext+historyFrames.Length-historyCount+Math.Clamp(i,0,historyCount-1))%historyFrames.Length];

    void CaptureCoast()
    {
        if(coastTicks>(CoastCapacity-1)*coastStride)
        {
            for(int i=1;i<=CoastCapacity/2;i++)
            {
                int src=ApproachFrames+2*i,dst=ApproachFrames+i;
                var pose=afterContact[2*i];
                afterContact[i]=pose with { WheelFrame=pose.WheelFrame<0?-1:dst };
                if(wheelReplay!=null) Array.Copy(wheelReplay,4*src,wheelReplay,4*dst,4);
                if(panelReplay!=null) Array.Copy(panelReplay,src*RaceCar.PanelLimit,panelReplay,dst*RaceCar.PanelLimit,RaceCar.PanelLimit);
            }
            coastStride*=2;
        }
        int index=(coastTicks+coastStride-1)/coastStride;
        afterContact[index]=LivePose(ApproachFrames+index);
        coastTicks++;
        coastCount=index+1;
    }

    void BeginRecovery()
    {
        // A requested tow has full braking until the car is stationary.
        if(race.DriverRequestedTow && race.Speed>0) return;
        model.StopExhaust();
        model.CabinView(false);
        sound.ResetBroadcastSound();
        inRecovery=true; backInPit=replayedHit=false;
        clearAngle=clearPhase=0;
        reel=0; pendingTicks=0;
        multiplier=1;
        model.Visible=route.Visible=comparisonMesh.Visible=false;
        wreckAt=model.Transform;
        incidentPoint=race.Position;
        var road=SurfaceMap.Project(layout.Road,incidentPoint,VehicleRoadIndex);
        approach=road.Forward;
        inward=SurfaceMap.Right(approach)*(road.Offset<0?1:-1);
        // Vary the very first call-out too. Use reproducible cuts in captures.
        int seed=(int)layout.Length+7*(int)carClass+layout.Road[road.Index].Segment;
        if(race.CrashSeed is int stunt) seed+=stunt&65535;
        else seed+=Math.Max(0,race.ImpactCorner)*97+(int)(race.ImpactSpeed*11)+
            (int)(race.LocalWetness*53)+(int)(race.LastBarrierHit.Compression*83);
        static int Next(int previous,int seed,int choices) => previous<0 ?
            seed%choices : (previous+1+seed%(choices-1))%choices;
        recoveryShot=Next(recoveryShot,seed,RecoveryShots);
        recoveryFleet=Next(recoveryFleet,seed/RecoveryShots,RecoveryRig.FleetCount);
        shotNumber++;
        if(race.DriverRequestedTow || race.ParkedByEngineer || race.ThermalFailure)
        {
            // A deliberate stop or delayed cooling failure has no new
            // impact to replay. Load the actual car where it stopped.
            reel=TruckCut;
            string reason=race.DriverRequestedTow?"Driver requested flatbed":
                race.ThermalFailure?"Engine overheated":"Parked on instruction";
            playtest?.Write("recovery",reason+" · "+DrivingContext());
            if(skipDriverTow) FinishTow(true);
            else TowShot(0);
            return;
        }
        world.ShowBarrierHit();
        doubleCar=new RaceCar { DebrisHeight=DebrisGround };
        AddChild(doubleCar);
        doubleCar.Setup(carClass,Variant,DriverIdentity.Female);
        doubleCar.SetCompound(model.Compound);
        ApplyPaint(doubleCar);
        playtest?.Write("recovery",$"Replay · camera={recoveryShot} fleet={recoveryFleet} frames={historyCount}+{coastCount} · "+DrivingContext());
        ReplayShot(0);
    }
    // SampleReplay records each pre-step pose. Coast frame zero is the
    // result of the impact step, exactly one tick after the last approach pose.
    float ReplayFrame(float seconds)
    {
        // Carry the approach's slow motion through the strike and ease
        // back towards real time as the wreck and its debris separate.
        // Show the actual rest position before the cut to the flatbed.
        float coast=ProgressAt(seconds,ContactCut,TruckCut-.2f);
        return ProgressAt(seconds,0,ContactCut)*historyCount
            +coast*(.64f+.36f*coast)*Math.Max(0,coastCount-1);
    }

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
            else
            {
                seconds*=coastStride;
                coastTravel+=seconds*pose.Speed;
            }
            car.BrakeHeat(seconds,pose.Speed<0?0:pose.Brake,Math.Abs(pose.Speed));
        }
        IncidentMarks(Math.Min(a.MarkTick,markTick));
        float steering=Mathf.Lerp(a.Steering,b.Steering,amount);
        float brake=Mathf.Lerp(a.Brake,b.Brake,amount);
        if(!replayedHit && reel>=ContactCut && coastCount>0)
        {
            replayedHit=true;
            var hit=afterContact[0];
            PlaceDriverCar(car,hit.Point,hit.Heading,hit.Height,hit.RoadIndex,hit.Lift,hit.Pitch,hit.Roll);
            car.DriveWheels(approachTravel,hit.Steering,Math.Abs(hit.Speed),hit.Brake>.1f);

            if(!race.KerbFailure) world.ShowBarrierHit(race.LastBarrierHit);
            if(!muted && !race.KerbFailure) sound.WallStrike(race.ImpactSpeed,race.ImpactSide,wallCue);
        }
        float lift=Mathf.Lerp(a.Lift,b.Lift,amount);
        PlaceDriverCar(car,p,f,Mathf.Lerp(a.Height,b.Height,amount),a.RoadIndex,lift,
            Mathf.LerpAngle(a.Pitch,b.Pitch,amount),Mathf.LerpAngle(a.Roll,b.Roll,amount));
        var strikes=a.Strikes.Span;
        if(!strikes.StartsWith(car.ShellStrikes)) car.Repair();
        float speed=Math.Abs(Mathf.Lerp(a.Speed,b.Speed,amount));
        car.DriveWheels(replayedHit?coastTravel:approachTravel,steering,speed,brake>.1f);
        var angles=car.ApplyRecordedSpin(a.Angles,b.Angles,amount);
        // The live car has stopped. Record the replay double's motion instead.
        replayControls=(steering,brake>.1f,angles%Mathf.Tau,speed);
        for(int i=car.ShellStrikes.Length;i<strikes.Length;i++)
            car.StrikeShell(strikes[i]);
        car.ShowFlight(lift>.06f);
        car.PoseSuspension(Mathf.Lerp(a.PitchLoad,b.PitchLoad,amount),Mathf.Lerp(a.CabRoll,b.CabRoll,amount),
            Mathf.Lerp(a.Compression,b.Compression,amount));
        car.SetRevLights(a.RevLights);
        car.PoseDriver(steering,a.Lateral,a.Longitudinal,(to-from)*StepTime);
        if(a.WheelFrame>=0 && wheelReplay!=null)
        {
            car.ReplayWheels(wheelReplay.AsSpan(4*a.WheelFrame,4));
            if(panelReplay!=null && car.DetachedPartCount>0)
                car.ReplayPanels(panelReplay.AsSpan(a.WheelFrame*RaceCar.PanelLimit,RaceCar.PanelLimit));
        }
        float arc=reel/TruckCut;
        // Keep the impact in shot as long as possible without losing the
        // moving car. Anchor the pan to the strike side, not the resting
        // position or the spinning chassis, even if it crosses the road.
        V strike=coastCount>0?afterContact[0].Point:incidentPoint;
        var tangent=SurfaceMap.Project(layout.Road,strike,coastCount>0?afterContact[0].RoadIndex:VehicleRoadIndex);
        var side=SurfaceMap.Right(tangent.Forward)*(tangent.Offset<0?1:-1);
        V gap=strike-p;
        V centre=p+gap*(.46f/(1+gap.Length()/14));
        var (across,along,h,fov)=recoveryShot switch
        {
            1=>(16f,-7+arc*10,13-arc*5,39f),           // crane descending
            2=>(10+arc*5,-17+arc*4,7+arc*4,38f),       // trailing dolly
            3=>(12-arc*3,8-arc*8,18-arc*3,38f),        // high crossing
            4=>(12+arc*2,23-arc*5,6-arc,33f),          // low long lens
            5=>(9-arc*3,-4-arc*6,24+arc*5,35f),        // overhead pullback
            6=>(15-arc*2,-9+arc*10,5+arc*5,43f),       // rising trackside
            _=>(15f,8-arc*11,5+arc,42f)                // trackside pass
        };
        V eye=centre+side*across+tangent.Forward*along;
        bool truck=carClass==CarClass.Truck;
        var target=World(centre,car.Position.Y+(truck?1.26f:.66f));
        if(tangent.Index>=0 && layout.Road[tangent.Index].UnderBridge)
        {
            // Inside the underpass, a high crane would see the deck instead of the wreck.
            eye=centre-tangent.Forward*15+side*2;
            h=truck?3.7f:2.55f;
        }
        Shot(World(eye,Math.Max(world.HeightAt(eye),car.Position.Y)+h),target,truck?fov+6:fov);
    }
    void Shot(Vector3 eye,Vector3 target,float fov)
    {
        // A small push through the middle of each shot. The pass and the
        // overhead opening views have their own lens movement.
        if(inRecovery)
        {
            if(reel<PitCut) ClearIncidentView(ref eye,ref target,ref fov);
            float tighten=Mathf.SmoothStep(.68f,1.3f,RecoveryAperture());
            fov*=1.02f-.067f*tighten;
        }
        camera.SetPerspective(fov,.17f,4100);
        camera.LookAtFromPosition(eye,target);
        float clock=home?opening:reel;
        camera.RotateObjectLocal(Vector3.Up,.00072f*MathF.Sin(clock*3.1f));
        camera.RotateObjectLocal(Vector3.Right,.00054f*MathF.Sin(clock*4.3f));
    }
    // A long slide can put a wall or finish gantry between the planned
    // shot and the car. Hold a clear angle until the next editorial cut.
    void ClearIncidentView(ref Vector3 eye,ref Vector3 target,ref float fov)
    {
        int phase=reel<TruckCut?1:reel<LiftCut?2:reel<DriveCut?3:4;
        if(clearPhase!=phase) { clearAngle=0; clearPhase=phase; }
        var hero=(doubleCar??model).Position+Vector3.Up*(carClass==CarClass.Truck?1.32f:.64f);
        var carrier=rig==null?hero:rig.Position+Vector3.Up*1.35f;
        bool Clear(Vector3 lens)=>world.InSight(lens,hero) && (rig==null || world.InSight(lens,carrier));
        if(clearAngle==0 && Clear(eye)) return;
        var centre=hero.Lerp(carrier,.5f);
        float span=rig==null?14:15+.51f*hero.DistanceTo(carrier);
        for(int i=0;i<5;i++)
        {
            int side=(Math.Max(1,clearAngle)-1+i)%5+1;
            var dir=side switch {1=>inward,2=>-inward,3=>approach,4=>-approach,_=>.12f*inward};
            var candidate=centre+World(dir*span*.8f,span);
            if(!Clear(candidate)) continue;
            clearAngle=side;
            eye=candidate;
            target=centre;
            fov=rig==null?40:55;
            return;
        }
    }

    static float ProgressAt(float t,float from,float to)=>Math.Clamp((t-from)/(to-from),0,1);
    // Building the mesh does not compile the driver's light variants. Put
    // the real lamps in view during one covered frame of the intro.
    // The standalone tow benchmark skips that intro, so primes the same pass.
    void WarmCarrier(Transform3D transform)
    {
        previewStarted=Time.GetTicksUsec();
        firstCarrierDraw=0;
        carrierPreview=new RecoveryRig{Transform=transform};
        AddChild(carrierPreview);
    }
    void EndCarrierWarmup()
    {
        if(carrierPreview==null) return;
        carrierPreview.Hide();
        carrierPreview.QueueFree();
        carrierPreview=null;
        float ms=(Time.GetTicksUsec()-previewStarted)/1000f;
        // The historical elapsedMs includes several covered film draws, or
        // focus settling in a standalone TV pass. Report draw one separately.
        string first=firstCarrierDraw==0 ? "unavailable" :
            FormattableString.Invariant($"{(firstCarrierDraw-previewStarted)*.001:F3}");
        playtest?.Write("warmup",FormattableString.Invariant($"Flatbed warmup · elapsedMs={ms:F1} firstDrawMs={first}"));
        if(tvTest) GD.Print(FormattableString.Invariant($"TOW_WARMUP firstDrawMs={first} elapsedMs={ms:F1}"));
    }

    void PrepareCarrier()
    {
        frameTimings.Mark(FrameEvent.CarrierReady);
        ulong start=Time.GetTicksUsec();
        stagedRig=new RecoveryRig{Fleet=Math.Max(0,recoveryFleet),Visible=false};
        AddChild(stagedRig);
        frameTimings.Current.Carrier+=Time.GetTicksUsec()-start;
        playtest?.Write("recovery",FormattableString.Invariant(
            $"Flatbed prepared · fleet={stagedRig.Fleet} replayS={reel:F2} cpuMs={(Time.GetTicksUsec()-start)/1000f:F2}"));
    }

    void SetupRig()
    {
        IncidentMarks(-1);
        frameTimings.Mark(FrameEvent.Dispatch);
        ulong start=Time.GetTicksUsec();
        recoveryBay=PitBay.For(layout);
        pitApproach=RecoveryPath.PitApproach(layout,world.Clearance,track.Width,recoveryBay);
        wreckShadow=CarShadow(model);
        if(wreckShadow!=null) originalShadow=wreckShadow.Transform;
        carrierPath=RecoveryPath.Plan(layout,world.Clearance,track.Width,incidentPoint,race.Forward,
            carHalfWidth,carHalfLength,recoveryFleet,VehicleRoadIndex);
        sound.ShutDownWreck();
        doubleCar?.QueueFree(); doubleCar=null;
        model.ClearDebris(); model.Visible=true;
        if(stagedRig==null) PrepareCarrier(); // no impact replay, or replay skipped
        rig=stagedRig!;
        stagedRig=null;
        rig.Show();
        playtest?.Write("recovery",FormattableString.Invariant(
            $"Flatbed dispatched · fleet={rig.Fleet} approachM={carrierPath.Arrival:F1} exitM={carrierPath.Departure:F1} curve={carrierPath.Curve:F3} cpuMs={(Time.GetTicksUsec()-start)/1000f:F2}"));
    }
    static MeshInstance3D? CarShadow(RaceCar car)
    {
        using var path=new NodePath("Contact");
        return car.GetNodeOrNull<MeshInstance3D>(path);
    }

    void GroundShadow(MeshInstance3D? shadow,RaceCar load,int road=-1)
    {
        if(shadow==null) return;
        var p=new V(load.Position.X,load.Position.Z);
        var forward=-load.Basis.Z;
        var flat=new Basis(Vector3.Up,MathF.Atan2(-forward.X,-forward.Z));
        shadow.Transform=load.Transform.AffineInverse()*new Transform3D(flat,World(p,DrivingHeight(p,road)+.057f));
    }

    void PlaceCarrier(RecoveryRig carrier,V p,V f,float offset=0,int road=-1)
    {
        float rise=DrivingHeight(p+f*2.7f,road)-DrivingHeight(p-f*2.7f,road);
        carrier.Position=World(p,DrivingHeight(p,road)+offset);
        carrier.Rotation=new(MathF.Atan2(rise,5.4f),MathF.Atan2(-f.X,-f.Y),0);
    }
    static Transform3D CarrierDeck(RecoveryRig carrier)=>carrier.Transform*
        new Transform3D(Basis.Identity,new Vector3(0,RecoveryRig.Deck,RecoveryPath.DeckOffset));
    Transform3D OnDeck()=>rig!.Transform*rig.BedPose*
        new Transform3D(Basis.Identity,new Vector3(0,RecoveryRig.Deck,RecoveryPath.DeckOffset));

    void TowShot(float dt)
    {
        if(rig==null) SetupRig();
        if(!carrierPath.Available)
        {
            // A malformed custom layout can box the truck in entirely.
            // Cut to the return instead of driving it through a barrier.
            playtest?.Write("recovery","No clear approach · cut to loaded carrier in pit lane");
            reel=PitCut;
            PitShot(dt);
            return;
        }
        bool truck=carClass==CarClass.Truck;
        bool high=recoveryShot is 1 or 3 or 5;
        float approachT=ProgressAt(reel,TruckCut,LiftCut);
        float work=ProgressAt(reel,LiftCut,DriveCut);
        float lift=ProgressAt(work,.12f,.88f);
        float exit=ProgressAt(reel,DriveCut,PitCut);
        float distance=carrierPath.Arrival;
        // Ease both speed and acceleration to zero while the crane is working.
        static float PullAway(float t)=>t*t*t*(2-t);
        float travel=distance*(1-PullAway(1-approachT))+carrierPath.Departure*PullAway(exit);
        var driver=carrierPath.At(travel-distance);
        var approach=carrierPath.Forward;
        var inward=carrierPath.Inward;
        PlaceCarrier(rig!,driver.Point,driver.Heading,road:VehicleRoadIndex);
        float velocity=rig!.Drive(dt,driver.Heading,world,false,layout.HasBridge?model.DebrisHeight:null);
        float deploy=Mathf.SmoothStep(0,.29f,lift)*(1-Mathf.SmoothStep(.77f,.985f,lift));
        rig.SetBed(deploy,lift>=1,carHalfWidth,carHalfLength);
        var deck=OnDeck();
        float raise=Mathf.SmoothStep(0,.35f,lift);
        float slide=Mathf.SmoothStep(.25f+recoveryFleet*.024f,.76f,lift);
        float lower=Mathf.SmoothStep(.7f,.97f,lift);
        // First move the wreck away from the impact fence, then rotate it
        // to the bed axis so its longer nose cannot sweep through the wall.
        var transform=wreckAt.InterpolateWith(deck,Mathf.SmoothStep(.32f,.96f,slide));
        float height=Math.Max(wreckAt.Origin.Y,deck.Origin.Y)+(truck?1.42f:1.04f)+.17f*recoveryFleet;
        var point=wreckAt.Origin.Lerp(deck.Origin,slide);
        point.Y=Mathf.Lerp(Mathf.Lerp(wreckAt.Origin.Y,height,raise),deck.Origin.Y,lower);
        transform.Origin=point;
        float sway=MathF.Sin(lift*Mathf.Tau*2)*.036f*raise*(1-lower);
        transform.Basis=transform.Basis.Rotated(World(approach),sway);
        model.Transform=transform;
        GroundShadow(wreckShadow,model,VehicleRoadIndex);
        float sling=truck?3.58f:2.4f;
        float extension=Mathf.SmoothStep(LiftCut-.46f,LiftCut+.47f,reel)*
            (1-Mathf.SmoothStep(DriveCut-.45f,DriveCut+.52f,reel));
        var hook=extension>0 ? rig!.ToLocal(point+Vector3.Up*(sling+.31f)):Vector3.Zero;
        rig.Animate(dt,0,hook,carHalfWidth*.93f,carHalfLength*.60f,sling,rig.Transform.AffineInverse()*transform,extension);
        model.BrakeHeat(dt,0,0);
        ulong audioAt=Time.GetTicksUsec();
        if(!muted) sound.TowEngine(velocity,true);
        sound.CraneMotion(lift,muted);
        frameTimings.Current.TowSound+=Time.GetTicksUsec()-audioAt;
        var centre=World(V.Lerp(incidentPoint,carrierPath.Park-approach*RecoveryPath.DeckOffset,.5f),point.Y);
        if(reel<LiftCut)
        {
            float along=recoveryShot switch { 2=>-14,4=>15,5=>-9+approachT*6,6=>-12,_=>high?10:12 };
            // Frame both the stopped car and the moving cab as the lorry
            // rounds a corner, then settle on the side-by-side pickup.
            var focus=centre.Lerp(rig.Position,.52f-.32f*approachT);
            float front=1-approachT;
            var lens=focus+World(approach*(along+Math.Sign(along)*front*6)+inward*(6-approachT*2),
                recoveryShot==5?17:(high?10:5.15f)+front*3);
            Shot(lens,focus+Vector3.Up*1.27f,51-5*approachT);
        }
        else if(reel<DriveCut)
        {
            // The camera is on the roadway and above the cabin roof, with
            // the suspended shell, amber lamps and slings all in frame.
            float along=recoveryShot switch { 3=>-8+lift*10,4=>-12+lift*2,5=>-4-lift*5,6=>-7-lift*4,_=>-10.6f+lift*3 };
            float elevation=recoveryShot switch {3=>11,4=>4.35f+lift*1.55f,5=>16-lift*4,6=>7.8f+lift*3,_=>high?6.35f:8.25f-lift*2};
            var lens=centre+World(approach*along+inward*(5.6f+lift*3),elevation);
            Shot(lens,centre+World(approach*.8f,1.58f),truck?50:43);
        }
        else
        {
            var side=SurfaceMap.Right(driver.Heading)*Math.Sign(V.Dot(inward,SurfaceMap.Right(approach)));
            var lens=rig.Position+World(-driver.Heading*(10+exit*4)+side*(recoveryShot==4?-3.8f:4.1f),
                recoveryShot==5?12-exit*4:high?5.2f:3.64f);
            Shot(lens,model.Position+Vector3.Up*.85f,truck?48:42);
        }
    }
    void PitShot(float dt)
    {
        if(pitApproach==0)
        {
            rig!.Hide();
            PlaceCar(model,recoveryBay.Position,recoveryBay.Forward);
            reel=GarageCut;
            var target=model.Position+Vector3.Up;
            Shot(target+model.Basis*new Vector3(-layout.PitSide*4,4,7),target,48);
            return;
        }
        float t=ProgressAt(reel,PitCut,UnloadCut);
        float unload=ProgressAt(reel,UnloadCut,GarageCut);
        var side=-layout.PitSide*SurfaceMap.Right(recoveryBay.Forward);
        float leave=ProgressAt(unload,.76f,1);
        var (p,f)=RecoveryPath.PitStop(layout.Pit,recoveryBay,t,leave,pitApproach);
        PlaceCarrier(rig!,p+f*RecoveryPath.DeckOffset,f,-.1f);
        var correction=World(p)-CarrierDeck(rig!).Origin;
        rig!.Position+=new Vector3(correction.X,0,correction.Z);
        float velocity=rig.Drive(dt,f,world,true);
        float work=ProgressAt(unload,0,.76f);
        float lift=ProgressAt(work,.14f,.83f);
        rig.SetBed(Mathf.SmoothStep(0,.27f,lift)*(1-Mathf.SmoothStep(.48f,.94f,lift)),
            lift==0,carHalfWidth,carHalfLength);
        var deck=OnDeck();
        if(lift==0) model.Transform=deck;
        else
        {
            PlaceCar(model,recoveryBay.Position,recoveryBay.Forward);
            if(lift<1)
            {
                var drop=model.Transform;
                var load=deck.InterpolateWith(drop,Mathf.SmoothStep(.18f,.72f,lift));
                float raised=Math.Max(deck.Origin.Y,drop.Origin.Y)+.68f;
                float rise=Mathf.Lerp(deck.Origin.Y,raised,Mathf.SmoothStep(0,.27f,lift));
                load.Origin.Y=Mathf.Lerp(rise,drop.Origin.Y,Mathf.SmoothStep(.68f,1,lift));
                model.Transform=load;
            }
        }
        GroundShadow(wreckShadow,model);
        model.BrakeHeat(dt,0,0);
        float sling=carClass==CarClass.Truck?3.58f:2.4f;
        float extension=Mathf.SmoothStep(UnloadCut-.66f,UnloadCut+.24f,reel)*
            (1-Mathf.SmoothStep(GarageCut-.86f,GarageCut,reel));
        var hook=extension>0 ? rig.ToLocal(model.Position+Vector3.Up*(sling+.31f)):Vector3.Zero;
        rig.Animate(dt,0,hook,carHalfWidth*.93f,carHalfLength*.60f,sling,rig.Transform.AffineInverse()*model.Transform,extension);
        sound.CraneMotion(lift,muted);
        if(!muted) sound.TowEngine(velocity,!backInPit);
        // Behind and above the truck, with a clear view of both the deck
        // and the garage-side landing square through the whole swing.
        var lens=deck.Origin+World(side*(6-4*t-2*unload)-f*(11+2*unload),recoveryShot>=2?8-1.6f*t:5+2*t);
        var focus=deck.Origin+World(-side*(.4f+t+unload)-f*leave,1.02f-1.08f*unload);
        Shot(lens,focus,carClass==CarClass.Truck?55:49);
    }
    void TickRecovery(float dt)
    {
        RadioFrame(dt);
        if(!backInPit)
        {
            float prev=reel;
            // Keep the approach, short incidents and tow on their normal
            // clocks. Only extend a slide that exceeds the playback window.
            if(reel>=ContactCut && reel<TruckCut-.2f)
                dt*=Math.Min(1,(TruckCut-.2f-ContactCut)/(Math.Max(1,coastTicks-1)*StepTime));
            // A longer voice take may still have the dispatch call queued.
            // Ease the last second of slow motion until the call starts.
            // RadioFrame runs on real time and Skip remains immediate.
            if(reel>=TruckCut-1 && reel<TruckCut)
                foreach(var call in radioQueue)
                    if(call.Cue=="flatbed")
                    {
                        dt*=Math.Min(1,TruckCut-reel);
                        break;
                    }
            reel+=dt;
            // Choose a short frame early in the approach. Never construct
            // the lorry on the replay's impact or camera-cut frame.
            if(stagedRig==null && reel is >.22f and <1.52f && (dt<.025f || reel>1.18f))
                PrepareCarrier();
            details.UpdateEquipment(dt,0,false,"red");
            if(reel<TruckCut) ReplayShot(dt);
            else
            {
                ulong carrierAt=Time.GetTicksUsec();
                if(reel<PitCut) TowShot(dt);
                else
                {
                    if(prev<PitCut) frameTimings.Mark(FrameEvent.Unload);
                    PitShot(dt);
                }
                frameTimings.Current.Carrier+=Time.GetTicksUsec()-carrierAt;
            }
            if(prev<DriveCut && reel>=DriveCut && radioQueue.Count==0)
                Radio("","secured",priority:3);
            if(reel>=GarageCut) FinishTow(false);
        }
        else GarageShot(garageTime+dt);
        QueueRedraw();
    }
    void GarageShot(float seconds)
    {
        // The lap has ended. Keep this visual clock separate from race time.
        if(garageTime<RaceCar.GarageRepairTime && seconds>=RaceCar.GarageRepairTime)
        {
            model.Repair();
            model.SetCompound(race.Compound);
            if(garageDamage) Brief("Garage repair · Suspension, bodywork, aerodynamics and cooling restored");
        }
        if(garageReadyCall && garageTime<GarageReady && seconds>=GarageReady)
            Radio("","pitready",priority:3);
        garageTime=seconds;
        model.GarageRepair(layout.PitSide,quality==0,seconds,radioTime>0 && speaker=="PIT WALL",garageDamage);
        float pan=Mathf.SmoothStep(0,4,seconds);
        var eye=new Vector3(-layout.PitSide*(5.6f+pan),2.65f-.4f*pan,4.7f-2*pan);
        if(carClass==CarClass.Truck) eye*=1.24f;
        Shot(model.Transform*eye,model.Transform*new Vector3(layout.PitSide*.35f,.86f,0),45);
    }
    void FinishTow(bool skip)
    {
        if(backInPit) return;
        // A keyboard skip can arrive during braking, before the pickup
        // position and carrier have been chosen. Honour it at the stop.
        if(skip && race.DriverRequestedTow && !inRecovery)
        {
            skipDriverTow=true;
            return;
        }
        model.StopExhaust();
        model.CabinView(false);
        inRecovery=backInPit=true;
        reel=GarageCut;
        ResetRadio();
        if(rig==null) SetupRig();
        route.Visible=false;
        PitShot(0);
        // Cut to the bay after the carrier has left. The deck would
        // otherwise sit between the pit-lane camera and the mechanics.
        rig!.Hide();
        if(wreckShadow!=null) wreckShadow.Transform=originalShadow;
        wreckShadow=null;
        sound.Stop();
        WriteRecords();
        bool requested=race.DriverRequestedTow, voluntary=requested || race.ParkedByEngineer;
        lastRacingLap=race.Lap;
        playtest?.Write("recovery","Before garage reset · "+DrivingContext());
        garageDamage=race.Damage>0 || race.KerbFailure || model.DetachedPartCount>0;
        race.ResetCar();
        garageTime=0;
        Brief(requested?"Driver requested flatbed · Back in the garage":"Back in the garage");
        playtest?.Write("recovery",skip?"Skipped to garage":"Back in garage");
        garageReadyCall=skip || voluntary;
        if(!garageReadyCall)
        {
            Radio("","garagecheck",priority:3);
            Radio("","carecopy",true,3);
        }
        GarageShot(skip?GarageReady:0);
        QueueRedraw();
    }
    void ClearRecovery()
    {
        if(backInPit) model.CancelService();
        IncidentMarks(-1);
        world.ShowBarrierHit();
        if(GodotObject.IsInstanceValid(wreckShadow)) wreckShadow!.Transform=originalShadow;
        wreckShadow=null;
        rig?.QueueFree(); stagedRig?.QueueFree(); doubleCar?.QueueFree();
        rig=stagedRig=null; doubleCar=null;
        inRecovery=backInPit=skipDriverTow=false;
        historyNext=historyCount=coastCount=coastTicks=0;
        coastStride=1;
        reel=0;
    }
    void RestartSession()
    {
        if(firstDrive!=null) { RestartFirstDrive(); return; }
        RestartTrack();
    }
    void RecoveryInput(Key key)
    {
        if(key==Key.M) SoundToggle();
        else if(key==Key.Escape) { if(backInPit) EndSession(); else PauseRace(true); }
        else if(backInPit)
        {
            if(key is Key.Enter or Key.KpEnter) RestartSession();
            else if(key==Key.R) WatchReplay();
        }
        else if(key is Key.Space or Key.Enter or Key.R) FinishTow(true);
    }
    void RecoveryHud()
    {
        float w=Size.X,h=Size.Y,cx=w/2;
        Box(new(0,0,w,54),FilmBlack);
        Box(new(0,h-51,w,51),FilmBlack);
        float inset=fpsText.Visible?fpsText.GetRect().End.X:0;
        Icon("mark",new(inset+42,27),SignalRed,34);
        string title=backInPit?(garageTime>=GarageReady?"CAR READY":garageDamage?"GARAGE REPAIR":"GARAGE CHECK"):
            reel<TruckCut?(race.KerbFailure?"MECHANICAL REPLAY":"IMPACT REPLAY"):
            reel<LiftCut?"RECOVERY":reel<DriveCut?"VEHICLE LIFT":reel<UnloadCut?"RETURN TO PITS":"PIT BOX UNLOAD";
        Label(title,inset+77,27,23,White,display);
        // The garage adds Start screen and Exit game to the top right.
        float right=w-(backInPit?146:28);
        Label(track.Name.ToUpperInvariant(),right,27,14,White,bold,1,right-340);
        Box(new(0,h-53,w*(backInPit?Math.Min(1,garageTime/GarageReady):reel/GarageCut),3),SignalRed);
        DrawRadio(24,h-126);
        if(!backInPit)
        {
            Label("RED FLAG    /    SESSION STOPPED",25,h-24,13,White,bold);
            Button(new(w-206,h-46,186,38),usingPad?"Skip    /    A":"Skip    /    Space",()=>FinishTow(true));
            foreach(float cut in recoveryCuts) Wipe(cut,.33f,reel);
        }
        else
        {
            Button(new(cx-456,h-45,230,39),usingPad?"Start again    /    A":"Start again    /    Enter",RestartSession,"play",true);
            Button(new(cx-218,h-45,220,39),usingPad?"Watch replay    /    Y":"Watch replay    /    R",CanReplay?WatchReplay:null);
            Button(new(cx+10,h-45,219,39),"Hotlap setup",()=>{EndSession();PrepareRace();});
            Button(new(cx+237,h-45,219,39),"Exit to editor",EndSession);
        }
        MouseDefaultCursorShape=Hit(pointer)?.Click!=null?CursorShape.PointingHand:CursorShape.Arrow;
    }
    static readonly float[] recoveryCuts=[0,TruckCut,PitCut];
}

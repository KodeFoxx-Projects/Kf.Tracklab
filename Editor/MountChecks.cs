using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    // The full route check follows the actual driver at 120 Hz, sampling
    // the picture separately so refresh rate cannot affect the physics.
    async Task VerifyMountedRoutes(Func<string,Task>? capture)
    {
        float lastLap=0;
        foreach(bool city in new[]{false,true})
        foreach(int hz in new[]{30,60})
        {
            carClass=city?CarClass.Formula:CarClass.GT;
            Switch((city?Antwerp.Create()[0]:examples.Single(t=>t.Name=="Spa-Francorchamps")).Copy());
            autopilot=true;
            conditions=0;
            StartSession();
            CancelCircuitFlyover();
            race.LoadLearning(new float[race.ExportLearning().Length]);
            CameraMode(Chase.Onboard);
            SetBroadcast(0);
            controlsTime=0;
            captionMode=0;
            hudHidden=true;
            route.Hide();
            sound.Silence(true);
            var barrier=new SurfaceMap(track,layout).Barriers;
            int samples=0;
            bool seen=false;
            float peak=0,grade=0;
            float dt=1f/hz;
            var delivery=new double[120];
            int rendered=-12;
            ulong previous=0;
            for(int step=0;step<900*hz && race.Lap<2;step++)
            {
                for(int i=0;i<120/hz;i++) race.Step(StepTime,0,0,0);
                if(race.Lap<1) continue;
                UpdateVehicle(dt);
                if(model.RevLights!=RaceCar.LightCount(race.Rpm))
                    throw new InvalidOperationException("Onboard rev lights "+track.Name);
                latG=Mathf.Lerp(latG,race.LateralG,1-MathF.Exp(-17*dt));
                longG=Mathf.Lerp(longG,race.LongitudinalG,1-MathF.Exp(-17*dt));
                model.PoseDriver(race.Steering,latG,longG,dt);
                FollowCar(dt);
                var lens=camera.Transform;
                var origin=new System.Numerics.Vector2(lens.Origin.X,lens.Origin.Z);
                if(!lens.IsFinite() || camera.Near!=model.CameraMount.Near || race.ImpactCount!=0 ||
                    barrier.Sweep(race.Position,origin,camera.Near,out _) || lens.Origin.Y<world.HeightAt(origin)+.5f)
                    throw new InvalidOperationException("Onboard road or wall clearance "+track.Name);
                reduceOnboardMotion=true;
                FollowCar(dt);
                reduceOnboardMotion=false;
                float angleDelta=Mathf.RadToDeg(camera.Basis.GetRotationQuaternion().AngleTo(lens.Basis.GetRotationQuaternion()));
                if(!camera.Position.IsEqualApprox(lens.Origin) || angleDelta>1.51f)
                    throw new InvalidOperationException("Onboard lens moved off the chassis");
                peak=Math.Max(peak,angleDelta);
                grade=Math.Max(grade,Math.Abs(model.Rotation.X));
                camera.Transform=lens;
                samples++;
                if(!seen && race.Progress>(city?185:knotDistance[5]-layout.StartDistance-32) && race.Progress<layout.Length*.8f)
                {
                    seen=true;
                    if(capture!=null && hz==60)
                    {
                        string name=city?"Antwerp":"Spa";
                        await capture("Mount-"+name+"-Dry");
                        SetRainIntensity(1);
                        UpdateWeather(dt);
                        if((lensRain?.Visible==true)!=city) throw new InvalidOperationException("Onboard lens weather");
                        await capture("Mount-"+name+"-Wet");
                        SetRainIntensity(0);
                    }
                }
                if(seen && rendered<delivery.Length && hz==60 && capture!=null && DisplayServer.GetName()!="headless")
                {
                    QueueRedraw();
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    ulong now=Time.GetTicksUsec();
                    if(rendered>=0) delivery[rendered]=(now-previous)*.001;
                    previous=now;
                    rendered++;
                    if(rendered==delivery.Length)
                    {
                        Array.Sort(delivery);
                        GD.Print(FormattableString.Invariant($"ONBOARD {track.Name} rendered={rendered} median={delivery[59]:F2}ms p95={delivery[113]:F2}ms worst={delivery[^1]:F2}ms"));
                    }
                }
            }
            if(hz==30) lastLap=race.LastLap;
            if(race.LastLap!=lastLap) throw new InvalidOperationException("Onboard lap diverged with picture rate");
            if(!seen || race.Lap<2 || !race.LastCrossingTimed || samples<100)
                throw new InvalidOperationException("Incomplete onboard route "+track.Name);
            GD.Print(FormattableString.Invariant($"ONBOARD {track.Name} hz={hz} frames={samples} lap={race.LastLap:F3} pitch={Mathf.RadToDeg(grade):F2} load={peak:F2}"));
            EndSession();
        }
    }

    async Task VerifyMount(Func<Task> frame,Func<string,Task>? capture)
    {
        GetWindow().SetFlag(Window.Flags.NoFocus,true);
        SetProcess(false);
        SetProcessInput(false);
        try { await CheckMountControls(frame,capture); }
        finally { SetProcess(true); SetProcessInput(true); }
    }

    async Task CheckMountControls(Func<Task> frame,Func<string,Task>? capture)
    {
        static void Check(bool ok,string part)
        {
            if(!ok) throw new InvalidOperationException("Onboard · "+part);
        }
        void Cycle()
        {
            using var press=new InputEventKey{Keycode=Key.C,Pressed=true};
            RaceInput(press);
        }
        Check(isolated,"requires a private profile");
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        SetQuality(2);
        carClass=CarClass.GT;
        PrepareRace();
        conditions=0;
        autopilot=true;
        reduceOnboardMotion=false;
        StartSession();
        CancelCircuitFlyover();
        SetBroadcast(0);
        SetCinematicFocus(0,0,0);
        controlsTime=3;
        captionMode=0;
        ResetRadio();
        fpsText.Hide();
        muted=false;
        sound.Silence(false);
        for(int i=1;i<4;i++) {Cycle();Check((int)angle==i,"legacy camera ID "+i);}
        selectedPad=17;
        using(var button=new InputEventJoypadButton{Device=selectedPad,ButtonIndex=padButtons[0],Pressed=true})
        {
            Check(HandlePad(button) && angle==Chase.Onboard && model.InCabin,"mapped pad camera");
            button.Pressed=false;
            HandlePad(button);
        }
        selectedPad=-1;
        usingPad=false;
        Cycle();
        Check(angle==Chase.Chase && !model.InCabin,"wrap and show helmet");
        await frame();
        var target=targets.Single(t=>t.Hint=="Car-mounted camera  ·  C");
        Check(Hit(target.Area.GetCenter())?.Click==target.Click,"pointer selector");
        Activate(target);
        Check(angle==Chase.Onboard && race.AutoDrive,"direct AI selection");
        for(int i=0;i<20;i++) TickSession(1d/30);
        Check(model.InCabin && sound.CabinMicrophone,"interior microphone");
        race.AutoDrive=false;
        TickSession(1d/30);
        Check(model.InCabin && !race.AutoDrive && camera.Near==model.CameraMount.Near,"manual control");
        if(capture!=null) await capture("Mount-HUD");
        SetRainIntensity(1);
        UpdateWeather(.05f);
        Check(drops?.Visible==true && lensRain?.Visible!=true,"windscreen rain");
        if(capture!=null) await capture("Mount-Rain");
        Cycle();
        TickSession(1d/30);
        UpdateWeather(.05f);
        Check(!model.InCabin && !sound.CabinMicrophone && lensRain?.Visible==true,"exterior sound and lens");
        CameraMode(Chase.Onboard);
        TickSession(1d/30);
        PauseRace(true); pauseHelp=true;
        await frame();
        if(capture!=null) await capture("Mount-Controls");
        var toggle=new Vector2(Size.X-PauseLeft-26-300,PauseTop+94);
        Check(Hit(toggle)?.Click!=null,"reduce motion toggle");
        Activate(Hit(toggle)!.Value);
        Check(reduceOnboardMotion,"reduce motion");
        pauseHelp=false;
        PauseRace(false);
        latG=4;longG=-3;altitude=.08f;
        FollowCar(0);
        var steady=camera.Transform;
        latG=0;longG=0;altitude=0;
        FollowCar(0);
        Check(steady.IsEqualApprox(camera.Transform),"fixed reduced-motion lens");
        reduceOnboardMotion=false;
        PauseRace(true);
        var pose=camera.Transform;
        WatchReplay();
        var p=playback!;
        Check(p.Tape[p.Index].Camera==4 && p.Body.InCabin,"recorded camera ID");
        var data=SaveReplayBytes();
        VerifyReplayPayload(data);
        Check(PlayReplayBytes(data),"round trip");
        p=playback!;
        using(var cycle=new InputEventKey{Keycode=Key.C,Pressed=true}) DirectorReplayInput(p,cycle);
        Check(!p.Body.InCabin,"external replay");
        CycleReplayCamera(p);
        CycleReplayCamera(p);
        Check(p.Body.InCabin && camera.Near==p.Body.CameraMount.Near,"onboard replay override");
        ReturnToLive();
        Check(racePaused && model.InCabin && camera.Transform==pose,"live restoration");
        PauseRace(false);
        RecoverCar();
        Check(model.InCabin && angle==Chase.Onboard,"return to box");
        FinishTow(true);
        Check(!model.InCabin && inRecovery,"recovery restores helmet");
        PauseRace(true);
        var garage=camera.Transform;
        Cycle();
        Check(!model.InCabin && camera.Transform==garage,"recovery camera lock");
        RestartSession();
        CancelCircuitFlyover();
        Check(!model.InCabin && angle==Chase.Chase,"session restart");
        EndSession();
        selected=Enumerable.Range(0,layout.Radii.Length).First(i=>CornerPractice.CanStart(layout,i));
        StartCornerPractice();
        Check(practice!=null,"practice start");
        for(int i=0;i<4;i++) Cycle();
        Check(model.InCabin && angle==Chase.Onboard,"practice onboard");
        SetDrill(LineChoice.Reference);
        Check(model.InCabin && angle==Chase.Onboard,"practice restart");
        Cycle();
        Check(!model.InCabin && angle==Chase.Chase,"practice camera wrap");
        EndSession();
        await frame();
        muted=true;
        StartSession();
        CancelCircuitFlyover();
        controlsTime=0;
        hudHidden=true;
        route.Hide();model.Hide();
        ResetRadio();
        float point=layout.StartDistance+45;
        var a=TrackEquipment.At(layout.Road,point);
        int runs=0,frames=0;
        float glassMargin=float.MaxValue,lampMargin=float.MaxValue;
        // Project both ends of each axis, retaining the actual tall/short
        // driver pose and load, not just a nominal steering centre.
        var lamps=new Aabb(new(-.0335f,.0145f,.028f),new(.067f,.011f,.006f));
        void CheckProjection(RaceCar body,MeshInstance3D wheel)
        {
            var screen=GetViewportRect();
            var centre=screen.GetCenter();
            var glass=body.LeftReflector;
            Check(glass.Size.Y>.04f && glass.Size.X>.07f,"missing mirror glass");
            for(int i=0;i<8;i++)
            {
                var point=glass.GetEndpoint(i);
                var edge=camera.UnprojectPosition(body.ToGlobal(point));
                glassMargin=Math.Min(glassMargin,edge.X);
                Check(screen.Grow(-4).HasPoint(edge) && edge.X<centre.X,"left mirror cropped");
                if(!body.InCabin)
                {
                    point.X*=-1;
                    edge=camera.UnprojectPosition(body.ToGlobal(point));
                    Check(screen.Grow(-4).HasPoint(edge) && edge.X>centre.X,"right roll-hoop mirror cropped");
                    continue;
                }
                var led=camera.UnprojectPosition(wheel.ToGlobal(lamps.GetEndpoint(i)));
                float gap=Math.Min(WheelClearance-Math.Abs(led.X-centre.X),screen.End.Y-led.Y);
                lampMargin=Math.Min(lampMargin,gap);
                Check(screen.HasPoint(led) && gap>4,"wheel lights cropped or obscured by dash");
            }
        }
        foreach(var kind in Enum.GetValues<CarClass>())
        for(int v=0;v<(kind is CarClass.ClioCup or CarClass.M2CS ? 1:3);v++)
        {
            Transform3D? expected=null;
            foreach(bool female in new[]{false,true})
            {
                var body=new RaceCar();
                AddChild(body);
                body.SetDriver(new DriverLook{Female=female,Height=female?0:2,Build=female?0:2});
                body.Setup(kind,v,female);
                PlaceCar(body,a.Position,a.Tangent);
                body.CabinView(true);
                body.MountLens(camera);
                expected??=camera.Transform;
                var helmet=body.GetNode<Node3D>("Driver/Helmet");
                Check(camera.Transform.IsEqualApprox(expected.Value) && camera.Near>=.08f &&
                    body.InCabin==(kind!=CarClass.Formula) && helmet.Visible!=body.InCabin,"mount and helmet clearance");
                var wheel=body.GetNode<MeshInstance3D>("Driver/Wheel");
                var left=body.GetNode<Node3D>("Driver/Sleeve1");
                var right=body.GetNode<Node3D>("Driver/Sleeve3");
                Vector3 Grip(Node3D arm)=>wheel.Transform.AffineInverse()*(arm.Transform*Vector3.Back);
                var l=Grip(left);
                var r=Grip(right);
                Check(l.X<-.1f && r.X>.1f,"grips start on opposite sides");
                var material=(ShaderMaterial)wheel.MaterialOverride;
                foreach(byte count in new byte[]{0,1,2,3,4,5,0})
                {
                    body.SetRevLights(RaceCar.LightCount(count==0?.14f:.45f+count*.1f+.001f));
                    using var level=material.GetShaderParameter("rev_lights");
                    Check(body.RevLights==count && level.AsSingle()==count,"wheel lamp level "+count);
                }
                foreach(int hz in new[]{30,60})
                {
                    for(int i=0;i<hz;i++)
                    {
                        float steer=MathF.Sin(i*Mathf.Tau/hz);
                        body.Animate(.1f,steer*.38f,i<hz/2);
                        body.PoseDriver(steer,steer*5,i<hz/2?-5:2,1f/hz);
                        Check(l.DistanceTo(Grip(left))<.0001f && r.DistanceTo(Grip(right))<.0001f,"hand slip");
                        if(i==hz/4 || i==3*hz/4) Check(wheel.Basis.X.Y*steer<-.45f,"wheel direction");
                        body.MountLens(camera);
                        Check(camera.Transform.IsEqualApprox(expected.Value),"driver drift");
                        body.MountLens(camera,RaceCar.MountLoad(steer*5,i<hz/2?-5:2,.08f));
                        var difference=camera.Basis.GetRotationQuaternion().AngleTo(expected.Value.Basis.GetRotationQuaternion());
                        Check(camera.Position.IsEqualApprox(expected.Value.Origin) && difference<Mathf.DegToRad(1.51f),"bounded load");
                        CheckProjection(body,wheel);
                        frames++;
                    }
                    runs++;
                }
                body.MountLens(camera);
                if(capture!=null) await capture($"Mount-{kind}-{v}-{(female?"F":"M")}");
                body.CabinView(false);
                Check(helmet.Visible,"helmet restored");
                body.Free();
            }
        }
        EndSession();
        GD.Print(FormattableString.Invariant($"Onboard clearance · left mirror={glassMargin:F1}, wheel lights={lampMargin:F1} canvas units"));
        await VerifyMountedRoutes(capture);
        GD.Print($"Onboard passed · {runs} chassis/driver/rate cases, {frames} frames · AI/manual, pad, keyboard, pointer, replay, recovery and practice");
    }
}

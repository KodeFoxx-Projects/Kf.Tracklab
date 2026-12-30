using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    static MeshInstance3D[] ServiceWheels(RaceCar car) =>
        new[]{"FrontLeftWheel","FrontRightWheel","RearLeftWheel","RearRightWheel"}
            .Select(name=>car.GetNode<MeshInstance3D>(name)).ToArray();

    // Sample the visual timeline independently of the simulated stop in --surface-probe.
    async Task VerifyPitCrew(Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Pit crew checks require a test profile");
        if(OS.GetCmdlineUserArgs().Contains("--crew-clearance"))
        {
            VerifyCrewClearance();
            return;
        }
        VerifyServicePan();
        SetProcess(false);
        if(OS.GetCmdlineUserArgs().Contains("--pit-damaged-motion"))
        {
            await VerifyDamagedPit();
            return;
        }
        var car=new RaceCar { PitAssets=pitAssets };
        // Repeat the full service matrix with every worker at the same
        // height. This catches panel grips hidden by the tall default fitter.
        var requested=OS.GetCmdlineUserArgs().FirstOrDefault(s=>s.StartsWith("--crew-height=",StringComparison.Ordinal));
        if(requested!=null)
        {
            if(!int.TryParse(requested["--crew-height=".Length..],out int height) || height is <163 or >189)
                throw new InvalidOperationException("Crew height must be 163 to 189 cm");
            var roster=Enumerable.Range(0,CrewLook.Count)
                .Select(i=>CrewLook.Default(i) with{Height=height,Chest=2}).ToArray();
            if(!garage.SaveCrew(roster)) throw new InvalidOperationException("Cannot save test crew");
            car.CrewGarage=garage;
            GD.Print($"Crew extremes · {height} cm · {roster.Length} workers · Full");
        }
        AddChild(car);
        int checks=0,steps=0;
        float maxDrift=0;
        float maxHubError=0,maxGunError=0,maxJackError=0;
        int panelGrips=0,crewSweeps=0;
        float maxPanelError=0,minHelmetGap=float.MaxValue;
        static Vector3 Joint(Node3D worker,string name)
        {
            var rig=(Skeleton3D)worker.FindChildren("*","Skeleton3D",true,false).Single();
            return rig.ToGlobal(rig.GetBoneGlobalPose(rig.FindBone(name)).Origin);
        }
        static float GripError(Node3D worker,Node3D tool,Vector3 left,Vector3 right) =>
            Math.Max(Joint(worker,"HandL").DistanceTo(tool.ToGlobal(left)),Joint(worker,"HandR").DistanceTo(tool.ToGlobal(right)));
        foreach(var type in Enum.GetValues<CarClass>())
        for(int variant=0;variant<Garage.ModelCount((int)type);variant++)
        {
            car.Setup(type,variant);
            var wheels=ServiceWheels(car);
            var hubs=wheels.Select(w=>w.Position).ToArray();
            var layers=wheels.Select(w=>w.Layers).ToArray();
            foreach(int side in new[]{-1,1})
            foreach(bool low in new[]{false,true})
            foreach(bool repair in new[]{false,true})
            {
                var dry=TyreOptions.Default(type);
                float routine=PitService.RoutineSeconds(type),scale=routine/4;
                var work=repair ? new PitService(PitWork.Repair,routine+8,4,.2f,1,TyreCompound.Wet,dry)
                    : new PitService(PitWork.Routine,routine,0,.4f,.56f,dry,TyreCompound.Wet);
                car.SetCompound(work.OldSet);
                var colour=repair?new Color("162546"):new Color("f5edcd");
                car.SetLivery(0,Colors.Red,Colors.White,Colors.Yellow);
                var parked=new Transform3D(Basis.FromEuler(new(.02f,side*.8f,side*.04f)),new(21,3,7));
                void Check(bool ok,string detail)
                {
                    if(!ok) throw new InvalidOperationException($"Crew · {type} {variant} · side {side} · low {low} · {work.Reason} · {detail}");
                }
                void Pose(float elapsed)
                {
                    car.Transform=parked;
                    car.ServicePose(work,work.Duration-elapsed,side,low);
                }
                static Vector3 Ink(MeshInstance3D tyre)=>((ShaderMaterial)tyre.MaterialOverride)
                    .GetShaderParameter("sidewall").AsVector3();
                car.Transform=parked.TranslatedLocal(Vector3.Back*18);
                car.StageService(parked,side,low,work.OldSet);
                var crew=car.GetNode<Node3D>("PitCrew");
                var spare=crew.GetNode<MeshInstance3D>("Incoming0");
                var initial=Ink(spare);
                car.Transform=parked.TranslatedLocal(Vector3.Back*7);
                car.StageService(parked,side,low,work.NewSet);
                Check(crew.GlobalPosition.DistanceTo(parked.Origin)<.001f && initial!=Ink(spare) &&
                    Ink(wheels[0])==initial,"stationary crew and revised spare on approach");
                if(repair)
                {
                    car.Crush(0,20,0);
                    car.BreakParts(0,14,false,true);
                    car.DamageWheel(0,true,50);
                    car.DamageWheel(3,false,30);
                    car.ClearDebris();
                    Check(car.DetachedWheelCount==1 && car.TornTyreCount==1,"lost and punctured tyres");
                }
                Pose(.8f*scale);
                Check(crew.IsVisibleInTree() && Math.Abs(car.Position.DistanceTo(parked.Origin)-.085f)<.001f,"lift");
                // Isolate each worker at the actual service pose. A nearby
                // gunner must not mask a missing contact on the panel team.
                {
                    var workers=crew.GetChildren().OfType<Mechanic>().Where(person=>person.Visible).ToArray();
                    foreach(var person in workers) person.Hide();
                    foreach(var person in workers)
                    {
                        person.Show();
                        var centre=person.GlobalPosition+Vector3.Up*.4f;
                        var point=centre+Vector3.Right*2;
                        var velocity=Vector3.Right*42;
                        car.DeflectCrew(centre-Vector3.Right*2,ref point,ref velocity,.36f);
                        Check(point.X<centre.X-.68f && velocity.X<0,"loose tyre at "+person.Name);
                        crewSweeps++;
                        person.Hide();
                    }
                    foreach(var person in workers) person.Show();
                }
                car.SetLivery(0,colour,colour,colour);
                var uniforms=crew.FindChildren("Uniform*","MeshInstance3D",true,false)
                    .Cast<MeshInstance3D>().Where(s=>s.IsVisibleInTree()).ToArray();
                bool fullTeam=type is CarClass.Formula or CarClass.Truck or CarClass.MonsterTruck;
                Check(uniforms.Length==(fullTeam?17:11)+(repair?3:0),"complete team");
                Check(uniforms.Select(s=>s.Name).Distinct().Count()==4,"four crew builds");
                foreach(var suit in uniforms)
                {
                    Color Swatch(string slot)
                    {
                        int index=Enumerable.Range(0,suit.Mesh.GetSurfaceCount())
                            .Single(i=>suit.Mesh.SurfaceGetMaterial(i).ResourceName==slot);
                        return ((StandardMaterial3D)suit.GetActiveMaterial(index)).AlbedoColor;
                    }
                    Check(Swatch("Primary").IsEqualApprox(colour) && !Swatch("Secondary").IsEqualApprox(colour) &&
                        !Swatch("Accent").IsEqualApprox(colour),"live repaint and contrast on every uniform");
                }
                for(int i=0;i<2;i++)
                {
                    if(fullTeam)
                    {
                        var front=Joint(crew.GetNode<Node3D>($"Fitter{i}"),"Pelvis");
                        var rear=Joint(crew.GetNode<Node3D>($"Fitter{i+2}"),"Pelvis");
                        Check(front.DistanceTo(rear)>.4f && crew.GetNode<Node3D>($"Receiver{i}").IsVisibleInTree(),
                            "separate wheel fitters and garage receivers");
                    }
                    var jack=crew.GetNode<Node3D>($"Jack{i}");
                    Check(jack.IsVisibleInTree(),"jack at both ends");
                    maxJackError=Math.Max(maxJackError,GripError(crew.GetNode<Node3D>($"Operator{i}"),jack,
                        new(-.185f,.625f,1),new(.185f,.625f,1)));
                }
                for(int i=0;i<4;i++)
                {
                    var worker=crew.GetNode<Node3D>($"Gunner{i}");
                    var gun=crew.GetNode<Node3D>($"Gun{i}");
                    maxGunError=Math.Max(maxGunError,GripError(worker,gun,new(-.08f,-.045f,.1f),new(0,-.10f,.205f)));
                    var offset=car.ToLocal(gun.GlobalPosition)-hubs[i];
                    Check(worker.IsVisibleInTree() && gun.IsVisibleInTree() && offset.X*hubs[i].X>0 &&
                        Math.Abs(offset.Y)<.03f && Math.Abs(offset.Z)<.03f,"gun aligned with hub "+i);
                }
                Check(maxGunError<.002f && maxJackError<.002f,"glove placement on guns and jacks");
                if(!repair && variant==0)
                    CheckFootwork(crew,scale,Pose,Check,ref steps,ref maxDrift);
                if(!repair) CheckCrewActing(car,crew,scale,Pose,Check,ref maxGunError);
                Pose(1.55f*scale);
                var paused=crew.GetNode<Node3D>("Incoming0").GlobalTransform;
                Pose(1.55f*scale);
                Check(paused.IsEqualApprox(crew.GetNode<Node3D>("Incoming0").GlobalTransform),"paused exchange");
                for(int i=0;i<4;i++)
                {
                    var outgoing=crew.GetNode<MeshInstance3D>($"Outgoing{i}");
                    var incoming=crew.GetNode<MeshInstance3D>($"Incoming{i}");
                    Check(wheels[i].Layers==0 && outgoing.IsVisibleInTree()==(!repair || i!=0) &&
                        outgoing.Mesh==wheels[i].Mesh && incoming.IsVisibleInTree() &&
                        outgoing.GlobalPosition.DistanceTo(incoming.GlobalPosition)>.3f,"separate tyres at corner "+i);
                    Check(Ink(outgoing)==Ink(wheels[i]) && Ink(incoming)!=Ink(outgoing),"separate compound markings "+i);
                }
                Pose(2.5f*scale);
                for(int i=0;i<4;i++)
                {
                    var centre=car.ToLocal(crew.GetNode<Node3D>($"Incoming{i}").GlobalPosition);
                    maxHubError=Math.Max(maxHubError,centre.DistanceTo(hubs[i]));
                    Check(maxHubError<.0001f,"replacement seated at hub "+i);
                }
                if(repair)
                {
                    float start=.48f*routine,span=work.Duration-.2625f*routine-start;
                    var damaged=crew.GetNode<MeshInstance3D>("NoseDamaged");
                    var replacement=crew.GetNode<MeshInstance3D>("NoseReplacement");
                    var front=car.GetNode<MeshInstance3D>("Front");
                    var rear=car.GetNode<MeshInstance3D>("Rear");
                    var gun=crew.GetNode<Node3D>("Gun0");
                    float inspectAt=2.57f*scale;
                    Pose(inspectAt);
                    var seated=gun.Position;
                    var soundCorner=crew.GetNode<Node3D>("Gun1").Position;
                    for(int cycle=0;cycle<2;cycle++)
                    {
                        Pose(inspectAt+(cycle+.5f)*8/9);
                        Check(seated.DistanceTo(gun.Position)>.3f &&
                            soundCorner.IsEqualApprox(crew.GetNode<Node3D>("Gun1").Position),"inspect only damaged hub");
                        Pose(inspectAt+(cycle+1)*8f/9);
                        Check(seated.DistanceTo(gun.Position)<.001f,"reseat tool at hub");
                    }
                    Check(crew.GetNode<MeshInstance3D>("TailReplacement").IsVisibleInTree() &&
                        !crew.GetNode<MeshInstance3D>("TailDamaged").Visible && !rear.Visible,
                        "missing rear panel only gets a replacement");
                    // Measure against the moving geometry, independently of
                    // the target chosen by the arm solver.
                    void CheckPanel(string role,MeshInstance3D part)
                    {
                        var worker=crew.GetNode<Mechanic>(role);
                        var vertices=part.Mesh.GetFaces();
                        foreach(var hand in new[]{"HandL","HandR"})
                        {
                            var point=part.ToLocal(Joint(worker,hand));
                            float gap=float.MaxValue;
                            for(int i=0;i<vertices.Length;i++)
                            {
                                var a=vertices[i];
                                var b=vertices[i%3==2?i-2:i+1];
                                if(a==b) continue;
                                gap=Math.Min(gap,point.DistanceTo(Geometry3D.GetClosestPointToSegment(point,a,b)));
                            }
                            maxPanelError=Math.Max(maxPanelError,gap);
                            Check(gap<.002f,"missed panel grip "+role+" "+hand);
                            panelGrips++;
                        }
                        var bounds=part.Mesh.GetAabb();
                        var delta=(worker.HelmetCentre-part.Position-bounds.GetCenter()).Abs()-bounds.Size*.5f;
                        minHelmetGap=Math.Min(minHelmetGap,delta.Max(Vector3.Zero).Length());
                        Check(minHelmetGap>.19f,"helmet clearance "+role);
                    }
                    foreach(float phase in new[]{.20f,.24f,.30f,.43f,.58f,.65f,.73f,.80f,.83f})
                    {
                        Pose(start+span*phase);
                        CheckPanel("NoseRemoval",damaged);
                        CheckPanel("NoseFitter",replacement);
                        if(phase<.68f) CheckPanel("TailFitter",crew.GetNode<MeshInstance3D>("TailReplacement"));
                    }
                    Pose(start+span*.43f);
                    Check(front.Layers==0 && damaged.Mesh==front.Mesh && damaged.Mesh!=replacement.Mesh &&
                        damaged.IsVisibleInTree() && replacement.IsVisibleInTree() &&
                        damaged.Position.DistanceTo(replacement.Position)>3,"folded panel carried out");
                    var moved=damaged.Transform;
                    Pose(start+span*.43f);
                    Check(moved==damaged.Transform,"frozen repair");
                    Pose(start+span*.65f);
                    Check(Math.Abs(replacement.Position.X) is >.15f and <2.3f,"carry spare towards nose");
                    Pose(start+span*.84f);
                    Check(replacement.Position.DistanceTo(new Vector3(0,.085f,0))<.001f,
                        "replacement seated at original position on lift");
                    Pose(routine);
                    Check(crew.IsVisibleInTree() && car.Position.DistanceTo(parked.Origin)>.08f,"repair holds lift");
                }
                Pose(work.Duration-.35f*scale);
                Check(car.Transform.IsEqualApprox(parked) && car.DetachedWheelCount==0 && car.TornTyreCount==0,
                    "repaired and lowered before release");
                if(repair)
                    Check(car.DetachedPartCount==0 && car.GetNode<MeshInstance3D>("Front").Layers!=0 &&
                        car.GetNode<MeshInstance3D>("Rear").Visible && !crew.GetNode<Node3D>("NoseReplacement").Visible &&
                        !crew.GetNode<Node3D>("NoseDamaged").Visible,"one complete shell at release");
                Pose(work.Duration);
                Check(car.Transform.IsEqualApprox(parked) && !crew.IsVisibleInTree() &&
                    wheels.All(w=>w.IsVisibleInTree()) && wheels.Select(w=>w.Layers).SequenceEqual(layers) &&
                    car.Compound==work.OldSet,
                    "release without altering the simulated set");
                Pose(1.55f*scale);
                Pose(work.Duration);
                Check(!crew.IsVisibleInTree() && wheels.Select(w=>w.Layers).SequenceEqual(layers),
                    "cancel during exchange restores all wheel layers");
                if(fullTeam && !repair)
                {
                    var tyre=crew.GetNode<Node3D>(side<0?"Outgoing0":"Outgoing1");
                    Vector3 Return(int take)
                    {
                        car.ServiceVariation=take;
                        Pose(3.35f*scale);
                        var point=tyre.Position;
                        Pose(work.Duration);
                        return point;
                    }
                    var first=Return(0);
                    var second=Return(1);
                    var third=Return(2);
                    Check(first!=second && second!=third && first!=third && first.IsEqualApprox(Return(0)),
                        "three repeatable garage return paths");
                }
                checks++;
            }
        }
        VerifyBankedService(car);
        car.Free();
        GD.Print($"Pit repair passed · {checks/2} folded noses and missing rear panels · pickup, fit and release");
        GD.Print($"Pit crew tyre clearance passed · {crewSweeps} individual sweeps");
        GD.Print($"Pit repair grips · {panelGrips} hands · maximum gap {maxPanelError*1000:F3} mm · helmet centres at least {minHelmetGap*1000:F1} mm clear");
        GD.Print($"Pit footwork passed · {steps} support samples · peak planted drift {maxDrift*1000:F3} mm");
        GD.Print($"Pit crew peak grip offsets · wheel gun {maxGunError*1000:F3} mm · jack {maxJackError*1000:F3} mm");
        if(DisplayServer.GetName()!="headless") await CapturePitCrew(capture);
        await VerifyPitViews(capture);
        GD.Print($"Pit crew probe passed · {checks} stops · both pit sides and detail levels · routine and extended repair · max hub offset {maxHubError*1000:F4} mm");
    }

    // Sample the imported, animated skeleton in the bay, independent of the
    // raised car. Compare against the start of each stance, not the last tick.
    static void CheckFootwork(Node3D crew,float scale,Action<float> pose,Action<bool,string> check,
        ref int samples,ref float maxDrift)
    {
        var workers=crew.GetChildren().OfType<Mechanic>().Where(w=>w.Visible).Select(w=>
        {
            var rig=(Skeleton3D)w.FindChildren("*","Skeleton3D",true,false).Single();
            return (w,rig,left:rig.FindBone("BootL"),right:rig.FindBone("BootR"),hips:rig.FindBone("Pelvis"));
        }).ToArray();
        var anchors=new Vector3?[workers.Length*2];
        var rises=new float[workers.Length];
        var lifts=new int[workers.Length];
        var inverse=crew.GlobalTransform.AffineInverse();
        for(int frame=0;frame<192;frame++)
        {
            pose(frame*scale/48);
            for(int i=0;i<workers.Length;i++)
            {
                var (worker,rig,l,r,hips)=workers[i];
                var toBay=inverse*rig.GlobalTransform;
                float height=(toBay*rig.GetBoneGlobalPose(hips).Origin).Y;
                if(frame==0) rises[i]=height;
                if(frame==38 && worker.Name.ToString().StartsWith("Gunner"))
                    check(rises[i]-height>.29f,"gun operator lowers into stance");
                check(worker.LeftLift<.0001f || worker.RightLift<.0001f,"both boots airborne");
                for(int f=0;f<2;f++)
                {
                    int slot=i*2+f;
                    if((f==0?worker.LeftLift:worker.RightLift)>.00001f)
                    {
                        if(anchors[slot]!=null) lifts[i]++;
                        anchors[slot]=null;
                        continue;
                    }
                    var point=toBay*rig.GetBoneGlobalPose(f==0?l:r).Origin;
                    if(anchors[slot] is {} planted)
                    {
                        float drift=point.DistanceTo(planted);
                        maxDrift=Math.Max(maxDrift,drift);
                        if(drift>.001f) check(false,$"{worker.Name} boot {f} shifted {drift*1000:F2} mm at {frame}");
                        samples++;
                    }
                    else anchors[slot]=point;
                }
            }
        }
        check(lifts.All(n=>n>0),"all crew members take a step");
        pose(.8f*scale);
    }

    // The pit straight is level across its width. Stage the same service on
    // Highbank's actual crossfall, facing both ways, to catch a world-Y lift
    // or a spare tyre grounded against the wrong side of the car.
    void VerifyBankedService(RaceCar car)
    {
        Switch(examples.Single(t=>t.Name=="Highbank Oval").Copy());
        car.DebrisHeight=world.HeightAt;
        var bank=layout.Road.First(s=>Math.Abs(s.Banking)>13.9f);
        int stops=0;
        float maxError=0;
        foreach(var type in Enum.GetValues<CarClass>())
        for(int variant=0;variant<Garage.ModelCount((int)type);variant++)
        {
            car.Setup(type,variant);
            var wheels=ServiceWheels(car);
            float duration=PitService.RoutineSeconds(type);
            var work=new PitService(PitWork.Routine,duration,0,0,0,TyreOptions.Default(type),TyreCompound.Wet);
            foreach(int side in new[]{-1,1})
            foreach(bool low in new[]{false,true})
            {
                PlaceCar(car,bank.Position,bank.Tangent*side);
                var parked=car.Transform;
                var normal=parked.Basis.Y;
                void Check(bool ok,string detail)
                {
                    if(!ok) throw new InvalidOperationException($"Banked service · {type} {variant} · {side} · low {low} · {detail}");
                }
                Check(parked.Basis.X.Y*side>.23f,"missing or reversed road roll");
                void Pose(float phase)
                {
                    car.Transform=parked;
                    car.ServicePose(work,duration*(1-phase/4),side,low);
                }
                void Contact(Node3D wheel,float radius,float lift)
                {
                    var p=wheel.GlobalPosition-normal*(radius+lift);
                    float error=Math.Abs(p.Y-world.HeightAt(new V(p.X,p.Z)));
                    maxError=Math.Max(maxError,error);
                    // The wheelbase spans a curved surface, not a single plane.
                    Check(error<.010f,$"{wheel.Name} ground error {error*1000:F2} mm");
                }
                Pose(.8f);
                var crew=car.GetNode<Node3D>("PitCrew");
                Check(crew.GlobalPosition.DistanceTo(parked.Origin)<.001f &&
                    car.Position.DistanceTo(parked.Origin+normal*.085f)<.001f,"lift normal");
                for(int i=0;i<2;i++)
                {
                    var jack=crew.GetNode<Node3D>($"Jack{i}");
                    Check(Math.Abs((jack.GlobalPosition-parked.Origin).Dot(normal)-.210f)<.001f,"jack travel");
                }
                foreach(var wheel in wheels) Contact(wheel,wheel.Position.Y,.085f);
                Pose(2.5f);
                for(int i=0;i<4;i++)
                {
                    Contact(crew.GetNode<Node3D>($"Outgoing{i}"),wheels[i].Position.Y,0);
                    Contact(crew.GetNode<Node3D>($"Incoming{i}"),wheels[i].Position.Y,.085f);
                }
                Pose(4);
                Check(!crew.Visible && car.Transform.IsEqualApprox(parked),"release");
                foreach(var wheel in wheels) Contact(wheel,wheel.Position.Y,0);
                stops++;
            }
        }
        GD.Print($"Banked service passed · {stops} stops on {bank.Banking:F1}° Highbank surface · max tyre height error {maxError*1000:F2} mm");
    }

    // Trigger a driveable fault before pit entry, then use the real service
    // lock and release. Keep capture readback out of timing runs.
    async Task VerifyDamagedPit()
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Damaged service · "+detail);
        }
        bool render=DisplayServer.GetName()!="headless";
        bool movie=render && OS.GetCmdlineUserArgs().Contains("--pit-service-frames");
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.GT;
        program=RunPlan.Push;
        autopilot=mechanicalTrouble=true;
        PrepareRace();
        selectedTyres=TyreCompound.Hard;
        conditions=0;
        StartSession();
        muted=true;
        hudHidden=false;
        sound.Silence(true);
        SetBroadcast(0);
        SetCinematicFocus(0,0,0);
        CameraMode(Chase.Chase);
        for(int i=0;i<120*480 && !race.ArrivingAtPit;i++)
        {
            race.Step(StepTime,0,0,0);
            if(race.Lap>0 && !race.PitRequested && race.Speed<45 && Math.Abs(race.LateralG)<1 && race.Slip<.4f)
                race.AddKerbStress(3,1);
        }
        Check(race.ArrivingAtPit && race.Damage>0 && race.SuspensionWheel>=0 &&
            race.QueueTyres(TyreCompound.Soft),"suspension fault and pit approach");
        int corner=race.SuspensionWheel;
        ResetRadio();
        phaseBefore=race.Phase;
        // A direct jump to a locked service defers the first Chase draw to
        // release. Render the approach separately when measuring that cut.
        bool approach=render && !movie && OS.GetCmdlineUserArgs().Contains("--pit-approach");
        bool focused=true;
        ulong previous=Time.GetTicksUsec(),staging=0,stagingCpu=0,peak=0,cpu=0,first=0;
        int approachFrames=0;
        for(int i=0;i<120*80 && race.ServiceRemaining==0;i++)
        {
            ulong start=approach?Time.GetTicksUsec():0;
            TickSession(StepTime);
            if(!approach || race.ServiceRemaining>0) continue;
            cpu+=Time.GetTicksUsec()-start;
            if(i%2!=0) continue;
            bool waiting=model.GetNodeOrNull<Node3D>("PitCrew")?.Visible==true;
            Check(waiting==(V.DistanceSquared(race.Position,race.Bay.Position)<80*80),"waiting crew at "+i);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            ulong now=Time.GetTicksUsec(),duration=now-previous;
            if(approachFrames++==0) first=duration;
            else peak=Math.Max(peak,duration);
            if(waiting && staging==0) { staging=duration; stagingCpu=cpu; }
            previous=now;
            cpu=0;
            focused&=GetWindow().HasFocus();
        }
        if(approach) Check(staging>0 && approachFrames>0,"approach draw");
        var work=race.LastService;
        Check(work.Reason==PitWork.Suspension && work.Duration==14 && work.OldSet==TyreCompound.Hard &&
            work.NewSet==TyreCompound.Soft && beforeService==Chase.Chase,"lock and work order");
        var crew=model.GetNode<Node3D>("PitCrew");
        var tool=crew.GetNode<Node3D>("Gun"+corner);
        var wheels=ServiceWheels(model);
        var outgoing=Enumerable.Range(0,4).Select(i=>crew.GetNode<MeshInstance3D>("Outgoing"+i)).ToArray();
        var incoming=Enumerable.Range(0,4).Select(i=>crew.GetNode<MeshInstance3D>("Incoming"+i)).ToArray();
        int frames=0,release=-1,checks=0;
        float min=float.MaxValue,max=float.MinValue;
        var intervals=new List<double>();
        ulong last=0,holdFrame=0,releaseFrame=0;
        for(int tick=0;tick<=120*15;tick++)
        {
            if(tick>0) TickSession(StepTime);
            bool working=race.ServiceRemaining>0;
            Check((!working || crew.Visible) && model.Compound==race.Compound &&
                race.Compound==(working?work.OldSet:work.NewSet),"mount and crew at "+tick);
            if(working)
            {
                Check(Math.Abs(work.Duration-race.ServiceRemaining-tick*StepTime)<.002f &&
                    serviceView==PitView.Wide && tvShot==TvShot.Pit,"hold clock and pan at "+tick);
                for(int i=0;i<4;i++)
                {
                    bool swapped=wheels[i].Layers==0;
                    Check(swapped==outgoing[i].Visible && incoming[i].IsVisibleInTree(),"tyre count at "+tick);
                    if(race.ServiceRemaining<1.5f)
                        Check(incoming[i].GlobalPosition.DistanceTo(wheels[i].GlobalPosition)<.002f,"hub fit "+i);
                    checks++;
                }
                if(tick is >840 and <1200)
                {
                    min=Math.Min(min,tool.Position.X);
                    max=Math.Max(max,tool.Position.X);
                }
            }
            else if(release<0)
            {
                release=tick;
                Check(race.CompletedStops==1 && race.Damage==0 && race.SuspensionWheel<0 &&
                    wheels.All(w=>w.Visible && w.Layers!=0) && crew.Visible && angle==Chase.Chase &&
                    Math.Abs((releaseTick-serviceStartTick)*StepTime-work.Duration)<.01f,"clear release");
            }
            if(!render || tick%(movie?8:2)!=0) continue;
            QueueRedraw();
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            if(movie)
            {
                using var image=GetViewport().GetTexture().GetImage();
                Check(image.SavePng(ProbePath($"Builds/PitCrew-Damaged-{frames++:D3}.png"))==Error.Ok,"frame write");
            }
            else
            {
                ulong now=Time.GetTicksUsec();
                if(last!=0) intervals.Add((now-last)*.001);
                else holdFrame=now-previous;
                if(release>=0 && releaseFrame==0) releaseFrame=now-last;
                last=now;
                focused&=GetWindow().HasFocus();
            }
        }
        Check(release>=0 && max-min>.1f && checks>=4*1679,"full repair travel and release");
        if(intervals.Count>0)
        {
            if(approach)
                GD.Print($"Pit damaged approach · focused {focused} · {approachFrames} draws · first Chase ms {first*.001:F2} · after first peak {peak*.001:F2} · staging {staging*.001:F2} (CPU {stagingCpu*.001:F2}) · lock {holdFrame*.001:F2} · release {releaseFrame*.001:F2}");
            int worst=intervals.IndexOf(intervals.Max())+1;
            intervals.Sort();
            GD.Print($"Pit damaged frames · focused {focused} · {intervals.Count} intervals ms mean {intervals.Average():F2} p95 {intervals[(95*intervals.Count-1)/100]:F2} max {intervals[^1]:F2} at tick {worst*2} · over 50 ms {intervals.Count(x=>x>50)}");
        }
        GD.Print($"Damaged service passed · {work.Reason} · {work.OldSet} → {model.Compound} · corner {corner} · {checks} wheel checks · travel {max-min:F3} m · release {release} ticks · {frames} frames");
        EndSession();
    }

    // Time the HUD and release against the actual 120 Hz service, independently
    // of the parked comparison frames above. Optional frames are sampled at
    // 60 Hz so encoding them at 30 fps gives a half-speed inspection clip.
    async Task VerifyPitViews(Func<string,Task> capture)
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Pit views · "+detail);
        }
        bool render=DisplayServer.GetName()!="headless";
        bool movie=render && OS.GetCmdlineUserArgs().Contains("--pit-service-frames");
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        program=RunPlan.Push;
        autopilot=true;
        PrepareRace();
        conditions=0;
        selectedTyres=TyreCompound.Medium;
        StartSession();
        muted=true;
        hudHidden=false;
        sound.Silence(true);
        SetBroadcast(0);
        SetCinematicFocus(0,0,0);
        CameraMode(Chase.Chase);
        // Skip the out lap only. The lock, service, camera changes and exit
        // all run through normal TickSession, including compound updates.
        for(int i=0;i<120*480 && !race.ArrivingAtPit;i++)
        {
            race.Step(StepTime,0,0,0);
            if(race.Lap>0 && !race.PitRequested) race.RequestPit();
        }
        Check(race.ArrivingAtPit && race.QueueTyres(TyreCompound.Soft),"approach and queue Soft");
        ResetRadio();
        phaseBefore=race.Phase;
        for(int i=0;i<120*80 && race.ServiceRemaining==0;i++) TickSession(StepTime);
        var work=race.LastService;
        Check(race.ServiceRemaining>0 && work.OldSet==TyreCompound.Medium &&
            work.NewSet==TyreCompound.Soft && ActiveRaceCamera==0 && angle==Chase.Director &&
            beforeService==Chase.Chase && tvShot==TvShot.Pit && race.AutoDrive,"TV cut at lock");
        await capture("PitCrew-HudLock");
        var crew=model.GetNode<Node3D>("PitCrew");
        var marshal=crew.GetNode<Mechanic>("Lollipop");
        var pitWall=model.GetNode<Node3D>("PitWall");
        Check(pitWall.IsVisibleInTree() && pitWall.GetChildren().OfType<Mechanic>().Count()==2 &&
            pitWall.GetNode<MeshInstance3D>("Workstation").IsVisibleInTree(),"engineers on duty");
        var disc=marshal.GetNode<MeshInstance3D>("PitSignal");
        bool Green()=>disc.Basis.Y.Z<-.999f;
        var stop=disc.GlobalPosition;
        Check(!Green(),"hold board at lock");
        void KeyCamera()
        {
            using var key=new InputEventKey{Keycode=Key.C,Pressed=true};
            RaceInput(key);
        }
        void PadCamera()
        {
            selectedPad=17;
            using var button=new InputEventJoypadButton{Device=selectedPad,ButtonIndex=padButtons[0],Pressed=true};
            Check(HandlePad(button),"mapped camera action");
            selectedPad=-1;
            usingPad=false;
        }
        var wide=camera.Transform;
        KeyCamera();
        var wheel=camera.Transform;
        Check(serviceView==PitView.Wheel && wheel!=wide,"keyboard selects low wheel");
        PadCamera();
        Check(serviceView==PitView.Onboard && camera.Transform!=wheel,"controller selects onboard");
        var held=(race.ServiceRemaining,camera.Transform);
        PauseRace(true);
        TickSession(.1);
        Check(held==(race.ServiceRemaining,camera.Transform),"freeze onboard while paused");
        PauseRace(false);
        await capture("PitCrew-HudPausedResume");
        var buttonPosition=new Vector2(Size.X/2+40,39);
        Check(Hit(buttonPosition)?.Click!=null,"pointer reaches overhead camera");
        foreach(bool down in new[]{true,false})
        {
            using var click=new InputEventMouseButton{Position=buttonPosition,ButtonIndex=MouseButton.Left,Pressed=down};
            _GuiInput(click);
        }
        Check(serviceView==PitView.Overhead && camera.Position.DistanceTo(model.Position)>9,"pointer selects overhead");
        KeyCamera();
        Check(serviceView==PitView.Wide && camera.Transform.IsEqualApprox(wide),"wide view wraps");
        int frames=0;
        bool released=false,signalled=false;
        for(int tick=0;tick<120*6;tick+=2)
        {
            if(tick>0) TickSession(2*StepTime);
            bool working=race.ServiceRemaining>0;
            Check(crew.Visible && model.Compound==race.Compound &&
                race.Compound==(working?work.OldSet:work.NewSet),"mounted set and release at tick "+tick);
            if(working)
            {
                Check(Math.Abs(work.Duration-race.ServiceRemaining-tick*StepTime)<.001f,"service clock drift");
                Check(race.Speed==0 && race.Position==race.Bay.Position,"car moved before release");
                if(Green() && !signalled)
                {
                    Check(crew.GetChildren().OfType<Mechanic>()
                        .Where(person=>person.Visible).All(person=>Math.Abs(person.Position.X)>1.3f),
                        "turn signal only after the crew steps clear");
                    signalled=disc.GlobalPosition.Y>stop.Y+1;
                }
                if(tick==48 || tick==120 || tick==216 || tick==288) KeyCamera();
                if(tick==88 || tick==168 || tick==240 || tick==336)
                {
                    await capture("PitCrew-Hud"+serviceView);
                    GD.Print($"Pit camera {serviceView} · tick {tick} · elapsed {work.Duration-race.ServiceRemaining:F3} · mounted {model.Compound}");
                }
            }
            if(movie)
            {
                QueueRedraw();
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                using var image=GetViewport().GetTexture().GetImage();
                Check(image.SavePng(ProbePath($"Builds/PitCrew-Clock-{frames++:D3}.png"))==Error.Ok,"frame write");
            }
            if(working) continue;
            if(!released)
            {
                released=true;
                Check(releaseTick>=0 && serviceView==null && ActiveRaceCamera==(int)Chase.Chase &&
                    race.CompletedStops==1 && Math.Abs((releaseTick-serviceStartTick)*StepTime-work.Duration)<.01f,
                    "release clock and previous driving camera");
                await capture("PitCrew-HudRelease");
            }
            if(!movie || tick>=work.Duration*120+48) break;
        }
        Check(released && signalled && Green() && releaseTick>=0 && race.ServiceRemaining==0 && crew.Visible,
            "raised green before release and crew held at bay");
        KeyCamera();
        Check(angle==Chase.Aerial,"driving camera shortcut restored");
        PadCamera();
        Check(angle==Chase.Circuit,"mapped control restored");
        var bay=crew.GlobalPosition;
        var station=marshal.GlobalPosition;
        race.AutoDrive=false;
        for(int i=0;i<30;i++) TickSession(.1);
        Check(crew.Visible && marshal.GlobalPosition.DistanceTo(station)<.002f,"wait for manual pull-away");
        race.AutoDrive=true;
        bool walking=false,inside=false;
        for(int i=0;i<200 && crew.Visible;i++)
        {
            TickSession(.1);
            if(!crew.Visible) break;
            Check(crew.GlobalPosition.DistanceTo(bay)<.002f,"crew moved with departing car");
            if(marshal.Position.X*layout.PitSide>1 && marshal.Visible) walking=true;
            if(marshal.Position.X*layout.PitSide+race.Bay.Offset>11)
                inside=crew.GetChildren().OfType<Mechanic>().Count(person=>person.Visible)==17;
        }
        Check(walking && inside,"marshal enters the garage with the entire crew still present");
        GD.Print($"Pit timeline passed · {work.Duration:F2} s · {work.OldSet} → {model.Compound} · {(releaseTick-serviceStartTick)} ticks · {frames} frames");
        VerifyPitPaint(Check);
        EndSession();
        VerifyPitRestore(Check);
    }

    void VerifyPitRestore(Action<bool,string> check)
    {
        carClass=CarClass.Formula;
        autopilot=true;
        StartSession();
        int stops=0;
        foreach(var prior in Enum.GetValues<Chase>())
        foreach(bool cancel in new[]{false,true})
        {
            race.AutoDrive=true;
            CameraMode(prior);
            bool guideBefore=route.Visible;
            for(int i=0;i<120*480 && !race.ArrivingAtPit;i++)
            {
                race.Step(StepTime,0,0,0);
                if(race.Lap>0 && !race.PitRequested) race.RequestPit();
            }
            check(race.ArrivingAtPit,"repeat approach");
            // Alternate between AI and driver-controlled braking for the
            // final metre. Use the same car and session across visits.
            bool ai=prior is Chase.Chase or Chase.Circuit;
            for(int i=0;i<120*80 && race.ServiceRemaining==0;i++)
            {
                if(!ai && race.Speed<1.6f && V.DistanceSquared(race.Position,race.Bay.Position)<3)
                    race.AutoDrive=false;
                race.Step(StepTime,0,0,race.AutoDrive?0:.65f);
            }
            check(race.ServiceRemaining>0 && race.AutoDrive==ai,"repeat lock and ownership "+prior);
            UpdateVehicle(0);
            FollowCar(0);
            check(angle==Chase.Director && beforeService==prior && serviceView==PitView.Wide &&
                tvShot==TvShot.Pit && race.AutoDrive==ai,"temporary TV "+prior);
            if(cancel)
            {
                SelectRaceCamera((int)PitView.Onboard);
                RecoverCar();
            }
            else
            {
                for(int i=0;i<120*20 && race.ServiceRemaining>0;i++)
                {
                    if(i==52) SelectRaceCamera((int)PitView.Onboard);
                    race.Step(StepTime,0,0,0);
                    if(i%8!=0 && race.ServiceRemaining>0) continue;
                    UpdateVehicle(8*StepTime);
                    FollowCar(8*StepTime);
                    if(i>52 && race.ServiceRemaining>0) check(serviceView==PitView.Onboard,"hold manual override");
                }
                stops++;
            }
            check(race.CompletedStops==stops && beforeService==null && serviceView==null &&
                angle==prior && route.Visible==guideBefore && race.AutoDrive==ai &&
                (camera.Projection==Camera3D.ProjectionType.Orthogonal)==(prior is Chase.Aerial or Chase.Circuit),
                "camera, guide and ownership after "+(cancel?"reset ":"release ")+prior);
        }
        GD.Print($"Pit TV passed · {CameraNames.Length} prior cameras × release and cancellation · {2*CameraNames.Length} consecutive visits · AI and manual");
        EndSession();
    }

    void VerifyPitPaint(Action<bool,string> check)
    {
        int suits=0,tools=0;
        var roster=new Dictionary<string,Color>();
        void CheckTeam(string phase)
        {
            var crew=model.GetNode<Node3D>("PitCrew");
            check(crew.IsVisibleInTree(),phase+" visible");
            int count=0;
            foreach(MeshInstance3D part in crew.FindChildren("*","MeshInstance3D",true,false))
            {
                if(!part.IsVisibleInTree()) continue;
                string name=part.Name;
                bool suit=name.StartsWith("Uniform",StringComparison.Ordinal);
                if(!suit && !name.StartsWith("Gun",StringComparison.Ordinal) &&
                    !name.StartsWith("Jack",StringComparison.Ordinal)) continue;
                int channels=0;
                int personal=0;
                for(int i=0;i<part.Mesh.GetSurfaceCount();i++)
                {
                    string slot=part.Mesh.SurfaceGetMaterial(i).ResourceName;
                    if(suit && slot is "Skin" or "Hair")
                    {
                        var face=part.GetSurfaceOverrideMaterial(i) as StandardMaterial3D;
                        check(face!=null,phase+" missing "+slot);
                        var key=crew.GetPathTo(part).ToString()+"/"+slot;
                        Color colour=face!.AlbedoColor;
                        check(roster.TryAdd(key,colour) || roster[key].IsEqualApprox(colour),
                            phase+" changed "+slot);
                        check(!Enumerable.Range(0,3).Any(c=>colour.IsEqualApprox(PaintAt(c))),
                            phase+" team paint leaked into "+slot);
                        personal++;
                        continue;
                    }
                    int channel=slot switch {"Primary"=>0,"Secondary"=>1,"Accent"=>2,_=>-1};
                    if(channel<0)
                    {
                        check(part.GetSurfaceOverrideMaterial(i)==null,phase+" fixed "+slot);
                        continue;
                    }
                    var paint=((StandardMaterial3D)part.GetActiveMaterial(i)).AlbedoColor;
                    check(paint.IsEqualApprox(PaintAt(channel)),phase+" "+name+" "+slot);
                    channels++;
                }
                check(channels==3,phase+" team palette");
                if(suit) check(personal==2,phase+" face palette");
                if(suit) suits++; else tools++;
                count++;
            }
            check(count==(carClass==CarClass.Formula?23:17),phase+" full visible team");
            check(roster.Values.Distinct().Count()>=14,phase+" varied crew");
        }
        void Stage()=>model.StageService(model.Transform,layout.PitSide,false,TyreCompound.Wet);
        Stage();
        var spare=model.GetNode<MeshInstance3D>("PitCrew/Incoming0");
        var ink=(ShaderMaterial)spare.MaterialOverride;
        var stripe=ink.GetShaderParameter("sidewall").AsVector3();
        garage.Paint(ClassId,0,"142343");
        garage.Paint(ClassId,1,"f6fbf9");
        garage.Paint(ClassId,2,"ffdc37");
        ApplyPaint(model);
        CheckTeam("edited paint");
        SwitchDriver();
        check(!race.AutoDrive,"manual ownership");
        CheckTeam("manual driver");
        SwitchDriver();
        check(race.AutoDrive && stripe==ink.GetShaderParameter("sidewall").AsVector3(),"ownership and compound");
        CheckTeam("AI driver");
        check(garage.Save(),"save garage");
        garage=new Garage(System.IO.Path.GetDirectoryName(configPath)!);
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
        check(garage.Colour(ClassId,0)=="142343","reloaded garage");
        RestartSession();
        Stage();
        CheckTeam("garage reload");
        RecoverCar();
        check(!model.GetNode<Node3D>("PitCrew").Visible,"reset clears crew");
        PauseRace(true);
        AskCrash();
        ConfirmCrash();
        for(int i=0;i<350 && !inRecovery;i++) TickSession(.1);
        check(inRecovery,"recovery started");
        FinishTow(true);
        RecoveryInput(Key.Enter);
        check(!inRecovery && race.Phase=="PIT BOX","return from tow");
        Stage();
        CheckTeam("tow and restart");
        EndSession();
        carClass=CarClass.GT;
        garage.Paint(ClassId,0,"f4f4ea");
        garage.Paint(ClassId,1,"0b1c2a");
        garage.Paint(ClassId,2,"96254c");
        selectedTyres=null;
        StartSession();
        Stage();
        CheckTeam("different car");
        GD.Print($"Pit crew suits passed · {suits} uniforms and {tools} tools · edit, driver, reload, recovery and car change");
    }

    async Task CapturePitCrew(Func<string,Task> capture)
    {
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        SetQuality(2);
        async Task Show(CarClass type,bool wet=false)
        {
            carClass=type;
            PrepareRace();
            conditions=wet?3:0;
            StartSession();
            muted=hudHidden=true;
            captionMode=0;
            sound.Silence(true);
            controlsTime=0;
            SetBroadcast(0);
            route.Hide();
            SetCinematicFocus(0,0,0);
            var parked=model.Transform;
            PitService work=new(PitWork.Routine,PitService.RoutineSeconds(type),0,.4f,.56f,
                TyreOptions.For(type)[0],wet?TyreCompound.Wet:TyreOptions.Default(type));
            model.SetCompound(work.OldSet);
            async Task Shot(string name,float phase,PitView view=PitView.Wide,bool low=false)
            {
                float elapsed=work.Duration*phase/4;
                model.Transform=parked;
                model.ServicePose(work,work.Duration-elapsed,layout.PitSide,low);
                FrameService(view,work,work.Duration-elapsed);
                UpdateLensFlares();
                if(wet)
                {
                    for(int i=0;i<24;i++) UpdateWeather(1f/30);
                    if(rainLevel!=1 || drops?.Visible!=true) throw new InvalidOperationException("Heavy rain at service");
                }
                await capture("PitCrew-"+name);
                long draws=(long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
                long video=(long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed);
                GD.Print($"PitCrew {name} · elapsed {elapsed:F2} · low {low} · scene draws {draws} · video bytes {video}");
                if(view==PitView.Overhead) await MeasurePitCrew(parked,work,low);
            }
            if(wet) await Shot("Wet",1.55f);
            else if(type!=CarClass.Formula) await Shot(type.ToString(),1.55f);
            else
            {
                await Shot("Lift",.8f);
                await Shot("Exchange",1.55f);
                await Shot("Clear",3.7f);
                model.ServiceVariation=1;
                await Shot("Reverse",2.55f);
                model.ServiceVariation=2;
                await Shot("High",2.55f);
                model.ServiceVariation=0;
                await Shot("Overhead",1.55f,PitView.Overhead);
                await Shot("Reduced",1.55f,PitView.Overhead,true);
            }
            if(!wet)
            {
                await Shot(type+"-Wheel",.79f,PitView.Wheel);
                await Shot(type+"-Onboard",1.55f,PitView.Onboard);
                if(type==CarClass.Formula)
                {
                    model.Transform=parked;
                    model.ServicePose(work,0,layout.PitSide,false);
                    model.Crush(0,20,0);
                    model.DamageSuspension(0,false,15);
                    float routine=work.Duration;
                    work=work with {Duration=routine+8,Reason=PitWork.Repair,Damage=4};
                    foreach(var (name,phase) in new[]{("Remove",.36f),("Carry",.55f),("Fit",.72f),
                        ("Secure",.84f),("Complete",1.06f)})
                    {
                        float elapsed=.48f*routine+phase*(work.Duration-.7425f*routine);
                        model.Transform=parked;
                        model.ServicePose(work,work.Duration-elapsed,layout.PitSide,false);
                        camera.SetPerspective(47,.09f,3000);
                        camera.LookAtFromPosition(model.ToGlobal(new(-layout.PitSide*3.1f,2.77f,-7.3f)),
                            model.ToGlobal(new(0,.61f,-2.36f)),model.Basis.Y);
                        await capture("PitCrew-Repair"+name);
                        GD.Print($"Pit repair {name} · elapsed {elapsed:F2} / {work.Duration:F2} s");
                    }
                }
            }
            EndSession();
        }
        await Show(CarClass.Formula);
        await Show(CarClass.GT);
        await Show(CarClass.Truck);
        await Show(CarClass.ClioCup);
        await Show(CarClass.M2CS);
        await Show(CarClass.Formula,true);
    }

    // Same camera, weather and exchange frames. Measure between process frames,
    // outside screenshot readback and initial rig construction.
    async Task MeasurePitCrew(Transform3D parked,PitService work,bool low)
    {
        var crew=model.GetNode<Node3D>("PitCrew");
        int skeletons=crew.FindChildren("*","Skeleton3D",true,false).Count;
        int triangles=0;
        var materials=new HashSet<Material>();
        foreach(MeshInstance3D part in crew.FindChildren("*","MeshInstance3D",true,false))
        {
            if(!part.IsVisibleInTree()) continue;
            if(part.Mesh is PlaneMesh)
            {
                triangles+=2;
                materials.Add(part.GetActiveMaterial(0));
                continue;
            }
            if(part.Mesh is not ArrayMesh mesh) continue;
            for(int i=0;i<mesh.GetSurfaceCount();i++)
            {
                int indices=mesh.SurfaceGetArrayIndexLen(i);
                triangles+=(indices>0?indices:mesh.SurfaceGetArrayLen(i))/3;
                materials.Add(part.GetActiveMaterial(i));
            }
        }
        var samples=new double[120];
        ulong last=0;
        bool focused=true;
        for(int i=-10;i<samples.Length;i++)
        {
            model.Transform=parked;
            model.ServicePose(work,work.Duration*(1-(.65f+i/60f)/4),layout.PitSide,low);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            ulong now=Time.GetTicksUsec();
            if(i>=0) samples[i]=(now-last)*.001;
            last=now;
            focused&=GetWindow().HasFocus();
        }
        Array.Sort(samples);
        GD.Print($"Crew exchange · low {low} · {skeletons} skeletons · {triangles} triangles · {materials.Count} materials · focused {focused} · {samples.Length} intervals ms mean {samples.Average():F2} p95 {samples[113]:F2} max {samples[^1]:F2}");
    }
}

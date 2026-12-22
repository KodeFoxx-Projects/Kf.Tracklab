using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Sample the visual timeline independently of the simulated stop in --surface-probe.
    async Task VerifyPitCrew(Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Pit crew checks require a test profile");
        SetProcess(false);
        var car=new RaceCar { PitAssets=pitAssets };
        AddChild(car);
        int checks=0;
        float maxHubError=0,maxGunError=0,maxJackError=0;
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
            var wheels=new[]{"FrontLeftWheel","FrontRightWheel","RearLeftWheel","RearRightWheel"}
                .Select(name=>car.GetNode<MeshInstance3D>(name)).ToArray();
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
                    car.DamageWheel(0,true,50);
                    car.DamageWheel(3,false,30);
                    car.ClearDebris();
                    Check(car.DetachedWheelCount==1 && car.TornTyreCount==1,"lost and punctured tyres");
                }
                Pose(.8f*scale);
                Check(crew.IsVisibleInTree() && Math.Abs(car.Position.DistanceTo(parked.Origin)-.085f)<.001f,"lift");
                car.SetLivery(0,colour,colour,colour);
                var uniforms=crew.FindChildren("Uniform*","MeshInstance3D",true,false)
                    .Cast<MeshInstance3D>().Where(s=>s.IsVisibleInTree()).ToArray();
                bool fullTeam=type is CarClass.Formula or CarClass.Truck;
                Check(uniforms.Length==(fullTeam?16:10),"complete team");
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
                    Pose(routine);
                    Check(crew.IsVisibleInTree() && car.Position.DistanceTo(parked.Origin)>.08f,"repair holds lift");
                }
                Pose(work.Duration-.35f*scale);
                Check(car.Transform.IsEqualApprox(parked) && car.DetachedWheelCount==0 && car.TornTyreCount==0,
                    "repaired and lowered before release");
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
        car.Free();
        GD.Print($"Pit crew peak grip offsets · wheel gun {maxGunError*1000:F3} mm · jack {maxJackError*1000:F3} mm");
        if(DisplayServer.GetName()!="headless") await CapturePitCrew(capture);
        GD.Print($"Pit crew probe passed · {checks} stops · both pit sides and detail levels · routine and extended repair · max hub offset {maxHubError*1000:F4} mm");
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
            async Task Shot(string name,float phase,bool overhead=false,bool low=false)
            {
                float elapsed=work.Duration*phase/4;
                model.Transform=parked;
                model.ServicePose(work,work.Duration-elapsed,layout.PitSide,low);
                if(overhead)
                {
                    camera.SetPerspective(51,.17f,3000);
                    camera.LookAtFromPosition(model.ToGlobal(new(0,10.6f,1)),model.GlobalPosition);
                }
                else PanService(work,work.Duration-elapsed);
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
                if(overhead) await MeasurePitCrew(parked,work,low);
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
                await Shot("Overhead",1.55f,true);
                await Shot("Reduced",1.55f,true,true);
            }
            EndSession();
        }
        await Show(CarClass.Formula);
        await Show(CarClass.GT);
        await Show(CarClass.Truck);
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

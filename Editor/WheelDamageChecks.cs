using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyWheelDamage(Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Wheel damage requires an isolated profile");
        SetProcess(false);
        if(OS.GetCmdlineUserArgs().Contains("--patch-motion"))
        {
            await VerifyPatchMotion(capture);
            return;
        }
        if(OS.GetCmdlineUserArgs().Contains("--incident-motion"))
        {
            await VerifyIncidentMotion(capture);
            return;
        }
        var live=new RaceCar();
        var replay=new RaceCar();
        AddChild(live);
        AddChild(replay);
        string[] names=["FrontLeftWheel","FrontRightWheel","RearLeftWheel","RearRightWheel"];
        int models=0,incidents=0;
        var costs=new System.Collections.Generic.List<double>();
        long allocated=0;
        var sample=new RaceCar.WheelPose[4];
        var copy=new RaceCar.WheelPose[4];
        foreach(var type in Enum.GetValues<CarClass>())
        for(int variant=0;variant<Garage.ModelCount((int)type);variant++)
        {
            live.Setup(type,variant);
            replay.Setup(type,variant);
            live.DebrisHeight=p=>.025f*p.X;
            var wheels=names.Select(n=>live.GetNode<MeshInstance3D>(n)).ToArray();
            var meshes=wheels.Select(w=>w.Mesh).ToArray();
            var seats=wheels.Select(w=>w.Position).ToArray();
            int steady=0;
            for(int incident=0;incident<20;incident++)
            {
                int corner=incident%4;
                var wheel=wheels[corner];
                var disc=wheel.GetNode<MeshInstance3D>("BrakeDisc");
                float side=corner%2==0?-1:1;
                var impact=new BarrierImpact(default,new V(-side,0),BarrierMaterial.Concrete,
                    new V(18*side,-21),new V(-3*side,-14),18,0,corner,side*.8f) { IncomingYaw=-side*1.6f };
                void Check(bool success,string label)
                {
                    if(!success) throw new InvalidOperationException($"Wheel · {type} {variant} · {corner} · {label}");
                }
                void Stage(WheelDamage step,bool bare=false,bool cracked=false)
                {
                    live.MatchWheel(corner,step,bare,cracked,18,impact);
                    live.Animate(.15f,.12f,false);
                    live.TickDebris(.08f);
                    live.RecordWheels(sample);
                    replay.ReplayWheels(sample);
                    replay.RecordWheels(copy);
                    Check(copy[corner]==sample[corner],"replay "+step);
                }
                Stage(WheelDamage.Punctured);
                Check(wheel.Position.Y<seats[corner].Y && wheel.Mesh==meshes[corner] && disc.Visible,"soft sidewall");
                Stage(WheelDamage.Torn,true);
                Check(live.LooseTyreCount==1 && live.TornTyreCount==1 && wheel.Mesh!=meshes[corner] && disc.Visible,
                    "separate tyre, barrel and rotor");
                var barrel=wheel.Mesh;
                Stage(WheelDamage.Cracked,true,true);
                Check(live.BrokenRimCount==1 && wheel.Mesh!=barrel && !wheel.TopLevel && disc.Visible,"cracked rim");
                Check(live.SparkCount is >0 and <=7 && live.SparkCount==replay.SparkCount,"contact sparks and replay");
                Stage(WheelDamage.Detached,true,true);
                Check(wheel.TopLevel && !disc.Visible && live.DetachedHubCount==0 && live.LooseTyreCount==1 &&
                    live.GetNode<MeshInstance3D>("ExposedBrake"+corner).Visible,"bare rim with retained brake");
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                ulong before=Time.GetTicksUsec();
                for(int tick=0;tick<120;tick++) live.RollWheels(StepTime);
                if(incident>=4) allocated+=GC.GetAllocatedBytesForCurrentThread()-bytes;
                costs.Add((Time.GetTicksUsec()-before)/120d);
                live.TickDebris(5);
                var rest=wheel.Transform;
                live.TickDebris(.5f);
                Check(wheel.Transform==rest && wheel.Position.Y>live.DebrisHeight(new(wheel.Position.X,wheel.Position.Z)),
                    "settled on sloped ground");
                live.ClearDebris();
                Check(!wheel.Visible && !live.GetNode<MeshInstance3D>("LooseTyre"+corner).Visible &&
                    live.SparkCount==0,"marshal clearance");
                live.Repair(); replay.Repair();
                Stage(WheelDamage.Hanging);
                var hanging=wheel.Position;
                var link=live.GetNode<MeshInstance3D>("RetainedLink"+corner);
                for(int tick=0;tick<18;tick++)
                {
                    live.TickDebris(StepTime);
                    Check(Math.Abs(link.Basis.Z.Length()-.485f)<.0001f &&
                        (link.Transform*Vector3.Back).DistanceTo(wheel.Position)<.001f,"link length and anchor");
                }
                Check(live.HangingCount==1 && wheel.Position!=hanging &&
                    wheel.Position.DistanceTo(seats[corner])<.36f && disc.Visible && !wheel.TopLevel,"bounded link");
                Stage(WheelDamage.Detached);
                Check(live.HangingCount==0 && live.DetachedWheelCount==1 && live.LooseTyreCount==0 &&
                    wheel.Mesh==meshes[corner] && !disc.Visible,"complete assembly");
                live.Repair(); replay.Repair();
                Check(wheel.Visible && wheel.Mesh==meshes[corner] && disc.Visible && !wheel.TopLevel &&
                    wheel.Position==seats[corner] && live.BrokenRimCount+live.LooseTyreCount+live.DetachedWheelCount==0,
                    "garage repair");
                if(incident==3) steady=live.GetChildCount();
                if(incident>3) Check(steady==live.GetChildCount(),"bounded pool");
                incidents++;
            }
            models++;
        }
        costs.Sort();
        GD.Print($"Wheel motion CPU · {incidents} runs × 120 ticks · p95 of run means {costs[(95*incidents-1)/100]:F2} µs/tick · {allocated} managed bytes after pool warm-up");
        VerifyLooseClearance();
        VerifyWheelBarrier(live);
        VerifyWheelLanding(live);
        live.Free(); replay.Free();
        if(DisplayServer.GetName()!="headless") await CaptureWheelDamage(capture);
        GD.Print($"Wheel damage passed · {models} models · {incidents} corner cycles · tyre, rim, link, hub, replay and repair");
    }

    async Task VerifyPatchMotion(Func<string,Task> capture)
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Wheel patches · "+detail);
        }
        bool render=DisplayServer.GetName()!="headless";
        float dryOpacity=0;
        foreach(string name in new[]{"Controlled","Lock","Wet","Slide","Runoff"})
        {
            bool wet=name=="Wet";
            Switch(examples.Single(t=>t.Name=="Highbank Oval").Copy());
            carClass=CarClass.GT;
            PrepareRace();
            conditions=wet?3:0;
            selectedTyres=wet?TyreCompound.Wet:TyreCompound.Hard;
            StartSession();
            CancelCircuitFlyover();
            muted=hudHidden=true;
            controlsTime=captionMode=0;
            ResetRadio();
            fpsText.Hide();
            route.Hide();
            SetBroadcast(0);
            SetCinematicFocus(0,0,0);
            var centre=layout.Road.Select(s=>s.Position).ToArray();
            if(name=="Runoff")
                for(int i=0;i<centre.Length;i++)
                    centre[i]+=SurfaceMap.Right(layout.Road[i].Tangent)*(track.Width*.5f+5.3f);
            race.RollingStart(new(centre,new RaceLine(track,layout).Speeds),layout.Length*.5f,36);
            race.AutoDrive=false;
            CameraMode(Chase.Chase);
            route.Hide();
            int locks=0,firstMark=-1,firstSound=-1;
            float peak=0,gain=0;
            for(int tick=0;tick<136;tick++)
            {
                float brake=name switch {"Controlled"=>.70f,"Slide"=>.43f,"Runoff"=>0,_=>1};
                race.Step(StepTime,name=="Slide"?(tick<75?.98f:-.66f):0,0,brake);
                UpdateVehicle(StepTime);
                FollowCar(StepTime);
                var contact=race.Tyres;
                LeaveMarks(contact);
                if(wet) UpdateWeather(StepTime);
                peak=Math.Max(peak,contact.Scrub);
                sound.Follow(race,StepTime,0,contact);
                gain=Math.Max(gain,sound.Gains.Scrub);
                var mix=sound.Gains;
                float layer=name=="Runoff"?Math.Max(mix.Grass,mix.Gravel):mix.Scrub;
                if(firstSound<0 && layer>.001f) firstSound=tick;
                if(firstMark<0 && mark>0)
                {
                    firstMark=tick;
                    // Teleport the previous patches only, keeping current
                    // motion and grip unchanged. Do not join the two sites.
                    int previous=mark,clock=markTick;
                    for(int i=0;i<4;i++) lastPatch[i]+=V.UnitX*75;
                    LeaveMarks(contact);
                    Check(mark==previous,name+" teleport bridge");
                    markTick=clock;
                }
                for(int i=0;i<4;i++) if(race.Patch(i).Locked) locks++;
            }
            var mm=rubber.Multimesh;
            int samples=mm.VisibleInstanceCount;
            Check((samples==0)==(name=="Controlled"),name+" mark count "+samples);
            Check(name is not ("Lock" or "Wet") || locks>0,name+" missing lock");
            if(name is "Lock" or "Wet" or "Controlled")
            {
                Check((livePlume.Count==0)==(name=="Controlled"),name+" tyre plume");
                for(int i=0;render && i<livePlume.Count;i++)
                    Check((((int)livePlume.Particles.GetInstanceCustomData(i).B&1)!=0)==wet,name+" spray versus smoke");
            }
            Check(name is "Controlled" or "Runoff" || gain>.25f,name+" scrub audio");
            Check(name=="Controlled" || firstSound>=0 && firstMark>=firstSound,name+" late contact audio");
            float opacity=0;
            // The headless renderer has no instance data readback.
            for(int i=0;render && i<samples;i++)
            {
                var transform=mm.GetInstanceTransform(i);
                var data=mm.GetInstanceCustomData(i);
                Check(transform.IsFinite() && transform.Basis.Z.Length() is >.22f and <2.1f,name+" continuity");
                Check((((int)data.B&3)>0)==(name=="Runoff") && data.G>0,name+" material");
                var centrePoint=transform.Origin;
                Check(Math.Abs(centrePoint.Y-world.HeightAt(new(centrePoint.X,centrePoint.Z)))<.14f,
                    name+" surface height");
                if(name is "Lock" or "Wet")
                    Check(transform.Basis.Z.Normalized().Dot(World(race.Forward))<-.9f,name+" direction");
                opacity=Math.Max(opacity,data.G);
            }
            if(name=="Lock") dryOpacity=opacity;
            if(render && wet) Check(opacity<dryOpacity && spray.Visible,"water and spray");
            await capture("Patches-"+name+"-Chase");
            CameraMode(Chase.Director);
            route.Hide();
            await capture("Patches-"+name+"-TV");
            var target=model.Position+model.Basis.Z*9;
            Shot(target+model.Basis*new Vector3(3,14,9),target,58);
            await capture("Patches-"+name+"-Detail");
            Check(mm.VisibleInstanceCount==samples,name+" duplicate marks on camera change");
            for(int i=0;i<40*120;i++) LeaveMarks(default);
            Check(mm.VisibleInstanceCount==0 && !stamping,name+" stale marks");
            GD.Print($"Patch motion {name} · {samples} segments · onset ticks {firstSound}/{firstMark} sound/mark · {locks} locked wheel ticks · scrub {peak:F3} · gain {gain:F3} · opacity {(render?opacity.ToString("F3"):"not rendered")}");
            EndSession();
        }
        // Follow a legal pair of opposing bends with the production guide.
        // Match every deposited strip to travel at its birth, across cameras.
        Switch(PracticeExample.CircuitFor(PracticeExample.Bend.Linked));
        carClass=CarClass.GT;
        conditions=0;
        selectedTyres=null;
        PrepareRace();
        StartSession();
        CancelCircuitFlyover();
        var drill=new CornerPractice(track,layout,new RaceLine(track,layout),carClass,1);
        race=drill.Race;
        drill.Retry(LineChoice.Reference,false);
        muted=hudHidden=true;
        controlsTime=captionMode=0;
        route.Hide();
        ResetRadio();
        CameraMode(Chase.Chase);
        liveTape=new();
        int left=0,right=0,steps=0,segments=0,slide=0;
        double? comparison=null;
        float cue=0;
        while(++steps<120*90 && slide<54)
        {
            var before=race.Position;
            if(!drill.Finished)
            {
                drill.Step(StepTime,0,0,0);
                if(!drill.Running && !drill.Finished) continue;
                if(race.Steering<-.03f) left++;
                if(race.Steering>.03f) right++;
            }
            else
            {
                // The reference run should leave the road clean. Force a
                // braking slide on exit to check stamp direction and replay.
                if(slide==0)
                {
                    Check(segments==0,"routine cornering left rubber");
                    race.AutoDrive=false;
                    cue=0;
                }
                slide++;
                race.Step(StepTime,.85f,0,1);
            }
            var contact=race.Tyres;
            int first=liveTape.MarkCount;
            LeaveMarks(contact);
            sound.Follow(race,StepTime,0,contact);
            cue=Math.Max(cue,sound.Gains.Scrub);
            UpdateVehicle(StepTime);
            FollowCar(StepTime);
            RecordDirector(StepTime);
            if(comparison==null && left>10 && right>10 && liveTape.Count>0 &&
               liveTape.MarksThrough(liveTape[liveTape.Count-1].MarkTick)>0)
            {
                comparison=liveTape[liveTape.Count-1].At;
                CameraMode(Chase.Chase);
                await capture("Patches-Linked-Chase");
                CameraMode(Chase.Director);
                await capture("Patches-Linked-TV");
            }
            for(int i=first;i<liveTape.MarkCount;i++)
            {
                var m=liveTape.MarkAt(i);
                Check(m.Tick==markTick && m.Pose.Basis.Z.Dot(World(race.Position-before))<0,
                    "linked mark direction");
                var centre=m.Pose.Origin;
                Check(Math.Abs(centre.Y-world.HeightAt(new(centre.X,centre.Z)))<.14f,"linked height");
                segments++;
            }
        }
        Check(comparison!=null && segments>0 && cue>.25f,"linked contact");
        Check(drill.Finished && drill.Valid && race.ImpactCount==0 && left>0 && right>0,"linked motion");
        GD.Print($"Linked motion · left/right={left}/{right} birth checks={segments} scrub gain={cue:F3}");
        WatchReplay();
        var player=playback!;
        SeekReplay(player,comparison!.Value);
        int through=shownThrough;
        for(int angle=0;angle<4;angle++)
        {
            CycleReplayCamera(player);
            Check(through>0 && shownThrough==through && camera.Transform.IsFinite(),"linked camera");
            if(angle==0) await capture("Patches-Linked-Replay");
        }
        ReturnToLive();
        EndSession();
        GD.Print(render?"Patch motion passed · five approaches plus linked bends · Chase, TV, detail and replay":
            "Patch motion passed · five approaches plus linked bends · headless simulation");
    }

    static void VerifyLooseClearance()
    {
        int cases=0;
        foreach(float radius in new[]{.22f,.39f})
        foreach(float width in new[]{.32f,.86f})
        foreach(float direction in new[]{-1f,1f})
        {
            var from=new Vector3(-2*direction,.3f,.21f);
            var point=new Vector3(2*direction,.3f,.21f);
            var velocity=Vector3.Right*(direction*55);
            if(!RaceCar.StopLoosePart(from,ref point,ref velocity,radius,Vector3.Zero,width,1.8f) ||
                point.X*direction>=0 || velocity.X*direction>=0 ||
                new V(point.X,point.Z).Length()<width+radius)
                throw new InvalidOperationException("Wheel passed through an occupied footprint");
            from.Y=point.Y=3;
            if(RaceCar.StopLoosePart(from,ref point,ref velocity,radius,Vector3.Zero,width,1.8f))
                throw new InvalidOperationException("Wheel struck an obstacle beneath it");
            cases++;
        }
        GD.Print($"Loose part clearance passed · {cases} high speed sweeps and flyovers");
    }

    void VerifyWheelBarrier(RaceCar body)
    {
        var oval=Examples.All().Single(c=>c.Name=="Highbank Oval");
        var course=Geometry.Build(oval);
        var map=new ClearanceMap();
        map.Build(course,oval.Width*.5f,oval.Forest);
        var field=new TerrainHeightField();
        using var paint=new StandardMaterial3D();
        body.Setup(CarClass.Formula);
        field.Attach(body,paint);
        field.Build(oval,course,true,map);
        var drive=new HotLap(oval,course,new RaceLine(oval,course),CarClass.Formula,RunPlan.Push);
        body.DebrisHeight=field.HeightAt;
        int checks=0;
        foreach(int side in new[]{-1,1})
        {
            int index=Enumerable.Range(1,course.Road.Length-2).First(i=>
                map.Face(i,side).Material==BarrierMaterial.SteelFoam && Math.Abs(course.Road[i].Banking)>10);
            var face=map.Face(index,side);
            var surface=course.Road[index];
            var outward=SurfaceMap.Right(surface.Tangent)*side;
            var centre=(face.A+face.B)*.5f;
            foreach(bool torn in new[]{true,false})
            for(int corner=0;corner<4;corner++)
            {
                body.DebrisTrack=drive;
                var start=centre-outward*7;
                string wheelName=corner switch {0=>"FrontLeftWheel",1=>"FrontRightWheel",2=>"RearLeftWheel",_=>"RearRightWheel"};
                var wheel=body.GetNode<MeshInstance3D>(wheelName);
                var right=World(outward*Math.Sign(wheel.Position.X),0);
                body.Basis=new(right,Vector3.Up,right.Cross(Vector3.Up));
                body.Position=World(start,field.HeightAt(start))-body.Basis*(wheel.Position with { Y=0 });
                var impact=new BarrierImpact(start,outward,face.Material,outward*42,default,42,0,corner,0);
                var part=torn?WheelDamage.Torn:WheelDamage.Detached;
                body.MatchWheel(corner,part,torn,false,42,impact);
                var piece=torn?body.GetNode<MeshInstance3D>("LooseTyre"+corner):wheel;
                float nearest=float.MaxValue;
                for(int tick=0;tick<120;tick++)
                {
                    body.RollWheels(StepTime);
                    var point=new V(piece.Position.X,piece.Position.Z);
                    nearest=Math.Min(nearest,V.Dot(centre-point,outward));
                    if(piece.Position.Y<field.HeightAt(point)) throw new InvalidOperationException("Wheel beneath bank");
                }
                float exit=V.Dot(centre-new V(piece.Position.X,piece.Position.Z),outward);
                if(nearest is <.2f or >.8f || exit<nearest+.2f)
                    throw new InvalidOperationException($"Wheel barrier · {part} · side {side} · gap {nearest:F3}, exit {exit:F3}");
                GD.Print($"Loose {part} · corner {corner} · side {side} · {surface.Banking:F1}° bank · {face.Material} · centre gap {nearest:F3} m");
                body.Repair();
                checks++;
            }
        }
        GD.Print($"Loose wheel contacts passed · {checks} banked barrier sweeps");
    }

    static void VerifyWheelLanding(RaceCar body)
    {
        // A banked Meadow Club corner retains the normal runoff planner.
        // Highbank itself has no gravel beds.
        var club=Examples.All().Single(c=>c.Name=="Meadow Club");
        club.Points[2]=club.Points[2] with { Banking=-14,Kerb=KerbMode.Both };
        var course=Geometry.Build(club);
        var map=new ClearanceMap();
        map.Build(course,club.Width*.5f,club.Forest);
        var field=new TerrainHeightField();
        using var paint=new StandardMaterial3D();
        field.Attach(body,paint);
        field.Build(club,course,true,map);
        var drive=new HotLap(club,course,new RaceLine(club,course),CarClass.Formula,RunPlan.Push);
        body.DebrisHeight=field.HeightAt;
        string[] names=["FrontLeftWheel","FrontRightWheel","RearLeftWheel","RearRightWheel"];
        int checks=0;
        foreach(var surface in new[]{Surface.Asphalt,Surface.Kerb,Surface.Grass,Surface.Gravel})
        {
            var sample=(from i in Enumerable.Range(1,course.Road.Length-2)
                let road=course.Road[i]
                where surface!=Surface.Kerb || Math.Abs(road.Banking)>=10
                from side in new[]{-1,1}
                let gravel=map.Gravel(i,side)
                let offset=surface switch { Surface.Asphalt=>0, Surface.Kerb=>club.Width*.5f+1,
                    Surface.Grass=>club.Width*.5f+5.5f,_=>(gravel.start+gravel.stop)*.5f }
                let start=road.Position+SurfaceMap.Right(road.Tangent)*side*offset
                where drive.DebrisSurface(start)==surface &&
                    drive.DebrisSurface(start+road.Tangent*6)==surface
                select (start,road.Tangent,road.Banking)).First();
            foreach(bool torn in new[]{false,true})
            for(int corner=0;corner<4;corner++)
            {
                body.DebrisTrack=drive; // Repair clears the previous session.
                var wheel=body.GetNode<MeshInstance3D>(names[corner]);
                float radius=wheel.Position.Y,halfWidth=wheel.GetAabb().Size.X*.5f;
                var right=World(sample.Tangent*Math.Sign(wheel.Position.X),0);
                body.Basis=new(right,Vector3.Up,right.Cross(Vector3.Up));
                body.Position=World(sample.start,field.HeightAt(sample.start))-body.Basis*(wheel.Position with { Y=0 });
                var impact=new BarrierImpact(sample.start,sample.Tangent,BarrierMaterial.Concrete,
                    -sample.Tangent*10,default,10,0,corner,0);
                body.MatchWheel(corner,torn?WheelDamage.Torn:WheelDamage.Detached,torn,false,10,impact);
                var piece=torn?body.GetNode<MeshInstance3D>("LooseTyre"+corner):wheel;
                bool landed=false,bounced=false,rolled=false;
                float lastTilt=0;
                for(int tick=0;tick<600;tick++)
                {
                    var previous=piece.Transform;
                    body.RollWheels(StepTime);
                    var p=new V(piece.Position.X,piece.Position.Z);
                    float height=field.HeightAt(p);
                    // Measure support directly from the rendered axle, independent of the roll state.
                    var normal=new Vector3(height-field.HeightAt(p+V.UnitX*radius),radius,
                        height-field.HeightAt(p+V.UnitY*radius)).Normalized();
                    float tilt=Math.Min(1,Math.Abs(normal.Dot(piece.Basis.X)));
                    float gap=(piece.Position.Y-height)*normal.Y-radius*MathF.Sqrt(1-tilt*tilt)-halfWidth*tilt;
                    if(!float.IsFinite(gap) || gap<-.015f)
                        throw new InvalidOperationException($"Loose wheel on {surface} · corner {corner} · gap {gap:F3}");
                    if(tick>36 && gap<.025f && drive.DebrisSurface(p)==surface) landed=true;
                    if(landed && gap>.045f) bounced=true;
                    if(landed && gap<.025f && previous.Basis.Y.DistanceTo(piece.Basis.Y)>.02f &&
                        Math.Abs(tilt-lastTilt)>.0005f) rolled=true;
                    lastTilt=tilt;
                }
                var rest=piece.Transform;
                body.RollWheels(.5f);
                if(!landed || !bounced || !rolled || rest!=piece.Transform || Math.Abs(piece.Basis.X.Y)<.95f)
                    throw new InvalidOperationException($"Loose wheel on {surface} · corner {corner} · tyre {torn} · landed {landed}, bounced {bounced}, rolled {rolled}, settled {rest==piece.Transform}");
                body.Repair();
                checks++;
            }
            GD.Print($"Loose tyre and assembly · {surface} · {sample.Banking:F1}° · four corners");
        }
        GD.Print($"Loose wheel landings passed · {checks} bounce, roll and settle checks");
    }

    async Task CaptureWheelDamage(Func<string,Task> capture)
    {
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        autopilot=true;
        PrepareRace();
        StartSession();
        muted=hudHidden=true;
        controlsTime=0;
        ResetRadio();
        fpsText.Hide();
        route.Hide();
        SetBroadcast(0);
        SetCinematicFocus(0,0,0);
        var straight=layout.Road[layout.Road.Length/3];
        PlaceCar(model,straight.Position,straight.Tangent);
        var hub=model.GetNode<MeshInstance3D>("FrontRightWheel");
        var anchor=hub.GlobalPosition;
        var hit=new BarrierImpact(straight.Position,-SurfaceMap.Right(straight.Tangent),BarrierMaterial.Concrete,
            straight.Tangent*17,default,17,0,1,0);
        foreach(var stage in Enum.GetValues<WheelDamage>())
        {
            if(stage==WheelDamage.Hanging) model.Repair();
            bool bare=stage is WheelDamage.Torn or WheelDamage.Cracked;
            model.MatchWheel(1,stage,bare,stage==WheelDamage.Cracked,17,hit);
            model.Animate(0,0,false);
            model.TickDebris(.14f);
            foreach(int distance in new[]{1,3})
            {
                Shot(anchor+model.Basis*new Vector3(1.7f,.44f,-.79f)*distance,anchor,39);
                await capture($"Wheel-{stage}-{distance}");
            }
            FrameService(PitView.Onboard,default,0);
            await capture($"Wheel-{stage}-Onboard");
        }
        bool clip=OS.GetCmdlineUserArgs().Contains("--wheel-motion");
        var frames=new double[120];
        foreach(bool recording in new[]{false,true})
        {
            model.Repair();
            model.DebrisTrack=race;
            model.MatchWheel(1,WheelDamage.Torn,true,false,17,hit);
            model.MatchWheel(1,WheelDamage.Cracked,true,true,17,hit);
            void External()
            {
                var middle=(anchor+hub.GlobalPosition)*.5f;
                float distance=1.45f+anchor.DistanceTo(hub.GlobalPosition)*.88f;
                Shot(middle+model.Basis*new Vector3(distance,.47f*distance,-.36f*distance),middle,55);
            }
            External();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            ulong previous=Time.GetTicksUsec();
            bool focused=true;
            for(int tick=1;tick<=120;tick++)
            {
                if(tick==25) model.MatchWheel(1,WheelDamage.Detached,true,true,24,hit);
                model.RollWheels(StepTime);
                External();
                if(recording)
                {
                    if(clip && tick%2==0) await capture($"Wheel-Clip-{tick/2:D3}");
                    if(tick is 6 or 30 or 90)
                    {
                        string stamp=$"{tick*1000/120:D4}ms";
                        await capture("Wheel-External-"+stamp);
                        FrameService(PitView.Onboard,default,0);
                        await capture("Wheel-Onboard-"+stamp);
                    }
                    continue;
                }
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                ulong now=Time.GetTicksUsec();
                frames[tick-1]=(now-previous)*.001;
                previous=now;
                focused&=GetWindow().HasFocus();
            }
            if(!recording)
            {
                Array.Sort(frames);
                GD.Print($"Wheel fracture · focused {focused} · 120 render intervals ms mean {frames.Average():F2} p95 {frames[113]:F2} max {frames[^1]:F2}");
            }
        }
        EndSession();
    }
}

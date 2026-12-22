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
        var live=new RaceCar();
        var replay=new RaceCar();
        AddChild(live);
        AddChild(replay);
        string[] names=["FrontLeftWheel","FrontRightWheel","RearLeftWheel","RearRightWheel"];
        int models=0,incidents=0;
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
                    new V(18*side,-21),new V(-3*side,-14),18,0,corner,side*.8f);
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
                Stage(WheelDamage.Detached,true,true);
                Check(wheel.TopLevel && !disc.Visible && live.DetachedHubCount==0 && live.LooseTyreCount==1 &&
                    live.GetNode<MeshInstance3D>("ExposedBrake"+corner).Visible,"bare rim with retained brake");
                live.TickDebris(6);
                var rest=wheel.Transform;
                live.TickDebris(.5f);
                Check(wheel.Transform==rest && wheel.Position.Y>live.DebrisHeight(new(wheel.Position.X,wheel.Position.Z)),
                    "settled on sloped ground");
                live.ClearDebris();
                Check(!wheel.Visible && !live.GetNode<MeshInstance3D>("LooseTyre"+corner).Visible,"marshal clearance");
                live.Repair(); replay.Repair();
                Stage(WheelDamage.Hanging);
                var hanging=wheel.Position;
                live.TickDebris(.14f);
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
        VerifyWheelBarrier(live);
        live.Free(); replay.Free();
        if(DisplayServer.GetName()!="headless") await CaptureWheelDamage(capture);
        GD.Print($"Wheel damage passed · {models} models · {incidents} corner cycles · tyre, rim, link, hub, replay and repair");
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
            {
                body.DebrisTrack=drive;
                var start=centre-outward*7;
                body.Position=World(start,field.HeightAt(start));
                var impact=new BarrierImpact(start,outward,face.Material,outward*42,default,42,0,1,0);
                var part=torn?WheelDamage.Torn:WheelDamage.Detached;
                body.MatchWheel(1,part,torn,false,42,impact);
                var piece=body.GetNode<MeshInstance3D>(torn?"LooseTyre1":"FrontRightWheel");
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
                GD.Print($"Loose {part} · side {side} · {surface.Banking:F1}° bank · {face.Material} · centre gap {nearest:F3} m");
                body.Repair();
                checks++;
            }
        }
        GD.Print($"Loose wheel contacts passed · {checks} banked barrier sweeps");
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
        EndSession();
    }
}

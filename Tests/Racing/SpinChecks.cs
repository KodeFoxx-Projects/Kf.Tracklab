using V=System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    internal static void CheckRecoverableSpin()
    {
        const float dt=1f/120;
        static void Check(bool success,string detail)
        {
            if(!success) throw new Exception("Recovery · "+detail);
        }

        // Repeat one line on the inside of a bend, changing only the kerb.
        static Circuit Course(KerbMode kerb)=>new()
        {
            Name="Open apron",Closed=true,Width=16,PitSegment=2,
            Points=[new(-300,0,45){LeftBarrier=BarrierMaterial.Concrete,RightBarrier=BarrierMaterial.Concrete},
                new(300,0,70,kerb),new(300,260,45),new(-300,260,45)]
        };
        (float peak,int locked) Bend(KerbMode kerb)
        {
            var track=Course(kerb);
            var layout=Geometry.Build(track);
            var guide=new RaceLine(track,layout);
            var car=new HotLap(track,layout,guide,CarClass.GT,RunPlan.Push)
                {AutoDrive=false,_state=State.Running,TyreTemp=89};
            var p=layout.Road.First(x=>x.Tangent.Y>.43f);
            car.Position=p.Position+SurfaceMap.Right(p.Tangent)*7.52f;
            car.Forward=p.Tangent;
            car._velocity=27;
            car._road=SurfaceMap.Project(layout.Road,car.Position);
            car.RefreshContacts();
            float peak=0;
            int locked=0;
            for(int i=0;i<60;i++)
            {
                car.Step(dt,.56f,0,.55f);
                Check((car.Tyres.Kerb>0)==(kerb==KerbMode.Both),"kerb contact");
                if(car._patches.Any(x=>x.Locked)) locked++;
                peak=Math.Max(peak,car.Slip);
            }
            for(int i=0;i<100;i++) car.Step(dt,.26f,0,0);
            Check(car.Slip<.1f && car.ImpactCount==0 && car.Damage==0 && car._patches.All(x=>!x.Locked),"kerb recovery");
            return (peak,locked);
        }
        var flat=Bend(KerbMode.None);
        var raised=Bend(KerbMode.Both);
        Check(raised.peak>flat.peak+.15f && flat.locked==0 && raised.locked>5,"kerb saturation");
        Console.WriteLine($"Kerb pair · peak slip {flat.peak:F3} → {raised.peak:F3}, lock ticks {flat.locked} → {raised.locked}");

        var circuit=Course(KerbMode.Both);
        var road=Geometry.Build(circuit);
        var line=new RaceLine(circuit,road);
        var walls=new ClearanceMap();
        walls.Build(road,8);
        int middle=Enumerable.Range(0,road.Road.Length-1).MinBy(i=>road.Road[i].Position.LengthSquared());
        foreach(bool wet in new[]{false,true})
        foreach(int side in new[]{-1,1})
        {
            var type=wet?CarClass.Formula:CarClass.GT;
            var target=walls.Face(middle,side);
            var trace=new (V p,V h,float speed,float yaw,float slide,TrackFlag flag)[640];
            foreach(int rate in new[]{1,8})
            {
                var race=new HotLap(circuit,road,line,type,RunPlan.Push);
                if(wet) Check(race.ConfigureTyres(TyreCompound.Wet,1),"wet road");
                race.AutoDrive=false;
                race._state=State.Running;
                var (s,c)=MathF.SinCos(16*MathF.PI/180);
                race.Forward=new(c,side*s);
                race._velocity=40;
                var car=race._car;
                race.Position=target.A-side*V.UnitY*((car.Wheelbase*.5f-.25f)*s+car.HalfWidth+.2f);
                race._road=SurfaceMap.Project(road.Road,race.Position);
                race.RefreshContacts();
                int tick=0,recovered=0;
                float angle=0,slide=0,speed=0,energy=0;
                float inertia=(car.Wheelbase*car.Wheelbase+4*car.HalfWidth*car.HalfWidth)/12;
                while(tick<trace.Length)
                for(int step=0;step<rate*2;step++)
                {
                    race.Step(dt,recovered>0 && tick-recovered<=12?-.2f*side:0,recovered>0?.48f:0,0);
                    var sample=(race.Position,race.Forward,race.Speed,race.YawRate,race.SideSpeed,race.Flag);
                    if(rate==1) trace[tick]=sample;
                    else Check(trace[tick]==sample,"time grouping changed spin");
                    tick++;
                    if(race.ImpactCount==0) continue;
                    Check(race.ImpactCount==1 && !race.NeedsRecovery,"single recoverable strike");
                    if(recovered>0)
                    {
                        if(tick-recovered==12) Check(race.Steering*side<0 && race.Speed>speed,"manual input recovery");
                        continue;
                    }
                    float current=race.Speed*race.Speed+inertia*race.YawRate*race.YawRate;
                    if(energy>0) Check(current<=energy+.01f,"unpowered slide gained energy");
                    else Check(race.Flag==TrackFlag.DoubleYellow && race.ImpactCorner==(side<0?0:1),"corner and flag");
                    energy=current;
                    angle+=race.YawRate*dt;
                    slide=Math.Max(slide,Math.Abs(race.SideSpeed));
                    if(race._spinning) continue;
                    recovered=tick;
                    speed=race.Speed;
                }
                Check(recovered>0 && recovered+12<tick && -side*angle>2*MathF.PI && slide>25 &&
                    speed>6 && Math.Abs(race.SideSpeed)<1 && !race.AutoDrive && !race.LapValid,"rotation and recovery");
                if(rate==1) Console.WriteLine($"Spin {type} wet={wet} side={side} · {angle*180/MathF.PI:F1}° · {slide:F1} m/s lateral · recovered at {recovered*dt:F2} s and {speed:F2} m/s");
            }
        }
    }
}

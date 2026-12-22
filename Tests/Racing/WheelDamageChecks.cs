using V = System.Numerics.Vector2;

namespace TrackLab;

// Keep the controlled contact fixture in the test assembly. Collision sweeps
// are covered separately. Here the exact same load must reach every corner.
public sealed partial class HotLap
{
    internal static void CheckWheelDamage(Circuit track,Layout layout,RaceLine line)
    {
        int checks=0;
        foreach(var type in Enum.GetValues<CarClass>())
        foreach(bool wet in new[]{false,true})
        for(int corner=0;corner<4;corner++)
        {
            var car=new HotLap(track,layout,line,type,RunPlan.Push) { ExternalRecovery=true };
            const float dt=1f/120;
            void Check(bool ok,string reason)
            {
                if(!ok) throw new Exception($"Wheel damage · {type} corner {corner} · {reason}");
            }
            void Launch()
            {
                car.ResetCar();
                car._state=State.Running;
                car._velocity=16;
                car.AutoDrive=corner<2;
                car.Throttle=car.AppliedThrottle=car.Rpm=1;
                Check(!car.EngineCut && !car.UnsafeComponents && !car.BareRim(corner) &&
                    !car.CrackedRim(corner) && car.SteeringDamage==0 && car.BrakeDamage==0 &&
                    car.EngineDamage==0 && car.Wheel(corner)==WheelDamage.Intact,"repair");
            }
            void Strike(float load,int index)
            {
                car._impactCooldown=0;
                float speed=load*car._car.ImpactResistance;
                V facing=SurfaceMap.Right(car.Forward)*(index%2==0?1:-1);
                V incoming=-speed*facing+car.Forward*18;
                var contact=new BarrierContact(0,car.Position,facing,.01f,BarrierMaterial.Concrete);
                var hit=BarrierResponse.For(contact.Material).Resolve(contact,car.Position,incoming,0,car._car.Mass,
                    2,wet?1:0,index,out var effective);
                car.BarrierHit(hit,effective);
            }
            Launch();
            Strike(6,corner);
            Check(car.Damage==0 && !car.PitRequested && !car.EngineCut,"cosmetic strike");
            Strike(13.5f,corner);
            Check(car.Wheel(corner)==WheelDamage.Punctured && !car.BareRim(corner) &&
                car.PitRequested && !car.NeedsRecovery,"puncture");
            Strike(10,corner);
            Check(car.Wheel(corner)==WheelDamage.Torn && car.BareRim(corner) &&
                !car.CrackedRim(corner) && !car.NeedsRecovery,"strip tyre");
            Strike(10,corner);
            Check(car.Wheel(corner)==WheelDamage.Cracked && car.CrackedRim(corner) &&
                car.BrakeDamage>0 && !car.NeedsRecovery,"fracture barrel");
            Strike(11,corner);
            Check(car.HasLostWheel && car.BareRim(corner) && car.NeedsRecovery && car.EngineCut &&
                !car.LapValid && car.ImpactWheel==corner,"rim loss and stop");
            Launch();
            Strike((car._car.OpenWheel?31:38)/1.1f,corner);
            Check(car.HasHangingWheel && !car.HasLostWheel && !car.BareRim(corner) && car.UnsafeComponents &&
                car.EngineCut && car.Throttle==0 && car.AppliedThrottle==0 && car.Rpm==0 &&
                car.DriverRequestsHelp && !car.ParkForRecovery() && car.Flag==TrackFlag.DoubleYellow,"retained wheel");
            int incident=car.DamageEvent;
            Strike(13,corner^1);
            Check(car.HasHangingWheel && !car.HasLostWheel,"wrong corner cannot break retention");
            Strike(13,corner);
            Check(!car.HasHangingWheel && car.HasLostWheel && car.SuspensionBroken &&
                car.DamageEvent==incident && car.Wheel(corner^1)==WheelDamage.Intact,"secondary hit");
            for(int i=0;i<600;i++)
            {
                if(i==120) car.AutoDrive=!car.AutoDrive;
                car.Step(dt,1,1,0);
            }
            Check(car.EngineCut && car.Rpm==0 && car.Speed==0 && car.Flag==TrackFlag.Red &&
                car.DamageEvent==incident && car.Lap==0 && car.Learned==0,"stop survives takeover");
            Launch();
            Strike(41,corner);
            Check(car.HasLostWheel && !car.BareRim(corner) && car.BrakeDamage>0 &&
                (corner<2 ? car.SteeringDamage==1 : car.EngineDamage>0),"direct separation");
            checks++;
        }
        Console.WriteLine($"Wheel damage passed · {checks} wet/dry corner cases · puncture, tyre loss, rim fracture, hanging, detach, stop and repair");
        var strikes=new HashSet<BarrierImpact>();
        foreach(int seed in new[]{211,212,213,224})
        {
            var one=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
            var two=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
            if(!one.TryStageCrash(seed) || !two.TryStageCrash(seed)) throw new Exception("Stunt launch");
            for(int i=0;i<360 && one.StagingCrash;i++)
            {
                one.StepCrash(1f/120);
                two.StepCrash(1f/120);
                if(one.Position!=two.Position || one.Forward!=two.Forward || one.CrashSlip!=two.CrashSlip ||
                    one.LastBarrierHit!=two.LastBarrierHit) throw new Exception("Recorded seed changed the impact");
            }
            if(!one.EngineCut || !one.NeedsRecovery || one.ImpactCount!=1) throw new Exception("Incomplete stunt");
            strikes.Add(one.LastBarrierHit);
        }
        if(strikes.Count<3) throw new Exception("Repeated staging reused the same strike");
        Console.WriteLine($"Stunt seeds passed · 4 matched pairs · {strikes.Count} distinct impacts");
    }
}

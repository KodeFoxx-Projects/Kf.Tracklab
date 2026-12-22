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
            // Repeat a complete stop with the built-in recovery clock. The
            // scene owns the truck in game, but the same flags and repair
            // state must survive until the recovery service in simulation.
            (int red,int service,int release,V position,V heading) Recover(bool retained)
            {
                car=new HotLap(track,layout,line,type,RunPlan.Push);
                if(wet) Check(car.ConfigureTyres(TyreCompound.Wet,1),"wet road");
                Launch();
                car.AutoDrive=true;
                Strike(retained?(car._car.OpenWheel?31:38)/1.1f:41,corner);
                Check(car.Flag==TrackFlag.DoubleYellow && car.HasHangingWheel==retained &&
                    car.HasLostWheel!=retained && car.NeedsRecovery,"initial stop");
                int red=0,service=0;
                for(int tick=1;tick<=120*40;tick++)
                {
                    car.Step(dt,0,0,0);
                    if(car.Flag==TrackFlag.Red && red==0) red=tick;
                    if(car.ServiceRemaining>0 && service==0)
                    {
                        Check(red>0 && tick-red>=599 && car.LastService.Reason==PitWork.Recovery &&
                            car.Damage==0 && !car.EngineCut && !car.NeedsRecovery,"garage clearance");
                        service=tick;
                    }
                    if(car.CompletedStops==0) continue;
                    Check(service>0 && Math.Abs((tick-service)*dt-car.LastService.Duration)<.01f &&
                        car.Flag==TrackFlag.Green && car.CompletedStops==1 && !car.UnsafeComponents &&
                        car.Wheel(corner)==WheelDamage.Intact && car.LapValid,"release and restart");
                    return (red,service,tick,car.Position,car.Forward);
                }
                throw new Exception($"Wheel recovery timed out · {type} · {corner}");
            }
            foreach(bool retained in new[]{true,false})
                Check(Recover(retained)==Recover(retained),"recovery replay changed");
            checks++;
        }
        Console.WriteLine($"Wheel recovery passed · {checks*2} matched pairs · grip, flags, automatic service and restart");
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
        CheckRecoverableSpin();
        CheckDrivingIncidents(track);
    }

    // Feed the ordinary manual-control path from the pit exit. No pose
    // injection, stunt driver, direct barrier call or damage override.
    static void CheckDrivingIncidents(Circuit wetCorner)
    {
        const float dt=1f/120;
        int pairs=0;
        // A one-second turn into a street wall, an exit across the open
        // apron and a missed braking point on wet asphalt.
        foreach(var (track,turn,wet) in new[]{
            (Antwerp.Create().First(),.75f,false),
            (Heathrow.Create().First(),-.35f,false),
            (wetCorner,0f,true)})
        {
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            foreach(var type in new[]{CarClass.Formula,CarClass.GT})
            {
                HotLap Start()
                {
                    var drive=new HotLap(track,layout,line,type,RunPlan.Push) { ExternalRecovery=true };
                    if(wet) drive.ConfigureTyres(TyreCompound.Wet,1);
                    return drive;
                }
                var a=Start();
                var b=Start();
                float steering=type==CarClass.GT && turn>0?-turn:turn;
                int contact=-1,manualTicks=0;
                float rotation=0,slide=0,water=0;
                V approach=default;
                for(int tick=0;tick<120*90;tick++)
                {
                    if(a.AutoDrive && a.LapTime>3 && a.Speed>30) a.AutoDrive=b.AutoDrive=false;
                    if(!a.AutoDrive && ++manualTicks>120) steering=0;
                    var before=a.Position;
                    a.Step(dt,steering,1,0);
                    b.Step(dt,steering,1,0);
                    if(a.Position!=b.Position || a.Forward!=b.Forward || a.Damage!=b.Damage ||
                        a.LastBarrierHit!=b.LastBarrierHit || a.Flag!=b.Flag || a.CrashSeed!=null)
                        throw new Exception("Ordinary impact changed with identical input");
                    if(contact<0 && a.ImpactCount>0)
                    {
                        if(a.AutoDrive || a.LapValid || a.Flag is not (TrackFlag.Yellow or TrackFlag.DoubleYellow))
                            throw new Exception($"Manual impact {track.Name} {type} AI {a.AutoDrive} valid {a.LapValid} flag {a.Flag} load {a.ImpactSpeed:F1}");
                        contact=tick;
                        water=a.LocalWetness;
                        approach=a.Forward;
                    }
                    if(contact<0 || contact==tick) continue;
                    rotation+=Math.Abs(a.YawRate)*dt;
                    slide+=V.Distance(before,a.Position);
                    if(tick==contact+84) break;
                }
                if(contact<0 || a.ImpactCount!=1 || !float.IsFinite(slide+rotation) || slide<=0 ||
                    (water>.5f)!=wet || a.Wheel(a.ImpactCorner)!=b.Wheel(b.ImpactCorner))
                    throw new Exception($"Missing or duplicate manual impact {track.Name} {type} count {a.ImpactCount}");
                var hit=a.LastBarrierHit;
                Console.WriteLine(FormattableString.Invariant(
                    $"Manual strike · {track.Name} {type} · corner {hit.Corner} heading {approach} normal {hit.Normal} speed {hit.Incoming.Length():F2} closing {hit.ClosingSpeed:F2} outgoing {hit.Outgoing.Length():F2} wet {water:F2} · 0.7s slide {slide:F2} yaw {rotation:F2} heading {a.Forward} position {a.Position} wheel {a.Wheel(hit.Corner)} flag {a.Flag}"));
                pairs++;
            }
        }
        Console.WriteLine($"Manual incidents passed · {pairs} matched pairs");
    }
}

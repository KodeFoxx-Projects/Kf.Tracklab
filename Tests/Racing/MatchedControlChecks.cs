using V=System.Numerics.Vector2;
using Bend=TrackLab.PracticeExample.Bend;
namespace TrackLab;

public sealed partial class HotLap
{
    readonly record struct StopSample(float Speed, V Position, float Applied, float Load, float Slip,
        float Scrub, int Gear, float Rpm, int Locked);

    internal static void CheckMatchedControls()
    {
        System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
        MatchedStops();
        MatchedTurns();
    }

    // Repeat the exact same 120 Hz command stream. Batches represent physics
    // step grouping only. This does not measure renderer or device latency.
    static void MatchedStops()
    {
        const float dt=1f/120;
        var track=new Circuit { Width=16,Closed=true,
            Points=[new(0,0,120),new(1800,0,120),new(1800,650,120),new(0,650,120)] };
        var layout=Geometry.Build(track);
        var guide=new RaceLine(track,layout);
        var centre=layout.Road.Select(s=>s.Position).ToArray();
        int count=0;
        foreach(var type in Enum.GetValues<CarClass>())
        foreach(bool pad in new[]{false,true})
        foreach(float request in new[]{.7f,1f})
        {
            float dry=0;
            foreach(bool wet in new[]{false,true})
            {
                string key=$"{type}/{(pad?"regulated":"direct")}/{request:F1}/{(wet?"wet":"dry")}";
                void Check(bool success,string detail)
                {
                    if(!success) throw new Exception($"Stop {key} {detail}");
                }
                List<StopSample> State(int batch)
                {
                    var r=new HotLap(track,layout,guide,type,RunPlan.Push)
                        { Assist=pad?DriveAssist.Assisted:DriveAssist.Off };
                    if(wet) Check(r.ConfigureTyres(TyreCompound.Wet,1),"fit wet");
                    r.RollingStart(new(centre,guide.Speeds),420,36);
                    r.AutoDrive=false;
                    Check(r.Speed==36 && r.WithinTrackLimits,"entry");
                    List<StopSample> samples=[new(r.Speed,r.Position,0,0,0,0,r.Gear,r.Rpm,0)];
                    for(int i=0;i<120*15 && r.Speed>0;i+=batch)
                    for(int j=0;j<batch && r.Speed>0;j++)
                    {
                        // Mixed input changes provenance, never braking policy.
                        r.GamepadDriving=batch==8 && i+j==20 ? !pad : pad;
                        r.Step(dt,0,0,request);
                        Check(r.WithinTrackLimits && r.Damage==0 && r.ImpactCount==0 &&
                            r._patches.All(p=>p.Surface==Surface.Asphalt && p.Load>0),"contact");
                        Check(r.Brake==request && r.AppliedBrake>=0 && r.AppliedBrake<=request &&
                            r.Speed<=samples[^1].Speed,"application");
                        samples.Add(new(r.Speed,r.Position,r.AppliedBrake,r.FrontLoadShare,r.Slip,
                            r.Tyres.Scrub,r.Gear,r.Rpm,r._patches.Count(p=>p.Locked)));
                    }
                    Check(r.Speed==0 && r.Tyres.Scrub==0,"stopped");
                    return samples;
                }
                var once=State(1);
                Check(once.SequenceEqual(State(1)) && once.SequenceEqual(State(8)),"repeatability");
                float travel=V.Distance(once[0].Position,once[^1].Position);
                if(!wet) dry=travel;
                else Check(travel>dry,"wet stop distance");
                int locks=once.Count(p=>p.Locked!=0);
                if(pad) Check(locks==0,"unregulated lock");
                else if(request==1) Check(locks>0,"full brake never locked");
                int at=once.FindIndex(p=>p.Speed<=18);
                float blend=(18-once[at-1].Speed)/(once[at].Speed-once[at-1].Speed);
                float half=V.Distance(once[0].Position,V.Lerp(once[at-1].Position,once[at].Position,blend));
                Check(half>0 && half<travel,"half-speed gate");
                Console.WriteLine($"STOP {key} half={half:F3} travel={travel:F3} dryDelta={travel-dry:F3} "+
                    $"seconds={(once.Count-1)*dt:F3} lock={locks} peak={once.Max(p=>p.Scrub):F3} "+
                    $"front={once.Max(p=>p.Load):F3} avgBrake={once.Skip(1).Average(p=>p.Applied):F3}");
                count++;
            }
        }
        Console.WriteLine($"Matched stops passed: {count} conditions, {count*3} trajectories");
    }

    // Feed the same line follower's guidance into the manual physics path
    // after a common rolling approach. Digital commands carry quantization
    // error to the next frame. The stick is already calibrated and normalized.
    static void MatchedTurns()
    {
        const float dt=1f/120;
        int runs=0;
        foreach(var bend in Enum.GetValues<Bend>())
        foreach(var type in new[]{CarClass.Formula,CarClass.GT,CarClass.Truck})
        foreach(bool wet in new[]{false,true})
        {
            var track=PracticeExample.CircuitFor(bend);
            var layout=Geometry.Build(track);
            var guide=new RaceLine(track,layout);
            float? entry=null;
            foreach(string proxy in new[]{"AI","Binary","NormalPad"})
            {
                string key=$"{bend}/{type}/{(wet?"wet":"dry")}/{proxy}";
                var drill=new CornerPractice(track,layout,guide,type,1,
                    proxy=="NormalPad"?DriveAssist.Assisted:DriveAssist.Off);
                var r=drill.Race;
                if(wet) r.PrepareWetTrace();
                drill.Retry(LineChoice.Reference,proxy!="AI");
                float steeringError=0,pedalError=0;
                float steer=0,brake=0,gas=0;
                int ticks=0,frame=0,clipped=0;
                static float Digital(float input,ref float residual)
                {
                    float value=Math.Clamp(input,-1,1)+residual;
                    int send=Math.Abs(value)<.5f?0:Math.Sign(value);
                    residual=value-send;
                    return send;
                }
                while(!drill.Finished && ++ticks<120*90)
                {
                    if(drill.Running && !r.AutoDrive)
                    {
                        var demand=r.Drive(dt);
                        // Hold each simulated 60 Hz input across two physics ticks.
                        if(frame++%2==0)
                        {
                            if(proxy=="Binary")
                            {
                                steer=Digital(demand.steer,ref steeringError);
                                float pedal=Digital(demand.throttle-demand.brake,ref pedalError);
                                brake=Math.Max(0,-pedal);
                                gas=Math.Max(0,pedal);
                            }
                            else
                            {
                                r.GamepadDriving=true;
                                // Invert the production steering curve to request
                                // the same turn. Report saturation at full stick.
                                float lo=-1,hi=1;
                                float Response(float v)=>r._car.PadSteering(v,r.Speed,r.TyreGripFactor);
                                if(Math.Abs(demand.steer)>Response(1)) clipped++;
                                for(int j=0;j<18;j++)
                                {
                                    float middle=(lo+hi)*.5f;
                                    if(Response(middle)<demand.steer) lo=middle;
                                    else hi=middle;
                                }
                                r.PadStick=(lo+hi)*.5f;
                                steer=Response(r.PadStick);
                                gas=demand.throttle;
                                brake=demand.brake;
                            }
                        }
                    }
                    drill.Step(dt,steer,gas,brake);
                }
                entry??=drill.EntrySpeed;
                if(entry!=drill.EntrySpeed || entry<=0 || !drill.Valid || !drill.Finished || r.ImpactCount!=0 ||
                    drill.ExitSpeed<=0 || drill.DownstreamTime is not >0 || drill.DownstreamSpeed<=0 ||
                    !float.IsFinite(drill.ExitSpeed+drill.DownstreamTime.Value+drill.DownstreamSpeed) ||
                    (frame==0)!=(proxy=="AI") || r.GamepadDriving!=(proxy=="NormalPad") ||
                    wet!=(r.Compound==TyreCompound.Wet))
                    throw new Exception(key+" unmatched entry, control, condition or invalid pass");
                Console.WriteLine($"TURN {key} entry={drill.EntrySpeed:F3} exit={drill.ExitSpeed:F3} "+
                    $"gate={drill.DownstreamTime:F3} final={drill.DownstreamSpeed:F3} "+
                    $"pickup={drill.ThrottlePickup:F2} clipped={clipped}");
                runs++;
            }
        }
        Console.WriteLine($"Matched turns passed: {runs} legal synthetic runs");
    }
}

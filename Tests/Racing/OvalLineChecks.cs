using TrackLab;
using V=System.Numerics.Vector2;
using V3=System.Numerics.Vector3;

// #150. All experiments use a fresh, identical dry Soft out-lap. Only after
// the timing stripe do we change either the pace order or the target line.
static class OvalLineChecks
{
    const float Dt=1f/120;
    static readonly Vehicle Formula=Vehicle.For(CarClass.Formula);
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Highbank: "+detail);
    }

    readonly record struct Pass(float Seconds,float Distance,float Entry,float Exit,float Split,float Through,
        float Peak,float Sustained,float Steering,float MeanThrottle,float Slip,float Margin,
        float Roll,float GripBound,float AxleDemand);

    // Highbank turns left throughout. Ease towards a constant inside offset,
    // tapering back to the original path at the start/finish line. Recompute
    // the speed envelope normally. Nothing is installed on a gameplay car.
    static void Inside(HotLap car,Layout layout,float blend)
    {
        var path=(V[])car.PlannedTrajectory().Line.Clone();
        for(int i=0;i<path.Length-1;i++)
        {
            var p=layout.Road[i];
            float gap=Math.Abs(MathF.IEEERemainder(p.Distance-layout.StartDistance,layout.Length));
            float u=Math.Min(1,gap/250);
            var target=p.Position-SurfaceMap.Right(p.Tangent)*5;
            path[i]=V.Lerp(path[i],target,blend*u*u*(3-2*u));
        }
        path[^1]=path[0];
        car.Follow(new(path,HotLap.BrakingFor(Formula).AttackSpeeds(layout,path)));
    }

    static V3 Velocity(HotLap car)=>V3.Normalize(new(car.Forward,car.Grade))*car.Speed+
        new V3(SurfaceMap.Right(car.Forward),0)*car.SideSpeed;

    static Pass Measure(HotLap car,Layout layout,float width,bool pulse=false)
    {
        int begin=car.Lap,count=0,padTicks=0;
        float metres=0,entry=0,exit=0,start=0,end=0,through=0,peak=0,sustained=0,steer=0,throttle=0,slip=0;
        float margin=float.MaxValue,window=0;
        float peakRoll=0,gripBound=0,axle=0;
        var loads=new float[60]; // half-second mean of absolute acceleration
        var road=SurfaceMap.Project(layout.Road,car.Position);
        while(car.Lap==begin && count<120*50)
        {
            var previous=car.Position;
            var velocity=Velocity(car);
            float before=car.Progress,speed=car.Speed,grip=car.TyreGripFactor;
            bool input=pulse && before>=1695 && padTicks<30;
            car.AutoDrive=!input;
            car.GamepadDriving=input;
            if(input) padTicks++;
            car.Step(Dt,input?Formula.PadSteering(-1,speed,grip):0,1,0);
            Check(car.WithinTrackLimits && car.LapValid && car.Damage==0 && !car.PitRequested &&
                car.ImpactCount==0 && car.Tyres is {Grass:0,Gravel:0,Kerb:0},"unsafe lap");
            metres+=V.Distance(previous,car.Position);
            throttle+=car.Throttle;
            slip=Math.Max(slip,car.Slip);
            road=SurfaceMap.Project(layout.Road,car.Position,road.Index);
            // Stricter than the legal one-tyre rule. Check all four outside
            // shoulders against the projected white line, including yaw.
            for(int i=0;i<4;i++)
            {
                var shoulder=car.Position+car.Forward*(Formula.Wheelbase*(i<2?.5f:-.5f))+
                    SurfaceMap.Right(car.Forward)*(i%2==0?Formula.HalfWidth:-Formula.HalfWidth);
                float offset=SurfaceMap.Project(layout.Road,shoulder,road.Index).Offset;
                margin=Math.Min(margin,SurfaceMap.TrackEdge(width/2)-Math.Abs(offset));
            }
            if(before<423+160)
            {
                void Gate(float at,ref float time,ref float velocity)
                {
                    if(before>=at || car.Progress<at) return;
                    float t=(at-before)/(car.Progress-before);
                    time=(count+t)*Dt;
                    velocity=float.Lerp(speed,car.Speed,t)*3.6f;
                }
                float unused=0;
                Gate(423-80,ref start,ref entry);
                Gate(423+80,ref end,ref exit);
                Gate(423+160,ref through,ref unused);
            }
            if(before is >=1650 and <=1770)
            {
                // Independent projection of the 3D velocity difference onto
                // the banked axis. A lateral meter is not a tyre-force sensor.
                var accel=(Velocity(car)-velocity)/(Vehicle.Gravity*Dt)+V3.UnitZ;
                float roll=car.Banking*MathF.PI/180*V.Dot(car.Forward,road.Forward);
                var axis=new V3(SurfaceMap.Right(car.Forward)*MathF.Cos(roll),-MathF.Sin(roll));
                Check(Math.Abs(V3.Dot(accel,axis)-car.LateralG)<.005f,"banked acceleration");
                float g=Math.Abs(car.LateralG);
                if(g>peak)
                {
                    peak=g; steer=car.Steering; peakRoll=roll*180/MathF.PI;
                    // Generous ceiling before longitudinal load and axle
                    // distribution. Banking support is clamped at +0.35.
                    gripBound=(Formula.GripAt(speed)+.35f*Formula.Grip)*grip/Vehicle.Gravity;
                    axle=Math.Max(car.FrontUtilisation,car.RearUtilisation);
                }
                int index=count%loads.Length;
                window+=g-loads[index];
                loads[index]=g;
                sustained=Math.Max(sustained,window/loads.Length);
            }
            count++;
        }
        Check(car.LastCrossingTimed && car.Lap==begin+1 && start>0 && end>start && through>end &&
            sustained>0 && peak>=sustained && (!pulse || padTicks==30),"incomplete gates");
        Check(peakRoll is >=-14.01f and <-12 && peak<gripBound && margin>0,"bank, load or shoulder margin");
        return new(car.LastLap,metres,entry,exit,end-start,through-start,peak,sustained,steer,throttle/count,slip,margin,
            peakRoll,gripBound,axle);
    }

    internal static void Run()
    {
        var track=Examples.All().Single(c=>c.Name=="Highbank Oval");
        var layout=Geometry.Build(track);
        var guide=new RaceLine(track,layout);
        (float fuel,float wear,float grip,V position,float speed)? initial=null;
        Pass[] Trial(PaceOrder order,float blend=0,bool pulse=false)
        {
            var car=new HotLap(track,layout,guide,CarClass.Formula,RunPlan.Push){ Assist=DriveAssist.Assisted };
            Check(car.ConfigureTyres(TyreCompound.Soft,0),"Soft setup");
            for(int i=0;i<120*120 && car.Lap==0;i++) car.Step(Dt,0,0,0);
            var setup=(car.Fuel,car.Wear,car.TyreGripFactor,car.Position,car.Speed);
            initial??=setup;
            Check(initial.Value==setup && car.FlyingLap && car.SetPaceOrder(order),"mismatched entry");
            if(blend>0) Inside(car,layout,blend);
            var results=new Pass[pulse?1:2];
            for(int i=0;i<results.Length;i++)
            {
                var p=results[i]=Measure(car,layout,track.Width,pulse);
                Console.WriteLine($"{order} inside {blend:F2} pulse {pulse} L{i+1} {p.Seconds:F3}s {p.Distance:F1}m "+
                    $"gas {100*p.MeanThrottle:F1}% 423m {p.Entry:F1}->{p.Exit:F1} km/h {p.Split:F3}s +80 {p.Through:F3}s "+
                    $"1711m {p.Peak:F2}g peak {p.Sustained:F2}g/0.5s steer {p.Steering:F3} slip {p.Slip:F3} margin {p.Margin:F2}m "+
                    $"roll {p.Roll:F1}deg ceiling {p.GripBound:F2}g axle demand {p.AxleDemand:F2}");
            }
            return results;
        }
        var plan=Trial(PaceOrder.Plan);
        var conserve=Trial(PaceOrder.Conserve);
        var push=Trial(PaceOrder.Push);
        var qualifying=Trial(PaceOrder.Qualifying);
        var inside=Trial(PaceOrder.Push,.5f);
        var tighter=Trial(PaceOrder.Push,1f);
        var transient=Trial(PaceOrder.Push,pulse:true);
        for(int i=0;i<push.Length;i++)
        {
            Check(conserve[i].Seconds>plan[i].Seconds && conserve[i].MeanThrottle<qualifying[i].MeanThrottle,
                "pace order lost");
            Check(inside[i].Distance<push[i].Distance && inside[i].Seconds+.02f<push[i].Seconds &&
                inside[i].Through+.01f<push[i].Through && Math.Abs(inside[i].Entry-push[i].Entry)<1 &&
                inside[i].Exit+1>push[i].Exit && inside[i].Margin>1 && inside[i].Slip<.1f &&
                inside[i].Sustained<push[i].Sustained+.25f,"shorter arc must repeat its gain through the exit");
            Check(tighter[i].Margin<inside[i].Margin,"aggressive arc should consume more of the safety margin");
        }
        Check(transient[0].Peak>transient[0].Sustained && transient[0].Peak>push[0].Peak,
            "distinguish a brief full-stick input from sustained cornering");
    }
}

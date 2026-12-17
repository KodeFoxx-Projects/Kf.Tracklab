using TrackLab;

// Two synthetic layouts isolate line choice. TrackLab Formula is the proxy.
// Neither the geometry nor these measurements represent a real Gen4 car.
static class CornerExperimentChecks
{
    const float Dt=1f/120;
    readonly record struct Pass(float Fuel,float Entry,float Minimum,float Apex,float ApexTime,
        float Pickup,float Exit,float ExitGate,float Through,float Finish);

    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Formula experiment: "+detail);
    }

    static Pass Attempt(CornerPractice drill,LineChoice line,float length)
    {
        drill.Retry(line,false);
        var car=drill.Race;
        Check(car.AutoDrive && car.Compound==TyreCompound.Medium && car.Wetness==0 && car.Wear==0,"dry Medium setup");
        float fuel=car.Fuel,travel=0,exit=0,through=0,pickup=0;
        for(int tick=0;tick<120*30 && !drill.Finished;tick++)
        {
            float start=car.Progress,speed=car.Speed,time=drill.Time;
            drill.Step(Dt,0,0,0);
            float step=MathF.IEEERemainder(car.Progress-start,length);
            // First half-throttle sample after the first apex, at 120 Hz.
            if(drill.ApexTime>0 && pickup==0 && car.Throttle>=.5f && car.Brake<.02f) pickup=drill.Time;
            if(exit==0 && drill.ExitSpeed>0)
            {
                // CornerPractice interpolates speed within this same step.
                // Recover the common gate rather than timing 80 m from the
                // first sample after the exit (a different point each run).
                float fraction=(drill.ExitSpeed-speed)/(car.Speed-speed);
                Check(fraction is >=0 and <=1,"exit interpolation");
                exit=travel+fraction*step;
            }
            if(exit>0 && through==0 && travel+step>=exit+80)
                through=time+Dt*(exit+80-travel)/step;
            travel+=step;
        }
        Check(drill.Finished && drill.Valid && car.ImpactCount==0 && car.BestLap==0 &&
            through>drill.ApexTime && pickup>=drill.ApexTime && drill.Time>through,"clean complete local trial");
        return new(fuel,drill.EntrySpeed,drill.MinSpeed,drill.ApexSpeed,drill.ApexTime,pickup,
            drill.ExitSpeed,exit,through,drill.Time);
    }

    static float CleanLap(Circuit track,Layout layout,RaceLine guide,LineChoice line)
    {
        var car=new HotLap(track,layout,guide,CarClass.Formula,RunPlan.Push);
        Check(car.UseLine(1,line),"fit clean-lap comparison");
        for(int tick=0;tick<120*180;tick++)
        {
            int previous=car.Lap;
            car.Step(Dt,0,0,0);
            Check(car.LapValid && car.ImpactCount==0 && !car.PitRequested,"invalid lap in separate test");
            if(previous!=car.Lap && car.LastCrossingTimed) return car.LastLap;
        }
        throw new Exception("No full comparison lap");
    }

    public static void Run()
    {
        foreach(bool pair in new[]{false,true})
        {
            var track=new Circuit
            {
                Name=pair?"Opposite turns":"Hairpin",Closed=true,PitEnabled=false,Width=14,
                Points=pair?
                    [new(-500,0,60),new(0,0,25),new(45,55,25),new(550,55,75),new(550,450,75),new(-500,450,60)]:
                    [new(-500,0,65),new(0,0,18),new(-480,270,55),new(-650,270,60),new(-650,0,60)]
            };
            var layout=Geometry.Build(track);
            var guide=new RaceLine(track,layout);
            var drill=new CornerPractice(track,layout,guide,CarClass.Formula,1);
            Check(!layout.Intersects && (pair || CornerPractice.VLineCandidate(layout,1)),"representative geometry");
            var candidate=pair?LineChoice.Compromise:LineChoice.VLine;
            Pass Repeat(LineChoice choice)
            {
                var p=Attempt(drill,choice,layout.Length);
                Check(p==Attempt(drill,choice,layout.Length),"repeatability");
                float lap=CleanLap(track,layout,guide,choice);
                Console.WriteLine($"{track.Name} {choice} ×2 · km/h entry {3.6f*p.Entry:F1} min {3.6f*p.Minimum:F1} " +
                    $"apex {3.6f*p.Apex:F1} exit {3.6f*p.Exit:F1} · s apex {p.ApexTime:F3} throttle {p.Pickup:F3} " +
                    $"exit+80 {p.Through:F3} braking {p.Finish:F3} · separate AI lap {lap:F3}");
                return p;
            }
            var reference=Repeat(LineChoice.Reference);
            var late=Repeat(LineChoice.LateApex);
            var improved=Repeat(candidate);
            foreach(var p in new[]{late,improved})
                Check(reference.Entry==p.Entry && reference.Fuel==p.Fuel &&
                    Math.Abs(reference.ExitGate-p.ExitGate)<.01f,"unmatched approach or exit gate");
            Check(improved.Apex<reference.Apex && improved.Exit>reference.Exit &&
                improved.Through+.02f<reference.Through && improved.Finish+.02f<reference.Finish &&
                drill.LearnedLine==candidate,"apex sacrifice recovered through the following straight");
            Check(pair?late.Finish>reference.Finish:improved.ApexTime>reference.ApexTime,
                "linked compromise and slower first apex need distinct verdicts");
        }
    }
}

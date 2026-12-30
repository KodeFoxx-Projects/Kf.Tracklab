using TrackLab;

// Synthetic layouts isolate line choice. TrackLab Formula is the proxy.
// Neither the geometry nor these measurements represent a real Gen4 car.
static class CornerExperimentChecks
{
    const float Dt=1f/120;
    readonly record struct Pass(float Fuel,float Entry,float Minimum,float Apex,float ApexTime,
        float Pickup,float Exit,float ExitGate,float Through,float Finish,float PeakSlip,float SteeringTravel,
        float? ReleaseAt,float MinimumAt,float PickupAt,float ExitTime,float GateSpeed);

    enum Control { AI, Stock, Lift, LiftAndBrake, LiftAndCorrection, Blip, Unsafe }

    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Formula experiment: "+detail);
    }

    static Pass Attempt(CornerPractice drill,LineChoice line,Layout layout,Control control=Control.AI)
    {
        drill.Retry(line,control!=Control.AI);
        Check(drill.BrakeRelease==null && drill.ThrottlePickup==null && drill.DownstreamTime==null &&
            drill.Driven.Equals(default(CornerPractice.Markers)),
            "old control markers after retry");
        var car=drill.Race;
        float length=layout.Length;
        float crest=Array.Find(layout.Road,p=>p.Segment==1).Distance;
        float rise=0,fall=0,peakSlip=0,steeringTravel=0;
        Check(car.AutoDrive && car.Compound==TyreCompound.Medium && car.Wetness==0 && car.Wear==0,"dry Medium setup");
        float fuel=car.Fuel,travel=0,exit=0,through=0,pickup=0;
        int driveTicks=0;
        for(int tick=0;tick<120*30 && !drill.Finished;tick++)
        {
            float start=car.Progress,speed=car.Speed,time=drill.Time,steering=car.Steering;
            float position=MathF.IEEERemainder(start+layout.StartDistance-crest,length);
            var input=Controls(car,control,position);
            drill.Step(Dt,input.steer,input.throttle,input.brake);
            if(control==Control.Unsafe && !drill.Valid)
            {
                Check(!car.WithinTrackLimits || car.ImpactCount>0,"unsafe trace stopped for an unrelated reason");
                return default;
            }
            float step=MathF.IEEERemainder(car.Progress-start,length);
            if(drill.Running)
            {
                rise=Math.Max(rise,car.Grade);
                fall=Math.Min(fall,car.Grade);
                peakSlip=Math.Max(peakSlip,car.Slip);
                steeringTravel+=Math.Abs(car.Steering-steering);
            }
            // First half-throttle sample after the first apex, at 120 Hz.
            if(drill.ApexTime>0 && pickup==0 && car.Throttle>=.5f && car.Brake<.02f) pickup=drill.Time;
            if(drill.ThrottlePickup==null && drill.ApexTime>0)
                driveTicks=car.Throttle>=.5f && car.Brake<.02f ? driveTicks+1 : 0;
            else if(drill.ThrottlePickup!=null)
                Check(driveTicks>=11,"brief throttle blip accepted");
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
            {
                through=time+Dt*(exit+80-travel)/step;
                if(control!=Control.AI)
                    Check(position>Array.Find(layout.Road,p=>p.Segment==2).Distance-crest,
                        "downstream timing gate must clear both bends");
            }
            travel+=step;
        }
        Check(drill.Finished && drill.Valid && car.ImpactCount==0 && car.BestLap==0 &&
            through>drill.ApexTime && pickup>=drill.ApexTime && drill.Time>through,"clean complete local trial");
        if(control!=Control.AI) Check(rise>.02f && fall<-.05f,"timed section did not cross the crest");
        Check(drill.DownstreamTime is {} measured && Math.Abs(through-measured)<.001f &&
            drill.DownstreamSpeed>0 && drill.ExitTime>drill.ApexTime && drill.ExitTime<through &&
            drill.ThrottlePickup>=0,"interpolated exit + 80 m and sustained pickup");
        return new(fuel,drill.EntrySpeed,drill.MinSpeed,drill.ApexSpeed,drill.ApexTime,pickup,
            drill.ExitSpeed,exit,through,drill.Time,peakSlip,steeringTravel,drill.BrakeRelease,
            drill.MinimumAt,drill.ThrottlePickup!.Value,drill.ExitTime,drill.DownstreamSpeed);
    }

    static (float steer,float throttle,float brake) Controls(HotLap car,Control control,float position)
    {
        if(car.AutoDrive) return default;
        var (steer,throttle,brake)=car.ExperimentInputs(Dt);
        if(control==Control.Unsafe && position>=-45) return (-1,1,0);
        // All three alternatives use the same 18 m lift over the crest.
        // Vary one input at a time, keyed to distance rather than time.
        if(control!=Control.Stock && position is >=-8 and <10)
        {
            throttle=0;
            if(control==Control.Blip && position is >=1 and <4) throttle=1;
            if(control==Control.LiftAndBrake) brake=Math.Max(brake,.32f);
            if(control==Control.LiftAndCorrection) steer+=position<1?.65f:-.65f;
        }
        return (steer,throttle,brake);
    }

    // Keep the entry speed fixed within a class. A late pickup can buy a
    // better second turn, whereas a single hairpin rewards earlier drive.
    static void AcrossClasses(Circuit track,Layout layout,RaceLine guide,LineChoice candidate)
    {
        foreach(var car in Enum.GetValues<CarClass>())
        {
            var drill=new CornerPractice(track,layout,guide,car,1);
            (float entry,float apex,float pickup,float exit,float gate,float time) Repeat(LineChoice choice)
            {
                for(int pass=0;pass<2;pass++)
                {
                    drill.Retry(choice,false);
                    while(!drill.Finished) drill.Step(Dt,0,0,0);
                    Check(drill.Valid && drill.Race.ImpactCount==0 && drill.Driven.Turn<drill.Driven.Inside?.Metres &&
                        drill.Driven.Inside?.Metres<drill.Driven.Out?.Metres && drill.ThrottlePickup>=0 &&
                        drill.DownstreamTime>drill.ExitTime && drill.DownstreamSpeed>0,"complete legal markers");
                }
                return (drill.EntrySpeed,drill.ApexSpeed,drill.ThrottlePickup!.Value,drill.ExitSpeed,
                    drill.DownstreamSpeed,drill.DownstreamTime!.Value);
            }
            var a=Repeat(LineChoice.Reference);
            var b=Repeat(candidate);
            Check(a.entry==b.entry && drill.Race.BestLap==0,"matched approach without a lap record");
            if(candidate==LineChoice.LateApex)
                Check(drill.LearnedLine==LineChoice.Reference && b.time>=a.time,"preserve crest momentum");
            else if(car==CarClass.MonsterTruck)
            {
                // The wide, short-geared 4×4 can recover a slower hairpin
                // apex with later throttle. Its speed ceiling leaves too
                // little straight to earn back the linked approach.
                Check(b.apex<a.apex && b.exit>a.exit && b.gate>a.gate && b.pickup>a.pickup &&
                    (candidate==LineChoice.VLine ? b.time<a.time && drill.LearnedLine==candidate
                        : b.time>a.time && drill.LearnedLine==LineChoice.Reference),
                    "monster truck keeps the faster measured route");
            }
            else
            {
                Check(drill.LearnedLine==candidate && b.apex<a.apex && b.exit>a.exit && b.gate>a.gate &&
                    (candidate==LineChoice.VLine?b.pickup<a.pickup:b.pickup>a.pickup),
                    "exit priority and a linked compromise need different throttle strategies");
                // Fun Cup carries more speed past the hairpin's 80 m gate
                // but only earns back the time before the next braking zone.
                if(car==CarClass.FunCup && candidate==LineChoice.VLine)
                    Check(b.time>a.time && drill.Delta<-.02f,"Fun Cup wins the full section after the gate");
                else Check(b.time<a.time,"faster at the 80 m gate");
            }
            Console.WriteLine($"{track.Name} {car} Reference → {candidate} · pickup {a.pickup:F1} → {b.pickup:F1} m · "+
                $"exit {a.exit:F1} → {b.exit:F1}, gate {a.gate:F1} → {b.gate:F1} m/s · "+
                $"gate {b.time-a.time:+0.000;-0.000;0.000} s · retained {drill.LearnedLine}");
        }
    }

    static void Guided(Circuit track,Layout layout,RaceLine guide,int expected)
    {
        var drill=new CornerPractice(track,layout,guide,CarClass.Formula,1);
        drill.Guide();
        var pair=drill.Lesson!;
        Attempt(drill,LineChoice.Reference,layout);
        Attempt(drill,LineChoice.LateApex,layout);
        var a=pair.Reference!;
        var b=pair.Other!;
        float delta=b.Gate-a.Gate;
        Check(pair.Comparison && !pair.Rejected && !drill.HasReference &&
            a.Path[0]==b.Path[0] && a.Path.Length==b.Path.Length && a.Path.Length==CornerPractice.Pair.Steps+1 &&
            Math.Abs(a.Path[^1].Time-a.Gate)<.001f && Math.Abs(b.Path[^1].Time-b.Gate)<.001f &&
            (Math.Abs(delta)<.005f?0:Math.Sign(delta))==expected,"distance-matched private lesson");
        for(int i=1;i<a.Path.Length;i++)
            Check(a.Path[i].Time>a.Path[i-1].Time && b.Path[i].Time>b.Path[i-1].Time,"positive elapsed intervals");
        Console.WriteLine($"Private lesson {track.Name} Late apex · gate {delta:+0.000;-0.000;0.000} s · "+
            $"last lead change {pair.LeadChange?.ToString("F1")??"none"}");
        if(expected!=0) return;
        Attempt(drill,LineChoice.LateApex,layout,Control.Lift);
        Check(pair.Other is {Manual:true,Marks.Lift:<0,Release:null},"valid manual challenge");
        Attempt(drill,LineChoice.LateApex,layout,Control.Unsafe);
        Check(pair.Reference==a && pair.Other==null && !drill.HasReference,"invalid retry cleared trace");
        a.Path[0]=a.Path[0] with {Speed=a.Path[0].Speed-1};
        Attempt(drill,LineChoice.LateApex,layout);
        Check(pair.Rejected && !pair.Comparison,"mismatched entry excluded");
        drill.Retry(LineChoice.WideEntry,false);
        drill.Race.SetRain(1,1);
        drill.Step(Dt,0,0,0);
        Check(!drill.Valid && !pair.Comparison,"wet approach excluded");
    }

    static void Crest()
    {
        var track=PracticeExample.CircuitFor(PracticeExample.Bend.Crest);
        var layout=Geometry.Build(track);
        var guide=new RaceLine(track,layout);
        var drill=new CornerPractice(track,layout,guide,CarClass.Formula,1);
        Check(!layout.Intersects,"crest geometry");
        AcrossClasses(track,layout,guide,LineChoice.LateApex);
        Guided(track,layout,guide,0);
        // AutoDrive and manual steering use different response rates. Keep
        // the stock AI separate from the scripted manual-input control.
        (Pass Section,float Lap) Repeat(Control control,Pass? stock=null)
        {
            Pass Run()=>Attempt(drill,LineChoice.Reference,layout,control);
            var p=Run();
            Check(p==Run(),$"{control} crest repeatability");
            var lap=CleanLap(track,layout,guide,LineChoice.Reference,control);
            Check(lap==CleanLap(track,layout,guide,LineChoice.Reference,control),"repeatable clean lap");
            if(stock is {} baseline) Matched(baseline,p);
            string source=control==Control.AI?"AI":"script "+control;
            string delta=stock is {} reference?$" vs stock {p.Through-reference.Through:+0.000;-0.000;0.000} s":"";
            Console.WriteLine($"Crest {source} x2 | km/h entry {p.Entry*3.6f:F1} min {p.Minimum*3.6f:F1} " +
                $"apex {p.Apex*3.6f:F1} exit {p.Exit*3.6f:F1} | s apex {p.ApexTime:F3} throttle {p.Pickup:F3} " +
                $"exit+80 {p.Through:F3}{delta} braking {p.Finish:F3} lap {lap:F3} | " +
                $"peak slip {p.PeakSlip:F3} steering travel {p.SteeringTravel:F3}");
            return (p,lap);
        }
        var (ai,_)=Repeat(Control.AI);
        var stockPath=drill.Path.ToArray();
        var evidence=drill.ExportEvidence();
        var (stock,stockLap)=Repeat(Control.Stock);
        Matched(ai,stock);
        var (lift,liftLap)=Repeat(Control.Lift,stock);
        Check(drill.Driven is {Lift:<0,Brake:null} && drill.BrakeRelease==null,"lift-only approach");
        var blip=Attempt(drill,LineChoice.Reference,layout,Control.Blip);
        Check(blip.Pickup<lift.Pickup && blip.PickupAt>=10 && blip.ReleaseAt==null,
            "a 3 m throttle blip in a lift-only turn should not count as sustained drive or brake release");
        var (brake,brakeLap)=Repeat(Control.LiftAndBrake,stock);
        Check(drill.Driven.Brake<brake.ReleaseAt,"missing brake or release");
        var (correction,correctionLap)=Repeat(Control.LiftAndCorrection,stock);
        Check(lift.Pickup>stock.Pickup && lift.Exit>brake.Exit && lift.Through+.02f<brake.Through &&
            lift.Finish+.02f<brake.Finish && liftLap+.02f<brakeLap,"brake cost through the downhill exit");
        Check(correction.PeakSlip>lift.PeakSlip+.03f && correction.SteeringTravel>lift.SteeringTravel*1.5f &&
            Math.Abs(correction.Finish-lift.Finish)<.01f && Math.Abs(correctionLap-liftLap)<.01f,
            "extra steering bought no repeatable time and raised slip");
        Check(stock.Finish+.02f<lift.Finish && stockLap+.02f<liftLap,"retain stock when the lift loses");

        // Force a real excursion on a different path. Check both the saved
        // evidence and the actual trajectory after returning to Reference.
        Attempt(drill,LineChoice.WideEntry,layout,Control.Unsafe);
        Check(!drill.Valid && drill.Driven.Equals(default(CornerPractice.Markers)) &&
            !stockPath.SequenceEqual(drill.Path) && drill.LearnedLine==LineChoice.Reference &&
            drill.ExportEvidence().SequenceEqual(evidence),"scripted or unsafe samples replaced stock evidence");
        Check(Attempt(drill,LineChoice.Reference,layout)==ai && stockPath.SequenceEqual(drill.Path),
            "stock trajectory and timing after abandoning the unsafe path");
        Console.WriteLine("Crest unsafe path rejected. Stock AI evidence, trajectory and timing preserved.");
    }

    static void Matched(Pass reference,Pass other) =>
        Check(reference.Entry==other.Entry && reference.Fuel==other.Fuel &&
            Math.Abs(reference.ExitGate-other.ExitGate)<.01f,"unmatched approach or exit gate");

    static float CleanLap(Circuit track,Layout layout,RaceLine guide,LineChoice line,Control control=Control.AI)
    {
        var car=new HotLap(track,layout,guide,CarClass.Formula,RunPlan.Push);
        float crest=Array.Find(layout.Road,p=>p.Segment==1).Distance;
        Check(car.UseLine(1,line),"fit clean-lap comparison");
        for(int tick=0;tick<120*180;tick++)
        {
            int previous=car.Lap;
            if(car.FlyingLap && control!=Control.AI) car.AutoDrive=false;
            float position=MathF.IEEERemainder(car.Progress+layout.StartDistance-crest,layout.Length);
            var input=Controls(car,control,position);
            car.Step(Dt,input.steer,input.throttle,input.brake);
            Check(car.LapValid && car.ImpactCount==0 && !car.PitRequested,"invalid lap in separate test");
            if(previous!=car.Lap && car.LastCrossingTimed) return car.LastLap;
        }
        throw new Exception("No full comparison lap");
    }

    static void MirroredMarkers(int sign)
    {
        var track=new Circuit{Closed=true,PitEnabled=false,Width=14,
            Points=[new(-500,0,60),new(0,0,45),new(0,sign*500,60),new(-500,sign*500,65)]};
        var layout=Geometry.Build(track);
        var drill=new CornerPractice(track,layout,new RaceLine(track,layout),CarClass.Formula,1);
        float centre=Array.Find(layout.Road,p=>p.Segment==1).Distance;
        foreach(bool miss in new[]{false,true})
        {
            drill.Retry(LineChoice.Reference,miss);
            while(!drill.Finished)
            {
                var car=drill.Race;
                var input=car.AutoDrive?default:car.ExperimentInputs(Dt);
                float metres=MathF.IEEERemainder(car.Progress+layout.StartDistance-centre,layout.Length);
                // Deliberately open the steering while staying within track limits.
                if(miss && metres is >=-30 and <10) input.steer-=.55f*sign;
                drill.Step(Dt,input.steer,input.throttle,input.brake);
            }
            Check(drill.Valid && drill.MissedInside==miss && drill.BrakeRelease>drill.Driven.Brake &&
                drill.MinimumAt!=drill.Driven.Inside?.Metres,"missed inside point versus a clean drive");
            foreach(var m in new[]{drill.Planned,drill.Driven})
                Check(m.Brake<m.Turn && m.Turn<0 && m.Inside is {Metres:>0,Offset:>0} inner &&
                    m.Out is {Offset:<0} outer && outer.Metres>inner.Metres,"signed markers in both directions");
            string report=drill.MarkerReport();
            Check(report.Contains($"missed={miss}") && !report.Contains("pickup=none"),"marker log");
            Console.WriteLine($"Mirror {sign} · {report}");
        }
    }

    public static void Run()
    {
        foreach(var bend in Enum.GetValues<PracticeExample.Bend>())
        {
            var lesson=new PracticeExample(bend);
            foreach(var pair in new[]{lesson.Formula,lesson.Clio})
            {
                var a=pair.Reference!;
                var b=pair.Other!;
                Check(!pair.Rejected && pair.Comparison && !pair.Short && a.Path[0]==b.Path[0],"example setup");
                Check(bend switch
                {
                    PracticeExample.Bend.Crest=>a.Gate<=b.Gate && a.Finish<=b.Finish,
                    PracticeExample.Bend.Linked=>a.Pickup<b.Pickup && a.ApexSpeed>b.ApexSpeed &&
                        a.ExitSpeed<b.ExitSpeed && a.Gate>b.Gate && a.Finish>b.Finish,
                    _=>b.Pickup<a.Pickup && b.ExitSpeed>a.ExitSpeed && b.Gate<a.Gate && b.Finish<a.Finish
                },"example gate and finish");
                Console.WriteLine($"Lesson {bend} · apex {a.ApexSpeed:F1} → {b.ApexSpeed:F1} m/s · pickup {a.Pickup:F1} → {b.Pickup:F1} m · gate {b.Gate-a.Gate:+.000;-.000} s · finish {b.Finish-a.Finish:+.000;-.000} s");
            }
        }
        MirroredMarkers(1);
        MirroredMarkers(-1);
        var turn=new CornerPractice.Markers();
        turn.Turning(true,-50,.08f);
        turn.Turning(false,-40,.02f);
        turn.Turning(true,-30,.05f);
        Check(turn.Turn==null,"brief steering correction counted as turn-in");
        turn.Turning(true,-28,.06f);
        Check(turn.Turn==-30,"turn-in must retain the first sustained sample");
        Crest();
        foreach(bool pair in new[]{false,true})
        {
            var track=PracticeExample.CircuitFor(pair?PracticeExample.Bend.Linked:PracticeExample.Bend.Hairpin);
            var layout=Geometry.Build(track);
            var guide=new RaceLine(track,layout);
            var drill=new CornerPractice(track,layout,guide,CarClass.Formula,1);
            Check(!layout.Intersects && (pair || CornerPractice.VLineCandidate(layout,1)),"representative geometry");
            var candidate=pair?LineChoice.Compromise:LineChoice.VLine;
            AcrossClasses(track,layout,guide,candidate);
            Guided(track,layout,guide,pair?1:-1);
            Pass Repeat(LineChoice choice)
            {
                var p=Attempt(drill,choice,layout);
                Check(p==Attempt(drill,choice,layout),"repeatability");
                float lap=CleanLap(track,layout,guide,choice);
                Console.WriteLine($"{track.Name} {choice} ×2 · km/h entry {3.6f*p.Entry:F1} min {3.6f*p.Minimum:F1} " +
                    $"apex {3.6f*p.Apex:F1} exit {3.6f*p.Exit:F1} · s apex {p.ApexTime:F3} throttle {p.Pickup:F3} " +
                    $"exit+80 {p.Through:F3} braking {p.Finish:F3} · separate AI lap {lap:F3} · " +
                    $"m from apex release {p.ReleaseAt?.ToString("F1")??"none"} min {p.MinimumAt:F1} " +
                    $"sustained pickup {p.PickupAt:F1} · exit {p.ExitTime:F3} s · exit+80 {p.GateSpeed*3.6f:F1} km/h");
                return p;
            }
            var reference=Repeat(LineChoice.Reference);
            var late=Repeat(LineChoice.LateApex);
            var improved=Repeat(candidate);
            if(pair)
            {
                float limit=(Array.Find(layout.Road,p=>p.Segment==2).Distance-
                    Array.Find(layout.Road,p=>p.Segment==1).Distance)*.5f;
                Check(drill.Planned.Out is {Offset:>0} plan && plan.Metres<=limit &&
                    drill.Driven.Out is {Offset:>0} actual && actual.Metres<=limit,
                    "linked turn must protect the next approach");
            }
            Matched(reference,late);
            Matched(reference,improved);
            Check(improved.Apex<reference.Apex && improved.Exit>reference.Exit &&
                improved.Through+.02f<reference.Through && improved.Finish+.02f<reference.Finish &&
                drill.LearnedLine==candidate,"apex sacrifice recovered through the following straight");
            Check(pair?late.Finish>reference.Finish:improved.ApexTime>reference.ApexTime,
                "linked compromise and slower first apex need distinct verdicts");
        }
    }
}

namespace TrackLab
{
    public sealed partial class HotLap
    {
        // A reproducible steering target for scripted manual-input tests.
        // Only the tests can read the driver's requested inputs directly.
        internal (float steer,float throttle,float brake) ExperimentInputs(float dt)=>Drive(dt);
    }
}

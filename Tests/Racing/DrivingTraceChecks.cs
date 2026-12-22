using TrackLab;
using System.Globalization;
using Bend=TrackLab.PracticeExample.Bend;

// Only synthetic circuits and scripted input. Keep tick-level output opt-in.
static class DrivingTraceChecks
{
    const float Step=1f/120;
    internal static void Run()
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        int samples=0, runs=0;
        foreach(var bend in Enum.GetValues<Bend>())
        foreach(var type in new[]{CarClass.Formula,CarClass.GT})
        foreach(bool rain in new[]{false,true})
        {
            var track=PracticeExample.CircuitFor(bend);
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            var drill=new CornerPractice(track,layout,line,type,1);
            var car=drill.Race;
            if(rain) car.PrepareWetTrace();
            drill.Retry(LineChoice.Reference,false);
            string key=$"{bend}/{type}/{car.Compound}";
            if(rain!=(car.Compound==TyreCompound.Wet)) throw new Exception(key+" tyre mismatch");
            float previous=car.Progress,steer=0,brake=0,rpm=0,maxRelease=0,maxSteer=0,maxRpm=0;
            int ticks=0,gear=0,changes=0,lastChange=-120,lastSign=0,hunts=0;
            var apex=layout.Road.First(s=>s.Segment==1).Distance;
            while(!drill.Finished && ++ticks<120*90)
            {
                drill.Step(Step,0,0,0);
                if(!drill.Running && !drill.Finished) { previous=car.Progress; continue; }
                float d=car.Progress+layout.StartDistance-apex;
                d-=MathF.Round(d/layout.Length)*layout.Length;
                float advance=car.Progress-previous;
                advance-=MathF.Round(advance/layout.Length)*layout.Length;
                if(!float.IsFinite(advance+car.Rpm+car.Slip+car.FrontLoadShare+car.RequestedSteering) ||
                    Math.Abs(advance)>Math.Max(5,car.Speed*Step*3)) throw new Exception(key+" discontinuity");
                previous=car.Progress;
                if(gear>0)
                {
                    maxRelease=Math.Max(maxRelease,brake-car.AppliedBrake);
                    maxSteer=Math.Max(maxSteer,Math.Abs(car.Steering-steer));
                    maxRpm=Math.Max(maxRpm,Math.Abs(car.Rpm-rpm));
                    if(gear!=car.Gear)
                    {
                        int sign=Math.Sign(car.Gear-gear);
                        if(sign==-lastSign && ticks-lastChange<30) hunts++;
                        changes++;
                        lastChange=ticks;
                        lastSign=sign;
                    }
                }
                steer=car.Steering;
                brake=car.AppliedBrake;
                rpm=car.Rpm;
                gear=car.Gear;
                Console.Write($"TRACE {key} {ticks} {d:F3} {car.Speed:F3} {car.RequestedSteering:F4} {steer:F4} {car.Throttle:F4} {car.AppliedThrottle:F4} {car.Brake:F4} {brake:F4} {car.FrontLoadShare:F4} {car.Slip:F4} {rpm:F4} {gear}");
                for(int wheel=0;wheel<4;wheel++)
                {
                    var p=car.Patch(wheel);
                    if(!float.IsFinite(p.Load+p.LongitudinalSlip+p.LateralSlip) || p.Load<0) throw new Exception(key+" contact");
                    Console.Write($" {p.Load:F2} {p.LongitudinalSlip:F4} {p.LateralSlip:F4}");
                }
                Console.WriteLine();
                samples++;
            }
            Console.WriteLine($"DRIVE {key} valid={drill.Valid && drill.Finished} entry={drill.EntrySpeed:F2} release={drill.BrakeRelease:F1} pickup={drill.ThrottlePickup:F1} exit={drill.ExitSpeed:F2} gate={drill.DownstreamTime:F3} shifts={changes} hunts={hunts} maxRelease={maxRelease:F3} maxSteer={maxSteer:F3} maxRpm={maxRpm:F3}");
            if(!drill.Finished || !drill.Valid || hunts!=0)
                throw new Exception(key+" incomplete, invalid or hunting");
            runs++;
        }
        Console.WriteLine($"Driving traces passed: {runs} legal runs, {samples} synthetic control ticks");
    }
}

namespace TrackLab
{
    public sealed partial class HotLap
    {
        // The shipping lesson is dry only. Re-enter the garage here so
        // the fixture uses production wet tyres and the actual water map.
        internal void PrepareWetTrace()
        {
            ResetCar();
            IsPractice=false;
            if(!ConfigureTyres(TyreCompound.Wet,1)) throw new Exception("wet setup");
        }
    }
}

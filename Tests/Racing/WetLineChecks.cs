using System.Numerics;
using TrackLab;

static class WetLineChecks
{
    const float Step=1f/120;
    readonly record struct Tick(Vector2 Position,float Speed,float Target,float Steering,
        float Brake,float Throttle,float Applied,int Gear);
    readonly record struct Lap(float Seconds,int Braking,int Driving);

    public static void Run()
    {
        VerifyAutomatic();
        int pairs=0;
        var trace=new List<Tick>();
        foreach(var track in Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).Append(TeachingChecks.Foundry()))
        {
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            foreach(var car in Enum.GetValues<CarClass>())
            {
                string label=$"{track.Name} {car}";
                Lap Compare(float water)
                {
                    var compound=water==0?TyreOptions.Default(car):TyreCompound.Wet;
                    trace.Clear();
                    var normal=Drive(1);
                    var fast=Drive(8);
                    if(normal!=fast) throw new Exception($"{label} {compound} lap or pedal time changed at 8×");
                    return normal;

                    Lap Drive(int multiplier)
                    {
                        var driver=new HotLap(track,layout,line,car,RunPlan.Push);
                        if(!driver.ConfigureTyres(compound,water) || driver.Wetness!=water || driver.Compound!=compound)
                            throw new Exception($"{label} {compound} garage setup");
                        int ticks=0,braking=0,driving=0;
                        // A nominal 60 Hz frame groups two or sixteen fixed physics
                        // steps. Compare every tick, including the out lap.
                        while(ticks<120*1200)
                        for(int i=0;i<2*multiplier;i++)
                        {
                            bool timed=driver.FlyingLap;
                            int previous=driver.Lap;
                            driver.Step(Step,0,0,0);
                            if(!driver.AutoDrive || !driver.LapValid || driver.PitRequested || driver.Damage!=0 ||
                                driver.ImpactCount!=0 || driver.Surface is Surface.Grass or Surface.Gravel ||
                                timed && (!driver.WithinTrackLimits || driver.Flag is not (TrackFlag.None or TrackFlag.Green)))
                                throw new Exception($"{label} {compound} invalid at {driver.Progress:F1} m");
                            var sample=new Tick(driver.Position,driver.Speed,driver.TargetSpeed,driver.Steering,
                                driver.Brake,driver.Throttle,driver.AppliedThrottle,driver.Gear);
                            if(multiplier==1) trace.Add(sample);
                            else if(ticks>=trace.Count || trace[ticks]!=sample)
                                throw new Exception($"{label} {compound} control or path changed at tick {ticks}");
                            ++ticks;
                            if(!timed) continue;
                            if(driver.Brake>.05f) ++braking;
                            if(driver.AppliedThrottle>.5f) ++driving;
                            if(driver.Lap==previous) continue;
                            if(!driver.LastCrossingTimed || !(driver.LastLap>0) || driving==0 ||
                                ticks!=trace.Count || !driver.LastSectors.All(s=>s>0))
                                throw new Exception($"{label} {compound} incomplete flying lap");
                            return new(driver.LastLap,braking,driving);
                        }
                        throw new Exception($"{label} {compound} timed out");
                    }
                }

                var dry=Compare(0);
                var wet=Compare(1);
                if(wet.Seconds<=dry.Seconds || wet.Braking==dry.Braking && wet.Driving==dry.Driving)
                    throw new Exception($"{label} expected slower wet lap and different pedal use");
                ++pairs;
                Console.WriteLine(FormattableString.Invariant(
                    $"{label} dry/wet {dry.Seconds:F3}/{wet.Seconds:F3} s, braking {dry.Braking}/{wet.Braking} ticks, power {dry.Driving}/{wet.Driving} ticks"));
            }
        }
        Console.WriteLine($"{pairs} dry/wet AI pairs, identical physics and controls at 1× and 8×.");
    }

    static void VerifyAutomatic()
    {
        var track=Examples.All().Single(t=>t.Name=="Circuit Zolder");
        var layout=Geometry.Build(track);
        var guide=new RaceLine(track,layout);
        foreach(float water in new[]{1f,.45f})
        {
            var car=new HotLap(track,layout,guide,CarClass.Formula,RunPlan.Push);
            var tyre=water==1?TyreCompound.Wet:TyreCompound.Intermediate;
            if(!car.ConfigureTyres(tyre,water)) throw new Exception("wet programme");
            var setup=car.SnapshotForHardPush();
            var result=LineTrials.Automatic(track,layout,guide,setup,new(){{-1,LineChoice.Kerb}});
            if(result.Recalled || result.Choices.Count==0 || result.Choices.ContainsValue(LineChoice.Kerb) ||
                car.SnapshotForTrials().Choices.Count!=0) throw new Exception("private wet trial");
            var recalled=LineTrials.Automatic(track,layout,guide,setup,result.Choices);
            if(!recalled.Recalled || result.Baseline!=recalled.Baseline || result.Trial!=recalled.Trial ||
                result.SecondBaseline!=recalled.SecondBaseline || result.Trial+.02f>=result.Baseline)
                throw new Exception("stored wet proposal did not repeat");
            var pair=HardPush.RunPair(track,layout,guide,setup with {Automatic=true},default,new(result.Choices));
            if(pair.First!=result.Trial || pair.Second+.02f>=result.SecondBaseline)
                throw new Exception("second wet lap did not improve");
            Console.WriteLine($"Zolder {tyre} {result.Baseline:F3}/{result.SecondBaseline:F3} → {pair.First:F3}/{pair.Second:F3}, {result.Choices.Count} revalidated changes");
        }
    }
}

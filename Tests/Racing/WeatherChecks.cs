using TrackLab;
using System.Globalization;

static class WeatherChecks
{
    const float Step = 1f / 120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Weather: " + scenario);
    }

    public static void Run()
    {
        var track = Examples.All().Single(t => t.Name == "Silver Basin");
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        foreach (var car in Enum.GetValues<CarClass>())
        {
            var race = new HotLap(track, layout, line, car, RunPlan.Push);
            var baseline = TyreOptions.Default(car);
            Check(race.Compound == baseline && race.Wetness == 0, "default fit");
            Check(!race.ConfigureTyres(TyreCompound.Wet, float.NaN), "reject NaN");
            Check(race.ConfigureTyres(TyreCompound.Wet, 2) && race.Wetness == 1, "wetness clamp");
            Check(!race.QueueTyres(baseline == TyreCompound.Standard ? TyreCompound.Soft : TyreCompound.Standard), "wrong class");
            for (int tick = 0; tick < 120 * 700 && race.Lap < 1; ++tick) race.Step(Step, 0, 0, 0);
            Check(race.Lap == 1 && race.Wear > 0 && !race.ConfigureTyres(baseline, 0), "cannot hot-swap");
            Check(race.QueueTyres(baseline) && race.Compound == TyreCompound.Wet && race.NextCompound == baseline, "queued only");
            race.RequestPit();
            for (int tick = 0; tick < 120 * 700 && race.Lap > 0; ++tick) race.Step(Step, 0, 0, 0);
            Check(race.Lap == 0 && race.Compound == baseline && race.Wetness == 1 && race.Wear < .001f, "fit at service");
            Check(!race.ManualStopTyres && race.NextCompound == TyreCompound.Wet, "manual choice lasts one stop");
            CheckAutomaticStops(track, layout, line, car);
        }
        CheckBraking();
        CheckWheelTracks();
        CheckClearingLaps();
        RainLapChecks.Run();
        CheckBankedBraking();
        Console.WriteLine("Compound selection, wet running and tyre service passed.");
    }

    static void CheckAutomaticStops(Circuit track, Layout layout, RaceLine line, CarClass car)
    {
        var race = new HotLap(track, layout, line, car, RunPlan.Push);
        var dry = TyreOptions.Default(car);
        void Until(Func<bool> done)
        {
            for (int tick = 0; tick < 120 * 450 && !done(); tick++) race.Step(Step, 0, 0, 0);
            Check(done() && race.Damage == 0, $"{car} failed to reach pit gate from {race.Phase}");
        }
        void Report(string stage) => Console.WriteLine(FormattableString.Invariant(
            $"{car} {stage} water={race.TrackWetness:F3} recommended={TyreOptions.Recommended(car,race.TrackWetness,dry)} next={race.NextCompound} fitted={race.Compound}"));
        void Stop(TyreCompound expected, float rain, bool clearDuringService = false)
        {
            var old = race.Compound;
            int stops = race.CompletedStops;
            Check(!race.PitRequested, "no automatic weather stop");
            race.RequestPit();
            Report("request");
            race.SetRain(rain, rain == 0 ? 1 : 0);
            Until(() => race.Surface == Surface.Pit);
            Report("entry");
            Check(race.Compound == old && race.Phase != "SERVICE", "original tyres through pit entry");
            Until(() => race.Phase == "SERVICE");
            Report("service");
            Check(race.LastService.OldSet == old && race.LastService.NewSet == expected &&
                race.NextCompound == expected && race.Compound == old, $"{car} selected {expected} at the box");
            if (clearDuringService) race.SetRain(0, 1);
            Until(() => race.CompletedStops > stops);
            Report("release");
            Check(race.Phase == "OUT LAP" && race.Compound == expected &&
                race.TyreOptimum == TyreSetup.Select(car, expected, race.LocalWetness).Optimum, $"{car} fitted {expected}");
        }

        Until(() => race.Lap > 0);
        Check(race.NextCompound == dry, "dry start");
        Stop(TyreCompound.Wet, 1);
        race.SetRain(0, 1);
        Until(() => race.Lap > 0 && race.TrackWetness <= .04f);
        Check(race.Compound == TyreCompound.Wet && race.NextCompound == dry, "dry return queued only");
        Stop(dry, 0);

        race.SetRain(.45f);
        Until(() => race.Lap > 0 && race.TrackWetness == .45f);
        var damp = car == CarClass.Formula ? TyreCompound.Intermediate : TyreCompound.Wet;
        Check(race.NextCompound == damp && race.QueueTyres(dry) && race.NextCompound == dry, "pin mounted set");
        race.UseAutomaticTyres();
        Check(race.NextCompound == damp && !race.ManualStopTyres, "cancel manual choice");
        Stop(damp, .45f);
        if (car != CarClass.Formula) return;
        race.SetRain(.76f);
        Until(() => race.Lap > 0 && race.TrackWetness == .76f);
        Stop(TyreCompound.Wet, .76f, clearDuringService: true);
        Check(race.TrackWetness < .75f && race.NextCompound == damp, "service locked across the crossover");
    }

    static void CheckBankedBraking()
    {
        var track=Examples.All().Single(t=>t.Name=="Highbank Oval");
        var layout=Geometry.Build(track);
        var race=new HotLap(track,layout,new RaceLine(track,layout),CarClass.Formula,RunPlan.LongRun);
        Check(race.ConfigureTyres(TyreCompound.Wet,1),"banked wet setup");
        float peak=0;
        bool dry=false;
        for(int tick=0;tick<120*300;tick++)
        {
            if(tick>=120*36)
            {
                bool clearing=tick<120*201;
                race.SetRain(race.Rainfall+(clearing?-Step/45:Step/30),
                    race.Sunlight+(clearing?Step:-Step)/60);
            }
            race.Step(Step,0,0,0);
            dry|=race.TrackWetness==0;
            if(race.Brake>.2f && race.Speed>10) peak=Math.Max(peak,race.FrontUtilisation);
            Check(race.LapValid && race.Damage==0,"banked entry while conditions change");
        }
        Check(dry && race.TrackWetness==1 && race.Lap>=4 && peak is >.7f and <1.12f,
            $"banked rain return and brake pressure, peak front demand {peak:F2}");
    }

    static void CheckWheelTracks()
    {
        var track=new Circuit
        {
            Width=16, Closed=true,
            Points=[new(0,0,50),new(1200,0,50),new(1200,200,50),new(0,200,50)]
        };
        var layout=new Layout {Road=Geometry.Build(track).Road,StartDistance=250};
        var line=new RaceLine(track,layout);
        HotLap Session() => new(track,layout,line,CarClass.Formula,RunPlan.Push) { AutoDrive=false };
        var race=Session();
        var pixels=new byte[race.WaterColumns*race.WaterRows];
        race.CopyWater(pixels);
        Check(pixels.All(b=>b==0) && race.WaterRows==33,"dry texture");
        race.ConfigureTyres(TyreCompound.Wet,1);
        Check(race.WaterAt(0,2)==race.WaterAt(layout.Length,2) &&
            Math.Abs(race.WaterAt(-.1f,2)-race.WaterAt(layout.Length-.1f,2))<.0001f,"water seam");
        race.CopyWater(pixels);
        Check(pixels.Max()-pixels.Min()>15,"different depths across the circuit");
        float At(float side)=>race.WaterAt(270,side);
        float before=At(.84f), other=At(3), between=At(0);
        for(int i=0;i<1200;i++) race.Step(Step,0,0,0);
        Check(At(.84f)==before,"a parked car cannot clear the road");
        for(int pass=0;pass<2;pass++)
        {
            for(int i=0;i<1200 && race.Progress<50;i++) race.Step(Step,0,1,0);
            Check(race.Progress>=50 && At(.84f)<before-.05f && At(3)==other && At(0)==between,
                "repeated passes clear only the tyre paths");
            before=At(.84f);
            race.ResetCar();
            Check(race.ConfigureTyres(TyreCompound.Wet,race.Wetness) && At(.84f)==before,
                "reset and refit preserve tracks");
        }
        race.CopyWater(pixels);
        for(int row=0;row<race.WaterRows;row+=3)
        for(int col=0;col<race.WaterColumns;col+=5)
        {
            float value=race.WaterAt(col*layout.Length/race.WaterColumns,row*.5f-8);
            Check(Math.Abs(pixels[row*race.WaterColumns+col]/255f-value)<.0021f,"texture matches physics");
        }
        for(int i=0;i<120*45;i++) race.Step(Step,0,0,0);
        Check(At(.84f)>before+.04f,"rain refills wheel tracks");
        race.SetRain(0,1);
        race.SetRain(float.NaN);
        Check(race.TrackWetness==1 && race.Rainfall==0 && race.Sunlight==1,"weather changes gradually");
        var shade=Session();
        shade.ConfigureTyres(TyreCompound.Wet,1);
        shade.SetRain(0);
        for(int i=0;i<120*130;i++)
        {
            race.Step(Step,0,0,0);
            shade.Step(Step,0,0,0);
        }
        race.CopyWater(pixels);
        Check(race.TrackWetness==0 && pixels.All(b=>b==0) && shade.TrackWetness is >0 and <1,
            "sun accelerates drying");
        race.SetRain(1);
        for(int i=0;i<120*60;i++) race.Step(Step,0,0,0);
        Check(At(3)==other && At(0)==between && race.Wetness==1,"fresh rain restores drainage pattern");
    }

    static void CheckClearingLaps()
    {
        foreach(var track in Examples.All().Where(t=>t.Name is "Briarfall Park" or "Circuit Zolder"))
        {
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            foreach(var kind in Enum.GetValues<CarClass>())
            {
                var race=new HotLap(track,layout,line,kind,RunPlan.Push);
                Check(race.ConfigureTyres(TyreCompound.Wet,1),"changing conditions setup");
                float lowest=1;
                bool clearing=false;
                for(int tick=0;tick<120*800 && race.Lap<4;tick++)
                {
                    if(!clearing && race.Lap==1) { race.SetRain(0,1); clearing=true; }
                    race.Step(Step,0,0,0);
                    if(!clearing) lowest=Math.Min(lowest,race.LocalWetness);
                    Check(race.LocalWetness is >=0 and <=1 && race.Damage==0 && race.LapValid,
                        "clean lap during weather transition");
                }
                Check(lowest<.96f && race.TrackWetness==0 && race.Wetness==1 && race.Lap==4 &&
                    race.LastCrossingTimed && race.Compound==TyreCompound.Wet,"soaked to dry on one set");
                Console.WriteLine($"{track.Name} {kind} · soaked to dry in session, minimum wet contact {lowest:P1}, final lap {race.LastLap:F2}s");
            }
        }
    }

    static void CheckBraking()
    {
        var straight = new Circuit
        {
            Width = 16, Closed = true,
            Points = [new(0,0,50), new(1200,0,50), new(1200,200,50), new(0,200,50)]
        };
        var layout = new Layout { Road = Geometry.Build(straight).Road, StartDistance = 250 };
        var line = new RaceLine(straight, layout);
        float Stop(CarClass car, TyreCompound compound, float water)
        {
            var race = new HotLap(straight, layout, line, car, RunPlan.Push) { AutoDrive = false };
            Check(race.ConfigureTyres(compound, water), "manual setup");
            // The rear-drive truck on slicks in standing water needs ~23 s to reach 30 m/s.
            for (int i = 0; i < 120 * 25 && race.Speed < 30; i++) race.Step(Step, 0, 1, 0);
            Check(race.Speed >= 30 && race.Surface == Surface.Asphalt, "braking approach");
            var start = race.Position;
            for (int i = 0; i < 120 * 20 && race.Speed > 0; i++) race.Step(Step, 0, 0, 1);
            Check(race.Speed == 0 && race.Surface == Surface.Asphalt, "full stop");
            return (race.Position - start).Length();
        }
        foreach (var car in Enum.GetValues<CarClass>())
        {
            var slick = TyreOptions.Default(car);
            float dry = Stop(car, slick, 0), wet = Stop(car, TyreCompound.Wet, 1), wrong = Stop(car, slick, 1);
            Console.WriteLine($"{car} stop from 108 km/h · dry {dry:F1} m, wet {wet:F1} m, dry tyre in rain {wrong:F1} m");
            Check(dry < wet && wet * 1.3f < wrong, "rain changes stopping distance");
        }
    }

    // dotnet run --project Tests/Racing -c Release -- --weather-matrix
    public static void Matrix()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("track,car,water,compound,grip,warmC,peakC,wear,bestS,off,damage,serviced");
        int failures = 0;
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            var best = new Dictionary<(CarClass, float, TyreCompound), float>();
            foreach (var car in Enum.GetValues<CarClass>())
            foreach (float water in new[] { 0, .2f, .45f, 1 })
            foreach (var compound in TyreOptions.For(car))
            {
                var race = new HotLap(track, layout, line, car, RunPlan.Push);
                Check(race.ConfigureTyres(compound, water), "garage selection failed");
                float peak = 0, warm = 0, wear = 0, grip = 0;
                int off = 0;
                bool serviced = false;
                for (int tick = 0; tick < 120 * 2500; tick++)
                {
                    race.Step(Step, 0, 0, 0);
                    if (race.Lap == 1) warm = race.TyreTemp;
                    if (race.Surface is Surface.Grass or Surface.Gravel) ++off;
                    // The truck can consume a wet set on dry Spa before the
                    // scheduled stop. Measure the real wear-triggered request
                    // on that last timed lap, never an unrelated early stop.
                    bool wornRainSet=race.Lap==3 && race.PitRequested && race.Wear>.80f &&
                        compound==TyreCompound.Wet && water==0 && race.BestLap>0;
                    if (race.Lap == 4 && !race.PitRequested || wornRainSet && wear==0)
                    {
                        wear = race.Wear;
                        grip = race.TyreGripFactor;
                        if(!wornRainSet) race.RequestPit();
                    }
                    if (race.Phase == "SERVICE")
                    {
                        if (race.Lap<4 && race.LastService.Reason!=PitWork.Wear) wear=0;
                        if(wear==0) Console.Error.WriteLine($"Early service at {track.Name} on lap {race.Lap} · fuel {race.Fuel:P1} · wear {race.Wear:P1} · {race.LastService}");
                        serviced = true;
                        break;
                    }
                    peak = Math.Max(peak, race.TyreTemp);
                    if (race.Damage > 0 || !float.IsFinite(race.Speed)) break;
                }
                Console.WriteLine($"{track.Name},{car},{water},{compound},{grip:F3},{warm:F1},{peak:F1},{wear:F3},{race.BestLap:F3},{off},{race.Damage},{serviced}");
                best[(car,water,compound)] = race.BestLap;
                if (!serviced || race.Damage > 0 || race.BestLap <= 0 || off > 0 || wear == 0) ++failures;
            }
            foreach (var car in Enum.GetValues<CarClass>())
            {
                var dry = TyreOptions.Default(car) == TyreCompound.Standard ? TyreCompound.Standard : TyreCompound.Soft;
                var drizzle = car == CarClass.Formula ? TyreCompound.Intermediate : dry;
                var damp = car == CarClass.Formula ? TyreCompound.Intermediate : TyreCompound.Wet;
                float previous = 0;
                foreach (var (water, expected) in new[] { (0f,dry), (.2f,drizzle), (.45f,damp), (1f,TyreCompound.Wet) })
                {
                    var quickest = TyreOptions.For(car).MinBy(c => best[(car,water,c)]);
                    float time = best[(car,water,quickest)];
                    // Slicks can tie to the millisecond on a flat-out oval.
                    Check(best[(car,water,expected)] - time < .001f && time > previous,
                        $"{track.Name} {car} at {water}: {quickest} {time:F3}");
                    previous = time;
                }
            }
        }
        Check(failures == 0, $"{failures} wet/dry runs failed");
    }
}

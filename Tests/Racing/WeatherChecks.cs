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
            Check(!race.QueueTyres(car == CarClass.Truck ? TyreCompound.Soft : TyreCompound.Standard), "wrong class");
            for (int tick = 0; tick < 120 * 700 && race.Lap < 1; ++tick) race.Step(Step, 0, 0, 0);
            Check(race.Lap == 1 && race.Wear > 0 && !race.ConfigureTyres(baseline, 0), "cannot hot-swap");
            Check(race.QueueTyres(baseline) && race.Compound == TyreCompound.Wet && race.NextCompound == baseline, "queued only");
            race.RequestPit();
            for (int tick = 0; tick < 120 * 700 && race.Lap > 0; ++tick) race.Step(Step, 0, 0, 0);
            Check(race.Lap == 0 && race.Compound == baseline && race.Wetness == 1 && race.Wear < .001f, "fit at service");
        }
        CheckBraking();
        Console.WriteLine("Compound selection, wet running and tyre service passed.");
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
            for (int i = 0; i < 120 * 20 && race.Speed < 30; i++) race.Step(Step, 0, 1, 0);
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
                    if (race.Lap == 4 && !race.PitRequested)
                    {
                        wear = race.Wear;
                        grip = race.TyreGripFactor;
                        race.RequestPit();
                    }
                    if (race.Phase == "SERVICE")
                    {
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
                var dry = car == CarClass.Truck ? TyreCompound.Standard : TyreCompound.Soft;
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

using TrackLab;

static class DriverChecks
{
    private const float Step = 1f / 120;

    public static void Run()
    {
        var tracks = Examples.All();
        foreach (var track in tracks)
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            foreach (var car in Enum.GetValues<CarClass>())
            foreach (var plan in new[] { RunPlan.Push, RunPlan.Qualifying })
                CheckLoaded(track, layout, line, car, plan);
        }
        Console.WriteLine("Fully learned Push and Qualifying stints passed on every preset, including pit return.");

        var example = tracks[0];
        var course = Geometry.Build(example);
        var reference = new RaceLine(example, course);
        foreach (var car in Enum.GetValues<CarClass>())
        {
            HotLap Start(RunPlan plan) => new(example, course, reference, car, plan);
            var push = Start(RunPlan.Push);
            float baseline = FlyingLap(Start(RunPlan.LongRun));
            float timed = FlyingLap(push, car);
            float qualifying = FlyingLap(Start(RunPlan.Qualifying));
            if (timed >= .96f * baseline || qualifying >= timed)
                throw new Exception($"{car} run plans lost their pace separation.");

            while (push.Lap < 8) FlyingLap(push);
            var restored = Start(RunPlan.Push);
            restored.LoadLearning(push.ExportLearning());
            if (restored.LearnedPace != push.LearnedPace || restored.LearnedPace <= 0)
                throw new Exception($"{car} pace memory did not persist.");
            // Compare at equal fuel, tyre age and lap number to isolate the stored learning.
            float learned = FlyingLap(restored);
            if (learned >= timed) throw new Exception($"{car} stored learning did not improve pace ({timed:F2}s to {learned:F2}s).");
            Console.WriteLine($"{car} cold profile {timed:F2}s, returning profile {learned:F2}s, same run plan.");
        }

        var bare = example.Copy();
        bare.AutoKerbs = false;
        var asphalt = Geometry.Build(bare);
        FlyingLap(new HotLap(bare, asphalt, new RaceLine(bare, asphalt), CarClass.Formula, RunPlan.Push),
            CarClass.Formula, expectKerbs: false);
    }

    private static void CheckLoaded(Circuit track, Layout layout, RaceLine line, CarClass car, RunPlan plan)
    {
        var test = new HotLap(track, layout, line, car, plan);
        // Existing player records can already have the maximum adjustment everywhere.
        var values = test.ExportLearning();
        for (int i = 0; i < values.Length; i += 2) { values[i] = .09f; values[i+1] = 1; }
        test.LoadLearning(values);
        for (int tick = 0; tick < 120 * (300 + layout.Length * .24f); ++tick)
        {
            test.Step(Step, 0, 0, 0);
            if (test.Lap == 5 && !test.PitRequested) test.RequestPit();
            if (test.Phase == "SERVICE" && test.Lap == 5 && test.LastLap > 0) return;
            CheckTyres(test);
        }
        throw new Exception($"{track.Name} {car} {plan} failed to complete a learned stint and return to service.");
    }

    private static TyreContact CheckTyres(HotLap race)
    {
        var tyres = race.Tyres;
        if (!race.LapValid || tyres.Kerb > .5f || tyres.Grass > 0 || tyres.Gravel > 0)
            throw new Exception($"Track limits at {race.Progress:F1} m on lap {race.Lap}, {race.Phase}, {tyres}.");
        return tyres;
    }

    private static float FlyingLap(HotLap race, CarClass? report = null, bool expectKerbs = true)
    {
        int start = Math.Max(2, race.Lap), count = 0, full = 0, kerb = 0;
        float top = 0;
        for (int tick = 0; tick < 120 * 700 && race.Lap <= start; ++tick)
        {
            bool timed = race.Lap == start;
            race.Step(Step, 0, 0, 0);
            var tyres = CheckTyres(race);
            if (!timed) continue;
            if (tyres.Kerb > 0) ++kerb;
            if (race.Throttle > .9f) ++full;
            top = Math.Max(top, race.Speed);
            ++count;
        }
        if (race.Lap != start + 1 || !race.LastCrossingTimed) throw new Exception("No valid flying lap.");
        if (report != null)
        {
            if ((kerb > 0) != expectKerbs) throw new Exception($"{report} unexpected apex contact.");
            if (full < .1f * count) throw new Exception($"{report} underusing throttle.");
            Console.WriteLine($"{report} Push {race.LastLap:F2}s, peak {top*3.6f:F1} km/h, >90% throttle {100f*full/count:F1}%, kerb {kerb*Step:F2}s, tyres {race.TyreTemp:F1}°C.");
        }
        return race.LastLap;
    }
}

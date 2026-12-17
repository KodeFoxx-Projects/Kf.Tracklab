using TrackLab;
using V = System.Numerics.Vector2;

static class DriverChecks
{
    private const float Step = 1f / 120;

    public static void Run()
    {
        var tracks = Examples.All();
        int linked=0;
        foreach (var track in tracks)
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            if(CheckLinked(track,layout,line)) linked++;
            foreach (var car in Enum.GetValues<CarClass>())
            foreach (var plan in new[] { RunPlan.Push, RunPlan.Qualifying })
                CheckLoaded(track, layout, line, car, plan);
        }
        if(linked<3) throw new Exception("No shorter linked approaches on varied circuits.");
        Console.WriteLine($"Linked approach geometry, road margins and braking checked across all classes, {linked} shorter routes.");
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

    static bool CheckLinked(Circuit track,Layout layout,RaceLine guide)
    {
        var source=guide.Positions.ToArray();
        float Distance(V[] path)
        {
            float length=0;
            for(int i=1;i<path.Length;i++) length+=V.Distance(path[i-1],path[i]);
            return length;
        }
        void CheckMargins(V[] path,float buffer)
        {
            if(path[0]!=path[^1]) throw new Exception("Linked line discontinuity at road seam.");
            for(int i=0;i<path.Length;i++)
                if(!(V.Distance(layout.Road[i].Position,path[i])<=track.Width*.5f-buffer+.002f))
                    throw new Exception($"Unsafe linked approach on {track.Name} at sample {i}.");
        }
        var planned=LinkedLine.Plan(layout,source,track.Width*.5f);
        CheckMargins(planned,1.2f);
        foreach(var car in Enum.GetValues<CarClass>())
        {
            var driver=new HotLap(track,layout,guide,car,RunPlan.LongRun);
            if(!planned.SequenceEqual(driver.DrivingLine)) throw new Exception("Preparation line differs from displayed line.");
            var attack=driver.PlannedTrajectory();
            CheckMargins(attack.Line,.32f);
            var expected=HotLap.BrakingFor(Vehicle.For(car)).AttackSpeeds(layout,attack.Line);
            if(!attack.Speeds.SequenceEqual(expected)) throw new Exception("Linked approach reused a stale braking envelope.");
        }
        if(!source.SequenceEqual(guide.Positions)) throw new Exception("Planning mutated the shared editor route.");
        if(track.Name=="Highbank Oval" && !planned.SequenceEqual(source))
            throw new Exception("Isolated sweepers acquired an unrelated chicane correction.");
        return Distance(planned)<Distance(source)-1;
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

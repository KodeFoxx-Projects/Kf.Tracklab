using TrackLab;
using V = System.Numerics.Vector2;

static class SectorChecks
{
    public static void Run()
    {
        FinishLineLimits();
        const float dt = 1f / 120;
        var track = Examples.All()[0];
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        var race = new HotLap(track, layout, line, CarClass.GT, RunPlan.Push);

        static void Check(bool success, string scenario)
        {
            if (!success) throw new Exception("Sector timing: " + scenario);
        }
        void Until(Func<bool> done)
        {
            for (int i = 0; i < 120 * 300 && !done(); i++) race.Step(dt, 0, 0, 0);
            Check(done(), $"timeout in {race.Phase}, lap {race.Lap}, sector {race.Sector}");
        }
        void Gate(int count, SplitStatus expected)
        {
            Until(() => race.SplitCount == count);
            int i = (count - 1) % 3;
            Check((race.Sector + 1) % 3 == i && race.LatestSectors[i] > 0, "time published at gate " + count);
            Check(race.LatestStatus[i] == expected, "split state at gate " + count);
            Check(race.SectorTime >= 0 && race.SectorTime <= dt + .0001f, "fraction carried to next sector");
        }

        Check(race.SectorStatus == SplitStatus.Empty && race.SectorTime == 0, "stationary box");
        Until(() => race.Phase == "OUT LAP");
        Check(race.SectorStatus == SplitStatus.Empty && race.SectorTime == 0, "pit lane excluded");
        Until(() => race.SectorTime > 1);
        Check(race.SectorStatus == SplitStatus.Partial && race.SplitCount == 0, "partial clock before first split");
        Gate(1, SplitStatus.Partial);
        Gate(2, SplitStatus.Practice);
        Gate(3, SplitStatus.Practice);
        Check(race.Lap == 1 && race.LatestStatus[0] == SplitStatus.Partial, "out lap is provisional");
        float partial = race.LatestSectors[0];
        Gate(4, SplitStatus.Practice);
        Check(race.LatestSectors[0] != partial, "warm-up split replaces partial immediately");
        Gate(5, SplitStatus.Practice);
        Gate(6, SplitStatus.Practice);
        Check(race.SectorStatus == SplitStatus.Provisional && race.Lap == 2, "flying lap starts");
        Gate(7, SplitStatus.Provisional);
        Gate(8, SplitStatus.Provisional);
        Check(race.LastSectors.All(t => t == 0) && race.BestSectors.All(t => t == 0),
            "practice and unfinished laps cannot set session records");
        Gate(9, SplitStatus.Valid);
        Check(race.LastCrossingTimed && race.LatestStatus.All(s => s == SplitStatus.Valid) &&
            race.LastSectors.SequenceEqual(race.LatestSectors) && race.BestSectors.SequenceEqual(race.LatestSectors) &&
            Math.Abs(race.LastLap - race.LatestSectors.Sum()) < .001f, "clean finish promotes all three splits");
        var records = race.BestSectors.ToArray();

        Gate(10, SplitStatus.Provisional);
        race.RequestPit();
        Check(race.SectorStatus == SplitStatus.Invalid && race.LatestStatus[0] == SplitStatus.Invalid &&
            race.LatestStatus[1] == SplitStatus.Valid, "pit request invalidates only this lap");
        Until(() => race.Phase == "SERVICE");
        Check(race.SectorTime == 0 && race.SectorStatus == SplitStatus.Empty &&
            race.LatestSectors.All(t => t == 0) && records.SequenceEqual(race.BestSectors), "service clears stint only");
        int count = race.SplitCount;
        Until(() => race.SectorTime > 1);
        Check(race.SplitCount == count && race.SectorStatus == SplitStatus.Partial, "restart is no gate");
        race.AutoDrive = false;
        for (int i = 0; i < 120 * 6 && race.LapValid; ++i) race.Step(dt, 1, .6f, 0);
        Check(!race.LapValid && race.SectorStatus == SplitStatus.Invalid, "off-track live split");
        race.AutoDrive = true;
        Until(() => race.SplitCount > count);
        Check(race.LatestStatus[0] == SplitStatus.Invalid && race.LatestSectors[0] > 0, "invalid split still shown");
        race.ResetCar();
        Check(race.SectorTime == 0 && race.LatestStatus.All(s => s == SplitStatus.Empty) &&
            records.SequenceEqual(race.BestSectors) && records.SequenceEqual(race.LastSectors), "reset retains records");

        // Put the first gate on the straight alongside the pit exit.
        line.Sectors[0] = 1;
        Until(() => race.SectorTime > 1);
        Check(race.Sector == 2 && race.SectorStatus == SplitStatus.Partial && race.LatestSectors[0] == 0,
            "gate passed in the pit lane is skipped");
        Until(() => race.Lap == 1);
        Check(race.LatestStatus[0] == SplitStatus.Empty && race.LatestStatus[1] == SplitStatus.Partial,
            "skipped gate never fabricates a split");
        Console.WriteLine("Live splits, provisional records, invalid laps, pit service and reset passed.");
    }

    static void FinishLineLimits()
    {
        const float dt = 1f / 120, speed = 40;
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            var stripe = SurfaceMap.AtDistance(layout.Road, layout.StartDistance);
            var tangent = layout.PitReference.Tangent;
            var outside = -layout.PitSide * SurfaceMap.Right(tangent);
            foreach (var type in Enum.GetValues<CarClass>())
            foreach (bool leaving in new[] { false, true })
            foreach (bool legal in new[] { false, true })
            {
                var race = new HotLap(track, layout, line, type, RunPlan.Push)
                    { AutoDrive = false, GamepadDriving = true };
                var car = Vehicle.For(type);
                var forward = V.Normalize(tangent + (leaving ? .15f : -.15f) * outside);
                // Cross the stripe on the second step with the last tyre
                // 3 cm inside or outside the paint, opposite the pit lane.
                float reach = car.HalfWidth * V.Dot(forward, tangent)
                    + car.Wheelbase * .5f * Math.Abs(V.Dot(forward, outside));
                float edge = track.Width * .5f - SurfaceMap.WhiteLineOuter;
                var crossing = stripe + .1f * tangent + (edge + reach + (legal ? -.03f : .03f)) * outside;
                race.SetPitApproach(crossing - 2 * speed * dt * forward, forward, speed, flying: true);
                race.Step(dt, 0, 0, 0);
                string label = $"{track.Name} {type} leaving={leaving} legal={legal}";
                if (race.Lap != 0 || race.LapValid != leaving) throw new Exception($"Approach: {label}");
                race.Step(dt, 0, 0, 0);
                if (race.Lap != 1 || race.WithinTrackLimits != legal || race.LapValid != legal ||
                    race.LastCrossingTimed != (leaving && legal))
                    throw new Exception($"Finish limits: {label}");
                if (leaving || legal) continue;
                race.Step(dt, 0, 0, 0);
                if (!race.WithinTrackLimits || race.LapValid)
                    throw new Exception($"Rejoined after stripe and lost penalty: {label}");
            }
        }
        Console.WriteLine("White-line contact at the finish passed for all presets and classes.");
    }
}

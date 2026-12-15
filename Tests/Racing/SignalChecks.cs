using TrackLab;

static class SignalChecks
{
    const float Step = 1f / 120;

    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Race signals: " + scenario);
    }

    static void Until(HotLap race, Func<bool> reached, int seconds, float steer = 0, float throttle = 0, float brake = 0)
    {
        for (int tick = 0; tick < seconds * 120 && !reached(); ++tick)
            race.Step(Step, steer, throttle, brake);
        Check(reached(), $"timeout after {seconds}s, lap {race.Lap}, {race.Phase}, {race.Flag}, " +
            $"{race.Surface}, {race.Progress:F0} m, {race.Speed:F1} m/s");
    }

    public static void Run()
    {
        var track = Examples.All()[0];
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        HotLap Start() => new(track, layout, line, CarClass.Formula, RunPlan.Push);

        var race = Start();
        race.FinishLap();
        Check(!race.FinishRequested && !race.GreenLight && race.Flag == TrackFlag.None, "stationary box");
        for (int n = 1; n <= 5; n++)
        {
            Until(race, () => race.RedLights == n, 1);
            Check(!race.GreenLight && race.Speed == 0, "red countdown holds the car");
        }
        Until(race, () => race.GreenLight, 1);
        Check(race.RedLights == 0 && race.Phase == "OUT LAP" && race.Flag == TrackFlag.Green, "pit release");
        Until(race, () => race.SectorTime > 3, 40);
        Check(!race.GreenLight && race.Flag == TrackFlag.None, "clear after merge");
        race.BoardHit();
        Check(race.Flag == TrackFlag.Striped && race.ImpactCount == 0 && race.Damage == 0, "loose board");
        Until(race, () => race.Flag == TrackFlag.Green, 3);
        Until(race, () => race.Flag == TrackFlag.None, 2);

        // A finish request must preserve the timed lap and its already completed sectors.
        Until(race, () => race.Lap == 2 && race.Sector == 2, 300);
        race.FinishLap();
        Check(race.FinishRequested && !race.PitRequested && race.LatestStatus[0] == SplitStatus.Provisional,
            "finish queued without invalidation");
        Until(race, () => race.Sector == 3, 90);
        Check(race.FinishRequested && !race.PitRequested, "sector gate does not end the lap");
        Until(race, () => race.Lap == 3, 90);
        Check(race.Flag == TrackFlag.Chequered && race.LastCrossingTimed && race.BestLap > 0 &&
            race.LatestStatus.All(s => s == SplitStatus.Valid) && !race.FinishRequested &&
            race.PitRequested && race.Phase == "IN LAP", "finish at stripe then return to pits");
        Until(race, () => race.Phase == "SERVICE", 180);
        Check(race.Flag == TrackFlag.None && race.BestLap > 0 && !race.GreenLight, "service keeps record");

        // A crawling car, a stopped car, and one persistently reversing on the course.
        var slow = Start();
        Until(slow, () => slow.SectorTime > 0, 40);
        slow.AutoDrive = false;
        Until(slow, () => slow.Flag == TrackFlag.White, 8, brake: .45f);
        Until(slow, () => slow.Flag == TrackFlag.DoubleYellow, 3, brake: .45f);
        Check(slow.Speed == 0 && slow.Damage == 0, "stopped on track");
        Until(slow, () => slow.Flag == TrackFlag.Yellow, 5, brake: 1);
        Check(slow.Gear == -1, "wrong direction caution");
        Until(slow, () => slow.Flag == TrackFlag.Black, 7, brake: 1);
        Check(slow.PitRequested, "persistent wrong direction requires return");

        var limits = Start();
        Until(limits, () => limits.SectorTime > 0, 40);
        limits.AutoDrive = false;
        Until(limits, () => limits.Flag == TrackFlag.Yellow, 5, steer: -.55f, throttle: .1f);
        limits.AutoDrive = true;
        Until(limits, () => limits.Flag == TrackFlag.Green, 8);
        Until(limits, () => limits.Flag == TrackFlag.Warning, 2);
        Check(!limits.LapValid && limits.ImpactCount == 0, "track limits warning after clean recovery");
        Until(limits, () => limits.Flag == TrackFlag.None, 3);

        // The same pit wall at two approach angles distinguishes a rub from damage.
        HotLap PitWall(float steering)
        {
            var car = Start();
            car.AutoDrive = false;
            Until(car, () => car.ImpactCount > 0, 5, -layout.PitSide * steering, 1);
            Check(car.ImpactCount == 1 && car.ImpactSide * layout.PitSide < 0 && !car.LapValid &&
                !car.GreenLight, "wall caution replaces green pit light");
            car.AutoDrive = true;
            return car;
        }
        var scrape = PitWall(.1f);
        Check(scrape.Flag == TrackFlag.Yellow && scrape.ImpactSpeed is >= 1.6f and < 9 &&
            scrape.Damage == 0 && !scrape.PitRequested, "glancing scrape");
        Until(scrape, () => scrape.Flag == TrackFlag.Green, 3);
        var repair = PitWall(.5f);
        Check(repair.Flag == TrackFlag.DoubleYellow && repair.ImpactSpeed is >= 9 and < 22 &&
            repair.Damage == 1 && repair.PitRequested, "damage requires repair");
        repair.BoardHit();
        Check(repair.Flag == TrackFlag.DoubleYellow, "board does not mask serious incident");
        Until(repair, () => repair.Flag == TrackFlag.Mechanical, 5);
        Until(repair, () => repair.Phase == "SERVICE", 180);
        Check(repair.Damage == 0 && repair.ImpactSpeed == 0 && repair.Flag == TrackFlag.None, "pit repair");
        Until(repair, () => repair.Phase == "OUT LAP", 5);
        Check(!repair.PitRequested && repair.Damage == 0 && repair.GreenLight, "rejoin after repair");

        // Drive straight through the first braking zone and hit the outside barrier.
        var crash = Start();
        Until(crash, () => crash.Lap == 2, 300);
        for (int i = 0; i < 240; ++i) crash.Step(Step, 0, 0, 0);
        crash.FinishLap();
        crash.AutoDrive = false;
        Until(crash, () => crash.Flag == TrackFlag.Yellow, 4, throttle: 1);
        Check(crash.Surface is Surface.Grass or Surface.Gravel && !crash.LapValid, "runoff yellow");
        Until(crash, () => crash.ImpactCount > 0, 3, throttle: 1);
        Check(crash.Flag == TrackFlag.DoubleYellow && crash.ImpactSpeed > 39 && crash.Damage == 2 &&
            crash.PitRequested && !crash.FinishRequested, "major impact overrides queued finish");
        crash.AutoDrive = true;
        for (int i = 0; i < 240; ++i) crash.Step(Step, 0, 0, 0);
        Check(crash.Flag == TrackFlag.DoubleYellow, "local double yellow before red");
        Until(crash, () => crash.Flag == TrackFlag.Red, 2);
        Console.WriteLine($"Race signals passed, severe impact {crash.ImpactSpeed:F1} m/s, damage {crash.Damage}.");
        crash.ResetCar();
        Check(crash.Damage == 0 && crash.ImpactSpeed == 0 && crash.ImpactSide == 0 && !crash.PitRequested &&
            crash.Flag == TrackFlag.None && crash.RedLights == 1, "reset after red");
    }
}

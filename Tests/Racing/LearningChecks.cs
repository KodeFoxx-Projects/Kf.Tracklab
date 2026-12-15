using TrackLab;

static class LearningChecks
{
    const float Step = 1f / 120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception($"Learning and orders: {scenario}");
    }

    static void Tick(HotLap race)
    {
        race.Step(Step, 0, 0, 0);
        var tyres = race.Tyres;
        if (!race.LapValid || race.Damage > 0 || tyres.Grass > 0 || tyres.Gravel > 0 || tyres.Kerb > .5f)
            throw new Exception($"{race.Order} lap {race.Lap} track limits at {race.Progress:F1} m: {tyres}");
    }

    public static void Run()
    {
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            foreach (var car in Enum.GetValues<CarClass>())
            {
                var test = new HotLap(track, layout, line, car, RunPlan.LongRun);
                Check(test.SetPaceOrder(PaceOrder.Push), "order in the box");
                for (int tick = 0; tick < 120 * 1000 && test.Lap < 3; ++tick)
                {
                    int previous = test.Lap;
                    Tick(test);
                    if (test.Lap == previous) continue;
                    if (test.Lap == 1)
                    {
                        Check(!test.FlyingLap && test.Learned > .45f && test.LearnedPace > 0, "observed out lap");
                        Check(test.SetPaceOrder(PaceOrder.Qualifying) && test.QualifyingQueued, "qualifying from warm-up");
                    }
                    if (test.Lap == 2)
                        Check(!test.LastCrossingFlying && !test.LastCrossingTimed && test.FlyingLap && test.Learned > .80f,
                            "warm-up stays practice");
                }
                Check(test.Lap == 3 && test.LastCrossingTimed && test.Learned > .95f, "flying lap confidence");

                // A returning driver can go straight from out lap to qualifying.
                var restored = new HotLap(track, layout, line, car, RunPlan.Push);
                restored.LoadLearning(test.ExportLearning());
                Check(restored.SetPaceOrder(PaceOrder.Qualifying) && restored.QualifyingQueued, "queue from out lap");
                for (int tick = 0; tick < 120 * 800 && restored.Lap < 2; ++tick)
                {
                    Tick(restored);
                    if (restored.Lap == 1)
                        Check(restored.FlyingLap && !restored.QualifyingQueued && restored.BestLap == 0 &&
                            restored.SectorStatus == SplitStatus.Provisional, "no invented lap or split");
                }
                Check(restored.Lap == 2 && restored.LastCrossingFlying && restored.LastCrossingTimed && restored.BestLap > 0 &&
                    restored.LatestStatus.All(s => s == SplitStatus.Valid), "early qualifying complete");

                // Legacy profiles may already be at the maximum in every cell.
                // Exercise line changes on a long run, including during braking.
                var legacy = new HotLap(track, layout, line, car, RunPlan.LongRun);
                var values = legacy.ExportLearning();
                for (int i = 0; i < values.Length; i += 2) { values[i] = .09f; values[i+1] = 1; }
                legacy.LoadLearning(values);
                Check(legacy.SetPaceOrder(PaceOrder.Qualifying), "legacy qualifying");
                for (int tick = 0; tick < 120 * 1050 && legacy.Lap < 3; ++tick)
                {
                    if (legacy.Lap == 2 && tick % 600 == 0)
                        Check(legacy.SetPaceOrder((PaceOrder)(tick / 600 % 4)), "mid-lap order");
                    Tick(legacy);
                }
                Check(legacy.Lap == 3 && legacy.LastCrossingTimed, "legacy lap with changing orders");
            }
            if (track.Name == "Circuit Zolder") CheckZolder(track, layout, line);
        }
        Console.WriteLine("Cold and restored pace orders passed across all presets and classes.");
    }

    static void CheckZolder(Circuit track, Layout layout, RaceLine line)
    {
        HotLap Start() => new(track, layout, line, CarClass.GT, RunPlan.Push);
        var race = Start();
        Check(race.TyreReadiness == "Preparing tyres", "cold pit exit");
        Check(race.SetPaceOrder(PaceOrder.Qualifying) && race.SetPaceOrder(PaceOrder.Plan) &&
            !race.QualifyingQueued && !race.SetPaceOrder((PaceOrder)99), "cancel order before crossing");
        float minG = 0, maxG = 0, cold = 0, hot = 0;
        int warming = 0;
        for (int tick = 1; tick <= 120 * 500 && race.Lap < 3; ++tick)
        {
            int previous = race.Lap;
            int previousSector = race.Sector;
            Tick(race);
            if (race.WarmingTyres)
            {
                Check(race.Lap == 0 && race.Surface == Surface.Asphalt, "warm only on the out lap on asphalt");
                Check(race.Brake <= .05f && race.Progress < layout.Length - race.Speed * .4f,
                    "settle before braking and before the timing line");
                if (warming++ == 0) cold = race.TyreTemp;
                hot = race.TyreTemp;
                minG = Math.Min(minG, race.LateralG);
                maxG = Math.Max(maxG, race.LateralG);
            }
            if (race.Lap == 0 && race.Sector == 2)
                Check(race.Learned > .08f && race.LearnedPace > 0, "learning before the first crossing");
            if (race.Lap == 0 && race.Sector == 2 && previousSector == 1)
            {
                var partial = race.ExportLearning();
                var replay = Start();
                replay.LoadLearning(partial);
                replay.ResetCar();
                Check(replay.Learned == race.Learned && replay.LearnedPace == race.LearnedPace &&
                    replay.ExportLearning().SequenceEqual(partial), "save and restore a partial lap");
            }
            if (race.Lap != previous)
                Console.WriteLine($"Zolder GT Push after {tick*Step:F2}s, lap {previous}, " +
                    $"confidence {race.Learned:P1}, pace {race.LearnedPace:P2}, timed {race.LastLap:F2}s.");
        }
        Check(warming > 120 && minG < -.05f && maxG > .05f && hot > cold && !race.WarmingTyres, "working both sides of cold tyres");
        Check(Math.Abs(race.WeaveSeconds - warming * Step) < .02f && race.PeakWeaveMetres is > 1 and < 2,
            "record actual lateral displacement and preparation duration");
        Check(race.Lap == 3 && race.LastLap > 0 && race.LastLap < 100, "first timed GT Push lap");
        Console.WriteLine($"Zolder out lap warming {warming*Step:F2}s, {cold:F1} to {hot:F1} C, lateral G {minG:F2} to {maxG:F2}.");

        var knowledge = race.ExportLearning();
        var times = new float[4];
        int mistakes = 0;
        foreach (var order in Enum.GetValues<PaceOrder>())
        {
            var driver = Start();
            driver.LoadLearning(knowledge);
            for (int tick = 0; tick < 120 * 500 && driver.Lap < 3; ++tick)
            {
                Tick(driver);
                if (driver.Lap == 2 && driver.Order != order)
                    Check(driver.SetPaceOrder(order), "change pace mid-stint");
            }
            Check(driver.LastCrossingTimed, "pace comparison completed");
            if (order is PaceOrder.Push or PaceOrder.Qualifying) mistakes += driver.DriverMistakes;
            else Check(driver.DriverMistakes == 0, "familiar driver at normal pace");
            times[(int)order] = driver.LastLap;
        }
        Check(mistakes > 0 && times[1] > times[0] && times[0] > times[2] && times[2] > times[3],
            $"distinct commanded pace: {string.Join(", ", times)} and {mistakes} pressure corrections");
        Console.WriteLine($"Zolder GT Plan {times[0]:F2}s, conserve {times[1]:F2}s, push {times[2]:F2}s, qualifying {times[3]:F2}s, {mistakes} corrections.");

        race.AutoDrive = false;
        Check(!race.SetPaceOrder(PaceOrder.Push), "manual inputs take priority");
        race.AutoDrive = true;
        Check(race.SetPaceOrder(PaceOrder.Conserve), "change order");
        race.RequestPit();
        Check(!race.SetPaceOrder(PaceOrder.Push), "no order overrides pit entry");
        for (int tick = 0; tick < 120 * 220 && race.Phase != "SERVICE"; ++tick) Tick(race);
        Check(race.Phase == "SERVICE" && race.Order == PaceOrder.Plan && !race.FlyingLap &&
            !race.SetPaceOrder(PaceOrder.Push) && race.ExportLearning().SequenceEqual(knowledge), "service clears orders only");
        Check(race.WeaveSeconds == 0 && race.PeakWeaveMetres == 0, "clear old preparation on service");

        var flagged = Start();
        for (int tick = 0; tick < 120 * 150 && !flagged.WarmingTyres; ++tick) Tick(flagged);
        Check(flagged.WarmingTyres, "weave on a clear straight");
        flagged.BoardHit();
        float duration = flagged.WeaveSeconds;
        for (int tick = 0; tick < 120; ++tick) Tick(flagged);
        Check(!flagged.WarmingTyres && flagged.WeaveSeconds == duration, "no weaving under caution");
    }
}

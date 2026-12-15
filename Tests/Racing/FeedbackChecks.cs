using TrackLab;

static class FeedbackChecks
{
    const float Step = 1f / 120;

    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception($"Engineer feedback: {scenario}");
    }

    public static void Run()
    {
        var track = Examples.All().Single(c => c.Name == "Circuit Zolder");
        var layout = Geometry.Build(track);
        var race = new HotLap(track, layout, new RaceLine(track, layout), CarClass.GT, RunPlan.Push);
        int corrections = 0, recovery = 0, hot = 0, cooling = 0, limited = 0;
        float peak = 0, first = 0;
        for (int tick = 0; tick < 120 * 1000 && race.Lap < 8; ++tick)
        {
            bool correcting = race.CorrectingLine, managing = race.ManagingHeat;
            int lap = race.Lap;
            race.Step(Step, 0, 0, 0);
            Check(race.LapValid && race.Order == PaceOrder.Plan, "preserve lap and order");
            if (!correcting && race.CorrectingLine)
            {
                Check(Math.Abs(race.DriverError) >= .43f || race.Slip > .60f, "actual missed apex or slide");
                ++corrections;
            }
            if (race.CorrectingLine)
            {
                if (++recovery > 55) Check(race.Throttle <= .83f, "ease power during correction");
            }
            else if (correcting)
            {
                Check(recovery * Step >= 1.75f, "hold correction through recovery");
                recovery = 0;
            }
            if (lap >= 2) Check(!race.CorrectingLine, "no intervention on a clean flying lap");
            if (lap == 2 && race.Lap == 3) first = race.LastLap;

            if (!managing) Check(race.ManagingHeat == (race.TyreTemp >= 125), "heat onset");
            if (managing && !race.ManagingHeat) Check(race.TyreTemp < 120, "release temperature");
            peak = Math.Max(peak, race.TyreTemp);
            if (race.TyreTemp > 125) ++hot;
            if (!race.ManagingHeat) { cooling = 0; continue; }
            // On a clear straight the driver normally uses full throttle for
            // this speed deficit. Only inspect it once the response has ramped in.
            if (++cooling > 240 && race.TyreTemp > 120 && race.TargetSpeed - race.Speed > 4 &&
                Math.Abs(race.LateralG) < .20f && race.Surface == Surface.Asphalt)
            {
                Check(race.Throttle is > .50f and < .99f, $"gentle lift on hot tyres ({race.Throttle:F2})");
                ++limited;
            }
        }
        Check(race.Lap == 8 && first is > 0 and < 100 && race.Learned > .99f && race.LearnedPace > .07f,
            "clean pace and continued learning");
        Check(corrections > 0 && limited > 0 && hot > 0 && hot < 120 * 120 && peak < 129, "managed heat exposure");
        Console.WriteLine($"Zolder GT Push, six timed laps, {corrections} novice corrections, " +
            $"{hot * Step:F2}s above 125°C, peak {peak:F1}°C, best lap {race.BestLap:F2}s.");
        Check(race.SetPaceOrder(PaceOrder.Conserve), "allow a cooling lap");
        for (int tick = 0; tick < 120 * 200 && race.TyreTemp >= 110; ++tick) race.Step(Step, 0, 0, 0);
        Check(!race.ManagingHeat && race.TyreTemp < 110 && race.Order == PaceOrder.Conserve,
            "resume selected pace after cooling");
        race.ResetCar();
        Check(!race.ManagingHeat && !race.CorrectingLine, "reset");
    }
}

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
        CorrectionEvidence();
        var track = Examples.All().Single(c => c.Name == "Circuit Zolder");
        var layout = Geometry.Build(track);
        var race = new HotLap(track, layout, new RaceLine(track, layout), CarClass.GT, RunPlan.Push);
        int corrections = 0, recovery = 0, hot = 0;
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
        }
        Check(race.Lap == 8 && first is > 0 and < 100 && race.Learned > .99f && race.LearnedPace > .07f,
            "clean pace and continued learning");
        Check(corrections > 0 && hot == 0 && peak < 120, "no heat warnings on clean GT laps");
        Console.WriteLine($"Zolder GT Push, six timed laps, {corrections} novice corrections, " +
            $"{hot * Step:F2}s above 125°C, peak {peak:F1}°C, best lap {race.BestLap:F2}s.");
        race = TyreChecks.SlidingCar();
        race.AutoDrive = true;
        Check(race.SetPaceOrder(PaceOrder.Conserve), "allow a cooling lap");
        for (int tick = 0; tick < 120 * 200 && race.TyreTemp >= 110; ++tick) race.Step(Step, 0, 0, 0);
        Check(!race.ManagingHeat && race.TyreTemp < 110 && race.Order == PaceOrder.Conserve,
            "resume selected pace after cooling");
        race.ResetCar();
        Check(!race.ManagingHeat && !race.CorrectingLine, "reset");
    }

    static void CorrectionEvidence()
    {
        var oval=Examples.All().Single(c=>c.Name=="Highbank Oval");
        var road=Geometry.Build(oval);
        var merge=new HotLap(oval,road,new RaceLine(oval,road),CarClass.Formula,RunPlan.Push);
        for(int i=0;i<120*60 && !merge.CorrectingLine;i++) merge.Step(Step,0,0,0);
        Check(merge.Correction==LineAdvice.ColdTyres && merge.Lap==0 && merge.Throttle>0 &&
            merge.Brake==0 && merge.Speed<merge.TargetSpeed && merge.LongitudinalG>0,
            "Highbank pit merge must not prescribe earlier braking");
        for(int i=0;i<120*5 && merge.CorrectingLine;i++) merge.Step(Step,0,0,0);
        Check(merge.Correction==LineAdvice.None,"retire the diagnosis as the car settles");

        var track=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        var turn=layout.Road[Array.IndexOf(line.Speeds,line.Speeds.Min())];
        foreach(var (speed,throttle,brake,expected) in new[] {
            (44f,0f,1f,LineAdvice.BrakeEntry), (24f,1f,0f,LineAdvice.Throttle),
            (35f,0f,0f,LineAdvice.Steering), (42f,0f,.1f,LineAdvice.None)
        })
        {
            var car=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
            for(int i=0;i<120*360 && car.Lap<2;i++) car.Step(Step,0,0,0);
            Check(car.Lap==2 && car.WindowTemp>=78,"warm Formula approach");
            car.AutoDrive=false;
            car.SetPitApproach(turn.Position,turn.Tangent,speed,flying:true);
            for(int i=0;i<90 && !car.CorrectingLine;i++) car.Step(Step,1,throttle,brake);
            Check(car.CorrectingLine && car.WithinTrackLimits && car.Correction==expected,
                $"Zolder {speed} m/s · expected {expected}, got {car.Correction}");
        }
        Console.WriteLine("Highbank cold merge and Zolder brake, power, steering and ambiguous slide passed.");
    }
}

using TrackLab;

static class PadSteeringChecks
{
    internal static void Run()
    {
        const float dt = 1f / 120;
        var track = new Circuit
        {
            Closed = true, Width = 16,
            Points = [new(0, 0, 40), new(700, 0, 40), new(700, 300, 40), new(0, 300, 40)]
        };
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        var centre = layout.Road.Select(sample => sample.Position).ToArray();
        foreach (var type in Enum.GetValues<CarClass>())
        foreach (bool wet in new[] { false, true })
        {
            var car = Vehicle.For(type);
            float speed = .8f * car.TopSpeed;
            var race = new HotLap(track, layout, line, type, RunPlan.Push){ Assist=DriveAssist.Assisted };
            string label = $"{type} {(wet ? "wet" : "dry")}";
            void Check(bool success, string reason)
            {
                if (!success) throw new Exception($"{label} pad steering: {reason}");
            }
            if (wet) Check(race.ConfigureTyres(TyreCompound.Wet, 1), "wet setup");
            void Begin()
            {
                race.RollingStart(new(centre, line.Speeds), 180, speed);
                race.AutoDrive = false;
                race.GamepadDriving = true;
            }
            float Drive(float stick)
            {
                float target = car.PadSteering(stick, race.Speed, race.TyreGripFactor);
                race.Step(dt, target, 0, 0);
                Check(race.Surface == Surface.Asphalt && race.WithinTrackLimits && race.Damage == 0,
                    "exercise left the asphalt");
                return target;
            }

            // A larger deflection must never turn less in the first tick,
            // including the transition from fine adjustments to full lock.
            float last = 0;
            for (int i = 1; i <= 100; i++)
            {
                Begin();
                Drive(i * .01f);
                Check(race.Steering > last, $"first step at {i}%");
                last = race.Steering;
            }

            // A held steering demand with small corrections. Discard half
            // a second of settling, then measure five complete cycles at 5 Hz.
            Begin();
            float requested = 0, actual = 0, low = 1, high = 0;
            for (int i = 0; i < 180; i++)
            {
                float target = Drive(.09f + .035f * MathF.Sin(i * MathF.Tau / 24));
                if (i < 60) continue;
                requested += target;
                actual += race.Steering;
                low = Math.Min(low, race.Steering);
                high = Math.Max(high, race.Steering);
            }
            float bias = actual / requested - 1;
            Check(Math.Abs(bias) < .01f && high - low < .035f, "held turn biased or oscillating");

            Begin();
            int turn = 0, reverse = 0, release = 0;
            for (int i = 1; i <= 48; i++)
            {
                float target = Drive(.18f);
                if (turn == 0 && race.Steering >= .9f * target) turn = i;
            }
            for (int i = 1; i <= 48; i++)
            {
                Drive(-.18f);
                if (reverse == 0 && race.YawRate < 0) reverse = i;
                if (reverse > 0) Check(race.YawRate < 0, "countersteer oscillated");
            }
            float prior = race.Steering;
            for (int i = 1; i <= 30; i++)
            {
                Drive(0);
                Check(race.Steering <= 0, "overshoot at centre");
                if (release == 0 && Math.Abs(race.Steering) <= .1f * Math.Abs(prior)) release = i;
            }
            Check(turn is > 0 and <= 20 && reverse is > 0 and <= 12 && release is > 0 and <= 18,
                "slow turn-in, countersteer or release");
            Console.WriteLine($"{label} steering bias {bias:P2}, 90% turn-in {turn * dt * 1000:F0} ms, " +
                $"yaw reversal {reverse * dt * 1000:F0} ms, 90% release {release * dt * 1000:F0} ms");
        }
    }
}

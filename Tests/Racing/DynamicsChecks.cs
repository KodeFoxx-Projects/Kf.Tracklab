using TrackLab;
using V = System.Numerics.Vector2;

static class DynamicsChecks
{
    const float Step = 1f / 120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Driver dynamics: " + scenario);
    }

    public static void Run()
    {
        var flat = Examples.All().First(c => c.Points.All(k => k.Elevation == 0));
        var road = Geometry.Build(flat);
        var manual = new HotLap(flat, road, new RaceLine(flat, road), CarClass.GT, RunPlan.Push) { AutoDrive = false };
        float peak = 0;
        void Tick(float steer, float throttle, float brake)
        {
            float speed = manual.Speed, side = manual.SideSpeed;
            V heading = manual.Forward;
            manual.Step(Step, steer, throttle, brake);
            // Resolve both components of the old velocity in the rotated body frame.
            float cosine = V.Dot(heading, manual.Forward);
            float sine = heading.X * manual.Forward.Y - heading.Y * manual.Forward.X;
            float longitudinal = (manual.Speed - speed * cosine - side * sine) / (Step * 9.80665f);
            float lateral = (manual.SideSpeed + speed * sine - side * cosine) / (Step * 9.80665f);
            peak = Math.Max(peak, MathF.Sqrt(longitudinal * longitudinal + lateral * lateral));
            Check(Math.Abs(manual.LongitudinalG - longitudinal) < .001f &&
                  Math.Abs(manual.LateralG - lateral) < .001f && Math.Abs(manual.PeakG - peak) < .001f,
                  "signed accelerations from velocity, peak retained between steps");
        }
        Tick(0, 0, 0);
        Check(manual.PeakG == 0, "stationary launch");
        for (int i = 0; i < 120; ++i) Tick(0, 1, 0);
        Check(manual.LongitudinalG > .4f && Math.Abs(manual.LateralG) < .001f, "straight acceleration");
        for (int i = 0; i < 10; ++i) Tick(.5f, .4f, 0);
        Check(manual.LateralG > .1f, "right turn");
        for (int i = 0; i < 15; ++i) Tick(-1, .2f, 0);
        Check(manual.LateralG < -.1f, "left turn");
        Tick(0, 0, 1);
        Check(manual.LongitudinalG < -.3f, "braking");
        manual.ResetCar();
        Check(manual is { PeakG: 0, LateralG: 0, LongitudinalG: 0 }, "reset");
        for (int i = 0; i < 90; ++i) manual.Step(Step, 0, 0, 1);
        Check(manual.Gear == -1 && manual.LongitudinalG < 0, "reverse acceleration");

        var track = Examples.All()[0];
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        HotLap Start() => new(track, layout, line, CarClass.Formula, RunPlan.Push);
        var race = Start();
        var repeat = Start();
        var familiar = Start();
        var memory = familiar.ExportLearning();
        for (int i = 1; i < memory.Length; i += 2) memory[i] = 1;
        familiar.LoadLearning(memory);
        var misses = new float[6];
        float delta = 0;
        for (int i = 0; i < 120 * 850 && race.Lap < misses.Length; ++i)
        {
            int lap = race.Lap;
            race.Step(Step, 0, 0, 0);
            misses[lap] = Math.Max(misses[lap], Math.Abs(race.DriverError));
            Check(race.LapValid && race.PeakG is >= 0 and < 6, "recoverable misses");
            if (lap != 0) continue;
            repeat.Step(Step, 0, 0, 0);
            familiar.Step(Step, 0, 0, 0);
            Check(repeat.Position == race.Position && repeat.DriverMistakes == race.DriverMistakes,
                "reproducible novice inputs");
            Check(familiar.DriverError == 0 && familiar.DriverMistakes == 0, "loaded familiarity");
            if (Math.Abs(race.DriverError) > .15f)
                delta = Math.Max(delta, V.Distance(race.Position, familiar.Position));
        }
        Check(race.Lap == misses.Length && race.DriverMistakes > 0 && delta > .1f, "changed driven path");
        Check(misses[0] is > .2f and <= .9f && misses[2] < misses[0] && misses[5] < .05f,
            "confidence reduces mistakes");
        Console.WriteLine($"Signed G and reset passed. Peak {race.PeakG:F2} g, {race.DriverMistakes} corrections, " +
            $"peak target errors by lap (m): {string.Join(", ", misses.Select(m => m.ToString("F3")))}.");
        race.ResetCar();
        Check(race is { DriverMistakes: 0, DriverError: 0, PeakG: 0 } && race.Learned > .99f, "stint reset keeps learning");
    }
}

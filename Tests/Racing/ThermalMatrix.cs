using System.Globalization;
using TrackLab;

// dotnet run --project Tests/Racing -c Release -- --thermal-matrix
// Simulate the same two preparation laps before every six-lap comparison.
// Only change the live order at the start of the first flying lap.
static class ThermalMatrix
{
    const float Step = 1f / 120;
    const int Laps = 6;

    public static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("circuit,car,order,outC,weaveS,weaveM,startC,wear,fuel,meanC,peakC,frontPeakC,rearPeakC,hotS,heatCalls,grip,bestS,averageS");
        var presets = Examples.All();
        foreach (string name in new[] { "Circuit Zolder", "Silver Basin", "Spa-Francorchamps" })
        {
            var track = presets.Single(t => t.Name == name);
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            foreach (var car in Enum.GetValues<CarClass>())
            {
                var conserve = RunStint(track, layout, line, car, PaceOrder.Conserve);
                var push = RunStint(track, layout, line, car, PaceOrder.Push);
                var qualifying = RunStint(track, layout, line, car, PaceOrder.Qualifying);
                if (conserve.start != push.start || push.start != qualifying.start)
                    throw new Exception($"Different starting conditions on {name} with {car}");
                if (conserve.mean + 2 >= push.mean || conserve.pace <= push.pace)
                    throw new Exception($"Conserve should trade pace for cooler tyres on {name} with {car}");
            }
        }
    }

    static ((float, float, float) start, double mean, double pace) RunStint(
        Circuit track, Layout layout, RaceLine line, CarClass car, PaceOrder order)
    {
        var race = new HotLap(track, layout, line, car, RunPlan.Push);
        string id = $"{track.Name},{car},{order}";
        int ticks = 0, hot = 0, calls = 0;
        double sum = 0, grip = 0, time = 0;
        float peak = 0, frontPeak = 0, rearPeak = 0, outTemp = 0, startTemp = 0, wear = 0, fuel = 0;
        for (int tick = 0; race.Lap < 2 + Laps; ++tick)
        {
            int lap = race.Lap;
            bool managing = race.ManagingHeat;
            race.Step(Step, 0, 0, 0);
            if (tick >= 120 * 2500 || !race.LapValid || race.Damage > 0 || race.PitRequested ||
                (lap >= 2 && race.Lap != lap && !race.LastCrossingTimed))
                throw new Exception($"Interrupted test {id}, lap {lap}, {race.Phase}, {race.Progress:F0} m");
            if (lap == 0 && race.Lap == 1) outTemp = race.TyreTemp;
            if (lap == 1 && race.Lap == 2)
            {
                startTemp = race.TyreTemp;
                wear = race.Wear;
                fuel = race.Fuel;
                if (race.TyreReadiness != "Ready" || race.WeaveSeconds == 0)
                    throw new Exception($"Unprepared tyres at first flying lap for {id}");
                if (!race.SetPaceOrder(order)) throw new Exception($"Order rejected for {id}");
            }
            if (lap < 2) continue;
            ++ticks;
            if (race.TyreTemp > 125) ++hot;
            if (!managing && race.ManagingHeat) ++calls;
            sum += race.TyreTemp;
            peak = Math.Max(peak, race.TyreTemp);
            frontPeak = Math.Max(frontPeak, race.FrontTyreTemp);
            rearPeak = Math.Max(rearPeak, race.RearTyreTemp);
            grip += race.TyreGripFactor;
            if (lap != race.Lap) time += race.LastLap;
        }
        Console.WriteLine($"{id},{outTemp:F2},{race.WeaveSeconds:F2},{race.PeakWeaveMetres:F2},{startTemp:F2},{wear:F4},{fuel:F4}," +
            $"{sum / ticks:F2},{peak:F2},{frontPeak:F2},{rearPeak:F2},{hot * Step:F2},{calls},{grip / ticks:F4},{race.BestLap:F3},{time / Laps:F3}");
        if (hot > 0 || calls > 0 || !double.IsFinite(sum) || !double.IsFinite(grip))
            throw new Exception($"Unexpected heat in a clean stint for {id}");
        return ((startTemp, wear, fuel), sum / ticks, time / Laps);
    }
}

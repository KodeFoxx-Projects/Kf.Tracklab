using System.Text.Json;
using TrackLab;

// Opt-in stock circuit survey. Stream one JSON object per drive so a long run
// can be filtered or compared without saving a player profile or a tick trace.
static class BotSurvey
{
    internal static void Run(string[] filters)
    {
        if (filters.Length > 2)
            throw new ArgumentException("Expected --bot-survey [layout substring] [car class]");
        var circuits = Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create())
            .Append(Kyalami.Create()).Append(Suzuka.Create()).Append(Kestrel.GrandPrix()).Append(Kestrel.Club())
            .Concat(Monza.Create()).Concat(Fiorano.Create()).Concat(Lommel.Create())
            .Concat(Indianapolis.All()).Concat(Daytona.All()).Concat(BrandsHatch.Create()).Concat(Donington.Create());
        var cars = Enum.GetValues<CarClass>().Where(c => filters.Length < 2 ||
            c.ToString().Equals(filters[1], StringComparison.OrdinalIgnoreCase)).ToArray();
        if (cars.Length == 0) throw new ArgumentException("Unknown car class");
        int runs = 0, failed = 0;
        foreach (var circuit in circuits)
        {
            if (filters.Length > 0 && !circuit.Name.Contains(filters[0], StringComparison.OrdinalIgnoreCase)) continue;
            var layout = Geometry.Build(circuit);
            var line = new RaceLine(circuit, layout);
            var map = new ClearanceMap();
            map.Build(layout, circuit.Width * .5f, circuit.Forest);
            foreach (var mode in Enum.GetValues<SessionMode>())
            foreach (bool wet in new[] { false, true })
            foreach (var car in cars)
            {
                var race = new HotLap(circuit, layout, line, car, RunPlan.Push, mode) { MechanicalTrouble = false };
                race.InstallTrackside(map);
                var compound = wet ? TyreCompound.Wet : TyreOptions.Default(car);
                if (!race.ConfigureTyres(compound, wet ? 1 : 0)) throw new InvalidOperationException("Garage setup failed");
                bool practice = mode == SessionMode.PracticeDay;
                int ticks = 0, timed = 0, limits = 0, outside = 0;
                bool requested = false, serviced = false, departed = false, finite = true;
                int timeout = (int)(120 * (280 + layout.Length * .23));
                while (ticks < timeout)
                {
                    int lap = race.Lap;
                    race.Step(1f / 120, 0, 0, 0);
                    ++ticks;
                    finite = float.IsFinite(race.Speed) && float.IsFinite(race.Position.X) && float.IsFinite(race.Position.Y);
                    if (!finite || race.NeedsRecovery) break;
                    if (race.Surface is Surface.Grass or Surface.Gravel) ++outside;
                    if (race.FlyingLap && !race.PitRequested && !race.WithinTrackLimits) ++limits;
                    if (race.Lap > lap && race.LastCrossingTimed) ++timed;
                    if (timed < 2) continue;
                    if (!practice) break;
                    if (!requested) { race.RequestPit(); requested = true; }
                    serviced |= race.ServiceRemaining > 0;
                    if (serviced && !race.PitRequested) { departed = true; break; }
                }
                bool complete = practice ? departed : race.Fuel == race.StartingFuel && race.Wear == 0;
                bool ok = finite && !race.NeedsRecovery && complete && timed == 2 && race.BestLap > 0 &&
                    race.BestSectors.All(t => t > 0) && race.ImpactCount == 0 && race.Damage == 0 && limits == 0 && outside == 0;
                Console.WriteLine(JsonSerializer.Serialize(new {
                    layout = circuit.Name, car = car.ToString(), mode = mode.ToString(), wet,
                    compound = compound.ToString(), ok, ticks, timed, race.BestLap, race.BestSectors,
                    race.ImpactCount, race.Damage, limits, outside, race.DriverMistakes,
                    race.Fuel, race.Wear, serviced, departed, race.Phase
                }));
                ++runs;
                if (!ok) ++failed;
            }
        }
        if (runs == 0) throw new ArgumentException("No matching layouts");
        Console.Error.WriteLine($"{runs - failed}/{runs} drives passed");
        Environment.ExitCode = failed == 0 ? 0 : 1;
    }
}

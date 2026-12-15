using TrackLab;

static class AeroChecks
{
    // Match the second timed lap with the same plan, fuel and empty memory.
    public static void Run()
    {
        foreach (var track in Examples.All().Where(c => c.Name is "Spa-Francorchamps" or "Circuit Zolder" or "Eifel GP"))
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            int[] targets = track.Name switch
            {
                "Spa-Francorchamps" => [1, 3, 4, 7, 8, 12, 19, 20],
                "Circuit Zolder" => [5, 6, 9, 10],
                _ => [1, 8, 15, 16]
            };
            Console.WriteLine($"{track.Name} knots {string.Join(", ",targets)} (km/h)");
            var results = new Dictionary<CarClass, int[]>();
            foreach (var car in Enum.GetValues<CarClass>())
            {
                var race = new HotLap(track, layout, line, car, RunPlan.Push);
                var speeds = new int[track.Points.Count];
                int segment = -1;
                for (int tick = 0; tick < 120 * 1200 && race.Lap < 4; ++tick)
                {
                    race.Step(1f / 120, 0, 0, 0);
                    if (race.Lap != 3) continue;
                    if (!race.LapValid || race.Damage > 0) throw new Exception($"Invalid {track.Name} {car}");
                    int i = SurfaceMap.Interval(layout.Road, (race.Progress + layout.StartDistance) % layout.Length);
                    int next = layout.Road[i].Segment;
                    if (next != segment && segment >= 0) speeds[next] = (int)Math.Round(race.Speed * 3.6f);
                    segment = next;
                }
                if (!race.LastCrossingTimed || targets.Any(t => speeds[t] <= 0))
                    throw new Exception($"Missing {track.Name} {car} crossing");
                Console.WriteLine($"{car} {race.LastLap:F2}s · {string.Join(", ", targets.Select(t => speeds[t]))}");
                results[car] = speeds;
            }
            var formula = results[CarClass.Formula];
            var gt = results[CarClass.GT];
            var truck = results[CarClass.Truck];
            foreach (int i in targets)
                if (formula[i] <= gt[i] || gt[i] <= truck[i])
                    throw new Exception($"Class separation at {track.Name} knot {i}");
            if (track.Name == "Spa-Francorchamps" && (formula[4] < 1.4f * gt[4] || formula[1] > 1.2f * gt[1]))
                throw new Exception("Formula advantage should be larger at Raidillon than at La Source.");
            if (track.Name == "Circuit Zolder" && formula[5] + formula[6] < 1.18f * (gt[5] + gt[6]))
                throw new Exception("High-downforce line through the Kleine Chicane");
        }
    }
}

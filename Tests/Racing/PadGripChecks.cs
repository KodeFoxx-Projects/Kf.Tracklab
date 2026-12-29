using TrackLab;

static class PadGripChecks
{
    const float Step = 1f / 120;

    // Same steering and pedal manoeuvres on each preset's start straight.
    // Isolate pad modulation from the driver's steering and pace decisions.
    internal static void Run()
    {
        int cases = 0, bends = 0;
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            var centre = layout.Road.Select(s => s.Position).ToArray();
            foreach (var type in Enum.GetValues<CarClass>())
            foreach (bool wet in new[] { false, true })
            {
                string label = $"{track.Name} {type} {(wet ? "wet" : "dry")}";
                void Check(bool success, string detail)
                {
                    if (!success) throw new Exception($"{label} pad: {detail}");
                }
                var car = Vehicle.For(type);
                var race = new HotLap(track, layout, line, type, RunPlan.Push){ Assist=DriveAssist.Assisted };
                if (wet) Check(race.ConfigureTyres(TyreCompound.Wet, 1), "wet setup");
                float speed = Math.Min(50, .85f * car.TopSpeed);
                void Begin(float initial, float distance)
                {
                    race.RollingStart(new(centre, line.Speeds), distance, initial);
                    race.AutoDrive = false;
                    race.GamepadDriving = true;
                }
                float Drive(float stick, float gas, float brake, int ticks)
                {
                    float peakRear = 0;
                    for (int i = 0; i < ticks; ++i)
                    {
                        race.Step(Step, car.PadSteering(stick, race.Speed, race.TyreGripFactor), gas, brake);
                        peakRear = Math.Max(peakRear, race.RearUtilisation);
                        Check(race.WithinTrackLimits && race.Damage == 0 && race.Surface == Surface.Asphalt,
                            "exercise left the asphalt");
                        Check(race.AppliedBrake >= 0 && race.AppliedBrake <= brake &&
                            race.AppliedThrottle >= 0 && race.AppliedThrottle <= gas, "pedal overshoot");
                    }
                    return peakRear;
                }

                Begin(speed, layout.StartDistance);
                Drive(0, 0, 1, 45);
                float straightScrub = race.Tyres.Scrub;
                Check(race.BrakeLimited && race.Speed < speed - 2 && straightScrub is > 0 and < .24f,
                    "regulated straight braking left a skid mark or lost authority");
                // At partial lock there is still front grip to support the
                // unloaded rear. Preserve braking while using that capacity.
                Begin(speed, layout.StartDistance);
                float rear = Drive(.85f, 0, 1, 60);
                Check(rear < 1.31f && race.FrontUtilisation < 1.05f && race.Speed < speed - 2,
                    $"trail braking overloaded an axle (peak rear {rear:F2})");
                // Full parking lock must still be available. At 50 km/h
                // even a tight hairpin is limited by the loaded tyres.
                foreach (float side in new[] { -1f, 1f })
                {
                    Begin(14, layout.StartDistance);
                    float grip = race.TyreGripFactor;
                    Check(car.PadSteering(side, 8, grip) == side, "lost parking lock");
                    float demand = side * car.PadSteering(side, 14, grip) * car.MaxCurvature(14) * 14 * 14;
                    Check(demand / (car.GripAt(14) * grip) is > .99f and < 1.02f, "hairpin steering demand");
                    Drive(side, 0, 1, 60);
                    Check(race.BrakeLimited && race.Slip < .72f && race.Speed < 12.5f &&
                        race.LateralG * side > (type switch { CarClass.Formula => 1f, CarClass.GT => .9f, _ => .5f }),
                        $"hairpin braking (slip {race.Slip:F2}, speed {race.Speed:F2}, lateral {race.LateralG:F2})");
                }
                Begin(speed, layout.StartDistance);
                Drive(1, 0, 1, 60);
                Check(race.BrakeLimited && race.Speed < speed - 2 && race.Slip < .67f &&
                    race.Tyres.Scrub > .24f && race.LateralG > (type switch
                    {
                        CarClass.Formula => wet ? 1.95f : 2.6f,
                        CarClass.GT => wet ? 1.25f : 1.7f,
                        _ => wet ? .6f : .8f
                    }), "turn-in scrub or lateral grip");
                Begin(30, layout.StartDistance);
                Drive(-1, 1, 0, 60);
                float limited = race.AppliedThrottle;
                Check(race.TractionLimited && race.Slip < .56f && race.LateralG < 0, "power-on scrub");
                Drive(0, 1, 0, 21);
                Check(race.AppliedThrottle > limited && race.AppliedThrottle > (wet ? .65f : .95f), "torque recovery");
                Drive(0, 0, 0, 1);
                Check(!race.TractionLimited && race.AppliedThrottle == 0, "delayed lift");

                // Repeat a short powered turn from the centre of every
                // rounded bend, including the banked oval and the lap seam.
                foreach (var sample in layout.Road.DistinctBy(s => s.Segment))
                {
                    float radius = layout.Radii[sample.Segment];
                    if (radius <= 0) continue;
                    float distance = (sample.Distance + 2) % layout.Length;
                    var ahead = SurfaceMap.AtDistance(layout.Road, distance) - sample.Position;
                    int side = Math.Sign(System.Numerics.Vector2.Dot(SurfaceMap.Right(sample.Tangent), ahead));
                    Begin(Math.Min(speed, MathF.Sqrt(radius * car.Grip * .72f)), sample.Distance);
                    Drive(side, 1, 0, 30);
                    Check(race.YawRate * side > 0 && float.IsFinite(race.PeakG), $"turn at knot {sample.Segment}");
                    ++bends;
                }
                ++cases;
            }
        }
        Console.WriteLine($"{cases} preset, class and weather combinations and {bends} powered turns passed pad checks.");
    }
}

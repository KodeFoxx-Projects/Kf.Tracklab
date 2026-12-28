using TrackLab;
using V = System.Numerics.Vector2;

static class TyreChecks
{
    const float Step = 1f / 120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Tyre contact: " + scenario);
    }

    public static void Run()
    {
        var track = new Circuit
        {
            Width = 16,
            Points = [new(0, 0, 50), new(300, 0, 50, KerbMode.Both), new(300, 300, 50)]
        };
        var layout = Geometry.Build(track);
        var map = new SurfaceMap(track, layout);
        CheckTrackLimits(layout);
        var car = Vehicle.For(CarClass.Formula);
        var apex = layout.Road.First(s => s.Tangent.Y >= .7f);
        V right = SurfaceMap.Right(apex.Tangent);
        TyreContact At(V position, V forward, WheelDamage[]? wheels = null)
        {
            var contact = SurfaceMap.Project(layout.Road, position);
            return TyreContact.Sample(map, layout, car, track.Width / 2, contact, position, forward, 32, .8f, wheels);
        }

        Check(At(apex.Position, apex.Tangent) == new TyreContact(0, 0, 0, .8f, 32), "clear centreline");
        foreach (int side in new[] { -1, 1 })
        {
            V edge = apex.Position + right * (side * 7.6f);
            Check(map.At(edge) == Surface.WhiteLine && At(edge, apex.Tangent).Kerb == .5f,
                "two tyres on kerb with centre on line");
            // Angling towards or away from the edge picks out one front or rear tyre.
            foreach (int yaw in new[] { -1, 1 })
            {
                V point = apex.Position + right * (side * 7);
                V heading = apex.Tangent * .8f + right * (.6f * yaw);
                Check(map.At(point) == Surface.Asphalt && At(point, heading).Kerb == .25f,
                    $"single tyre on kerb, side {side}, yaw {yaw}");
                int corner = (side == yaw ? 0 : 2) + (side < 0 ? 0 : 1);
                var wheels = new WheelDamage[4];
                wheels[corner] = WheelDamage.Detached;
                var detached = At(point, heading, wheels);
                Check(detached.Kerb == 0 && Math.Abs(detached.Scrub - .6f) < .001f,
                    $"no patch at detached corner {corner}");
                wheels[corner] = WheelDamage.Torn;
                var rim = At(point, heading, wheels);
                Check(rim.Kerb == .25f && rim.Scrub == detached.Scrub, $"rim on kerb {corner}");
            }
        }

        // The unkerbed straight has a 1.5 m shoulder. At a yaw angle one corner of
        // the car can reach grass before its centre crosses the white line.
        V shoulder = new(100, 7.85f);
        var grass = At(shoulder, new V(.6f, .8f));
        Check(map.At(shoulder) == Surface.WhiteLine && grass.Grass == .25f &&
            Math.Abs(grass.Scrub - .6f) < .001f, "grass under a single tyre reduces scrub");
        Check(At(new V(100, 15), V.UnitX) is { Grass: 1, Scrub: 0 }, "fully on grass");
        var gravel = At(apex.Position - right * 15.25f, apex.Tangent);
        Check(gravel is { Gravel: .5f, Scrub: .4f }, "two tyres over the gravel boundary");
        Check(At(apex.Position - right * 21, apex.Tangent) is { Gravel: 1, Scrub: 0 }, "fully in gravel");
        WheelDamage[] missingSide = [WheelDamage.Intact, WheelDamage.Detached, WheelDamage.Intact, WheelDamage.Detached];
        Check(At(new V(100, 15), V.UnitX, missingSide) is { Grass: .5f, Scrub: 0 } &&
            At(apex.Position - right * 21, apex.Tangent, missingSide) is { Gravel: .5f, Scrub: 0 } &&
            At(apex.Position, apex.Tangent, missingSide) is { Scrub: .4f }, "two lost wheels cannot disturb the surface");

        var impact = new TyreContact(.5f, 0, 0, .95f, 25);
        var peak = grass.Peak(impact).Peak(gravel).Peak(default);
        Check(peak == new TyreContact(.5f, .25f, .5f, .95f, 32) &&
            peak == gravel.Peak(impact.Peak(grass)), "brief impacts survive a full video frame");
        CheckScrubAndCooling();
        Console.WriteLine("Individual tyre contacts, frame peaks, stationary scrub and cooling passed.");
    }

    static void CheckTrackLimits(Layout layout)
    {
        const float half = 8;
        const float paint = half - SurfaceMap.WhiteLineOuter;
        foreach (var type in Enum.GetValues<CarClass>())
        foreach (int side in new[] { -1, 1 })
        foreach (int yaw in new[] { -1, 1 })
        {
            var car = Vehicle.For(type);
            V heading = new(.8f, yaw * .6f);
            // Place one shoulder on the edge of the white line. The other
            // three are beyond it, even though the chassis is yawed.
            float edge = paint + car.HalfWidth * .8f + car.Wheelbase * .3f;
            bool Inside(float offset, WheelDamage[]? wheels = null)
            {
                var p = new V(100, side * offset);
                return TyreContact.WithinLimits(layout, car, half, SurfaceMap.Project(layout.Road, p), p, heading, wheels);
            }
            Check(Inside(edge) && !Inside(edge + .01f), $"{type} last shoulder on paint, side {side}, yaw {yaw}");
            var damage = new WheelDamage[4];
            int last = (yaw == side ? 2 : 0) + (side > 0 ? 0 : 1);
            damage[last] = WheelDamage.Detached;
            Check(!Inside(edge, damage), "missing wheel cannot save a lap");
            damage[last] = WheelDamage.Torn;
            Check(!Inside(edge, damage), "bare rim cannot save a lap");
        }

        foreach (var track in Examples.All())
        {
            var course = Geometry.Build(track);
            var map = new SurfaceMap(track, course);
            foreach (var type in Enum.GetValues<CarClass>())
                CheckKerb(track, course, map, Vehicle.For(type));
        }
        Console.WriteLine("White-line contact passed at all four corners, including yawed kerb rides for each class and circuit.");

        static void CheckKerb(Circuit track, Layout course, SurfaceMap map, Vehicle car)
        {
            foreach (var s in course.Road)
            {
                if (!s.LeftKerb && !s.RightKerb) continue;
                var side = SurfaceMap.Right(s.Tangent) * (s.LeftKerb ? -1 : 1);
                V position = s.Position + side * (track.Width / 2 + car.HalfWidth + .25f);
                if (map.At(position) != Surface.Kerb) continue;
                var road = SurfaceMap.Project(course.Road, position);
                Check(TyreContact.WithinLimits(course, car, track.Width / 2, road, position,
                    .8f * s.Tangent + .6f * side), $"{track.Name} yawed across a kerb");
                Check(!TyreContact.WithinLimits(course, car, track.Width / 2, road, position,
                    s.Tangent), $"{track.Name} parallel on the same kerb with all tyres outside");
                return;
            }
            throw new Exception($"{track.Name} missing kerb fixture");
        }
    }

    // Hold full lock in alternate directions along a skid pad. A clean AI
    // lap should no longer trigger a warning just to exercise this test.
    public static HotLap SlidingCar()
    {
        var track = new Circuit
        {
            Width = 96, Closed = true,
            Points = [new(0, 0, 150), new(5000, 0, 150), new(5000, 600, 150), new(0, 600, 150)]
        };
        var layout = new Layout { Road = Geometry.Build(track).Road, StartDistance = 250 };
        var race = new HotLap(track, layout, new RaceLine(track, layout), CarClass.Formula, RunPlan.Qualifying)
            { AutoDrive = false };
        float steer = 1;
        for (int i = 0; i < 120 * 35 && race.TyreTemp < 133; ++i)
        {
            float ahead = race.Position.Y + race.Forward.Y * race.Speed * .65f;
            if (Math.Abs(ahead) > 10) steer = -Math.Sign(ahead);
            bool wasHot = race.ManagingHeat;
            race.Step(Step, i > 240 ? steer : 0, 1, 0);
            Check(race.Surface == Surface.Asphalt, $"skid pad, position {race.Position}");
            if (!wasHot) Check(race.ManagingHeat == (race.TyreTemp >= 125), "heat onset during abuse");
            else if (!race.ManagingHeat) Check(race.TyreTemp < 120, "release after a slide");
            if (i == 240) Check(race.RearTyreTemp > race.FrontTyreTemp, "traction works the rear axle");
        }
        Check(race.TyreTemp >= 133 && race.TyreReadiness == "Cool down", "sustained slide overheats tyres");
        return race;
    }

    static void CheckScrubAndCooling()
    {
        var race = SlidingCar();
        float bias = race.FrontTyreTemp - race.RearTyreTemp;
        bool locked=false;
        for (int i = 0; i < 120 * 10 && race.Speed > 0; ++i)
        {
            race.Step(Step, 0, 0, 1);
            // Wheel inertia delays lock. Check the actual moving lock, not the pedal edge.
            if (race.Speed > 3 && (race.Patch(0).Locked || race.Patch(1).Locked))
            {
                Check(race.Tyres.Scrub > .8f, "moving lock-up produces scrub");
                locked=true;
            }
        }
        Check(locked, "sustained braking locks a front wheel");
        Check(race.Speed == 0 && race.Surface == Surface.Asphalt && race.Brake == 1 && race.Tyres.Scrub == 0,
            $"hard stop mutes scrub on asphalt ({race.Surface} at {race.Speed:F1} m/s)");
        float hot = race.TyreTemp;
        Check(race.FrontTyreTemp - race.RearTyreTemp > bias, "braking works the front axle");
        Check(hot > 126 && race.ManagingHeat, $"hot stop ({hot:F1}°C)");
        for (int i = 0; i < 120; ++i) race.Step(Step, 0, 0, .4f);
        float normalLoss = (hot - 26) * .009f;
        Check(hot - race.TyreTemp > normalLoss + .01f, "extra cooling above 125°C");
        for (int i = 0; i < 120 * 12; ++i) race.Step(Step, 0, 0, .4f);
        Check(race.Speed == 0 && race.Tyres.Scrub == 0 && race.TyreTemp < 125, "return to normal temperature");
        for (int i = 0; i < 120 * 20 && race.ManagingHeat; ++i) race.Step(Step, 0, 0, .4f);
        Check(!race.ManagingHeat && race.TyreTemp < 120 && race.Brake == .4f, "manual advisory clears with no pedal override");
        race=SlidingCar();
        race.ResetCar();
        Check(!race.ManagingHeat && race.Wear==0 && race.FrontTyreTemp==52 && race.RearTyreTemp==52 &&
            race.TyreReadiness=="Preparing tyres" && !race.FlyingLap,"hot return clears cooling latch and starts fresh");
    }
}

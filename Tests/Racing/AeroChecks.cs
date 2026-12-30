using TrackLab;

static class AeroChecks
{
    // Compare with the last Windows brake preview, independently of live values.
    static void CheckGrip()
    {
        var track = new Circuit
        {
            Closed = true, Width = 16,
            Points = [new(0, 0, 40), new(700, 0, 40), new(700, 300, 40), new(0, 300, 40)]
        };
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        var centre = layout.Road.Select(p => p.Position).ToArray();
        foreach (var type in Enum.GetValues<CarClass>())
        {
            var car = Vehicle.For(type);
            var (baseGrip, oldAero, top) = type switch
            {
                CarClass.Formula => (17.8f, 42f, 96f),
                CarClass.GT => (14.8f, 10f, 80f),
                // New cup models use a mechanical-only baseline.
                CarClass.ClioCup => (12.35f, 0f, 62f),
                CarClass.M2CS => (13.35f, 0f, 69.5f),
                CarClass.FunCup => (11.6f, 0f, 53f),
                CarClass.MonsterTruck => (9f, 0f, 40f),
                CarClass.StadiumTruck => (10.6f, 0f, 58f),
                _ => (9.1f, 0f, 46f)
            };
            float Old(float v) => baseGrip + oldAero * (v / top) * (v / top);
            float fast = .85f * top;
            if (car.GripAt(0) != baseGrip || Math.Abs(car.GripAt(10) - Old(10)) > .02f * Old(10))
                throw new Exception($"{type} mechanical grip or low-speed behaviour changed");
            if (type is CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck)
            {
                if (car.GripAt(fast) != baseGrip || car.GripAt(top) != baseGrip)
                    throw new Exception("Truck gained aerodynamic grip");
            }
            else if (!(car.GripAt(fast) > Old(fast) && car.Downforce>=oldAero*1.35f &&
                car.GripAt(fast) - Old(fast) > 3.9f * (car.GripAt(fast / 2) - Old(fast / 2))))
                throw new Exception($"{type} needs a speed-dependent gain over the original grip model");

            if (car.PadSteering(1,8,.88f)!=1 || car.PadSteering(-1,8,.88f)!=-1)
                throw new Exception("Lost parking lock");
            foreach(float factor in new[]{.72f,.78f,.86f,.95f,1f,1.04f})
            {
                float last=0;
                for(int i=1;i<=100;i++)
                {
                    float x=i*.01f;
                    float value=car.PadSteering(x,fast,factor);
                    if(value<=last || value!=-car.PadSteering(-x,fast,factor))
                        throw new Exception("Non-monotone or asymmetric stick response");
                    last=value;
                }
                float demand=fast*fast*car.MaxCurvature(fast)*last/(car.GripAt(fast)*factor);
                if(demand is <.99f or >1.03f)
                    throw new Exception($"{type} full stick demand {demand}");
            }

            // Measure the first full-braking step before tyre temperatures and
            // entry speeds diverge. Remove passive drag to isolate tyre forces.
            var race = new HotLap(track, layout, line, type, RunPlan.Push);
            float BrakeGrip(float speed)
            {
                race.RollingStart(new(centre, line.Speeds), 180, speed);
                race.AutoDrive = false;
                float mass = car.Mass + car.FuelMass * race.Fuel;
                float drag = car.Power * speed * speed / (mass * top * top * top) +
                             Vehicle.ContactPatch(Surface.Asphalt).drag;
                float rubber = race.TyreGripFactor;
                race.Step(1f / 120, 0, 0, 1);
                float measured = ((speed - race.Speed) * 120 - drag) / rubber;
                if (race.Surface != Surface.Asphalt || !float.IsFinite(measured) ||
                    Math.Abs(measured / car.GripAt(speed) - 1) > .04f)
                    throw new Exception($"{type} braking grip at {speed:F1} m/s was {measured:F2} m/s²");
                return measured;
            }
            float slowGrip = BrakeGrip(10), fastGrip = BrakeGrip(fast);
            Console.WriteLine($"{type} measured braking grip {slowGrip:F2} → {fastGrip:F2} m/s² at 10 → {fast:F1} m/s");
            void Begin(bool assisted,float speed)
            {
                race=new HotLap(track,layout,line,type,RunPlan.Push)
                    { Assist=assisted?DriveAssist.Assisted:DriveAssist.Off };
                race.RollingStart(new(centre,line.Speeds),180,speed);
                race.AutoDrive=false;
                race.GamepadDriving=assisted;
            }
            const float dt=1f/120;
            float Stop(bool assisted)
            {
                Begin(assisted,Math.Min(60,fast));
                float distance=0;
                for(int i=0;i<1200 && race.Speed>.05f;i++)
                {
                    float speed=race.Speed;
                    float drag=car.Power*speed*speed/((car.Mass+car.FuelMass*race.Fuel)*top*top*top)
                        +Vehicle.ContactPatch(Surface.Asphalt).drag;
                    float peak=car.GripAt(speed)*race.TyreGripFactor;
                    distance+=speed*dt;
                    race.Step(dt,0,0,1);
                    // Locked tyres now slide past peak grip. A regulator may
                    // shorten the stop, but cannot create extra tyre force.
                    if(speed-race.Speed>(peak+drag)*dt+.0001f)
                        throw new Exception($"{type} exceeded braking grip at {speed:F1} m/s");
                }
                if(race.Speed>.05f || race.Gear<0 || race.Surface!=Surface.Asphalt)
                    throw new Exception($"{type} failed straight stop");
                return distance;
            }
            float original=Stop(false),regulated=Stop(true);
            Console.WriteLine($"{type} straight stop {original:F2} → {regulated:F2} m");
            if(type==CarClass.Formula && regulated>=65 || type==CarClass.GT && regulated>=96)
                throw new Exception($"{type} needs shorter braking from 216 km/h");
            if(regulated>original*1.04f) throw new Exception("Regulated braking lost too much grip");
            for(int i=0;i<100;i++) race.Step(dt,0,0,1);
            if(race.Gear>=0 || race.BrakeLimited) throw new Exception("Reverse after brake hold");
            float previous=0;
            for(int i=1;i<=20;i++)
            {
                Begin(true,30);
                float input=i/20f;
                race.Step(dt,0,0,input);
                if(race.Brake!=input || race.AppliedBrake<=previous || i==10 && race.AppliedBrake>=.48f)
                    throw new Exception($"{type} trigger response at {input} = {race.AppliedBrake}");
                previous=race.AppliedBrake;
            }
            race.Step(dt,0,0,0);
            if(race.AppliedBrake!=0 || race.BrakeLimited) throw new Exception("Stuck brake");
            (float slip,float lateral,float speed,bool acted) Turn(bool assist,bool brake)
            {
                Begin(assist,brake?Math.Min(fast,50):30);
                for(int i=0;i<60;i++)
                    race.Step(dt,car.PadSteering(1,race.Speed,race.TyreGripFactor),brake?0:1,brake?1:0);
                if(race.Surface!=Surface.Asphalt || race.Damage>0) throw new Exception("Test left asphalt");
                return (race.Slip,Math.Abs(race.LateralG),race.Speed,brake?race.BrakeLimited:race.TractionLimited);
            }
            foreach(bool brake in new[]{true,false})
            {
                var before=Turn(false,brake);
                var after=Turn(true,brake);
                Console.WriteLine($"{type} {(brake?"braking":"exit")} · slip {before.slip:F2} → {after.slip:F2}, lateral {before.lateral:F2} → {after.lateral:F2} g, speed {before.speed*3.6f:F1} → {after.speed*3.6f:F1} km/h");
                if(before.acted || !after.acted || after.lateral<before.lateral*.98f || after.slip>before.slip ||
                    brake && after.speed>Math.Min(fast,50)-2 || !brake && after.speed<30)
                    throw new Exception($"{type} combined inputs");
                if(after.slip>=.67f || after.slip>=before.slip-.08f)
                    throw new Exception($"{type} too much combined scrub");
            }
            // Hold the trigger while unwinding. The first step used to
            // restore almost all available power when lateral load fell.
            float restricted=race.AppliedThrottle;
            race.Step(dt,0,1,0);
            float recovery=race.AppliedThrottle;
            if(recovery>restricted+(1-restricted)*.20f+.001f || recovery<=0 || race.Throttle!=1)
                throw new Exception($"{type} abrupt torque restoration");
            for(int i=0;i<20;i++) race.Step(dt,0,1,0);
            // The lighter rear axle can still be traction-limited at
            // 30 m/s on full power even with the wheels pointing straight.
            if(race.AppliedThrottle<=recovery || race.AppliedThrottle<.90f || race.Surface!=Surface.Asphalt)
                throw new Exception($"{type} throttle did not recover on asphalt ({race.AppliedThrottle})");
            Console.WriteLine($"{type} applied throttle · at lock {restricted:P1}, first step {recovery:P1}, after 175 ms {race.AppliedThrottle:P1}");
            Turn(true,false);
            race.Step(dt,0,0,0);
            if(race.AppliedThrottle!=0 || race.TractionLimited) throw new Exception("Delayed lift");
            Begin(true,fast);
            // Both rear-drive trucks can be traction limited before the
            // first step of rearward load transfer. Use a sub-limit request.
            float straight=type is CarClass.Truck or CarClass.StadiumTruck?.8f:1;
            race.Step(dt,0,straight,0);
            if(race.AppliedThrottle!=straight) throw new Exception("Delayed straight throttle");
            Turn(true,false);
            race.AutoDrive=true;
            race.Step(dt,0,0,0);
            if(race.TractionLimited || race.BrakeLimited || race.AppliedBrake!=race.Brake || race.AppliedThrottle!=race.Throttle)
                throw new Exception("Pad modulation leaked into AI driving");
            var wet=new HotLap(track,layout,line,type,RunPlan.Push){Assist=DriveAssist.Assisted};
            if(!wet.ConfigureTyres(TyreCompound.Wet,1)) throw new Exception("Wet setup");
            wet.RollingStart(new(centre,line.Speeds),180,30);
            wet.AutoDrive=false;
            wet.GamepadDriving=true;
            Begin(true,30);
            for(int i=0;i<30;i++)
            {
                race.Step(dt,0,0,1);
                wet.Step(dt,0,0,1);
            }
            if(!wet.BrakeLimited || wet.AppliedBrake>=race.AppliedBrake || wet.Speed<=race.Speed)
                throw new Exception($"{type} braking did not respect reduced wet grip");
            if(top<50) continue;
            (float slip,float lateral) HoldTurn(bool pad)
            {
                race.RollingStart(new(centre, line.Speeds),180,50);
                race.AutoDrive=false;
                for(int i=0;i<60;i++)
                    race.Step(1f/120,pad?car.PadSteering(1,race.Speed,race.TyreGripFactor):1,0,0);
                return (race.Slip,Math.Abs(race.LateralG));
            }
            var raw=HoldTurn(false);
            var limited=HoldTurn(true);
            Console.WriteLine($"{type} full stick at 180 km/h · slip {raw.slip:F2} → {limited.slip:F2}, lateral {raw.lateral:F2} → {limited.lateral:F2} g");
            if(limited.slip>=.55f || limited.slip>=raw.slip-.25f || limited.lateral<raw.lateral*.94f)
                throw new Exception($"{type} sustained steering lost grip or produced excessive scrub");
        }
    }

    // Match the second timed lap with the same plan, fuel and empty memory.
    public static void Run()
    {
        CheckGrip();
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

using TrackLab;

static class SignalChecks
{
    const float Step = 1f / 120;

    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Race signals: " + scenario);
    }

    static void Until(HotLap race, Func<bool> reached, int seconds, float steer = 0, float throttle = 0, float brake = 0)
    {
        for (int tick = 0; tick < seconds * 120 && !reached(); ++tick)
            race.Step(Step, steer, throttle, brake);
        Check(reached(), $"timeout after {seconds}s, lap {race.Lap}, {race.Phase}, {race.Flag}, " +
            $"{race.Surface}, {race.Progress:F0} m, {race.Speed:F1} m/s");
    }

    static void CheckStunt(Circuit track, Layout layout, RaceLine line, CarClass car, ClearanceMap clearance)
    {
        var race = new HotLap(track, layout, line, car, RunPlan.Push) { ExternalRecovery = true };
        var box = race.Position;
        Until(race, () => race.BestLap > 0 && race.LapTime > 3, 900);
        string name = $"{track.Name} {car}";
        Check(race.Learned > 0 && race.BestSectors.All(t => t > 0), $"{name} has knowledge and records to preserve");
        var memory = race.ExportLearning();
        var sectors = race.BestSectors.ToArray();
        float best = race.BestLap, last = race.LastLap, elapsed = race.LapTime;
        int lap = race.Lap, gates = race.SplitCount, impacts = race.ImpactCount;

        var launch = race.Position;
        var speed = race.Speed;
        var heading = race.Forward;
        Check(race.TryStageCrash() && race.StagingCrash && race.Phase == "STUNT" && !race.LapValid &&
            !race.TryStageCrash(), $"{name} single staged run");
        Check(race.ApproachingCrash && race.Position == launch && race.Speed == speed && race.Forward == heading,
            $"{name} no teleport or speed jump");
        for (int tick = 0; tick < 22 * 120 && race.StagingCrash; ++tick)
        {
            var before = race.Position;
            float previousLoss=race.CrashSlip;
            race.StepCrash(Step);
            Check(race.CrashSlip is >=0 and <=1 && Math.Abs(race.CrashSlip-previousLoss)<.05f,
                $"{name} loss of control ramps over multiple steps");
            if (tick < 3 * 120) Check(race.ApproachingCrash, $"{name} drive to a suitable corner before the miss");
            if (!race.NeedsRecovery) Check((race.Position-before).Length() < 1, $"{name} continuous approach");
        }
        Check(!race.StagingCrash && race.Position != launch && race.ImpactCount == impacts + 1 &&
            race.ImpactSpeed > 0 && race.Damage > 0 && race.NeedsRecovery && race.Flag == TrackFlag.DoubleYellow,
            $"{name} staged trajectory hits a real barrier");
        Until(race, () => race.Flag == TrackFlag.Red && race.Speed == 0, 15);
        Check(race.Phase == "STOPPED" && !race.TryStageCrash() && race.LapTime == elapsed &&
            race.Lap == lap && race.SplitCount == gates && !race.LastCrossingTimed, $"{name} stop with frozen timing");
        RecoveryPathChecks.CheckPickup(track,layout,clearance,race.Position,race.Forward,car);
        race.ResetCar();
        Check(!race.StagingCrash && !race.NeedsRecovery && race.CrashSlip==0 && race.Damage == 0 && race.Position == box &&
            race.Phase == "PIT BOX", $"{name} repaired after transport");

        // A reset during the run-up must also discard every pending stunt tick.
        Check(race.TryStageCrash(), $"{name} stage from the box");
        race.ResetCar();
        race.StepCrash(Step);
        Check(!race.StagingCrash && race.Position == box && race.Speed == 0 && race.ImpactCount == impacts + 1,
            $"{name} cancel before impact");
        Check(race.ExportLearning().SequenceEqual(memory) && race.BestLap == best && race.LastLap == last &&
            race.BestSectors.SequenceEqual(sectors), $"{name} driver memory and records survive stunt and reset");
        // StagingCrash is also false in the pit, even with ticks left. Check again at the merge.
        Until(race, () => race.LapTime > 0 || race.StagingCrash, 90);
        Check(!race.StagingCrash && race.LapValid && race.Phase == "OUT LAP", $"{name} clean restart after cancellation");
    }

    public static void Run()
    {
        var track = Examples.All()[0];
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        HotLap Start() => new(track, layout, line, CarClass.Formula, RunPlan.Push);

        var race = Start();
        race.FinishLap();
        Check(!race.FinishRequested && !race.GreenLight && race.Flag == TrackFlag.None, "stationary box");
        for (int n = 1; n <= 5; n++)
        {
            Until(race, () => race.RedLights == n, 1);
            Check(!race.GreenLight && race.Speed == 0, "red countdown holds the car");
        }
        Until(race, () => race.GreenLight, 1);
        Check(race.RedLights == 0 && race.Phase == "OUT LAP" && race.Flag == TrackFlag.Green, "pit release");
        Until(race, () => race.SectorTime > 3, 40);
        Check(!race.GreenLight && race.Flag == TrackFlag.None, "clear after merge");
        race.BoardHit();
        Check(race.Flag == TrackFlag.Striped && race.ImpactCount == 0 && race.Damage == 0, "loose board");
        Until(race, () => race.Flag == TrackFlag.Green, 3);
        Until(race, () => race.Flag == TrackFlag.None, 2);

        float target=race.TargetSpeed;
        float board=(layout.StartDistance+.5f*(line.Sectors[1]+layout.Length))%layout.Length;
        race.ReportDebris(4,board);
        race.ReportDebris(2,layout.StartDistance);
        race.Step(Step,0,0,0);
        Check(race.DebrisSeconds>3.9f && race.Flag==TrackFlag.Yellow && race.YellowSector==3 && race.Sector==1 && race.TargetSpeed<.8f*target &&
            !race.PitRequested,"debris calls caution, lowers target and preserves driver choice");
        Until(race, () => race.Flag == TrackFlag.Green, 5);
        Check(race.DebrisSeconds==0 && race.YellowSector==0 && race.Damage==0 && race.LapValid,"removal clears yellow");
        race.ReportDebris(12);
        race.ReportDebris(0);
        race.Step(Step,0,0,0);
        Check(race.DebrisSeconds==0 && race.Flag==TrackFlag.Green,"early clean-up");

        // A finish request must preserve the timed lap and its already completed sectors.
        Until(race, () => race.Lap == 2 && race.Sector == 2, 300);
        race.FinishLap();
        Check(race.FinishRequested && !race.PitRequested && race.LatestStatus[0] == SplitStatus.Provisional,
            "finish queued without invalidation");
        Until(race, () => race.Sector == 3, 90);
        Check(race.FinishRequested && !race.PitRequested, "sector gate does not end the lap");
        Until(race, () => race.Lap == 3, 90);
        Check(race.Flag == TrackFlag.Chequered && race.LastCrossingTimed && race.BestLap > 0 &&
            race.LatestStatus.All(s => s == SplitStatus.Valid) && !race.FinishRequested &&
            race.PitRequested && race.Phase == "IN LAP", "finish at stripe then return to pits");
        Until(race, () => race.Phase == "SERVICE", 180);
        Check(race.Flag == TrackFlag.None && race.BestLap > 0 && !race.GreenLight, "service keeps record");

        // A crawling car, a stopped car, and one persistently reversing on the course.
        var slow = Start();
        Until(slow, () => slow.SectorTime > 0, 40);
        slow.AutoDrive = false;
        Until(slow, () => slow.Flag == TrackFlag.White, 8, brake: .45f);
        Until(slow, () => slow.Flag == TrackFlag.DoubleYellow, 3, brake: .45f);
        Check(slow.Speed == 0 && slow.Damage == 0 && slow.YellowSector==slow.Sector, "stopped on track");
        Until(slow, () => slow.Flag == TrackFlag.Yellow, 5, brake: 1);
        Check(slow.Gear == -1, "wrong direction caution");
        Until(slow, () => slow.Flag == TrackFlag.Black, 7, brake: 1);
        Check(slow.PitRequested, "persistent wrong direction requires return");

        var limits = Start();
        Until(limits, () => limits.SectorTime > 0, 40);
        limits.AutoDrive = false;
        Until(limits, () => limits.Flag == TrackFlag.Yellow, 5, steer: -.55f, throttle: .1f);
        limits.AutoDrive = true;
        Until(limits, () => limits.Flag == TrackFlag.Green, 8);
        Until(limits, () => limits.Flag == TrackFlag.Warning, 2);
        Check(!limits.LapValid && limits.ImpactCount == 0, "track limits warning after clean recovery");
        Until(limits, () => limits.Flag == TrackFlag.None, 3);

        // The same pit wall at two approach angles distinguishes a rub from damage.
        HotLap PitWall(float steering)
        {
            var car = Start();
            car.AutoDrive = false;
            Until(car, () => car.ImpactCount > 0, 5, -layout.PitSide * steering, 1);
            Check(car.ImpactCount == 1 && car.ImpactSide * layout.PitSide < 0 && !car.LapValid &&
                !car.GreenLight, "wall caution replaces green pit light");
            car.AutoDrive = true;
            return car;
        }
        var scrape = PitWall(.1f);
        Check(scrape.Flag == TrackFlag.Yellow && scrape.ImpactSpeed is >= 1.6f and < 9 &&
            scrape.Damage == 0 && !scrape.PitRequested && scrape.ImpactWheel == -1, "glancing scrape");
        Until(scrape, () => scrape.Flag == TrackFlag.Green, 3);
        var repair = PitWall(.5f);
        Check(repair.Flag == TrackFlag.DoubleYellow && repair.ImpactSpeed is >= 9 and < 22 &&
            repair.Damage == 1 && repair.PitRequested, "damage requires repair");
        repair.BoardHit();
        Check(repair.Flag == TrackFlag.DoubleYellow, "board does not mask serious incident");
        Until(repair, () => repair.Flag == TrackFlag.Mechanical, 5);
        Until(repair, () => repair.Phase == "SERVICE", 180);
        Check(repair.Damage == 0 && repair.ImpactSpeed == 0 && repair.Flag == TrackFlag.None, "pit repair");
        Check(repair.LastService is { Reason:PitWork.Repair, Damage:1 } &&
            repair.LastService.Duration==PitService.RoutineSeconds(CarClass.Formula)+2,"damage adds workshop time");
        Until(repair, () => repair.Phase == "OUT LAP", (int)repair.LastService.Duration+1);
        Check(!repair.PitRequested && repair.Damage == 0 && repair.GreenLight, "rejoin after repair");

        // Drive straight through the first braking zone and hit the outside barrier.
        var crash = Start();
        Until(crash, () => crash.Lap == 2, 300);
        for (int i = 0; i < 317; ++i) crash.Step(Step, 0, 0, 0);
        crash.FinishLap();
        crash.AutoDrive = false;
        Until(crash, () => crash.Flag == TrackFlag.Yellow, 4, throttle: 1);
        Check(crash.Surface is Surface.Grass or Surface.Gravel && !crash.LapValid, "runoff yellow");
        Until(crash, () => crash.ImpactCount > 0, 3, throttle: 1);
        Check(crash.Flag == TrackFlag.DoubleYellow && crash.ImpactSpeed >= 55 && crash.Damage >= 3 &&
            crash.PitRequested && !crash.FinishRequested, "major impact overrides queued finish");
        Check(crash.FrontAeroLost && crash.RearAeroLost && crash.DownforceLoss>.5f &&
            crash.SuspensionBroken && !crash.MechanicalTrouble,"heavy impacts break suspension and aero without random faults");
        Check(crash.HasLostWheel && !crash.HasTornTyre && crash.Wheel(1) == WheelDamage.Detached &&
            crash.Wheel(3) == WheelDamage.Detached && crash.Wheel(0) == WheelDamage.Intact &&
            crash.Wheel(2) == WheelDamage.Intact && crash.ImpactWheel == 1 && crash.NeedsRecovery,
            "extreme oblique impact separates both right wheels");
        crash.AutoDrive = true;
        for (int i = 0; i < 240; ++i) crash.Step(Step, 0, 0, 0);
        Check(crash.Flag == TrackFlag.DoubleYellow, "local double yellow before red");
        Until(crash, () => crash.Flag == TrackFlag.Red, 2);
        for (int tick = 0; tick < 4 * 120; ++tick) crash.Step(Step, 0, 1, 0);
        Check(crash.RedStop && crash.Flag == TrackFlag.Red && crash.Speed == 0, "red held at rest before AI tow");
        Until(crash, () => crash.Phase == "SERVICE", 4);
        Check(!crash.NeedsRecovery && !crash.HasLostWheel && crash.Wheel(1) == WheelDamage.Intact &&
            !crash.SuspensionBroken && !crash.FrontPanelLost && !crash.RearPanelLost && crash.DownforceLoss==0 &&
            crash.Wheel(3) == WheelDamage.Intact &&
            crash.Surface == Surface.Pit && crash.Damage == 0, "AI towed to the box");

        // Compare identical loads across car classes, then change impact angle only.
        var formula = Vehicle.For(CarClass.Formula);
        var gt = Vehicle.For(CarClass.GT);
        var truck = Vehicle.For(CarClass.Truck);
        Check(formula.Impact(18, .8f).wheel == WheelDamage.Torn && gt.Impact(18, .8f).wheel == WheelDamage.Torn &&
            truck.Impact(18, .8f).wheel == WheelDamage.Intact, "truck protects its wheel better");
        Check(formula.Impact(42, .75f).wheel == WheelDamage.Detached && !gt.Impact(42, .75f).severe &&
            gt.Impact(44, .75f).severe && !truck.Impact(44, .75f).severe &&
            truck.Impact(46, 0).severe, "class-dependent severe impact");
        Check(formula.Impact(46, .75f).secondary == WheelDamage.Torn &&
            gt.Impact(46, .75f).secondary == WheelDamage.Intact, "second rim retained below detachment load");
        Check(formula.Impact(42, 0).wheel == WheelDamage.Torn && formula.Impact(42, 0).severe,
            "nose protects the wheel but cannot save a severely damaged car");

        // Keep the gallery's tyre and separation events on the same flank.
        var gallery = Start();
        Check(gallery.SetFirstLapTimed(false), "gallery uses the full preparation lap");
        Until(gallery, () => gallery.Lap == 2, 300);
        for (int tick = 0; tick < 560; ++tick) gallery.Step(Step, 0, 0, 0);
        gallery.AutoDrive = false;
        Until(gallery, () => gallery.NeedsRecovery, 4, throttle: 1);
        Check(gallery.HasLostWheel && gallery.HasTornTyre, $"gallery damage at {gallery.ImpactSpeed:F1} m/s");

        // Two fixed takeover points exercise different strike angles.
        // The extra aerodynamic grip also shortens the braking distance.
        HotLap Incident(int ticks,float brakingPoint)
        {
            var car = Start();
            Check(car.SetFirstLapTimed(false), "repeatable impact entry after preparation");
            Until(car, () => car.Lap == 2, 300);
            for (int i = 0; i < ticks; ++i) car.Step(Step, 0, 0, 0);
            car.AutoDrive = false;
            car.ExternalRecovery = true;
            for (int n = 0; n < 180 && car.ImpactCount == 0; ++n)
            {
                bool gas = car.LapTime < brakingPoint;
                for (int i = 0; i < 4 && car.ImpactCount == 0; ++i)
                    car.Step(Step, 0, gas ? 1 : 0, gas ? 0 : .93f);
            }
            Check(car.ImpactCount == 1 && car.ImpactSide > 0 && car.ImpactWheel == 1 &&
                car.Wheel(0) == WheelDamage.Intact && car.Wheel(2) == WheelDamage.Intact &&
                car.Wheel(3) == WheelDamage.Intact, $"isolated front-right hit ({ticks} ticks, " +
                $"speed {car.ImpactSpeed:F1}, side {car.ImpactSide:F2}, wheel {car.ImpactWheel}, secondary {car.Wheel(3)})");
            return car;
        }
        // Brake before the approach to the modular face for a repairable strike.
        var tear = Incident(490,4.75f);
        float tearSpeed = tear.ImpactSpeed;
        var heat=Incident(490,4.75f);
        Check(heat.FrontAeroLost && !heat.RearAeroLost && heat.CoolingDamaged && !heat.NeedsRecovery,
            "front damage compromises the radiator while the car can still return");
        void RunPower(int seconds,float power)
        {
            for(int i=0;i<120*seconds;i++) heat.UpdateCooling(Step,power,power);
        }
        RunPower(12,1);
        Check(heat.ThermalWarning && !heat.ThermalFailure && !heat.NeedsRecovery,"thermal warning before retirement");
        RunPower(20,.1f);
        Check(!heat.ThermalWarning && !heat.ThermalFailure,"lifting clears the warning");
        RunPower(26,1);
        Check(heat.ThermalFailure && heat.NeedsRecovery && heat.DriverRequestsHelp && !heat.LapValid &&
            heat.Flag==TrackFlag.DoubleYellow,"sustained overheating orders a stop");
        heat.ResetCar();
        Check(!heat.ThermalFailure && !heat.CoolingDamaged && !heat.ThermalWarning && !heat.FrontAeroLost,
            "cooling restored at reset");
        Check(tear.Wheel(1) == WheelDamage.Torn && tear.HasTornTyre && !tear.HasLostWheel &&
            !tear.NeedsRecovery && tear.PitRequested, "tyre stripped from rim");
        tear.AutoDrive = true;
        Until(tear, () => tear.Flag == TrackFlag.Mechanical, 12);
        Check(tear.TargetSpeed <= 16 && tear.Speed <= 22, "limp home on the rim");
        Until(tear, () => tear.Phase == "SERVICE", 260);
        Check(!tear.HasTornTyre && tear.Damage == 0 && tear.ImpactCount == 1 &&
            tear.Wheel(1) == WheelDamage.Intact, "rim repaired after driving to the pits");

        var tow = Incident(600,6.25f);
        Check(tow.NeedsRecovery && tow.HasLostWheel && tow.Phase == "STOPPING", "movie impact separates wheel");
        Until(tow, () => tow.Flag == TrackFlag.Red && tow.Speed == 0, 10, steer: 1, throttle: 1);
        var rest = tow.Position;
        for (int i = 0; i < 12 * 120; ++i)
        {
            tow.AutoDrive = i >= 2 * 120;
            tow.Step(Step, -1, 0, 1);
        }
        Check(tow.Flag == TrackFlag.Red && tow.Speed == 0 && tow.Phase == "STOPPED" && tow.Throttle == 0 && tow.Position == rest &&
            tow.NeedsRecovery && tow.HasLostWheel, "external tow blocks reverse and automatic repair");
        Console.WriteLine($"Race signals passed, torn {tearSpeed:F1} m/s, detached {tow.ImpactSpeed:F1} m/s, tow and repair.");
        tow.ResetCar();
        Check(tow.Damage == 0 && tow.ImpactSpeed == 0 && tow.ImpactSide == 0 && !tow.PitRequested &&
            tow.Flag == TrackFlag.None && tow.RedLights == 1 && !tow.NeedsRecovery && !tow.HasLostWheel &&
            !tow.HasTornTyre && tow.ImpactWheel == -1 && tow.ExternalRecovery, "reset after transport");

        var circuits = Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).ToArray();
        var classes = Enum.GetValues<CarClass>();
        foreach (var circuit in circuits)
        {
            var course = Geometry.Build(circuit);
            var reference = new RaceLine(circuit, course);
            var clearance=RecoveryPathChecks.CheckVenue(circuit,course);
            // #214. The randomized stunt rarely leaves the Clio this close to
            // the tyre wall. A Formula-sized overhang blocks the pickup here.
            if(circuit.Name=="Briarfall Park")
                RecoveryPathChecks.CheckPickup(circuit,course,clearance,
                    new(422.15308f,67.59084f),new(-.42006978f,-.90749186f),CarClass.ClioCup);
            foreach (var car in classes) CheckStunt(circuit, course, reference, car,clearance);
        }
        Console.WriteLine($"Forced crashes, red-flag stops, cancellation and record preservation passed on {circuits.Length} circuits × {classes.Length} classes.");
    }
}

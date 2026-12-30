using TrackLab;

static class MechanicalChecks
{
    const float Step = 1f / 120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception($"Mechanical: {scenario}");
    }

    static void Until(HotLap race, Func<bool> test, int seconds, float brake = 0)
    {
        for (int i = 0; i < 120 * seconds && !test(); ++i) race.Step(Step, 0, 0, brake);
        Check(test(), $"timeout after {seconds} s: {race.Phase}, lap {race.Lap}, {race.Speed:F1} m/s");
    }

    public static void Run()
    {
        float Loss(CarClass type)
        {
            Vehicle car=Vehicle.For(type);
            float fast=.82f*car.TopSpeed;
            var clean=default(AeroDamage);
            var nose=clean.Strike(type,20,false);
            var tail=clean.Strike(type,25,true);
            var both=nose.Strike(type,25,true);
            Check(!clean.Strike(type,8,false).Front && nose.Front && !nose.Rear && tail.Rear && !tail.Front &&
                both.Front && both.Rear && both.Grip(car,0)==car.Grip,$"{type} localised impact and static grip");
            if(type is CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck)
                Check(both.Loss==0 && both.CornerSpeed(car,fast)==fast,"body panels carry no truck downforce");
            else
                Check(both.Grip(car,fast)<nose.Grip(car,fast) && nose.Grip(car,fast)<car.GripAt(fast) &&
                    nose.FrontBias(car,fast,.5f)<0 && tail.FrontBias(car,fast,.5f)>0 &&
                    both.CornerSpeed(car,fast)<nose.CornerSpeed(car,fast) && nose.CornerSpeed(car,fast)<fast,
                    $"{type} loss changes grip, balance and corner speed");
            return 1-both.CornerSpeed(car,fast)/fast;
        }
        var losses=Enum.GetValues<CarClass>().ToDictionary(type=>type,Loss);
        Check(losses[CarClass.Formula]>losses[CarClass.GT] && losses[CarClass.GT]>losses[CarClass.M2CS] &&
            losses[CarClass.M2CS]>losses[CarClass.ClioCup] && losses[CarClass.ClioCup]>losses[CarClass.Truck],
            "higher-downforce classes lose more speed");
        Check(Enumerable.Range(0, 100).Count(HotLap.AskForService) == 72, "driveable incident probability");
        var track = Examples.All().Single(t => t.Name == "Circuit Zolder");
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        HotLap.CheckWheelDamage(track,layout,line);
        RecoveryPathChecks.CheckHairpin();
        foreach (var car in Enum.GetValues<CarClass>())
        {
            var race = new HotLap(track, layout, line, car, RunPlan.Push) { ExternalRecovery = true };
            Until(race, () => race.LapTime > 0, 60);
            race.AddKerbStress(2, 0);
            Check(!race.MechanicalTrouble && race.MechanicalRisk == 0 && race.DamageEvent == 0 &&
                  !race.ParkForRecovery(), "disabled means no additional faults");

            race.MechanicalTrouble = true;
            Until(race, () => race.Lap == 5 || race.PitRequested, 950);
            Check(race.Lap == 5 && race.MechanicalRisk is > 0 and < 1, $"{car} kerb risk {race.MechanicalRisk}");
            Check(race.CoolantTempC<=100 && !race.ThermalWarning && !race.CoolingDamaged && !race.ThermalFailure,
                $"{car} healthy cooling on push laps");
            Console.WriteLine($"{car} at Zolder, three clean timed laps, kerb risk {race.MechanicalRisk:P1}.");
            int events = race.DamageEvent;
            float best = race.BestLap;
            // Deliver the last increment separately so the fault type and
            // wheel are deterministic even if the driver changes its line.
            float top = Vehicle.For(car).TopSpeed;
            Until(race, () => race.Speed < top * .65f && race.Slip < .3f && Math.Abs(race.LateralG) < 1.5f, 90);
            race.AddKerbStress(2, 0);
            race.Step(Step, 0, 0, 0);
            Check(race.KerbFailure && race.SuspensionWheel == 0 && !race.SuspensionBroken &&
                race.Flag == TrackFlag.Mechanical && race.PitRequested && race.DamageEvent == events + 1,
                "driveable fault requests repairs");
            bool requested = race.DriverRequestsHelp;
            for (int tick = 0; tick < 120; ++tick) race.Step(Step, 0, 0, 0);
            Check(race.DriverRequestsHelp == requested && race.DamageEvent == events + 1, "one request per incident");
            Check(race.ParkForRecovery() && race.ParkedByEngineer && !race.ParkForRecovery() &&
                  race.NeedsRecovery, "engineer calls the flatbed once");
            Until(race, () => race.Flag == TrackFlag.Red && race.Speed == 0, 20);
            race.ResetCar();
            Check(race.BestLap == best && race.SuspensionWheel == -1 && race.MechanicalRisk == 0 &&
                !race.DriverRequestsHelp && !race.ParkedByEngineer && !race.NeedsRecovery, "repaired and records intact");

            Until(race, () => race.Speed > top * .78f && race.Slip < .4f, 650);
            race.AddKerbStress(2, 1);
            Check(race.SuspensionWheel == 1 && race.SuspensionBroken && race.DriverRequestsHelp &&
                race.NeedsRecovery, "broken suspension requires assistance");
            Until(race, () => race.Flag == TrackFlag.Red && race.Speed == 0, 20);
            race.ResetCar();
            Until(race, () => race.Speed > 30, 180);
            race.AutoDrive = false;
            Until(race, () => race.Slip > .45f, 5, 1);
            race.AddKerbStress(2, 1);
            int drivenRight=car==CarClass.ClioCup?1:3;
            Check(race.HasTornTyre && race.Wheel(drivenRight) == WheelDamage.Torn && race.SuspensionWheel == -1 &&
                 race.PitRequested, "sliding on kerbs tears a tyre");
            race.ResetCar();
            Check(race.TryStageCrash(), "can stage a crash after a puncture");
            for (int tick = 0; tick < 120 * 4 && race.StagingCrash; ++tick) race.StepCrash(Step);
            Check(race.NeedsRecovery && race.SuspensionBroken && race.MechanicalRisk > 0 && !race.KerbFailure &&
                race.DriverRequestsHelp, "severe wall impact loads suspension, mandatory radio");
        }
    }
}

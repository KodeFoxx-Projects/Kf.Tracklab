using TrackLab;
using V = System.Numerics.Vector2;

static class BankChecks
{
    const float Step = 1f/120;
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Banking: " + scenario);
    }

    static Circuit Loop(float bank)
    {
        return new Circuit
        {
            Width=16, Closed=true, PitSide=-1, PitSegment=0,
            Points=[new(-320,125,110,Banking:bank),new(320,125,110,Banking:bank),
                    new(320,-125,110,Banking:bank),new(-320,-125,110,Banking:bank)]
        };
    }

    static float Lap(CarClass type, float bank)
    {
        var track=Loop(bank);
        var layout=Geometry.Build(track);
        var race=new HotLap(track,layout,new RaceLine(track,layout),type,RunPlan.Push);
        Check(race.Banking==0,"level bay");
        for (int i=0;i<120*850 && race.Lap<4;i++)
        {
            race.Step(Step,0,0,0);
            Check(race.LapValid && race.Damage==0 && float.IsFinite(race.LateralG),
                $"{type} bank {bank}, {race.Phase} at {race.Progress:F0} m");
        }
        Check(race.BestLap>0,"timed result");
        return race.BestLap;
    }

    public static void Run()
    {
        // On the same left-turning circuit, roll in, keep flat and roll out.
        foreach (var type in Enum.GetValues<CarClass>())
        {
            float inward=Lap(type,-9), flat=Lap(type,0), outward=Lap(type,9);
            Console.WriteLine($"{type} banked / flat / adverse lap {inward:F2} / {flat:F2} / {outward:F2} s");
            Check(inward<flat && flat<outward,"signed AI pace");
        }

        // Make a straight cross-slope to isolate gravity from curvature.
        // At low speed a level steering wheel holds its line, but the
        // driver is supported by a lateral force up the slope.
        foreach (float bank in new[]{-14f,14f})
        {
            var track=Loop(0);
            var road=Geometry.Build(track).Road.Select(s=>s with { Banking=bank }).ToArray();
            var layout=new Layout { Road=road, StartDistance=150 };
            var race=new HotLap(track,layout,new RaceLine(track,layout),CarClass.GT,RunPlan.Push) { AutoDrive=false };
            race.Step(Step,0,.2f,0);
            float lateral=-MathF.Sin(bank*MathF.PI/180);
            Check(Math.Abs(race.LateralG-lateral)<.001f && Math.Abs(race.Grade)<.001f,"bank projects lateral gravity");
            for(int i=0;i<150;i++) race.Step(Step,Math.Sign(bank)*.5f,.5f,0);
            Check(race.Grade<0,"nose aimed downhill");
        }
    }
}

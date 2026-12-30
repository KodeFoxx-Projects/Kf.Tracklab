using TrackLab;

internal static class CupClassChecks
{
    const float Step=1f/120;

    static void Check(bool ok,string context)
    {
        if(!ok) throw new Exception("Cup classes · "+context);
    }

    public static void Run()
    {
        Check((int)CarClass.Formula==0 && (int)CarClass.GT==1 && (int)CarClass.Truck==2 &&
            (int)CarClass.ClioCup==3 && (int)CarClass.M2CS==4 && (int)CarClass.MonsterTruck==5 &&
            (int)CarClass.StadiumTruck==6 && (int)CarClass.FunCup==7,"preserve saved class IDs");
        var clio=Vehicle.For(CarClass.ClioCup);
        var bmw=Vehicle.For(CarClass.M2CS);
        var gt=Vehicle.For(CarClass.GT);
        Check(clio is {Power:149000,Gears:5,FrontDrive:true} && bmw is {Power:268000,Gears:7,FrontDrive:false} &&
            Vehicle.For(CarClass.FunCup) is {Mass:740,Power:97000,Gears:5,FrontDrive:false,AllWheelDrive:false},
            "engine and gearbox choices");
        Check(clio.Patch(Surface.Kerb).grip>bmw.Patch(Surface.Kerb).grip &&
            bmw.Patch(Surface.Kerb).grip>gt.Patch(Surface.Kerb).grip &&
            clio.Patch(Surface.Kerb).drag<gt.Patch(Surface.Kerb).drag &&
            clio.Patch(Surface.Gravel)==gt.Patch(Surface.Gravel),"suspension compliance only helps on kerbs");
        Check(clio.GripAt(50)<bmw.GripAt(50) && bmw.GripAt(50)<gt.GripAt(50),"high-speed cornering order");
        var track=new Circuit
        {
            Closed=true,Width=16,Points=[new(0,0,45),new(900,0,45),new(900,300,45),new(0,300,45)]
        };
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        HotLap New(CarClass car)=>new(track,layout,line,car,RunPlan.Push);
        var hatch=New(CarClass.ClioCup);
        var coupe=New(CarClass.M2CS);
        Check(hatch.ConfigureTyres(TyreCompound.Soft,0) && coupe.Compound==TyreCompound.Hard &&
            coupe.ConfigureTyres(TyreCompound.Wet,1) && hatch.Compound==TyreCompound.Soft && hatch.Wetness==0 &&
            !coupe.QueueTyres(TyreCompound.Intermediate) && !hatch.QueueTyres(TyreCompound.Standard),
            "separate garage choices and wet grip");
        HotLap Accelerate(CarClass car)
        {
            var race=New(car);
            race.RollingStart(new(layout.Road.Select(sample=>sample.Position).ToArray(),line.Speeds),180,22);
            race.AutoDrive=false;
            for(int i=0;i<240;i++) race.Step(Step,0,1,0);
            Check(race.Surface==Surface.Asphalt && race.Speed>22,"straight exit "+car);
            return race;
        }
        hatch=Accelerate(CarClass.ClioCup);
        coupe=Accelerate(CarClass.M2CS);
        var fun=Accelerate(CarClass.FunCup);
        Check(hatch.FrontUtilisation>hatch.RearUtilisation && hatch.FrontTyreTemp>hatch.RearTyreTemp &&
            fun.RearUtilisation>fun.FrontUtilisation && fun.RearTyreTemp>fun.FrontTyreTemp &&
            coupe.RearUtilisation>coupe.FrontUtilisation && coupe.RearTyreTemp>coupe.FrontTyreTemp,
            "power and heat follow the driven axle");
        Check(coupe.Speed>hatch.Speed+1,"relative two-second acceleration");
        Console.WriteLine($"Cup class defaults, kerbs, power and temperature passed · 2 s exit Clio {hatch.Speed*3.6:F1}, M2 {coupe.Speed*3.6:F1}, Fun Cup {fun.Speed*3.6:F1} km/h.");
    }
}

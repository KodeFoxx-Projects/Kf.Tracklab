using V=System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    internal static void CheckWheelPatches()
    {
        const float dt=1f/120;
        var track=new Circuit { Width=16,Closed=true,
            Points=[new(0,0,120),new(1800,0,120),new(1800,650,120),new(0,650,120)] };
        var layout=Geometry.Build(track);
        var guide=new RaceLine(track,layout);
        var centre=layout.Road.Select(s=>s.Position).ToArray();
        static void Check(bool success,string detail)
        {
            if(!success) throw new Exception("Wheel patch · "+detail);
        }
        foreach(var type in Enum.GetValues<CarClass>())
        {
            HotLap Start(bool wet=false,float speed=36)
            {
                var race=new HotLap(track,layout,guide,type,RunPlan.Push);
                if(wet) Check(race.ConfigureTyres(TyreCompound.Wet,1),"wet launch");
                race.RollingStart(new(centre,guide.Speeds),420,speed);
                race.AutoDrive=false;
                return race;
            }
            float Stop(bool wet)
            {
                var race=Start(wet);
                var from=race.Position;
                float peak=0;
                for(int i=0;i<120*12 && race.Speed>0;i++)
                {
                    race.Step(dt,0,0,.7f);
                    foreach(var patch in race._patches)
                    {
                        Check(patch.Load>0 && patch.Surface==Surface.Asphalt && patch.Water is >=0 and <=1,
                            type+" patch surface");
                        peak=Math.Max(peak,patch.Scrub);
                    }
                }
                Check(race.Speed==0 && race.Tyres.Scrub==0,type+" stop");
                if(!wet) Check(peak<.24f,type+" controlled brake left rubber "+peak);
                return V.Distance(from,race.Position);
            }
            float dry=Stop(false),wet=Stop(true);
            Check(wet>dry,type+" wet stop distance");
            // Match the pedal input but change the amount of grip available
            // to slow the car. A pedal-based pitch model fails both checks.
            static float Hold(HotLap car,float steer,float gas,float brake,int ticks)
            {
                for(int i=0;i<ticks;i++) car.Step(dt,steer,gas,brake);
                return car.FrontLoadShare;
            }
            float neutral=Vehicle.Balance(type).front;
            Check(Math.Abs(Hold(Start(speed:0),0,0,.4f,60)-neutral)<.001f,type+" brake at rest");
            float straight=Hold(Start(),0,0,1,42);
            var combined=Start();
            float full=Hold(combined,.85f,0,1,42);
            Check(straight>full+.01f && full>neutral,type+" saturated brake and turn");
            var lighter=Start();
            Check(Hold(lighter,.85f,0,.2f,42)<full && lighter.LateralG>combined.LateralG,type+" brake trade-off");
            var entry=Start();
            float hard=Hold(entry,.55f,0,.9f,24),trail=Hold(entry,.55f,0,.2f,18);
            float coast=Hold(entry,.55f,0,0,22),feed=Hold(entry,.55f,.15f,0,24);
            Check(hard>trail && trail>coast && coast>feed,type+" progressive release");
            var driven=Start();
            Check(Hold(driven,0,.5f,0,42)<neutral &&
                (driven._car.AllWheelDrive ? driven.FrontUtilisation>0 && driven.RearUtilisation>0 &&
                    Math.Abs(driven.FrontUtilisation-driven.RearUtilisation)<.01f :
                    driven._car.FrontDrive ? driven.FrontUtilisation>driven.RearUtilisation :
                    driven.RearUtilisation>driven.FrontUtilisation),type+" driven axle");
            Console.WriteLine($"Front share {type} · straight {straight:P2} · combined {full:P2} · entry {hard:P2} → {trail:P2} → {coast:P2} → {feed:P2}");
            if(type!=CarClass.Truck)
                Check(combined.BrakeTemperature==0 && combined.SprayWater==0 && !combined.SprayLow &&
                    !combined.Spraying && combined.BrakeEfficiency==1,type+" truck cooling must stay off");
            else
            {
                var parked=Start(speed:0);
                parked.BrakeTemperature=500;
                Hold(parked,0,0,.4f,60);
                var coastDown=Start();
                coastDown.BrakeTemperature=500;
                Hold(coastDown,0,0,0,60);
                Check(parked.SprayWater==200 && coastDown.SprayWater==200 &&
                    coastDown.BrakeTemperature<parked.BrakeTemperature && parked.BrakeTemperature<500,
                    "stationary brake, overrun and airflow");
                // Repeat the same stop with fresh tyres and a fixed airflow
                // interval. Carry only the disc heat and tank between runs.
                float RepeatedStop(float water)
                {
                    float heat=25,metres=0;
                    for(int i=0;i<12;i++)
                    {
                        var run=Start(speed:160/3.6f);
                        run.BrakeTemperature=heat;
                        run.SprayWater=water;
                        var start=run.Position;
                        for(int t=0;t<1200 && run.Speed>60/3.6f;t++) run.Step(dt,0,0,.86f);
                        metres=V.Distance(start,run.Position);
                        Check(run.Speed<=60/3.6f && run.SprayWater>=0,"truck stop");
                        if(i==11) Console.WriteLine($"Truck stop 12 · {run.SprayWater:F1} L · {run.BrakeTemperature:F1} °C · {run.BrakeEfficiency:P1} · {metres:F2} m");
                        run._velocity=30;
                        for(int t=0;t<12*120;t++) run.UpdateTruckBrakes(dt,0);
                        heat=run.BrakeTemperature;
                        water=run.SprayWater;
                    }
                    return metres;
                }
                Check(RepeatedStop(200)+5<RepeatedStop(0),"brake fade without spray");
            }
            // The right tyres follow the painted line. The front brake
            // demand reaches saturation there before the unloaded rear.
            var painted=Start();
            painted.Position+=SurfaceMap.Right(painted.Forward)*(track.Width*.5f-.35f-painted._car.HalfTrack);
            painted.RefreshContacts();
            int lockTicks=0;
            for(int i=0;i<120*3 && painted.Speed>6;i++)
            {
                painted.Step(dt,0,0,.91f);
                if(!painted.Patch(1).Locked) continue;
                Check(painted.Patch(1).Surface==Surface.WhiteLine &&
                    painted._patches.Count(w=>w.Locked)==1,type+" wrong contact locked");
                lockTicks++;
                if(lockTicks==5) break;
            }
            Check(lockTicks==5,type+" no single lock on split surface");
            // Live crash planning tries several trajectories before the
            // next physics step. None may rotate or unlock a real wheel.
            var contact=painted.Patch(1);
            double distance=painted.WheelTravel(1);
            painted.TryMissedTurn(0,360,1);
            Check(painted.Patch(1)==contact && painted.WheelTravel(1)==distance,type+" prediction changed a wheel");
            for(int i=0;i<36;i++) painted.Step(dt,0,0,0);
            Check(painted.Tyres.Scrub<.1f && painted._patches.All(w=>!w.Locked),type+" brake release");
            var slide=Start();
            float loadShift=0,peakSlip=0;
            for(int i=0;i<80;i++)
            {
                slide.Step(dt,1,0,.44f);
                loadShift=Math.Max(loadShift,slide.Patch(0).Load-slide.Patch(1).Load);
                peakSlip=Math.Max(peakSlip,slide.Tyres.Scrub);
            }
            Check(loadShift>0 && peakSlip>.24f && slide.YawRate>0,type+" loaded lateral slide");
            for(int i=0;i<16;i++) slide.Step(dt,-1,0,0);
            Check(slide.Steering<0,type+" countersteer");
            for(int i=0;i<120;i++) slide.Step(dt,0,0,0);
            Check(slide.Tyres.Scrub<.1f && slide.Damage==0,type+" traction recovery");
            Console.WriteLine($"Patch {type} · dry {dry:F2} m · wet {wet:F2} m · left load shift {loadShift:F0} N · peak scrub {peakSlip:F2}");
        }
    }
}

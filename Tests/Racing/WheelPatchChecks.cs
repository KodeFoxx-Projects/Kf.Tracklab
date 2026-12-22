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
            HotLap Start(bool wet=false)
            {
                var race=new HotLap(track,layout,guide,type,RunPlan.Push);
                if(wet) Check(race.ConfigureTyres(TyreCompound.Wet,1),"wet launch");
                race.RollingStart(new(centre,guide.Speeds),420,36);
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
            // The right tyres follow the painted line. The front brake
            // demand reaches saturation there before the unloaded rear.
            var painted=Start();
            painted.Position+=SurfaceMap.Right(painted.Forward)*(track.Width*.5f-.35f-.84f*painted._car.HalfWidth);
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

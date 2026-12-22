using TrackLab;

// Compare a GT on wets with the identical rain reservoir without traffic.
// Sample 45 m beyond the timing line on every pass and retain the first
// pass's deepest tyre displacement as a fixed lateral witness.
static class RainLapChecks
{
    internal static void Run()
    {
        const float dt=1f/120;
        foreach(var c in Examples.All().Where(c=>c.Name is "Circuit Zolder" or "Spa-Francorchamps" or "Highbank Oval")
            .Concat(Antwerp.Create()))
        {
            var layout=Geometry.Build(c);
            var line=new RaceLine(c,layout);
            var driver=new HotLap(c,layout,line,CarClass.GT,RunPlan.LongRun){AutoDrive=false,MechanicalTrouble=false};
            void Check(bool ok,string detail)
            {
                if(!ok) throw new Exception($"Rain cycle {c.Name} {detail}");
            }
            Check(driver.ConfigureTyres(TyreCompound.Wet,0) && driver.TrackWetness==0,"dry start");
            var control=new WetTrack(layout,c.Width*.5f,0);
            float rain=1,sun=0;
            driver.SetRain(rain,sun);
            float d=layout.StartDistance+45,offset=0,clearing=0;
            int captured=0;
            for(int i=0;i<120*1800 && captured<5;i++)
            {
                if(i==120*60)
                {
                    Check(driver.TrackWetness==1 && driver.WaterAt(d,0)==control.Sample(d,0),"downpour");
                    driver.AutoDrive=true;
                }
                driver.Step(dt,0,0,0);
                control.Advance(dt,rain,sun);
                if(driver.Lap<=captured || driver.Progress<45) continue;
                captured++;
                Check(driver.Lap==captured && driver.Progress<46 && driver.LapValid &&
                    driver.ImpactCount==0 && !driver.PitRequested,"valid crossing");
                if(captured==1)
                {
                    float best=0;
                    for(float x=-c.Width*.5f;x<=c.Width*.5f;x+=.05f)
                    {
                        float delta=control.Sample(d,x)-driver.WaterAt(d,x);
                        if(delta>best) { best=delta;offset=x; }
                    }
                    Check(best>.02f,"traffic displacement");
                }
                float on=driver.WaterAt(d,offset),untouched=control.Sample(d,offset);
                float opposite=offset>0 ? -c.Width*.48f : c.Width*.48f;
                Check(driver.TrackWetness==control.Level && on<=untouched &&
                    driver.WaterAt(d,opposite)==control.Sample(d,opposite),"local water only");
                float Grip(float depth)=>TyreSetup.Select(CarClass.GT,TyreCompound.Wet,depth).Grip;
                if(captured==3)
                {
                    clearing=on;
                    Check(driver.TrackWetness<1,"clearing");
                }
                if(captured>=4) Check(driver.TrackWetness==1 && on>clearing,"rain returned");
                Console.WriteLine($"RAIN {c.Name} crossing={captured} bulk={driver.TrackWetness:F3} "+
                    $"offset={offset:F2} water={on:F3}/{untouched:F3} grip={Grip(on):F3}/{Grip(untouched):F3}");
                if(captured==2) { rain=0;sun=.35f;driver.SetRain(rain,sun); }
                if(captured==3) { rain=1;sun=0;driver.SetRain(rain,sun); }
            }
            Check(captured==5 && driver.Damage==0 && driver.Compound==TyreCompound.Wet,"completion");
        }
    }
}

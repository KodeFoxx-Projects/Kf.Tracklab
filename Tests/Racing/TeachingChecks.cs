using TrackLab;
using System.Text.Json;
using V=System.Numerics.Vector2;

static class TeachingChecks
{
    const float Dt=1f/120;
    static void Check(bool ok,string detail)
    {
        if (!ok) throw new Exception("Driving lesson: "+detail);
    }

    public static void Trials()
    {
        int accepted=0;
        foreach (var track in Examples.All())
        {
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            foreach(var car in Enum.GetValues<CarClass>())
            {
                var test=LineTrials.Evaluate(track,layout,line,car);
                Console.WriteLine($"{track.Name} {car}: {test.Baseline:F3} vs {test.Trial:F3}, {string.Join(", ",test.Choices)}");
                if (test.Choices.Count==0) continue;
                accepted++;
                Check(test.Trial+.02f<test.Baseline,"accepted slower line");
                var driver=new HotLap(track,layout,line,car,RunPlan.Push);
                foreach(var choice in test.Choices) driver.UseLine(choice.Key,choice.Value);
                var memory=driver.ExportLearning();
                for(int i=0;i<memory.Length;i+=2) {memory[i]=.09f;memory[i+1]=1;}
                driver.LoadLearning(memory);
                for(int i=0;i<120*1100 && driver.Lap<5;i++)
                {
                    driver.Step(Dt,0,0,0);
                    Check(driver.LapValid && driver.Damage==0 && driver.Tyres is {Grass:0,Gravel:0,Kerb:<=.5f},
                        $"{track.Name} {car} track limits after learning, {driver.Progress:F1} m");
                }
                Check(driver.Lap==5 && driver.LastCrossingTimed,"learned stint");
            }
        }
        Check(accepted>0,"all proposed paths rejected");
        Console.WriteLine($"Faster verified plans for {accepted} car/circuit pairs.");
    }

    public static void Run()
    {
        var track=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        var race=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
        var original=race.PlannedTrajectory();
        int knot=5;
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        var coach=new LineCoach(layout,track.Width,knot);
        CornerLesson? saved=null;
        coach.Changed+=(k,lesson,_)=>{ saved=lesson; race.UseDemonstration(k,lesson); };
        void Pass(bool ai,float pace,bool clean=true,bool swap=false,float approach=0)
        {
            // Same approach velocity, faster or slower through the apex.
            float d=-reach-1;
            while(d<reach+2)
            {
                float bend=Math.Max(0,1-d*d/(reach*reach));
                float v=40+pace*bend+approach;
                coach.Sample((apex+d+layout.Length)%layout.Length,ai?0:1.9f*bend,v,ai || swap && d>0,Dt);
                d+=v*Dt;
            }
            coach.FinishDrill(clean,!ai);
        }
        Pass(true,0);
        Check(saved is {Reference:not null,Human:null},"AI reference recorded");
        Pass(false,3,false); Pass(false,3,swap:true); Pass(false,-1);
        Check(saved is {Active:false,Human:null},"invalid, mixed and slower attempts rejected");
        Pass(false,3);
        Check(saved is {Active:true,Gain:>.02f},"faster clean turn taught");
        var improved=race.PlannedTrajectory();
        Check(!original.Line.SequenceEqual(improved.Line) && !original.Speeds.SequenceEqual(improved.Speeds),
            "trajectory and braking changed");
        Check(improved.Line[0]==improved.Line[^1],"continuous loop");
        for(int i=0;i<layout.Road.Length;i++)
        {
            var road=layout.Road[i];
            Check(V.Distance(improved.Line[i],road.Position)<=track.Width*.5f,"taught line inside road");
            if (Math.Abs(MathF.IEEERemainder(road.Distance-apex,layout.Length))>reach)
                Check(original.Line[i]==improved.Line[i],"unrelated straight changed");
        }
        var restored=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(saved))!;
        Check(coach.Restore(knot,restored) && !coach.Restore(knot+1,restored),"round trip and wrong turn");
        Check(!coach.Restore(knot,restored with { Human=restored.Human! with {Offsets=[float.NaN]} }),"damaged trace");
        Pass(true,-4);
        Pass(true,-4);
        Check(saved!.Active && saved.Regressions==0,"preset drill cannot undo an unused demonstration");
        void OpenSession()
        {
            coach=new LineCoach(layout,track.Width);
            saved=null;
            coach.Changed+=(k,lesson,_)=>{
                if(k!=knot) return;
                saved=lesson;
                race.UseDemonstration(k,lesson);
            };
        }
        OpenSession();
        Check(coach.Restore(knot,restored),"restore in live session");
        Pass(true,-4);
        Check(saved!.Active,"premature rollback");
        Pass(true,-4);
        Check(!saved.Active && original.Line.SequenceEqual(race.PlannedTrajectory().Line),"revert slower AI");
        OpenSession();
        Pass(true,0);
        Pass(false,1,approach:4);
        coach.FinishLap(false);
        Check(saved is {Human:null},"assisted lap cannot credit an unmatched approach");
        Pass(false,1,approach:4);
        coach.FinishLap(true);
        Check(saved is {Active:true,LapWin:true},"faster full lap credits linked exits");
        OpenSession();
        Pass(false,1,approach:4);
        coach.FinishLap(true);
        Check(saved is {Active:false,LapWin:true},"pending winning lap");
        Pass(true,0);
        Check(saved is {Active:true},"AI comparison after manual lap");
        for(int i=0;i<2;i++)
        {
            coach.Sample(apex-reach-.1f,0,40,true,Dt);
            coach.Sample(apex-reach+.2f,0,40,true,Dt);
            coach.Break(failedLine:true);
        }
        Check(saved is {Active:false,Regressions:2},"revert failed AI attempts");
        Console.WriteLine($"Human gain {restored.Gain:F3} s · braking, persistence, rejection and rollback passed.");

        var test=new HotLap(track,layout,line,CarClass.GT,RunPlan.Push){AutoDrive=false};
        for(int i=0;i<180;i++) test.Step(Dt,0,1,0);
        float drive=test.FrontLoadShare;
        Check(test.RearUtilisation>test.FrontUtilisation,"driven rear axle");
        for(int i=0;i<12;i++) test.Step(Dt,.7f,0,.7f);
        Check(test.FrontLoadShare>drive+.10f && test.YawRate>0,"braking transfers load and turns car");
        test.ResetCar();
        Check(test.YawRate==0 && test.FrontLoadShare==Vehicle.Balance(CarClass.GT).front,"neutral on reset");
    }
}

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

    // An invalid lap still has independently measurable corners. Replay
    // through the production eligibility filter, not just LineCoach.Sample.
    static void InterruptedLap(Circuit track,Layout layout,RaceLine line,bool mistakeFirst)
    {
        var car=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
        var baseline=car.PlannedTrajectory();
        var coach=new LineCoach(layout,track.Width);
        var lessons=new Dictionary<int,CornerLesson>();
        coach.Changed+=(k,lesson,_)=>{
            lessons[k]=lesson;
            car.UseDemonstration(k,lesson);
        };
        void Cross(int knot,bool ai=false,bool mistake=false,bool handBack=false)
        {
            float reach=LineCoach.Reach(layout,knot);
            float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
            for(float d=-reach-1;d<reach+1;)
            {
                float bend=Math.Max(0,1-d*d/(reach*reach));
                float speed=ai?40:40+4*bend;
                bool automatic=ai || handBack && d>=0;
                car.ReplayTeachingSample(apex+d,automatic?0:1.9f*bend,speed,automatic,mistake && Math.Abs(d)<2);
                car.RecordLine(coach,Dt);
                d+=speed*Dt;
            }
        }
        // Establish comparable AI references on three separate Zolder bends.
        for(int k=2;k<=4;k++) Cross(k,ai:true);
        coach.FinishLap(false);
        Check(Enumerable.Range(2,3).All(k=>lessons.GetValueOrDefault(k)?.Reference!=null),"AI lap references");
        Cross(2,mistake:mistakeFirst);
        Cross(3,mistake:!mistakeFirst);
        Cross(4,handBack:true);
        coach.FinishLap(false);
        var (winner,excursion)=mistakeFirst?(3,2):(2,3);
        Check(!car.LapValid && car.AutoDrive && car.BestLap==0,"handoff did not repair the invalid lap");
        Check(lessons[winner] is {Active:true,LapWin:false,Gain:>.02f},
            mistakeFirst?"later clean corner on an invalid lap":"earlier clean corner survived a later mistake");
        Check(lessons[excursion].Human==null && lessons[4].Human==null,
            "neither the excursion nor the mixed-driver corner taught a line");
        Check(car.DemonstrationCount==1 && !baseline.Line.SequenceEqual(car.DrivingLine),
            "AI uses the one complete human demonstration after handback");
        Check(lessons[winner].Regressions==0,"handoff was not a failed AI attempt");
    }

    static void CheckPrivateDriver(Circuit track,Layout layout,RaceLine line)
    {
        var race=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Qualifying);
        Check(race.ConfigureTyres(TyreCompound.Soft,0),"private driver setup");
        var snapshot=race.SnapshotForTrials();
        var coach=new LineCoach(layout,track.Width);
        var pass=new CornerPass(12,40,40,new float[CornerPass.Steps+1],
            Enumerable.Repeat(40f,CornerPass.Steps+1).ToArray());
        var pending=new CornerLesson(Human:pass);
        Check(coach.Restore(5,pending),"pending line restored");
        var results=LineTrials.VerifyPending(track,layout,line,snapshot,coach.Pending());
        Check(results.Count==1 && results[0].LapGain==0 && race.Lap==0 && race.BestLap==0 &&
            race.DemonstrationCount==0 && race.ExportLearning().SequenceEqual(snapshot.Pace),
            "simulated reference leaves live records and memory alone");
        var match=results.Single();
        coach.ApplyTrial(match);
        Check(coach.PendingCount==0 && coach.Lesson(5) is {Simulated:true,Active:false},"slow line compared");
        var quick=new CornerLesson(Human:match.Reference with { Seconds=match.Reference.Seconds-.2f });
        coach.Restore(5,quick);
        coach.ApplyTrial(match);
        Check(coach.PendingCount==1,"discard stale private result");
        coach.ApplyTrial(match with {Original=quick});
        Check(!coach.Learned(5),"fast human split with no lap gain");
        coach.Restore(5,quick);
        coach.ApplyTrial(match with {Original=quick,LapGain=.03f});
        Check(coach.Learned(5) && coach.Lesson(5)!.Simulated,"verified lap gain");
        Console.WriteLine("Private reference, gain, rejection and stale result checks passed.");
    }

    public static void Run()
    {
        var track=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        InterruptedLap(track,layout,line,false);
        InterruptedLap(track,layout,line,true);
        CheckPrivateDriver(track,layout,line);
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

namespace TrackLab
{
    // Test assembly only. Hold the lap-invalid flag after leaving the road,
    // just as HotLap.Step does until the next start/finish crossing.
    public sealed partial class HotLap
    {
        internal void ReplayTeachingSample(float distance,float offset,float speed,bool ai,bool off)
        {
            _state=State.Running;
            FlyingLap=true;
            AutoDrive=ai;
            _velocity=speed;
            Forward=_layout.Road[SurfaceMap.Interval(_layout.Road,distance)].Tangent;
            Position=SurfaceMap.AtDistance(_layout.Road,distance)+SurfaceMap.Right(Forward)*(off?_halfWidth+3:offset);
            RefreshContacts();
            if(off) LapValid=false;
        }
    }
}

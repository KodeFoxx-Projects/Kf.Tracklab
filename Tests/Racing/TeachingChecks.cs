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

    // A long pit straight, a sweeper and a linked change of direction.
    // Return a fresh custom layout without a venue ID or saved practice lines.
    internal static Circuit Foundry() => new()
    {
        Name="Foundry Circuit", Closed=true, Width=16, PitSegment=0,
        Points=[new(-380,220,72),new(350,220,100),new(350,-180,55),new(95,-180,36),
            new(25,-60,60),new(-185,-60,75),new(-380,-240,53)]
    };

    public static void Trials()
    {
        // The linked late-apex regression relies on the old inclines and
        // exit lengths. Keep a fixed fixture while Briarfall evolves.
        var linked=new Circuit
        {
            Closed=true, Width=17,
            Points=[
                new(-394,273,52,Elevation:7),new(345,273,80,Elevation:7),new(483,123,51,Elevation:5),
                new(257,18,60,Elevation:11),new(455,-241,53,Elevation:22),new(183,-285,100,Elevation:25),
                new(92,-220,70,Elevation:24),new(145,-32,90,Elevation:18),new(62,74,62,Elevation:12),
                new(-99,39,43,Elevation:10),new(-40,-271,57,Elevation:16),new(-274,-235,88,Elevation:24),
                new(-480,-58,95,Elevation:17),new(-450,52,48,Elevation:11),new(-232,107,40,Elevation:8)
            ]
        };
        var route=Geometry.Build(linked);
        var gt=LineTrials.Evaluate(linked,route,new RaceLine(linked,route),CarClass.GT);
        Check(gt.Choices.GetValueOrDefault(7)==LineChoice.LateApex &&
            gt.Choices.GetValueOrDefault(9)==LineChoice.LateApex &&
            gt.Baseline-gt.Trial>.1f,"T7 and T9 late apex improve the GT lap together");
        var tracks=Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).Append(Kyalami.Create()).Append(Foundry()).ToArray();
        Check(tracks.Select(t=>t.Name).Distinct().Count()==19,"18 built-in layouts and one custom circuit");
        int accepted=0,pairs=0,comparisons=0;
        foreach (var track in tracks)
        {
            var layout=Geometry.Build(track);
            Check(!layout.Intersects && layout.Pit.Length>1,$"{track.Name} clear layout and pit lane");
            int first=Enumerable.Range(0,layout.Radii.Length).First(k=>CornerPractice.CanStart(layout,k));
            var line=new RaceLine(track,layout);
            foreach(var car in Enum.GetValues<CarClass>())
            {
                ++pairs;
                var test=LineTrials.Evaluate(track,layout,line,car);
                // A retained baseline still needs a matched entry check. A
                // valid alternative does not have to beat the reference.
                foreach(var (knot,choice) in test.Choices.DefaultIfEmpty(new(first,LineChoice.LateApex)))
                {
                    Check(choice!=LineChoice.VLine || CornerPractice.VLineCandidate(layout,knot),"V-line on a short exit");
                    var drill=new CornerPractice(track,layout,line,car,knot);
                    void RunDrill(LineChoice option)
                    {
                        drill.Retry(option,false);
                        while(!drill.Finished) drill.Step(Dt,0,0,0);
                        Check(drill.Valid && drill.Race.ImpactCount==0 && drill.Time>drill.ApexTime &&
                            drill.ApexTime>0 && drill.MinSpeed>0 && drill.ExitSpeed>0,
                            $"{track.Name} {car} T{layout.TurnNumber(knot)} unclean {option} comparison");
                    }
                    RunDrill(LineChoice.Reference);
                    float entry=drill.EntrySpeed,exit=drill.ExitSpeed;
                    RunDrill(choice);
                    Check(drill.EntrySpeed==entry && entry>0,$"{track.Name} {car} {choice} matched entry");
                    ++comparisons;
                    if(choice!=LineChoice.Kerb) continue;
                    Check(drill.HasInsideKerb,"kerb clip without inside paint");
                    Check(drill.ClippedKerb && drill.Delta<-.02f && drill.ExitSpeed>=exit,
                        "kerb clip lost time or slowed the exit");
                }
                if(track.Name=="Circuit Zolder" && car==CarClass.GT)
                    Check(test.Choices.GetValueOrDefault(0)==LineChoice.VLine,"V-line verified in a complete GT lap");
                if(track.Name=="Circuit Zolder" && car==CarClass.Formula)
                {
                    // The updated elevation favours T9 over T10. The two
                    // linked alternatives must never be stacked.
                    bool t9=test.Choices.GetValueOrDefault(10)==LineChoice.LateApex && !test.Choices.ContainsKey(11);
                    bool t10=test.Choices.GetValueOrDefault(11)==LineChoice.LateApex && !test.Choices.ContainsKey(10);
                    Check((t9 || t10) && test.Choices.GetValueOrDefault(6)==LineChoice.Kerb &&
                        test.Baseline-test.Trial>.5f,"Zolder T6 kerb and one late apex at T9 or T10");
                }
                // Time the reference even when no drill earned a full-lap
                // trial. A skipped comparison should never print a zero lap.
                (float third,float total) LearnedStint(bool trial)
                {
                    var driver=new HotLap(track,layout,line,car,RunPlan.Push);
                    if(trial) foreach(var choice in test.Choices)
                        Check(driver.UseLine(choice.Key,choice.Value),$"{track.Name} {car} apply {choice.Value}");
                    var memory=driver.ExportLearning();
                    for(int i=0;i<memory.Length;i+=2) {memory[i]=.09f;memory[i+1]=1;}
                    driver.LoadLearning(memory);
                    float time=0,third=0;
                    int timed=0;
                    for(int i=0;i<120*2200 && timed<5;i++)
                    {
                        int before=driver.Lap;
                        driver.Step(Dt,0,0,0);
                        Check(driver.LapValid && driver.Damage==0 && !driver.PitRequested && driver.ImpactCount==0 &&
                            (driver.Lap<1 || driver.WithinTrackLimits) &&
                            driver.Tyres is {Grass:0,Gravel:0,Kerb:<=.5f},
                            $"{track.Name} {car} track limits after learning, {driver.Progress:F1} m");
                        if(before==driver.Lap || !driver.LastCrossingFlying) continue;
                        Check(driver.LastCrossingTimed,"untimed flying lap");
                        time+=driver.LastLap;
                        if(++timed==3) third=time;
                    }
                    Check(timed==5,"incomplete learned stint");
                    return (third,time);
                }
                var (early,reference)=LearnedStint(false);
                if(test.Choices.Count==0)
                {
                    Console.WriteLine($"{track.Name} {car}: reference retained, five learned laps {reference:F3} s");
                    continue;
                }
                accepted++;
                Check(test.Trial+.02f<test.Baseline,"accepted slower line");
                var (third,trial)=LearnedStint(true);
                Check(third<=early+.02f,$"{track.Name} {car} line loses {third-early:F3} s after three learned laps");
                Console.WriteLine($"{track.Name} {car}: first {test.Baseline:F3} → {test.Trial:F3} s, " +
                    $"five learned laps {reference:F3} → {trial:F3} s, "+
                    string.Join(", ",test.Choices.Select(p=>$"T{layout.TurnNumber(p.Key)} {p.Value}")));
                Check(trial<=reference+.02f,$"{track.Name} {car} line loses {trial-reference:F3} s after learning");
            }
        }
        Check(accepted>0,"all proposed paths rejected");
        Console.WriteLine($"Faster verified plans for {accepted}/{pairs} car/circuit pairs, {comparisons} matched comparisons.");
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
            for(float d=-reach-1;d<reach+81;)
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

    // At Zolder the T9 gate ends shortly before a fast entry can run wide
    // into T10. Even a recorded AI reference must wait for the exit.
    static void ChicaneExit(Circuit track,Layout layout,RaceLine line)
    {
        const int knot=10;
        var car=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
        var coach=new LineCoach(layout,track.Width,car:CarClass.Formula);
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        int writes=0;
        coach.Changed+=(k,lesson,_)=>{ if(k==knot && lesson.Human!=null) writes++; };
        void Cross(float pace,bool handBack=false,float offAt=0)
        {
            coach.Break();
            bool ai=pace==0;
            int before=writes;
            for(float d=-reach-1;d<reach+82;)
            {
                if(handBack && !ai && d>reach+2) { coach.SwitchDriver(); ai=true; }
                float speed=40+pace*Math.Max(0,1-d*d/(reach*reach));
                bool off=offAt>0 && Math.Abs(d-reach-offAt)<1;
                car.ReplayTeachingSample(apex+d,0,speed,ai,off);
                car.RecordLine(coach,Dt);
                if(d<reach+79) Check(writes==before,"T9 persisted before clearing T10");
                d+=speed*Dt;
            }
        }
        Cross(0);
        Check(coach.Lesson(knot)?.Reference!=null,"T9 AI reference");
        Cross(6,offAt:24);
        Check(!car.LapValid && writes==0 && !coach.TrialRequested,"T9 cut queued a lesson");
        Cross(6,handBack:true,offAt:46);
        Check(writes==0,"handoff bypassed T9 exit check");
        Cross(4,handBack:true);
        var clean=coach.Lesson(knot);
        Check(clean is {Active:true,Human.Seconds:<2.75f} && writes==1,
            "clean handoff on an invalid lap preserved the original T9 split");
        Cross(8,offAt:24);
        Check(writes==1 && coach.Lesson(knot)==clean,"faster unsafe split replaced good evidence");
        for(int i=1;i<=2;i++)
        {
            coach.Break();
            for(float d=-reach-1;d<reach+24;d+=40*Dt) coach.Sample(apex+d,0,40,true,Dt);
            coach.Break(failedLine:true);
            Check(coach.Lesson(knot)?.Regressions==i && coach.Learned(knot)==(i==1),
                "AI excursion after T9 did not count toward rollback");
        }
        Console.WriteLine("Zolder T9 exit, off-track rejection and clean handoff passed.");
    }

    static void ExitReview(Circuit track,Layout layout)
    {
        const int knot=5;
        var coach=new LineCoach(layout,track.Width);
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        void Cross(bool ai,bool slowExit=false,bool cut=false)
        {
            for(float d=-reach-1;d<reach+81;)
            {
                if(cut && Math.Abs(d)<1) { coach.Break(); return; }
                float t=Math.Clamp(d/reach,-1,1);
                float speed=ai ? (slowExit && d>reach?20:40) : 40-1.8f*(1-t*t)+2*Math.Max(0,t);
                coach.Sample(apex+d,0,speed,ai,Dt);
                d+=speed*Dt;
            }
            coach.Break();
        }
        Cross(true);
        Cross(false,cut:true);
        Check(coach.Lesson(knot)?.Human==null,"no exit trial from a cut");
        Cross(false);
        coach.FinishLap(false);
        var lesson=coach.Lesson(knot)!;
        Check(lesson is {CheckExit:true,Active:false,Gain:<0},"a clean faster exit survives an invalid lap");
        coach.ApplyTrial(new(knot,lesson,lesson.Reference!,.04f,(2*reach+80)/40));
        Cross(true,true);
        Check(coach.Lesson(knot) is {Active:true,Regressions:1},"late exit loss detected");
        Cross(true);
        Check(coach.Lesson(knot) is {Active:true,Regressions:0},"good exit clears a miss");
        Cross(true,true);
        Cross(true,true);
        Check(coach.Lesson(knot) is {Active:false,Regressions:2},"two slow exits trigger rollback");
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
        var results=LineTrials.VerifyPending(track,layout,line,snapshot,coach.TakePending());
        Check(results.Count==1 && results[0].LapGain==0 && race.Lap==0 && race.BestLap==0 &&
            race.DemonstrationCount==0 && race.ExportLearning().SequenceEqual(snapshot.Pace),
            "simulated reference leaves live records and memory alone");
        var match=results.Single();
        string verdict="";
        coach.Changed+=(_,_,reason)=>verdict=reason;
        coach.ApplyTrial(match);
        Check(coach.PendingCount==0 && coach.Lesson(5) is {Simulated:true,Active:false} && verdict.Length>0,
            "a rejected corner still has a decision in the engineer notes");
        var quick=new CornerLesson(Human:match.Reference with { Seconds=match.Reference.Seconds-.2f });
        coach.Restore(5,quick);
        coach.ApplyTrial(match);
        Check(coach.PendingCount==1,"discard stale private result");
        coach.ApplyTrial(match with {Original=quick});
        Check(!coach.Learned(5) && verdict.Contains("full lap"),"fast human split with no lap gain");
        coach.Restore(5,quick);
        coach.ApplyTrial(match with {Original=quick,LapGain=.03f});
        Check(coach.Learned(5) && coach.Lesson(5)!.Simulated && verdict.Contains("simulated AI"),"verified lap gain");
        // A slower apex followed by a stronger exit at Kleine Chicane.
        // Use the real AI to check the path and both timing gates.
        var b=match.Reference;
        // The second dry baseline can exit faster than the first. Keep
        // the example above the 1.5 m/s trial threshold on both laps.
        var human=b with {Seconds=b.Seconds+.05f,Exit=b.Exit+2.5f,
            Speeds=b.Speeds.Select((v,i)=>v+(i<=10?-.15f*i:-1.5f+.40f*(i-10))).ToArray(),
            Offsets=b.Offsets.Select(v=>Math.Clamp(v+1.9f,-6,6)).ToArray()};
        var exit=new CornerLesson(b,human,CheckExit:true);
        PracticeObservations(track,layout,line,snapshot,human,b);
        Check(coach.Restore(5,exit) && !coach.Learned(5) && coach.PendingCount==1,"exit speed alone cannot activate a line");
        var trial=LineTrials.VerifyPending(track,layout,line,snapshot,coach.TakePending()).Single();
        coach.ApplyTrial(trial with {ExitBaseline=0});
        Check(!coach.Learned(5),"lap gain without downstream evidence");
        coach.Restore(5,exit);
        coach.ApplyTrial(trial);
        Check(coach.Lesson(5) is {Active:true,ExitVerified:true,Gain:<0,VerifiedLapGain:>.01f},
            "slower split, faster through the exit and over a full clean lap");
        var recalled=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(coach.Lesson(5)))!;
        Check(coach.Restore(5,recalled) && coach.Learned(5) && coach.PendingCount==0,"verified exit persisted");
        var legacy=new CornerLesson(b,human with {Seconds=b.Seconds-.04f},Active:true);
        Check(coach.RestoreSaved(5,legacy) && !coach.Learned(5) && coach.PendingCount==1,
            "legacy split activated before downstream check");
        var recheck=LineTrials.VerifyPending(track,layout,line,snapshot,coach.TakePending()).Single();
        coach.ApplyTrial(recheck with {ExitBaseline=0});
        Check(coach.Lesson(5) is {Active:false,ExitChecked:false} rejected &&
            rejected.RecordedAI==b && rejected.Human==legacy.Human,"unsafe legacy split or missing recorded evidence");
        coach.RestoreSaved(5,legacy);
        var retry=LineTrials.VerifyPending(track,layout,line,snapshot,coach.TakePending()).Single();
        coach.ApplyTrial(retry);
        Check(coach.Lesson(5) is {Active:true,ExitChecked:true} verified && verified.RecordedAI==b &&
            coach.RestoreSaved(5,verified) && coach.Learned(5) && coach.PendingCount==0,
            "verified legacy split should be reused without repeating the trial");
        FreshDemonstration(track,layout,line,snapshot,human);
        Console.WriteLine($"Slower apex, verified AI gain {trial.LapGain:F3}s through exit trial.");
        Console.WriteLine("Private reference, gain, rejection and stale result checks passed.");
    }

    static void PracticeObservations(Circuit track,Layout layout,RaceLine line,LineTrials.Snapshot snapshot,
        CornerPass sample,CornerPass benchmark)
    {
        const int knot=5;
        var observer=new LineCoach(layout,track.Width){ObserveOnly=true};
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        int observations=0;
        observer.Demonstrated+=(k,_)=>{ if(k==knot) observations++; };
        void Cross(float cut)
        {
            observer.Break();
            for(float d=-reach-145;d<reach+95;d+=40*Dt)
            {
                if(Math.Abs(d-cut)<.3f) observer.Break();
                observer.Sample(apex+d,0,40,false,Dt);
            }
        }
        Cross(-reach-70); Cross(0); Cross(reach+60);
        Check(observations==0,"a shortcut on approach, at apex or downstream must break a practice observation");
        Cross(-reach-140);
        Check(observations==1 && observer.PendingCount==0 && !observer.Learned(knot),
            "an unrelated earlier cut leaves a later clean observation, never a practice lesson");
        var dry=new LineCoach(layout,track.Width);
        Check(dry.QueueObservation(knot,sample) && !dry.QueueObservation(knot,sample) && !dry.Learned(knot),
            "same-compound practice pass enters one trial");
        var queue=dry.TakePending();
        Check(LineTrials.VerifyPending(track,layout,line,snapshot with {Wetness=.3f},queue).Count==0,
            "dry observation skipped in the wet");
        var replay=LineTrials.VerifyPending(track,layout,line,snapshot,queue).Single();
        Check(replay.Repeated && replay.LapGain>.01f,"demonstrated dry gain must repeat across both laps");
        dry.ApplyTrial(new(knot,queue[knot],benchmark,.03f,benchmark.Seconds+2));
        Check(!dry.Learned(knot),"one fast dry lap cannot certify a practice observation");
        dry.Restore(knot,queue[knot]);
        dry.ApplyTrial(replay);
        Check(dry.Learned(knot)==replay.Repeated,"repeatable dry replay required");
        Console.WriteLine($"Weather observations passed · clean approach, corner, exit and dry replay · repeated gain {replay.LapGain:F3}s");
    }

    static void FreshDemonstration(Circuit track,Layout layout,RaceLine line,LineTrials.Snapshot snapshot,CornerPass human)
    {
        const int knot=5;
        var coach=new LineCoach(layout,track.Width,car:snapshot.Car);
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        void Cross(bool mixed)
        {
            coach.Break();
            for(float d=-reach-1;d<reach+81;)
            {
                float index=Math.Clamp((d/reach+1)*.5f,0,1)*CornerPass.Steps;
                int i=Math.Min((int)index,CornerPass.Steps-1);
                float At(float[] values)=>float.Lerp(values[i],values[i+1],index-i);
                float speed=At(human.Speeds);
                coach.Sample(apex+d,At(human.Offsets),speed,mixed && d>0,Dt);
                d+=speed*Dt;
            }
            coach.Break();
        }
        Cross(true);
        Check(!coach.TrialRequested && coach.PendingCount==0,"mixed pass started a private trial");
        Cross(false);
        Check(coach.TrialRequested && coach.Lesson(knot) is {Pending:true,Reference:null},
            "a live pass without an AI lap queues a comparison before session end");
        var batch=coach.TakePending();
        Check(!coach.TrialRequested && batch.ContainsKey(knot),"single private batch after handback");
        var decision=LineTrials.VerifyPending(track,layout,line,snapshot,batch).Single(r=>r.Knot==knot);
        Check(!coach.Learned(knot) && !coach.TrialRequested,"private worker changed live state");
        coach.ApplyTrial(decision);
        Check(coach.Lesson(knot) is {Pending:false,Simulated:true,Active:true},
            "same-session private trial evaluated a faster human line");
        // A live AI pass may finish its comparison while the car is
        // attacking. Do not replace the line under the car in that case.
        var driver=new HotLap(track,layout,line,snapshot.Car,snapshot.Plan);
        Check(driver.ConfigureTyres(snapshot.Compound,snapshot.Wetness),"live comparison setup");
        for(int i=0;i<120*600 && !(driver.FlyingLap && driver.LapTime>1);i++) driver.Step(Dt,0,0,0);
        int lap=driver.Lap;
        var path=driver.DrivingLine;
        coach.UpdateLine(driver,knot,Dt);
        coach.FlushLines(driver,Dt);
        Check(coach.HasStaged && driver.DemonstrationCount==0 && driver.DrivingLine==path,
            "live comparison changed a flying AI lap");
        for(int i=0;i<120*300 && driver.Lap==lap;i++) driver.Step(Dt,0,0,0);
        coach.FlushLines(driver,Dt);
        Check(driver.Lap==lap+1 && !coach.HasStaged && driver.DemonstrationCount==1 &&
            !driver.DrivingLine.SequenceEqual(path),"staged lesson was not fitted at the next stripe");
        Console.WriteLine($"Fresh manual demonstration verified in the same session, {decision.LapGain:F3}s faster.");
    }

    public static void Run()
    {
        LinkedTeachingChecks.Run();
        HardPushChecks.Run();
        var track=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        InterruptedLap(track,layout,line,false);
        InterruptedLap(track,layout,line,true);
        ChicaneExit(track,layout,line);
        ExitReview(track,layout);
        CheckPrivateDriver(track,layout,line);
        var race=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
        var original=race.PlannedTrajectory();
        int knot=5;
        float reach=LineCoach.Reach(layout,knot);
        float apex=Array.Find(layout.Road,s=>s.Segment==knot).Distance;
        var coach=new LineCoach(layout,track.Width,knot);
        CornerLesson? saved=null;
        coach.Changed+=(k,lesson,_)=>{ saved=lesson; race.UseDemonstration(k,lesson); };
        void Pass(bool ai,float pace,bool clean=true,bool swap=false,float approach=0,bool? finishAtExit=null)
        {
            // Same approach velocity, faster or slower through the apex.
            float d=-reach-1;
            while(d<reach+82)
            {
                float bend=Math.Max(0,1-d*d/(reach*reach));
                float v=40+pace*bend+approach;
                coach.Sample((apex+d+layout.Length)%layout.Length,ai?0:1.9f*bend,v,ai || swap && d>0,Dt);
                if(finishAtExit is bool won && d>reach+10)
                {
                    coach.FinishLap(won);
                    finishAtExit=null;
                }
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
        var oldPass=new CornerLesson(Human:restored.Human,CheckExit:true);
        Check(coach.RestoreSaved(knot,oldPass) && coach.PendingCount==1 && !coach.Learned(knot),
            "legacy exit check without an AI reference");
        var originalPending=coach.TakePending()[knot];
        var slowEntry=restored.Reference! with {Entry=30,Exit=30,Seconds=4.5f};
        coach.ApplyTrial(new(knot,originalPending,slowEntry,0));
        var rejected=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(coach.Lesson(knot)))!;
        Check(coach.RestoreSaved(knot,rejected) && !coach.Learned(knot) && coach.PendingCount==0,
            "rejected legacy pass queued again after reload");
        Pass(true,0);
        Check(!coach.Learned(knot) && !coach.TrialRequested && coach.Lesson(knot)?.RecordedAI!=null,
            "new AI entry revived an unverified legacy line");
        Pass(false,1,approach:-9);
        Check(coach.Lesson(knot) is {Active:true,ExitChecked:true,VerifiedLapGain:0},
            "a fresh clean line can replace an unverified faster split");
        OpenSession();
        Check(coach.RestoreSaved(knot,restored with {Simulated=true,VerifiedLapGain=.03f}),"restore tested line");
        Pass(false,6);
        Check(saved is {Active:true,Simulated:true,VerifiedLapGain:0,ExitVerified:false},
            "replacement line inherited a previous AI lap gain");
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
        Pass(true,0);
        Pass(false,1,approach:4,finishAtExit:false);
        coach.FinishLap(true);
        Check(saved is {Human:null},"next lap credited the previous lap's exit");
        Pass(false,1,approach:4,finishAtExit:true);
        Check(saved is {Active:true,LapWin:true},"winning lap credit across exit gate");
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
            // Replays jump between corners, so seed the local projection search.
            _road=_road with {Index=SurfaceMap.Interval(_layout.Road,distance)};
            Forward=_layout.Road[_road.Index].Tangent;
            Position=SurfaceMap.AtDistance(_layout.Road,distance)+SurfaceMap.Right(Forward)*(off?_halfWidth+3:offset);
            RefreshContacts();
            if(off) LapValid=false;
        }
    }
}

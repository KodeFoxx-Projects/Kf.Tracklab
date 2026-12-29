using System.Text.Json;
using TrackLab;

static class LinkedTeachingChecks
{
    const float Dt=1f/120;
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Linked lesson: "+detail);
    }

    static void Replay(Layout layout,LineCoach coach,int first,int last,int cut=-1,int handoff=-1,
        bool ai=false,float aiSpeed=40)
    {
        float Gate(int k)=>Array.Find(layout.Road,s=>s.Segment==k).Distance;
        float start=Gate(first)-LineCoach.Reach(layout,first)-30;
        float Span(float point)=>(point-start+layout.Length)%layout.Length;
        float finish=Span(Gate(last))+LineCoach.Reach(layout,last)+81;
        float stripe=Span(layout.StartDistance);
        float stop=cut<0?-1:Span(Gate(cut)),swap=handoff<0?-1:Span(Gate(handoff));
        for(float d=0;d<finish;)
        {
            if(d>=stripe) { coach.FinishLap(false); coach.SourceLap++; stripe=float.PositiveInfinity; }
            if(d>=stop && stop>=0) { coach.Break(); stop=-1; }
            if(d>=swap && swap>=0) { coach.SwitchDriver(); ai=!ai; swap=-1; }
            float speed=ai?aiSpeed:d<45?39:45;
            coach.Sample((start+d+layout.Length)%layout.Length,0,speed,ai,Dt);
            d+=speed*Dt;
        }
    }

    static void Sequences(Circuit circuit,int first,int last)
    {
        var layout=Geometry.Build(circuit);
        var coach=new LineCoach(layout,circuit.Width);
        Replay(layout,coach,first,last);
        var saved=coach.Lesson(last)!;
        var linked=saved.Proposal;
        Check(linked!=null && linked.First==first && linked.Last==last,
            $"{circuit.Name} T{layout.TurnNumber(first)}–T{layout.TurnNumber(last)} before lap completion, got {linked?.Label(layout)}");
        coach.Break();
        coach.SwitchDriver();
        coach.FinishLap(false);
        Check(coach.Lesson(last)==saved,"later invalidation or handback erased a clean section");
        var pending=coach.TakePending();
        Check(pending.ContainsKey(first) && pending.ContainsKey(last),"missing section dependencies");
        var loaded=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(saved))!;
        Check(coach.RestoreSaved(last,loaded) && !coach.RestoreSaved(first,loaded),"persistence and wrong turn");
        var target=linked! with {Seconds=linked!.Seconds+.2f};
        Check(linked.Beats(target) && !linked.Beats(target with {Exit=linked.Exit+2}),
            "net gain cannot mask lost downstream speed");
        var unmatched=target.Turns.ToArray();
        unmatched[0]=unmatched[0] with {Pass=unmatched[0].Pass with {Entry=30}};
        Check(!linked.Beats(target with {Turns=unmatched}),"unmatched approach was promoted");
        var reference=new LineCoach(layout,circuit.Width,measureExits:true);
        Replay(layout,reference,first,last,ai:true);
        var benchmark=reference.Sections(first,last).Single();
        Check(linked.Entry<benchmark.Entry && linked.Turns[1].Pass.Entry>benchmark.Turns[1].Pass.Entry+2 &&
            linked.Beats(benchmark),"slower first entry and quicker carried entry were not timed together");
        var cut=new LineCoach(layout,circuit.Width);
        int interrupted=0;
        cut.Interrupted+=(_,_)=>interrupted++;
        Replay(layout,cut,first,last,cut:first+1);
        Check(interrupted>0 && cut.Lesson(last)?.Proposal?.First!=first,"cut inside the sequence");
        var mixed=new LineCoach(layout,circuit.Width);
        Replay(layout,mixed,first,last,handoff:first+1);
        Check(mixed.Lesson(last)?.Proposal==null,"driver change inside the sequence");
        var receipt=new LinkedResult(first,last,benchmark.Entry,benchmark.Seconds,.12f,.09f);
        foreach(var turn in linked.Turns)
        {
            var old=coach.Lesson(turn.Knot)!;
            coach.ApplyTrial(new(turn.Knot,old,turn.Pass,.05f,Linked:receipt,Human:turn.Pass));
            Check(coach.Learned(turn.Knot),"verified group not applied");
        }
        var reviews=new List<string>();
        string rollback="";
        coach.Reviewed+=reviews.Add;
        coach.Changed+=(_,lesson,reason)=>{ if(lesson.Regressions==2) rollback=reason; };
        if(first==1 && last==4)
        {
            var live=new HotLap(circuit,layout,new RaceLine(circuit,layout),CarClass.Formula,RunPlan.Push);
            live.ReplayTeachingSample(300,0,40,true,false);
            for(int i=0;i<5;i++) live.Step(Dt,0,0,0);
            foreach(var turn in linked.Turns) coach.UpdateLine(live,turn.Knot,Dt);
            Check(coach.HasStaged && live.DemonstrationCount==0,"stage before checking an old AI lap");
            Replay(layout,coach,first,last,ai:true,aiSpeed:39);
            Check(reviews.Count==0 && coach.Lesson(last)!.Regressions==0,"old trajectory counted against a staged line");
            live.ResetCar();
            coach.FlushLines(live,Dt);
            Check(!coach.HasStaged && live.DemonstrationCount==linked.Turns.Length,"fit staged group");
            coach.Break();
            float middle=Array.Find(layout.Road,s=>s.Segment==first+1).Distance-LineCoach.Reach(layout,first+1);
            coach.Sample(middle-.1f,0,40,true,Dt);
            coach.Sample(middle+.2f,0,40,true,Dt);
            coach.Break(failedLine:true,reason:"Track limits");
            Check(reviews.Count==0 && coach.Lesson(last)!.Regressions==0,"partial off without an upstream gate");
            Replay(layout,coach,first,last,ai:true,aiSpeed:39);
            Check(reviews.Count==1 && reviews[0].Contains("T1–T4") && reviews[0].Contains("vs private") &&
                reviews[0].Contains("(+") && reviews[0].Contains("1/2"),"one measured verdict per linked replay");
            coach.Break();
            Replay(layout,coach,first,last,ai:true);
            Check(reviews.Count==2 && reviews[1].Contains("0/2") &&
                linked.Turns.All(t=>coach.Lesson(t.Knot)!.Regressions==0),"a fast replay clears the strike");
            reviews.Clear();
        }
        for(int i=1;i<=2;i++)
        {
            coach.Break();
            Replay(layout,coach,first,last,ai:true,aiSpeed:35);
            // An unmatched approach is not a regression. A genuine off then
            // counts once even if two active gates overlap.
            Check(coach.Lesson(last)!.Regressions==i-1,"unmatched approach counted as a loss");
            coach.Break();
            float start=Array.Find(layout.Road,s=>s.Segment==first).Distance-LineCoach.Reach(layout,first);
            coach.Sample(start-.1f,0,40,true,Dt);
            coach.Sample(start+.2f,0,40,true,Dt);
            coach.Break(failedLine:true,reason:"Track limits");
            Check(linked.Turns.All(t=>coach.Learned(t.Knot)==(i==1) && coach.Lesson(t.Knot)!.Regressions==i),
                "group rollback did not stay together");
            Check(reviews.Count==i && reviews[^1].Contains("Track limits") && reviews[^1].Contains($"{i}/2"),
                "missing or duplicated safety review");
        }
        Check(rollback.Contains("AI reverted") && rollback.Contains("Track limits"),"missing rollback cause");
        Console.WriteLine($"{circuit.Name} {linked.Label(layout)}: clean connected gates, interruption, replay and rollback passed.");
    }

    public static void Run()
    {
        CarriedSpeed();
        var zolder=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        NumberedTurns(zolder);
        Sequences(zolder,1,4);
        Sequences(zolder,2,5);
        Sequences(zolder,15,17);
        Sequences(zolder,0,2); // Start/finish is between the final turn and T1.
        var briarfall=Examples.All().Single(c=>c.Name=="Briarfall Park");
        Sequences(briarfall,2,5);
        var layout=Geometry.Build(zolder);
        ZolderRecovery(zolder,layout);
        ChaseDemonstrations(layout,zolder.Width);
        var race=new HotLap(zolder,layout,new RaceLine(zolder,layout),CarClass.Formula,RunPlan.LongRun);
        Check(race.ConfigureTyres(TyreCompound.Soft,0),"long-run Formula Soft setup");
        var coach=new LineCoach(layout,zolder.Width,car:CarClass.Formula);
        for(int i=0;i<120*800 && race.Lap<5;i++)
        {
            race.Step(Dt,0,0,0);
            race.RecordLine(coach,Dt);
        }
        Check(race.Lap==5 && race.LastCrossingTimed && coach.Lesson(4)?.Reference==null,
            "ordinary long-run pace became a push reference");
        Replay(layout,coach,0,9);
        coach.Break();
        Replay(layout,coach,15,17);
        coach.Break();
        var before=(race.Lap,race.Fuel,race.Compound,race.Order,race.AutoDrive,race.BestLap,race.Wear);
        var results=LineTrials.VerifyPending(zolder,layout,new RaceLine(zolder,layout),race.SnapshotForTrials(),coach.TakePending());
        foreach(var result in results) coach.ApplyTrial(result);
        Check(results.Count==12 && coach.PendingCount==0 && coach.Lesson(4) is {Simulated:true,Reference:not null},
            $"private long-run verification incomplete ({results.Count} decisions, pending {string.Join(",",coach.TakePending().Where(p=>p.Value.Pending).Select(p=>layout.TurnNumber(p.Key)))})");
        Check(before==(race.Lap,race.Fuel,race.Compound,race.Order,race.AutoDrive,race.BestLap,race.Wear),
            "private push altered long-run state");
        Console.WriteLine($"Zolder Formula Soft · {results.Count} private decisions after three ordinary Long Run laps.");
        VerifyAdoption(zolder,layout);
    }

    static void CarriedSpeed()
    {
        static Sample Gate(int knot,float metres)=>new(default,default,metres,knot,false,false);
        // A straight, three close bends and an editor handle inside the
        // transition. The middle pass gains too much entry speed to be
        // compared fairly on its own.
        var layout=new Layout
        {
            Road=[Gate(0,100),Gate(1,370),Gate(2,415),Gate(3,455),Gate(4,530),Gate(0,1000)],
            TurnNumbers=[1,2,0,3,4],Radii=[20,20,20,20,20],Corners=4
        };
        Check(CornerGroups.Find(layout).Single().SequenceEqual([1,3,4]),"physical group includes an unrelated turn");
        LineCoach Drive(bool ai=false,int cut=-1,int handoff=-1)
        {
            var log=new LineCoach(layout,14,measureExits:ai);
            for(float d=10;d<668;)
            {
                if(cut>=0 && d>=cut)
                {
                    log.Break();
                    Check(!log.CompletingSection,"interrupted sequence kept automatic verification waiting");
                    cut=-1;
                }
                float speed=ai?40:d<335?39:45;
                log.Sample(d,0,speed,ai || handoff>=0 && d>=handoff,Dt);
                if(d is >555 and <617)
                    Check(log.CompletingSection==(!ai && (cut<0 || d<cut) && (handoff<0 || d<handoff)),
                        "early verification split the group or a handoff kept the job waiting");
                d+=speed*Dt;
            }
            Check(!log.CompletingSection,"automatic test still waiting after the last exit");
            return log;
        }
        var human=Drive();
        human.FinishLap(false);
        var section=human.Lesson(4)?.Proposal??throw new Exception("No linked carry");
        var ai=Drive(ai:true);
        var reference=ai.Sections(1,4).Single();
        Check(section.Label(layout)=="T2–T4" && section.Turns.Select(t=>t.Knot).SequenceEqual([1,3,4]) &&
            section.Beats(reference) && section.Shorter is {} tail && !tail.Beats(ai.Sections(3,4).Single()),
            "credit the measured upstream approach despite quicker later entries");
        float expected=20f/39+(665-335)/45f;
        Check(Math.Abs(section.Seconds-expected)<.003f && Math.Abs(section.Shorter!.Seconds-(665-400)/45f)<.003f,
            "overlapping gates must use a single clock and their own measured approaches");
        Check(Drive(cut:418).Lesson(4)?.Proposal==null && Drive(cut:625).Lesson(4)?.Proposal==null &&
            Drive(handoff:610).Lesson(4)?.Proposal==null,"dirty transition, run-out or mixed ownership");
        Check(human.TakePending().Keys.SequenceEqual([0,1,3,4]),"shallow knot escaped into the private trial");
        foreach(var track in Examples.All())
        {
            var route=Geometry.Build(track);
            var groups=CornerGroups.Find(route);
            var knots=groups.SelectMany(g=>g).ToArray();
            Check(knots.Distinct().Count()==knots.Length && knots.All(k=>route.TurnNumber(k)>0) &&
                groups.All(g=>g.Length is >=2 and <=4),track.Name+" repeated or invalid group member");
        }
        Console.WriteLine($"T2–T4 · timed once through +80 m, carried entry gain {reference.Seconds-section.Seconds:F3} s.");
    }

    static void ChaseDemonstrations(Layout layout,float width)
    {
        const int knot=5;
        float reach=LineCoach.Reach(layout,knot);
        float entry=Array.Find(layout.Road,s=>s.Segment==knot).Distance-reach;
        void Drive(string scenario,bool qualifies=false)
        {
            var coach=new LineCoach(layout,width) {SourceLap=7};
            int count=0;
            float d=scenario=="short approach"?-24.9f:-30;
            coach.Demonstrated+=(k,pass)=>
            {
                if(k!=knot) return;
                count++;
                Check(pass.SourceLap==7 && d>=2*reach+79.999f && d<=2*reach+80.501f &&
                    pass.Offsets.All(o=>o==1) && Math.Abs(pass.Seconds-2*reach/60)<.001f,
                    "chase needs the measured split and a complete downstream exit");
            };
            for(;d<2*reach+85;d+=.5f)
            {
                if(scenario=="cut" && d==30) coach.Break();
                if(scenario=="stripe" && d==170) { coach.FinishLap(false); coach.SourceLap++; }
                bool ai=scenario=="AI" || scenario=="mid turn" && d>=30 && d<40 ||
                    scenario=="handback" && d>=170 || scenario=="double handoff" && d>=170 && d<180;
                coach.Sample(entry+d,scenario=="bad offset"?100:1,60,ai,Dt);
            }
            Check(count==(qualifies?1:0),$"chase eligibility · {scenario} produced {count} demonstrations");
        }
        Drive("human",true);
        Drive("stripe",true);
        foreach(var scenario in new[]{"short approach","cut","AI","mid turn","handback","double handoff","bad offset"})
            Drive(scenario);

        var delayed=new LineCoach(layout,width){SourceLap=3};
        Replay(layout,delayed,knot,knot);
        delayed.Break();
        delayed.SourceLap=4;
        Replay(layout,delayed,knot,knot); // An equal split leaves the original in place.
        delayed.Break();
        delayed.SourceLap=5;
        Replay(layout,delayed,knot,knot,ai:true);
        Check(delayed.Lesson(knot) is {Active:true,Human.SourceLap:3,Reference.SourceLap:null},
            "a later AI benchmark moved the source to another lap");
        var original=delayed.Lesson(knot)!;
        var json=JsonSerializer.Serialize(original);
        Check(!json.Contains("SourceLap") && JsonSerializer.Deserialize<CornerLesson>(json)?.Human?.SourceLap==null,
            "a restored lesson must not claim a lap in this session");
    }

    // The old report used editor points 16–18. Zolder now numbers only
    // racing bends, so those points are T13–T15, followed by T16 and T1.
    static void ZolderRecovery(Circuit circuit,Layout layout)
    {
        var line=new RaceLine(circuit,layout);
        int Knot(int turn)=>Array.IndexOf(layout.TurnNumbers,turn);
        float Gate(int turn)=>Array.Find(layout.Road,s=>s.Segment==Knot(turn)).Distance;
        Check(layout.Corners==16 && Knot(13)==15 && Knot(15)==17,"Zolder racing turn map");
        foreach(string hazard in new[]{"cut","yellow","pit","tow"})
        {
            var car=new HotLap(circuit,layout,line,CarClass.Formula,RunPlan.LongRun)
                {MechanicalTrouble=true,ExternalRecovery=true};
            var coach=new LineCoach(layout,circuit.Width){SourceLap=6};
            string broken="";
            coach.Interrupted+=(k,reason)=>{ if(k==Knot(9)) broken=reason; };
            float end=Gate(15)+LineCoach.Reach(layout,Knot(15))+81;
            float start=Gate(2)-LineCoach.Reach(layout,Knot(2))-30;
            float interruption=Gate(9);
            LinkedSection? before=null;
            const float speed=42;
            for(float d=start;d<end;d+=speed*Dt)
            {
                bool atGate=before==null && d>=interruption;
                car.ReplayTeachingSample(d%layout.Length,0,speed,false,atGate && hazard=="cut");
                if(atGate)
                {
                    Check(car.Progress>line.Sectors[0] && car.Progress<line.Sectors[1],"T9 in sector two");
                    before=coach.Lesson(Knot(5))?.Proposal;
                    Check(before?.Label(layout)=="T2–T5","clean T2–T5 before S2");
                    if(hazard=="yellow") car.ReportDebris(2);
                    if(hazard=="pit") car.RequestPit();
                    if(hazard=="tow")
                    {
                        car.AddKerbStress(4,0);
                        Check(car.ParkForRecovery() && car.NeedsRecovery,"marshal recovery");
                        Check(car.Flag==TrackFlag.DoubleYellow && car.PitRequested,"tow stops the stint");
                    }
                }
                car.RecordLine(coach,Dt);
                if(!atGate) continue;
                Check(broken==(hazard switch {
                    "cut"=>"Track limits","yellow"=>"Unsafe flag",_=>"Pit lane"}),
                    $"{hazard} broke T9, got '{broken}'");
                // Rejoin immediately after the interruption. The new sample cannot
                // borrow any part of the old approach, even at the same speed.
                if(hazard is "pit" or "tow")
                {
                    car.ResetCar();
                    car.RecordLine(coach,Dt);
                    Check(!car.NeedsRecovery && car.Speed==0,"returned to the pit box");
                }
                if(hazard=="yellow")
                {
                    Check(car.Flag==TrackFlag.Yellow,"debris yellow");
                    car.ReportDebris(0);
                    car.Step(Dt,0,0,0);
                    Check(car.Flag==TrackFlag.Green,"debris cleared");
                }
            }
            coach.FinishLap(false);
            Check(before!=null && coach.Lesson(Knot(5))?.Proposal==before &&
                coach.Lesson(Knot(9))?.Human==null && coach.Lesson(Knot(10))?.Human==null,
                $"{hazard} crossed a broken approach or erased T2–T5");
            var late=coach.Lesson(Knot(15))?.Proposal;
            Check(coach.Lesson(Knot(12))?.Proposal?.Label(layout)=="T11–T12" &&
                (late?.Label(layout)=="T13–T15" || late?.Shorter?.Label(layout)=="T13–T15") &&
                car.BestLap==0 && (hazard!="cut" || !car.LapValid),$"{hazard} clean final sequence without lap credit");
        }
        Console.WriteLine("Zolder T2–T5, S2 cut, yellow, pit, tow and independent T13–T15 recovery passed.");
    }

    static void NumberedTurns(Circuit zolder)
    {
        var layout=Geometry.Build(zolder);
        Check(layout.TurnNumber(15)==13 && layout.TurnNumber(7)==0 && layout.TurnNumber(13)==0,
            "Zolder T13 must follow the timing stripe and omit both elevation handles");
        var coach=new LineCoach(layout,zolder.Width);
        Replay(layout,coach,15,17);
        var lesson=coach.Lesson(17)!;
        Check(lesson.Proposal?.Label(layout)=="T13–T15" && coach.LastSplit.StartsWith("T15  "),
            "connected section and final split must agree on racing numbers");
        var crossing=new LineCoach(layout,zolder.Width){SourceLap=4};
        Replay(layout,crossing,0,2);
        Check(crossing.Lesson(2)?.Proposal?.Label(layout)=="T16–T2","wrapped linked label");
        var turns=crossing.Lesson(2)!.Proposal!.Turns;
        Check(turns[0].Pass.SourceLap==4 && turns[^1].Pass.SourceLap==5,
            "a section over the stripe must keep each turn's original lap");
        var accepted=new LinkedResult(15,17,40,25,.05f,.04f);
        Check((lesson with {Linked=accepted,Active=true}).TrialVerdict(layout).StartsWith("T13–T15"),
            "accepted section verdict used editor indices");

        // A rounded but shallow handle used to qualify as a bend. It still
        // shapes the road, but it cannot earn a lesson or count as a third turn.
        var track=new Circuit
        {
            Closed=true,Width=14,PitSegment=0,
            Points=[new(0,0,45),new(310,0,50),new(580,8,50),new(580,310,65),new(0,310,50)]
        };
        var route=Geometry.Build(track);
        var driver=new HotLap(track,route,new RaceLine(track,route),CarClass.Formula,RunPlan.Push);
        Check(!route.Intersects && route.Radii[1]>0 && route.TurnNumber(1)==0 && route.Corners==4,
            "rounded shallow handle setup");
        var session=new LineCoach(route,track.Width);
        driver.CoachCorner(1);
        Check(driver.CoachedKnot==-1 && !driver.UseLine(1,LineChoice.WideEntry) &&
            !CornerPractice.CanStart(route,1) && session.Lesson(1)==null,"non-turn reached practice or coaching");
        var stale=new HardPush.Result(new(30,30),new(29,29),[new(1,LineChoice.WideEntry)],1,0,0);
        Check(!driver.FitHardPush(driver.SnapshotForHardPush(),stale) && driver.Order==PaceOrder.Plan,
            "a stale non-turn recommendation changed the Hard Push line or order");
        Replay(route,session,0,2);
        var section=session.Lesson(2)?.Proposal??throw new Exception("No section across shallow handle");
        Check(section.Turns.Select(t=>t.Knot).SequenceEqual([0,2]) && section.Label(route)=="T4–T1",
            "linked keys or labels changed while skipping the shallow handle");
        var saved=JsonSerializer.Serialize(session.Lesson(2));
        var recalled=JsonSerializer.Deserialize<CornerLesson>(saved)!;
        Check(session.RestoreSaved(2,recalled) && !session.RestoreSaved(1,recalled with {Proposal=null}),
            "persisted keys must never be reassigned to the same-numbered racing turn");
        var renumbered=new Layout{Road=route.Road,Radii=route.Radii,TurnNumbers=[3,0,4,1,2],Corners=4,
            StartDistance=Array.Find(route.Road,s=>s.Segment==3).Distance-20};
        var shifted=new LineCoach(renumbered,track.Width);
        Check(shifted.RestoreSaved(2,recalled) && shifted.Lesson(2)?.Proposal?.Label(renumbered)=="T3–T4" &&
            shifted.Lesson(2)!.Human!.Offsets.SequenceEqual(session.Lesson(2)!.Human!.Offsets),
            "renumbering changed the stored demonstration");
        var old=section with {Turns=[section.Turns[0],new(1,section.Turns[0].Pass),section.Turns[1]]};
        Check(!session.RestoreSaved(2,recalled with {Proposal=old}) &&
            session.Lesson(2)?.Proposal?.Turns.Length==2,"legacy non-turn invalidated newer evidence");
        float at=Array.Find(route.Road,s=>s.Segment==1).Distance+20;
        driver.ReplayTeachingSample(at,track.Width*.5f+3,35,false,false);
        driver.Step(Dt,0,0,0);
        Check(driver.LapLimit is {Turn:4},"incident on a handle did not use the last actual turn");
        Console.WriteLine("Zolder T13 and T16–T2, shallow-handle incident, coaching and legacy keys passed.");
    }

    static void VerifyAdoption(Circuit circuit,Layout layout)
    {
        var line=new RaceLine(circuit,layout);
        var benchmark=new HotLap(circuit,layout,line,CarClass.Formula,RunPlan.Qualifying);
        Check(benchmark.ConfigureTyres(TyreCompound.Soft,0),"linked private setup");
        var setup=benchmark.SnapshotForTrials();
        var sample=new LineCoach(layout,circuit.Width,measureExits:true,car:setup.Car);
        for(int i=0;i<120*800 && benchmark.Lap<5;i++)
        {
            benchmark.Step(Dt,0,0,0);
            benchmark.RecordLine(sample,Dt);
        }
        var runs=sample.Sections(2,3);
        Check(runs.Count==2,"two clean reference sections");
        // A synthetic offset, timed against the real AI. Neither single
        // split claims a gain. Only the combined replay can qualify.
        var example=runs[1] with
        {
            Seconds=Math.Min(runs[0].Seconds,runs[1].Seconds)-.15f,
            Exit=Math.Max(runs[0].Exit,runs[1].Exit),
            Turns=runs[1].Turns.Select(t=>t with {Pass=t.Pass with
                {Offsets=t.Pass.Offsets.Select(v=>Math.Clamp(v+1.9f,-6,6)).ToArray()}}).ToArray()
        };
        var coach=new LineCoach(layout,circuit.Width,car:setup.Car);
        foreach(var turn in example.Turns)
            Check(coach.RestoreSaved(turn.Knot,new(Human:turn.Pass,ExitChecked:true,
                Proposal:turn.Knot==example.Last?example:null)),"saved linked proposal");
        var decisions=LineTrials.VerifyPending(circuit,layout,line,setup,coach.TakePending());
        Check(decisions.Count==2 && decisions.All(d=>d.Linked is {Verified:true} && d.LapGain>.01f),
            "two real private replays failed to prove the connected gain");
        // A poor T1 must not hide a measured T2–T3. Supply the previous
        // approach as part of a longer, losing window over the same exit.
        var lead=sample.Sections(1,3)[^1];
        var longer=lead with {Seconds=lead.Seconds+1,Turns=[lead.Turns[0],..example.Turns],Shorter=example};
        var retry=new LineCoach(layout,circuit.Width,car:setup.Car);
        Check(retry.RestoreSaved(3,new(Proposal:longer)),"longer window setup");
        var shorter=LineTrials.VerifyPending(circuit,layout,line,setup,retry.TakePending());
        Check(shorter.Count==2 && shorter.Select(d=>d.Knot).SequenceEqual([2,3]) &&
            shorter.All(d=>d.Linked is {First:2,Last:3,Verified:true} && d.LapGain>.01f),
            "a losing approach masked a useful suffix or the same gain counted twice");
        foreach(var result in shorter) retry.ApplyTrial(result);
        Check(retry.Learned(2) && retry.Learned(3) && !retry.Learned(1),"wrong bends fitted from shorter trial");
        foreach(var decision in decisions)
        {
            coach.ApplyTrial(decision);
            var lesson=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(coach.Lesson(decision.Knot)))!;
            Check(coach.RestoreSaved(decision.Knot,lesson) && coach.Learned(decision.Knot),"linked adoption reload");
            benchmark.UseDemonstration(decision.Knot,lesson);
        }
        Check(benchmark.DemonstrationCount==2,"both verified turns fitted");
        Console.WriteLine($"Zolder {example.Label(layout)} synthetic offset · AI replay gained at least {decisions[0].Linked!.ReplayGain:F3} s through exit.");
    }
}

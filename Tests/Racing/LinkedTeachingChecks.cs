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
        bool ai=false,bool slow=false)
    {
        float Gate(int k)=>Array.Find(layout.Road,s=>s.Segment==k).Distance;
        float start=Gate(first)-LineCoach.Reach(layout,first)-30;
        float Span(float point)=>(point-start+layout.Length)%layout.Length;
        float finish=Span(Gate(last))+LineCoach.Reach(layout,last)+81;
        float stripe=Span(layout.StartDistance);
        float stop=cut<0?-1:Span(Gate(cut)),swap=handoff<0?-1:Span(Gate(handoff));
        for(float d=0;d<finish;)
        {
            if(d>=stripe) { coach.FinishLap(false); stripe=float.PositiveInfinity; }
            if(d>=stop && stop>=0) { coach.Break(); stop=-1; }
            if(d>=swap && swap>=0) { coach.SwitchDriver(); ai=!ai; swap=-1; }
            float speed=slow?35:ai?40:d<45?39:45;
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
            $"{circuit.Name} T{first+1}–T{last+1} before lap completion, got {linked?.Label}");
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
        for(int i=1;i<=2;i++)
        {
            coach.Break();
            Replay(layout,coach,first,last,ai:true,slow:true);
            // An unmatched approach is not a regression. A genuine off then
            // counts once even if two active gates overlap.
            Check(coach.Lesson(last)!.Regressions==i-1,"unmatched approach counted as a loss");
            coach.Break();
            float start=Array.Find(layout.Road,s=>s.Segment==first).Distance-LineCoach.Reach(layout,first);
            coach.Sample(start-.1f,0,40,true,Dt);
            coach.Sample(start+.2f,0,40,true,Dt);
            coach.Break(failedLine:true);
            Check(linked.Turns.All(t=>coach.Learned(t.Knot)==(i==1) && coach.Lesson(t.Knot)!.Regressions==i),
                "group rollback did not stay together");
        }
        Console.WriteLine($"{circuit.Name} {linked.Label}: clean connected gates, interruption, replay and rollback passed.");
    }

    public static void Run()
    {
        var zolder=Examples.All().Single(c=>c.Name=="Circuit Zolder");
        Sequences(zolder,1,4);
        Sequences(zolder,15,17);
        Sequences(zolder,0,2); // Start/finish is between T1 and T2.
        var ardenne=Examples.All().Single(c=>c.Name=="Ardenne Park");
        Sequences(ardenne,2,5);
        var layout=Geometry.Build(zolder);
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
            $"private long-run verification incomplete ({results.Count} decisions, pending {string.Join(",",coach.TakePending().Where(p=>p.Value.Pending).Select(p=>p.Key+1))})");
        Check(before==(race.Lap,race.Fuel,race.Compound,race.Order,race.AutoDrive,race.BestLap,race.Wear),
            "private push altered long-run state");
        Console.WriteLine($"Zolder Formula Soft · {results.Count} private decisions after three ordinary Long Run laps.");
        VerifyAdoption(zolder,layout);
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
        foreach(var decision in decisions)
        {
            coach.ApplyTrial(decision);
            var lesson=JsonSerializer.Deserialize<CornerLesson>(JsonSerializer.Serialize(coach.Lesson(decision.Knot)))!;
            Check(coach.RestoreSaved(decision.Knot,lesson) && coach.Learned(decision.Knot),"linked adoption reload");
            benchmark.UseDemonstration(decision.Knot,lesson);
        }
        Check(benchmark.DemonstrationCount==2,"both verified turns fitted");
        Console.WriteLine($"Zolder T3–T4 synthetic offset · AI replay gained at least {decisions[0].Linked!.ReplayGain:F3} s through exit.");
    }
}

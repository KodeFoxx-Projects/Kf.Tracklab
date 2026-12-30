using System;
using System.Collections.Generic;
using System.Threading;

namespace TrackLab;

// Evaluate the whole exit with the real driver and tyre model. No scene,
// record writer or user profile is involved in the background simulation.
internal static class LineTrials
{
    internal sealed record Result(Dictionary<int,LineChoice> Choices,float Baseline,float Trial)
    {
        internal bool Recalled {get;init;}
        internal float SecondBaseline {get;init;}
    }

    // Re-drive a saved proposal against an unchanged baseline. The key
    // identifies the circuit and conditions, never the current pace memory.
    // The dry corner scan proposes lines only, then both real timed laps
    // must improve with the selected tyres and starting fuel.
    internal static Result Automatic(Circuit track,Layout layout,RaceLine guide,HardPush.Setup start,
        Dictionary<int,LineChoice>? saved,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        var setup=start.Lines;
        var empty=new Result(new(),0,0);
        if(setup.Active.Count>0 || setup.Choices.Count>0) return empty;
        start=start with {Automatic=true};
        bool wet=setup.Wetness>0;
        Result Confirm(Dictionary<int,LineChoice> changes,bool recalled)
        {
            if(changes.Count==0 || changes.Count>layout.Radii.Length) return empty;
            foreach(var (k,choice) in changes)
                if(!CornerPractice.CanStart(layout,k) || !Enum.IsDefined(choice) || choice==LineChoice.Reference ||
                   choice==LineChoice.Kerb && wet || choice==LineChoice.VLine && !CornerPractice.VLineCandidate(layout,k))
                    return empty;
            var before=HardPush.RunPair(track,layout,guide,start,cancel,new());
            if(!before.Clean) return empty;
            var trial=HardPush.RunPair(track,layout,guide,start,cancel,new(changes));
            return trial.Improves(before)?new(changes,before.First,trial.First)
                {SecondBaseline=before.Second,Recalled=recalled}:empty;
        }
        if(saved!=null && Confirm(saved,true) is {Recalled:true} restored) return restored;
        if(!wet)
        {
            var proposal=Confirm(Evaluate(track,layout,guide,setup.Car,cancel).Choices,false);
            if(proposal.Choices.Count!=0) return proposal;
        }
        // A rolling drill can miss a linked exit or fail to reproduce the
        // session's fuel, tyres and surface. Try the same capped line-only
        // search used in the wet. Both matched flying laps must still win.
        var test=HardPush.Search(track,layout,guide,start,cancel);
        if(!test.Improved) return empty;
        var choices=new Dictionary<int,LineChoice>();
        foreach(var move in test.Changes) if(move.Choice!=LineChoice.Reference) choices.Add(move.Knot,move.Choice);
        return new(choices,test.Baseline.First,test.Winner.First){SecondBaseline=test.Baseline.Second};
    }
    internal sealed record Snapshot(CarClass Car,RunPlan Plan,TyreCompound Compound,float Wetness,float[] Pace,
        SortedDictionary<int,LineChoice> Choices,SortedDictionary<int,CornerLesson> Active,TrackTime Time=TrackTime.Day,
        SessionMode Mode=SessionMode.PracticeDay,float? StartingFuel=null,PaceOrder Order=PaceOrder.Plan);
    internal sealed record Decision(int Knot,CornerLesson Original,CornerPass Reference,float LapGain,float ExitBaseline=0,
        LinkedResult? Linked=null,CornerPass? Human=null,bool Repeated=false);

    // Missing references from a previous session can be tested without
    // borrowing another compound's times or writing synthetic leaderboards.
    internal static List<Decision> VerifyPending(Circuit circuit,Layout layout,RaceLine guide,Snapshot setup,
        SortedDictionary<int,CornerLesson> pending,CancellationToken cancel=default)
    {
        const float dt=1f/120;
        var decisions=new List<Decision>();
        if(pending.Count==0) return decisions;
        var accepted=new SortedDictionary<int,CornerLesson>(setup.Active);
        (float time,LineCoach data,float previous,LineCoach? prior) Run(int laps=1,bool separate=false)
        {
            var car=new HotLap(circuit,layout,guide,setup.Car,setup.Plan,setup.Mode,setup.StartingFuel);
            var log=new LineCoach(layout,circuit.Width,measureExits:true,car:setup.Car);
            float previous=0;
            LineCoach? prior=null;
            if(!car.ConfigureTyres(setup.Compound,setup.Wetness)) return (float.PositiveInfinity,log,0,null);
            car.StartClimate(setup.Time);
            car.LoadLearning(setup.Pace);
            var order=setup.Order is PaceOrder.Push or PaceOrder.Qualifying ? setup.Order :
                setup.Plan==RunPlan.LongRun ? PaceOrder.Push : PaceOrder.Plan;
            foreach(var pair in setup.Choices) car.UseLine(pair.Key,pair.Value);
            foreach(var pair in accepted) car.UseDemonstration(pair.Key,pair.Value,privateTrial:true);
            for(int i=0;i<120*(240+layout.Length*.15f*(2+laps));i++)
            {
                if((i&255)==0) cancel.ThrowIfCancellationRequested();
                // Match an explicit attack order on both private runs. Never
                // borrow a normal long-run or cooldown lap for evidence.
                if(car.FlyingLap && car.Order!=order && !car.SetPaceOrder(order)) break;
                int before=car.Lap;
                car.Step(dt,0,0,0);
                if(!car.LapValid || car.Damage!=0 || car.PitRequested ||
                    car.Lap>=1 && !car.WithinTrackLimits || car.LastCrossingFlying && !car.LastCrossingTimed) break;
                log.TrialLap=car.Lap;
                car.RecordLine(log,dt);
                if(car.Lap!=before && car.LastCrossingTimed)
                {
                    if(--laps==0) return (car.LastLap,log,previous,prior);
                    previous=car.LastLap;
                    if(separate)
                    {
                        prior=log;
                        log=new(layout,circuit.Width,measureExits:true,car:setup.Car);
                    }
                }
            }
            return (float.PositiveInfinity,log,0,null);
        }
        // Prefer a complete connected group to a longer rolling window
        // across a straight. Every candidate includes a measured exit.
        var proposals=new List<LinkedSection>();
        foreach(var lesson in pending.Values)
            for(var proposal=lesson.Proposal;proposal!=null;proposal=proposal.Shorter)
                proposals.Add(proposal);
        if(proposals.Count>0)
        {
            var groups=CornerGroups.Find(layout);
            int Priority(LinkedSection section)
            {
                foreach(var group in groups)
                {
                    if(group[0]==section.First && group[^1]==section.Last) return 2;
                    if(Array.IndexOf(group,section.First)>=0 && Array.IndexOf(group,section.Last)>=0) return 1;
                }
                return 0;
            }
            proposals.Sort((a,b)=>
            {
                int order=Priority(b).CompareTo(Priority(a));
                if(order==0) order=b.Turns.Length.CompareTo(a.Turns.Length);
                return order!=0?order:layout.TurnNumber(a.First).CompareTo(layout.TurnNumber(b.First));
            });
            // A successful group owns its interval. Another overlapping
            // proposal cannot claim the same human gain a second time.
            var claimed=new HashSet<int>();
            int repeats=setup.Plan==RunPlan.LongRun?4:3;
            var baseline=Run(repeats);
            foreach(var section in proposals)
            {
                cancel.ThrowIfCancellationRequested();
                if(!float.IsFinite(baseline.time) || accepted.ContainsKey(section.Last) ||
                    Array.Exists(section.Turns,t=>claimed.Contains(t.Knot))) continue;
                var runs=baseline.data.Sections(section.First,section.Last);
                if(runs.Count<2 || !section.Beats(runs[0]) || !section.Beats(runs[1])) continue;
                var changes=new List<SectionTurn>();
                foreach(var turn in section.Turns)
                {
                    if(accepted.ContainsKey(turn.Knot)) continue;
                    if(!pending.TryGetValue(turn.Knot,out var original) || original.Active ||
                        baseline.data.Lesson(turn.Knot)?.Reference==null) { changes.Clear(); break; }
                    changes.Add(turn);
                }
                if(changes.Count==0) continue;
                foreach(var turn in changes)
                    accepted[turn.Knot]=new(baseline.data.Lesson(turn.Knot)!.Reference,turn.Pass,Active:true,Proposal:section);
                var test=Run(repeats);
                var replay=test.data.Sections(section.First,section.Last);
                float lapGain=Math.Min(baseline.time-test.time,baseline.previous-test.previous);
                if(!float.IsFinite(test.time) || lapGain<=.01f || replay.Count<2 ||
                    !replay[0].Beats(runs[0],.01f) || !replay[1].Beats(runs[1],.01f))
                {
                    foreach(var turn in changes) accepted.Remove(turn.Knot);
                    continue;
                }
                // First prove the line. Compare pedal timing on the same pair
                // of flying laps against both the line and the original plan.
                float pedalGain=0;
                if(changes.TrueForAll(t=>t.Pass.Pedals is {Assist:DriveAssist.Off} &&
                    accepted[t.Knot].Reference!.Pedals!=null))
                {
                    foreach(var turn in changes)
                        accepted[turn.Knot]=accepted[turn.Knot] with {TestingPedals=true};
                    var pedals=Run(repeats);
                    var exits=pedals.data.Sections(section.First,section.Last);
                    if(float.IsFinite(pedals.time) && exits.Count==2 &&
                        pedals.time+.01f<test.time && pedals.previous+.01f<test.previous &&
                        exits[0].Beats(replay[0],.01f) && exits[1].Beats(replay[1],.01f) &&
                        exits[0].Beats(runs[0],.01f) && exits[1].Beats(runs[1],.01f))
                    {
                        pedalGain=Math.Min(replay[0].Seconds-exits[0].Seconds,replay[1].Seconds-exits[1].Seconds);
                        test=pedals;
                        replay=exits;
                        lapGain=Math.Min(baseline.time-test.time,baseline.previous-test.previous);
                    }
                    else foreach(var turn in changes)
                        accepted[turn.Knot]=accepted[turn.Knot] with {TestingPedals=false};
                }
                var link=new LinkedResult(section.First,section.Last,runs[1].Entry,runs[1].Seconds,
                    Math.Min(runs[0].Seconds,runs[1].Seconds)-section.Seconds,
                    Math.Min(runs[0].Seconds-replay[0].Seconds,runs[1].Seconds-replay[1].Seconds))
                    {PedalGain=pedalGain,Conditions=runs[1].Turns[0].Pass.Conditions};
                foreach(var turn in section.Turns) claimed.Add(turn.Knot);
                foreach(var turn in changes)
                    decisions.Add(new(turn.Knot,pending[turn.Knot],accepted[turn.Knot].Reference!,lapGain,
                        Linked:link,Human:turn.Pass));
                baseline=test;
            }
        }
        // A heavy car may still be correcting the same approach after
        // three laps. Only extend a clean run missing a requested split,
        // then give every candidate the same number of flying laps.
        int flying=setup.Plan==RunPlan.LongRun?3:1;
        var best=Run(flying);
        if(!float.IsFinite(best.time)) return decisions;
        if(setup.Plan==RunPlan.LongRun)
            foreach(var (k,lesson) in pending)
                if(lesson.Pending && !lesson.FromPractice && !accepted.ContainsKey(k) && best.data.Lesson(k)?.Reference==null)
                {
                    var settled=Run(5);
                    if(float.IsFinite(settled.time)) { best=settled; flying=5; }
                    break;
                }
        // Test linked corners cumulatively. A locally fast human exit may
        // make the blended AI line worse through the following bend.
        float limit=Vehicle.For(setup.Car).TrackLimit(SurfaceMap.MaxHalfWidth(layout,circuit.Width*.5f));
        foreach(var (k,original) in pending)
        {
            cancel.ThrowIfCancellationRequested();
            if(original.FromPractice || best.data.Lesson(k)?.Reference is not {} reference || accepted.ContainsKey(k) ||
                !original.Pending) continue;
            var human=original.Human??original.Proposal?.Turns[^1].Pass;
            if(human?.Valid(limit)!=true) continue;
            var candidate=original with {Reference=reference,Human=human,Active=true,Proposal=null};
            float gain=0,exitBaseline=0;
            float through=best.data.ThroughTime(k);
            // A live exit candidate still needs the downstream check if
            // the private baseline happens to have a slower corner split.
            bool exitTrial=original.CheckExit || candidate.ExitCandidate;
            if((candidate.Faster || candidate.ExitCandidate) && (!exitTrial || through>reference.Seconds))
            {
                accepted.Add(k,candidate);
                var test=Run(flying);
                if(test.time+.01f<best.time && test.data.Lesson(k)?.Reference is {} improved &&
                    (!exitTrial ? improved.Seconds<reference.Seconds :
                     test.data.ThroughTime(k)>improved.Seconds && test.data.ThroughTime(k)+.01f<through))
                {
                    gain=best.time-test.time;
                    if(exitTrial) exitBaseline=through;
                    best=test;
                }
                else accepted.Remove(k);
            }
            decisions.Add(new(k,original,reference,gain,exitBaseline,Human:original.Human==null?human:null));
        }
        // A sunny forecast is still practice. On the next fixed dry run,
        // compare two separate flying laps against their own baseline laps.
        // A single fast exit, or extra entry speed from elsewhere, cannot win.
        if(setup.Wetness!=0) return decisions;
        bool started=false;
        foreach(var (k,original) in pending)
        {
            if(!original.FromPractice || accepted.ContainsKey(k)) continue;
            if(!started) { best=Run(flying+1,true); started=true; }
            if(!float.IsFinite(best.time) || best.prior==null || best.data.Lesson(k)?.Reference is not {} reference)
                continue;
            float gain=0,through=best.data.ThroughTime(k);
            var candidate=original with {Reference=reference,Active=true};
            bool Wins(LineCoach before,LineCoach after) =>
                before.Lesson(k)?.Reference is {} control && after.Lesson(k)?.Reference is {} trial &&
                Math.Abs(trial.Entry-control.Entry)<=Math.Max(2,control.Entry*.05f) &&
                after.ThroughTime(k)>trial.Seconds && after.ThroughTime(k)+.01f<before.ThroughTime(k);
            if((candidate.Faster || candidate.ExitCandidate) && through>reference.Seconds)
            {
                accepted.Add(k,candidate);
                var test=Run(flying+1,true);
                if(test.prior!=null && test.time+.01f<best.time && test.previous+.01f<best.previous &&
                    Wins(best.data,test.data) && Wins(best.prior,test.prior))
                {
                    gain=Math.Min(best.time-test.time,best.previous-test.previous);
                    best=test;
                }
                else accepted.Remove(k);
            }
            decisions.Add(new(k,original,reference,gain,gain>0?through:0,Repeated:gain>0));
        }
        return decisions;
    }

    // A faster first push can still cost time as the driver gains confidence.
    // Keep the original three-lap gate and check the same run again at five.
    readonly record struct StintTime(float Third,float Total)
    {
        public static StintTime Invalid=>new(float.PositiveInfinity,float.PositiveInfinity);
        public bool Clean=>float.IsFinite(Total);
        public bool Holds(StintTime other)=>Clean && other.Clean &&
            Third<=other.Third+.02f && Total<=other.Total+.02f;
        public bool Improves(StintTime other)=>other.Clean &&
            Third+.02f<other.Third && Total+.02f<other.Total;
    }

    internal static Result Evaluate(Circuit track,Layout layout,RaceLine guide,CarClass car,
        CancellationToken cancel=default)
    {
        const float dt=1f/120;
        var candidates=new List<(float gain,int knot,LineChoice choice,float metres)>();
        var alternatives=new List<(float gain,int knot,LineChoice choice,float metres)>();
        var exits=new List<(float gain,int knot,float metres)>();
        var kerbs=new List<(float gain,int knot,float metres)>();
        for(int k=0;k<layout.Radii.Length;k++)
        {
            cancel.ThrowIfCancellationRequested();
            if (!CornerPractice.CanStart(layout,k)) continue;
            var drill=new CornerPractice(track,layout,guide,car,k);
            float metres=Array.Find(layout.Road,s=>s.Segment==k).Distance;
            float Time(LineChoice choice)
            {
                drill.Retry(choice,false);
                while(!drill.Finished) drill.Step(dt,0,0,0);
                return drill.Valid ? drill.Time : float.PositiveInfinity;
            }
            float baseline=Time(LineChoice.Reference);
            if (!float.IsFinite(baseline)) continue;
            float referenceExit=drill.ExitSpeed;
            float best=baseline,bestExit=referenceExit;
            var winner=LineChoice.Reference;
            foreach(var option in Enum.GetValues<LineChoice>())
            {
                if (option==LineChoice.Reference || option==LineChoice.VLine && !CornerPractice.VLineCandidate(layout,k) ||
                    option==LineChoice.Kerb && !drill.HasInsideKerb) continue;
                float time=Time(option);
                if(option==LineChoice.Kerb)
                {
                    if(drill.ClippedKerb && time+.02f<best && drill.ExitSpeed>=Math.Max(referenceExit,bestExit))
                        kerbs.Add((best-time,k,metres));
                    continue;
                }
                if(option==LineChoice.VLine)
                {
                    if(time+.04f<baseline && drill.ExitSpeed>referenceExit)
                        exits.Add((baseline-time,k,metres));
                    continue;
                }
                if (time<best) { best=time; winner=option; bestExit=drill.ExitSpeed; }
            }
            if (best+.04f<baseline)
                candidates.Add((baseline-best,k,winner,metres));
            // A small isolated gain can pay off over the next straight.
            // Keep at least two physics ticks and preserve exit speed to
            // within 0.1 m/s before spending a lap on these alternatives.
            else if(best+2*dt<baseline && bestExit>=referenceExit-.1f)
                alternatives.Add((baseline-best,k,winner,metres));
        }
        // Avoid stacking two independently tested corrections on one chicane.
        var choices=new Dictionary<int,LineChoice>();
        var used=new List<float>();
        bool Nearby(float metres)=>used.Exists(d=>Math.Abs(MathF.IEEERemainder(metres-d,layout.Length))<180);
        void AddSpaced(List<(float gain,int knot,LineChoice choice,float metres)> options)
        {
            options.Sort((a,b)=>b.gain.CompareTo(a.gain));
            foreach(var c in options)
            {
                if(Nearby(c.metres)) continue;
                choices.Add(c.knot,c.choice);
                used.Add(c.metres);
            }
        }
        AddSpaced(candidates);
        if (choices.Count==0 && exits.Count==0 && alternatives.Count==0 && kerbs.Count==0) return new(choices,0,0);
        StintTime Stint(bool trial,bool learned=false)
        {
            var driver=new HotLap(track,layout,guide,car,RunPlan.Push);
            if (trial) foreach(var pair in choices) driver.UseLine(pair.Key,pair.Value);
            if(learned)
            {
                var memory=driver.ExportLearning();
                for(int i=0;i<memory.Length;i+=2) {memory[i]=.09f;memory[i+1]=1;}
                driver.LoadLearning(memory);
            }
            int remaining=learned ? 5 : 1;
            float total=0,third=0;
            for(int i=0;i<120*(240+layout.Length*.4f);i++)
            {
                if ((i&511)==0) cancel.ThrowIfCancellationRequested();
                int previous=driver.Lap;
                driver.Step(dt,0,0,0);
                if (!driver.LapValid || driver.Damage!=0 || driver.PitRequested || driver.ImpactCount>0 ||
                    driver.Lap>=1 && driver.Tyres is not {Grass:0,Gravel:0,Kerb:<=.5f} ||
                    driver.Lap>=1 && !driver.WithinTrackLimits)
                    return StintTime.Invalid;
                if(previous==driver.Lap || !driver.LastCrossingFlying) continue;
                if(!driver.LastCrossingTimed) return StintTime.Invalid;
                total+=driver.LastLap;
                if(--remaining==2) third=total;
                if(remaining==0) return new(third,total);
            }
            return StintTime.Invalid;
        }
        float reference=Stint(false).Total;
        if(!float.IsFinite(reference)) return new(new(),0,0);
        float proposed=choices.Count>0?Stint(true).Total:reference;
        if (!(proposed+.02f<reference))
        {
            choices.Clear();
            used.Clear();
            proposed=reference;
        }
        // Check each V separately against the fastest clean plan so far.
        // A gain elsewhere on the lap cannot hide a slower experiment.
        exits.Sort((a,b)=>b.gain.CompareTo(a.gain));
        // Bound extra full-lap simulations on long custom circuits.
        int remaining=8;
        foreach(var exit in exits)
        {
            bool replacing=choices.TryGetValue(exit.knot,out var previous);
            if(!replacing && Nearby(exit.metres)) continue;
            if(remaining--==0) break;
            choices[exit.knot]=LineChoice.VLine;
            float trial=Stint(true).Total;
            if(trial+.02f<proposed)
            {
                proposed=trial;
                if(!replacing) used.Add(exit.metres);
            }
            else if(replacing) choices[exit.knot]=previous;
            else choices.Remove(exit.knot);
        }
        // A novice's quicker first lap can turn into a recurring loss
        // once the driver builds confidence. Recheck only the final plan
        // at learned pace, allowing the first braking corrections to settle.
        StintTime? learnedPlan=null;
        if(choices.Count>0)
        {
            var learned=Stint(false,true);
            learnedPlan=Stint(true,true);
            if(!learnedPlan.Value.Holds(learned))
                return new(new(),reference,reference);
        }
        var verified=new Result(choices,reference,proposed);
        if(alternatives.Count==0 || remaining<=0) return CheckKerbs(verified);

        // Test the smaller gains together, against the verified plan on
        // both fresh and learned pace. Never discard an existing winner.
        choices=new(verified.Choices);
        AddSpaced(alternatives);
        if(choices.Count==verified.Choices.Count) return CheckKerbs(verified);
        bool Improves(out float time)
        {
            time=Stint(true).Total;
            if(time+.02f>=proposed) return false;
            learnedPlan??=Stint(false,true);
            return learnedPlan.Value.Clean && Stint(true,true).Improves(learnedPlan.Value);
        }
        if(Improves(out float improved)) return CheckKerbs(new(choices,reference,improved));
        // With no accepted changes, allow one rescue attempt. The largest
        // drill gain can hide a better line elsewhere after learning.
        if(verified.Choices.Count==0 && choices.Count>1 && remaining>1)
        {
            choices.Remove(alternatives[0].knot);
            if(Improves(out improved)) return CheckKerbs(new(choices,reference,improved));
        }
        return CheckKerbs(verified);

        Result CheckKerbs(Result plan)
        {
            if(kerbs.Count==0) return plan;
            choices=new(plan.Choices);
            // Smaller alternatives may have been rejected. Space new trials
            // against only the lines that survived the earlier tests.
            used.Clear();
            foreach(int knot in choices.Keys) used.Add(Array.Find(layout.Road,s=>s.Segment==knot).Distance);
            kerbs.Sort((a,b)=>b.gain.CompareTo(a.gain));
            int budget=3;
            float fresh=plan.Trial;
            var learned=Stint(true,true);
            if(!learned.Clean) return plan;
            foreach(var k in kerbs)
            {
                bool replacing=choices.TryGetValue(k.knot,out var previous);
                if(!replacing && Nearby(k.metres) || previous==LineChoice.VLine) continue;
                if(budget--==0) break;
                choices[k.knot]=LineChoice.Kerb;
                float trial=Stint(true).Total;
                if(trial+.02f<fresh)
                {
                    var experienced=Stint(true,true);
                    if(experienced.Improves(learned))
                    {
                        fresh=trial;
                        learned=experienced;
                        if(!replacing) used.Add(k.metres);
                        continue;
                    }
                }
                if(replacing) choices[k.knot]=previous;
                else choices.Remove(k.knot);
            }
            return new(choices,reference,fresh);
        }
    }
}

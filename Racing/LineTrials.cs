using System;
using System.Collections.Generic;
using System.Threading;

namespace TrackLab;

// Evaluate the whole exit with the real driver and tyre model. No scene,
// record writer or user profile is involved in the background simulation.
internal static class LineTrials
{
    internal sealed record Result(Dictionary<int,LineChoice> Choices,float Baseline,float Trial);
    internal sealed record Snapshot(CarClass Car,RunPlan Plan,TyreCompound Compound,float Wetness,float[] Pace,
        SortedDictionary<int,LineChoice> Choices,SortedDictionary<int,CornerLesson> Active);
    internal sealed record Decision(int Knot,CornerLesson Original,CornerPass Reference,float LapGain,float ExitBaseline=0);

    // Missing references from a previous session can be tested without
    // borrowing another compound's times or writing synthetic leaderboards.
    internal static List<Decision> VerifyPending(Circuit circuit,Layout layout,RaceLine guide,Snapshot setup,
        SortedDictionary<int,CornerLesson> pending,CancellationToken cancel=default)
    {
        const float dt=1f/120;
        var decisions=new List<Decision>();
        if(pending.Count==0 || setup.Plan==RunPlan.LongRun) return decisions;
        var accepted=new SortedDictionary<int,CornerLesson>(setup.Active);
        (float time,LineCoach data) Run()
        {
            var car=new HotLap(circuit,layout,guide,setup.Car,setup.Plan);
            var log=new LineCoach(layout,circuit.Width,measureExits:true,car:setup.Car);
            if(!car.ConfigureTyres(setup.Compound,setup.Wetness)) return (float.PositiveInfinity,log);
            car.LoadLearning(setup.Pace);
            foreach(var pair in setup.Choices) car.UseLine(pair.Key,pair.Value);
            foreach(var pair in accepted) car.UseDemonstration(pair.Key,pair.Value,privateTrial:true);
            for(int i=0;i<120*(240+layout.Length*.4f);i++)
            {
                if((i&255)==0) cancel.ThrowIfCancellationRequested();
                car.Step(dt,0,0,0);
                if(!car.LapValid || car.Damage!=0 || car.PitRequested ||
                    car.Lap>=1 && !car.WithinTrackLimits || car.LastCrossingFlying && !car.LastCrossingTimed) break;
                car.RecordLine(log,dt);
                if(car.Lap>=3 && car.LastCrossingTimed) return (car.LastLap,log);
            }
            return (float.PositiveInfinity,log);
        }
        var best=Run();
        if(!float.IsFinite(best.time)) return decisions;
        // Test linked corners cumulatively. A locally fast human exit may
        // make the blended AI line worse through the following bend.
        foreach(var (k,original) in pending)
        {
            cancel.ThrowIfCancellationRequested();
            if(best.data.Lesson(k)?.Reference is not {} reference || accepted.ContainsKey(k) ||
                !original.Pending || original.Human?.Valid(Vehicle.For(setup.Car).TrackLimit(circuit.Width*.5f))!=true) continue;
            var candidate=original with {Reference=reference,Active=true};
            float gain=0,exitBaseline=0;
            float through=best.data.ThroughTime(k);
            // A live exit candidate still needs the downstream check if
            // the private baseline happens to have a slower corner split.
            bool exitTrial=original.CheckExit || candidate.ExitCandidate;
            if((candidate.Faster || candidate.ExitCandidate) && (!exitTrial || through>reference.Seconds))
            {
                accepted.Add(k,candidate);
                var test=Run();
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
            decisions.Add(new(k,original,reference,gain,exitBaseline));
        }
        return decisions;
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
        float Stint(bool trial,bool learned=false)
        {
            var driver=new HotLap(track,layout,guide,car,RunPlan.Push);
            if (trial) foreach(var pair in choices) driver.UseLine(pair.Key,pair.Value);
            if(learned)
            {
                var memory=driver.ExportLearning();
                for(int i=0;i<memory.Length;i+=2) {memory[i]=.09f;memory[i+1]=1;}
                driver.LoadLearning(memory);
            }
            int remaining=learned ? 3 : 1;
            float total=0;
            for(int i=0;i<120*(240+layout.Length*.4f);i++)
            {
                if ((i&511)==0) cancel.ThrowIfCancellationRequested();
                int previous=driver.Lap;
                driver.Step(dt,0,0,0);
                if (!driver.LapValid || driver.Damage!=0 || driver.PitRequested || driver.ImpactCount>0 ||
                    driver.Lap>=1 && driver.Tyres is not {Grass:0,Gravel:0,Kerb:<=.5f} ||
                    driver.Lap>=1 && !driver.WithinTrackLimits)
                    return float.PositiveInfinity;
                if(previous==driver.Lap || !driver.LastCrossingFlying) continue;
                if(!driver.LastCrossingTimed) return float.PositiveInfinity;
                total+=driver.LastLap;
                if(--remaining==0) return total;
            }
            return float.PositiveInfinity;
        }
        float reference=Stint(false);
        if(!float.IsFinite(reference)) return new(new(),0,0);
        float proposed=choices.Count>0?Stint(true):reference;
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
            float trial=Stint(true);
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
        float learnedPlan=0;
        if(choices.Count>0)
        {
            float learned=Stint(false,true);
            learnedPlan=Stint(true,true);
            if(!float.IsFinite(learned) || learnedPlan>learned+.02f)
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
            time=Stint(true);
            if(time+.02f>=proposed) return false;
            if(learnedPlan==0) learnedPlan=Stint(false,true);
            return float.IsFinite(learnedPlan) && Stint(true,true)+.02f<learnedPlan;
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
            float fresh=plan.Trial, learned=Stint(true,true);
            if(!float.IsFinite(learned)) return plan;
            foreach(var k in kerbs)
            {
                bool replacing=choices.TryGetValue(k.knot,out var previous);
                if(!replacing && Nearby(k.metres) || previous==LineChoice.VLine) continue;
                if(budget--==0) break;
                choices[k.knot]=LineChoice.Kerb;
                float trial=Stint(true);
                if(trial+.02f<fresh)
                {
                    float experienced=Stint(true,true);
                    if(experienced+.02f<learned)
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

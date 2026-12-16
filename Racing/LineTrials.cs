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
    internal sealed record Decision(int Knot,CornerLesson Original,CornerPass Reference,float LapGain);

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
            var log=new LineCoach(layout,circuit.Width);
            if(!car.ConfigureTyres(setup.Compound,setup.Wetness)) return (float.PositiveInfinity,log);
            car.LoadLearning(setup.Pace);
            foreach(var pair in setup.Choices) car.UseLine(pair.Key,pair.Value);
            foreach(var pair in accepted) car.UseDemonstration(pair.Key,pair.Value);
            for(int i=0;i<120*(240+layout.Length*.4f);i++)
            {
                if((i&255)==0) cancel.ThrowIfCancellationRequested();
                car.Step(dt,0,0,0);
                if(!car.LapValid || car.Damage!=0 || car.PitRequested ||
                    car.Tyres is {Grass:>0} or {Gravel:>0} or {Kerb:>.5f}) break;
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
                original.Reference!=null || original.Human?.Valid(circuit.Width*.5f)!=true) continue;
            var candidate=original with {Reference=reference,Active=true};
            float gain=0;
            if(candidate.Faster)
            {
                accepted.Add(k,candidate);
                var test=Run();
                if(test.time+.01f<best.time && test.data.Lesson(k)?.Reference is {} improved &&
                    improved.Seconds<reference.Seconds)
                {
                    gain=best.time-test.time;
                    best=test;
                }
                else accepted.Remove(k);
            }
            decisions.Add(new(k,original,reference,gain));
        }
        return decisions;
    }

    internal static Result Evaluate(Circuit track,Layout layout,RaceLine guide,CarClass car,
        CancellationToken cancel=default)
    {
        const float dt=1f/120;
        var candidates=new List<(float gain,int knot,LineChoice choice,float metres)>();
        for(int k=0;k<layout.Radii.Length;k++)
        {
            cancel.ThrowIfCancellationRequested();
            if (!CornerPractice.CanStart(layout,k)) continue;
            var drill=new CornerPractice(track,layout,guide,car,k);
            float Time(LineChoice choice)
            {
                drill.Retry(choice,false);
                while(!drill.Finished) drill.Step(dt,0,0,0);
                return drill.Valid ? drill.Time : float.PositiveInfinity;
            }
            float baseline=Time(LineChoice.Reference);
            if (!float.IsFinite(baseline)) continue;
            float best=baseline;
            var winner=LineChoice.Reference;
            foreach(var option in Enum.GetValues<LineChoice>())
            {
                if (option==LineChoice.Reference) continue;
                float time=Time(option);
                if (time<best) { best=time; winner=option; }
            }
            if (best+.04f<baseline)
                candidates.Add((baseline-best,k,winner,Array.Find(layout.Road,s=>s.Segment==k).Distance));
        }
        // Avoid stacking two independently tested corrections on one chicane.
        candidates.Sort((a,b)=>b.gain.CompareTo(a.gain));
        var choices=new Dictionary<int,LineChoice>();
        var used=new List<float>();
        foreach(var c in candidates)
        {
            if (used.Exists(d=>Math.Abs(MathF.IEEERemainder(c.metres-d,layout.Length))<180)) continue;
            choices.Add(c.knot,c.choice);
            used.Add(c.metres);
        }
        if (choices.Count==0) return new(choices,0,0);
        float Lap(bool trial)
        {
            var driver=new HotLap(track,layout,guide,car,RunPlan.Push);
            if (trial) foreach(var pair in choices) driver.UseLine(pair.Key,pair.Value);
            for(int i=0;i<120*(240+layout.Length*.4f);i++)
            {
                if ((i&511)==0) cancel.ThrowIfCancellationRequested();
                driver.Step(dt,0,0,0);
                if (!driver.LapValid || driver.Damage!=0 || driver.Tyres is {Grass:>0} or {Gravel:>0} or {Kerb:>.5f})
                    return float.PositiveInfinity;
                if (driver.Lap>=3) return driver.LastCrossingTimed ? driver.LastLap : float.PositiveInfinity;
            }
            return float.PositiveInfinity;
        }
        float reference=Lap(false),proposed=Lap(true);
        if (!float.IsFinite(reference) || !(proposed+.02f<reference)) choices.Clear();
        return new(choices,reference,proposed);
    }
}

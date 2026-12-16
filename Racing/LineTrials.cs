using System;
using System.Collections.Generic;
using System.Threading;

namespace TrackLab;

// Evaluate the whole exit with the real driver and tyre model. No scene,
// record writer or user profile is involved in the background simulation.
internal static class LineTrials
{
    internal sealed record Result(Dictionary<int,LineChoice> Choices,float Baseline,float Trial);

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

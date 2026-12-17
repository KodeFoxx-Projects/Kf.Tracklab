using System;
using System.Collections.Generic;
using System.Threading;

namespace TrackLab;

// Hard Push compares lines under the ordinary Push order. Each attempt owns
// a fresh car and starts from the same saved pace, fuel plan and tyres.
internal static class HardPush
{
    internal sealed record Setup(LineTrials.Snapshot Lines,float Fuel,int Stops);
    internal readonly record struct Pair(float First,float Second)
    {
        internal bool Clean=>First>0 && Second>0 && float.IsFinite(First+Second);
        internal float Best=>Math.Min(First,Second);
        internal bool Improves(Pair reference)=>Clean && reference.Clean &&
            First+.02f<reference.First && Second+.02f<reference.Second;
    }
    internal readonly record struct Move(int Knot,LineChoice Choice);
    internal sealed record Result(Pair Baseline,Pair Winner,Move[] Changes,int Tested,int Invalid,int Linked)
    {
        internal bool Improved=>Changes.Length!=0 && Winner.Improves(Baseline);
        internal float Gain=>Baseline.Best-Winner.Best;
    }
    internal sealed record Progress(int Tested,float Best);
    internal const int Budget=36;

    internal static Result Search(Circuit circuit,Layout layout,RaceLine guide,Setup start,
        CancellationToken cancel=default,Action<Progress>? report=null)
    {
        const float dt=1f/120;
        var setup=start.Lines;
        var choices=new SortedDictionary<int,LineChoice>(setup.Choices);
        Pair Run()
        {
            cancel.ThrowIfCancellationRequested();
            var car=HotLap.PrivatePushCar(circuit,layout,guide,start);
            if(car==null) return default;
            foreach(var pair in choices) if(!car.UseLine(pair.Key,pair.Value)) return default;
            foreach(var pair in setup.Active) car.UseDemonstration(pair.Key,pair.Value);
            float first=0;
            for(int i=0;i<120*(240+layout.Length*.5f);i++)
            {
                if((i&127)==0) cancel.ThrowIfCancellationRequested();
                int before=car.Lap;
                car.Step(dt,0,0,0);
                if(!car.LapValid || car.Damage!=0 || car.PitRequested || car.ImpactCount>0 ||
                    car.Lap>=1 && (!car.WithinTrackLimits || car.Tyres is not {Grass:0,Gravel:0,Kerb:<=.5f}))
                    return default;
                if(before==car.Lap || !car.LastCrossingFlying) continue;
                if(!car.LastCrossingTimed) return default;
                if(first>0) return new(first,car.LastLap);
                first=car.LastLap;
            }
            return default;
        }

        var baseline=Run();
        if(!baseline.Clean) return new(default,default,[],0,0,0);
        var best=baseline;
        int tried=0,invalid=0,linked=0;
        report?.Invoke(new(0,best.Best));
        var turns=new List<(int Knot,float Distance)>();
        int previous=-1;
        foreach(var point in layout.Road)
        {
            if(previous==point.Segment) continue;
            previous=point.Segment;
            if((uint)previous<(uint)layout.Radii.Length && layout.Radii[previous]>0 &&
                (turns.Count==0 || turns[0].Knot!=previous)) turns.Add((previous,point.Distance));
        }
        // Prioritise tight corners, but test a linked change as a unit.
        // A slower first apex can still earn time at the next exit.
        var ranked=new List<int>();
        for(int i=0;i<turns.Count;i++) if(!setup.Active.ContainsKey(turns[i].Knot)) ranked.Add(i);
        ranked.Sort((a,b)=>layout.Radii[turns[a].Knot].CompareTo(layout.Radii[turns[b].Knot]));
        void Set(int k,LineChoice choice)
        {
            if(choice==LineChoice.Reference) choices.Remove(k);
            else choices[k]=choice;
        }
        void Try(int k,LineChoice choice,int next=-1)
        {
            if(tried>=Budget) return;
            var old=choices.GetValueOrDefault(k);
            var partner=choices.GetValueOrDefault(next);
            if(old==choice && (next<0 || partner==LineChoice.LateApex)) return;
            Set(k,choice);
            if(next>=0) { Set(next,LineChoice.LateApex); linked++; }
            var trial=Run();
            if(trial.Improves(best)) best=trial;
            else
            {
                if(!trial.Clean) invalid++;
                Set(k,old);
                if(next>=0) Set(next,partner);
            }
            report?.Invoke(new(tried+1,best.Best));
            tried++;
        }
        foreach(int i in ranked)
        {
            var (k,distance)=turns[i];
            var next=turns[(i+1)%turns.Count];
            float gap=(next.Distance-distance+layout.Length)%layout.Length;
            if(gap>0 && gap<220 && !setup.Active.ContainsKey(next.Knot))
                Try(k,LineChoice.Compromise,next.Knot);
            if(CornerPractice.VLineCandidate(layout,k)) Try(k,LineChoice.VLine);
            if(tried>=Budget/3) break;
        }
        foreach(var option in new[]{LineChoice.LateApex,LineChoice.WideEntry,LineChoice.Kerb,LineChoice.Compromise,LineChoice.Reference})
        foreach(int i in ranked)
        {
            if(tried>=Budget) break;
            int k=turns[i].Knot;
            if(option==LineChoice.Kerb && (setup.Wetness>0 || setup.Compound is TyreCompound.Wet or TyreCompound.Intermediate ||
                CornerPractice.InsideKerb(layout,k)==0)) continue;
            Try(k,option);
        }
        var changes=new List<Move>();
        foreach(var (k,_) in turns)
            if(choices.GetValueOrDefault(k)!=setup.Choices.GetValueOrDefault(k))
                changes.Add(new(k,choices.GetValueOrDefault(k)));
        return new(baseline,best,changes.ToArray(),tried,invalid,linked);
    }
}

public sealed partial class HotLap
{
    // Servicing can change the load without changing the pace programme.
    // Snapshot the fuel actually aboard. NextFuelPlan is a future request.
    internal HardPush.Setup SnapshotForHardPush()=>new(SnapshotForTrials(),Fuel,CompletedStops);

    internal static HotLap? PrivatePushCar(Circuit circuit,Layout layout,RaceLine guide,HardPush.Setup start)
    {
        var setup=start.Lines;
        var car=new HotLap(circuit,layout,guide,setup.Car,setup.Plan);
        if(start.Fuel is not (>0 and <=1) || !car.ConfigureTyres(setup.Compound,setup.Wetness) ||
            !car.SetPaceOrder(PaceOrder.Push)) return null;
        car.Fuel=start.Fuel;
        car.LoadLearning(setup.Pace);
        return car;
    }

    internal bool HardPushBoundary=>_state is State.Box or State.Service ||
        _state==State.Running && Lap>0 && LapTime<=1f/120;

    internal bool SamePushSetup(HardPush.Setup start)
    {
        var setup=start.Lines;
        if(start.Stops!=CompletedStops || Fuel>start.Fuel || setup.Car!=_class || setup.Plan!=_plan ||
            setup.Compound!=Compound || setup.Wetness!=Wetness ||
            setup.Active.Count!=_demonstrations.Count || setup.Choices.Count!=_lines.Count) return false;
        foreach(var pair in setup.Active)
            if(!ReferenceEquals(_demonstrations.GetValueOrDefault(pair.Key),pair.Value)) return false;
        foreach(var pair in setup.Choices)
            if(_lines.GetValueOrDefault(pair.Key)!=pair.Value) return false;
        return true;
    }

    internal bool FitHardPush(HardPush.Setup setup,HardPush.Result result)
    {
        if(!HardPushBoundary || !AutoDrive || !LapValid || PitRequested || Damage>0 || !result.Improved ||
            !SamePushSetup(setup) || Flag is not (TrackFlag.None or TrackFlag.Green)) return false;
        foreach(var change in result.Changes)
            if(!CornerPractice.CanStart(_layout,change.Knot) || !Enum.IsDefined(change.Choice) ||
                change.Choice==LineChoice.Kerb && (!CanClipKerbs || CornerPractice.InsideKerb(_layout,change.Knot)==0)) return false;
        if(!SetPaceOrder(PaceOrder.Push)) return false;
        foreach(var change in result.Changes) UseLine(change.Knot,change.Choice);
        return true;
    }

    internal bool RestoreHardPush(HardPush.Setup setup,HardPush.Result result,PaceOrder order)
    {
        if(!HardPushBoundary) return false;
        foreach(var change in result.Changes)
            if(_lines.GetValueOrDefault(change.Knot)==change.Choice)
                UseLine(change.Knot,setup.Lines.Choices.GetValueOrDefault(change.Knot));
        if(Order==PaceOrder.Push && AutoDrive) SetPaceOrder(order);
        return true;
    }
}

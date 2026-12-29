using System;
using System.Collections.Generic;
using System.Threading;

namespace TrackLab;

// Hard Push compares lines under the ordinary Push order. Each attempt owns
// a fresh car and starts from the same saved pace, fuel plan and tyres.
internal static partial class HardPush
{
    internal sealed record Setup(LineTrials.Snapshot Lines,float Fuel,int Stops)
    {
        // Automatic trials keep the session's programme. Explicit Hard
        // Push still requests Push pace and the full search budget.
        internal bool Automatic {get;init;}
    }
    internal readonly record struct Pair(float First,float Second)
    {
        internal bool Clean=>First>0 && Second>0 && float.IsFinite(First+Second);
        internal float Best=>Math.Min(First,Second);
        internal bool Improves(Pair reference)=>Clean && reference.Clean &&
            First+.02f<reference.First && Second+.02f<reference.Second;
    }
    internal readonly record struct Move(int Knot,LineChoice Choice);
    internal enum PacePlan { Standard, LaterBraking, EarlierPower, ExitPriority, Attack }
    internal sealed record Result(Pair Baseline,Pair Winner,Move[] Changes,int Tested,int Invalid,int Linked)
    {
        internal int PaceTests {get;init;}
        internal SortedDictionary<int,CornerPass>? Chase {get;init;}
        internal PacePlan Pace {get;init;}
        internal Pair BeforePace {get;init;}
        internal string PaceLabel=>Pace switch {
            PacePlan.LaterBraking=>"Later braking",PacePlan.EarlierPower=>"Earlier power",
            PacePlan.ExitPriority=>"Exit priority",PacePlan.Attack=>"Faster approaches and exits",
            _=>"Standard push"};
        internal float PaceGain=>Pace==PacePlan.Standard?0:
            Math.Min(BeforePace.First-Winner.First,BeforePace.Second-Winner.Second);
        internal bool Improved
        {
            get
            {
                if(!Winner.Improves(Baseline)) return false;
                if(Pace==PacePlan.Standard) return Changes.Length!=0 || Chase?.Count>0;
                if(!Enum.IsDefined(Pace) || PaceTests<=0 || !Winner.Improves(BeforePace)) return false;
                return Changes.Length==0?BeforePace==Baseline:BeforePace.Improves(Baseline);
            }
        }
        internal float Gain=>Baseline.Best-Winner.Best;
    }
    internal sealed record Progress(int Tested,float Best);
    const int LineBudget=36;
    internal const int Budget=LineBudget+4;
    internal static bool CanTestPace(LineTrials.Snapshot setup)=>setup.Wetness==0 &&
        setup.Compound is not (TyreCompound.Wet or TyreCompound.Intermediate);

    // Sample the active trajectory's speed gradient. Negative means the
    // braking envelope, positive means power-on. Keep the driver's full
    // safety preview and the same [-18%, +9%] correction limits as Learn.
    internal static float PaceTarget(PacePlan pace,float gradient,float learned)
    {
        float braking=Math.Clamp(-gradient*4,0,1),power=Math.Clamp(gradient*6,0,1);
        float target=pace switch {
            PacePlan.LaterBraking=>.016f*braking,
            PacePlan.EarlierPower=>.018f*power,
            PacePlan.ExitPriority=>.018f*power-.009f*braking,
            PacePlan.Attack=>.018f,
            _=>0};
        return Math.Clamp(target,-.18f-learned,.09f-learned);
    }

    internal static Pair RunPair(Circuit circuit,Layout layout,RaceLine guide,Setup start,
        CancellationToken cancel,SortedDictionary<int,LineChoice> choices,PacePlan pace=PacePlan.Standard,
        SortedDictionary<int,CornerPass>? chase=null)
    {
        const float dt=1f/120;
        cancel.ThrowIfCancellationRequested();
        var car=HotLap.PrivatePushCar(circuit,layout,guide,start,pace);
        if(car==null) return default;
        foreach(var pair in choices) if(!car.UseLine(pair.Key,pair.Value)) return default;
        foreach(var pair in start.Lines.Active) car.UseDemonstration(pair.Key,pair.Value);
        car.SetChase(chase);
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

    internal static Result Search(Circuit circuit,Layout layout,RaceLine guide,Setup start,
        CancellationToken cancel=default,Action<Progress>? report=null,SortedDictionary<int,CornerPass>? chase=null)
    {
        if(chase!=null) return ChaseSearch(circuit,layout,guide,start,cancel,report,chase);
        var setup=start.Lines;
        int budget=start.Automatic?12:LineBudget;
        var choices=new SortedDictionary<int,LineChoice>(setup.Choices);
        Pair Run(PacePlan pace=PacePlan.Standard)=>RunPair(circuit,layout,guide,start,cancel,choices,pace);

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
            if(layout.TurnNumber(previous)>0 &&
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
            if(tried>=budget) return;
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
            if(tried>=budget/3) break;
        }
        foreach(var option in new[]{LineChoice.LateApex,LineChoice.WideEntry,LineChoice.Kerb,LineChoice.Compromise,LineChoice.Reference})
        foreach(int i in ranked)
        {
            if(tried>=budget) break;
            int k=turns[i].Knot;
            if(option==LineChoice.Kerb && (setup.Wetness>0 || setup.Compound is TyreCompound.Wet or TyreCompound.Intermediate ||
                CornerPractice.InsideKerb(layout,k)==0)) continue;
            Try(k,option);
        }
        var changes=new List<Move>();
        foreach(var (k,_) in turns)
            if(choices.GetValueOrDefault(k)!=setup.Choices.GetValueOrDefault(k))
                changes.Add(new(k,choices.GetValueOrDefault(k)));
        // All four pace probes use exactly the same winning lines. A faster
        // first lap cannot hide overheated tyres or a slower second one.
        var beforePace=best;
        var pace=PacePlan.Standard;
        int paceTests=0;
        if(!start.Automatic && CanTestPace(setup))
        foreach(var option in new[]{PacePlan.LaterBraking,PacePlan.EarlierPower,PacePlan.ExitPriority,PacePlan.Attack})
        {
            var trial=Run(option);
            if(!trial.Clean) invalid++;
            else if(trial.Improves(beforePace) && trial.First<best.First && trial.Second<best.Second)
            {
                best=trial;
                pace=option;
            }
            paceTests++;
            tried++;
            report?.Invoke(new(tried,best.Best));
        }
        cancel.ThrowIfCancellationRequested();
        return new(baseline,best,changes.ToArray(),tried,invalid,linked)
            {BeforePace=beforePace,PaceTests=paceTests,Pace=pace};
    }
}

public sealed partial class HotLap
{
    // Never seed the confidence or pace memory with a private test target.
    internal HardPush.PacePlan PushPace {get;private set;}
    bool _restorePushOrder;
    float PushPaceAt(float gradient,float learned)
    {
        if(!AutoDrive || Order!=PaceOrder.Push || PitRequested || !LapValid || Damage>0 || !WithinTrackLimits ||
            Flag is not (TrackFlag.None or TrackFlag.Green) || ManagingHeat || _heatRelief>.01f ||
            _lineRelief>.05f || CoachedKnot>=0 || DebrisSeconds>0 || Wetness!=0 || TrackWetness>0 || Rainfall>0 ||
            Compound is TyreCompound.Wet or TyreCompound.Intermediate) return 0;
        return HardPush.PaceTarget(PushPace,gradient,learned);
    }

    // Servicing can change the load without changing the pace programme.
    // Snapshot the fuel actually aboard. NextFuelPlan is a future request.
    internal HardPush.Setup SnapshotForHardPush()=>new(SnapshotForTrials(),Fuel,CompletedStops);

    internal void RemoveAutomatic(Dictionary<int,LineChoice> applied)
    {
        foreach(var (k,choice) in applied)
            if(_lines.GetValueOrDefault(k)==choice) UseLine(k,LineChoice.Reference);
    }

    internal static HotLap? PrivatePushCar(Circuit circuit,Layout layout,RaceLine guide,HardPush.Setup start,
        HardPush.PacePlan pace=HardPush.PacePlan.Standard)
    {
        var setup=start.Lines;
        if(start.Fuel is not (>0 and <=1)) return null;
        var car=new HotLap(circuit,layout,guide,setup.Car,setup.Plan,setup.Mode,start.Fuel);
        if(!Enum.IsDefined(pace) ||
            pace!=HardPush.PacePlan.Standard && !HardPush.CanTestPace(setup) ||
            !car.ConfigureTyres(setup.Compound,setup.Wetness) ||
            !car.SetPaceOrder(start.Automatic && setup.Plan!=RunPlan.LongRun?PaceOrder.Plan:PaceOrder.Push)) return null;
        car.StartClimate(setup.Time);
        car.PushPace=pace;
        car.LoadLearning(setup.Pace);
        return car;
    }

    internal bool HardPushBoundary=>_state is State.Box or State.Service ||
        _state==State.Running && Lap>0 && LapTime<=1f/120;

    internal bool SamePushSetup(HardPush.Setup start)
    {
        var setup=start.Lines;
        if(_chase!=null || PushPace!=HardPush.PacePlan.Standard || start.Stops!=CompletedStops || Fuel>start.Fuel ||
            setup.Car!=_class || setup.Plan!=_plan || setup.Mode!=Mode || setup.StartingFuel!=StartingFuel ||
            setup.Wetness==0 && (TrackWetness>0 || Rainfall>0) ||
            setup.Compound!=Compound || setup.Wetness!=Wetness || setup.Time!=TimeOfDay ||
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
            result.Pace!=HardPush.PacePlan.Standard && !HardPush.CanTestPace(setup.Lines) ||
            !SamePushSetup(setup) || Flag is not (TrackFlag.None or TrackFlag.Green)) return false;
        if(result.Chase is {} chase)
        {
            if(chase.Count==0 || result.Changes.Length!=0 || result.Pace!=HardPush.PacePlan.Standard) return false;
            foreach(var (k,pass) in chase)
                if(_layout.TurnNumber(k)<=0 || pass==null || !pass.Valid(_car.TrackLimit(_halfWidth))) return false;
        }
        foreach(var change in result.Changes)
            if(!CornerPractice.CanStart(_layout,change.Knot) || !Enum.IsDefined(change.Choice) ||
                change.Choice==LineChoice.Kerb && (!CanClipKerbs || CornerPractice.InsideKerb(_layout,change.Knot)==0)) return false;
        if(!SetPaceOrder(PaceOrder.Push)) return false;
        _restorePushOrder=true;
        PushPace=result.Pace;
        SetChase(result.Chase);
        foreach(var change in result.Changes) UseLine(change.Knot,change.Choice);
        return true;
    }

    internal bool RestoreHardPush(HardPush.Setup setup,HardPush.Result result,PaceOrder order)
    {
        // A cancellation or takeover drops the pace overlay immediately.
        // A lateral target must still wait for a safe crossing.
        PushPace=HardPush.PacePlan.Standard;
        if(_restorePushOrder && Order==PaceOrder.Push && Enum.IsDefined(order)) Order=order;
        // A later restore at the stripe must not undo a new push request.
        _restorePushOrder=false;
        if(!HardPushBoundary && (result.Changes.Length!=0 || result.Chase?.Count>0)) return false;
        SetChase(null);
        foreach(var change in result.Changes)
            if(_lines.GetValueOrDefault(change.Knot)==change.Choice)
                UseLine(change.Knot,setup.Lines.Choices.GetValueOrDefault(change.Knot));
        return true;
    }
}

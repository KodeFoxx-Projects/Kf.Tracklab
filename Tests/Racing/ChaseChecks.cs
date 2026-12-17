using System.Numerics;
using TrackLab;

static class ChaseChecks
{
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Chase my line · "+detail);
    }

    public static void Run()
    {
        var circuit=Examples.All().Single(c=>c.Name=="Meadow Club");
        var layout=Geometry.Build(circuit);
        var guide=new RaceLine(circuit,layout);
        var live=new HotLap(circuit,layout,guide,CarClass.Formula,RunPlan.Push);
        Check(live.ConfigureTyres(TyreCompound.Soft,0) && live.SetPaceOrder(PaceOrder.Conserve),"setup");
        var setup=live.SnapshotForHardPush();
        var original=live.PlannedTrajectory();
        // A synthetic outside-inside-outside pass at three consecutive bends.
        // Only the middle turn should survive the complete two-lap comparison.
        CornerPass Pass(int knot,float inside,float speed=40)
        {
            var offsets=Enumerable.Range(0,CornerPass.Steps+1)
                .Select(i=>inside*MathF.Cos((2f*i/CornerPass.Steps-1)*MathF.PI)).ToArray();
            return new(2*LineCoach.Reach(layout,knot)/speed,speed,speed,offsets,
                Enumerable.Repeat(speed,CornerPass.Steps+1).ToArray());
        }
        var turns=new SortedDictionary<int,CornerPass>{{3,Pass(3,-6)},{4,Pass(4,6)},{5,Pass(5,-6)}};
        var bad=new SortedDictionary<int,CornerPass>{
            {-1,Pass(4,6)}, {1,Pass(1,20)}, {2,Pass(2,2,float.NaN)}, {3,Pass(3,3) with {Offsets=[0]}}};
        var rejected=HardPush.Search(circuit,layout,guide,setup,chase:bad);
        Check(!rejected.Improved && rejected.Tested==0 && !live.FitHardPush(setup,rejected),"bad passes were fitted");

        using var cancel=new CancellationTokenSource();
        bool stopped=false;
        try { HardPush.Search(circuit,layout,guide,setup,cancel.Token,p=>{if(p.Tested==1) cancel.Cancel();},turns); }
        catch(OperationCanceledException) { stopped=true; }
        Check(stopped && live.SamePushSetup(setup),"cancelled chase changed live car");

        turns.Add(2,bad[2]); // An invalid neighbouring pass cannot erase a clean turn.
        var result=HardPush.Search(circuit,layout,guide,setup,chase:turns);
        Check(result.Improved && result.Linked>0 && result.Tested<=HardPush.Budget &&
            result.Changes.Length==0 && result.Chase is {Count:1} && result.Chase.ContainsKey(4) &&
            result.Winner.Improves(result.Baseline),"linked search did not isolate the faster turn");
        var slower=new SortedDictionary<int,CornerPass>{{4,Pass(4,6,25)}};
        Check(HardPush.RunPair(circuit,layout,guide,setup,default,setup.Lines.Choices,chase:slower)==result.Winner,
            "copied human velocity instead of driving the same offsets");
        Check(live.Order==PaceOrder.Conserve && live.PlannedTrajectory()==original && live.BestLap==0,
            "private comparison affected live timing or trajectory");
        Check(live.FitHardPush(setup,result),"verified chase failed to fit in the box");
        var fitted=live.PlannedTrajectory();
        float shift=original.Line.Zip(fitted.Line,Vector2.Distance).Max();
        Check(shift is >.4f and <=3.61f && !original.Speeds.SequenceEqual(fitted.Speeds) &&
            fitted.Line[0]==fitted.Line[^1],"nontrivial path and new braking envelope");
        for(int i=0;i<120*90 && live.Lap==0;i++) live.Step(1f/120,0,0,0);
        Check(live.HardPushBoundary && live.Lap==1 && live.DrivingLine.SequenceEqual(fitted.Line),
            "first flying lap missing the verified line");
        Check(live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.Order==PaceOrder.Conserve &&
            live.PlannedTrajectory()==original && live.SamePushSetup(setup),"original line, braking and pace restored");
        Console.WriteLine($"Meadow Club chase · T4 · {result.Baseline.Best:F3} → {result.Winner.Best:F3} s · {shift:F2} m shift");
    }
}

using TrackLab;

static class HardPushChecks
{
    const float Dt=1f/120;
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Hard Push: "+detail);
    }

    public static void Run()
    {
        foreach(var circuit in Examples.All().Where(c=>c.Name is "Meadow Club" or "Circuit Zolder" or "Ardenne Park"))
        {
            var layout=Geometry.Build(circuit);
            var line=new RaceLine(circuit,layout);
            var live=new HotLap(circuit,layout,line,CarClass.Formula,RunPlan.Push);
            Check(live.ConfigureTyres(TyreCompound.Soft,0) && live.SetPaceOrder(PaceOrder.Conserve),"prepare live car");
            var initial=(live.Fuel,live.Compound,live.TyreTemp,live.Wear,live.Order,live.Position,live.BestLap);
            var setup=live.SnapshotForHardPush();
            HardPush.Progress? last=null;
            var result=HardPush.Search(circuit,layout,line,setup,report:progress=>
            {
                Check(last==null || progress.Tested>last.Tested && progress.Best<=last.Best,"best-so-far regression");
                last=progress;
            });
            Check(initial==(live.Fuel,live.Compound,live.TyreTemp,live.Wear,live.Order,live.Position,live.BestLap) &&
                live.ExportLearning().SequenceEqual(setup.Lines.Pace) && live.SamePushSetup(setup),"private trials changed live state");
            Check(result.Tested is >0 and <=HardPush.Budget && result.Linked>0 && result.Improved &&
                result.Winner.Best==last?.Best,"no repeatable linked search on "+circuit.Name);
            Console.WriteLine($"{circuit.Name} · Hard Push private AI {result.Baseline.Best:F3} → {result.Winner.Best:F3} s · {result.Tested} tests incl. {result.Linked} linked");
            if(circuit.Name!="Meadow Club") continue;
            using var cancel=new CancellationTokenSource();
            bool stopped=false;
            try { HardPush.Search(circuit,layout,line,setup,cancel.Token,p=>{if(p.Tested==1) cancel.Cancel();}); }
            catch(OperationCanceledException) { stopped=true; }
            Check(stopped && live.SamePushSetup(setup),"cancelled experiment fitted");
            var noGain=result with {Winner=result.Baseline};
            Check(!live.FitHardPush(setup,noGain) &&
                !live.FitHardPush(setup,result with {Winner=new(result.Baseline.First-1,result.Baseline.Second+.01f)}),
                "tie or one lucky lap applied");
            Check(!live.FitHardPush(setup,result with {Winner=new(float.NaN,1)}) &&
                !live.FitHardPush(setup,result with {Changes=[new(-1,LineChoice.Kerb)]}),"invalid trial applied");
            live.AutoDrive=false;
            Check(!live.FitHardPush(setup,result),"manual takeover ignored");
            live.AutoDrive=true;
            Check(live.ConfigureTyres(TyreCompound.Wet,.7f) && !live.FitHardPush(setup,result),"different surface accepted");
            Check(live.ConfigureTyres(TyreCompound.Soft,0),"reset surface");
            for(int i=0;i<120*250 && !(live.FlyingLap && live.LapTime>1);i++) live.Step(Dt,0,0,0);
            Check(!live.FitHardPush(setup,result) && live.Order==PaceOrder.Conserve,"mid-turn change");
            void Cross()
            {
                int lap=live.Lap;
                for(int i=0;i<120*180 && live.Lap==lap;i++) live.Step(Dt,0,0,0);
                Check(live.Lap==lap+1 && live.HardPushBoundary && live.LastCrossingTimed,"missing live boundary");
            }
            Cross();
            Check(live.FitHardPush(setup,result) && live.Order==PaceOrder.Push && !live.SamePushSetup(setup),
                "no verified changes at stripe");
            for(int i=0;i<60;i++) live.Step(Dt,0,0,0);
            Check(!live.RestoreHardPush(setup,result,PaceOrder.Conserve),"mid-turn rollback");
            Cross();
            Check(live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.Order==PaceOrder.Conserve &&
                live.SamePushSetup(setup),"original lines and pace not restored");
            Check(live.FitHardPush(setup,result) && live.SetPaceOrder(PaceOrder.Qualifying) &&
                live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.Order==PaceOrder.Qualifying,
                "rollback overrode a newer qualifying instruction");
            Check(live.QueueFuel(RunPlan.LongRun),"queue a different service fuel load");
            live.RequestPit();
            for(int i=0;i<120*220 && live.CompletedStops==0;i++) live.Step(Dt,0,0,0);
            Check(live.CompletedStops==1 && live.Fuel>.99f && !live.SamePushSetup(setup),"stale pre-service test");
            Check(live.QueueFuel(RunPlan.Qualifying),"queue the next stop");
            var serviced=live.SnapshotForHardPush();
            var clone=HotLap.PrivatePushCar(circuit,layout,line,serviced);
            Check(clone!=null && clone.Fuel==live.Fuel && clone.Fuel!=live.FuelTarget &&
                clone.Fuel!=HotLap.FuelFor(layout,RunPlan.Push) && clone.Order==PaceOrder.Push,
                "private push copied a future load or initial plan instead of serviced fuel");
        }
    }
}

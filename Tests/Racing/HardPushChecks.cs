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
        foreach(var plan in Enum.GetValues<HardPush.PacePlan>())
        foreach(float gradient in new[]{-1f,0f,.7f})
        foreach(float learned in new[]{-.18f,-.175f,0f,.086f,.09f})
        {
            float delta=HardPush.PaceTarget(plan,gradient,learned);
            Check(learned+delta is >=-.18f and <=.09f,"temporary pace exceeds the driver's learned range");
            if(plan==HardPush.PacePlan.Standard || plan==HardPush.PacePlan.LaterBraking && gradient>=0 ||
                plan==HardPush.PacePlan.EarlierPower && gradient<=0)
                Check(delta==0,"a targeted pace change affected the wrong phase");
        }
        foreach(var circuit in Examples.All().Where(c=>c.Name is "Meadow Club" or "Circuit Zolder" or "Briarfall Park"))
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
            Check(result.PaceTests==4 && result.BeforePace.Clean &&
                (result.Pace==HardPush.PacePlan.Standard?result.Winner==result.BeforePace:
                result.Winner.Improves(result.BeforePace) && result.PaceGain>.02f),"pace did not beat both line-only passes");
            Console.WriteLine($"{circuit.Name} · Hard Push private AI {result.Baseline.Best:F3} → {result.BeforePace.Best:F3} → {result.Winner.Best:F3} s · {result.Tested} tests incl. {result.Linked} linked, {result.PaceTests} pace · {result.PaceLabel}");
            if(circuit.Name!="Meadow Club") continue;
            Check(result.Pace!=HardPush.PacePlan.Standard && result.Changes.Length>0,"no measurable combined improvement");
            var moves=new SortedDictionary<int,LineChoice>(setup.Lines.Choices);
            foreach(var move in result.Changes) moves[move.Knot]=move.Choice;
            Check(HardPush.RunPair(circuit,layout,line,setup,default,moves,result.Pace)==result.Winner &&
                HardPush.RunPair(circuit,layout,line,setup,default,moves)==result.BeforePace,
                "re-running the winning lines with and without pace did not reproduce both laps");
            using var cancel=new CancellationTokenSource();
            bool stopped=false;
            try { HardPush.Search(circuit,layout,line,setup,cancel.Token,p=>{if(p.Tested==1) cancel.Cancel();}); }
            catch(OperationCanceledException) { stopped=true; }
            Check(stopped && live.SamePushSetup(setup),"cancelled experiment fitted");
            using var finalCancel=new CancellationTokenSource();
            stopped=false;
            try { HardPush.Search(circuit,layout,line,setup,finalCancel.Token,p=>{if(p.Tested==result.Tested) finalCancel.Cancel();}); }
            catch(OperationCanceledException) { stopped=true; }
            Check(stopped && live.SamePushSetup(setup),"cancellation on the final pace probe was ignored");
            var noGain=result with {Winner=result.Baseline};
            Check(!live.FitHardPush(setup,noGain) &&
                !live.FitHardPush(setup,result with {Winner=new(result.Baseline.First-1,result.Baseline.Second+.01f)}),
                "tie or one lucky lap applied");
            Check(!live.FitHardPush(setup,result with {Winner=new(float.NaN,1)}) &&
                !live.FitHardPush(setup,result with {Changes=[new(-1,LineChoice.Kerb)]}),"invalid trial applied");
            Check(!live.FitHardPush(setup,result with {Pace=(HardPush.PacePlan)99}) &&
                !live.FitHardPush(setup,result with {Winner=new(result.Winner.First,result.BeforePace.Second)}),
                "unrecognised or one-lap pace gain fitted");
            var stale=new HardPush.Result(result.Baseline,result.Winner,[],1,0,0) {
                Chase=new(){[-1]=new(5,20,20,[],[])} };
            Check(!live.FitHardPush(setup,stale) && live.SamePushSetup(setup),"malformed chase fitted");
            var paceOnly=HardPush.RunPair(circuit,layout,line,setup,default,setup.Lines.Choices,result.Pace);
            var standalone=new HardPush.Result(result.Baseline,paceOnly,[],1,0,0)
                {BeforePace=result.Baseline,Pace=result.Pace,PaceTests=1};
            Check(live.FitHardPush(setup,standalone) && !live.SamePushSetup(setup) &&
                live.RestoreHardPush(setup,standalone,PaceOrder.Conserve) && live.SamePushSetup(setup),
                "verified pace-only experiment did not apply and restore");
            live.SetRain(.2f);
            Check(!live.FitHardPush(setup,result),"dry setup accepted after rain started");
            live.SetRain(0);
            live.AutoDrive=false;
            Check(!live.FitHardPush(setup,result),"manual takeover ignored");
            live.AutoDrive=true;
            Check(live.ConfigureTyres(TyreCompound.Wet,.7f) && !live.FitHardPush(setup,result),"different surface accepted");
            var wet=live.SnapshotForHardPush();
            Check(!HardPush.CanTestPace(wet.Lines) && !live.FitHardPush(wet,result) &&
                HotLap.PrivatePushCar(circuit,layout,line,wet,result.Pace)==null,
                "dry pace target on wet tyres");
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
            var learnedBefore=live.ExportLearning();
            Check(live.FitHardPush(setup,result) && live.Order==PaceOrder.Push && !live.SamePushSetup(setup) &&
                live.PushPace==result.Pace && learnedBefore.SequenceEqual(live.ExportLearning()),
                "no verified changes at stripe");
            for(int i=0;i<60;i++) live.Step(Dt,0,0,0);
            Check(!live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.PushPace==HardPush.PacePlan.Standard &&
                live.Order==PaceOrder.Conserve,"cancellation must restore pace immediately but defer line changes");
            Check(live.SetPaceOrder(PaceOrder.Push),"new order while waiting for the line reset");
            Cross();
            Check(live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.Order==PaceOrder.Push &&
                live.SamePushSetup(setup),"deferred line restoration overrode a new push order");
            Check(live.SetPaceOrder(PaceOrder.Conserve),"prepare takeover order");
            Check(live.FitHardPush(setup,result),"prepare takeover");
            live.AutoDrive=false;
            Check(live.RestoreHardPush(setup,result,PaceOrder.Conserve) && live.PushPace==HardPush.PacePlan.Standard &&
                !live.AutoDrive && live.Order==PaceOrder.Conserve && live.SamePushSetup(setup),"takeover left temporary pace active");
            live.AutoDrive=true;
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
        ChaseChecks.Run();
    }
}

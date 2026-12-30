using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    bool pitPanel,focusPitTyres;
    int planLaps=2,remainingLaps, planType=1,scheduled, damageEvent;
    int startStintLap;
    bool interruptedLap,preparingLap,wallTyres;
    PaceOrder? resumePace;
    int notedStops,serviceStartTick;
    TyreCompound[] choicesForStop=[];
    string[] fitLabels=[],stopLabels=[],loadLabels=[];
    static readonly string[] StintChoices=["Prep + qualify","Push","Conserve","Push + cool"];
    void StopStrategy()
    {
        remainingLaps=0;
        interruptedLap=preparingLap=false;
        resumePace=null;
        challenge=null;
        race.CancelCoaching();
        bend=-1;
    }
    bool OfferPreparation=>OrderAvailable && resumePace==null && (race.TyreReadiness=="Cool down" ||
        race.TyreReadiness=="Preparing tyres" && race.Lap==0 && race.QualifyingQueued);

    void AddPreparation()
    {
        if(!OfferPreparation) return;
        PauseRace(false);
        bool hot=race.TyreReadiness=="Cool down";
        resumePace=race.Order;
        if(!hot) race.SetFirstLapTimed(false);
        // On the out-lap, withdrawing the immediate qualifying request
        // restores the full untimed warm-up before the next flying lap.
        GiveOrder(hot?PaceOrder.Conserve:PaceOrder.Plan,true);
        Brief(hot?"Cool down to recover grip. Resume the requested pace at a clear crossing.":
            "One more warm-up lap before qualifying.");
    }
    void ToggleFirstLap()
    {
        if(changingWeather || !race.SetFirstLapTimed(!race.NextLapTimed)) return;
        playtest?.Write("timing",$"firstLapTimed={race.NextLapTimed} · "+DrivingContext());
        QueueRedraw();
    }
    void ResetStrategy()
    {
        pitPanel=false;
        choicesForStop=TyreOptions.For(carClass);
        fitLabels=Array.ConvertAll(choicesForStop,t=>t.ToString());
        stopLabels=["Auto",..fitLabels];
        loadLabels=Array.ConvertAll(Enum.GetValues<RunPlan>(),plan=>
            (plan switch { RunPlan.LongRun=>"Long", RunPlan.Push=>"Push", _=>"Quali" })+
            $"  {HotLap.FuelFor(layout,plan)*100:F0}%");
        notedStops=race.CompletedStops;
        wallTyres=false;
        StopStrategy();
        damageEvent=race.DamageEvent;
        ResetCoaching();
    }
    void PickStopFuel(RunPlan plan)
    {
        if(!race.QueueFuel(plan))
        {
            Notify("The car cannot leave the box with this fuel load.");
            return;
        }
        Brief($"Next stop · {race.FuelTarget*100:F0}% fuel · {race.NextCompound}");
        QueueRedraw();
    }
    void RecordService()
    {
        serviceStartTick=runTick;
        var job=race.LastService;
        Brief(FormattableString.Invariant($"Stop · {job.Reason} · {job.Duration:F1} s · {job.OldSet} → {job.NewSet} · fuel {job.FuelBefore:P0} → {job.FuelAfter:P0}"));
        playtest?.Write("pit",FormattableString.Invariant($"service start · reason={job.Reason} damage={job.Damage} seconds={job.Duration:F1} · {DrivingContext()}"));
    }
    void PickStopTyres(TyreCompound compound,bool manual=true)
    {
        bool box=race.Phase=="PIT BOX";
        if(!(box?race.ConfigureTyres(compound,race.Wetness):race.QueueTyres(compound,manual)))
        {
            if(manual) Notify("Insufficient grip to leave the box on this compound.");
            return;
        }
        if(box)
        {
            wallTyres|=manual;
            model.SetCompound(race.Compound); // FIT NOW is available while paused.
        }
        Brief((box?"Fitted ":"Next stop · ")+compound+(manual?"":" · qualifying selection"));
        QueueRedraw();
    }
    void QualifyingTyres()
    {
        if(!explicitTyres && !wallTyres && !race.ManualStopTyres && carClass!=CarClass.Truck &&
            race.NextCompound is TyreCompound.Hard or TyreCompound.Medium)
            PickStopTyres(TyreCompound.Soft,false);
    }
    // The first request leaves the car running. The same binding on the
    // approach, or in the starting box, takes the driver to the fitted set.
    bool PitTyreChoice=>race.Phase=="PIT BOX" || race.PitRequested && race.Phase!="SERVICE";
    void PitAction()
    {
        if(practice!=null || inRecovery || race.StagingCrash || race.NeedsRecovery) return;
        if(race.Phase=="SERVICE")
        {
            Notify($"Service in progress · Fitting {race.NextCompound}");
            return;
        }
        if(!PitTyreChoice) { Box(); return; }
        if(!pitPanel) TogglePitPanel();
        focusPitTyres=true;
        padArea=default;
        QueueRedraw();
    }
    void TogglePitPanel()
    {
        if(practice!=null || inRecovery || race.StagingCrash || race.NeedsRecovery) return;
        if(pitPanel) { PauseRace(false); return; }
        PauseRace(true); pitPanel=true; focusPitTyres=false;
        targets.Clear();
        QueueRedraw();
    }
    void ScheduleStint()
    {
        PauseRace(false);
        if(!CanGiveOrder) return;
        StopStrategy();
        scheduled=planType;
        remainingLaps=planLaps;
        startStintLap=race.Lap+1;
        // A qualifying order in the pits prepares tyres automatically. If
        // the clock is already running, prepare for the rest of this lap.
        preparingLap=scheduled==0 && race.FlyingLap;
        if(preparingLap) QualifyingTyres();
        var pace=scheduled switch {
            0 when !preparingLap=>PaceOrder.Qualifying, 1 or 3=>PaceOrder.Push, _=>PaceOrder.Conserve
        };
        GiveOrder(pace,true);
        Brief($"{StintChoices[scheduled]} · {planLaps} full timed laps from lap {startStintLap}, then box");
        if(messagePriority<2)
        {
            Radio(planLaps.ToString(),"stintlaps",reading:planLaps.ToString());
            Radio("","stintreply",true);
        }
    }
    void ObserveStrategy()
    {
        if(notedStops!=race.CompletedStops)
        {
            notedStops=race.CompletedStops;
            wallTyres=false;
            float seconds=(runTick-serviceStartTick)/120f;
            Brief(FormattableString.Invariant($"Release · {race.LastService.Reason} · {seconds:F2} s · {race.Compound} · fuel {race.Fuel:P0}"));
            playtest?.Write("pit",FormattableString.Invariant($"service complete · reason={race.LastService.Reason} seconds={seconds:F3} · {DrivingContext()}"));
        }
        if(remainingLaps==0 && resumePace==null) return;
        if(!race.AutoDrive || race.NeedsRecovery || race.FinishRequested || race.StagingCrash || race.Damage>0)
            StopStrategy();
        else if(race.Flag is TrackFlag.Yellow or TrackFlag.DoubleYellow or TrackFlag.Striped)
            interruptedLap=true;
    }
    void AdvanceStrategy()
    {
        if(resumePace is PaceOrder resume)
        {
            if(!CanGiveOrder || race.Flag is not (TrackFlag.None or TrackFlag.Green) || race.TyreReadiness=="Cool down") return;
            resumePace=null;
            interruptedLap=false;
            GiveOrder(resume,true);
            return;
        }
        if(remainingLaps==0) return;
        bool clean=!interruptedLap && race.LastCrossingTimed;
        interruptedLap=false;
        if(!CanGiveOrder || race.Flag is not (TrackFlag.None or TrackFlag.Green)) return;
        if(preparingLap)
        {
            if(race.TyreReadiness=="Cool down") return;
            preparingLap=false;
            GiveOrder(PaceOrder.Qualifying,true);
            return;
        }
        if(!clean || race.Lap<=startStintLap) return;
        if(--remainingLaps>0)
        {
            Brief($"{StintChoices[scheduled]} · {remainingLaps} timed laps left");
            return;
        }
        if(scheduled==3) GiveOrder(PaceOrder.Conserve,true);
        Box();
    }
    void ParkCar()
    {
        if(!race.ParkForRecovery()) return;
        PauseRace(false); ResetRadio();
        multiplier=1;
        Radio("","park",priority:3);
        Radio("","parkreply",true,3);
        Brief("Engineer requested a stop and recovery.");
    }
    void PitWallPanel()
    {
        targets.Clear();
        Box(new Rect2(Vector2.Zero,Size),new Color("080b11b5"));
        var b=new Rect2((Size-new Vector2(892,580))/2,new(892,580));
        FloatBox(b,16); Box(b,Panel,16);
        float x=b.Position.X+26,y=b.Position.Y,r=x+580;
        Label("Pit wall",x,y+38,25,Text,bold);
        Label(PlanNames[(int)program]+"    /    "+race.Order+"    /    "+race.Phase,r,y+38,14,High,bold,1);
        bool service=race.Phase=="SERVICE";
        bool box=race.Phase=="PIT BOX";
        bool hot=race.TyreReadiness=="Cool down",cold=false,warm=false,worn=false;
        for(int i=0;i<4;i++)
        {
            var tyre=race.TyreAt(i);
            var wheel=race.Wheel(i);
            // Match the HUD's compound-relative bands. Axle extremes can cancel in the mean.
            float delta=tyre.TempC-race.TyreOptimum;
            hot|=delta>26;
            cold|=delta< -11;
            warm|=delta>13;
            worn|=tyre.Health<.2f || tyre.LockDamage>.05f;
            string state=wheel!=WheelDamage.Intact || tyre.Grip<=0?WheelLabel(wheel):
                tyre.LockDamage>.48f?"Refit":tyre.LockDamage>.05f?"Flat spot":tyre.Pickup>.18f?"Dirty":$"{tyre.Health*100:F0}% life";
            string reading=wheel==WheelDamage.Detached?$"{TyreCorner(i)}  {state}":$"{TyreCorner(i)}  {tyre.TempC:F0}°  {state}";
            Label(reading,x+145*i,y+80,13,
                wheel!=WheelDamage.Intact||tyre.LockDamage>.05f||tyre.Health<.2f?CoastColor:
                delta>26?SlowColor:delta< -11?new Color("71d5ff"):delta>13?CoastColor:Text,bold);
        }
        bool choice=!service && !changingWeather && race.CanChooseFirstLap;
        bool rimRepair=race.HasTornTyre && race.Wheel(race.ServiceWheel)==WheelDamage.Cracked;
        var (readiness,hint)=service?("Service in progress","Resume to let the crew finish."):
            race.NeedsRecovery || race.EngineCut?("Recovery","Wait for recovery."):
            race.ThermalWarning?("Engine overheating","Lift off and pit for repairs."):
            race.CoolingDamaged || race.EngineDamage>0?("Engine repairs needed","Take it easy and pit for repairs."):
            rimRepair?("Repair rim","Box for rim repair and a new tyre."):
            race.HasTornTyre || race.NeedsTyres?("Replace tyres",box?"Fit a fresh set.":"Box for replacement tyres."):
            race.Damage>0?("Repairs needed","Take it easy and pit for repairs."):
            race.PitRequested?("In lap","Returning to the pits for service."):
            hot && cold?("Uneven tyre temperatures","Ease off. Let hot tyres cool before pushing."):
            hot?("Cool down","A slower lap helps the hottest tyres cool."):
            worn?("Check tyres","Grip is reduced. Consider a fresh set."):
            race.CleaningTyres?("Clean tyres on track","Stay on clean tarmac to clear tyre pickup."):
            cold?("Cold tyres","Build up speed gradually until all four tyres warm up."):
            warm?("Warm tyres","Watch tyre temperatures on your next push."):
            resumePace!=null?("Preparing tyres","Resume "+resumePace+" at a clear crossing."):
            ("Ready",choice?TimingStatusText:changingWeather?TimingReasonText:"Ready for a timed run.");
        Label($"{readiness}   ·   Wear {race.Wear:P0}   ·   Fuel {race.Fuel:P0}",x,y+59,14,Text,bold);
        bool prepare=OfferPreparation && !changingWeather && hot==(race.TyreReadiness=="Cool down");
        Label(hint,x,y+105,14,Dim,medium,0,choice||prepare?410:580);
        if(choice)
            Button(new(r-162,y+90,162,30),race.NextLapTimed?"Add warm-up lap":"Time next lap",ToggleFirstLap);
        else if(prepare)
            Button(new(r-162,y+90,162,30),hot?"Cool down":"Add warm-up lap",AddPreparation);
        string work=race.LastService.Reason switch
        {
            PitWork.TornTyre=>"TORN TYRE", PitWork.CrackedRim=>"CRACKED RIM",
            _=>race.LastService.Reason.ToString().ToUpperInvariant()
        };
        Label(service?$"{work}   ·   {race.ServiceRemaining:F1} s":box?"FIT NOW":$"NEXT STOP   ·   {race.NextCompound}",x,y+137,12,High,bold);
        Label("On car    /    "+race.Compound,r,y+137,14,Dim,medium,1);
        if(service) Label(race.FixedConsumables?$"{race.NextCompound} tyres · fuel fixed at {race.StartingFuel:P0}":carClass==CarClass.Truck
            ? $"{race.NextCompound} tyres · fuel {race.FuelTarget*100:F0}% · refill brake spray"
            : $"Fitting {race.NextCompound} tyres and setting fuel to {race.FuelTarget*100:F0}%",x,y+169,15,Text,bold);
        else if(box) Choice(new(x,y+151,580,36),fitLabels,Array.IndexOf(choicesForStop,race.Compound),i=>PickStopTyres(choicesForStop[i]),focusPitTyres);
        else Choice(new(x,y+151,580,36),stopLabels,race.ManualStopTyres?1+Array.IndexOf(choicesForStop,race.NextCompound):0,i=>
        {
            if(i!=0) { PickStopTyres(choicesForStop[i-1]); return; }
            race.UseAutomaticTyres();
            Brief($"Next stop · Auto · {race.NextCompound}");
            QueueRedraw();
        },focusPitTyres);
        y+=70;
        Line(x,y+128,r,y+128,Divider);
        bool enabled=OrderAvailable;
        Label("STINT ORDER",x,y+156,12,High,bold);
        Label(remainingLaps>0?$"{StintChoices[scheduled]}   ·   {remainingLaps} timed laps left":"No order queued",r,y+156,14,Dim,medium,1);
        Choice(new(x,y+176,580,40),StintChoices,planType,i=>planType=i);
        Label("Timed laps before boxing",x,y+250,16,Text,medium);
        Button(new(r-162,y+230,46,38),"−",planLaps>1?()=>planLaps--:null);
        Label(planLaps.ToString(),r-81,y+250,18,Text,bold,.5f);
        Button(new(r-46,y+230,46,38),"+",planLaps<20?()=>planLaps++:null);
        string help=!race.AutoDrive?"Return control to the AI to issue a pace order.":!enabled?"Pace orders unavailable during damage, service or a pit call.":
            planType==0?"Prepare now. Qualify at the next clear crossing.":
            planType==3?"Push for the selected laps, then cool the tyres on the way in.":
            "Pace changes now. Count full clean laps from the next crossing.";
        Label(help,x,y+287,14,Dim);
        y-=14;
        Button(new(x,y+320,188,42),remainingLaps>0?"Revise order":"Issue order",enabled?ScheduleStint:null,primary:enabled);
        Button(new(x+198,y+320,182,42),"Cancel order",remainingLaps>0?()=>{PauseRace(false); GiveOrder(PaceOrder.Plan);}:null);
        Button(new(x+390,y+320,190,42),"Box this lap",race.PitRequested || race.Phase is "PIT BOX" or "SERVICE"?null:()=>{PauseRace(false); Box();});
        if(race.FixedConsumables) Label($"Hotlap   ·   Fuel fixed at {race.StartingFuel:P0}. Damage repairs available.",x,y+391,14,Dim);
        else if(service) Label("Service in progress. Resume to continue.",x,y+391,14,Dim);
        else
        {
            Label("FUEL AT NEXT STOP",x,y+391,12,High,bold);
            Choice(new(x+159,y+374,421,36),loadLabels,(int)race.NextFuelPlan,i=>PickStopFuel((RunPlan)i));
        }
        y+=11;
        if(race.Damage>0)
            Button(new(x,y+426,185,43),"Park & recover",!race.NeedsRecovery?ParkCar:null);
        else
        {
            bool available=HardPushActive || CanHardPush;
            Label("Hard Push   ·   "+HardPushStatus,x,y+412,13,available?Text:Dim,medium,0,580);
            Button(new(x,y+426,185,43),HardPushActive?"Stop Hard Push":"Hard Push",
                available?()=>ToggleHardPush():null);
        }
        var ghost=GhostStatus();
        string toggle=ghostEnabled?"Disable ghost":changingWeather?"Fixed weather only":"Enable ghost";
        Button(new(x+194,y+426,186,43),toggle+(usingPad?"":"   G"),changingWeather&&!ghostEnabled?null:ToggleGhost);
        Button(new(r-187,y+426,187,43),"Resume   E",TogglePitPanel,"play");
        Label(GhostStatusText,x,y+482,13,High,bold,0,580);
        Label(GhostHelp(ghost),x,y+500,12,Dim,medium,0,580);

        y=b.Position.Y;
        Line(r+17,y+20,r+17,b.End.Y-20,Divider);
        DrawEngineSummary(r+34,y);
        Line(r+34,y+264,r+272,y+264,Divider);
        DrawLearningSummary(r+34,y+280,238);
    }

    (float SpeedDelta,long LeadMs)? SoloComparison=>changingWeather || race.IsPractice ? null : times.SoloPace();
    static string PacePercent(float pace)=>Number(100*pace,"+0.0;-0.0;0.0")+"%";
    static string SoloPaceText(float delta)
    {
        if(delta==0) return "AI tied · 0.0%";
        string gap=Math.Abs(delta)<.0005f?"<0.1":Number(100*Math.Abs(delta),"0.0");
        return $"AI {gap}% {(delta>0?"faster":"slower")}";
    }

    void DrawLearningSummary(float x,float y,float width)
    {
        Label("AI target speeds",x,y+10,16,Text,bold);
        Label(PacePercent(race.LearnedPace),x+width,y+10,15,High,bold,1);
        Label(race.LoadedPace?"Avg. change · Saved pace loaded":"Avg. change · Starting fresh",x,y+33,13,Text);
        Label("Clean AI passes build familiarity.",x,y+51,13,Dim);
        Label("Slip and line errors can slow the AI.",x,y+69,13,Dim);
        if(race.LocalLearning is {} local)
        {
            Label($"Here   {PacePercent(local.Adjustment)}   ·   {local.Familiarity:P0} familiar",x,y+94,13,Text,bold);
            Label($"{(HotLap.PaceCeiling-local.Adjustment)*100:F1} points to the {PacePercent(HotLap.PaceCeiling)} limit",x,y+112,13,Dim);
        }
        else
        {
            Label($"Track familiarity   {race.Learned:P0}",x,y+94,13,Text,bold);
            Label("Drive with AI to see local limits.",x,y+112,13,Dim);
        }
        var map=sessionMap;
        var turn=map?.TurnAt(race.Progress);
        bool hasLines=map!=null && coach!=null && Array.Exists(map.Turns,t=>Reviewable(coach.Lesson(t.Knot)));
        bool here=turn is {} t && Reviewable(coach?.Lesson(t.Knot));
        string title=here?$"Compare T{turn!.Value.Number}":hasLines?"Compare saved lines":"Explore corner map";
        if(SoloComparison is {} laps)
        {
            Label($"Solo bests · {SoloPaceText(laps.SpeedDelta)}",x,y+144,14,Text,bold,0,width);
            Label(laps.LeadMs==0?"Solo bests tied to the millisecond":
                $"{(laps.LeadMs<0?"You lead":"AI leads")} by {Math.Abs(laps.LeadMs)/1000d:F3} s",
                x,y+163,13,Dim,medium,0,width);
        }
        else
        {
            Label(changingWeather?"Use fixed weather for line tests.":!recordTelemetry||runId.Length==0?
                "Enable recording to save a line.":hasLines?"Review your saved corners below.":"Drive a clean corner to save a line.",
                x,y+144,13,Text,bold);
            Label("Compare after both set a solo lap.",x,y+163,13,Dim);
        }
        Button(new(x,y+181,width,40),title,map==null?null:()=>{
            pitPanel=pauseHelp=false;
            map.ResetCursor();
            map.Inspect(race.Progress);
            map.Scrub(0);
            if(here) map.OpenLesson(turn!.Value);
            else if(hasLines) map.NextLesson(coach!);
            targets.Clear();
            QueueRedraw();
        },hint:"Review corners on the paused circuit map");
        string test=lessonTrials!=null?"AI testing your corners":requestedTest?"AI test queued":
            CanTestMyCorners?$"Test my corners ({coach!.PendingCount})":"Test my corners";
        Button(new(x,y+230,width,40),test,CanTestMyCorners?()=>TestMyCorners():null,
            hint:"Test pending lines against the AI’s own lap");
    }

    void DrawEngineSummary(float x,float y)
    {
        float right=x+238;
        Label("Engine & coolant",x,y+37,17,Text,bold);
        Button(new(right-74,y+20,74,34),"Back",()=>pitPanel=false,hint:"Back to pause menu");
        void Reading(int offset,string name,string value,Color tint)
        {
            Label(name,x,y+offset,14,Dim);
            Label(value,right,y+offset,14,tint,bold,1);
        }
        bool damaged=race.EngineDamage>0;
        Reading(72,"Engine damage",race.EngineDamage.ToString("P0"),damaged?CoastColor:Text);
        Reading(94,"Drive available",race.EngineCut?"Off":$"{1-.55f*race.EngineDamage:P0}",
            race.EngineCut?SlowColor:damaged?CoastColor:GoColor);
        Reading(116,"Radiator",race.CoolingDamaged?"Damaged":"OK",race.CoolingDamaged?CoastColor:Text);
        Reading(138,"Coolant",$"{race.CoolantTempC:F1} °C",race.ThermalWarning?SlowColor:race.CoolingDamaged?CoastColor:Text);
        Label(race.EngineCut?"Engine off. Wait for recovery.":race.Phase=="SERVICE"&&race.Damage>0?"Repairs in progress.":
            race.ThermalWarning?"Lift off and pit for repairs.":
            race.CoolingDamaged||damaged?"Take it easy and pit for repairs.":"Coolant carries engine heat away.",
            x,y+162,13,Text,bold);
        Label("Amber coolant · radiator damage",x,y+187,13,CoastColor);
        Label("Red at 113 °C. Clears below 105 °C.",x,y+207,13,SlowColor);
        Label("Above 120 °C, the engine loses",x,y+227,13,Dim);
        Label("power. At 133 °C, it shuts down.",x,y+245,13,Dim);
    }
}

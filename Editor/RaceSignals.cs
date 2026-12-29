using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    static readonly (string Title,string Instruction,string Colour)[] Signals = [
        ("", "", "000000"),
        ("Track clear","Resume at racing speed","48ee94"),
        ("Yellow","Slow down and hold position","ffcf25"),
        ("Double yellow","Slow right down and prepare to stop","ffcf25"),
        ("Red flag","Session stopped. Return to the pits","ff3145"),
        ("Surface hazard","Debris or reduced grip ahead","ffcf25"),
        ("Blue","Let the faster car through","4dabff"),
        ("White","Slow vehicle ahead","f8fafc"),
        ("Warning","Respect the track limits","f8fafc"),
        ("Mechanical","Damage detected. Box for repairs","ff791e"),
        ("Black","Disqualified. Return to the pits","f8fafc"),
        ("Chequered","Run complete. Cool down and box","f8fafc")
    ];
    int impacts, damage, mistakes, lamps;
    bool pitCalled,cleaningDebris;
    bool launchCallPending;
    TrackFlag lastFlag, sampleFlag;
    float previewTime, radioTime, latG, longG;
    string transmission="", speaker="";
    string phaseBefore="";
    float carHalfWidth, carHalfLength;

    void StartControl()
    {
        frameTimings.Mark(FrameEvent.Control);
        impacts=damage=mistakes=lamps=0;
        world.ShowBarrierHit();
        loggedCooling=warnedCooling=false;
        cleaningDebris=false;
        pitCalled=false;
        pitPrompt="";
        launchCallPending=true;
        phaseBefore=race.Phase;
        ResetRadio();
        previewTime=latG=longG=0;
        sampleFlag=lastFlag=TrackFlag.None;
        details.ResetEquipment();
        carHalfWidth=Vehicle.For(carClass).HalfWidth;
        carHalfLength=Vehicle.HalfLengthFor(carClass);
        RadioCheck();
    }
    void FinishThisLap()
    {
        if (race.PitRequested || race.FinishRequested) return;
        race.FinishLap();
        if (race.FinishRequested) Radio("Final lap. Box after the flag.","final");
        else Radio("","finishlater");
    }
    // Grip lost to cold rubber or a momentary slide is recoverable on
    // track. Ask for a replacement set only with significant degradation.
    static string? ServiceReason(float fuel,float wear,float grip,bool needsTyres=false)=>
        fuel<=.115f?"fuel":needsTyres || wear>=.74f?"wear":wear>=.55f && grip<.84f?"grip":null;
    void WheelServiceCall(int i)
    {
        var fault=race.Wheel(i);
        Radio("",fault==WheelDamage.Punctured?"puncture":"damage",priority:2,
            section:TyreCorner(i)+" · "+WheelLabel(fault));
    }

    void CallPit()
    {
        if(pitCalled || !race.PitRequested) return;
        StopStrategy();
        pitCalled=true;
        if(race.NeedsRecovery || race.ArrivingAtPit || race.ServiceRemaining>0) return;
        if(race.Damage==0 && !race.FixedConsumables && ServiceReason(race.Fuel,race.Wear,race.ConditionGrip,race.NeedsTyres) is string reason)
        {
            bool fuel=reason=="fuel";
            Brief(FormattableString.Invariant($"Box for {reason} · fuel {race.Fuel:P0} · wear {race.Wear:P0} · grip {race.TyreGripFactor:P0}"));
            Radio("",fuel?"fuelask":"tyreask",true,2);
            Radio("",fuel?"fuelbox":"tyrebox",priority:2);
            return;
        }
        if(race.HasTornTyre) WheelServiceCall(race.ServiceWheel);
        else if(race.Damage>0)
        {
            if(!race.KerbFailure) return; // Impact-specific advice was queued with the damage event.
            Radio("Damage. Box for repairs.","damage",priority:2);
        }
        else Radio("Box this lap. Confirm pit entry.","box",priority:2);
        Radio("Copy. Coming in.","copy",true,2);
    }

    ImpactCue wallCue;
    WheelDamage HitWheel=>race.ImpactWheel<0 ? WheelDamage.Intact : race.Wheel(race.ImpactWheel);
    void DamageBody(RaceCar body)
    {
        body.DebrisTrack=race;
        body.StrikeShell(new(race.ImpactSide,race.KerbFailure?0:race.ImpactSpeed,race.ImpactCorner,
            !race.KerbFailure,race.FrontPanelLost,race.RearPanelLost,race.SuspensionWheel,race.SuspensionBroken,
            Math.Max(race.ImpactSpeed,race.Speed)));
        for(int i=0;i<4;i++)
            if(race.Wheel(i)!=WheelDamage.Intact)
                body.MatchWheel(i,race.Wheel(i),race.BareRim(i),race.CrackedRim(i),
                    race.KerbFailure?race.Speed:race.ImpactSpeed,race.KerbFailure?default:race.LastBarrierHit);
    }

    void ControlStep(V previous)
    {
        model.TickDebris(StepTime);
        if(race.ImpactCount!=impacts || race.NeedsRecovery && damageEvent!=race.DamageEvent)
        {
            if(ConfirmingTakeover) toastTime=0;
            confirmTakeoverUntil=0;
            if(multiplier!=1)
            {
                int previousSpeed=multiplier;
                multiplier=1;
                // Discard the rest of the accelerated frame. The loop will
                // debit the current physics tick after recording this contact.
                pendingTicks=1;
                playtest?.Write("speed",$"Incident · previousSpeed={previousSpeed}x · {DrivingContext()}");
            }
        }
        if(race.EngineCut) sound.CutEngine();
        bool completed=phaseBefore=="SERVICE" && race.CompletedStops>notedStops;
        ObserveStrategy();
        int board=details.StrikeBoard(previous,race.Position,race.Forward,carHalfWidth,carHalfLength,race.Speed);
        if (board!=0)
        {
            race.BoardHit();
            playtest?.Write("board",(board<0?"Verge cone":board+" m board")+" struck · "+DrivingContext());
            if(!muted) sound.Impact(false,race.Speed);
            if(board>0 && cleaningDebris) race.ReportDebris(9);
        }
        if(damageEvent!=race.DamageEvent)
        {
            damageEvent=race.DamageEvent;
            Brief(DamageNote());
            if(race.ThermalFailure) LogCoolant("Engine overheated · Stop and await recovery");
            if(!race.NeedsRecovery && race.PitRequested)
            {
                if(!race.KerbFailure) DamageDialogue();
                else if(race.DriverRequestsHelp) Radio("","boxdamage",true,2);
            }
        }
        if(race.KerbFailure && race.Damage>damage)
        {
            damage=race.Damage;
            UpdateVehicle(0);
            DamageBody(model);
        }
        if(race.ImpactCount!=impacts)
        {
            impacts=race.ImpactCount;
            world.ShowBarrierHit(race.LastBarrierHit);
            bool damaged=race.Damage>damage || HitWheel==WheelDamage.Detached && model.HangingCount>0;
            wallCue=ImpactCue.From(race.LastBarrierHit,HitWheel,damaged);
            if(!muted) sound.WallStrike(race.ImpactSpeed,race.ImpactSide,wallCue);
            if(damaged)
            {
                damage=race.Damage;
                // Bring the chassis to the collision tick even at 8x playback.
                UpdateVehicle(0);
                DamageBody(model);
                if(!race.NeedsRecovery && pitCalled && HitWheel is WheelDamage.Torn or WheelDamage.Punctured or WheelDamage.Cracked)
                    WheelServiceCall(race.ImpactWheel);
            }
            else if(race.ImpactSpeed>=3)
                model.StrikeShell(new(race.ImpactSide,race.ImpactSpeed,race.ImpactCorner,false));
            string contact=race.ImpactCorner switch {0=>"Front left",1=>"Front right",2=>"Rear left",_=>"Rear right"};
            string summary=FormattableString.Invariant($"Lap {race.Lap} S{race.Sector} · {contact} · Wall impact {race.ImpactSpeed:F1} m/s · Loose parts {model.DetachedPartCount} · Wheels off {model.DetachedWheelCount} · Hubs off {model.DetachedHubCount}");
            playtest?.Write("impact",summary+FormattableString.Invariant($" · normalMps={race.ImpactSpeed:F1} side={race.ImpactSide:F2} damage={damage} parts={model.DetachedPartCount} wheel={race.ImpactWheel} rims={model.TornTyreCount} lost={model.DetachedWheelCount} hubs={model.DetachedHubCount} fragments={model.Fragments} crush={model.CrushAmount:F2} downforceLoss={race.DownforceLoss:F2} tow={race.NeedsRecovery} · {DrivingContext()}"));
        }
        if(race.DriverMistakes!=mistakes)
        {
            mistakes=race.DriverMistakes;
            if(mistakes>0) playtest?.Write("driver-error",FormattableString.Invariant($"offsetM={race.DriverError:F2} count={mistakes} · {DrivingContext()}"));
        }
        if(!race.PitRequested) pitCalled=false;
        else CallPit();
        if(race.Phase!=phaseBefore)
        {
            // If a long frame spans the last part of the stop, finish any
            // remaining repair before the first moving frame.
            if(phaseBefore=="SERVICE" && race.ServiceRemaining<=0) model.Repair();
            phaseBefore=race.Phase;
            if(phaseBefore=="SERVICE")
            {
                launchCallPending=false;
                RecordService();
                if(messagePriority<3 && pendingMarshal.Length==0) ResetRadio();
                if(damage>0 || model.CrushAmount>0) Brief("Pit repair · Restoring bodywork, tyres, suspension and cooling");
                damage=0;
            }
            else if(phaseBefore=="OUT LAP" && launchCallPending)
            {
                launchCallPending=false;
                if(race.Lap==0 && race.Speed<1) Radio("Pit lane open. Go.","go");
            }
        }
        if(lastFlag!=race.Flag)
        {
            lastFlag=race.Flag;
            FlagCall(lastFlag);
            playtest?.Write("flag",lastFlag+(race.YellowSector>0?" sector="+race.YellowSector:"")+" · "+DrivingContext());
        }
        PitRadio(completed);
    }

    void ControlFrame(float dt)
    {
        ObserveHeatWarning();
        RadioFrame(dt);
        int red=race.RedLights;
        if(red!=lamps)
        {
            lamps=red;
            playtest?.Write("lights",red>0?$"Red {red}/5":"Lights out");
        }
        float blend=1-MathF.Exp(-17*dt);
        latG=Mathf.Lerp(latG,Math.Clamp(race.LateralG,-6,6),blend);
        longG=Mathf.Lerp(longG,Math.Clamp(race.LongitudinalG,-6,6),blend);
        model.PoseDriver(race.Steering,latG,longG,dt);
        var flag=previewTime>0?sampleFlag:race.Flag;
        string colour=flag switch
        {
            TrackFlag.Yellow=>"yellow", TrackFlag.Striped=>"striped", TrackFlag.DoubleYellow=>"double yellow",
            TrackFlag.Warning=>"warning",TrackFlag.Mechanical=>"mechanical",TrackFlag.White=>"white",TrackFlag.Black=>"black",
            TrackFlag.Red=>"red", TrackFlag.Green=>"green", TrackFlag.Blue=>"blue",
            TrackFlag.Chequered=>"chequered", _=>""
        };
        bool clear=red==0 && flag is TrackFlag.None or TrackFlag.Green;
        details.UpdateEquipment(dt*multiplier,red,clear,colour);
        details.UpdateClock(race);
        if(!cleaningDebris && details.DebrisOnRoad)
        {
            race.ReportDebris(9,details.DebrisDistance);
            cleaningDebris=race.DebrisSeconds>0;
            if(cleaningDebris) playtest?.Write("board","Foam on track · local yellow · marshals clearing");
        }
        else if(cleaningDebris && race.DebrisSeconds<=0)
        {
            details.ClearBoardDebris();
            cleaningDebris=false;
            playtest?.Write("board","Road clear · foam collected");
        }
    }

    void FlagTile(float x,float y,TrackFlag flag)
    {
        Color color=new(Signals[(int)flag].Colour);
        Color black=new("0a0c12");
        Box(new(x-1,y-1,38,26),new Color("ffffff70"));
        Box(new(x,y,36,24),flag==TrackFlag.Black || flag==TrackFlag.Mechanical?black:color);
        switch (flag)
        {
            case TrackFlag.DoubleYellow:
                Box(new(x+16,y,4,24),black); break;
            case TrackFlag.Mechanical: Dot(new(x+18,y+12),8,color); break;
            case TrackFlag.Warning:
                DrawColoredPolygon(new Vector2[]{new(x,y),new(x+36,y),new(x,y+24)},black); break;
            case TrackFlag.Striped:
                for(int i=0;i<3;i++) Box(new(x+i*12,y,6,24),new Color("db1423"));
                break;
            case TrackFlag.Chequered:
                for(int i=0;i<24;i++) if((i+i/6)%2==0) Box(new(x+i%6*6,y+i/6*6,6,6),black);
                break;
        }
    }

    string FlagTitle(TrackFlag flag)
    {
        string title=Signals[(int)flag].Title.ToUpperInvariant();
        if(previewTime>0) return "TEST    /    "+title;
        return flag is TrackFlag.Yellow or TrackFlag.DoubleYellow && race.YellowSector>0
            ? title+"   /   SECTOR "+race.YellowSector : title;
    }
    string FlagInstruction(TrackFlag flag)
    {
        if(previewTime<=0 && race.DriverRequestedTow && flag is TrackFlag.DoubleYellow or TrackFlag.Red)
            return race.Speed>0?"Flatbed requested · Stopping":"Flatbed requested · Hold position";
        return previewTime<=0 && flag==TrackFlag.Red && race.NeedsRecovery
            ? "Stop safely and wait for recovery" : Signals[(int)flag].Instruction;
    }

    void SignalHud()
    {
        // Keep the flag below the pace controls, clear of the GT mirrors
        // and the raised Formula radio panel with large captions.
        bool mounted=GtOnboard || FormulaOnboard;
        float x=mounted?Size.X/2-152:24,y=mounted?200:388;
        var flag=previewTime>0?sampleFlag:race.Flag;
        if(flag!=TrackFlag.None)
        {
            var data=Signals[(int)flag];
            Glass(x,y,304,58,.92f,.77f);
            FlagTile(x+12,y+16,flag);
            Label(FlagTitle(flag),x+61,y+16,13,new Color(data.Colour),bold);
            Label(FlagInstruction(flag),x+61,y+38,12,White,medium,0,234);
        }
        if(race.RedLights>0)
        {
            float a=Size.X/2-104;
            Glass(a,106,208,46,.92f,.8f);
            for(int i=0;i<5;i++)
            {
                var point=new Vector2(a+28+i*38,129);
                Dot(point,14,Shade); Dot(point,10,i<race.RedLights?SignalRed:new("422329"));
                if(i<race.RedLights) Dot(point,6,new("ff4a50"));
            }
        }
        DrawRadio(24,FormulaOnboard?Size.Y*.7f-58:Size.Y-230);
        float adviceY=Math.Max(247,TeachingHud());
        if(race.Damage>0) DamageHud(adviceY);
        else if((race.ManagingHeat || race.Correction!=LineAdvice.None ||
            liftReported==runLap && runTick-liftTick<240 && StraightEligible && ClearRadio && !racePaused &&
            previewTime<=0 && race.Brake<=.01f && runId.Length>0) && !race.PitRequested && !race.NeedsRecovery && !race.StagingCrash)
        {
            bool heat=race.ManagingHeat;
            bool ai=race.AutoDrive;
            var (heading,advice)=heat?("TYRES HOT",ai?"AI easing off to cool tyres":"Ease off to cool the tyres"):
                race.Correction switch {
                    LineAdvice.ColdTyres=>("COLD TYRES",ai?"AI easing off for grip":"Build grip gradually"),
                    LineAdvice.Throttle=>("REAR SLIP",ai?"AI easing off the power":"Feed in power gradually"),
                    LineAdvice.Steering=>("FRONT SLIP",ai?"AI reducing corner speed":"Ease the steering lock"),
                    LineAdvice.None=>("PIT WALL  /  STRAIGHT","You 100% · AI ≤80% throttle"),
                    _=>("CORNER ENTRY",ai?"AI lowering entry speed":"Brake earlier for the apex")
                };
            float ax=Size.X-261;
            Glass(ax,adviceY,237,56,.86f,.72f);
            Box(new(ax,adviceY,3,56),heat?CoastColor:GoColor);
            Label(heading,ax+13,adviceY+16,12,heat?CoastColor:GoColor,bold);
            Label(advice,ax+13,adviceY+38,14,White,medium);
        }
        float right=Size.X-24;
        x=right-208;
        y=TyreDisplay==TyreHud.Off?Size.Y-253:TyreTop(Size.Y)-98;
        // A warning must remain readable even when the coach and all
        // four tyres are visible on the smallest desktop window.
        if(y<adviceY+85 && TyreDisplay!=TyreHud.Off)
        {
            y=TyreTop(Size.Y)-29;
            if(y>=adviceY+62)
            {
                Glass(x,y,208,23,.64f,.8f);
                Label($"G   LAT {latG:+0.00;-0.00;0.00}    LONG {longG:+0.00;-0.00;0.00}",x+104,y+12,11,White,bold,.5f);
            }
            return;
        }
        Glass(x,y,208,80,.51f,.78f);
        var center=new Vector2(x+42,y+40);
        for(int i=1;i<=3;i++) DrawCircle(center,i*10,new Color(Soft,.35f),false,1,true);
        Line(x+8,y+40,x+76,y+40,GlassEdge);
        Line(x+42,y+6,x+42,y+74,GlassEdge);
        var pos=center+new Vector2(latG,-longG).LimitLength(3.2f)*10;
        DrawLine(center,pos,White,1,true); Dot(pos,5.5f,Shade); Dot(pos,4,Accent);
        Label("G-FORCE",x+84,y+15,11,White,bold);
        Label("LAT",x+84,y+37,11,Soft,bold);
        Label("LONG",x+84,y+59,11,Soft,bold);
        string Signed(float g)=>Number(g,"+0.00;-0.00;0.00")+" g";
        Label(Signed(latG),right-13,y+37,13,White,bold,1);
        Label(Signed(longG),right-13,y+59,13,White,bold,1);
        Label(Number(race.PeakG,"0.0")+" peak",right-13,y+15,10,Soft,bold,1);
        Register(new(x,y,208,80),null,"Right and acceleration are positive. Peak is the highest combined G this stint.");
    }
}

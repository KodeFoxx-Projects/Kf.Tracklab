using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyHotlapSetup(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Setup checks require an isolated profile");
        void Check(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException($"Hotlap setup · {label} · {dialog} · {view}");
        }
        bool rendered=DisplayServer.GetName()!="headless";
        void KeyPress(Key key)=>_Input(new InputEventKey{Keycode=key,Pressed=true});
        void Pad(JoyButton button)=>Check(HandlePad(new InputEventJoypadButton{
            Device=selectedPad,Pressed=true,ButtonIndex=button}),"pad action "+button);
        void Click(Vector2 point)
        {
            Check(Hit(point)?.Click!=null,"missing pointer action "+point);
            foreach(bool down in new[]{true,false})
                _GuiInput(new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=down});
        }
        async Task Choose(int x,int y)
        {
            Click((Size-new Vector2(704,556))/2+new Vector2(32+x,y));
            await frame();
        }
        async Task Launch()
        {
            Check(dialog==Dialog.StartReview && view!=View.Race && !circuitFlyover && loadingVenue==null,
                "loading deferred until final Start");
            Click((Size-new Vector2(704,556))/2+new Vector2(500,510));
            if(rendered) Check(loadingPit && loadingVenue==track && !circuitFlyover,"pit overview submitted once");
            await frame();
            if(loadingVenue!=null) await frame();
            Check(loadingVenue==null && circuitFlyover && view==View.Race && runTick==0,"flyover before racing");
            Check(race.RubberActive && race.StartedRubberedIn==hotlapPlan.RubberedIn &&
                SessionClockRate==hotlapPlan.ClockMultiplier,"review choices reach the session");
            var surface=new byte[race.WaterColumns*race.WaterRows];
            race.CopyRubber(surface);
            Check(surface.Any(b=>b!=0)==hotlapPlan.RubberedIn,"starting rubber matches the review");
            var before=(slotTicks,race.TrackWetness,race.Position,runId);
            TickCircuitFlyover(.05);
            Check(before==(slotTicks,race.TrackWetness,race.Position,runId) && runTick==0,"hold plan during flyover");
            FinishCircuitFlyover(true);
            Check(!circuitFlyover && race.Phase=="PIT BOX","single handoff");
        }

        SetProcess(false);
        SetProcessInput(false);
        flyoverProbe=true;
        selectedPad=3;
        muted=ghostEnabled=true;
        Switch(examples[5].Copy());
        carClass=CarClass.Formula;
        conditions=0;
        SelectRunPlan(RunPlan.Push);
        PrepareRace();
        await frame();
        Click(weatherButton.GetCenter());
        await frame();
        Check(dialog==Dialog.StartWeather && hotlapPlan.Water==0,"fixed dry defaults");
        await capture("Setup-Fixed");
        await Choose(572,198);
        await Choose(460,511);
        Check(dialog==Dialog.StartTyres && hotlapPlan.Water==1,"fixed heavy rain");
        await Choose(215,211);
        Check(hotlapPlan.Manual==TyreCompound.Soft,"deliberate slicks in rain");
        await capture("Setup-Override");
        await Choose(474,511);
        await Choose(530,292);
        await Choose(160,361);
        Check(hotlapPlan.RubberedIn && hotlapPlan.ClockMultiplier==0,"pre-rubbered track and fixed clock");
        KeyPress(Key.Escape); await frame();
        Check(dialog==Dialog.StartTyres && hotlapPlan.Manual==TyreCompound.Soft &&
            hotlapPlan.RubberedIn && hotlapPlan.ClockMultiplier==0,"Back retains tyre, surface and clock");
        KeyPress(Key.Escape); await frame();
        Check(dialog==Dialog.StartWeather && hotlapPlan.Water==1,"Back retains weather");
        KeyPress(Key.Escape); await frame();
        Check(dialog==Dialog.Setup && conditions==0 && !explicitTyres && !changingWeather && view!=View.Race,
            "cancel preserves garage and leaves session unopened");

        Click(weatherButton.GetCenter()); await frame();
        Check(!hotlapPlan.RubberedIn && hotlapPlan.ClockMultiplier==1,"new setup starts green in real time");
        await Choose(321,87);
        await Choose(167,142);
        await Choose(593,221);
        Check(hotlapPlan.Variable && hotlapPlan.FirstSky==4 && hotlapPlan.Weather.Duration==0,"timed heavy start");
        await capture("Setup-Timed");
        await Choose(470,510);
        await capture("Setup-Automatic");
        await Choose(470,510);
        await Choose(530,292);
        await Choose(480,361);
        Check(hotlapPlan.RubberedIn && hotlapPlan.ClockMultiplier==30,"opening rubber and clock selection");
        Check(hotlapPlan.Session==SessionMode.Hotlap && hotlapPlan.Fuel==.1f,"fixed low start");
        await Choose(514,151);
        await Choose(315,223);
        Check(hotlapPlan.Session==SessionMode.PracticeDay && hotlapPlan.Fuel==.25f,"day fuel choice");
        await capture("Setup-Review");
        await Launch();
        Check(race.Mode==SessionMode.PracticeDay && race.StartingFuel==.25f && changingWeather && schedule!=null && sky==4 && slotTicks==7200 && race.TrackWetness==1 &&
            race.Compound==TyreCompound.Wet && model.Compound==race.Compound,"wet start, timer and automatic set");
        Check(ghostCar==null && ghostBest==null && lineKey.Contains("-variable-") && pendingLines==null &&
            coach==null && times.Best[0]==0,"no fixed leaderboard, lessons or ghost");
        TickSession(.05);
        Check(slotTicks<7200 && runTick>0,"slot advances while driving");
        EndSession();
        PrepareRace(); await frame();
        Click(weatherButton.GetCenter()); await frame();
        await Choose(536,88);
        await Choose(603,222);
        int draw=hotlapPlan.FirstSky;
        Check(hotlapPlan.Weather.Randomise && draw>=2,"all-rain draw");
        await capture("Setup-Random");
        await Choose(490,510);
        Pad(JoyButton.B); await frame();
        Check(dialog==Dialog.StartWeather && hotlapPlan.FirstSky==draw,"controller Back retains first draw");
        Pad(JoyButton.A); Pad(JoyButton.A); await frame();
        Check(dialog==Dialog.StartTyres,"held confirmation cannot skip a step");
        await Choose(192,314);
        await Choose(472,510);
        await Launch();
        Check(changingWeather && sky==draw && race.TrackWetness==RainTargets[draw] &&
            race.Compound==TyreCompound.Hard && model.Compound==race.Compound,"random start and manual override");
        EndSession();
        PrepareRace(); await frame();
        Click(weatherButton.GetCenter()); await frame();
        await Choose(73,196);
        await Choose(474,510);
        await Choose(211,510);
        await Choose(474,510);
        await Launch();
        Check(!changingWeather && schedule==null && race.Wetness==0 && race.Compound==TyreCompound.Medium &&
            ghostCar!=null && !lineKey.Contains("-variable-"),"retry in fixed weather restores records and ghosts");
        EndSession();
        // The review choice must survive the loading cover but end with the session.
        Welcome();
        ChooseHotlap();
        await frame();
        Click(targets.Single(t=>t.Hint=="Open circuit  ·  Kyalami").Area.GetCenter());
        await frame();
        if(loadingVenue!=null) await frame();
        Check(dialog==Dialog.Setup && track.VenueId==Kyalami.Id,"Kyalami from Hotlap");
        StopLoadingVisual();
        Click(weatherButton.GetCenter()); await frame();
        await Choose(572,198);
        await Choose(474,510);
        await Choose(474,510);
        await Choose(565,405);
        await capture("Kyalami-Review");
        await Launch();
        Check(race.FixedConsumables && race.Fuel==.1f && world.SolarGlare==0 && race.TrackWetness==1,"Kyalami night in heavy rain");
        await capture("Kyalami-Night");
        // A preview must not change the active stint. Only an explicit drive
        // may retire the timed session, with the original wet road intact.
        var saved=(runId,race.Position,race.TimeOfDay,race.Rainfall,camera.Transform);
        void LabKey()=>_Input(new InputEventKey{Keycode=Key.F3,CtrlPressed=true,Pressed=true});
        LabKey(); await frame();
        await capture("Scene-Lab");
        Click(targets.Single(t=>t.Hint=="Time of day").Area.GetCenter());
        KeyPress(Key.Escape);
        Check(!racePaused && !changingWeather && world.SolarGlare==0 &&
            saved==(runId,race.Position,race.TimeOfDay,race.Rainfall,camera.Transform),"scene preview restores stint");
        LabKey(); await frame();
        Click(targets.Single(t=>t.Hint=="Weather").Area.GetCenter());
        Click(targets.Single(t=>t.Hint=="Drive live").Area.GetCenter());
        Check(!racePaused && changingWeather && race.Rainfall==0 && race.TrackWetness==1 &&
            race.Compound==TyreCompound.Wet && race.Position==saved.Position,"practice keeps wet road and tyres");
        EndSession();
        Check(world.SolarGlare==1,"daylight restored on return");
        // A newly drawn circuit needs its own lighting after leaving a lit venue.
        foreach(bool low in new[]{false,true})
        {
            SetQuality(low?0:2);
            world.SetEconomyScenery(economyScenery=low);
            Switch(new Circuit {Closed=true,Width=12,Points=[
                new(12,9,65),new(390,20,63),new(320,217,46),new(0,243,48)]});
            PrepareRace();
            conditions=3;
            StartSession();
            Check(!race.RubberActive && SessionClockRate==0,"direct launch stays fixed");
            LabKey(); await frame();
            Click(targets.Single(t=>t.Hint=="Time of day").Area.GetCenter());
            await frame();
            Click(targets.Single(t=>t.Hint=="Time of day").Area.GetCenter());
            await frame();
            Click(targets.Single(t=>t.Hint=="Drive live").Area.GetCenter());
            LabKey();
            await frame();
            Check(race.TimeOfDay==TrackTime.Night && race.TrackWetness==1 && world.SolarGlare==0 &&
                (!rendered || world.GetNodeOrNull<MeshInstance3D>("Floodlights") is {Visible:true,Mesh:not null}),
                "custom circuit lights in heavy rain");
            await capture(low?"Custom-Night-Low":"Custom-Night-Full");
            EndSession();
            Check(world.SolarGlare==1 && world.GetNodeOrNull<MeshInstance3D>("Floodlights")?.Visible!=true,
                "custom lights off on return");
        }
        flyoverProbe=false;
        GD.Print("Hotlap setup passed · weather, tyres, surface, clock, cancel, retry and Kyalami night");
    }
}

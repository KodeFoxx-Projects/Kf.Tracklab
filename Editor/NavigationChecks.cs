using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    // Exercise registered click targets, including their stacking order,
    // from a real canvas. The test only runs in an isolated profile.
    async Task VerifyNavigation(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated || DisplayServer.GetName()=="headless") throw new InvalidOperationException("Navigation requires a rendered test window");
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException($"Navigation: {label} at {Size} / {view} / {dialog}");
        }
        void Esc()=>_Input(new InputEventKey{Keycode=Key.Escape,Pressed=true});
        async Task ClickAt(float x,float y)
        {
            QueueRedraw();
            await frame();
            var point=new Vector2(x,y);
            Check(Hit(point)?.Click!=null,$"missing action at {point}");
            foreach(bool down in new[]{true,false})
                _GuiInput(new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=down});
        }
        async Task TestExit(float x,float y)
        {
            var initial=(dialog,view,home,racePaused);
            await ClickAt(x,y);
            Check(confirmExit && !returnToStart && !closing,"quit confirmation");
            Esc();
            Check(!confirmExit && !closing && initial==(dialog,view,home,racePaused),"cancel restores view");
        }
        Switch(examples[5].Copy());
        float w=Size.X,h=Size.Y,cx=w/2,cy=h/2;
        await TestExit(w-500,h-19);
        await ClickAt(w-592,h-19);
        Check(home && opening==Sting && saveDelay<0,"start screen autosave");
        EnterStudio();
        foreach(var panel in new[]{Dialog.Graphics,Dialog.Library,Dialog.Setup})
        {
            bool garage=panel==Dialog.Setup;
            if(garage) PrepareRace(); else Open(panel);
            await TestExit(garage?cx+215:w-66,garage?cy+291:62);
            await ClickAt(garage?cx+110:w-66,garage?cy+291:24);
            Check(home && opening==Sting && dialog==Dialog.None,"direct return from "+panel);
            EnterStudio();
        }
        PrepareRace();
        StartSession();
        await ClickAt(w-43,39);
        Check(confirmExit && returnToStart && racePaused,"return from a running lap pauses the car");
        var frozen=(race.LapTime,race.Position);
        TickSession(.1);
        Check(frozen==(race.LapTime,race.Position),"car moved under return prompt");
        Esc();
        Check(!racePaused && !confirmExit && view==View.Race,"cancel returns to live lap");
        await ClickAt(w-43,39);
        PauseRace(true); // Focus loss or a disconnected pad during the prompt.
        Esc();
        Check(racePaused && !confirmExit,"cancel respects a later pause");
        Esc();
        foreach(var angle in Enum.GetValues<Chase>())
        {
            CameraMode(angle);
            if(angle==Chase.Chase)
            {
                _GuiInput(new InputEventMouseMotion{Position=new Vector2(cx+126,81)});
                still=1;
                await capture("Nav-Action");
                Check(Hit(pointer)?.Hint.Length>0,"HUD crash confirmation hint");
            }
            // Spectate past the auto-hide timeout in every view.
            controlsTime=0;
            await ClickAt(cx+126,81);
            Check(recoveryPrompt==RecoveryPrompt.Crash && racePaused,"stunt confirmation "+angle);
            if(angle==Chase.Chase) await capture("Nav-Confirm");
            await ClickAt(cx+115,cy+81);
            Check(!ConfirmingRecovery && racePaused,"cancel stunt "+angle);
            var more=PauseToolsButton.GetCenter();
            await ClickAt(more.X,more.Y);
            Check(pauseTools && racePaused,"open replay and tools");
            var exit=PauseExitButton.GetCenter();
            await TestExit(exit.X,exit.Y);
            Esc(); await frame();
            Check(!pauseTools && racePaused,"tools back stays paused");
            Esc();
            Check(!racePaused && !race.StagingCrash,"no accidental stunt");
            await ClickAt(cx-130,82);
            Check(racePaused,"visible pause "+angle);
            await ClickAt(more.X,more.Y);
            var crash=PauseCrashButton.GetCenter();
            await ClickAt(crash.X,crash.Y);
            Check(recoveryPrompt==RecoveryPrompt.Crash && racePaused && !race.StagingCrash,"pause menu opens confirmation "+angle);
            Esc();
            Check(!ConfirmingRecovery && racePaused && !race.StagingCrash,"Esc cancels without resuming "+angle);
            if(angle==Chase.Chase)
            {
                await capture("Nav-Paused");
                Check(Hit(pointer)?.Hint.Length>0,"pause menu crash confirmation hint");
            }
            var start=PauseHomeButton.GetCenter();
            await ClickAt(start.X,start.Y);
            Check(returnToStart && confirmExit,"session confirmation");
            Esc();
            Check(view==View.Race && racePaused && !confirmExit,"return cancelled");
            Esc(); await frame();
            Check(!pauseTools && racePaused,"leave tools before resuming");
            Esc();
            _Input(new InputEventKey{Keycode=Key.H,Pressed=true});
            Check(hudHidden,"clean view "+angle);
            Esc();
            Check(racePaused && hudHidden,"pause from clean view "+angle);
            Esc();
            _Input(new InputEventKey{Keycode=Key.H,Pressed=true});
            Check(!racePaused && !hudHidden && !race.StagingCrash,"clean view restored "+angle);
        }
        CameraMode(Chase.Chase);
        await capture("Nav-Hotlap");
        // The two prompts share a confirmation button. A tow must never stage a crash.
        if(!race.AutoDrive) SwitchDriver();
        for(int i=0;i<600 && (!race.CanRequestFlatbed || race.Speed<15);i++) TickSession(.05);
        SwitchDriver();
        PauseRace(true);
        await frame();
        Check(NextMenuFocus(PauseBoxButton,Vector2.Right)==PauseTowButton,"pit row stays horizontal");
        var tow=PauseTowButton.GetCenter();
        await ClickAt(tow.X,tow.Y);
        await capture("Nav-Flatbed");
        Check(recoveryPrompt==RecoveryPrompt.Tow && FocusedTarget().Click==DismissRecoveryPrompt,"safe tow prompt");
        await ClickAt(cx-115,cy+81);
        Check(race.DriverRequestedTow && !race.StagingCrash && !race.LapValid,"manual tow ends the lap");
        for(int i=0;i<400 && !inRecovery;i++) TickSession(.05);
        Check(inRecovery && race.Speed==0 && race.ImpactCount==0 && doubleCar==null,"stationary pickup without impact");
        for(int i=0;i<180 && reel<(LiftCut+DriveCut)*.5f;i++) TickSession(.05);
        await capture("Nav-Lift");
        for(int i=0;i<300 && !backInPit;i++) TickSession(.05);
        Check(backInPit && !race.DriverRequestedTow && race.Phase=="PIT BOX","tow returned to garage");
        for(int i=0;i<24;i++) TickSession(.05);
        await capture("Nav-Recovered");
        RestartSession();
        PauseRace(true); AskCrash(); ConfirmCrash();
        for(int i=0;i<700 && !backInPit;i++) TickSession(.1);
        Check(backInPit,"recovery");
        for(int i=0;i<18;i++) TickSession(.05);
        await capture("Nav-GarageRepair");
        await TestExit(w-65,60);
        await ClickAt(w-66,28);
        Check(confirmExit && returnToStart,"garage return confirmation");
        _Input(new InputEventKey{Keycode=Key.Enter,Pressed=true});
        Check(home && !closing && opening==Sting,"garage to start");
        Open(Dialog.Graphics);
        StartTVPass();
        Check(tvInteractive && tvTest,"TV benchmark");
        // A hidden test window can lose focus before the next frame and
        // cancel the benchmark on its own. Exercise both inputs directly.
        Esc();
        Check(!tvInteractive && !tvTest && home && dialog==Dialog.Graphics,"benchmark cancellation");
        int previousPad=selectedPad;
        selectedPad=2;
        int garageConditions=conditions;
        tvConditions=3;
        StartTVPass();
        Check(rainLevel==1 && race.Wetness==1 && race.Compound==TyreCompound.Wet,"TV rain and wet tyres");
        using var cancel=new InputEventJoypadButton {Device=3,ButtonIndex=JoyButton.B,Pressed=true};
        _Input(cancel);
        Check(tvInteractive && tvTest,"other controller cancelled benchmark");
        cancel.Device=selectedPad;
        _Input(cancel);
        selectedPad=previousPad;
        Check(!tvInteractive && !tvTest && home && dialog==Dialog.Graphics,"controller benchmark cancellation");
        Check(conditions==garageConditions && rainLevel==0,"TV weather stays out of the garage");
        var before=(previousPass,latestPass);
        StartTrackPass(true,true);
        Check(race.AutoDrive && angle==Chase.Chase && tvConditions==0 && race.Speed>0,"moving dry pass");
        // Finish a synthetic dry sample and cancel the second pass before it draws.
        tvAll.Add(16_667); tvStart=10; tvPrevious=16_677;
        StopTVPass(false);
        Check(PassWeather==2 && race.Compound==TyreCompound.Wet && rainLevel==1,"paired heavy rain");
        Esc();
        Check(before==(previousPass,latestPass) && tvConditions==3 && !tvTest && rainLevel==0,
            "cancelled rain preserves prior results and weather choice");
        await frame();
        Check(home && dialog==Dialog.Graphics,"graphics remains open after cancellation");
        GD.Print($"Navigation passed · {GetWindow().Size} · all {Enum.GetValues<Chase>().Length} race cameras, confirmations, garage and benchmark");
        BeginShutdown();
    }
}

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
        controlsTime=0;
        foreach(var angle in Enum.GetValues<Chase>())
        {
            CameraMode(angle);
            await ClickAt(cx+126,81);
            Check(confirmCrash && racePaused,"stunt confirmation "+angle);
            await ClickAt(cx+115,cy+81);
            Check(!confirmCrash && racePaused,"cancel stunt "+angle);
            await TestExit(w-67,61);
            Esc();
            Check(!racePaused && !race.StagingCrash,"no accidental stunt");
            await ClickAt(cx-130,82);
            Check(racePaused,"visible pause "+angle);
            await ClickAt(w-71,27);
            Check(returnToStart && confirmExit,"session confirmation");
            Esc();
            Check(view==View.Race && racePaused && !confirmExit,"return cancelled");
            Esc();
        }
        CameraMode(Chase.Chase);
        await capture("Nav-Hotlap");
        PauseRace(true); AskCrash(); ConfirmCrash();
        for(int i=0;i<700 && !backInPit;i++) TickSession(.1);
        Check(backInPit,"recovery");
        await TestExit(w-65,60);
        await ClickAt(w-66,28);
        Check(confirmExit && returnToStart,"garage return confirmation");
        _Input(new InputEventKey{Keycode=Key.Enter,Pressed=true});
        Check(home && !closing && opening==Sting,"garage to start");
        Open(Dialog.Graphics);
        StartTVPass();
        Check(tvInteractive && tvTest,"TV benchmark");
        await frame();
        Esc();
        Check(!tvInteractive && !tvTest && home && dialog==Dialog.Graphics,"benchmark cancellation");
        GD.Print($"Navigation passed · {GetWindow().Size} · all four race cameras, confirmations, garage and benchmark");
        BeginShutdown();
    }
}

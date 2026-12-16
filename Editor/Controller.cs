using Godot;
using System;
using System.IO;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] PadActions=["Camera","Pit request","Pause","AI / manual"];
    static readonly Key[] PadKeys=[Key.C,Key.P,Key.Escape,Key.Tab];
    static readonly JoyButton[] DefaultButtons=[JoyButton.Y,JoyButton.X,JoyButton.Start,JoyButton.Back];
    readonly JoyButton[] padButtons=(JoyButton[])DefaultButtons.Clone();
    int selectedPad=-1,padSlot=0,bindAction=-1;
    float stickDead=.14f;
    bool controllerOpen,calibrating,padArmed;
    Vector2 triggerRest,triggerFull=Vector2.One,restCandidate;
    string PadConfig=>Path.Combine(Path.GetDirectoryName(configPath)!,"controller.cfg");

    void InitController()
    {
        using var settings=new ConfigFile();
        if (settings.Load(PadConfig)==Error.Ok)
        {
            padSlot=Math.Clamp(settings.GetValue("pad","slot",0).AsInt32(),-1,15);
            float dead=settings.GetValue("pad","deadzone",.14f).AsSingle();
            if (float.IsFinite(dead)) stickDead=Math.Clamp(dead,.05f,.45f);
            var zero=settings.GetValue("pad","rest",Vector2.Zero).AsVector2();
            var full=settings.GetValue("pad","full",Vector2.One).AsVector2();
            if (ValidCalibration(zero,full)) { triggerRest=zero; triggerFull=full; }
            for (int i=0;i<padButtons.Length;i++)
                AssignButton(i,(JoyButton)settings.GetValue("pad",$"button{i}",(int)DefaultButtons[i]).AsInt32());
        }
        var pads=Input.GetConnectedJoypads();
        if (padSlot>=0 && padSlot<pads.Count) selectedPad=pads[padSlot];
        Input.JoyConnectionChanged+=PadConnection;
    }

    void SaveController()
    {
        using var settings=new ConfigFile();
        settings.SetValue("pad","slot",padSlot);
        settings.SetValue("pad","deadzone",stickDead);
        settings.SetValue("pad","rest",triggerRest);
        settings.SetValue("pad","full",triggerFull);
        for (int i=0;i<padButtons.Length;i++) settings.SetValue("pad",$"button{i}",(int)padButtons[i]);
        if (settings.Save(PadConfig)!=Error.Ok) Notify("Could not save controller settings");
    }

    void PadConnection(long device,bool connected)
    {
        if (closing) return;
        if (!connected && selectedPad==device)
        {
            // Do not hand a running car to the remaining controller. A new
            // selection or reconnection must first produce a neutral sample.
            selectedPad=-1;
            usingPad=stickLatched=false;
            bindAction=-1;
            padArmed=calibrating=false;
            if (view==View.Race && (!race.AutoDrive || practice is { Manual:true, Finished:false }) && !inRecovery)
            {
                // Closing an F6 mixer opened mid-lap would otherwise undo
                // the disconnect pause and send the car out without its pad.
                resumeMix=false;
                PauseRace(true);
                Notify("Controller disconnected  ·  Select a pad in F10 or use the keyboard");
                playtest?.Write("driver","Controller disconnected · paused manual driving");
            }
        }
        else if (connected && selectedPad<0 && padSlot>=0)
        {
            var pads=Input.GetConnectedJoypads();
            if (padSlot<pads.Count && pads[padSlot]==device) selectedPad=(int)device;
        }
        QueueRedraw();
    }

    void ChoosePad(int delta)
    {
        var pads=Input.GetConnectedJoypads();
        int slot=selectedPad<0?-1:pads.IndexOf(selectedPad);
        // Keep the keyboard-only option available to the mouse. Navigating
        // here with the pad must not disable the only way back.
        padSlot=usingPad && pads.Count>0 ? (slot+delta+pads.Count)%pads.Count :
            (slot+delta+pads.Count+2)%(pads.Count+1)-1;
        selectedPad=padSlot<0?-1:pads[padSlot];
        bindAction=-1;
        calibrating=padArmed=false;
        SaveController();
        QueueRedraw();
    }

    static bool ValidCalibration(Vector2 low,Vector2 high) =>
        low.X is >= -1 and <= 1 && low.Y is >= -1 and <= 1 &&
        high.X<=1 && high.Y<=1 && high.X-low.X>=.25f && high.Y-low.Y>=.25f;

    Vector2 RawTriggers()=>new(Input.GetJoyAxis(selectedPad,JoyAxis.TriggerLeft),
        Input.GetJoyAxis(selectedPad,JoyAxis.TriggerRight));

    void CalibratePad()
    {
        bindAction=-1;
        if (!calibrating)
        {
            restCandidate=RawTriggers();
            calibrating=true;
        }
        else
        {
            var full=RawTriggers();
            calibrating=false;
            if (!ValidCalibration(restCandidate,full))
                Notify("Calibration skipped  ·  Release both triggers, then fully press both");
            else
            {
                triggerRest=restCandidate; triggerFull=full;
                padArmed=false;
                SaveController();
            }
        }
        QueueRedraw();
    }

    static float Axis(float sample,float low,float high,float dead) =>
        Math.Clamp(((sample-low)/(high-low)-dead)/(1-dead),0,1);

    Vector3 PadValues(float stick,Vector2 pedals)=>new(
        MathF.CopySign(Axis(Math.Abs(stick),0,1,stickDead),stick),
        Axis(pedals.X,triggerRest.X,triggerFull.X,.04f),
        Axis(pedals.Y,triggerRest.Y,triggerFull.Y,.04f));

    void DriveWithPad(Vector3 input,ref float steer,ref float throttle,ref float brake)
    {
        if (race.AutoDrive)
        {
            // Spectating with an overlay or on a drill's rolling approach
            // cannot change owners. Require fresh neutral after the overlay.
            if (practice!=null || deskOpen || confirmExit) { padArmed=false; return; }
            float pressure=Math.Max(Math.Abs(input.X),Math.Max(input.Y,input.Z));
            if (pressure<.035f) padArmed=true;
            if (!padArmed || pressure<.16f) return;
            SwitchDriver();
        }
        // The F7/F9 panels leave the clock running. Continue the manual
        // driver's steering and pedal inputs even on the first takeover step.
        if (steer==0) steer=input.X;
        throttle=Math.Max(throttle,input.Z);
        brake=Math.Max(brake,input.Y);
    }

    void AssignButton(int action,JoyButton button)
    {
        if (button<JoyButton.A || button>=JoyButton.SdlMax || button==JoyButton.Guide) return;
        int previous=Array.IndexOf(padButtons,button);
        if (previous>=0) padButtons[previous]=padButtons[action];
        padButtons[action]=button;
    }

    bool HandlePad(InputEvent e)
    {
        if (selectedPad<0 || e.Device!=selectedPad || recordRace || tvTest) return false;
        if (e is InputEventJoypadMotion motion) return PadMotion(motion);
        if (e is not InputEventJoypadButton { Pressed:true } button) return false;
        usingPad=true;
        QueueRedraw();
        var code=button.ButtonIndex;
        if (confirmExit) return PadMenuButton(code);
        if (benchmarking)
        {
            if (code==JoyButton.B) CancelBenchmark();
            return true;
        }
        if (controllerOpen && bindAction>=0)
        {
            AssignButton(bindAction,code);
            bindAction=-1;
            SaveController();
            return true;
        }
        if (drag!=Drag.None) return false;
        if (mixOpen)
        {
            var keyCode=code switch {
                JoyButton.DpadUp=>Key.Up, JoyButton.DpadDown=>Key.Down,
                JoyButton.DpadLeft=>Key.Left, JoyButton.DpadRight=>Key.Right,
                JoyButton.A=>Key.Enter, JoyButton.B=>Key.Escape, _=>Key.None
            };
            using var mixKey=new InputEventKey{Keycode=keyCode,Pressed=true};
            return MixKey(mixKey);
        }
        if (deskOpen && code==JoyButton.B && (view!=View.Race || padButtons[2]!=code))
        { Desk(deskTab); return true; }
        if (home && opening<Sting && dialog==Dialog.None && !deskOpen)
        {
            if (code is JoyButton.A or JoyButton.B or JoyButton.Start) Skip();
            return true;
        }
        if (home && dialog==Dialog.None && !deskOpen && code==JoyButton.Start)
        { GraphicsOptions(); return true; }
        int action=Array.IndexOf(padButtons,code);
        bool mappedPause=view==View.Race && dialog==Dialog.None && !confirmCrash && action==2;
        if (PadMenuOpen && !mappedPause)
            return PadMenuButton(code);
        if (view!=View.Race)
        {
            if (home || deskOpen || dialog!=Dialog.None) return false;
            if (code==JoyButton.Start) PrepareRace();
            else if (code==JoyButton.B) GoHome();
            else return false;
            return true;
        }
        if (!deskOpen && inRecovery && !racePaused && code==JoyButton.A)
        { RecoveryInput(Key.Enter); return true; }
        if (action<0 || (racePaused || deskOpen) && PadKeys[action]!=Key.Escape) return false;
        if (deskOpen)
        {
            // A mapped pause always reveals the pause screen. Closing a
            // panel opened while paused must not silently resume the car.
            Desk(deskTab);
            PauseRace(true);
            return true;
        }
        if (practice!=null && PadKeys[action]==Key.Escape) { PauseRace(!racePaused); return true; }
        using var key=new InputEventKey{Keycode=PadKeys[action],Pressed=true};
        RaceInput(key);
        return true;
    }

    void ControllerOptions()
    {
        controllerOpen=!controllerOpen;
        bindAction=-1;
        calibrating=padArmed=false;
        toastTime=0;
        QueueRedraw();
    }

    void ControllerPanel()
    {
        var panel=new Rect2((Size-new Vector2(640,556))/2,new(640,556));
        Register(panel);
        FloatBox(panel,15); Box(panel,Panel,15);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        Label("Controller",x,y+40,26,Text,bold);
        IconButton(new(r-30,y+22,36,36),"close",ControllerOptions,"Back to graphics  ·  Esc");
        var pads=Input.GetConnectedJoypads();
        bool connected=selectedPad>=0;
        string name=connected?$"Pad {pads.IndexOf(selectedPad)+1}   ·   {Input.GetJoyName(selectedPad)}":
            pads.Count==0?"Keyboard   ·   Connect a controller":"Keyboard only";
        Box(new(x,y+76,r-x,42),Ink,7);
        Label(name,x+52,y+97,15,Text,bold,0,r-x-100);
        IconButton(new(x+4,y+78,38,38),"back",pads.Count>0?()=>ChoosePad(-1):null,"Previous device");
        IconButton(new(r-42,y+78,38,38),"next",pads.Count>0?()=>ChoosePad(1):null,"Next device");
        var input=connected?PadValues(Input.GetJoyAxis(selectedPad,JoyAxis.LeftX),RawTriggers()):default;
        void Meter(float left,string label,float value,Color color)
        {
            Label(label,left,y+151,14,Dim,medium);
            Label($"{value*100:0}%",left+168,y+151,14,Text,bold,1);
            Box(new(left,y+168,168,6),Hover,3);
            if (Math.Abs(value)>.001f) Box(new(left,y+168,168*Math.Abs(value),6),color,3);
        }
        Meter(x,"Steering",input.X,High);
        Meter(x+206,"LT   Brake",input.Y,SlowColor);
        Meter(x+412,"RT   Gas",input.Z,GoColor);
        Label($"Stick dead zone    {stickDead*100:0}%",x,y+213,14,Text,bold);
        void Dead(float step) { stickDead=Math.Clamp(stickDead+step,.05f,.45f); SaveController(); QueueRedraw(); }
        IconButton(new(x+175,y+196,34,34),"minus",()=>Dead(-.01f),"Reduce by 1%");
        IconButton(new(x+215,y+196,34,34),"plus",()=>Dead(.01f),"Increase by 1%");
        Button(new(x+265,y+193,315,40),calibrating?"Press both fully, then click here":"Release both triggers, then calibrate",
            connected?CalibratePad:null,primary:calibrating);
        Label("BUTTONS",x,y+269,12,High,bold);
        Label("Select an action, then press a button. Shared bindings swap.",r,y+269,13,Dim,medium,1);
        for (int i=0;i<padButtons.Length;i++)
        {
            int k=i;
            float top=y+287+i*44;
            Label(PadActions[i],x,top+18,15,Text,bold);
            Button(new(r-266,top,266,36),bindAction==i?"Press a button…":padButtons[i].ToString(),
                connected?()=>{bindAction=k;calibrating=false;QueueRedraw();}:null,primary:bindAction==i);
        }
        Label("A deliberate input takes over at 1× speed.",x,y+498,14,Dim);
        Label("Disconnecting pauses manual driving.",x,y+518,14,Dim);
        Button(new(r-245,y+484,118,46),"Defaults",()=>
        {
            stickDead=.14f; triggerRest=Vector2.Zero; triggerFull=Vector2.One;
            DefaultButtons.CopyTo(padButtons,0); bindAction=-1; calibrating=false;
            SaveController(); QueueRedraw();
        });
        Button(new(r-115,y+484,115,46),"Done",ControllerOptions,primary:true);
    }
}

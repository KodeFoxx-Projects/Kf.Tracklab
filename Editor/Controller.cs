using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] PadActions=["Camera","Pit request","Pause","AI / manual","Ghost","Call flatbed"];
    static readonly Key[] PadKeys=[Key.C,Key.P,Key.Escape,Key.Tab,Key.G,Key.T];
    static readonly JoyButton[] DefaultButtons=[JoyButton.Y,JoyButton.X,JoyButton.Start,JoyButton.Back,JoyButton.RightShoulder,JoyButton.LeftShoulder];
    readonly JoyButton[] padButtons=(JoyButton[])DefaultButtons.Clone();
    readonly HashSet<JoyButton> heldShortcuts=[];
    int selectedPad=-1,padSlot=0,bindAction=-1,calibrationIndex=-1;
    string padGuid="";
    bool waitForNeutral,selectedPadDisconnected,padMapped;
    (bool Saved,bool Custom)? lastTuneSave;
    // Each vector holds steering, brake and throttle, in that order.
    static readonly Vector3[] DefaultTune=[new(.14f,.04f,.04f),Vector3.One,Vector3.One];
    static readonly string[] TuneKeys=["deadzone","fullInput","curve"];
    readonly Vector3[] padTune=(Vector3[])DefaultTune.Clone();
    float stickDead { get=>padTune[0].X; set=>padTune[0].X=value; }
    bool controllerOpen,calibrating,padArmed;
    Vector2 triggerRest,triggerFull=Vector2.One,restCandidate;
    string PadConfig=>Path.Combine(Path.GetDirectoryName(configPath)!,"controller.cfg");

    void InitController()
    {
        LoadControllerProfile(ConnectedPads());
        Input.JoyConnectionChanged+=PadConnection;
    }

    void LoadControllerProfile(PadDevice[] pads)
    {
        DefaultButtons.CopyTo(padButtons,0);
        using var settings=new ConfigFile();
        bool loaded=settings.Load(PadConfig)==Error.Ok;
        if (loaded)
        {
            int policy=settings.GetValue("driving","assist",(int)DriveAssist.Assisted).AsInt32();
            driveAssist=Enum.IsDefined((DriveAssist)policy)?(DriveAssist)policy:DriveAssist.Assisted;
            padSlot=Math.Clamp(settings.GetValue("pad","slot",0).AsInt32(),-1,15);
            padGuid=settings.GetValue("pad","guid","").AsString();
            calibrationIndex=Math.Clamp(settings.GetValue("pad","instance",-1).AsInt32(),-1,15);
            // Older profiles only stored the last selected pad's endpoints.
            ReadAxes(settings,settings.HasSection(AxisSection)?AxisSection:"pad");
            // Older profiles can already use RB or LB. Give the newer
            // actions the buttons freed by those swaps.
            for (int i=0;i<padButtons.Length;i++)
                if (settings.HasSectionKey("pad",$"button{i}"))
                    AssignButton(i,(JoyButton)settings.GetValue("pad",$"button{i}").AsInt32());
        }
        ConnectPad(pads);
        LogController("startup",$"loaded={loaded}");
    }

    void LogController(string action,string result="")
    {
        bool calibration=triggerRest!=Vector2.Zero || triggerFull!=Vector2.One;
        playtest?.Write("controller",$"event={action} selected={selectedPad>=0} mapped={selectedPad>=0 && padMapped} neutralGuard={waitForNeutral} "+
            $"customCalibration={calibration} customTuning={!padTune.SequenceEqual(DefaultTune)} "+
            $"customBindings={!padButtons.SequenceEqual(DefaultButtons)}"+(result.Length>0?" "+result:""));
    }

    // The device ID is transient. Number identical models in device order
    // and keep that choice on reconnect, even if a different slot is assigned.
    string AxisSection=>$"axes_{Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(padGuid))}_{calibrationIndex}";

    void ReadAxes(ConfigFile settings,string section)
    {
        for (int option=0;option<3;option++)
        {
            var fallback=DefaultTune[option];
            if (option==0) fallback.X=settings.GetValue(section,"deadzone",fallback.X).AsSingle();
            var values=settings.GetValue(section,"tune_"+TuneKeys[option],fallback).AsVector3();
            for (int axis=0;axis<3;axis++) SetTune(axis,option,values[axis],false);
        }
        var zero=settings.GetValue(section,"rest",Vector2.Zero).AsVector2();
        var full=settings.GetValue(section,"full",Vector2.One).AsVector2();
        (triggerRest,triggerFull)=ValidCalibration(zero,full)?(zero,full):(Vector2.Zero,Vector2.One);
    }

    void WriteAxes(ConfigFile settings)
    {
        if (padSlot<0) return;
        settings.SetValue(AxisSection,"deadzone",stickDead);
        for (int option=0;option<3;option++)
            settings.SetValue(AxisSection,"tune_"+TuneKeys[option],padTune[option]);
        settings.SetValue(AxisSection,"rest",triggerRest);
        settings.SetValue(AxisSection,"full",triggerFull);
    }

    // Godot uses SDL's mapped axes and buttons on both macOS and Windows.
    // Bluetooth may change device IDs and order on reconnect. A GUID identifies
    // a model. Older settings disambiguated identical pads by absolute slot.
    readonly record struct PadDevice(int Id,string Guid,bool Mapped);

    static PadDevice[] ConnectedPads()=>Input.GetConnectedJoypads()
        .Select(id=>new PadDevice(id,Input.GetJoyGuid(id),Input.IsJoyKnown(id))).ToArray();

    void ConnectPad(PadDevice[] pads,int added=-1)
    {
        if (selectedPad>=0 || padSlot<0) return;
        int slot=padSlot;
        if (padGuid.Length>0)
        {
            if (calibrationIndex>=0)
            {
                int remaining=calibrationIndex;
                slot=Array.FindIndex(pads,p=>p.Guid==padGuid && remaining--==0);
            }
            else if (added>=0) slot=Array.FindIndex(pads,p=>p.Id==added && p.Guid==padGuid);
            else if (slot>=pads.Length || pads[slot].Guid!=padGuid)
                slot=Array.FindIndex(pads,p=>p.Guid==padGuid);
        }
        else if (slot==0 && pads.Length>0 && !pads[0].Mapped)
        {
            int mapped=Array.FindIndex(pads,p=>p.Mapped);
            if (mapped>=0) slot=mapped;
        }
        if (slot<0 || slot>=pads.Length || added>=0 && pads[slot].Id!=added) return;
        bool reconnect=selectedPadDisconnected;
        SelectPad(slot,pads[slot]);
        calibrationIndex=pads.Take(slot).Count(p=>p.Guid==padGuid);
        if (added>=0) LogController(reconnect?"reconnect":"connect");
    }

    void SelectPad(int slot,PadDevice pad)
    {
        ClearPadTest();
        heldShortcuts.Clear();
        padSlot=slot;
        selectedPad=pad.Id;
        padMapped=pad.Mapped;
        selectedPadDisconnected=false;
        lastTuneSave=null;
        padGuid=pad.Guid;
        bindAction=-1;
        stickLatched=calibrating=padArmed=false;
        // A manual launch from the garage may start at full throttle. Only
        // suppress held manual controls when switching pads on a live car.
        waitForNeutral=selectedPad>=0 && view==View.Race;
    }

    void SaveController(bool tuning=false)
    {
        using var settings=new ConfigFile();
        if (!LoadForUpdate(settings)) return;
        SaveController(settings,tuning:tuning);
    }

    bool LoadForUpdate(ConfigFile settings)
    {
        if (!File.Exists(PadConfig) || settings.Load(PadConfig)==Error.Ok) return true;
        Notify("Could not read controller settings");
        return false;
    }

    void SaveController(ConfigFile settings,bool selection=false,bool tuning=false)
    {
        WriteAxes(settings);
        settings.SetValue("driving","assist",(int)driveAssist);
        settings.SetValue("pad","slot",padSlot);
        settings.SetValue("pad","guid",padGuid);
        settings.SetValue("pad","instance",calibrationIndex);
        for (int i=0;i<padButtons.Length;i++) settings.SetValue("pad",$"button{i}",(int)padButtons[i]);
        bool saved=settings.Save(PadConfig)==Error.Ok;
        if (!saved) Notify("Could not save controller settings");
        // A held tuning key can save repeatedly. Only log changes to the reported state.
        var state=(saved,!padTune.SequenceEqual(DefaultTune));
        if (tuning && lastTuneSave==state) return;
        lastTuneSave=tuning?state:null;
        LogController(selection?"selection":"save",$"saved={saved}");
    }

    void PadConnection(long device,bool connected)
    {
        if (closing) return;
        if (!connected && selectedPad==device)
        {
            ClearPadTest();
            // Do not hand a running car to the remaining controller. A new
            // selection or reconnection must first produce a neutral sample.
            selectedPad=-1;
            selectedPadDisconnected=true;
            playtest?.Write("controller","event=disconnect");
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
            ConnectPad(ConnectedPads(),(int)device);
            if (waitForNeutral && selectedPad==device && racePaused)
                Notify("Controller connected  ·  Centre the stick and release both triggers before resuming");
        }
        QueueRedraw();
    }

    void ChoosePad(int delta)
    {
        var pads=ConnectedPads();
        int slot=Array.FindIndex(pads,p=>p.Id==selectedPad);
        // Keep the keyboard-only option available to the mouse. Navigating
        // here with the pad must not disable the only way back.
        slot=usingPad && pads.Length>0 ? (slot+delta+pads.Length)%pads.Length :
            (slot+delta+pads.Length+2)%(pads.Length+1)-1;
        ChoosePad(pads,slot);
    }

    void ChoosePad(PadDevice[] pads,int slot)
    {
        using var settings=new ConfigFile();
        if (!LoadForUpdate(settings)) return;
        WriteAxes(settings);
        SelectPad(slot,slot<0?new(-1,"",false):pads[slot]);
        calibrationIndex=pads.Take(slot).Count(p=>p.Guid==padGuid);
        ReadAxes(settings,AxisSection);
        SaveController(settings,selection:true);
        QueueRedraw();
    }

    static bool ValidCalibration(Vector2 low,Vector2 high) =>
        low.X is >= -1 and <= 1 && low.Y is >= -1 and <= 1 &&
        high.X<=1 && high.Y<=1 && high.X-low.X>=.25f && high.Y-low.Y>=.25f;

    Vector2 RawTriggers()=>new(Input.GetJoyAxis(selectedPad,JoyAxis.TriggerLeft),
        Input.GetJoyAxis(selectedPad,JoyAxis.TriggerRight));

    void CalibratePad()=>CalibratePad(RawTriggers());

    void CalibratePad(Vector2 triggers)
    {
        bindAction=-1;
        if (!calibrating)
        {
            restCandidate=triggers;
            calibrating=true;
        }
        else
        {
            calibrating=false;
            if (!ValidCalibration(restCandidate,triggers))
                Notify("Calibration skipped  ·  Release both triggers, then fully press both");
            else
            {
                triggerRest=restCandidate; triggerFull=triggers;
                padArmed=false;
                waitForNeutral=view==View.Race;
                Notify("Calibration set  ·  Release both triggers and check each reaches 100%");
                SaveController();
            }
        }
        QueueRedraw();
    }

    float TuneValue(int axis,int option)=>padTune[option][axis];

    void SetTune(int axis,int option,float value,bool save=true)
    {
        if (!float.IsFinite(value)) value=DefaultTune[option][axis];
        padTune[option][axis]=option switch
        {
            0=>Math.Clamp(value,0,.45f),
            1=>Math.Clamp(value,.55f,1),
            _=>Math.Clamp(value,.5f,2)
        };
        if (!save) return;
        padArmed=false;
        waitForNeutral=view==View.Race;
        SaveController(tuning:true);
        QueueRedraw();
    }

    void ResetAxis(int axis)
    {
        for (int option=0;option<3;option++)
            SetTune(axis,option,DefaultTune[option][axis],option==2);
    }

    static float ShapeInput(float unit,float dead,float full,float curve)=>
        MathF.Pow(Math.Clamp((unit-dead)/(full-dead),0,1),curve);

    Vector3 CalibratedValues(float stick,Vector2 pedals)=>new(
        Math.Clamp(stick,-1,1),
        Math.Clamp((pedals.X-triggerRest.X)/(triggerFull.X-triggerRest.X),0,1),
        Math.Clamp((pedals.Y-triggerRest.Y)/(triggerFull.Y-triggerRest.Y),0,1));

    Vector3 PadValues(float stick,Vector2 pedals)=>PadValues(CalibratedValues(stick,pedals));

    Vector3 PadValues(Vector3 unit)=>new(
        MathF.CopySign(ShapeInput(Math.Abs(unit.X),stickDead,padTune[1].X,padTune[2].X),unit.X),
        ShapeInput(unit.Y,padTune[0].Y,padTune[1].Y,padTune[2].Y),
        ShapeInput(unit.Z,padTune[0].Z,padTune[1].Z,padTune[2].Z));

    void DriveWithPad(Vector3 unit,ref float steer,ref float throttle,ref float brake)
    {
        // Use physical travel above the dead zone for takeover. A sensitive
        // curve must not amplify drift, or a soft curve disguise a held pedal.
        var travel=(unit.Abs()-padTune[0])/(Vector3.One-padTune[0]);
        float pressure=Math.Max(travel.X,Math.Max(travel.Y,travel.Z));
        const float neutral=.035f;
        if (waitForNeutral)
        {
            if (pressure>=neutral) return;
            if (!race.AutoDrive)
            {
                // A manual car applies the tuned output on the very next
                // frame. Check for amplified drift before releasing the guard.
                var output=PadValues(unit).Abs();
                if (Math.Max(output.X,Math.Max(output.Y,output.Z))>=neutral) return;
            }
            waitForNeutral=false;
            playtest?.Write("controller","event=neutral-released");
            if (!race.AutoDrive) return;
        }
        if (race.AutoDrive)
        {
            // Spectating with an overlay or on a drill's rolling approach
            // cannot change owners. Require fresh neutral after the overlay.
            if (practice!=null || deskOpen || confirmExit) { padArmed=false; return; }
            if (pressure<neutral) padArmed=true;
            if (!padArmed || pressure<.16f) return;
            SwitchDriver("pad-axis");
        }
        // The F7/F9 panels leave the clock running. Continue the manual
        // driver's steering and pedal inputs even on the first takeover step.
        var input=PadValues(unit);
        // Device provenance is telemetry only. A keyboard steering tap must
        // not disengage pressure regulation while a trigger is held.
        race.GamepadDriving=(steer==0 && input.X!=0) || input.Y>brake || input.Z>throttle;
        if (race.GamepadDriving && pressure>=.16f) usingPad=true;
        race.PadStick=input.X;
        if (steer==0) steer=Vehicle.For(carClass).PadSteering(input.X,race.Speed,race.TyreGripFactor);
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
        if (e is not InputEventJoypadButton button) return false;
        var code=button.ButtonIndex;
        if (!button.Pressed) { heldShortcuts.Remove(code); return false; }
        usingPad=true;
        QueueRedraw();
        if (confirmExit) return PadMenuButton(code);
        if (benchmarking)
        {
            if (code==JoyButton.B) CancelBenchmark();
            return true;
        }
        if (controllerOpen && padTesting) { PadButtonTest(code); return true; }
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
                JoyButton.A=>Key.Enter, JoyButton.B=>Key.Escape,
                JoyButton.LeftShoulder=>Key.Pageup, JoyButton.RightShoulder=>Key.Pagedown, _=>Key.None
            };
            return NavigateMix(keyCode);
        }
        if (deskOpen && code==JoyButton.B && (view!=View.Race || padButtons[2]!=code))
        { if(InLogReport) CloseReport(); else Desk(deskTab); return true; }
        if (home && opening<Sting && dialog==Dialog.None && !deskOpen)
        {
            if (code is JoyButton.A or JoyButton.B or JoyButton.Start) Skip(IntroSkip.Gamepad);
            return true;
        }
        if (home && dialog==Dialog.None && !deskOpen && code==JoyButton.Start)
        { GraphicsOptions(); return true; }
        int action=Array.IndexOf(padButtons,code);
        // A remapped Pause can open the menu, but must never steal the
        // menu's own selection and navigation controls once it is open.
        bool mappedPause=view==View.Race && dialog==Dialog.None && !ConfirmingRecovery && action==2;
        if(sceneLab is { Live:true })
        {
            if(code is JoyButton.DpadUp or JoyButton.DpadDown)
            {
                StepLabFocus(code==JoyButton.DpadUp);
                return true;
            }
            if(code==JoyButton.A) { ActivateMenuFocus(); return true; }
            if(code==JoyButton.B) { CloseLab(false); return true; }
            if(code==JoyButton.Start) { PauseRace(true); return true; }
        }
        if (PadMenuOpen)
        {
            if (PadMenuButton(code)) return true;
            if (!mappedPause) return false;
        }
        if (view!=View.Race)
        {
            if (home || deskOpen || dialog!=Dialog.None) return false;
            if(Plan && code==JoyButton.LeftStick && mode is not (Mode.Props or Mode.Sculpt)) { StartSculpt(); return true; }
            if(Plan && mode==Mode.Sculpt && SculptKey(code switch {
                JoyButton.DpadLeft=>Key.Left,JoyButton.DpadRight=>Key.Right,JoyButton.DpadUp=>Key.Up,JoyButton.DpadDown=>Key.Down,
                JoyButton.LeftShoulder=>Key.Bracketleft,JoyButton.RightShoulder=>Key.Bracketright,
                JoyButton.LeftStick=>Key.End,JoyButton.A=>Key.Enter,JoyButton.B=>Key.V,JoyButton.X=>Key.Space,JoyButton.Y=>Key.J,
                _=>Key.None })) return true;
            if(Plan && mode==Mode.Props && PropButton(code)) return true;
            if(Plan && RoadToolKey(code switch {
                JoyButton.RightStick=>Key.R, JoyButton.B when EditingRoad=>Key.R,
                JoyButton.LeftShoulder=>Key.Pageup, JoyButton.RightShoulder=>Key.Pagedown,
                JoyButton.DpadLeft=>Key.Left, JoyButton.DpadRight=>Key.Right,
                JoyButton.DpadUp=>Key.Up, JoyButton.DpadDown=>Key.Down,
                JoyButton.A=>Key.Enter, JoyButton.X=>Key.Space, JoyButton.Y=>Key.Delete,
                _=>Key.None })) return true;
            if(BridgeKey(code switch {JoyButton.DpadLeft=>Key.Left,JoyButton.DpadRight=>Key.Right,
                JoyButton.A=>Key.Enter,_=>Key.None})) return true;
            if(Plan && code==JoyButton.DpadUp) { OpenObjectTools(); return true; }
            if(EstimateVisible && code is JoyButton.DpadLeft or JoyButton.DpadRight)
            { StepEstimate(code==JoyButton.DpadLeft?-1:1); return true; }
            if (code==JoyButton.Start) PrepareRace();
            else if (Plan && code==JoyButton.Y) OpenKerbPaint();
            else if (Plan && code==JoyButton.X) OpenBarriers();
            else if (Plan && code==JoyButton.DpadDown) OpenPaving();
            else if (Plan && code==JoyButton.A) StartGuidedCorner();
            else if (Plan && code is JoyButton.LeftShoulder or JoyButton.RightShoulder)
                SelectLessonTurn(code==JoyButton.LeftShoulder?-1:1);
            else if (code==JoyButton.B) GoHome();
            else return false;
            return true;
        }
        if(!deskOpen && inRecovery && backInPit && !racePaused && code==JoyButton.Y)
        { WatchReplay(); return true; }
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
        // A held shortcut must not fire again until released.
        if (PadKeys[action] is Key.Tab or Key.G or Key.T && !heldShortcuts.Add(code)) return true;
        using var key=new InputEventKey{Keycode=PadKeys[action],Pressed=true};
        bool hadRequest=race.PitRequested;
        RaceInput(key,fromPad:true);
        if (key.Keycode==Key.P && !hadRequest && race.PitRequested)
            playtest?.Write("pit",$"Box requested · source=pad-button · {DrivingContext()}");
        return true;
    }

}

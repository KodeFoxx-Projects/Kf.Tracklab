using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyKeyboardMenus(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string context)
        {
            if(!ok) throw new InvalidOperationException("Keyboard menus · "+context);
        }
        void Press(Key code,bool shift=false)
        {
            using var input=new InputEventKey {Keycode=code,Pressed=true,ShiftPressed=shift};
            _Input(input);
        }
        Check(isolated,"requires a disposable profile");
        // This probe drives _Input directly and exits afterwards. A physical mouse
        // motion during a screenshot would otherwise clear its keyboard focus.
        SetProcessInput(false);
        selectedPad=-1;
        Welcome();
        await frame();
        Press(Key.Tab);
        Check(keyboardFocus && padArea!=default && !usingPad,"enter keyboard focus without a controller");
        var designer=padArea;
        Press(Key.Tab); Press(Key.Tab,true);
        Check(padArea==designer,"backwards traversal");
        Press(Key.Down);
        await capture("Keys-Home");
        Press(Key.Enter); Press(Key.Enter);
        Check(home && choosingHotlap && dialog==Dialog.Library,"Hotlap chooses a circuit first");
        Check(FrameScene=="Library","library has its own frame diagnostics");
        await frame();
        await capture("Keys-Circuits");
        Press(Key.Escape); await frame();
        Check(home && !choosingHotlap && padArea==hotlapButton,"cancel restores Hotlap focus");
        Check(FrameScene=="Menu","Back restores menu frame diagnostics");
        Press(Key.F5); await frame();
        Check(choosingHotlap && FocusedTarget().Hint.StartsWith("Open circuit"),"F5 selects first circuit");
        Press(Key.Enter); Press(Key.Enter);
        Check(dialog==Dialog.Setup && view!=View.Race,"open hotlap and ignore stale activation");
        await frame();
        var first=padArea;
        Press(Key.Tab,true); Press(Key.Tab);
        Check(first!=default && padArea==first,"garage wrap");
        Press(Key.Enter); await frame();
        Press(Key.Down); Press(Key.Enter);
        await frame();
        Check(DriverSpeaker==1 && inspectDriver,"select Bryce");
        Press(Key.Tab);
        Check(FocusedTarget().Hint.Contains("Bryce"),"find driver preview");
        Press(Key.Enter);
        Press(Key.Tab);
        Press(Key.Enter); await frame();
        Press(Key.Down); Press(Key.Escape); await frame();
        Check(voiceList==VoiceList.Closed && dialog==Dialog.Setup &&
            padArea==VoiceField(VoiceList.Engineer),"dismiss voice list and restore engineer focus");
        Press(Key.Enter); await frame();
        for(int i=0;i<5;i++) Press(Key.Down);
        Press(Key.KpEnter);
        await frame();
        Check(EngineerSpeaker==TrackAudio.GpFemaleSpeaker && DriverSpeaker==1,"select engineer independently");
        Press(Key.Tab);
        Check(FocusedTarget().Hint.Contains("GP Lambiasa F"),"find engineer preview");
        Press(Key.Enter);
        await capture("Keys-Voices");
        Press(Key.F6); await frame();
        int row=mixRow;
        Press(Key.Tab);
        Check(mixOpen && row!=mixRow,"mixer keeps keyboard commands");
        Press(Key.Escape); await frame();
        Press(Key.Tab);
        Check(padArea==first,"return to voices");
        for(int i=0;i<4;i++) Press(Key.Tab,true);
        Check(padArea==paintButton,"reach colour mixer");
        Press(Key.Enter); await frame();
        var paint=(hue,saturation,brightness);
        Press(Key.E,true); Press(Key.Left,true); Press(Key.Down,true);
        Check(EditingPaint && Math.Abs(hue-paint.hue-1f/360)<.0001f &&
            Math.Abs(saturation-paint.saturation+.01f)<.0001f &&
            Math.Abs(brightness-paint.brightness+.01f)<.0001f,"fine colour steps");
        Press(Key.Enter); await frame();
        Check(!mixing && padArea==paintButton,"finish custom paint");
        for(int i=0;i<3;i++) Press(Key.Tab);
        Press(Key.Enter); await frame();
        Check(dialog==Dialog.StartWeather,"garage opens weather before loading");
        Press(Key.Enter); await frame();
        Check(dialog==Dialog.StartTyres,"accept default weather");
        Press(Key.Enter); await frame();
        Check(dialog==Dialog.StartReview,"accept automatic tyres");
        Press(Key.Enter); await frame();
        Check(view==View.Race && !racePaused && !keyboardFocus && race.AutoDrive,"launch");
        Press(Key.Tab);
        Check(!race.AutoDrive && !keyboardFocus,"live driver handoff");
        Press(Key.Escape); await frame();
        Press(Key.Tab);
        var resume=padArea;
        Press(Key.Right);
        await frame();
        Check(racePaused && !race.AutoDrive && padArea==resume && pauseView==PauseView.Telemetry,"keep timing shortcuts");
        Press(Key.Down); Press(Key.Down); Press(Key.Enter); await frame();
        Check(pauseHelp && racePaused,"open driving controls");
        Press(Key.Escape); await frame();
        Check(!pauseHelp && racePaused,"back without resuming");
        async Task Weather()
        {
            Press(Key.Tab);
            for(int i=0;i<3;i++) Press(Key.Down);
            Press(Key.Right);
            Check(padArea==PauseLabButton,"scene lab beside weather");
            Press(Key.Left);
            Press(Key.Enter); await frame();
            Check(weatherChoice==conditions && racePaused,"open weather");
        }
        await Weather();
        Press(Key.Left); await frame();
        Press(Key.Enter); await frame();
        Check(racePaused && rainLevel==1 && lensRain?.Visible==true,"restart in heavy rain");

        void Pad(JoyButton key)
        {
            using var input=new InputEventJoypadButton {Device=3,Pressed=true,ButtonIndex=key};
            Check(HandlePad(input),"graphics controller "+key);
        }
        selectedPad=3;
        Press(Key.F10); await frame();
        Press(Key.F6); await frame();
        Check(mixOpen && racePaused,"F6 from paused settings");
        Press(Key.Escape); await frame();
        Check(!mixOpen && dialog==Dialog.Graphics && racePaused,"Escape preserves settings and pause");
        Pad(JoyButton.DpadDown);
        if(FocusedTarget().Hint.Contains("Hardware"))
        {
            Pad(JoyButton.A); await frame();
            Check(settingsPage==DevicePage,"GPU and FPS page");
            Pad(JoyButton.B); await frame();
            Check(dialog==Dialog.Graphics && settingsPage==0 && racePaused &&
                FocusedTarget().Area==graphicsDeviceButton,"back to GPU & FPS in graphics");
            Pad(JoyButton.DpadDown);
            if(FocusedTarget().Hint.Contains("Hardware")) Pad(JoyButton.DpadDown);
        }
        for(int i=0;i<3;i++) Pad(JoyButton.DpadRight);
        // Anti-aliasing, wind / scale, shadows, flares, then rain on lens.
        for(int i=0;i<5;i++) Pad(JoyButton.DpadDown);
        Check(useLensDrops,"lens default");
        Pad(JoyButton.A); await frame();
        Check(!useLensDrops && lensRain?.Visible==false && drops?.Visible==true && rainLevel==1,"disable just lens drops");
        await capture("Keys-Lens");
        useLensDrops=true;
        Preferences(System.IO.Path.GetDirectoryName(configPath)!);
        Check(!useLensDrops,"remember lens setting");
        Pad(JoyButton.A); await frame();
        Check(useLensDrops && lensRain?.Visible==true,"restore lens without restarting");
        Pad(JoyButton.B); await frame();
        selectedPad=-1;

        await Weather();
        Press(Key.Up); Press(Key.Enter); await frame();
        var oldAngle=angle;
        Press(Key.C);
        Press(Key.Right); Press(Key.Enter); await frame();
        Check(forecastOpen && draft.Randomise && angle==oldAngle && weatherChoice==3,"edit plan without driving");
        Press(Key.Tab); Press(Key.Enter); await frame();
        Check(draft.Duration==0,"one-minute slots");
        await capture("Keys-Forecast");
        Press(Key.Escape); await frame();
        Check(!forecastOpen && weatherChoice==3 && !changingWeather && racePaused,"discard forecast");
        Press(Key.Up); Press(Key.Enter); await frame();
        Press(Key.Tab,true); Press(Key.Enter); await frame();
        Check(!forecastOpen && schedule!=null && changingWeather && racePaused,"start weather plan");
        Press(Key.Escape); await frame();
        Press(Key.Escape); await frame();
        GoHome(); await frame();
        Press(Key.Tab); Press(Key.Enter); await frame();
        Check(!confirmExit && racePaused && view==View.Race,"focus Cancel before confirming exit");
        EndSession();
        Open(Dialog.Save); await frame();
        string title=nameBox.Text;
        Press(Key.Left); Press(Key.Tab);
        Check(!keyboardFocus && nameBox.Text==title,"preserve the name field");
        Press(Key.Escape); await frame();
        var oldView=view;
        Press(Key.Tab);
        Check(view!=oldView && !keyboardFocus,"preserve designer view switch");
        GD.Print("Keyboard menus passed · voices, mixer, driving, timing, rain toggle, forecast, cancel and text");
    }
}

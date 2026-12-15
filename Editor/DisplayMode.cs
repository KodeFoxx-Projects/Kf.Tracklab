using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    bool confirmExit, discardOnExit;
    void RequestExit()
    {
        nameBox.Visible=false;
        confirmExit=true;
        targets.Clear();
        QueueRedraw();
    }
    void CancelExit()
    {
        confirmExit=false;
        nameBox.Visible=dialog==Dialog.Save;
        targets.Clear();
        QueueRedraw();
    }
    void DrawExitPrompt()
    {
        var box=new Rect2(Size/2-new Vector2(231,108),new Vector2(462,216));
        Box(new Rect2(Vector2.Zero,Size),new Color("080b11c0"));
        Register(new Rect2(Vector2.Zero,Size),CancelExit);
        Register(box);
        FloatBox(box,14); Box(box,Panel,14);
        float x=box.Position.X+28,y=box.Position.Y;
        Icon("power",new(x+13,y+41),High,25);
        if(saveFailed)
        {
            Label("Autosave failed",x+39,y+40,23,Warning,bold);
            Label("Your latest edits could not be saved.",x,y+88,16,Text,medium);
            Label("Check free space and folder permissions, then retry.",x,y+114,14,Dim);
            Button(new(x,y+151,92,41),"Cancel",CancelExit,bare:true);
            Button(new(x+97,y+151,181,41),"Exit without saving",()=>{ discardOnExit=true; BeginShutdown(); });
            Button(new(x+284,y+151,122,41),"Retry",BeginShutdown,primary:true);
            return;
        }
        Label("Exit TrackLab?",x+39,y+40,23,Text,bold);
        Label(view==View.Race?"This will end the current Hotlap session.":"Your circuit will be here when you return.",x,y+88,16,Text,medium);
        Label("Your design and driver progress are saved locally.",x,y+114,14,Dim);
        Button(new(x,y+151,194,41),"Cancel",CancelExit,bare:true);
        Button(new(x+204,y+151,202,41),"Exit game",BeginShutdown,"power",true);
    }

    bool fullScreenPreference, observedFullScreen;
    Window.ModeEnum restoreMode=Window.ModeEnum.Windowed;
    bool IsFullScreen => GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;
    string DisplayIcon => IsFullScreen ? "restore" : "fit";
    string DisplayHint => (IsFullScreen ? "Exit full screen" : "Full screen")+"  ·  F11";

    static bool DisplayKey(InputEventKey key) =>
        key.Keycode==Key.F11 ||
        key.AltPressed && key.Keycode is Key.Enter or Key.KpEnter ||
        key.CtrlPressed && key.MetaPressed && key.Keycode==Key.F && OS.GetName()=="macOS";

    // Large Retina panels can have seven times the pixel count of the game
    // window. Bound only the 3D buffer. Text and controls keep native pixels.
    float SceneScale(Vector2I size)
    {
        float pixels=Math.Max(1f,(float)size.X*size.Y);
        return quality switch
        {
            0=>Math.Clamp(MathF.Sqrt(1100000f/pixels),.25f,.82f),
            1=>Math.Clamp(MathF.Sqrt(2304000f/pixels),.25f,1f),
            _=>1f
        };
    }

    void InitDisplay()
    {
        var window=GetWindow();
        observedFullScreen=IsFullScreen;
        if(!isolated && captureLeft<=0 && fullScreenPreference && !observedFullScreen &&
            !OS.GetCmdlineArgs().Any(a=>a is "--windowed" or "-w" or "--maximized" or "-m") &&
            DisplayServer.GetName()!="headless")
            window.Mode=Window.ModeEnum.Fullscreen;
        window.SizeChanged+=RefreshDisplay;
        RefreshDisplay();
    }

    void RefreshDisplay()
    {
        var window=GetWindow();
        window.Scaling3DScale=SceneScale(window.Size);
        window.Msaa3D=quality==0 ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa2X;
        world.Shadows(useShadows);
        bool fullscreen=IsFullScreen;
        // A system window button can also change the mode. Do not turn a
        // temporary command-line override into a permanent setting on launch.
        if(observedFullScreen!=fullscreen)
        {
            observedFullScreen=fullscreen;
            if(fullScreenPreference!=fullscreen)
            {
                fullScreenPreference=fullscreen;
                SavePreferences();
            }
        }
        playtest?.Write("display",FormattableString.Invariant(
            $"{window.Mode} · {window.Size} · 3D scale {window.Scaling3DScale:F2} · {QualityNames[quality]} shadows={useShadows} focus={useFocus} flares={useFlares}"));
        QueueRedraw();
    }

    void ToggleFullScreen()
    {
        if(DisplayServer.GetName()=="headless") return;
        FinishDrag();
        var window=GetWindow();
        bool enter=!IsFullScreen;
        if(enter) restoreMode=window.Mode==Window.ModeEnum.Maximized ? Window.ModeEnum.Maximized : Window.ModeEnum.Windowed;
        window.Mode=enter ? Window.ModeEnum.Fullscreen : restoreMode;
        // macOS may complete the native transition at a later SizeChanged.
        if(IsFullScreen==enter && observedFullScreen!=enter) RefreshDisplay();
    }
}

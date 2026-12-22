using Godot;
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace TrackLab;

public partial class Studio
{
    bool confirmExit, discardOnExit, resumeOnCancel;
    void RequestExit()
    {
        if(view==View.Race && !racePaused && !backInPit)
        {
            PauseRace(true);
            resumeOnCancel=true;
        }
        nameBox.Visible=false;
        confirmExit=true;
        targets.Clear();
        QueueRedraw();
    }
    void CancelExit()
    {
        confirmExit=returnToStart=false;
        if(resumeOnCancel && view==View.Race && focused) PauseRace(false);
        resumeOnCancel=false;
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
        if(returnToStart)
        {
            Label(saveFailed?"Autosave failed":"Return to start?",x+39,y+40,23,saveFailed?Warning:Text,bold);
            Label(saveFailed?"Your circuit edits could not be saved.":"This ends your Hotlap and keeps your circuit.",x,y+88,16,Text,medium);
            if(saveFailed) Label("Check free space and folder permissions, then retry.",x,y+114,14,Dim);
            Button(new(x,y+151,194,41),"Cancel",CancelExit,bare:true);
            Button(new(x+204,y+151,202,41),saveFailed?"Retry":"Start screen",CompleteHome,primary:true);
            return;
        }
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
    Action? restoreIntroZoom;

    void EndIntroZoom()
    {
        restoreIntroZoom?.Invoke();
        restoreIntroZoom=null;
    }
    bool pendingResize;
    ulong resizeLogAt;
    Vector2I lastWindowSize;
    Vector2 lastCanvasSize;
    int resizeSignals, resizeUpdates;
    ulong longestResizeUs,resizeBegin,resizeEnd;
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
        if(filmLook) return FilmScale(pixels);
        float preset=quality switch
        {
            0=>Math.Clamp(MathF.Sqrt(1100000f/pixels),.25f,.82f),
            1=>Math.Clamp(MathF.Sqrt(2304000f/pixels),.25f,1f),
            // Supersample up to a 5K image. On wider displays keep the
            // longest side within 8192, without going below Native.
            3 or 4=>Math.Clamp(Math.Min(MathF.Sqrt(14745600f/pixels),
                8192f/Math.Max(1,Math.Max(size.X,size.Y))),1f,quality==3?1.25f:1.5f),
            _=>1f
        };
        // The user limit is independent of the quality preset. A limit
        // cannot upscale a small window, nor does it affect the HUD.
        return renderLimit==0 ? preset : Math.Min(preset,
            Math.Max(.25f,renderLimit/(float)Math.Max(1,size.Y)));
    }

    Viewport.Msaa RequestedSamples => edgeMode switch
    {
        1=>Viewport.Msaa.Disabled,
        2=>Viewport.Msaa.Msaa2X,
        3=>Viewport.Msaa.Msaa4X,
        4=>Viewport.Msaa.Msaa8X,
        _=>quality switch {
            0=>Viewport.Msaa.Disabled,
            1 or 2=>Viewport.Msaa.Msaa2X,
            _=>Viewport.Msaa.Msaa4X
        }
    };

    Viewport.Msaa SceneSamples(Vector2I size,float scale)
    {
        // A 4K frame at 4× already needs ~250 MiB for colour and depth.
        // Lower the sample count first, preserving the user's preference
        // when they later resize. The GL driver applies its own limit too.
        float pixels=(float)size.X*size.Y*scale*scale;
        if(filmLook) return pixels<=2_304_001 ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Msaa2X;
        var ceiling=pixels switch {
            <=4194304=>Viewport.Msaa.Msaa8X,
            <=8388608=>Viewport.Msaa.Msaa4X,
            <=16777216=>Viewport.Msaa.Msaa2X,
            _=>Viewport.Msaa.Disabled
        };
        return RequestedSamples>ceiling ? ceiling : RequestedSamples;
    }

    void InitDisplay()
    {
        var window=GetWindow();
        observedFullScreen=IsFullScreen;
        // Godot can consume --windowed before game code runs. Accept it
        // after the separator too. Leave captures and isolated tests at
        // their requested size unless testing the packaged launch itself.
        var args=OS.GetCmdlineUserArgs();
        bool launchDisplay=!isolated || args.Contains("--package-display");
        bool windowed=args.Contains("--windowed") || OS.GetCmdlineArgs().Any(a=>a is "--windowed" or "-w" or "--maximized" or "-m");
        if(captureLeft<=0 && launchDisplay && !windowed && window.Mode==Window.ModeEnum.Windowed &&
            (OS.HasFeature("template") || fullScreenPreference) && DisplayServer.GetName()!="headless")
            window.Mode=Window.ModeEnum.Fullscreen;
        window.SizeChanged+=QueueDisplayResize;
        RefreshDisplay();
    }

    // macOS can send multiple window and canvas notifications for a single
    // presentation. Touch the render targets once, at the final size for that
    // frame. Keep the log out of the resize loop and report the settled size.
    void QueueDisplayResize()
    {
        pendingResize=true;
        resizeEnd=Time.GetTicksUsec();
        if(resizeSignals==0) resizeBegin=resizeEnd;
        resizeSignals++;
    }

    void FlushDisplayResize()
    {
        if(!pendingResize && resizeLogAt==0) return;
        if(pendingResize)
        {
            pendingResize=false;
            var window=GetWindow();
            if(window.Size.X<=0 || window.Size.Y<=0) return;
            if(lastWindowSize!=window.Size || lastCanvasSize!=Size || IsFullScreen!=observedFullScreen)
            {
                ulong start=Time.GetTicksUsec();
                RefreshDisplay(true);
                if(!home && (view!=View.Race || racePaused)) UpdateCamera();
                longestResizeUs=Math.Max(longestResizeUs,Time.GetTicksUsec()-start);
                resizeUpdates++;
                resizeLogAt=Time.GetTicksMsec()+140;
            }
        }
        if(resizeLogAt==0 || Time.GetTicksMsec()<resizeLogAt) return;
        LogDisplay();
    }

    void RefreshDisplay(bool resizing=false)
    {
        var window=GetWindow();
        lastWindowSize=window.Size;
        lastCanvasSize=Size;
        ApplySceneProfile(window,resizing);
        if(!resizing) CircuitWorld.SetCloudWind(WindVelocity);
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
        if(!resizing) LogDisplay();
        QueueRedraw();
    }

    // Applying a temporary film profile must never touch the user's window
    // or preference file, including during a native fullscreen resize.
    void ApplySceneProfile(Window window,bool resizing=false)
    {
        float scale=SceneScale(window.Size);
        if(!Mathf.IsEqualApprox(window.Scaling3DScale,scale)) window.Scaling3DScale=scale;
        var samples=SceneSamples(window.Size,scale);
        if(window.Msaa3D!=samples) window.Msaa3D=samples;
        if(resizing) return;
        world.SetLightingQuality(filmLook?2:quality);
        world.SetEconomyScenery(!filmLook && economyScenery);
        world.SetCrowdLevel(filmLook?3:crowdLevel);
        world.Shadows(filmLook || useShadows);
    }

    void LogDisplay()
    {
        var window=GetWindow();
        playtest?.Write("display",FormattableString.Invariant(
            $"{window.Mode} · {window.Size} · 3D scale {window.Scaling3DScale:F2} · {QualityNames[quality]} {EdgeLabel} renderLimit={renderLimit} economy={economyScenery} shadows={useShadows} focus={useFocus} flares={useFlares} signals={resizeSignals} updates={resizeUpdates} signalSpanMs={(resizeEnd-resizeBegin)/1000f:F2} maxCpuMs={longestResizeUs/1000f:F2}"));
        resizeSignals=resizeUpdates=0;
        resizeBegin=resizeEnd=0;
        resizeLogAt=longestResizeUs=0;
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
        QueueDisplayResize();
    }
}

// Godot 4.8 calls AppKit zoom synchronously both when maximizing and when
// leaving maximized mode for fullscreen. Its per-window duration override
// is internal. Use it only during the film, only for this known class and
// method signature. Unsupported hosts retain their usual window behavior.
internal static class MacIntroZoom
{
    const string ObjC="/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint object_getClass(nint receiver);
    [DllImport(ObjC)] static extern nint class_getSuperclass(nint cls);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC)] static extern nint class_getInstanceMethod(nint cls,nint sel);
    [DllImport(ObjC)] static extern nint method_getTypeEncoding(nint method);
    [DllImport(ObjC,EntryPoint="objc_msgSend")]
    static extern void SetDuration(nint receiver,nint selector,double seconds);

    static nint Handle() => (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);

    internal static Action? Begin(Window window)
    {
        if(!OperatingSystem.IsMacOS() || DisplayServer.GetName()!="macOS" ||
            OS.GetThreadCallerId()!=OS.GetMainThreadId() || window.IsEmbedded() ||
            window.GetWindowId()!=DisplayServer.MainWindowId ||
            (Engine.GetVersionInfo()["hex"].AsInt32()>>8)!=0x0408) return null;

        var handle=Handle();
        if(handle==0) return null;
        try
        {
            // AppKit observation can dynamically subclass GodotWindow.
            var godotClass=objc_getClass("GodotWindow");
            if(godotClass==0) return null;
            var native=object_getClass(handle);
            var cls=native;
            while(cls!=0 && cls!=godotClass) cls=class_getSuperclass(cls);
            if(cls==0) return null;
            var selector=sel_registerName("setAnimDuration:");
            var method=selector==0 ? 0 : class_getInstanceMethod(native,selector);
            // void(id, SEL, double) on arm64 and x86_64.
            if(method==0 || Marshal.PtrToStringUTF8(method_getTypeEncoding(method))!="v24@0:8d16") return null;
            // A positive sub-frame duration skips intermediate zoom sizes.
            // Zero would restore the system animation instead.
            SetDuration(handle,selector,.001);
            return () =>
            {
                if(OS.GetThreadCallerId()==OS.GetMainThreadId() && Handle()==handle)
                    SetDuration(handle,selector,-1); // Godot default, defer to AppKit.
            };
        }
        catch(Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }
}

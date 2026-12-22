using System;
using System.Threading.Tasks;
using Godot;

namespace TrackLab;

public partial class Studio
{
    const int DevicePage=5, ResultDevicePage=6;
    GraphicsDevice resultDevice=null!;
    string deviceCaption="";
    int deviceOrigin;
    Rect2 deviceButton;

    void ShowResultDevice(GraphicsDevice measured,string caption,Rect2 origin)
    {
        resultDevice=measured;
        deviceCaption=caption;
        deviceOrigin=settingsPage;
        deviceButton=origin;
        GraphicsPage(ResultDevicePage);
    }
    GraphicsDevice device=null!;
    Task<GraphicsDevice>? deviceQuery;
    ulong nextDeviceRead,counterStart,counterFrames;
    bool showFps=true;
    readonly Godot.Label fpsText=new()
    {
        MouseFilter=MouseFilterEnum.Ignore,FocusMode=FocusModeEnum.None,Text="— FPS",
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
    };

    void InitPerformanceDisplay()
    {
        var overlay=new CanvasLayer { Layer=110 };
        AddChild(overlay);
        overlay.AddChild(fpsText);
        fpsText.AddThemeFontOverride("font",bold);
        fpsText.AddThemeFontSizeOverride("font_size",12);
        fpsText.AddThemeColorOverride("font_color",new Color("71ff97"));
        fpsText.AddThemeStyleboxOverride("normal",new StyleBoxFlat {
            BgColor=new Color("06150ff2"),CornerRadiusTopLeft=3,CornerRadiusTopRight=3,
            CornerRadiusBottomLeft=3,CornerRadiusBottomRight=3
        });
        // Size after the theme overrides so the default UI font cannot
        // expand the box into the first timing row during initialization.
        fpsText.Position=new(4,2);
        fpsText.Size=new(59,17);
        fpsText.Visible=showFps;
        UpdatePerformanceDisplay();
    }

    void UpdatePerformanceDisplay()
    {
        ulong now=Time.GetTicksUsec();
        if(deviceQuery is { IsCompleted:true } query)
        {
            device=query.IsCompletedSuccessfully?query.Result:device.Resolve([],OperatingSystem.IsMacOS());
            deviceQuery=null;
            playtest?.Write("graphics-device",device.Summary);
            if(dialog==Dialog.Graphics) QueueRedraw();
        }
        if(now>=nextDeviceRead && deviceQuery==null)
        {
            var current=GraphicsDevice.Current();
            if(device==null || current.Name!=device.Name || current.Method!=device.Method || current.Api!=device.Api)
            {
                device=current;
                deviceQuery=Task.Run(current.Inspect);
            }
            nextDeviceRead=now+5_000_000;
        }
        if(!showFps) return;
        if(counterStart==0)
        {
            counterStart=now; counterFrames=0;
            return;
        }
        counterFrames++;
        if(now-counterStart<500_000) return;
        fpsText.Text=$"{counterFrames*1_000_000d/(now-counterStart):F0} FPS";
        counterFrames=0;
        counterStart=now;
    }

    void ToggleFps()
    {
        fpsText.Visible=showFps=!showFps;
        counterStart=0;
        SavePreferences();
        QueueRedraw();
    }

    void CheckGraphicsDevice(Action<bool,string> check)
    {
        var gpu=new GraphicsDevice("NVIDIA GeForce RTX 4080/PCIe/SSE2","NVIDIA","gl_compatibility",
            "opengl3 4.6","Windows","Version unavailable","","");
        var selected=new GraphicsDevice.Adapter("NVIDIA GeForce RTX 4080","32.0.15.9999",true,0);
        var other=new GraphicsDevice.Adapter("Intel Graphics","1.2.3.4",true,0);
        var unreadable=selected with { StatusKnown=false };
        check(gpu.Resolve([unreadable],false).Status.Contains("status unavailable") &&
            gpu.Resolve([selected,unreadable],false).Driver==gpu.Driver &&
            gpu.Resolve([unreadable,selected],false).Status.Contains("Multiple matches"),
            "unreadable same-model card cannot make a driver match unique");
        check(gpu.Resolve([other,selected],false).Driver==selected.Version &&
            gpu.Resolve([other],false).Driver==gpu.Driver &&
            gpu.Resolve([selected,selected],false).Driver==gpu.Driver,"active and ambiguous GPU selection");
        check(gpu.Resolve([selected with { Started=false,Problem=43 }],false).Status.Contains("43") &&
            gpu.Resolve([selected with { Version="" }],false).Driver==gpu.Driver,"driver errors and missing version");
        check((gpu with { Name="llvmpipe" }).Resolve([],false).Status.Contains("Software") &&
            (gpu with { Name="Apple M4",Api="Metal" }).Resolve([],true).Status.Contains("macOS"),"software and Mac status");
        bool initial=showFps;
        var counter=fpsText.GetRect();
        check(counter.Position==new Vector2(4,2) && counter.End.Y<=20 && counter.End.X<=68 &&
            fpsText.MouseFilter==MouseFilterEnum.Ignore &&
            fpsText.GetThemeColor("font_color").IsEqualApprox(new Color("71ff97")),
            $"compact upper-left FPS clear of timing {counter}, colour {fpsText.GetThemeColor("font_color")}");
        ToggleFps();
        using var config=new ConfigFile();
        check(config.Load(configPath)==Error.Ok && config.GetValue("graphics","fps_counter").AsBool()!=initial &&
            fpsText.Visible!=initial,"FPS toggle persists");
        ToggleFps();
        check(fpsText.Visible==initial,"FPS counter restored");
        var oldFocus=focused;
        focused=true;
        ResetFrameWindow();
        lastDip=0;
        frameDip=false;
        stableFrames=0;
        ulong at=1;
        ObserveFrames(at);
        for(int i=0;i<700;i++) ObserveFrames(at+=i==10?92UL:16UL);
        var events=playtest!.Snapshot();
        check(Array.Exists(events,e=>e.Kind=="fps-dip" && e.Message.Contains("frameMs=92")) &&
            Array.Exists(events,e=>e.Kind=="fps-recovery") &&
            Array.Exists(events,e=>e.Kind=="sample" && e.Message.Contains("maxFrameMs=92") &&
                e.Message.Contains("minFps=") && e.Message.Contains("maxFps=")),"frame dip, summary and recovery");
        ResetFrameWindow();
        focused=oldFocus;
        lastDip=0;
        GD.Print("Graphics device checks passed · active, missing, ambiguous, error, software, Mac and FPS preferences");
    }

    void DeviceOptions(float x,float y,float right)
    {
        bool result=settingsPage==ResultDevicePage;
        var gpu=result?resultDevice:device;
        Label(result?"BENCHMARK GPU":"ACTIVE GRAPHICS DEVICE",x,y+89,12,High,bold);
        if(result) Label(deviceCaption,right,y+89,14,Text,medium,1,415);
        Label(gpu.Name,x,y+121,21,Text,bold,0,580);
        void Field(string title,string value,int row)
        {
            float top=y+161+34*row;
            Label(title,x,top,14,Dim);
            Label(value,x+132,top,14,Text,medium,0,448);
        }
        Field("Vendor",gpu.Vendor,0);
        Field("Renderer",gpu.Method+(!result && gpu.Method=="forward_plus" && quality>=2?"   ·   Indirect light":""),1);
        Field("Graphics API",gpu.Api,2);
        Field("Operating system",gpu.SystemVersion,3);
        Field("Driver",gpu.Driver,4);
        Box(new(x,y+318,580,80),Ink,7);
        Label(gpu.Status,x+14,y+339,15,Text,bold,0,550);
        Label(gpu.Help,x+14,y+363,13,Dim,medium,0,550);
        Label("Driver status does not measure speed or check for the latest version.",x+14,y+383,13,Dim);
        Toggle(x,y+427,580,"Show FPS during menus, loading and driving",showFps,ToggleFps);
        Label("Frame times are recorded locally even when the counter is off.",x,y+456,13,Dim);
        Button(new(x,y+484,190,46),result?"Back to results":"Back to graphics",
            ()=>GraphicsPage(result?deviceOrigin:0),padDefault:result);
        Button(new(right-124,y+484,124,46),"Done",GraphicsOptions);
    }
}

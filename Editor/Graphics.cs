using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] QualityNames=["Performance","Balanced","Native","125%","150%"];
    static readonly string[] EdgeNames=["Auto","Off","2×","4×","8×"];
    static readonly int[] RenderLimits=[0,540,720,900,1080];
    static readonly string[] LimitNames=["Preset","540p","720p","900p","1080p"];
    static readonly string[] WindHeadings=["N","NE","E","ESE","SE","S","SW","W","NW"];
    static readonly string[] WindLevels=["Calm","Breeze","Strong"];
    const int DefaultHeading=3;
    int windHeading=DefaultHeading,windLevel=1;
    Vector2 WindVelocity
    {
        get
        {
            var breeze=CircuitWorld.DefaultCloudWind;
            if(windHeading==DefaultHeading) return breeze*windLevel;
            int eighth=windHeading>DefaultHeading?windHeading-1:windHeading;
            return Vector2.Up.Rotated(eighth*Mathf.Tau/8)*(breeze.Length()*windLevel);
        }
    }
    string WindLabel=>windLevel==0?"Calm":$"{WindLevels[windLevel]} {WindHeadings[windHeading]}";
    int quality=1, edgeMode;
    int renderLimit;
    bool economyScenery;
    int settingsPage;
    bool useFocus=true, useFlares=true, useShadows=true, useLensDrops=true;
    double resultFps;
    float resultP95;
    int resultSlow;
    readonly record struct PassResult(string Mode,string Track,CarClass Car,Vector2I Size,
        string Quality,string Edges,bool Shadow,bool Focus,bool Flare,bool Drops,
        double Fps,float P95,int Slow,float GpuMs,float Seconds,int Filter,int Tape,int Limit,bool Economy,string Wind,int Crowd,
        GraphicsDevice Device,bool DisplayPaced);
    PassResult latestPass,previousPass;
    string resultLabel="";
    // Frame-rate goals are review criteria, never caps on rendering or physics.
    static int TargetFps(bool mac)=>mac?30:60;
    static int FrameGoal=>TargetFps(OperatingSystem.IsMacOS());
    static double MeasuredFps(int frames,ulong us)=>frames*1_000_000d/us;
    // Multiplying by .001f rounds an exact 16,667 or 33,334 µs sample above the budget.
    static float FrameMilliseconds(ulong us)=>us/1000f;
    static float FrameBudgetMs(int target)=>MathF.Ceiling(1_000_000f/target)/1000f;
    static bool MeetsFrameBudget(float p95,int target)=>p95>0 && p95<=FrameBudgetMs(target);
    static string BenchmarkVerdict(double mean,float p95,int target,string adjustment)
    {
        string prefix=$"Goal {target}+ FPS";
        if(mean<target) return $"{prefix}   ·   Average below target. {adjustment}";
        if(p95<=0) return $"{prefix}   ·   Average met. Frame pacing unavailable.";
        return MeetsFrameBudget(p95,target)
            ? $"{prefix}   ·   Average met. P95 within the {FrameBudgetMs(target):F3} ms frame budget."
            : $"{prefix}   ·   Average met. P95 exceeds {FrameBudgetMs(target):F3} ms. {adjustment}";
    }

    static float BenchmarkSyncHz()=>DisplayServer.GetName()!="headless" &&
        DisplayServer.WindowGetVsyncMode()==DisplayServer.VSyncMode.Enabled
        ?DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()):0;

    string BenchmarkAdvice() => latestPass.DisplayPaced?"FPS matches your display (VSync).":
        latestPass.Limit==0 || latestPass.Limit>720?"Try Low power & scale.":
        latestPass.Shadow?"Try disabling track shadows.":
        !latestPass.Economy?"Try lighter scenery.":
        latestPass.Limit>540?"Try the 540p limit.":"Try a smaller window.";

    void GraphicsOptions()
    {
        if(dialog==Dialog.Graphics) { Open(Dialog.None); return; }
        if(dialog!=Dialog.None || home && opening<Sting || mixOpen || deskOpen || inRecovery && !racePaused) return;
        if(view==View.Race && !racePaused) PauseRace(true);
        FinishDrag();
        settingsPage=0;
        Open(Dialog.Graphics);
    }

    void ChangeGraphics()
    {
        RefreshDisplay();
        SavePreferences();
    }

    void SetQuality(int value)
    {
        quality=value;
        useFocus=useFlares=useShadows=quality!=0;
        ChangeGraphics();
    }

    void SetEdgeMode(int value)
    {
        edgeMode=value;
        ChangeGraphics();
    }

    void SetPowerProfile(bool low)
    {
        renderLimit=low?720:0;
        economyScenery=low;
        edgeMode=low?1:0;
        if(low) lensRain?.Hide();
        SetQuality(low?0:1);
    }

    void GraphicsPage(int page)
    {
        settingsPage=page;
        if(page==DevicePage) ReadGraphicsDevice(force:true);
        targets.Clear();
        QueueRedraw();
    }

    void SetWind(int heading,int level)
    {
        windHeading=heading;
        windLevel=level;
        ChangeGraphics();
    }

    static readonly string[] EventNames=["Test week","Promotion","Weekend","Race"];
    int crowdLevel=2;
    void ChooseAttendance(int level)
    {
        crowdLevel=level;
        world.SetCrowdLevel(level);
        SavePreferences();
        QueueRedraw();
    }

    void WindOptions(float x,float y,float right)
    {
        Label("WIND",x,y+88,12,High,bold);
        Label(WindLabel,right,y+88,15,Text,bold,1);
        Label("Strength",x,y+127,15,Text,bold);
        Choice(new(x+156,y+107,424,40),WindLevels,windLevel,i=>SetWind(windHeading,i));
        Label("Blowing toward",x,y+178,15,Text,bold);
        Choice(new(x,y+196,580,40),WindHeadings,windHeading,i=>SetWind(i,windLevel));

        var centre=new Vector2(x+94,y+330);
        DrawArc(centre,62,0,Mathf.Tau,72,Divider,2,true);
        for(int i=0;i<8;i++)
        {
            var axis=Vector2.Up.Rotated(i*Mathf.Tau/8);
            DrawLine(centre+axis*56,centre+axis*62,Dim,2,true);
            if(i%2==0) Label(WindHeadings[i>=3?i+1:i],centre.X+axis.X*78,centre.Y+axis.Y*78,13,Dim,bold,.5f);
        }
        if(windLevel>0)
        {
            Vector2 dir=WindVelocity.Normalized(),tip=centre+dir*(windLevel==1?34:49);
            DrawLine(centre,tip,High,4,true);
            DrawLine(tip,tip-dir.Rotated(.6f)*12,High,4,true);
            DrawLine(tip,tip-dir.Rotated(-.6f)*12,High,4,true);
        }
        Dot(centre,5,Text);
        Label(windLevel==0?"Clouds hold their position.":$"Wind toward {WindHeadings[windHeading]}",x+207,y+282,19,Text,bold);
        Label("Clouds, flags and windsocks follow the same",x+207,y+316,15,Dim);
        Label("wind on every circuit. Calm stops the drift.",x+207,y+338,15,Dim);
        Label("Handling and grip stay the same.",x+207,y+376,15,Dim);
        Label("CROWD",x,y+440,12,High,bold);
        Choice(new(x+80,y+421,500,38),EventNames,crowdLevel,ChooseAttendance);
        Button(new(x,y+484,190,46),"Back to graphics",()=>GraphicsPage(0));
        Button(new(x+203,y+484,175,46),"Reset wind",()=>SetWind(DefaultHeading,1));
        Button(new(right-124,y+484,124,46),"Done",GraphicsOptions);
    }

    void PowerOptions(float x,float y,float right)
    {
        var size=GetWindow().Size;
        float scale=SceneScale(size);
        int width=(int)(size.X*scale),height=(int)(size.Y*scale);
        Label("LOW POWER",x,y+88,12,High,bold);
        Label($"3D {width} × {height}   ·   {scale:P0}   ·   {EdgeLabel}",right,y+88,14,Text,bold,1);
        Label("Reduce the load on Retina displays and laptops. Menus stay sharp.",x,y+118,15,Text);
        Button(new(x,y+143,278,44),"Use low power",()=>SetPowerProfile(true),primary:true);
        Button(new(x+292,y+143,288,44),"Restore Balanced",()=>SetPowerProfile(false));
        Label("Low power uses Performance, up to 720p, lighter scenery and no MSAA.",x,y+210,14,Dim);
        Label("You can still adjust shadows, focus and flares in Graphics.",x,y+232,14,Dim);
        Line(x,y+254,right,y+254,Divider);
        Label("3D resolution limit",x,y+282,15,Text,bold);
        Label($"{size.X} × {size.Y} display",right,y+282,14,Dim,medium,1);
        Choice(new(x,y+303,580,40),LimitNames,Array.IndexOf(RenderLimits,renderLimit),i=>
        {
            renderLimit=RenderLimits[i];
            ChangeGraphics();
        });
        Label(renderLimit!=0 && height>renderLimit?"Minimum 3D scale reached at this display size.":
            "The limit only lowers the preset resolution. Select Preset to remove it.",x,y+365,14,Dim);
        Toggle(x,y+401,580,"Lighter scenery",economyScenery,()=>
        {
            economyScenery=!economyScenery;
            ChangeGraphics();
        });
        Label("Shorter forest views and fewer light effects. Crowd and terminal detail",x,y+436,14,Dim);
        Label("change the next time you load the circuit.",x,y+457,14,Dim);
        Button(new(x,y+484,190,46),"Back to graphics",()=>GraphicsPage(0));
        Button(new(right-124,y+484,124,46),"Done",GraphicsOptions);
    }

    string EdgeLabel => GetWindow().Msaa3D switch {
        Viewport.Msaa.Msaa8X=>"8× MSAA",
        Viewport.Msaa.Msaa4X=>"4× MSAA",
        Viewport.Msaa.Msaa2X=>"2× MSAA",
        _=>"MSAA off"
    };

    void RunBenchmark()
    {
        if(!home || benchmarking) return;
        Open(Dialog.None);
        targets.Clear();
        StartBenchmark();
    }

    void FinishBenchmark(double fps,float p95Ms,int slowFrames)
    {
        if(fps>0) RecordBenchmark(new(fps,p95Ms,slowFrames,0,BenchmarkSyncHz()),"Showroom",SampleUs*.000001f);
        else playtest?.Write("benchmark","Cancelled");
        Open(Dialog.Graphics);
    }

    void RecordBenchmark(PassStats stats,string mode,float seconds,GraphicsDevice? measured=null)
    {
        measured??=device;
        playtest?.Write("benchmark-device",measured.Summary);
        resultFps=stats.Fps;
        resultP95=stats.P95;
        resultSlow=stats.Slow;
        var size=GetWindow().Size;
        previousPass=latestPass;
        latestPass=new(mode,LapRecords.Key(track,layout,carClass),carClass,size,QualityNames[quality],EdgeLabel,
            useShadows,useFocus,useFlares,useLensDrops && quality>0,stats.Fps,stats.P95,stats.Slow,
            stats.GpuMs,seconds,broadcast,tapeStrength,renderLimit,economyScenery,WindLabel,crowdLevel,measured,
            DisplayPaced(stats,FrameGoal));
        resultLabel=$"{seconds:0.#} s / {QualityNames[quality]} / {EdgeLabel} / {size.X} × {size.Y}";
        string gpu=stats.GpuMs>0?Number(stats.GpuMs,"0.00"):"unavailable";
        float scale=GetWindow().Scaling3DScale;
        string render=$"{(int)(size.X*scale)}x{(int)(size.Y*scale)}";
        playtest?.Write("benchmark",FormattableString.Invariant(
            $"fps={stats.Fps:F1} p95Ms={stats.P95:F3} over50={stats.Slow} gpuMs={gpu} · {mode} · {track.Name} · {resultLabel} car={carClass} filter={broadcast} tape={tapeStrength} shadows={useShadows} focus={useFocus} flares={useFlares} drops={latestPass.Drops} renderLimit={renderLimit} economy={economyScenery} crowd={crowdLevel} windLevel={windLevel} heading={WindHeadings[windHeading]} scale={scale:F3} targetFps={FrameGoal} meanMet={stats.Fps>=FrameGoal} p95Met={MeetsFrameBudget(stats.P95,FrameGoal)} output={size.X}x{size.Y} render={render} renderer={measured.Method} api={measured.Api.Split(' ')[0]}"));
    }

    string PassComparison()
    {
        var a=previousPass;
        var b=latestPass;
        if(a.Fps==0) return "Change one setting and run again to compare.";
        if(a.Device!=b.Device) return "Graphics device or driver changed. Repeat this test to compare.";
        if(a.Seconds!=b.Seconds || a.Size!=b.Size || a.Car!=b.Car || a.Track!=b.Track || a.Mode.Split(' ')[0]!=b.Mode.Split(' ')[0])
            return "Different test, scene or resolution. Repeat this test to compare.";
        string changes="";
        void Add(string name) => changes+=(changes.Length==0?"":" + ")+name;
        if(a.Mode!=b.Mode) Add("Weather");
        if(a.Quality!=b.Quality) Add("Quality");
        if(a.Limit!=b.Limit) Add("3D limit");
        if(a.Economy!=b.Economy) Add("Scenery");
        if(a.Wind!=b.Wind) Add("Wind");
        if(a.Crowd!=b.Crowd) Add("Crowd");
        if(a.Edges!=b.Edges) Add("MSAA");
        if(a.Filter!=b.Filter || a.Tape!=b.Tape) Add("Filter");
        if(a.Shadow!=b.Shadow) Add("Shadows");
        if(a.Focus!=b.Focus) Add("Focus");
        if(a.Flare!=b.Flare) Add("Flares");
        if(a.Drops!=b.Drops) Add("Drops");
        string gpu=a.GpuMs>0 && b.GpuMs>0?$"   ·   GPU {b.GpuMs-a.GpuMs:+0.00;-0.00;0.00} ms":"";
        return $"{b.Fps-a.Fps:+0.0;-0.0;0.0} FPS{gpu}   ·   {(changes.Length==0?"Repeat":changes)}";
    }

    void GraphicsPanel()
    {
        var panel=new Rect2((Size-new Vector2(640,556))/2,new(640,556));
        Register(panel);
        FloatBox(panel,15); Box(panel,Panel,15);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        Label("Settings",x,y+40,26,Text,bold);
        Choice(new(x+115,y+20,232,40),["Graphics","Race & captions"],settingsPage,GraphicsPage);
        Button(new(x+353,y+20,82,40),"Mix desk",ToggleMix,hint:"Mix desk  ·  F6");
        Button(new(x+441,y+20,100,40),"Controller",ControllerOptions);
        IconButton(new(r-30,y+22,36,36),"close",GraphicsOptions,"Back  ·  Esc");
        if(settingsPage==1) { RaceOptions(x,y,r); return; }
        if(settingsPage==2) { PowerOptions(x,y,r); return; }
        if(settingsPage==3) { WindOptions(x,y,r); return; }
        if(settingsPage==TuneResultsPage && lastTune!=null) { TuneResults(x,y,r,lastTune); return; }
        if(settingsPage is DevicePage or ResultDevicePage) { DeviceOptions(x,y,r); return; }
        graphicsDeviceButton=new(x,y+66,108,28);
        Button(graphicsDeviceButton,"GPU & FPS",()=>GraphicsPage(DevicePage),hint:"Hardware, graphics driver and FPS counter");
        Label(device.Name,x+120,y+80,13,Text,bold,0,226);
        var window=GetWindow();
        var size=window.Size;
        int scale=Mathf.RoundToInt(window.Scaling3DScale*100);
        var render=new Vector2I((int)(size.X*window.Scaling3DScale),(int)(size.Y*window.Scaling3DScale));
        string output=$"{size.X}×{size.Y} / 3D {render.X}×{render.Y} · {scale}%";
        Label(output,r,y+80,Measure(output,13,medium)>224?12:13,Dim,medium,1,224);
        Choice(new(x,y+99,580,36),QualityNames,quality,SetQuality);
        Label("Anti-aliasing",x,y+161,15,Text,bold);
        Choice(new(x+170,y+143,410,36),EdgeNames,edgeMode,SetEdgeMode);
        string hint=renderLimit!=0 ? $"{renderLimit}p limit selected" :
            window.Msaa3D!=RequestedSamples ? "Reduced at this resolution to save memory." :
            quality>=3 && scale<(quality==3?125:150) ? "3D resolution capped for this display size." :
            edgeMode==4 ? "Your graphics card may limit the sample count." : quality switch {
                0=>"Lower 3D resolution for smoother play.",
                1=>"2.3 MP max · Sharp text",
                2=>"Matches the display resolution.",
                _=>"Supersampling sharpens fine detail."
            };
        Label($"{EdgeLabel}   ·   {hint}",x,y+195,13,Dim,medium,0,274);
        Button(new(r-296,y+181,131,27),"Wind & crowd",()=>GraphicsPage(3),hint:$"{WindLabel}  ·  Direction and strength");
        Button(new(r-157,y+181,157,27),"Low power & scale",()=>GraphicsPage(2),primary:renderLimit!=0 || economyScenery);
        Toggle(x,y+226,270,"Full screen   ·   F11",IsFullScreen,ToggleFullScreen);
        Toggle(x+310,y+226,270,"Track shadows",useShadows,()=>{useShadows=!useShadows;ChangeGraphics();});
        Toggle(x,y+263,270,"Cinematic focus",useFocus,()=>{useFocus=!useFocus;ChangeGraphics();});
        Toggle(x+310,y+263,270,"Lens flares",useFlares,()=>{useFlares=!useFlares;ChangeGraphics();});
        Label("80s TV",x,y+302,14,Text,bold);
        Choice(new(x+66,y+284,204,34),["Subtle","Classic","Worn"],tapeStrength,i=>{SetTapeStrength(i);SavePreferences();});
        Toggle(x+310,y+301,270,quality==0?"Rain on lens   ·   Balanced+":"Rain on lens",useLensDrops,()=>{
            useLensDrops=!useLensDrops;
            if(!useLensDrops) lensRain?.Hide();
            SavePreferences();
        });
        Label("DRIVING BENCHMARK",x,y+342,12,High,bold);
        if(home)
            Button(new(r-128,y+327,128,30),lastTune==null?"Auto tune":"Tune results",
                ()=>{ if(lastTune==null) StartAutoTune(); else GraphicsPage(TuneResultsPage); },
                primary:true,hint:lastTune==null?"Test settings in heavy rain":"Review or repeat auto tune");
        if(resultFps>0)
        {
            Label(resultLabel,home?r-141:r,y+342,13,Dim,medium,1,home?292:406);
            void Stat(float top,PassResult pass,bool latest)
            {
                Color ink=latest?Text:Dim;
                Label(pass.Mode,x+10,top,14,ink,bold);
                Label($"{Math.Floor(pass.Fps*10)/10:F1} FPS",x+230,top,14,pass.Fps>=FrameGoal?ink:Warning,bold,1);
                var button=new Rect2(x+239,top-14,115,28);
                Button(button,pass.GpuMs>0?$"GPU {pass.GpuMs:F2} ms":"GPU details",
                    ()=>ShowResultDevice(pass.Device,$"{pass.Mode}  ·  {pass.Fps:F2} FPS",button),
                    hint:"Benchmark hardware  ·  "+pass.Mode);
                Label($"P95 {pass.P95:F3} ms",x+470,top,13,MeetsFrameBudget(pass.P95,FrameGoal)?ink:Warning,medium,1);
                Label($"{pass.Slow} slow",r-10,top,13,ink,medium,1);
            }
            if(previousPass.Fps>0) Stat(y+373,previousPass,false);
            else Label("Previous result will appear here",x+10,y+373,13,Dim);
            Box(new(x,y+391,580,35),Ink,6);
            Stat(y+408,latestPass,true);
            Label(PassComparison(),x,y+445,14,Text,bold,0,580);
            Label(BenchmarkVerdict(latestPass.Fps,latestPass.P95,FrameGoal,BenchmarkAdvice()),x,y+466,13,
                latestPass.Fps>=FrameGoal && MeetsFrameBudget(latestPass.P95,FrameGoal)?High:Warning,medium,0,580);
        }
        else
        {
            Label($"Aim for {FrameGoal}+ FPS   ·   {FrameBudgetMs(FrameGoal):F3} ms per frame",x,y+377,20,Text,bold);
            Label("Drive or TV runs for 30 s. Dry + rain compares two 15 s chase runs.",x,y+410,14,Text);
            Label("Auto tune tests up to three settings in heavy rain in under a minute.",x,y+435,14,Dim);
            Label("Esc or B cancels. Your settings stay unchanged until you apply a result.",x,y+459,13,Dim);
        }
        if(home)
        {
            Button(new(x,y+484,106,46),"Drive",()=>StartTrackPass(true,false),"play",true,
                "Follow the car for 30 seconds in "+Conditions[tvConditions]);
            Button(new(x+114,y+484,128,46),Conditions[tvConditions]+"  ↻",
                ()=>tvConditions=(tvConditions+1)%Conditions.Length,hint:"Cycle weather for Drive and TV");
            Button(new(x+250,y+484,110,46),"Dry + rain",()=>StartTrackPass(true,true),
                hint:"Compare dry and heavy rain on the same circuit");
            Button(new(x+368,y+484,56,46),"TV",StartTVPass,hint:"Run the TV cameras for 30 seconds");
            Button(new(x+432,y+484,90,46),"Showroom",RunBenchmark,hint:"Orbit a stationary car");
            Button(new(x+530,y+484,50,46),"Done",GraphicsOptions);
        }
        else
        {
            Label("Benchmark on start screen.",x,y+507,14,Dim);
            Button(new(x+236,y+484,190,46),"Controller setup",ControllerOptions);
            Button(new(r-124,y+484,124,46),"Done",GraphicsOptions);
        }
    }

    void RaceOptions(float x,float y,float right)
    {
        Label("TEAM RADIO",x,y+88,12,High,bold);
        Label("Captions",x,y+123,15,Text);
        Choice(new(x+170,y+103,410,40),["Off","With HUD","Always"],captionMode,
            i=>{captionMode=i;SavePreferences();});
        Label("Text size",x,y+169,15,Text);
        Choice(new(x+170,y+149,410,40),["Normal","Large","Extra large"],captionSize,
            i=>{captionSize=i;SavePreferences();});
        Toggle(x,y+212,580,"High contrast",captionContrast,()=>{captionContrast=!captionContrast;SavePreferences();});
        if(captionMode>0)
        {
            Glass(x,y+241,580,80,captionContrast?1:.92f,captionContrast?1:.7f);
            Label("PIT WALL     /     SECTOR 3",x+17,y+262,CaptionPixels/2+5,White,bold);
            Label("Fastest lap so far  ·  1:18.568",x+17,y+293,CaptionPixels,White,bold);
        }
        Label(captionMode switch {
            0=>"Radio messages stay in your session log.",
            1=>"Press H to hide the dashboard and captions together.",
            _=>"Press H for a clean picture with radio captions and flag instructions."
        },x,y+343,14,Dim);
        Line(x,y+366,right,y+366,Divider);
        Toggle(x,y+400,580,"Mechanical trouble",mechanicalTrouble,()=>{
            mechanicalTrouble=!mechanicalTrouble;
            SavePreferences();
        },true);
        Label("Hard kerb use and impacts can damage the suspension or tyres.",x,y+432,14,Text);
        Label("Applies from your next Hotlap. Collision damage is always active.",x,y+454,14,Dim);
        Button(new(x,y+484,190,46),"Controller setup",ControllerOptions);
        Button(new(right-124,y+484,124,46),"Done",GraphicsOptions);
    }
}

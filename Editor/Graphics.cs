using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] QualityNames=["Performance","Balanced","Native","125%","150%"];
    static readonly string[] EdgeNames=["Auto","Off","2×","4×","8×"];
    int quality=1, edgeMode;
    int settingsPage;
    bool useFocus=true, useFlares=true, useShadows=true, useLensDrops=true;
    float resultFps, resultP95;
    int resultSlow;
    string resultLabel="";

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

    void FinishBenchmark(float fps,float p95Ms,int slowFrames)
    {
        if(fps>0)
        {
            resultFps=fps;
            resultP95=p95Ms;
            resultSlow=slowFrames;
            var size=GetWindow().Size;
            resultLabel=$"{QualityNames[quality]}   /   {EdgeLabel}   /   {size.X} × {size.Y}   /   {track.Name}";
            playtest?.Write("benchmark",FormattableString.Invariant(
                $"fps={fps:F1} p95Ms={p95Ms:F1} over50={slowFrames} · {resultLabel}"));
        }
        else playtest?.Write("benchmark","Cancelled");
        Open(Dialog.Graphics);
    }

    void GraphicsPanel()
    {
        var panel=new Rect2((Size-new Vector2(640,556))/2,new(640,556));
        Register(panel);
        FloatBox(panel,15); Box(panel,Panel,15);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        Label("Settings",x,y+40,26,Text,bold);
        Choice(new(x+132,y+20,398,40),["Graphics","Race & captions","Controller"],settingsPage,i=>{
            if(i==2) { ControllerOptions(); return; }
            settingsPage=i;
            targets.Clear();
            QueueRedraw();
        });
        IconButton(new(r-30,y+22,36,36),"close",GraphicsOptions,"Back  ·  Esc");
        if(settingsPage==1) { RaceOptions(x,y,r); return; }
        Label("3D QUALITY",x,y+84,12,High,bold);
        if(RenderingServer.GetCurrentRenderingMethod()=="forward_plus")
            Label(quality>=2?"Forward+   ·   Indirect light":"Forward+",x+98,y+84,13,Dim,medium);
        var window=GetWindow();
        var size=window.Size;
        int scale=Mathf.RoundToInt(window.Scaling3DScale*100);
        var render=new Vector2I((int)(size.X*window.Scaling3DScale),(int)(size.Y*window.Scaling3DScale));
        Label($"{size.X} × {size.Y}   /   3D {render.X} × {render.Y}   ·   {scale}%",r,y+84,13,Dim,medium,1);
        Choice(new(x,y+99,580,36),QualityNames,quality,SetQuality);
        Label("Anti-aliasing",x,y+161,15,Text,bold);
        Choice(new(x+170,y+143,410,36),EdgeNames,edgeMode,SetEdgeMode);
        string hint=window.Msaa3D!=RequestedSamples ? "Reduced to keep memory use down at this resolution." :
            quality>=3 && scale<(quality==3?125:150) ? "3D resolution capped for this display size." :
            edgeMode==4 ? "Your graphics card may limit the sample count." : quality switch {
                0=>"Lower resolution for smoother play on older hardware.",
                1=>"Limits 3D to about 2.3 million pixels. Text stays sharp.",
                2=>"Matches the display resolution. MSAA smooths edges.",
                _=>"Supersampling sharpens fine detail. Best for fast GPUs."
            };
        Label($"{EdgeLabel}   ·   {hint}",x,y+196,13,Dim);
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
        Label("3D BENCHMARK",x,y+342,12,High,bold);
        if(resultFps>0)
        {
            Label(resultLabel,r,y+342,13,Dim,medium,1,404);
            void Stat(float left,string title,string value)
            {
                Label(value,left,y+377,34,Text,display);
                Label(title,left,y+409,12,Dim,medium);
            }
            Stat(x,"Average FPS",Number(resultFps,"0.0"));
            Stat(x+177,"95th percentile frame time",Number(resultP95,"0.0")+" ms");
            Stat(x+412,"Frames ≥ 50 ms",resultSlow.ToString());
            string advice=resultFps<55 || resultP95>24 ?
                "Try Performance with Auto anti-aliasing, then run again." :
                "Frame pacing looks good for a 60 FPS target on this circuit.";
            Label(advice,x,y+451,14,Text);
        }
        else
        {
            Label("How smoothly will this circuit run?",x,y+379,21,Text,bold);
            Label("Test the showroom or choose the weather for a 30-second TV run.",x,y+418,15,Dim);
            Label("Both use this circuit. Your lap records and AI progress stay untouched.",x,y+443,15,Dim);
        }
        if(home)
        {
            Button(new(x,y+484,142,46),"Showroom",RunBenchmark,"play",true);
            Button(new(x+152,y+484,153,46),"TV  ·  "+Conditions[tvConditions]+"  ↻",
                ()=>tvConditions=(tvConditions+1)%Conditions.Length,hint:"Cycle the weather for the TV test");
            Button(new(x+315,y+484,131,46),"TV test",StartTVPass,"play",hint:"Run for 30 seconds in "+Conditions[tvConditions]);
        }
        else Label("Benchmark on start screen.",x,y+507,14,Dim);
        if(!home) Button(new(x+236,y+484,190,46),"Controller setup",ControllerOptions);
        Button(new(r-124,y+484,124,46),"Done",GraphicsOptions);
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

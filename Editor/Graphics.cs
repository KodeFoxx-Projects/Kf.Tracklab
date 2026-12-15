using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] QualityNames=["Performance","Balanced","Native"];
    int quality=1;
    bool useFocus=true, useFlares=true, useShadows=true;
    float resultFps, resultP95;
    int resultSlow;
    string resultLabel="";

    void GraphicsOptions()
    {
        if(dialog==Dialog.Graphics) { Open(Dialog.None); return; }
        if(dialog!=Dialog.None || home && opening<Sting || mixOpen || deskOpen || inRecovery && !racePaused) return;
        if(view==View.Race && !racePaused) PauseRace(true);
        FinishDrag();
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
            resultLabel=$"{QualityNames[quality]}   /   {size.X} × {size.Y}   /   {track.Name}";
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
        Label("Graphics",x,y+40,26,Text,bold);
        IconButton(new(r-30,y+22,36,36),"close",GraphicsOptions,"Back  ·  Esc");
        Label("3D QUALITY",x,y+88,12,High,bold);
        var window=GetWindow();
        var size=window.Size;
        int scale=Mathf.RoundToInt(window.Scaling3DScale*100);
        Label($"{size.X} × {size.Y}    /    3D at {scale}%",r,y+88,13,Dim,medium,1);
        Choice(new(x,y+105,580,44),QualityNames,quality,SetQuality);
        Label(quality switch {
            0=>"Lighter 3D rendering, with edge smoothing off. Text stays sharp.",
            1=>"Keeps 3D near 2.3 million pixels on large displays. Text stays sharp.",
            _=>"Renders at full display resolution. Best for faster graphics cards."
        },x,y+173,14,Dim);
        Toggle(x,y+216,270,"Full screen   ·   F11",IsFullScreen,ToggleFullScreen);
        Toggle(x+310,y+216,270,"Track shadows",useShadows,()=>{useShadows=!useShadows;ChangeGraphics();});
        Toggle(x,y+263,270,"Cinematic focus",useFocus,()=>{useFocus=!useFocus;ChangeGraphics();});
        Toggle(x+310,y+263,270,"Lens flares",useFlares,()=>{useFlares=!useFlares;ChangeGraphics();});
        Line(x,y+301,r,y+301,Divider);
        Label("3D BENCHMARK",x,y+333,12,High,bold);
        if(resultFps>0)
        {
            Label(resultLabel,r,y+333,13,Dim,medium,1,404);
            void Stat(float left,string title,string value)
            {
                Label(value,left,y+377,34,Text,display);
                Label(title,left,y+409,12,Dim,medium);
            }
            Stat(x,"Average FPS",Number(resultFps,"0.0"));
            Stat(x+177,"95th percentile frame time",Number(resultP95,"0.0")+" ms");
            Stat(x+412,"Frames ≥ 50 ms",resultSlow.ToString());
            string advice=resultFps<55 || resultP95>24 ?
                "Try Performance or turn off cinematic focus, then run again." :
                "Frame pacing looks good for a 60 FPS target on this circuit.";
            Label(advice,x,y+451,14,Text);
        }
        else
        {
            Label("How smoothly will this circuit run?",x,y+379,21,Text,bold);
            Label("Test a camera sequence on your current track. Compare frame times",x,y+418,15,Dim);
            Label("across settings. Your race times and AI progress stay untouched.",x,y+443,15,Dim);
        }
        if(home) Button(new(x,y+484,223,46),resultFps>0?"Run again":"Run benchmark",RunBenchmark,"play",true);
        else Label("Run the benchmark from the start screen.",x,y+507,14,Dim);
        Button(new(r-124,y+484,124,46),"Done",GraphicsOptions);
    }
}

using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // One entry per rendering pass in FilmTime, in the order actually drawn.
    static readonly string[] LoadingPasses=[
        "Preparing cars and liveries","Setting up menu lighting","Preparing the film camera",
        "Loading Heathrow trackside","Loading Antwerp trackside","Preparing the editor scene",
        "Preparing paint and reflections","Preparing shadows","Loading the Heathrow flyover",
        "Loading the Antwerp flyover","Preparing titles and decals","Setting the opening shot"
    ];

    static readonly (string Name,string Note)[] LoadingReels=[
        ("Ardenne Park","Fifteen turns link the ridgeline to the pit straight."),
        ("Circuit Zolder","In the wet, unwind the steering before getting back on the power."),
        ("Antwerp","All three layouts share the run along the Scheldt quays."),
        ("Heathrow","The Runway layout gives you a clear run down the northern straight."),
        ("Spa-Francorchamps","The front tyres on a Clio Cup handle both steering and acceleration."),
        ("Silver Basin","Five sweeping turns wind past the observatory."),
        ("Highbank Oval","Banking lets the truck carry more speed through the turns."),
        ("Porto Mare","The M2 sends power to the rear wheels. Feed in the throttle as you exit."),
        ("Spa-Francorchamps","Eau Rouge sits at the bottom of the climb to Raidillon."),
        ("Meadow Club","Use a wider line in the rain to stay off the slippery inside kerb."),
        ("Ardenne Park","The road is 17 metres wide, with room for several lines through a turn.")
    ];
    const string LoadingPath="res://Assets/Loading/shot";
    int bootStep;
    Action[]? startupWork;
    bool bootSubmitted;
    readonly int[] loadingOrder=new int[LoadingReels.Length];
    int loadingIndex=-1,loadingRemaining;
    Texture2D? loadingPoster;
    VideoStreamPlayer? loadingMovie;
    ulong loadingFade;
    bool fadeLiveView;
    string? loadingDestination;

    void BeginBoot(Action circuit,Action openingFilm)
    {
        BeginLoadingVisual();
        startupWork=[circuit,openingFilm];
        bootStep=1;
        QueueRedraw();
    }

    // Present the operation before running it. The audio thread keeps playing
    // and the last decoded frame holds during a synchronous world build.
    void DrawBootStep()
    {
        if(bootStep<0) { DrawLoadingSample(); return; }
        DrawLoadOverlay(bootStep==1?"Building the circuit":"Preparing the film cars and venues",
            bootStep,LoadingPasses.Length+2);
        if(bootSubmitted) return;
        bootSubmitted=true;
        GetTree().Connect(SceneTree.SignalName.ProcessFrame,Callable.From(NextBootStep),(uint)ConnectFlags.OneShot);
    }
    void NextBootStep()
    {
        if(closing || !IsInsideTree() || startupWork==null) return;
        startupWork[bootStep-1]();
        if(++bootStep>startupWork.Length)
        {
            bootStep=0;
            startupWork=null;
        }
        bootSubmitted=false;
        QueueRedraw();
    }

    int NextLoadingShot()
    {
        if(loadingRemaining==0)
        {
            for(int i=0;i<loadingOrder.Length;i++) loadingOrder[i]=i;
            Random.Shared.Shuffle(loadingOrder);
            if(loadingOrder[^1]==loadingIndex)
                (loadingOrder[0],loadingOrder[^1])=(loadingOrder[^1],loadingOrder[0]);
            loadingRemaining=loadingOrder.Length;
        }
        return loadingOrder[--loadingRemaining];
    }

    void BeginLoadingVisual(int? forcedShot=null,bool still=false)
    {
        StopLoadingVisual();
        loadingIndex=forcedShot??NextLoadingShot();
        string path=LoadingPath+loadingIndex;
        loadingPoster=GD.Load<Texture2D>(path+".jpg");
        if(still || DisplayServer.GetName()=="headless" || !ResourceLoader.Exists(path+".ogv")) return;
        if(GD.Load<VideoStream>(path+".ogv") is not {} stream) return;
        // The player only decodes. Draw its texture with the same crop and
        // overlay as the poster, so no UI or music is baked into the movie.
        loadingMovie=new VideoStreamPlayer{Expand=true,Loop=true,VolumeDb=-80,
            MouseFilter=MouseFilterEnum.Ignore,Stream=stream,Position=new Vector2(-4,-4),Size=Vector2.One};
        AddChild(loadingMovie);
        loadingMovie.Play();
    }

    void StopLoadingVisual()
    {
        loadingFade=0;
        loadingPoster=null;
        loadingDestination=null;
        loadingBrief=null;
        fadeLiveView=false;
        if(loadingMovie==null) return;
        loadingMovie.Stop();
        loadingMovie.QueueFree();
        loadingMovie=null;
    }

    void BeginLoadingFade()
    {
        if(loadingPoster==null && !fadeLiveView) return;
        loadingFade=Time.GetTicksMsec();
        QueueRedraw();
    }

    void DrawLoadingFade()
    {
        if(loadingFade==0) return;
        float age=(Time.GetTicksMsec()-loadingFade)*.001f;
        if(age>=.43f || confirmExit || (view==View.Race && !circuitFlyover))
        {
            StopLoadingVisual();
            return;
        }
        DrawLoadingFrame(1-Mathf.SmoothStep(0,.43f,age),fadeLiveView,false);
    }

    Texture2D? CurrentLoadingFrame()
    {
        if(loadingMovie is { StreamPosition:>0.04 } player &&
            player.GetVideoTexture() is { } frame && frame.GetWidth()>1) return frame;
        return loadingPoster;
    }

    void DrawLoadingFrame(float opacity,bool liveScene,bool caption)
    {
        float w=Size.X,h=Size.Y,x=Mathf.Clamp(w*.053f,48,104);
        if(!liveScene && CurrentLoadingFrame() is {} picture)
        {
            var source=picture.GetSize();
            float scale=Math.Max(w/source.X,h/source.Y);
            var extent=source*scale;
            DrawTextureRect(picture,new Rect2((Size-extent)*.5f,extent),false,new Color(Colors.White,opacity));
        }
        Color InkAt(float alpha)=>new(FilmBlack,opacity*alpha);
        DrawPolygon([new(0,0),new(w*.62f,0),new(w*.42f,h),new(0,h)],
            [InkAt(.78f),InkAt(0),InkAt(0),InkAt(.67f)]);
        DrawPolygon([new(0,h*.54f),new(w,h*.54f),new(w,h),new(0,h)],
            [InkAt(0),InkAt(0),InkAt(.96f),InkAt(.99f)]);
        if(!caption) return;
        Icon("mark",new(x+32,89),SignalRed,74);
        Label("TRACKLAB",x+84,87,62,Colors.White,display);
        if(loadingBrief!=null || (!liveScene && loadingIndex>=0))
        {
            var (name,note)=loadingBrief is {} brief?(brief.Title,brief.Fact):LoadingReels[loadingIndex];
            if(loadingBrief!=null) DrawLoadingRoute(loadingBrief,w-x-114,h-180);
            for(int i=0;i<3;i++)
                Line(x+3+i*8,h-208,x+10+i*8,h-224,SignalRed,4);
            Label("CIRCUIT NOTES",x+38,h-217,14,new Color("fff5e3"),bold);
            Label(name.ToUpperInvariant(),x,h-169,54,Colors.White,display,0,w-x*2-274);
            Label(note,x+2,h-121,18,new Color("ebe9ea"),medium,0,w-x*2-265);
        }
        else if(loadingDestination!=null)
            Label(loadingDestination.ToUpperInvariant(),x,h-142,56,Colors.White,display,0,w-x*2);
    }

    void DrawLoadOverlay(string stage,int progress,int total,string? venue=null,bool liveScene=false)
    {
        fadeLiveView=liveScene;
        loadingDestination=venue;
        DrawLoadingFrame(1,liveScene,true);
        float w=Size.X,h=Size.Y,x=Mathf.Clamp(w*.053f,48,104),span=w-2*x;
        float y=h-83;
        Box(new Rect2(x,y,span,3),new Color(Colors.White,.26f));
        if(total>0)
        {
            float step=span/total;
            for(int i=0;i<progress;i++)
                Box(new Rect2(x+i*step,y,step-3,3),i==progress-1?Colors.White:SignalRed);
        }
        else
        {
            float phase=(Time.GetTicksMsec()%1900)/1900f;
            float t=bootStep==-1?0:.5f-.5f*MathF.Cos(phase*Mathf.Tau);
            Box(new Rect2(x+t*span*.85f,y,span*.15f,3),SignalRed);
        }
        string status=loadingBrief?.Stats is {Length:>0} stats?stage+"   /   "+stats:stage;
        Label(status,x,h-50,18,Colors.White,bold,0,span-190);
        string counter=total>0?$"{progress:00}   /   {total:00}":"LOADING";
        Label(counter,w-x,h-50,16,new Color("f5f0ec"),bold,1);
    }
}

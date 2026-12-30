using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    const float Sting=Reveal+1f;
    bool home;
    bool choosingHotlap,returnToHotlap;
    Rect2 hotlapButton,practiceDayButton,aboutButton;
    SessionMode chosenMode=SessionMode.Hotlap;
    string ModeLabel=>chosenMode==SessionMode.Hotlap?"Hotlap":"Practice Day";
    void ChooseHotlap()=>ChooseSession(SessionMode.Hotlap);
    void ChooseSession(SessionMode mode)
    {
        chosenMode=mode;
        choosingHotlap=true;
        Open(Dialog.Library);
    }

    float opening, orbitTime;
    readonly AudioStreamPlayer music=new();
    RaceCar? displayCar;
    V front, anchor;
    void Welcome(bool intro=false)
    {
        if (home) return;
        toastTime=0;
        home=true;
        if(!skipAfterLoad) introSkip=null;
        opening=intro?0:Sting;
        orbitTime=0;
        route.Visible=false;
        float showcase=layout.StartDistance-13;
        foreach(var s in layout.Road) if(s.RightKerb || s.LeftKerb) { showcase=s.Distance+9; break; }
        anchor=layout.Length>16?OnLap(showcase):V.Zero;
        front=layout.Length>16?V.Normalize(OnLap(showcase+1)-anchor):V.UnitX;
        if (!float.IsFinite(front.X)) front=V.UnitX;
        displayCar=new RaceCar();
        AddChild(displayCar);
        displayCar.SetDriver(DriverIdentity);
        displayCar.Setup(carClass,Variant);
        ApplyPaint(displayCar);
        if (intro) StartFilm(); else StageMenu();
        QueueRedraw();
    }
    // Keep only the first input category, including requests queued before
    // the first draw. Never log the input event, key, button or device ID.
    enum IntroSkip { Keyboard, Pointer, Gamepad, Mixer, Probe }
    IntroSkip? introSkip;
    bool skipAfterLoad;
    void Skip(IntroSkip source=IntroSkip.Probe)
    {
        if(introSkip==null)
        {
            introSkip=source;
            string phase=bootStep!=0?"boot":warmupFrames>0?"warmup":studioAge<StudioDuration?"ident":
                opening<Reveal?"film":"handoff";
            playtest?.Write("intro-skip",$"source={source} phase={phase}");
        }
        // A click during the loading draws skips both cues. Finish compiling
        // the scene here so the first shadow change won't stall a live lap.
        if(bootStep!=0 || warmupFrames>2)
        {
            skipAfterLoad=true;
            QueueRedraw();
            return;
        }
        skipAfterLoad=false;
        StopLoadingVisual();
        SkipCue();
        studioChime.Stop(); studioAge=StudioDuration;
        opening=Sting; orbitTime=1; StageMenu();
        music.Stop(); QueueRedraw();
    }
    void EnterStudio()
    {
        if (!home) return;
        home=false; music.Stop();
        displayCar?.QueueFree(); displayCar=null;
        route.Visible=showGuide && guide!=null;
        view=View.Plan;
        UpdateCamera();
        QueueRedraw();
    }
    void StageMenu()
    {
        warmupFrames=0;
        filmCrowd.Stop();
        if (film!=null) FinishFilm();
        displayCar!.Visible=true;
        PlaceCar(displayCar,anchor,front,layout.Length>16?0:-.43f);
        WelcomeCamera();
    }
    void WelcomeCamera()
    {
        float a=.69f+MathF.Sin(orbitTime*.23f)*.38f;
        var normal=SurfaceMap.Right(front);
        var (distance,height,offset)=carClass switch {
            CarClass.MonsterTruck=>(14f,1.88f,3.55f),
            CarClass.StadiumTruck=>(11.3f,1.13f,2.65f),
            CarClass.Truck=>(13f,1.52f,3.04f),
            _=>(10.7f,.7f,2.35f)
        };
        V spot=anchor+(front*MathF.Cos(a)+normal*MathF.Sin(a))*distance;
        Vector3 eye=World(spot,Math.Max(world.HeightAt(spot),displayCar!.Position.Y)+2.1f+.48f*MathF.Cos(orbitTime*.33f));
        Vector3 aim=displayCar.Position+Vector3.Up*height;
        var right=(aim-eye).Normalized().Cross(Vector3.Up).Normalized();
        camera.SetPerspective(39,.2f,4100);
        camera.LookAtFromPosition(eye,aim-right*offset);
    }
    ulong? filmPausedAt;

    // The opening follows wall time. Hold both clocks and all its audio
    // while the player is away so the cut on return cannot skip a cue.
    void PauseOpening(bool pause)
    {
        if(pause==filmPausedAt.HasValue) return;
        ulong now=Time.GetTicksUsec();
        if(pause)
        {
            if(!home || film==null || warmupFrames>0 || captureLeft>0) return;
            filmPausedAt=now;
        }
        else
        {
            ulong away=now-filmPausedAt!.Value;
            if(introProbe) introPauseUs+=away;
            if(studioAge<StudioDuration) studioStart+=away;
            else filmStart+=away;
            filmPausedAt=null;
        }
        studioChime.StreamPaused=music.StreamPaused=filmCrowd.StreamPaused=pause;
        menuTrack.StreamPaused=fullSong.StreamPaused=pause;
        sound.Silence(pause);
    }

    void UpdateWelcome(float delta)
    {
        if(filmPausedAt.HasValue) return;
        if(benchmarking) { TickBenchmark(delta); return; }
        if (opening<Sting)
        {
            float previous=opening;
            opening=FilmTime(delta);
            if(skipAfterLoad && warmupFrames<=2) { Skip(introSkip!.Value); return; }
            if (warmupFrames>0 || studioAge<StudioDuration) { QueueRedraw(); return; }
            if (opening<Reveal) RunFilm(opening-previous);
            else
            {
                orbitTime=opening-Reveal;
                if (film!=null)
                {
                    if (!fixedFilmClock)
                        playtest?.Write("event",FormattableString.Invariant($"Menu reveal at {opening:F3}s · cue {Reveal:F3}s"));
                    StageMenu();
                }
                else WelcomeCamera();
            }
        }
        else { orbitTime+=delta; WelcomeCamera(); }
        QueueRedraw();
    }
    void DrawWelcome()
    {
        if (opening<Reveal)
        {
            // Compile the actual menu draw paths beneath the opaque first frame.
            if (warmupFrames>1) { DrawMenu(1); targets.Clear(); }
            if(studioAge<StudioDuration) { DrawStudioSplash(); return; }
            DrawOpening();
            return;
        }
        float reveal=Mathf.SmoothStep(Reveal,Sting-.14f,opening);
        DrawMenu(reveal);
        if(opening<Sting)
        {
            Box(new Rect2(Vector2.Zero,Size),new Color(new Color("110f1c"),.93f*(1-reveal)));
            Wipe(Reveal,.68f);
            targets.Clear();
            Register(new Rect2(Vector2.Zero,Size),()=>Skip(IntroSkip.Pointer));
        }
    }

    void DrawMenu(float reveal)
    {
        DrawSetTransform(new Vector2(-(1-reveal)*Size.X*.61f,0));
        float x=72,y=Size.Y/2;
        float edge=Math.Min(Size.X*.44f,585);
        DrawPolygon(new Vector2[]{new(0,0),new(edge+330,0),new(edge+80,Size.Y),new(0,Size.Y)},
            new Color[]{Ink,new(Ink,0),new(Ink,0),Ink});
        DrawColoredPolygon(new Vector2[]{new(0,0),new(edge+60,0),new(edge-112,Size.Y),new(0,Size.Y)},new Color(Ink,.93f));
        Box(new Rect2(0,0,Size.X,4),Accent);
        Line(edge+60,4,edge-112,Size.Y,Accent,4);
        Icon("mark",new(x+41,y-205),Accent,92);
        Label("TRACKLAB",x+102,y-210,77,Text,display);
        Label("DRIVE",x+2,y-96,13,High,bold);
        Label("Choose your circuit",x,y-54,29,Text,bold,0,353);
        Label("Drive an existing track or draw a new one.",x+1,y-12,16,Dim);
        var designer=new Rect2(x,y+47,336,56);
        hotlapButton=new Rect2(x,y+117,163,52);
        practiceDayButton=new Rect2(x+173,y+117,163,52);
        Button(designer,"Open designer",EnterStudio,"draw",keyboardFocus && padArea==designer,hint:"Continue editing  ·  "+track.DisplayTitle);
        Button(hotlapButton,"Hotlap",ChooseHotlap,"flag",!keyboardFocus || padArea==hotlapButton,padDefault:true);
        Button(practiceDayButton,"Practice Day",()=>ChooseSession(SessionMode.PracticeDay),
            hint:"Fuel burns and tyres wear. Return to the pits for service.");
        Button(new(x,y+183,336,52),"Circuit library",()=>Open(Dialog.Library),"open");
        firstDriveButton=new(x,y+1,336,36);
        Button(firstDriveButton,"First drive   ·   Teach the AI",OpenFirstDrive,hint:"Try a copy of Meadow Club");
        Button(new(x-9,Size.Y-85,106,42),"Theme",()=>Open(Dialog.Themes),"palette",bare:true);
        IconButton(new(x+95,Size.Y-84,40,40),muted?"mute":"sound",()=>{muted=!muted;SavePreferences();},"Sound");
        Button(new(x+138,Size.Y-84,79,40),"Mix desk",ToggleMix,bare:true,hint:"Mix desk  ·  F6");
        IconButton(new(x+220,Size.Y-84,40,40),"help",()=>Open(Dialog.Help),"Controls and credits");
        Button(new(x+263,Size.Y-84,73,40),"Log   F9",()=>Desk(0),bare:true);
        Button(new(Size.X-810,23,146,42),usingPad?"Run history":"Run history   R",OpenHistory,"log",
            hint:"Compare laps, corners and racing lines   ·   R");
        aboutButton=new Rect2(Size.X-654,23,118,42);
        FloatBox(aboutButton);
        Button(aboutButton,"About",()=>Open(Dialog.About),hint:"About TrackLab  ·  A");
        var graphicsButton=new Rect2(Size.X-526,23,164,42);
        FloatBox(graphicsButton);
        Button(graphicsButton,usingPad?"Settings":"Settings   F10",GraphicsOptions,"settings",
            hint:"Graphics, captions, Mix desk and controller setup   ·   F10");
        var screenButton=new Rect2(Size.X-352,23,178,42);
        var exitButton=new Rect2(Size.X-164,23,140,42);
        FloatBox(screenButton); FloatBox(exitButton);
        Button(screenButton,IsFullScreen?"Exit full screen":"Full screen",ToggleFullScreen,DisplayIcon,hint:DisplayHint);
        Button(exitButton,"Exit game",RequestExit,"power");
        Label(BuildInfo.Version+"    /    "+BuildInfo.Id,x,Size.Y-23,12,Dim);
        if(testTracks.Length>0)
            Button(new(Size.X-238,85,214,42),"Debug · Test circuits",()=>Open(Dialog.TestTracks),"flag");
        if(dialog==Dialog.None && opening>=Sting && !mixOpen && !deskOpen)
        {
            var hint=new Rect2(Size.X-423,Size.Y-65,399,40);
            Glass(hint.Position.X,hint.Position.Y,hint.Size.X,hint.Size.Y);
            Center(usingPad?"D-pad   Move     A   Select     Menu   Settings":
                keyboardFocus?"Tab / Arrows   Move     Enter   Select     Esc   Back":
                selectedPad>=0?"Tab   Keyboard     A   Hotlap     Menu   Settings":
                "Tab / Arrows   Navigate     Enter   Select",hint,15,White,bold);
        }
        DrawSetTransform(Vector2.Zero);
    }
}

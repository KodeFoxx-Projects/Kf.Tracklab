using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // The first-chance observer can run on a different thread. Report only
    // the operation in progress, never a thread ID or a claim of causality.
    volatile string introOperation="sequence";

    static Task<int> CollectInBackground(CancellationToken token,int interval)
    {
        return Task.Factory.StartNew(() =>
        {
            int count=0;
            while(!token.IsCancellationRequested)
            {
                System.Threading.Thread.Sleep(interval);
                GC.Collect(0,GCCollectionMode.Forced,true);
                GC.WaitForPendingFinalizers();
                count++;
            }
            return count;
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }

    // Opt in with --smoke --intro-controls-probe --mesh-lifetime. Keep
    // collection pressure out of normal play and cold-launch measurements.
    async Task VerifyMeshLifetime(Func<Task> frame)
    {
        GD.Print("INTRO_STAGE mesh-upload");
        const int quads=8000, uploads=180;
        var body=new RaceCar.Coachwork();
        for(int i=0;i<quads;i++)
        {
            var p=new Vector3(i%100,i/100,0);
            body.Quad(p,p+Vector3.Right,p+Vector3.Right+Vector3.Up,p+Vector3.Up,0xffffff);
        }
        using var stop=new CancellationTokenSource();
        var pressure=CollectInBackground(stop.Token,2);
        try
        {
            for(int i=0;i<uploads;i++)
            {
                using var mesh=body.Mesh();
                if(mesh.GetSurfaceCount()!=1 || mesh.SurfaceGetArrayLen(0)!=6*quads)
                    throw new InvalidOperationException("Incomplete coachwork surface");
            }
            GD.Print("INTRO_STAGE mesh-repair");
            for(int i=0;i<120;i++)
            {
                var car=new RaceCar();
                AddChild(car);
                try
                {
                    int id=i%Garage.Cars;
                    car.Setup((CarClass)id,i/Garage.Cars%Garage.ModelCount(id),i%2==1);
                    car.Crush(1,8,1);
                    car.Crush(1,8,1);
                    car.BreakParts(1,60);
                    car.Repair();
                    if(car.CrushAmount!=0 || car.DetachedPartCount!=0)
                        throw new InvalidOperationException("Incomplete vehicle repair");
                }
                finally { car.Free(); }
            }
            GD.Print("Mesh repairs passed · setups=120 repairs=120");
            // Exercise the same painted display car and driver replacement
            // as Welcome. Keep only IDs across deferred deletion so the test
            // cannot extend the managed lifetime it is trying to verify.
            GD.Print("INTRO_STAGE display-lifetime");
            var ids=new ulong[8];
            int direct=0,queued=0;
            for(int batch=0;batch<30;batch++)
            {
                for(int i=0;i<ids.Length;i++)
                {
                    introOperation="display-build";
                    var display=new RaceCar { Visible=false };
                    AddChild(display);
                    ids[i]=display.GetInstanceId();
                    try
                    {
                        display.Setup(carClass,Variant,DriverIdentity.Female);
                        ApplyPaint(display);
                        if(display.CurrentDriver!=DriverIdentity)
                            throw new InvalidOperationException("Display driver was not applied");
                    }
                    finally
                    {
                        introOperation="display-retire";
                        if(i%2==0) {display.Free();direct++;}
                        else {display.QueueFree();queued++;}
                    }
                }
                await frame();
                if(Array.Exists(ids,GodotObject.IsInstanceIdValid))
                    throw new InvalidOperationException("Display car survived retirement");
            }
            GD.Print($"Display lifetime passed · direct={direct} queued={queued}");
        }
        finally
        {
            stop.Cancel();
            if(!pressure.Wait(5000)) throw new TimeoutException("Mesh collection worker did not stop");
        }
        if(pressure.Result==0) throw new InvalidOperationException("No collections during mesh upload");
        GD.Print($"Mesh lifetime passed · uploads={uploads} collections={pressure.Result}");
    }

    // Only the explicit headless lifetime test forces collection. Rebuild
    // all five film venues, preserving imports but no nodes across cuts.
    async Task VerifyVenueImports(Func<Task> frame)
    {
        WeakReference<Texture2D>? slabs=null,surfaces=null;
        WeakReference<PackedScene>? convention=null,eucalyptus=null;
        static void Remember<T>(T? scene,ref WeakReference<T>? first) where T:Resource
        {
            if(scene==null) throw new InvalidOperationException("Film asset missing");
            first??=new(scene);
            if(!first.TryGetTarget(out var original) || !ReferenceEquals(original,scene))
                throw new InvalidOperationException("Film import was recreated on replay");
        }
        for(int pass=0;pass<2;pass++)
        {
            introOperation="venue-build";
            PrepareFilmVenues();
            var venues=new[]{filmMonza!,filmBrands!,filmDonington!,filmTrucks!,filmHighveld!};
            try
            {
                if(venues.Select(v=>v.World).Distinct().Count()!=venues.Length ||
                    venues.Any(v=>v.World==world || v.World.GetNodeOrNull<MeshInstance3D>("Track")==null ||
                        !ReferenceEquals(v.World.Imports,world.Imports)) ||
                    !filmMonza!.Layout.HasBridge || filmTrucks!.Layout.JumpBars.Length!=1)
                    throw new InvalidOperationException("Expected separate populated film venues");
                Remember(world.Imports.Slabs,ref slabs);
                Remember(world.Imports.Surfaces,ref surfaces);
                Remember(world.Imports.Convention,ref convention);
                Remember(world.Imports.Eucalyptus,ref eucalyptus);
            }
            finally { introOperation="venue-queue"; CloseFilmVenues(); }
            introOperation="venue-free";
            await frame();
            if(venues.Any(v=>IsInstanceValid(v.World)) || !IsInstanceValid(world))
                throw new InvalidOperationException("Film venue teardown did not isolate the main world");
            introOperation="venue-collect";
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        GD.Print("Film imports passed · four assets reused across ten temporary worlds");
    }

    // --smoke --intro-controls-probe runs in a temporary profile, including
    // with the dummy audio driver. Use actual input and both channel players.
    // Godot catches bridge exceptions before the probe sees them. Capture
    // the managed caller at throw time, without paths, messages or arguments.
    async Task VerifyIntroControls(Func<Task> frame)
    {
        int failures=0,mainThread=System.Environment.CurrentManagedThreadId;
        void Observe(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
        {
            if(args.Exception is not InvalidOperationException error ||
                !error.Message.Contains("Handle is not initialized", StringComparison.Ordinal) ||
                Interlocked.Increment(ref failures)!=1) return;
            string thread=System.Environment.CurrentManagedThreadId==mainThread?"main":"background";
            Console.Error.WriteLine($"INTRO_CONTEXT {introOperation} {thread}");
            var stack=new System.Diagnostics.StackTrace(false).GetFrames()
                .Select(f=>f.GetMethod()).Where(m=>m?.DeclaringType!=null)
                .Take(32).Select(m=>m!.DeclaringType!.FullName+"."+m.Name);
            Console.Error.WriteLine("INTRO_HANDLE "+string.Join(" -> ",stack));
        }
        AppDomain.CurrentDomain.FirstChanceException+=Observe;
        try { await CheckIntroSequence(frame); }
        finally { AppDomain.CurrentDomain.FirstChanceException-=Observe; }
        if(failures!=0) throw new InvalidOperationException("Handle is not initialized during intro");
    }

    async Task CheckIntroSequence(Func<Task> frame)
    {
        void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException($"Intro controls · ident {studioAge:F3} · film {opening:F3} · {reason}");
        }
        bool Silent()=>!studioChime.Playing && !music.Playing && !filmCrowd.Playing;
        void Press(Key key)=>_Input(new InputEventKey { Pressed=true, Keycode=key });
        async Task ExpectMenu(string action,IntroSkip source=IntroSkip.Keyboard)
        {
            introOperation="menu-frame";
            Check(introSkip==source,action+" skip source");
            Check(home && opening==Sting && studioAge==StudioDuration && warmupFrames==0 &&
                !filmLook && !FilmLiftVisible && film==null && cast.Count==0 && displayCar is { Visible:true } && Silent(),action);
            Check(!weatherActive && rainLevel==0 && lensWater==0 && drops?.Visible!=true &&
                spray?.Visible!=true && lensRain?.Visible!=true && filmDust?.Visible!=true,action+" left weather on the menu");
            await frame();
            Check(home && Silent(),action+" restarted audio");
            introOperation="sequence";
        }
        void BuildFilm()
        {
            introOperation="menu-queue";
            EnterStudio();
            introOperation="atmosphere";
            StopAtmosphere();
            introOperation="film-build";
            Welcome(true);
            introOperation="sequence";
        }
        void Restart()
        {
            BuildFilm();
            Check(fixedFilmClock && film!=null && opening==0 && studioAge==0 && NoVenueCover && introSkip==null,"restart");
        }
        void Handoff(bool audible)
        {
            UpdateWelcome(StudioDuration-.015f);
            Check(opening==0 && studioChime.Playing==audible && !music.Playing && !grade.Visible,
                "score began before end of ident");
            UpdateWelcome(.016f);
            Check(opening==0 && studioAge==StudioDuration && studioChime.Playing==audible &&
                music.Playing==audible && grade.Visible,"handoff");
        }

        // The archive checker reports only these fixed labels before an engine fault (#194).
        Check(isolated && !home && !muted && MusicGain>0,"expected fresh isolated profile");
        bool lifetime=OS.GetCmdlineUserArgs().Contains("--mesh-lifetime");
        if(lifetime)
        {
            introOperation="mesh";
            await VerifyMeshLifetime(frame);
            await VerifyVenueImports(frame);
            introOperation="sequence";
        }
        GD.Print("INTRO_STAGE ident");
        _Notification((int)NotificationApplicationFocusOut);
        Welcome(true);
        UpdateWelcome(.5f);
        Check(studioAge==0 && studioChime.StreamPaused,"opening started while unfocused");
        _Notification((int)NotificationApplicationFocusIn);
        Check(NoVenueCover && loadingIndex==-1 && studioChime.Playing && !music.Playing &&
            Math.Abs(studioChime.Stream.GetLength()-StudioDuration-StudioTail)<.01,"ident length or startup");
        Check(music.Stream is AudioStreamWav { MixRate:48000,Stereo:true,LoopMode:AudioStreamWav.LoopModeEnum.Disabled }
            && Math.Abs(music.Stream.GetLength()-Sting)<.01,"imported score format or duration");
        await frame();
        Check(studioAge<StudioDuration && studioChime.Playing && !music.Playing,"ident not active for click");
        foreach(var modifier in new[]{Key.Alt,Key.Ctrl,Key.Meta,Key.Shift})
        {
            Press(modifier);
            Check(opening==0 && studioChime.Playing,modifier+" alone skipped the ident");
        }
        foreach(bool down in new[]{true,false})
            _GuiInput(new InputEventMouseButton { Pressed=down,ButtonIndex=MouseButton.Left,Position=Size*.5f });
        await ExpectMenu("pointer skip on ident",IntroSkip.Pointer);
        Check(playtest!.Snapshot().Single(e=>e.Kind=="intro-skip").Message=="source=Pointer phase=ident",
            "expected one pointer skip on ident");

        // Request a skip before the first live draw. Let the covered graphics passes finish.
        var window=GetWindow();
        var sun=world.GetChildren().OfType<DirectionalLight3D>().Single();
        var saved=(introProbe,fixedFilmClock,quality,useShadows,useFocus,useFlares);
        using var stop=new CancellationTokenSource();
        Task<int>? pressure=null;
        try
        {
            introProbe=true;
            // Repeat the same four skips under collection pressure only in
            // the dedicated lifetime launch, leaving ordinary probes intact.
            for(int pass=0;pass<(lifetime?2:1);pass++)
            foreach(int preset in new[]{0,1})
            foreach(bool click in new[]{false,true})
            {
                if(pass==1) pressure??=CollectInBackground(stop.Token,4);
                string stage=click?"warmup-pointer":"warmup-escape";
                GD.Print("INTRO_STAGE "+stage+(pass==1?"-gc":""));
                string action=QualityNames[preset]+(click?" click":" Escape")+" during warm-up";
                introOperation="quality";
                SetQuality(preset);
                introOperation="quality-frame";
                await frame();
                var display=(quality,useShadows,useFocus,useFlares,window.Scaling3DScale,window.Msaa3D);
                var effects=(sun.ShadowEnabled,focusScreen.Visible);
                BuildFilm();
                introOperation="input";
                Check(home && !fixedFilmClock && warmupFrames>0 && film!=null && opening==0 && NoVenueCover &&
                    studioAge==0 && Silent() && practice==null,action+" did not enter warm-up");
                int before=playtest.Snapshot().Count(e=>e.Kind=="intro-skip");
                if(click)
                {
                    // Cover both an empty first frame and a target left over from the menu.
                    targets.Clear();
                    if(preset==1) Register(new Rect2(Vector2.Zero,Size),()=>Check(false,action+" hit a stale control"));
                    foreach(bool down in new[]{true,false})
                        _GuiInput(new InputEventMouseButton { Pressed=down,ButtonIndex=MouseButton.Left,Position=Size*.5f });
                }
                else Press(Key.Escape);
                Press(Key.Space); // Another request must not replace the first or generate a second entry.
                int firstDraw=Engine.GetFramesDrawn();
                ulong deadline=Time.GetTicksMsec()+10000;
                for(int tick=0;warmupFrames>0;tick++)
                {
                    int drawn=DisplayServer.GetName()=="headless"?tick:Engine.GetFramesDrawn()-firstDraw;
                    Check(drawn<20 && Time.GetTicksMsec()<deadline,action+" stalled");
                    Check(NoVenueCover && Silent() && !menuTrack.HasStreamPlayback() && !fullSong.HasStreamPlayback(),
                        action+" introduced a loading screen or audio before the ident");
                    introOperation=(warmupFrames-1) switch
                    {
                        >=10=>"covered-settings", 9 or 8 or 7 or 4 or 3=>"covered-venues",
                        6 or 5=>"covered-effects", _=>"covered-skip"
                    };
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                }
                Check(display==(quality,useShadows,useFocus,useFlares,window.Scaling3DScale,window.Msaa3D) &&
                    restoreIntroZoom==null && carrierPreview==null,action+" left temporary display settings");
                var source=click?IntroSkip.Pointer:IntroSkip.Keyboard;
                await ExpectMenu(action,source);
                var skips=playtest.Snapshot().Where(e=>e.Kind=="intro-skip").ToArray();
                Check(skips.Length==before+1 && skips[^1].Message==$"source={source} phase=warmup",
                    action+" duplicate or misclassified skip");
                Check(effects==(sun.ShadowEnabled,focusScreen.Visible) && (!useFocus || currentFocusTaps==FocusTaps) &&
                    practice==null,action+" changed menu effects");
            }
        }
        finally
        {
            stop.Cancel();
            introOperation="restore";
            (introProbe,fixedFilmClock,quality,useShadows,useFocus,useFlares)=saved;
            ChangeGraphics();
            if(pressure!=null && !pressure.Wait(5000)) throw new TimeoutException("Warm-up collection worker did not stop");
            introOperation="sequence";
        }
        if(pressure!=null)
        {
            Check(pressure.Result>0,"no collections during warm-up");
            GD.Print($"Intro lifetime passed · warmups=4 collections={pressure.Result}");
        }

        GD.Print("INTRO_STAGE score");
        AdjustMix(1,.34f);
        Restart();
        Handoff(true);
        Check(Math.Abs(studioChime.VolumeLinear-.5623f*.34f)<.001f &&
            Math.Abs(music.VolumeLinear-studioChime.VolumeLinear)<.001f,"inconsistent music level");
        await frame();
        Check(opening>0 && music.Playing && studioChime.Playing,"score did not overlap ident");
        Press(Key.Escape);
        await ExpectMenu("escape during score");

        // Keep the process and showroom alive across a garage reload and
        // another playback. The old film and menu car must retire separately.
        GD.Print("INTRO_STAGE garage");
        var oldMenuCar=displayCar;
        EnterStudio();
        PrepareRace();
        await frame();
        Check(dialog==Dialog.Setup && !GodotObject.IsInstanceValid(oldMenuCar) &&
            !GodotObject.IsInstanceValid(grade),"previous intro survived garage entry");
        var showroomCar=previewCar;
        int body=(Variant+1)%Garage.ModelCount(ClassId), paint=(Pattern+1)%Garage.PatternCount(ClassId);
        garage.SelectVariant(ClassId,body);
        garage.SelectPattern(ClassId,paint);
        ShowCar(carClass);
        Check(garage.Save(),"save garage after skip");
        CancelDialog();
        await frame();
        GD.Print("INTRO_STAGE reload");
        garage=new Garage(System.IO.Path.GetDirectoryName(configPath)!);
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
        PrepareRace();
        await frame();
        Check(dialog==Dialog.Setup && Variant==body && Pattern==paint && previewCar==showroomCar &&
            GodotObject.IsInstanceValid(showroomCar),"reload garage after skip");
        CancelDialog();
        GD.Print("INTRO_STAGE rain");
        Restart();
        Handoff(true);
        var weather=(conditions,useLensDrops);
        UpdateWelcome(RainPeak+.5f);
        var wetCar=filmCars[filmIndex][0];
        Check(wetCar.InCabin && wetCar.RevLights>0,"GT cockpit and shift lights");
        float held=opening;
        _Notification((int)NotificationApplicationFocusOut);
        UpdateWelcome(1);
        Check(opening==held && music.StreamPaused,"opening advanced while suspended");
        _Notification((int)NotificationApplicationFocusIn);
        UpdateWelcome(FilmShiftAt+.04f-opening);
        Check(!music.StreamPaused && !wetCar.InCabin && wetCar==filmCars[filmIndex][0],
            "GT cockpit did not cut to the same car after resuming");
        MixAmbience(.06f);
        Check(filmCrowd.Playing,"crowd at wet kerb");
        Check(rainLevel>0 && spray.Visible && drops?.Visible==true,"rainy pass");
        Press(Key.Space);
        await ExpectMenu("skip during rain");
        Check(Variant==body && Pattern==paint && GodotObject.IsInstanceValid(showroomCar) &&
            !GodotObject.IsInstanceValid(grade),"replay teardown changed the reloaded garage");
        GD.Print("Intro garage reload and replay skip passed");
        Check(weather==(conditions,useLensDrops),"intro changed race weather or lens preference");

        GD.Print("INTRO_STAGE pit");
        Restart();
        Handoff(true);
        UpdateWelcome(FilmPitStart+.8f);
        Check(filmPitCar?.IsVisibleInTree()==true,"missing Formula service");
        Press(Key.Space);
        await ExpectMenu("skip during pit stop");
        Check(filmPitCar==null,"pit crew left in menu");

        GD.Print("INTRO_STAGE slide");
        Restart();
        Handoff(true);
        UpdateWelcome(Incident+1.53f);
        Check(filmDust?.Visible==true && rainLevel>0 && drops?.Visible==true,"rain and gravel before impact");
        Press(Key.Space);
        await ExpectMenu("skip during slide");

        // The guest venue hides Briarfall in a separate world. Skipping while
        // that guest is also the saved circuit must restore its own scenery.
        foreach(var cue in OpeningShots.Where(s=>s.Camera is FilmCamera.Banking or FilmCamera.Brands or
            FilmCamera.Donington or FilmCamera.Monster or FilmCamera.Jump or FilmCamera.Kyalami))
        {
            string stage=cue.Camera==FilmCamera.Banking?"monza":cue.Camera.ToString().ToLowerInvariant();
            GD.Print("INTRO_STAGE "+stage);
            var course=StockCircuits.Single(c=>c.Name==cue.Circuit);
            Switch(course.Copy());
            var expected=world.FlyoverSite;
            Restart();
            Handoff(true);
            UpdateWelcome(3f); // complete the Briarfall bend before the cut
            UpdateWelcome(cue.At+(cue.Camera==FilmCamera.Jump?1.4f:.5f)-opening);
            Check(editTime==1 && OpeningShots[filmIndex]==cue && activeFilmVenue?.Course.Name==course.Name && expected.HasValue &&
                world.FlyoverSite!=expected,"guest venue setup "+course.Name);
            Press(Key.Space);
            await ExpectMenu("skip during "+course.Name);
            Check(activeFilmVenue==null && world.Visible && world.FlyoverSite==expected,
                "wrong scenery after skipping "+course.Name);
        }

        for(song=0;song<2;song++)
        {
            GD.Print(song==0?"INTRO_STAGE menu-track":"INTRO_STAGE full-song");
            Restart();
            Handoff(true);
            UpdateWelcome(Reveal-.1f);
            MixAmbience(.05f);
            var chosen=song==0?menuTrack:fullSong;
            var other=song==0?fullSong:menuTrack;
            float initial=chosen.VolumeLinear;
            Check(chosen.Playing && initial>0 && !other.Playing && music.Playing,"menu lead-in");
            UpdateWelcome(.85f);
            MixAmbience(.1f);
            Check(chosen.VolumeLinear>initial && !other.Playing && music.Playing,
                $"menu crossfade {song} · {initial} to {chosen.VolumeLinear} · score={music.Playing}");
            Press(Key.Space);
            await ExpectMenu("skip during handoff");
            Check(chosen.Playing && !other.Playing,"selected theme interrupted");
        }
        GD.Print("INTRO_STAGE mixer");
        song=0;
        AdjustMix(1,0);
        Restart();
        Check(studioChime.VolumeLinear<.0001f,"zero music level audible on ident");
        Handoff(true);
        Check(music.VolumeLinear<.0001f,"zero music level audible on score");
        Press(Key.F6);
        await ExpectMenu("opening mixer during score",IntroSkip.Mixer);
        Check(mixOpen,"mixer unavailable");
        AdjustMix(1,.76f);
        Press(Key.M);
        Press(Key.Escape);
        Check(muted && !mixOpen,"mixer mute toggle");
        GD.Print("INTRO_STAGE muted-replay");
        muted=false;
        Preferences(System.IO.Path.GetDirectoryName(configPath)!);
        Check(muted && MusicGain>0,"mute preference was not saved");
        Restart();
        Check(Silent(),"muted ident");
        Handoff(false);
        // Check the final score cues against the title and reveal,
        // including the menu's last second while the music would ring out.
        UpdateWelcome(28.39f);
        Check(Silent() && OpeningShots[filmIndex].Camera==FilmCamera.TitleBoom,"title at 28.39 s");
        UpdateWelcome(30.49f-opening);
        Check(film!=null && Silent(),"early menu");
        UpdateWelcome(30.50f-opening);
        Check(film==null && opening<Sting && Silent(),"menu at 30.50 s");
        Press(Key.Space);
        await ExpectMenu("space during muted reveal");
        Check(uiVoices.All(voice=>!voice.Playing) && !menuTrack.Playing && !fullSong.Playing &&
            !venue.Playing && !workshop.Playing,"muted skip leaked UI or menu ambience");
        GD.Print(FormattableString.Invariant($"INTRO controls · ident {studioChime.Stream.GetLength():F3}s · score {music.Stream.GetLength():F3}s · pointer, Escape, F6, Space, music gain and persisted mute passed"));
    }

    // --smoke --intro-probe runs the player clock in a throwaway profile.
    // Add --hold-size for an otherwise identical fixed-window comparison.
    ulong introPauseUs;

    async Task<bool> VerifyLiveIntro(bool holdSize)
    {
        var window=GetWindow();
        if(DisplayServer.GetName()=="headless" || !isolated || !holdSize && window.Mode!=Window.ModeEnum.Windowed)
            throw new InvalidOperationException("Run the intro probe in a graphical window with --windowed");
        GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        string scenario=holdSize ? IsFullScreen?"fullscreen":"fixed" : "resize";
        GD.Print($"INTRO scenario={scenario} initialMode={window.Mode} size={window.Size}");
        introProbe=true;
        introPauseUs=0;
        bool stopOnInvalid=OS.GetCmdlineUserArgs().Contains("--stop-on-invalid");
        ulong start=Time.GetTicksUsec(),previous=start;
        Welcome(true);
        if(fixedFilmClock) throw new InvalidOperationException("Live intro needs the real clock");
        GD.Print("Intro window zoom override="+(restoreIntroZoom!=null));
        bool maximized=false,full=false,switched=false,chime=false,score=false;
        int nextShot=0;
        var times=new List<float>(1800);
        float maxLag=0,maximizePeak=0,fullscreenPeak=0;
        while(opening<Sting)
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(introSkip!=null) break;
            if(!NoVenueCover) throw new InvalidOperationException("Loading screen over the opening");
            ulong wall=Time.GetTicksUsec();
            ulong paused=introPauseUs+(filmPausedAt is ulong since ? wall-since : 0);
            // The score and film stop together. Keep the active watchdog and
            // bound a forgotten background probe independently.
            ulong now=wall-Math.Min(paused,wall-previous);
            if(stopOnInvalid && (filmPausedAt.HasValue || paused>0))
            {
                GD.Print("INTRO_REJECT reason=focusLost valid=False");
                return false;
            }
            if(now-start>45_000_000 || wall-start>90_000_000)
            {
                string phase=warmupFrames>0?"warmup":studioAge<StudioDuration?"ident":"film";
                GD.Print($"INTRO_TIMEOUT phase={phase} shot={filmIndex} activeMs={(now-start)/1000} pauseMs={paused/1000}");
                throw new InvalidOperationException("Intro timeout");
            }
            if(filmPausedAt.HasValue) continue;
            float ms=(now-previous)/1000f;
            previous=now;
            if(warmupFrames>0) continue;
            chime|=studioChime.Playing && !music.Playing;
            if(studioAge<StudioDuration) continue;
            score|=music.Playing && !studioChime.Playing;
            times.Add(ms);
            if(nextShot<OpeningShots.Length && filmIndex==nextShot)
                maxLag=Math.Max(maxLag,(opening-OpeningShots[nextShot++].At)*1000);
            if(holdSize) continue;
            if(!maximized && opening>=2.86f)
            {
                ulong before=Time.GetTicksUsec();
                window.Mode=Window.ModeEnum.Maximized;
                maximized=true;
                GD.Print(FormattableString.Invariant($"Maximize during livery shot · native call {(Time.GetTicksUsec()-before)/1000f:F2} ms"));
            }
            else if(maximized && opening<4.4f)
            {
                switched|=window.Mode==Window.ModeEnum.Maximized;
                maximizePeak=Math.Max(maximizePeak,ms);
            }
            if(!full && opening>=5.01f)
            {
                ulong before=Time.GetTicksUsec();
                _Input(new InputEventKey { Pressed=true, Keycode=Key.Alt, AltPressed=true });
                _Input(new InputEventKey { Pressed=true, Keycode=Key.Enter, AltPressed=true });
                if(opening>=Sting || film==null) throw new InvalidOperationException("Alt+Enter skipped the intro");
                full=true;
                GD.Print(FormattableString.Invariant($"Full screen during grid shot · mode call {(Time.GetTicksUsec()-before)/1000f:F2} ms"));
            }
            else if(full && opening<6.45f) fullscreenPeak=Math.Max(fullscreenPeak,ms);
        }
        // A skip can occur before any measured frame or during the menu fade.
        // It cannot establish the timing of an uninterrupted run.
        if(introSkip!=null)
        {
            GD.Print($"INTRO skipped source={introSkip} scenario={scenario}");
            return false;
        }
        if(nextShot!=OpeningShots.Length || !chime || !score || film!=null || !home || restoreIntroZoom!=null ||
            !holdSize && (!switched || !IsFullScreen) || Math.Abs(SceneScale(window.Size)-window.Scaling3DScale)>.001f)
            throw new InvalidOperationException("Incomplete intro, resize, audio handoff or menu reveal");
        if(introPauseUs>0)
        {
            GD.Print($"INTRO_REJECT reason=focusLost valid=False pauseMs={introPauseUs/1000}");
            return true; // Handoff verified, interrupted timing excluded.
        }
        times.Sort();
        float Quantile(float fraction)=>times[(int)((times.Count-1)*fraction)];
        GD.Print(FormattableString.Invariant($"INTRO startToSplashMs={(studioStart-start)/1000f:F1} splashMs={(filmStart-studioStart)/1000f:F1} frames={times.Count} p95Ms={Quantile(.95f):F2} p99Ms={Quantile(.99f):F2} maxMs={times[^1]:F2} over50={times.Count(t=>t>=50)} over150={times.Count(t=>t>=150)} worstCueMs={maxLag:F2} maximizePeakMs={maximizePeak:F2} fullscreenPeakMs={fullscreenPeak:F2} maximized={switched} fullscreen={IsFullScreen} size={window.Size}"));
        return true;
    }

    // The smoke test has already called Welcome(true) on its isolated profile.
    // Advance the same shots as playback, leaving the title active for Skip().
    void VerifyOpening()
    {
        void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException($"Intro at {opening:F3} s · {reason}");
        }
        Check(isolated && home && muted && film!=null && filmIndex==0 && opening==0,"initial film state");
        var saved=track;
        var points=track.Points.ToArray();
        var playerDamage=race?.Damage;
        var bend=film!.Points[editIndex];
        Check(bend!=originalBend && !ReferenceEquals(film.Points,track.Points),"private animated bend");

        Check(Math.Abs(StudioDuration+Sting-33.9f)<.001f && filmLook,"film duration and quality override");
        bool banked=false,underpass=false,lifted=false;
        bool brandsPair=false,doningtonPair=false,monsterRoll=false,airborne=false,landed=false;
        int paintBeats=0;
        float previousRain=0;
        float rotorPeak=0;
        float low=float.MaxValue,high=0,passTime=0,nearest=float.MaxValue,hitTime=0;
        int frames=0,parts=0;
        MeshInstance3D? panel=null;
        Vector3 launch=default,firstGrip=default;
        bool moved=false,waved=false,splashed=false,slid=false,edited=false;
        Vector3 lastCar=default;
        for(int i=0;i<OpeningShots.Length;i++)
        {
            var cue=OpeningShots[i];
            float until=(i+1<OpeningShots.Length?OpeningShots[i+1].At:Reveal)-.01f;
            float shotLow=float.MaxValue,shotHigh=0;
            Vector3 eye=default,axis=default;
            bool first=true, motion=false;
            while(opening<until)
            {
                // Sample the costly blueprint rebuilds sparsely. Unequal frame
                // lengths exercise both sides of the actual impact interval.
                float step=cue.Cars.Length==0?.21f:(frames%2==0?1f/24:1f/45);
                float previous=opening;
                opening=first?cue.At:Math.Min(until,opening+step);
                RunFilm(opening-previous);
                ++frames;
                var lens=camera.GetCameraTransform();
                Check(filmIndex==i && lens.IsFinite() && float.IsFinite(camera.Fov) &&
                    float.IsFinite(camera.Size),"camera cut or transform");
                if(first) { eye=lens.Origin; axis=lens.Basis.Z; first=false; }
                motion|=eye.DistanceSquaredTo(lens.Origin)>.01f || axis.DistanceSquaredTo(lens.Basis.Z)>.0001f;
                if(cue.Cars.Length==0)
                {
                    if(cue.Camera==FilmCamera.CornerEdit && editTime is >0 and <1)
                        edited|=film!.Points[editIndex].Radius!=originalBend.Radius &&
                            !ReferenceEquals(film.Points,track.Points);
                    if(opening==until) Check(editTime==1 && film!.Points[editIndex]==originalBend,"bend restoration");
                    continue;
                }

                var cars=filmCars[i];
                if(cue.Camera is FilmCamera.Brands or FilmCamera.Donington)
                {
                    bool brands=cue.Camera==FilmCamera.Brands;
                    Check(activeFilmVenue!=null && activeFilmVenue==(brands?filmBrands:filmDonington) &&
                        cars.Length==2 && cars[0]!=cars[1] && cue.Cars.All(c=>c.Class==CarClass.FunCup),
                        "wrong Fun Cup pair or venue");
                    if(cars.All(c=>c.IsVisibleInTree() && camera.IsPositionInFrustum(c.GlobalPosition+Vector3.Up*.6f)))
                    {
                        if(brands) brandsPair=true;
                        else doningtonPair=true;
                    }
                }
                if(cue.Camera is FilmCamera.Monster or FilmCamera.Jump)
                {
                    bool jump=cue.Camera==FilmCamera.Jump;
                    Check(activeFilmVenue!=null && activeFilmVenue==filmTrucks && shot.JumpBars.Length==1 &&
                        cars.Length==1 && cue.Cars[0].Class==(jump?CarClass.StadiumTruck:CarClass.MonsterTruck),
                        "wrong truck or jump venue");
                    var truck=cars[0];
                    bool visible=truck.IsVisibleInTree() && camera.IsPositionInFrustum(truck.GlobalPosition+Vector3.Up);
                    if(!jump) monsterRoll|=visible && Math.Abs(truck.CabRoll)>.01f;
                    else if(truck.Airborne)
                    {
                        var p=truck.Position;
                        airborne|=visible && truck.Compression<0 && p.Y-filmTrucks!.World.HeightAt(new(p.X,p.Z))>.12f;
                    }
                    else landed|=airborne && visible && truck.Compression>.01f;
                }
                if(cue.Camera==FilmCamera.Banking)
                {
                    Check(camera.IsPositionInFrustum(cars[0].ToGlobal(cars[0].ServiceWheel(1))),"lost front wheel on banking");
                    banked|=cars[0].Rotation.Z<Mathf.DegToRad(-17);
                }
                if(cue.Camera==FilmCamera.Underpass)
                {
                    var road=shot.Road[SurfaceMap.Interval(shot.Road,shotOrigin+(opening-cue.At)*cue.Speed)];
                    underpass|=road.Covered && road.UnderBridge && Math.Abs(cars[0].Position.Y-road.Height)<.1f;
                }
                if(cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass)
                {
                    Check(stormPaintBeat==StormPaint(opening),"moving livery change");
                    paintBeats|=1<<stormPaintBeat;
                    Check(rainLevel>=previousRain && rainLevel-previousRain<.035f,"abrupt rain change");
                    Check(opening>RainIn || rainLevel==0,"rain during sunshine");
                    previousRain=rainLevel;
                }
                if(cue.Camera==FilmCamera.Kerb || (cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass && opening>RainIn))
                {
                    Check(rainLevel>0 && drops?.Visible==true && spray?.Visible==true &&
                        spray.Multimesh.VisibleInstanceCount==SprayPairs*2 &&
                        cars.All(car=>car.Compound==TyreCompound.Wet),"rain and spray across camera cut");
                    Check((lensRain?.Visible==true)==(filmLook || useLensDrops && quality>0),"rain lens preference");
                }
                else if(cue.Camera is FilmCamera.Contact or FilmCamera.TitleBoom)
                {
                    Check(rainLevel>0 && drops?.Visible==true && cars[0].Compound==TyreCompound.Wet,
                        "rain and wet tyres through recovery");
                    if(cue.Camera==FilmCamera.TitleBoom) Check(spray?.Visible!=true,"stationary wreck spray");
                }
                else Check(rainLevel==0 && !weatherActive && spray?.Visible!=true &&
                    lensRain?.Visible!=true && drops?.Visible!=true,"rain leaked into another shot");
                Check(TryCinematicFocus(out float metres,out float band,out float aperture) &&
                    float.IsFinite(metres) && metres>0 && float.IsFinite(band) && band>0 &&
                    float.IsFinite(aperture) && aperture>0,"invalid focus");
                shotLow=Math.Min(shotLow,aperture);
                shotHigh=Math.Max(shotHigh,aperture);
                foreach(var car in cars)
                {
                    Check(car.GlobalTransform.IsFinite(),"non-finite car pose");
                    if(cue.Camera!=FilmCamera.TitleBoom && (cue.Camera!=FilmCamera.Contact || opening-cue.At<FilmHit))
                        Check(car.DetachedPartCount==0 && car.DetachedWheelCount==0 && car.CrushAmount==0,
                            "premature vehicle damage");
                }
                if(cue.Camera==FilmCamera.Braking)
                {
                    float warmth=cars[0].DiscGlow(1);
                    if(opening-cue.At<.09f) Check(warmth<.1f,"brake disc flashes on entry");
                    rotorPeak=Math.Max(rotorPeak,warmth);
                    Check(camera.IsPositionInFrustum(cars[0].ToGlobal(new(.94f,.36f,-1.59f))),"lost front brake");
                }
                if(cue.Camera==FilmCamera.TracksidePass && opening>=RainPeak-.24f)
                {
                    var bridge=TrackEquipment.Gantry(shot);
                    var lights=World(bridge.Position,bridge.Height+6.4f);
                    Check(details.GreenGantry && camera.IsPositionInFrustum(lights) &&
                        camera.GlobalPosition.DistanceTo(lights)>5,"rear camera lost green lights");
                    if(opening==until)
                        foreach(var racer in cars)
                            Check(V.Dot(new V(racer.Position.X,racer.Position.Z)-bridge.Position,bridge.Tangent)>0,
                                "wet pass cut before both cars cleared the green lights");
                }
                if(cue.Camera==FilmCamera.TracksidePass && metres<nearest)
                {
                    nearest=metres;
                    passTime=opening;
                }
                float age=opening-cue.At;
                if(cue.Camera==FilmCamera.Kerb && Math.Abs(age-KerbApex)<.03f)
                {
                    var tyre=cars[0].ToGlobal(new(.83f*kerbSide,.335f,-1.41f));
                    splashed=kerbSplash>.99f && camera.IsPositionInFrustum(tyre) &&
                        V.Distance(new(tyre.X,tyre.Z),OnTrack(shot,shotOrigin))>film!.Width*.5f;
                }
                if(cue.Camera==FilmCamera.TitleBoom)
                {
                    Check(FilmLiftVisible && cars[0].CrushAmount>0,"carrier or damaged car missing at title");
                    lifted|=cars[0].Position.Y>filmLiftStart.Origin.Y+.22f;
                }
                if(cue.Camera!=FilmCamera.Contact) continue;
                if(age<FilmHit)
                {
                    var motionVector=cars[0].Position-lastCar;
                    if(age>.5f && motionVector.LengthSquared()>.001f)
                        slid|=Math.Abs(motionVector.Normalized().Dot(cars[0].Basis.X))>.45f;
                    lastCar=cars[0].Position;
                    continue;
                }

                var wreck=cars[0];
                Check(filmStruck && wreck.DetachedWheelCount==1 && wreck.DetachedPartCount>0 &&
                    wreck.CrushAmount>0,"missing impact damage");
                if(panel==null)
                {
                    parts=wreck.DetachedPartCount;
                    hitTime=opening;
                    using var path=new NodePath("Front");
                    panel=wreck.GetNode<MeshInstance3D>(path);
                    launch=panel.GlobalPosition;
                    firstGrip=details.FirstWrist;
                }
                Check(details.PostCount>0 && details.WavingCount==details.PostCount*2,"missing double yellow");
                waved|=firstGrip.DistanceTo(details.FirstWrist)>.055f;
                Check(panel.TopLevel && panel.IsVisibleInTree() && panel.GlobalTransform.IsFinite(),
                    "detached panel pose");
                moved|=launch.DistanceSquaredTo(panel.GlobalPosition)>.04f;
            }
            Check(motion,$"stationary {cue.Camera} shot");
            if(cue.Cars.Length==0) continue;
            Check(shotHigh-shotLow>.05f,$"fixed aperture during {cue.Camera}");
            low=Math.Min(low,shotLow);
            high=Math.Max(high,shotHigh);
        }
        Check(lifted,"title did not lift the wreck");
        Check(banked && underpass,"missing Monza banking or lower deck");
        Check(brandsPair && doningtonPair,"Fun Cup pair out of frame at Brands Hatch or Donington");
        Check(monsterRoll,"missing Monster Truck body roll");
        Check(airborne && landed,$"Stadium Truck suspension in flight {airborne}, touchdown {landed}");
        Check(paintBeats==15 && previousRain>.87f,"paint sequence or storm incomplete");
        Check(rotorPeak>.52f,$"missing brake heat ({rotorPeak:P0})");
        Check(edited,"second bend did not change radius");
        Check(splashed && slid,$"kerb splash {splashed}, pre-impact slide {slid}");
        Check(Math.Abs(passTime-StormPass)<.09f && nearest<10,"trackside pass cue");
        Check(Math.Abs(hitTime-Incident-FilmHit)<.06f && moved && panel!=null && panel.IsVisibleInTree(),"detached part continuity through recovery");
        Check(filmDust?.Visible==false && lastDustTick<0,"dust leaked past the barrier shot");
        Check(waved && details.WavingCount==0,"double yellow must wave on impact and clear for the title");
        Check(ReferenceEquals(saved,track) && points.SequenceEqual(track.Points) && race?.Damage==playerDamage &&
            displayCar is { DetachedPartCount:0, DetachedWheelCount:0, CrushAmount:0 } && !music.Playing,
            "film changed the session, display car or mute state");
        // The title now keeps the accident scene. The detached wing must
        // leave with the carrier at the actual menu transition.
        StageMenu();
        Check(!panel!.IsVisibleInTree() && !FilmLiftVisible && !filmLook && film==null &&
            cast.Count==0 && !filmCrowd.Playing,"debris and lift cleanup after title");
        GD.Print(FormattableString.Invariant($"Intro · {OpeningShots.Length} shots · {frames} frames · aperture {low:F2}–{high:F2} · front rotor {rotorPeak:P0} · pass {passTime:F3} s · hit {hitTime:F3} s · {parts} panels and one wheel"));
    }
}

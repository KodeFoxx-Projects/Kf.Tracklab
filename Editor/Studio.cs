using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Editor state and edit transactions. Domain and storage use metres independent of screen scale.</summary>
public partial class Studio : Control
{
    enum Mode { Edit, Draw, Pan, Kerbs, Pit, Chicane, Props, Align, Calibrate, Sculpt }
    enum View { Plan, Orbit, Lap, Race }
    enum Drag { None, Knot, Pan, Orbit, Width, Radius, Seek, Elevation, Graph, Turntable, PaintHue, PaintTone, Chicane, Banking, Align, Prop, River }
    enum Dialog { None, Library, Save, Help, Themes, Setup, Graphics, About, Telemetry, Tyres, KerbPaint, TestTracks, Layouts,
        StartWeather, StartTyres, StartReview, Barriers, FirstDrive, ObjectTools, Paving, GhostLibrary, Landscape }
    const float Header = 68, Footer = 38, Dock = 292;
    readonly CircuitWorld world = new();
    readonly Trackside details = new();
    readonly Camera3D camera = new() { Current = true, Near = 1, Far = 8000 };
    readonly History history = new();
    ProjectStore store = null!;
    Circuit track = null!;
    Layout layout = null!;
    readonly Circuit[] examples = Examples.All();
    V[] apex = Array.Empty<V>();
    int selected = -1;
    Mode mode;
    View view, beforeLap;
    Drag drag;
    Dialog dialog;
    bool grid, hidePoints, pendingScene, draggingChanged, isolated;
    Circuit? beforeDrag;
    Vector2 pointer = new(-1,-1), grab, lastPointer;
    V pivot;
    double saveDelay = -1, toastTime, still;
    string toast = "";
    bool saveFailed;
    Task<bool>? sessionSave;
    string[] saved = Array.Empty<string>();
    int page;
    readonly LineEdit nameBox = new() { Visible = false, MaxLength = ProjectStore.EditorNameLimit, PlaceholderText = "Circuit name" };
    string confirmName = "";
    Circuit? copySource;
    int copyLibraryPage = -1;
    bool Plan => view == View.Plan;
    bool Selected => selected >= 0 && selected < track.Points.Count;
    float MapWidth => Size.X - (Plan ? Dock : 0f);
    Rect2 Canvas => new(0, Header, MapWidth, Size.Y - Header - Footer);
    Vector2 MapCentre => Canvas.GetCenter() + (Plan ? new Vector2(26,profile?-73:-6) : Vector2.Zero);
    static Vector2 Screen(V v) => new(v.X, v.Y);
    static V Data(Vector2 v) => new(v.X, v.Y);
    public override void _Ready()
    {
        ulong readyStart=Time.GetTicksUsec();
        GetTree().AutoAcceptQuit=false;
        GetWindow().MinSize = new Vector2I(960, 600);
        AddChild(world);
        AddChild(details);
        AddChild(camera);
        PrepareTrackLighting();
        var args = OS.GetCmdlineUserArgs();
        tvTest=args.Contains("--tv-test");
        isolated = tvTest || args.Contains("--smoke") || args.Contains("--gallery");
        recordIncident=args.Contains("--record-incident");
        recordRace=recordIncident || args.Contains("--record-broadcast");
        bool record=args.Contains("--record-intro") || recordRace;
        if(record) captureLeft=recordIncident?24.96f:recordRace?32f:StudioDuration+Sting+1.05f;
        string path = isolated || record ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TrackLab-test-" + Guid.NewGuid().ToString("N"))
            : ProjectSettings.GlobalizePath("user://");
        // The stamped user:// root already includes both series and channel.
        StartLog(path,isolated || record);
        if(!isolated && !record)
            DiscoverTestTracks(System.IO.Path.Combine(path,"PrivateTracks"),BuildInfo.Version);
        store = new ProjectStore(path,playtest);
        InitPostcards(path);
        referenceMaps = new(path);
        garage=new Garage(path);
        Preferences(path);
        if(record && !recordRace) showFps=false;
        InitTelemetry(path);
        InitController();
        InitDisplay();
        InitUi();
        InitPerformanceDisplay();
        InitSession();
        InitBroadcast();
        InitLensFlares();
        InitBokeh();
        AddChild(music);
        AddChild(studioChime);
        studioLogo=GD.Load<Texture2D>("res://Assets/KodeFoxx.jpg");
        titleLogo=TitleMark();
        studioChime.Stream=GD.Load<AudioStream>("res://Assets/Studio.wav");
        InitAtmosphere();
        ulong prepared=Time.GetTicksUsec();
        store.Log($"Started {BuildInfo.Version} ({BuildInfo.Id}) on {OS.GetName()}");
        track = store.LoadSession() ?? examples[0].Copy();
        selected = track.Points.Count > 3 ? 2 : -1;
        if (!track.Closed) mode = Mode.Draw;
        ulong built=0;
        void BuildCircuit()
        {
            // The boot slate hides the saved circuit. The first shot builds
            // its own scenery and FinishFilm restores the player's scene.
            Rebuild(deferScene:bootStep>0);
            playtest?.Write("design", RunContext());
            Fit();
            Resized += QueueDisplayResize;
            built=Time.GetTicksUsec();
        }
        void Launch()
        {
            // Exercise the same opening with the player's saved graphics
            // profile on either side of the temporary cinematic settings.
            if(introProbe || (record && !recordRace))
            {
                if(args.Contains("--low-power")) SetPowerProfile(true);
                else if(args.Contains("--quality=2")) SetQuality(2);
            }
            if(tvTest) BeginTVTest(args);
            else if (recordRace) StartRecording();
            else if (isolated)
            {
                if(introProbe) Welcome(true);
                CallDeferred(nameof(Verify));
            }
            else Welcome(true);
            frameTimings.Mark(FrameEvent.Startup);
            playtest?.Write("frame-time",FormattableString.Invariant(
                $"startup setupMs={(prepared-readyStart)*.001:F2} circuitMs={(built-prepared)*.001:F2} launchMs={(Time.GetTicksUsec()-built)*.001:F2}"));
        }
        introProbe=isolated && args.Contains("--intro-probe") && !tvTest;
        if((!isolated || introProbe) && !record && DisplayServer.GetName()!="headless")
            BeginBoot(BuildCircuit,Launch);
        else { BuildCircuit(); Launch(); }
    }

    public override void _ExitTree()
    {
        FlushTVSamples();
        DisposePostcards();
        pavingImage?.Dispose();
        if(historyRead!=null) CloseHistory();
        EndIntroZoom();
        Input.JoyConnectionChanged-=PadConnection;
        try
        {
            if (store == null || track == null) return;
            FlushMapChange();
            sound.Stop(); StopAtmosphere(); music.Stop(); studioChime.Stop();
            music.Stream=null; studioChime.Stream=null;
            if(!closing) System.Threading.Thread.Sleep(120);
            FlushSession(force: draggingChanged);
            if (view==View.Race)
            {
                if(practice==null) WriteRecords();
                string result=changingWeather?"weather practice · untimed":$"best {TimeLabel(race.BestLap)}";
                playtest?.Write("end", $"Quit session · {result} · {DrivingContext()}");
            }
            store.Log("Closed editor");
        }
        finally
        {
            recordWriter.Finish();
            EndTelemetry();
            telemetry?.Dispose();
            diagnostics?.Dispose();
            playtest?.Dispose();
        }
    }
    public override void _Notification(int what)
    {
        if(what==NotificationWMCloseRequest && IsInsideTree()) BeginShutdown();
        if (what == NotificationApplicationFocusIn && !focused)
        {
            focused=true;
            PauseOpening(false);
            playtest?.Write("focus","Resumed frame sampling");
            ResetFrameWindow();
        }
        if (what == NotificationApplicationFocusOut && track != null)
        {
            focused=false;
            PauseOpening(true);
            frameDip=false;
            stableFrames=0;
            playtest?.Write("focus","Suspended frame sampling");
            heldShortcuts.Clear();
            frameTimings.LoseFocus();
            if(controllerOpen) ClearPadTest();
            ResetFrameWindow();
            FinishDrag();
            FlushSession(force: false);
            if (view==View.Race && !isolated && !recordRace && !circuitFlyover)
            {
                // Losing focus takes precedence over the mixer's temporary pause.
                resumeMix=false;
                PauseRace(true);
            }
        }
    }

    bool closing;
    ulong quitAt;
    void BeginShutdown()
    {
        if(closing) return;
        FinishDrag();
        FlushSession(force: false);
        if(saveFailed && !discardOnExit)
        {
            if(benchmarking) CancelBenchmark();
            if(view==View.Race) PauseRace(true);
            RequestExit();
            return;
        }
        closing=true;
        // Give the mixer a final block to retire active playbacks before freeing
        // the scene. The normal window close still goes through _ExitTree.
        sound.Stop(); StopAtmosphere(); music.Stop(); studioChime.Stop();
        // An accelerated diagnostic can consume a whole timer on the
        // preceding long frame. Allow the audio thread actual wall time.
        quitAt=Time.GetTicksMsec()+180;
    }

    public override void _Process(double delta)
    {
        if(closing)
        {
            if(Time.GetTicksMsec()>=quitAt) GetTree().Quit();
            return;
        }
        UpdatePerformanceDisplay();
        ObserveFrames();
        if(bootStep!=0) return;
        if(loadingFade!=0) QueueRedraw();
        TickPostcards();
        if(frameTimings.Begin(Time.GetTicksUsec(),focused) is {} timing)
            playtest?.Write("frame-time",timing.Describe());
        if(tvTest) { TickTVTest(); if(closing || tvTest && !tvInteractive && tvStart==0) return; }
        if(pendingMapSave!=0 && Time.GetTicksMsec()>=pendingMapSave && drag!=Drag.Align) FlushMapChange();
        FlushDisplayResize();
        if(playback!=null || libraryOpen)
        {
            if(focused && !confirmExit && !libraryOpen && playback is {Playing:true} player)
                AdvanceReplay(player,Math.Min(delta,.1));
            else sound.StopReplayContact();
            frameTimings.End(Time.GetTicksUsec());
            return;
        }
        if(circuitFlyover)
        {
            flyoverScore.StreamPaused=!focused || confirmExit;
            if(focused && !confirmExit) TickCircuitFlyover(delta);
            MixFlightAudio();
            frameTimings.End(Time.GetTicksUsec());
            return;
        }
        PollDesk((float)delta);
        if(captureLeft>0) TickCapture((float)delta);
        if(!filmPausedAt.HasValue) MixAmbience((float)delta);
        if(controllerOpen && driftAxis>=0 && selectedPad>=0 && !isolated && focused)
            SampleDrift(CalibratedValues(Input.GetJoyAxis(selectedPad,JoyAxis.LeftX),RawTriggers())[driftAxis],(float)delta);
        if (home) UpdateWelcome((float)delta);
        if (dialog==Dialog.Setup) RotateGarageCar((float)Math.Min(delta,.1));
        if(selectedPad>=0 && !isolated && focused && (racePaused || dialog==Dialog.Telemetry))
            ScrubTelemetry(Input.GetJoyAxis(selectedPad,JoyAxis.RightX),(float)Math.Min(delta,.1));
        if(sceneLab is { Live:false } lab)
        {
            if(focused && !confirmExit) lab.Clock+=(float)Math.Min(delta,.1);
            ShowRain(lab.Clock,0);
        }
        else if(view==View.Race && firstChaseDraw is int drawn)
        {
            // Draw the real weather and HUD without stepping the car. The
            // callback after the first picture still carries its loading time.
            UpdateWeather(0);
            if(focused && !racePaused && Engine.GetFramesDrawn()!=drawn)
            {
                firstChaseDraw=null;
                StartDriving();
                QueueRedraw();
            }
        }
        else if (view==View.Race)
        {
            TickSession(delta);
            UpdateWeather((float)delta);
            CheckFirstDrive();
            if(sceneLab is { Live:true } && !CanOpenLab) CloseLab(false);
        }
        if (pendingScene)
        {
            world.Rebuild(track, layout, true);
            pendingScene = false;
        }
        if (!home && view == View.Lap && !paused && dialog == Dialog.None && drag != Drag.Seek)
        {
            lapDistance = (lapDistance + (float)Math.Min(delta, .1) * 44 * speed) % layout.Length;
            UpdateCamera();
            QueueRedraw();
        }
        UpdateLensFlares();
        TickAutosave(delta);
        if (toastTime > 0 && (toastTime -= delta) <= 0) QueueRedraw();
        if (still < .48 && (still += delta) >= .48) QueueRedraw();
        frameTimings.End(Time.GetTicksUsec());
    }

    // The editor and race share one working copy on disk. Keep one detached
    // write in flight. Any later edits stay dirty until the next snapshot.
    void TickAutosave(double delta)
    {
        if (sessionSave is { IsCompleted: false }) return;
        FinishSessionSave();
        if (saveDelay < 0 || drag != Drag.None || (saveDelay -= delta) > 0) return;
        if (track.PrivatePreview) { FlushSession(); return; }
        saveDelay = -1;
        var snapshot = track.Copy();
        var destination = store;
        bool measure = tvTest;
        sessionSave = Task.Run(() => destination.SaveSession(snapshot, measure));
    }

    void FinishSessionSave()
    {
        if (sessionSave == null) return;
        bool saved = sessionSave.GetAwaiter().GetResult();
        sessionSave = null;
        ShowSaveResult(saved);
    }

    void FlushSession(bool force = true)
    {
        FinishSessionSave();
        if (!force && saveDelay < 0 && !saveFailed) return;
        saveDelay = -1;
        ShowSaveResult(track.PrivatePreview || store.SaveSession(track));
    }

    void ShowSaveResult(bool saved)
    {
        saveFailed = !saved;
        if (saveFailed) Notify("Could not autosave this session");
        QueueRedraw();
    }
    void Notify(string message)
    {
        if (message.StartsWith("Could not",StringComparison.Ordinal)) playtest?.Write("error",message);
        toast = message;
        toastTime = 2.8;
        QueueRedraw();
    }
    void Rebuild(bool fast = false,Layout? prepared=null,bool deferScene=false)
    {
        track.PitEnabled=true;
        // X and Z do not move in a height drag. Reusing the orthographic
        // surface keeps the full-quality map visible while the profile updates.
        // Commit and cancel both rebuild terrain, sights and the guide in full.
        if (fast && Plan && drag is Drag.Graph or Drag.Elevation && !baselineHeightDrag &&
            Geometry.PreviewHeight(track,layout,knotDistance,selected))
        {
            RefreshLine(true);
            ProfileBounds();
            QueueRedraw();
            return;
        }
        bool measure = !fast && !deferScene;
        ulong t0 = measure ? Time.GetTicksUsec() : 0;
        layout = prepared??Geometry.Build(track);
        ulong t1 = measure ? Time.GetTicksUsec() : 0;
        RefreshLine(fast);
        apex = track.Points.Select(k => k.Position).ToArray();
        ProfileBounds();
        knotDistance=new float[apex.Length];
        if(!track.Closed && apex.Length>0) knotDistance[^1]=layout.Length;
        int last = -1;
        foreach (var s in layout.Road)
        {
            if (s.Segment != last && s.Distance < layout.Length)
            { apex[s.Segment] = s.Position; knotDistance[s.Segment]=s.Distance; }
            last = s.Segment;
        }
        // Coalesce a burst of pointer events into a single upload for the next frame.
        pendingScene = fast;
        if (fast) details.Visible=false;
        else if (!deferScene)
        {
            ulong t2 = Time.GetTicksUsec();
            world.Rebuild(track, layout);
            ulong t3 = Time.GetTicksUsec();
            details.Build(track,layout,world);
            ulong t4 = Time.GetTicksUsec();
            double geom = (t1 - t0) * .001;
            double worldMs = (t3 - t2) * .001;
            double detailsMs = (t4 - t3) * .001;
            double total = (t4 - t0) * .001;
            if (total >= 16.0)
                playtest?.Write("frame-time", FormattableString.Invariant(
                    $"editor-rebuild totalMs={total:F2} geometryMs={geom:F2} worldMs={worldMs:F2} detailsMs={detailsMs:F2} points={track.Points.Count}"));
        }
        QueueRedraw();
    }
    void Commit(Layout? prepared=null)
    {
        Rebuild(prepared:prepared);
        saveDelay = .45;
        saveFailed = false;
    }
    void Change(Action edit) => Change("edit", edit);
    void Change(string action, Action edit, string? detail = null)
    {
        history.Push(track);
        edit();
        Commit();
        if (action != "edit")
            LogDesign(detail is { Length: > 0 } ? $"{action} · {detail}" : action);
    }

    void Switch(Circuit next,Layout? prepared=null)
    {
        EnterStudio();
        history.Push(track);
        track = next;
        ClearReference();
        dialog = Dialog.None;
        view = View.Plan;
        selected = -1;
        SetMode(track.Closed ? Mode.Edit : Mode.Draw);
        Commit(prepared);
        Fit();
        store.Log($"Opened {track.Name} ({track.Points.Count} points)", "design");
    }
    void Undo(bool redo = false)
    {
        if(mode==Mode.Props && RiverUndo(redo)) return;
        if (redo ? !history.CanRedo : !history.CanUndo) return;
        if (view != View.Plan) SetView(View.Plan);
        string previous = track.Name;
        track = redo ? history.Redo(track) : history.Undo(track);
        if(mode==Mode.Props) PickProp(null);
        if (track.Name != previous || (mapVenue!=null && mapVenue!=ProjectStore.VenueKey(track))) ClearReference();
        if (!Selected || track.Name != previous) selected = -1;
        if (!track.Closed && mode == Mode.Edit) mode = Mode.Draw;
        if (track.Closed && mode == Mode.Draw) mode = Mode.Edit;
        Commit();
        if (track.Name != previous) Fit();
        LogDesign($"Editor {(redo?"redo":"undo")} · points={track.Points.Count} closed={track.Closed} strokes={track.Sculpt?.Count??0} bridges={track.Points.Count(k=>k.WaterBridge)}");
    }
    void SetMode(Mode next)
    {
        Mode previous = mode;
        if(mode==Mode.Props && next!=Mode.Props) PickProp(null);
        if (next!=Mode.Calibrate) mapAnchor=null;
        mode = next;
        hidePoints = false;
        if (next != previous) LogDesign($"Editor mode · {previous}->{next}");
        QueueRedraw();
    }
    void CloseLoop()
    {
        if (track.Closed || track.Points.Count < 3)
        {
            LogDesign("Road edit rejected · close circuit · reason=fewer than 3 points");
            Notify("Place at least three points to close the circuit");
            return;
        }
        var candidate=track.Copy();
        candidate.Closed=true;
        int closingSpan=candidate.Points.Count-1;
        bool autoBridged=false;
        string? bridgeWarning=null;
        int adjusted=0;
        if(candidate.Props!=null && !candidate.Points[closingSpan].WaterBridge && WaterBridge.Crosses(candidate,closingSpan))
        {
            if(WaterBridge.TryBuild(candidate,closingSpan,out var bridged,out string reason,out adjusted))
            {
                candidate=bridged;
                autoBridged=true;
            }
            else bridgeWarning=reason;
        }
        Change(() => track = candidate);
        SetMode(Mode.Edit);
        selected = 0;
        if(autoBridged)
        {
            BridgeCue();
            LogDesign($"Bridge built · span={closingSpan+1}-1 · mode=auto-close · deck={Number(track.Points[closingSpan].Elevation)}m · adjusted={adjusted}");
            Notify($"Circuit closed with lake bridge ({closingSpan+1:00}–01) · Press Tab for 3D view");
        }
        else if(bridgeWarning!=null)
        {
            LogDesign($"Bridge rejected · span={closingSpan+1} · mode=auto-close · reason={bridgeWarning}");
            Notify(bridgeWarning);
        }
        LogDesign($"Road edit · circuit closed · points={track.Points.Count} length={Number(layout.Length)}m" +
            (layout.Conflict is {} conflict ? $" · conflict={conflict.Kind}" : ""));
    }
    void Delete(int index)
    {
        if (index < 0 || index >= track.Points.Count) return;
        Change(() =>
        {
            if (track.PitSegment == index) track.PitSegment = -1;
            else if (track.PitSegment > index) track.PitSegment--;
            track.Points.RemoveAt(index);
            if (track.Points.Count < 3) track.Closed = false;
            selected = -1;
        });
        if (!track.Closed) SetMode(Mode.Draw);
        LogDesign($"Road edit · point deleted · removed={index+1} remaining={track.Points.Count} closed={track.Closed}");
    }
    V Snap(V p, bool shift)
    {
        p = V.Clamp(p, new(-6000), new(6000));
        return grid || shift ? new V(MathF.Round(p.X / 10)*10, MathF.Round(p.Y / 10)*10) : p;
    }
    bool AddPoint(int index, V p,float? elevation=null)
    {
        if (track.Points.Count >= 256)
        {
            LogDesign("Road edit rejected · add point · reason=256-point limit reached");
            Notify("This design has reached 256 control points");
            return false;
        }
        if (track.Points.Any(k => V.DistanceSquared(k.Position, p) < 36))
        {
            LogDesign("Road edit rejected · add point · reason=less than 6 m from existing point");
            Notify("Leave at least 6 m between control points");
            return false;
        }
        var candidate=track.Copy();
        if (candidate.PitSegment >= index) candidate.PitSegment++;
        var knot=new Knot(p.X,p.Y,45,Elevation:elevation??(candidate.Land!=null || candidate.Sculpt!=null?LandRecipe.Ground(candidate,p):index>0?candidate.Points[index-1].Elevation:0));
        if(elevation.HasValue && index>0) knot=RoadPaving.Split(candidate,index-1,knot);
        candidate.Points.Insert(index,knot);

        int autoSpan=-1, adjusted=0;
        string? bridgeWarning=null;
        int failedSpan=-1;
        if(candidate.Props!=null && candidate.Points.Count>=2)
        {
            int[] spans=candidate.Closed
                ? [(index-1+candidate.Points.Count)%candidate.Points.Count, index]
                : index>0 ? [index-1] : [];
            foreach(int span in spans)
            {
                if(candidate.Points[span].WaterBridge || !WaterBridge.Crosses(candidate,span)) continue;
                if(WaterBridge.TryBuild(candidate,span,out var bridged,out string reason,out int adj))
                {
                    candidate=bridged;
                    autoSpan=span;
                    adjusted+=adj;
                }
                else
                {
                    failedSpan=span;
                    bridgeWarning=reason;
                }
            }
        }
        Change(() =>
        {
            track=candidate;
            selected=index;
        });
        if(autoSpan>=0)
        {
            int end=(autoSpan+1)%track.Points.Count;
            BridgeCue();
            LogDesign($"Bridge built · span={autoSpan+1}-{end+1} · mode=auto · deck={Number(track.Points[autoSpan].Elevation)}m · adjusted={adjusted}");
            Notify($"Lake bridge built ({autoSpan+1:00}–{end+1:00}) · Press Tab for 3D view");
        }
        else if(bridgeWarning!=null)
        {
            LogDesign($"Bridge rejected · span={failedSpan+1} · mode=auto · reason={bridgeWarning}");
            Notify(bridgeWarning);
        }
        LogDesign($"Road edit · point added · point={index+1}/{track.Points.Count} elev={Number(track.Points[index].Elevation)}m" +
            (layout.Conflict is {} conflict ? $" · conflict={conflict.Kind}" : ""));
        return true;
    }
    void SetKerb(int i, KerbMode kerb)
    {
        if (i < 0 || i >= track.Points.Count || track.Points[i].Kerb == kerb) return;
        Change(() => track.Points[i] = track.Points[i] with { Kerb = kerb });
        LogDesign($"Road edit · kerb point={i+1} kerb={kerb}");
    }

    void Open(Dialog panel)
    {
        ulong opened=Time.GetTicksUsec();
        if(dialog==Dialog.Landscape) { landPreview?.Dispose(); landPreview=null; }
        if(panel==Dialog.Library && dialog is not (Dialog.Layouts or Dialog.Save or Dialog.Landscape))
        {
            libraryQuery="";
            libraryOrder=LibraryOrder.Name;
        }
        searchDraft=null;
        if(panel is not (Dialog.Library or Dialog.Layouts or Dialog.Save or Dialog.Landscape)) choosingHotlap=false;
        if(dialog==Dialog.Paving) { pavingImage?.Dispose(); pavingImage=null; }
        if(dialog==Dialog.GhostLibrary) { ghostOptions=matchingGhosts=[]; deletingGhost=null; }
        if(dialog==Dialog.KerbPaint)
            world.SetKerbPaint(track.KerbStripe,track.KerbBand,track.KerbAccent,track.Pattern,track.KerbEmblem,track.KerbMark);
        if(dialog==Dialog.Telemetry && panel!=dialog) CloseHistory();
        if(controllerOpen) ClearPadTest();
        controllerOpen=false;
        if(workshopOpen) CloseWorkshop();
        if (dialog==Dialog.Setup) { FinishDrag(); sound.StopVoice(); mixing=false; voiceList=VoiceList.Closed; }
        revisions=null;
        importPreview=null;
        copySource = null;
        addingLayout = false;
        if (panel is not (Dialog.Layouts or Dialog.Save)) ClearVenue();
        copyLibraryPage = -1;
        Dialog previous = dialog;
        dialog = panel;
        if (panel != Dialog.None && panel != previous) LogDesign($"Dialog opened · {panel}");
        if (panel == Dialog.Save) StyleNameBox();
        page = 0;
        confirmName = "";
        libraryPageMaps.Clear();
        libraryEntries=libraryFiles=[];
        savedLengths.Clear();
        if(panel==Dialog.Library)
        {
            // The library scan already reads each document. Keep these snapshots
            // only while browsing. Activation still loads the latest version.
            ulong scan=Time.GetTicksUsec();
            libraryFiles=store.Library().ToArray();
            FilterLibrary();
            BeginLibraryTiming(opened,scan);
        }
        else if(panel==Dialog.Save) saved=store.ListNames();
        nameBox.Visible = panel == Dialog.Save;
        if (nameBox.Visible)
        {
            nameBox.Text = track.Name;
            nameBox.GrabFocus();
            nameBox.SelectAll();
        }
        QueueRedraw();
    }
    string[] ReservedTrackNames() => StockCircuits.Select(c=>c.Name).Append(track.Name).ToArray();
    void CopyTrack(Circuit source)
    {
        int fromPage = dialog==Dialog.Library ? page : -1;
        Open(Dialog.Save);
        copyLibraryPage = fromPage;
        copySource = source.Copy();
        nameBox.Text = store.SuggestCopyName(source.Name,ReservedTrackNames());
        nameBox.SelectAll();
    }
    void CancelDialog()
    {
        if(dialog==Dialog.Landscape)
        {
            LogDesign($"Terrain cancelled · code={landDraft.Code} · previews={landHistory.Count}");
            Open(landPage<0?Dialog.None:Dialog.Library);
            if(landPage>=0) page=landPage;
            return;
        }
        if(dialog==Dialog.Library && searchDraft!=null)
        {
            searchDraft=null;
            searchCancelled=true;
            targets.Clear();
            QueueRedraw();
            return;
        }
        if (dialog is Dialog.Barriers or Dialog.Paving or Dialog.KerbPaint or Dialog.Save or Dialog.ObjectTools or Dialog.GhostLibrary)
            LogDesign($"Dialog cancelled · {dialog}");
        if(dialog==Dialog.ObjectTools) { ReturnToMap(); return; }
        if(dialog==Dialog.GhostLibrary) { BackFromGhostPicker(); return; }
        if(dialog==Dialog.StartReview) { Open(Dialog.StartTyres); return; }
        if(dialog==Dialog.StartTyres) { Open(Dialog.StartWeather); return; }
        if(dialog==Dialog.StartWeather) { Open(Dialog.Setup); return; }
        if(dialog==Dialog.Save && addingLayout)
        {
            Open(Dialog.Layouts);
            return;
        }
        if(dialog==Dialog.Layouts)
        {
            Open(Dialog.Library);
            page=Math.Min(venueOriginPage,Math.Max(0,(saved.Length-1)/3));
            return;
        }
        if(dialog==Dialog.Tyres) { Open(Dialog.Setup); return; }
        if (dialog==Dialog.Library && (importPreview!=null || revisions!=null))
        {
            if (importPreview!=null) importPreview=null;
            else revisions=null;
            QueueRedraw();
            return;
        }
        int previous = copyLibraryPage;
        if (previous < 0) { returnToHotlap=choosingHotlap && dialog==Dialog.Library; Open(Dialog.None); return; }
        Open(Dialog.Library);
        page = Math.Min(previous,Math.Max(0,(saved.Length-1)/3));
    }
    void SaveTrackCopy(Circuit source,string name)
    {
        try
        {
            if (name.Length==0) confirmName="Enter a name for your copy.";
            else if (store.SaveCopy(source,name,ReservedTrackNames()) is Circuit copy)
            {
                bool createdLayout=addingLayout;
                Open(Dialog.None);
                Switch(copy);
                FlushSession();
                if (!saveFailed) Notify(createdLayout ? "Layout saved. Edit this route independently." : "Copy saved. You’re editing the new track.");
                return;
            }
            else confirmName="Name already in use. Choose another for your copy.";
        }
        catch (System.IO.IOException ex)
        {
            confirmName=ex.InnerException is System.IO.InvalidDataException ? ex.Message :
                "Could not save this copy. Check the log and retry.";
        }
        nameBox.GrabFocus();
        nameBox.SelectAll();
        QueueRedraw();
    }
    void Save()
    {
        if (dialog!=Dialog.Save) return;
        string name = nameBox.Text.Trim().Normalize();
        if (string.Equals(name,"Untitled",StringComparison.OrdinalIgnoreCase) && (mapImage!=null || addingLayout))
        { Notify("Choose a circuit name to keep the map and layouts together"); return; }
        if (copySource!=null) { SaveTrackCopy(copySource,name); return; }
        if (name.Length == 0) { Notify("Enter a circuit name"); return; }
        if (saved.Contains(name, StringComparer.OrdinalIgnoreCase) && confirmName != name)
        {
            confirmName = name;
            QueueRedraw();
            return;
        }
        var copy = track.Copy();
        copy.Name = name;
        try { store.Save(copy); }
        catch (System.IO.IOException ex)
        {
            Notify(ex.InnerException is System.IO.InvalidDataException ? ex.Message :
                "Could not save this circuit. Check the log.");
            return;
        }
        track.Name = name;
        track.PreviewTitle = null;
        if(mapTexture!=null && mapVenue!=ProjectStore.VenueKey(track)) PersistReference();
        FlushSession();
        LogDesign($"Circuit saved · points={track.Points.Count} closed={track.Closed} length={Number(layout.Length)}m");
        Open(Dialog.None);
        if (!saveFailed) Notify("Circuit saved to library");
    }
}

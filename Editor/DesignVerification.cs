using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    bool baselineHeightDrag;

    async Task VerifyElevation(Func<Task> frame)
    {
        if (!isolated) throw new InvalidOperationException("Elevation probe requires a disposable profile.");
        var spa=examples.Single(c=>c.Name=="Spa-Francorchamps");
        GD.Print($"Elevation probe · {BuildInfo.Id} · {RenderingServer.GetVideoAdapterName()} · {GetWindow().Size} · {QualityNames[quality]}");
        foreach (bool baseline in new[]{true,false})
        {
            baselineHeightDrag=baseline;
            Switch(spa.Copy());
            if (!profile) ToggleElevation();
            if (!showGuide) ToggleGuide();
            selected=5;
            float start=track.Points[selected].Elevation;
            await frame();
            BeginDrag(Drag.Graph);
            ChangeHeight(start+1);
            await frame();
            // Repeat identical 60 Hz input for ten seconds. Multiple events in
            // a slow frame are coalesced by the same code as a real mouse drag.
            int sample=0,frames=0;
            var elapsed=new double[600];
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            ulong epoch=Time.GetTicksUsec();
            while (sample<600)
            {
                ulong before=Time.GetTicksUsec();
                int end=Math.Min(600,1+(int)((before-epoch)*60/1_000_000));
                while (sample<end)
                {
                    float height=start+10*MathF.Sin(sample*MathF.Tau/120);
                    ChangeHeight(height);
                    sample++;
                }
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                elapsed[frames++]=(Time.GetTicksUsec()-before)*.001;
                while (sample<600 && (Time.GetTicksUsec()-epoch)*60 < (ulong)sample*1_000_000)
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            }
            allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            Array.Sort(elapsed,0,frames);
            double P(double fraction)=>elapsed[(int)Math.Ceiling(fraction*frames)-1];
            GD.Print(FormattableString.Invariant(
                $"Elevation {(baseline?"baseline":"incremental")} · inputs={sample} frames={frames} p50={P(.5):F2}ms p95={P(.95):F2}ms p99={P(.99):F2}ms worst={P(1):F2}ms managedBytes={allocated}"));
            var expected=Geometry.Build(track);
            if (!layout.Road.SequenceEqual(expected.Road) || !layout.Pit.SequenceEqual(expected.Pit))
                throw new InvalidOperationException("Profile preview drift");
            FinishDrag();
            var reference=new RaceLine(track,expected);
            if (!layout.Road.SequenceEqual(expected.Road) || !layout.Pit.SequenceEqual(expected.Pit) ||
                guide==null || !guide.Positions.SequenceEqual(reference.Positions) ||
                !guide.Speeds.SequenceEqual(reference.Speeds) ||
                Math.Abs(world.HeightAt(apex[selected])-track.Points[selected].Elevation)>.1f)
                throw new InvalidOperationException("Elevation commit differs from a fresh build");
            await frame();
        }
    }

    Vector3? testPadInput;

    async Task VerifyDesign(Func<Task> frame, Func<string,Task> capture)
    {
        if (!isolated) throw new InvalidOperationException("Design probe requires a disposable profile.");
        void Check(bool success,string reason)
        {
            if (!success) throw new InvalidOperationException("Design probe · "+reason);
        }
        void Mouse(Vector2 at,bool down)=>_GuiInput(new InputEventMouseButton
            { Position=at, ButtonIndex=MouseButton.Left, Pressed=down });
        void Click(Vector2 at) { Mouse(at,true); Mouse(at,false); }
        void KeyPress(Key key)=>_Input(new InputEventKey{Pressed=true,Keycode=key});
        // Capture also redraws the hit targets in headless mode, where it skips the PNG.
        Task Shot(string name)=>capture("Design-"+name);
        var original=new Circuit { Name="Chicane test", Closed=true, PitSegment=2, Points=[
            new(0,0,40),new(500,0,40,Elevation:25),new(500,300,40,Elevation:25),new(0,300,40)] };
        Switch(original.Copy());
        KeyPress(Key.C);
        await frame();
        Mouse(Project(new(250,300)),true);
        Check(drag==Drag.None && track.Points.Count==4,"pinned straight changed");
        Mouse(Project(new(250,300)),false);
        var start=Project(new(250,0));
        var end=Project(new(250,36));
        void Pull()
        {
            Mouse(start,true);
            _GuiInput(new InputEventMouseMotion{Position=end});
            Check(drag==Drag.Chicane && previewLayout is { Conflict:null } && track.Points.Count==4,"drag preview changed design");
        }
        Pull();
        await Shot("Chicane");
        KeyPress(Key.Escape);
        Mouse(end,false);
        Check(track.Points.SequenceEqual(original.Points),"cancel chicane");
        Pull();
        Mouse(end,false);
        Check(track.Points.Count==8 && selected==2 && layout.PitSegment==6,"commit chicane");
        Undo();
        Check(track.Points.SequenceEqual(original.Points) && track.PitSegment==2,"undo chicane");
        Undo(true);
        selected=2;
        KeyPress(Key.B);
        await frame();
        Check(showGuide && guide!=null,"missing braking overlay");
        var sectors=guide!.Sectors.ToArray();
        float speed=brakeSpeeds[ProfileSample(knotDistance[selected])];
        // The estimate choices share an unlabelled hit row. Use its actual
        // button centres so adding another class cannot redirect the click.
        var classes=targets.Where(t=>t.Click!=null && t.Area.GetCenter().Y==Header+38 &&
            t.Area.Size.Y==30).OrderBy(t=>t.Area.Position.X).ToArray();
        Check(classes.Length==CarNames.Length,"braking estimate class row");
        Click(classes[Array.IndexOf(ClassOrder,CarClass.Truck)].Area.GetCenter());
        Check(carClass==CarClass.Truck && brakeSpeeds[ProfileSample(knotDistance[selected])]<speed &&
            sectors.SequenceEqual(guide.Sectors),"class or sector update");
        await Shot("Braking");
        FlushSession();
        var design=track.Copy();
        string file=Path.Combine(Path.GetDirectoryName(configPath)!,"test.tracklab");
        ProjectStore.ExportCircuit(design,file);
        Open(Dialog.Library);
        await Shot("Library");
        ViewRevisions();
        await Shot("Autosaves");
        Check(revisions is { Length:>0 } && revisions[0].Circuit.Points.SequenceEqual(design.Points),"missing revision");
        Click(Size/2+new Vector2(0,-130));
        Check(importPreview!=null,"open autosave preview");
        CancelDialog();
        CancelDialog();
        Check(dialog==Dialog.Library && revisions==null && importPreview==null,"return to library");
        PreviewCircuit(ProjectStore.PreviewImport(file));
        await Shot("Import");
        Click(Size/2+new Vector2(210,210));
        Check(dialog==Dialog.Save && copySource!=null,"copy before import");
        Save();
        Check(track.Name!=design.Name && track.Points.SequenceEqual(design.Points) && store.Load(track.Name)!=null,
            "import as separate project");
        Switch(new Circuit { Closed=true,Points=[new(0,0,25),new(400,400,25),new(400,0,25),new(0,400,25)] });
        toastTime=0;
        await Shot("Overlap");
        var focus=targets.FirstOrDefault(t=>t.Hint.StartsWith("Focus point",StringComparison.Ordinal));
        Check(focus.Click!=null,"missing overlap action");
        Click(focus.Area.GetCenter());
        Check(Selected && Canvas.HasPoint(Project(apex[selected])) && layout.Intersects,"focus moved the design");

        foreach(var name in new[]{"Meadow Club","Highbank Oval"})
        {
            Open(Dialog.Library); await frame();
            var card=targets.SingleOrDefault(t=>t.Hint=="Open circuit  ·  "+name);
            Check(card.Click!=null,"missing circuit card for "+name);
            Check(GetViewportRect().Encloses(card.Area),"circuit card clipped");
            Click(card.Area.GetCenter()); await frame();
            Check(dialog==Dialog.None && track.Name==name && layout.Conflict==null,"select "+name);
        }
        selected=0;
        await Shot("Banking");
        var roll=targets.SingleOrDefault(t=>t.Hint.StartsWith("Drag toward",StringComparison.Ordinal));
        Check(roll.Click!=null,"missing banking slider for selected corner");
        Click(roll.Area.GetCenter()); await frame();
        Check(track.Points[0].Banking==0 && layout.Road[0].Banking==0,"level a banked turn");
        Undo();
        Check(track.Points[0].Banking==-14 && layout.Road[0].Banking==-14,"undo banking");
        Switch(examples[0].Copy());
        await VerifyControllerPanel(frame,Shot);
        VerifyPadInput();
    }

    async Task VerifyControllerPanel(Func<Task> frame,Func<string,Task> shot)
    {
        if(!isolated) throw new InvalidOperationException("Controller test requires an isolated profile");
        void Check(bool success,string reason)
        {
            if(!success) throw new InvalidOperationException("Controller panel · "+reason);
        }
        void Mouse(Vector2 at,bool down)=>_GuiInput(new InputEventMouseButton
            { Position=at, ButtonIndex=MouseButton.Left, Pressed=down });
        void Click(Vector2 at) { Mouse(at,true); Mouse(at,false); }
        bool pausedBefore=racePaused;
        selectedPad=-1;
        GraphicsOptions();
        await frame();
        Click(Size/2+new Vector2(173,-238));
        Check(controllerOpen && !padBindings,"direct controller tab");
        await shot("Controller");
        SelectPad(0,new(9,"test-axes",true));
        testPadInput=new(-.66f,.4f,.02f);
        QueueRedraw();
        await frame();
        var corner=(Size-new Vector2(876,596))/2+new Vector2(28,0);
        Mouse(corner+new Vector2(140,321),true);
        Mouse(corner+new Vector2(200,321),false);
        Check(tuneDrag<0 && Math.Abs(stickDead-.2f)<.001f,"drag and release dead zone slider");
        Click(corner+new Vector2(400,187));
        Check(tuneAxis==1,"brake meter changes editing axis");
        await frame();
        Click(corner+new Vector2(430,550));
        for(int i=0;i<25;i++) SampleDrift(i==3?.052f:.01f,.1f);
        Check(driftElapsed==2 && TuneValue(1,0)==.04f && SuggestedDeadZone==7 &&
            DriftHelp.Contains("7%"),"drift suggestion explains the margin before confirmation");
        await frame();
        Click(corner+new Vector2(430,550));
        Check(Math.Abs(TuneValue(1,0)-.07f)<.001f,"brake drift rounds up with margin");
        CheckDrift();
        for(int i=0;i<25;i++) SampleDrift(.0002f,.1f);
        Check(SuggestedDeadZone==2 && DriftHelp.Contains("2%"),"explain a tiny resting input");
        Check(PadMenuButton(JoyButton.B) && controllerOpen && driftAxis<0 &&
            Math.Abs(TuneValue(1,0)-.07f)<.001f,"B dismisses drift suggestion without changing settings");
        CheckDrift();
        SampleDrift(.21f,.1f);
        Check(driftAxis==-1 && Math.Abs(TuneValue(1,0)-.07f)<.001f,"reject held pedal");
        toastTime=0;
        Check(PadMenuButton(JoyButton.LeftShoulder) && tuneAxis==0,"bumper selects steering");
        await frame();
        Click(corner+new Vector2(137,471));
        Check(TuneValue(0,2)<1 && TuneValue(1,2)==1,"lighter steering only");
        Click(corner+new Vector2(754,470));
        Check(TuneValue(0,2)==1.5f && TuneValue(1,2)==1,"smooth preset only changes selected axis");
        CalibratePad(new(.05f,.01f));
        CalibratePad(new(.9f,.93f));
        toastTime=0;
        await frame();
        Click(corner+new Vector2(280,550));
        Check(triggerRest==Vector2.Zero && triggerFull==Vector2.One && TuneValue(0,2)==1.5f,
            "resetting measured range preserves the response");
        await shot("Tuning");
        Click(corner+new Vector2(485,38));
        await frame();
        Click(corner+new Vector2(600,415));
        bool TestButton(JoyButton key,int id=9)
        {
            using var e=new InputEventJoypadButton{Device=id,Pressed=true,ButtonIndex=key};
            return HandlePad(e);
        }
        Check(padBindings && padTesting && !TestButton(JoyButton.Start,8) && TestButton(JoyButton.X) &&
            testedButton==JoyButton.X && racePaused==pausedBefore && controllerOpen,"button test isolates input");
        Check(TestButton(JoyButton.RightShoulder) && testedButton==padButtons[4] && !ghostEnabled,
            "testing the ghost button changed the session");
        await shot("Buttons");
        Check(TestButton(JoyButton.B) && !padTesting && controllerOpen,"B ends test without leaving settings");
        testPadInput=null;
        for(int axis=0;axis<3;axis++) ResetAxis(axis);
        SelectPad(-1,new(-1,"",false));
        ControllerOptions();
        GraphicsOptions();
        GD.Print("Controller tuning passed · live axes, presets, drift, range and button test");
    }

    async Task VerifyPadMenus(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Pad menu · "+reason);
        }
        bool Send(JoyButton button,int device=3)
        {
            using var e=new InputEventJoypadButton {Device=device,Pressed=true,ButtonIndex=button};
            bool handled=HandlePad(e);
            e.Pressed=false;
            HandlePad(e);
            return handled;
        }
        void Stick(float value)
        {
            using var e=new InputEventJoypadMotion {Device=3,Axis=JoyAxis.LeftY,AxisValue=value};
            HandlePad(e);
        }
        selectedPad=3;
        Welcome(true);
        Check(!Send(JoyButton.A,2) && opening<Sting,"second pad skipped intro");
        Send(JoyButton.A);
        for(int i=0;i<30 && opening<Sting;i++) await frame();
        await frame();
        Check(home && opening==Sting && padArea!=default,"skip to start screen");
        var hotlap=padArea;
        Stick(.2f); Check(padArea==hotlap,"stick drift moved focus");
        Stick(-.8f); var designer=padArea;
        Stick(-1); Check(designer!=hotlap && padArea==designer,"held stick moved more than once");
        Stick(0);
        Send(JoyButton.DpadDown);
        Check(padArea==hotlap,"D-pad return to Hotlap");
        Send(JoyButton.Start); await frame();
        Check(dialog==Dialog.Graphics,"open settings");
        Send(JoyButton.DpadRight); Send(JoyButton.DpadRight); Send(JoyButton.A); await frame();
        Check(mixOpen && dialog==Dialog.Graphics,"reach Mix desk from Settings");
        float volume=levels[1];
        Stick(.8f); Stick(0);
        Send(JoyButton.DpadLeft);
        Check(mixRow==1 && Math.Abs(levels[1]-(volume-.05f))<.001f,"left stick selects channel and D-pad adjusts");
        Send(JoyButton.DpadRight);
        Send(JoyButton.RightShoulder); Send(JoyButton.DpadRight); Send(JoyButton.A); await frame();
        Check(mixOpen && song==1 && mixDrag<0,"switch soundtrack from pad");
        Send(JoyButton.DpadDown); Send(JoyButton.A); await frame();
        Check(mixOpen && song==0,"select a live layer");
        Send(JoyButton.LeftShoulder); Send(JoyButton.DpadUp);
        Check(mixRow==0 && Math.Abs(levels[1]-volume)<.001f,"return to channels");
        await capture("Pad-Mix");
        Send(JoyButton.B); await frame();
        Check(!mixOpen && dialog==Dialog.Graphics,"B returns to settings");
        Send(JoyButton.B); await frame();
        Check(dialog==Dialog.None && padArea==hotlap,"back from settings");
        await capture("Pad-Home");
        Send(JoyButton.A); Send(JoyButton.A);
        Check(home && choosingHotlap && dialog==Dialog.Library,"gamepad opens circuit selection");
        Check(FrameScene=="Library","library has its own frame diagnostics");
        await frame();
        Send(JoyButton.B); await frame();
        Check(home && !choosingHotlap && padArea==hotlap,"back to Hotlap from library");
        Check(FrameScene=="Menu","Back restores menu frame diagnostics");
        Send(JoyButton.A); await frame();
        Send(JoyButton.A); Send(JoyButton.A);
        Check(dialog==Dialog.Setup && view!=View.Race,"stale button after screen change");
        await frame();
        var initial=carClass;
        Send(JoyButton.RightShoulder); Check(carClass!=initial,"next class");
        Send(JoyButton.LeftShoulder); Send(JoyButton.Y);
        Check(carClass==initial && !autopilot,"previous class and manual choice");
        Send(JoyButton.Y);
        var launch=padArea;
        int previousEngineer=EngineerSpeaker;
        Send(JoyButton.X); Send(JoyButton.A); await frame();
        Check(voiceList==VoiceList.Driver && dialog==Dialog.Setup,"voice shortcut ignores stale launch");
        Send(JoyButton.DpadRight); await frame();
        Send(JoyButton.DpadDown); Send(JoyButton.Y); Send(JoyButton.LeftShoulder);
        Send(JoyButton.B); Send(JoyButton.A); await frame();
        Check(voiceList==VoiceList.Closed && padArea==VoiceField(VoiceList.Engineer) &&
            EngineerSpeaker==previousEngineer && carClass==initial && autopilot,"cancel returns to engineer without changing setup");
        Send(JoyButton.A); await frame();
        Check(voiceList==VoiceList.Engineer,"reopen focused engineer");
        Send(JoyButton.DpadLeft); await frame();
        Send(JoyButton.A); Send(JoyButton.A); await frame();
        Check(voiceList==VoiceList.Closed && padArea==VoiceField(VoiceList.Driver) &&
            dialog==Dialog.Setup,"select returns to driver and ignores stale activation");
        padArea=launch;
        await capture("Pad-Garage");
        Send(JoyButton.DpadUp);
        for(int i=0;i<5 && padArea!=paintButton;i++) Send(JoyButton.DpadRight);
        Check(padArea==paintButton,"reach custom paint from launch");
        Send(JoyButton.A); Send(JoyButton.A); await frame();
        Check(EditingPaint,"open custom paint once");
        var oldPaint=(hue,saturation,brightness);
        Send(JoyButton.RightShoulder); Send(JoyButton.DpadLeft); Stick(.8f); Stick(0);
        Check(carClass==initial && hue!=oldPaint.hue && saturation<oldPaint.saturation &&
            brightness<oldPaint.brightness,"adjust paint without changing class");
        Check(garage.Colour(ClassId,channel)==new Garage(System.IO.Path.GetDirectoryName(configPath)!).Colour(ClassId,channel),
            "persist pad paint");
        await capture("Pad-Paint");
        Send(JoyButton.B); await frame();
        Check(!mixing && padArea==paintButton,"return to custom paint button");
        Send(JoyButton.DpadDown);
        Check(padArea==launch,"return to launch after painting");
        Send(JoyButton.A); await frame();
        Check(dialog==Dialog.StartWeather,"choose opening weather");
        Send(JoyButton.A); await frame();
        Check(dialog==Dialog.StartTyres,"review recommended tyres");
        Send(JoyButton.A); await frame();
        Check(dialog==Dialog.StartReview,"review the session before loading");
        Send(JoyButton.A); await frame();
        Check(view==View.Race && race.AutoDrive && !racePaused,"start AI hotlap");
        Send(JoyButton.RightShoulder);
        Check(ghostEnabled && GhostStatus().Phase==GhostPhase.Waiting && race.AutoDrive,"RB waits for a manual lap");
        await capture("Pad-Ghost");
        Send(JoyButton.RightShoulder);
        Send(JoyButton.Start); await frame();
        Check(racePaused,"pause on track");
        await capture("Pad-Pause");
        Send(JoyButton.DpadDown); Send(JoyButton.DpadDown); Send(JoyButton.A);
        Send(JoyButton.A); // Ignore a second press before the help screen draws.
        Check(pauseHelp && !controllerOpen && racePaused,"open driving controls from pause");
        AssignButton(1,JoyButton.LeftShoulder);
        Check(PadButtonName(padButtons[1])=="LB" && PadButtonName(padButtons[3])=="View / Back" &&
            PadButtonName(padButtons[4])=="RB",
            "Xbox labels follow the current bindings");
        await capture("Pad-DrivingControls");
        testPadInput=Vector3.Zero;
        Send(JoyButton.A); await frame();
        Check(controllerOpen && racePaused && dialog==Dialog.Graphics,"controller setup from driving controls");
        Send(JoyButton.B); await frame();
        Check(!controllerOpen && dialog==Dialog.None && pauseHelp && racePaused,"setup returns to driving controls");
        Send(JoyButton.B); await frame();
        Check(!pauseHelp && racePaused && !race.PitRequested,"help returns to timing without driving");
        await VerifyPausedWeather(frame,capture,b=>Send(b));
        testPadInput=null;
        AssignButton(1,JoyButton.X);
        Send(JoyButton.A); Check(!racePaused,"resume");
        AssignButton(2,JoyButton.DpadRight);
        Send(JoyButton.DpadRight); await frame();
        Send(JoyButton.DpadRight);
        Check(racePaused,"remapped Pause stole D-pad navigation");
        AssignButton(2,JoyButton.A);
        Send(JoyButton.A); await frame();
        Check(pitPanel && racePaused,"pit wall from pause");
        AssignButton(2,JoyButton.Start);
        Send(JoyButton.B); await frame();
        Check(!pitPanel && racePaused,"return from pit wall stays paused");
        GoHome(); await frame();
        Send(JoyButton.B); await frame();
        Check(!confirmExit && racePaused,"cancel return prompt");
        GoHome(); await frame();
        Send(JoyButton.DpadRight); Send(JoyButton.A); await frame();
        Check(home && !confirmExit && view!=View.Race,"confirm return to start");
        EnterStudio();
        GD.Print("Simulated gamepad menus passed · intro, settings, garage, hotlap, pause and return");
    }

    async Task VerifyPausedWeather(Func<Task> frame,Func<string,Task> capture,Action<JoyButton> send)
    {
        static void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException("Paused weather · "+reason);
        }
        async Task OpenWeather()
        {
            for(int i=0;i<3;i++) send(JoyButton.DpadDown);
            send(JoyButton.A);
            await frame();
            Check(weatherChoice==conditions && !CanRestartWeather(),"current weather cannot reset the session");
        }
        var dry=race;
        string dryKey=lineKey, dryRun=runId;
        await OpenWeather();
        send(JoyButton.LeftShoulder);
        await capture("Pad-Weather");
        Check(weatherChoice==3 && race.Wetness==0 && conditions==0,"preview changed the track");
        var currentLayout=layout;
        layout=new Layout {Pit=layout.Pit.Select(p=>p with {Grade=10}).ToArray()};
        Check(!CanRestartWeather(),"unsafe pit gradient should block the restart");
        layout=currentLayout;
        inRecovery=true;
        RestartWeather();
        inRecovery=false;
        send(JoyButton.B);
        await frame();
        Check(racePaused && weatherChoice<0 && race==dry && runId==dryRun && lineKey==dryKey,"cancel or recovery ended the run");
        foreach(bool down in new[]{true,false})
            _GuiInput(new InputEventMouseButton{Position=PauseWeatherButton.GetCenter(),ButtonIndex=MouseButton.Left,Pressed=down});
        _Input(new InputEventKey{Keycode=Key.Right,Pressed=true});
        Check(weatherChoice==1 && conditions==0,"mouse and keyboard preview");
        _Input(new InputEventKey{Keycode=Key.Escape,Pressed=true});
        await frame();
        Check(racePaused && weatherChoice<0 && race==dry,"keyboard cancellation");

        TyreContact rolling=new(0,0,0,0,60);
        Check(TrackAudio.SprayLevel(0,rolling)==0 && TrackAudio.SprayLevel(1,default)==0 &&
            TrackAudio.SprayLevel(.2f,rolling)<TrackAudio.SprayLevel(1,rolling) &&
            TrackAudio.SprayLevel(1,rolling with {Gravel=1})==0,"wet road audio");
        foreach(int next in new[]{1,2,3,0})
        {
            if(next is 2 or 0) SwitchDriver();
            if(next is 2 or 3) CameraMode(next==2?Chase.Director:Chase.Chase);
            var old=race;
            var oldTimes=sessionTimes;
            var oldAngle=angle;
            string oldId=runId;
            await OpenWeather();
            send(JoyButton.RightShoulder);
            await frame();
            Check(weatherChoice==next && CanRestartWeather(),"select "+Conditions[next]);
            send(JoyButton.DpadDown);
            if(next<=1) send(JoyButton.DpadRight);
            send(JoyButton.A);
            send(JoyButton.A); // A second press before redraw must not resume.
            await frame();
            Check(racePaused && weatherChoice<0 && old!=race && race.AutoDrive==old.AutoDrive &&
                angle==oldAngle && waitForNeutral,"restart and preserve driver "+next);
            float water=SurfaceWater[next];
            Check(race.Wetness==water && rainLevel==water && race.Compound==SuggestedCompound &&
                model.Compound==race.Compound && (water==0 ? race.TyreGripFactor==dry.TyreGripFactor :
                race.TyreGripFactor<dry.TyreGripFactor),"grip and tyres "+next);
            Check(drops?.Visible==(water>0) && !spray.Visible,"rain and spray "+next);
            Check(sessionTimes!=oldTimes && race.BestLap==0 &&
                lineKey==dryKey.Replace($"-{dry.Compound}-c",$"-{SuggestedCompound}-c")+(next==0?"":"-water"+(int)(100*water)),
                "separate session timing "+next);
            Check(runId!="" && runId!=oldId && (await telemetry!.Runs()).Any(run=>run.Id==oldId),"retain recorded run "+next);
        }
        GD.Print("Paused weather passed · preview, cancel, recovery, Xbox, driver, tyres, rain and run history");
    }

    void VerifyRadioLayout()
    {
        var saved=(transmission,captionSize);
        try
        {
            // Canvas expand maps a 960 × 600 window to 1280 × 800 logical pixels.
            foreach(var (w,h) in new[]{(1280,800),(1422,800),(1867,800),(1280,960)})
            foreach(bool clean in new[]{false,true})
            foreach(string message in new[]{"Copy.","Fastest lap so far · 1:18.568",
                "Turn 12 · The AI carried more mid-corner speed. Try a wider arc."})
            for(captionSize=0;captionSize<3;captionSize++)
            foreach(string buttons in new[]{"hidden","driver","pace"})
            {
                transmission=message;
                bool controls=buttons!="hidden";
                float y=h-(clean ? (controls?248:90) : 230);
                var box=RadioLayout(24,y,w,clean,buttons=="pace"?h-177:float.PositiveInfinity);
                // The tower ends at 380 and the marshal flag immediately below it at 446.
                // Pace orders sit higher than the takeover and finish buttons.
                float bottom=buttons switch { "pace"=>h-177, "driver"=>h-163, _=>h };
                if(box.Position.X!=24 || box.End.X>w*.4f || box.Position.Y<(clean?156:446)+8 ||
                    box.End.Y>bottom-8 || box.Size.Y<38+radioLines.Count*CaptionPixels ||
                    string.Join(" ",radioLines)!=message ||
                    radioLines.Any(line=>Measure(line,CaptionPixels,bold)>box.Size.X-26))
                    throw new InvalidOperationException($"Radio layout · {w}×{h} · clean {clean} · {buttons} · {CaptionPixels}px · {box} · {message}");
            }
        }
        finally { (transmission,captionSize)=saved; }
        GD.Print("Radio layout passed · left alignment, timing, controls and full captions");
    }

    void VerifyPadInput()
    {
        if(!isolated) throw new InvalidOperationException("Controller test requires an isolated profile");
        void Check(bool success,string reason)
        {
            if (!success) throw new InvalidOperationException("Controller · "+reason);
        }
        StartSession();
        VerifyRadioLayout();
        selectedPad=-1;
        padSlot=0;
        padGuid="";
        ConnectPad([new(2,"unmapped",false),new(3,"xbox-bluetooth",true)]);
        Check(selectedPad==3 && padSlot==1,"prefer the mapped pad over an unknown device");
        usingPad=false;
        Check(DrivingHint("Pause",2,112,"Pause   Esc")=="Pause   Esc","keyboard hints before pad input");
        var notice=LiveNoticeArea(900);
        Check(notice.Position.Y>152 && notice.Position.X>322 && notice.End.X<Size.X-261,
            "live notices cover the tower, start lights or map");
        var caption=new Rect2(24,Size.Y-261,Size.X-276,76);
        var badge=AboveOverlay(new(Size.X/2-88,Size.Y-225,176,30),caption);
        Check(badge.End.Y<=caption.Position.Y-8,"ghost badge covers long radio caption");
        multiplier=8;
        float steer=0, gas=0, brake=0;
        void Poll(float stick, float left, float right)
        {
            steer=gas=brake=0;
            DriveWithPad(CalibratedValues(stick,new(left,right)),ref steer,ref gas,ref brake);
        }
        void Press(Key code)
        {
            using var e=new InputEventKey{Keycode=code,Pressed=true};
            _Input(e);
        }
        void Send(int id,JoyButton button,bool release=true)
        {
            using var e=new InputEventJoypadButton { Device=id, Pressed=true, ButtonIndex=button };
            HandlePad(e);
            if(release) { e.Pressed=false; HandlePad(e); }
        }
        Poll(.95f,0,0);
        Check(race.AutoDrive && multiplier==8,"held input took over before neutral");
        SetTune(2,2,2,false);
        Poll(0,0,.12f); Poll(0,0,.8f);
        Check(race.AutoDrive && multiplier==8 && !padArmed,"soft curve disguised a held trigger");
        SetTune(2,2,.5f,false);
        SetTune(2,1,.55f,false);
        Poll(0,0,0); Poll(0,0,.08f);
        Check(race.AutoDrive && padArmed,"sensitive curve turned drift into a takeover");
        SetTune(2,1,1,false);
        SetTune(2,2,1,false);
        CameraMode(Chase.Director);
        for (int i=0;i<60;i++) Poll(.11f,.016f,.03f);
        Check(race.AutoDrive && multiplier==8 && !usingPad && angle==Chase.Director,"small drift interrupted TV or changed hints");
        Poll(-.6f,0,.8f);
        Check(!race.AutoDrive && race.GamepadDriving && multiplier==1 && steer<-.4f && gas>.7f && brake==0 &&
            angle==Chase.Chase,"deliberate axis handoff leaves TV for Chase");
        Check(usingPad && DrivingHint("Pause",2,112)=="Pause   Menu" && DrivingHint("AI drive",3,116)=="AI drive   View",
            "axis takeover did not show Xbox hints");
        Send(2,JoyButton.RightShoulder);
        Check(!ghostEnabled,"another pad enabled the ghost");
        Send(3,JoyButton.RightShoulder,release:false);
        Send(3,JoyButton.RightShoulder);
        Check(ghostEnabled && ghostCar is {Visible:false} && !race.AutoDrive && !racePaused && !race.PitRequested,
            "RB should prepare the ghost without interrupting manual control");
        Send(3,JoyButton.RightShoulder);
        Check(!ghostEnabled && ghostCar==null,"RB should disable the ghost");
        AssignButton(2,JoyButton.X);
        Check(padButtons[1]==JoyButton.Start && padButtons[2]==JoyButton.X,"button collision");
        Check(DrivingHint("Pause",2,112)=="Pause   X" && DrivingHint("Box",1,104)=="Box   Menu",
            "live HUD hints did not follow swapped buttons");
        Send(2,JoyButton.X);
        Check(!racePaused,"another pad paused the race");
        Send(3,JoyButton.X);
        Check(racePaused,"remapped pause ignored");
        Send(3,JoyButton.RightShoulder);
        Check(racePaused && !ghostEnabled,"paused menu leaked the ghost shortcut");
        Send(3,JoyButton.X);
        Press(Key.F9);
        Poll(-.6f,0,.8f);
        Check(deskOpen && deskTab==0 && !racePaused && steer<-.4f && gas>.7f,"live log interrupted manual input");
        Press(Key.F7);
        Poll(.7f,.9f,0);
        Check(deskOpen && deskTab==1 && steer>.5f && brake>.8f && gas==0,"flag guide interrupted braking");
        var cameraBefore=angle;
        Send(3,JoyButton.Y); Send(3,JoyButton.Back); Send(3,JoyButton.RightShoulder);
        Check(!race.AutoDrive && angle==cameraBefore && !ghostEnabled,"panel leaked camera, driver or ghost shortcut");
        Send(3,JoyButton.X);
        Check(racePaused && !deskOpen,"pause unavailable in the flag guide");
        Press(Key.F9);
        Send(3,JoyButton.X);
        Check(racePaused && !deskOpen,"closing a paused log resumed the car");
        Send(3,JoyButton.X);
        Poll(.7f,.9f,0);
        Check(!racePaused && steer>.5f && brake>.8f,"resume dropped held manual controls");
        Send(3,JoyButton.Back,release:false);
        Send(3,JoyButton.Back);
        Check(!racePaused && race.AutoDrive && !race.GamepadDriving,"remapped resume and AI handoff");
        Poll(-.6f,0,.8f);
        Check(race.AutoDrive,"held trigger took control back from the AI");
        AssignButton(4,JoyButton.Back);
        Send(3,JoyButton.Back);
        Check(race.AutoDrive && ghostEnabled && padButtons[3]==JoyButton.RightShoulder,"swap driver and ghost");
        Send(3,JoyButton.Back);
        AssignButton(4,JoyButton.RightShoulder);
        Check(race.AutoDrive && !ghostEnabled && padButtons[3]==JoyButton.Back,"restore driver and ghost");
        Poll(0,0,0);
        RestartSession();
        FastForward(); FastForward(); FastForward();
        for(int i=0;i<60;i++) Poll(0,0,1);
        Check(race.AutoDrive && multiplier==8,"held trigger crossed into a restarted session");
        Poll(0,0,0); Press(Key.Escape); Press(Key.Escape); Poll(0,0,1);
        Check(!racePaused && race.AutoDrive && multiplier==8,"held trigger took over on resume");
        Poll(0,0,0); Press(Key.R); Poll(0,0,1);
        Check(race.AutoDrive && multiplier==8,"pit reset carried over the takeover latch");
        Poll(0,0,0); Press(Key.F9); Poll(.8f,0,1); Press(Key.Escape); Poll(.8f,0,1);
        Check(!deskOpen && !racePaused && race.AutoDrive && multiplier==8,"spectator input escaped the live log");
        Poll(0,0,0); Poll(.8f,0,1);
        Check(!race.AutoDrive && multiplier==1 && steer>.7f && gas>.99f,"first manual frame after 8x restart");
        Poll(0,0,0); Press(Key.Tab); Poll(.8f,0,1);
        Check(race.AutoDrive,"keyboard handback rearmed a held pedal");
        Check(!ValidCalibration(new(.2f,.4f),new(.25f,.99f)) &&
            ValidCalibration(new(.1f,.2f),new(.9f,.93f)),"calibration bounds");
        triggerRest=new(.1f,.2f); triggerFull=new(.9f,.93f);
        Poll(0,.1f,.2f);
        Poll(0,.9f,.2f);
        Check(!race.AutoDrive && brake>.99f,"calibrated brake did not reach full travel");
        SetTune(2,1,.55f,false);
        SetTune(2,2,.5f,false);
        PadConnection(2,false);
        Check(!racePaused,"unrelated disconnect");
        PadConnection(3,false);
        Check(racePaused && selectedPad==-1,"manual driving was not paused on disconnect");
        ConnectPad([new(2,"unmapped",false),new(4,"other",true)],4);
        Check(selectedPad==-1,"a different controller claimed the old Bluetooth slot");
        ConnectPad([new(5,"xbox-bluetooth",true),new(2,"unmapped",false)],5);
        Check(selectedPad==5 && padSlot==0 && racePaused,"Bluetooth reconnect with a different slot and ID");
        Send(5,JoyButton.X);
        Poll(.95f,.9f,.93f);
        Check(!racePaused && steer==0 && gas==0 && brake==0,"held controls on reconnect");
        // Seven percent calibrated RT travel looks neutral to the takeover
        // latch but a quick curve turns it into nearly a quarter throttle.
        float residual=float.Lerp(triggerRest.Y,triggerFull.Y,.07f);
        Check(PadValues(0,new(.1f,residual)).Z>.24f,"sensitive trigger fixture");
        Poll(0,.1f,residual); Poll(0,.1f,residual);
        Check(waitForNeutral && gas==0,"amplified drift released the manual reconnect guard");
        Poll(0,.1f,.2f);
        Check(!waitForNeutral && gas==0,"released triggers did not clear the reconnect guard");
        Poll(-.6f,.1f,.93f);
        Check(steer<-.4f && gas>.99f && brake==0,"calibration lost on reconnect");
        SetTune(2,1,1,false);
        SetTune(2,2,1,false);
        Press(Key.F6);
        Check(mixOpen && racePaused && resumeMix,"mixer did not pause the live manual car");
        PadConnection(5,false); Press(Key.Escape);
        Check(!mixOpen && racePaused && selectedPad==-1 && !resumeMix,"mixer undid the disconnect pause");
        SelectPad(-1,new(-1,"",false));
        ConnectPad([new(3,"xbox-bluetooth",true)],3);
        Check(selectedPad==-1,"Bluetooth reconnect ignored keyboard-only selection");
        PadDevice[] pair=[new(7,"same-model",true),new(8,"same-model",true)];
        ChoosePad(pair,0);
        stickDead=.21f;
        CalibratePad(new(.12f,.1f)); CalibratePad(new(.88f,.9f));
        Check(waitForNeutral && PadValues(.2f,new(.12f,.1f))==Vector3.Zero &&
            PadValues(1,new(.88f,.9f))==Vector3.One,"first pad endpoints");
        foreach (float curve in new[]{.5f,1f,2f})
        {
            float previous=0;
            for (int step=0;step<=100;step++)
            {
                float output=ShapeInput(step*.01f,.45f,.55f,curve);
                Check(output>=previous && output<=1,"monotone response curve");
                previous=output;
            }
            Check(previous==1 && ShapeInput(0,.45f,.55f,curve)==0,"response curve endpoints");
        }
        SetTune(0,2,2);
        SetTune(1,0,.1f); SetTune(1,1,.9f); SetTune(1,2,.5f);
        SetTune(2,0,0); SetTune(2,1,.55f);
        var mid=CalibratedValues(-.605f,new(.5f,.5f));
        Check(mid.IsEqualApprox(new(-.605f,.5f,.5f)) &&
            PadValues(mid).IsEqualApprox(new(-.25f,MathF.Sqrt(.5f),.5f/.55f)),
            "independent calibrated steering, brake and throttle");
        ChoosePad(pair,1);
        Check(stickDead==.14f && triggerRest==Vector2.Zero && triggerFull==Vector2.One,
            "second pad inherited the first pad's calibration");
        Check(TuneValue(0,2)==1 && TuneValue(1,0)==.04f && TuneValue(2,1)==1,
            "second pad inherited first pad's response");
        stickDead=.08f;
        CalibratePad(new(.05f,0)); CalibratePad(new(.95f,1));
        CalibratePad(new(.05f,0)); CalibratePad(new(.06f,.8f));
        Check(triggerFull==new Vector2(.95f,1),"failed calibration changed saved values");
        ChoosePad(pair,-1);
        ChoosePad(pair,0);
        Check(stickDead==.21f && triggerRest==new Vector2(.12f,.1f) &&
            triggerFull==new Vector2(.88f,.9f),"restoring the first pad after keyboard-only");
        Check(TuneValue(0,2)==2 && TuneValue(1,0)==.1f && TuneValue(1,1)==.9f &&
            TuneValue(1,2)==.5f && TuneValue(2,0)==0 && TuneValue(2,1)==.55f,
            "independent response settings after reload");
        ResetAxis(1);
        Check(TuneValue(1,0)==.04f && TuneValue(1,1)==1 && TuneValue(1,2)==1 &&
            TuneValue(0,2)==2 && TuneValue(2,1)==.55f && triggerFull==new Vector2(.88f,.9f),
            "reset brake only, preserving calibration");
        ChoosePad(pair,1);
        Check(stickDead==.08f && triggerRest==new Vector2(.05f,0) &&
            triggerFull==new Vector2(.95f,1),"restoring the second pad");
        // Start with fresh in-memory defaults, then read the same isolated
        // profile through the launch path without subscribing a second time.
        SetTune(2,2,.8f);
        selectedPad=calibrationIndex=-1;
        padSlot=0; padGuid="";
        DefaultTune.CopyTo(padTune,0);
        DefaultButtons.CopyTo(padButtons,0);
        triggerRest=Vector2.Zero; triggerFull=Vector2.One;
        LoadControllerProfile([new(6,"other",true),pair[0],pair[1]]);
        Check(selectedPad==8 && padSlot==2 && calibrationIndex==1 &&
            stickDead==.08f && TuneValue(2,2)==.8f &&
            triggerRest==new Vector2(.05f,0) && triggerFull==new Vector2(.95f,1) &&
            padButtons[1]==JoyButton.Start && padButtons[2]==JoyButton.X,
            "startup lost selected pad, tuning, trigger calibration or swapped buttons");
        PadConnection(8,false);
        ConnectPad([pair[0]]);
        Check(selectedPad==-1,"missing second pad claimed the first controller");
        ConnectPad([new(6,"other",true),pair[0],pair[1]],8);
        Check(selectedPad==8 && padSlot==2 && stickDead==.08f,"second pad after unrelated device reorder");
        ChoosePad(pair,-1);
        Press(Key.F10); Press(Key.Escape);
        Check(dialog==Dialog.None && racePaused,"keyboard settings resumed a disconnected manual car");
        // A pre-Ghost profile already using RB must retain all four bindings.
        using(var old=new ConfigFile())
        {
            Check(old.Load(PadConfig)==Error.Ok,"load legacy button fixture");
            old.SetValue("pad","button0",(int)JoyButton.RightShoulder);
            old.EraseSectionKey("pad","button4");
            old.EraseSectionKey("pad","button5");
            Check(old.Save(PadConfig)==Error.Ok,"save legacy button fixture");
        }
        LoadControllerProfile(pair);
        Check(padButtons.SequenceEqual(new[]{JoyButton.RightShoulder,JoyButton.Start,JoyButton.X,JoyButton.Back,JoyButton.Y,JoyButton.LeftShoulder}),
            "legacy RB camera must leave its free Y button for the ghost");
        EndSession();
        GD.Print("Simulated controller handoff and disconnect passed · Bluetooth reorder, neutral and calibration");
    }
}

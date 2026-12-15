using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    bool recordRace,recordIncident;
    bool showingLineup;
    float captureLeft;
    // Prime the real AI with two laps. Capture a timed Eau Rouge climb and the
    // tracking cameras on Kemmel. This never writes to the player's profile.
    void StartRecording()
    {
        if(recordIncident)
        {
            Switch(examples[0].Copy());
            garage.SelectPattern(0,1);
            carClass=CarClass.Formula;
            femaleDriver=true;
            StartSession();
            SetBroadcast(1);
            for(int i=0;i<120*380 && race.Lap<2;i++) race.Step(StepTime,0,0,0);
            SyncCapture();
            return;
        }
        Switch(examples.Single(c=>c.Name=="Spa-Francorchamps").Copy());
        garage.SelectVariant(1,1);
        garage.SelectPattern(1,3);
        carClass=CarClass.GT;
        StartSession();
        float target=knotDistance[3]-layout.StartDistance-68;
        for(int i=0;i<120*690;i++)
        {
            race.Step(StepTime,0,0,0);
            LeaveMarks();
            if(race.Lap>=3 && race.Progress>=target && race.Progress<layout.Length*.5f) break;
        }
        WriteRecords();
        SyncCapture();
    }

    void SyncCapture()
    {
        recordedGates=race.SplitCount;
        mistakes=race.DriverMistakes;
        phaseBefore=race.Phase;
        radioTime=0;
        UpdateVehicle(0); FollowCar(0);
        controlsTime=0;
    }

    // Generate the README grid from nine actual in-world renders. Show the
    // current bodywork, glass, helmets and garage palettes on every refresh.
    async Task CaptureLineup()
    {
        showingLineup=true;
        using var grid=Image.CreateEmpty(1536,960,false,Image.Format.Rgba8);
        float d=layout.StartDistance-35;
        var spot=OnLap(d);
        var forward=System.Numerics.Vector2.Normalize(OnLap(d+2)-OnLap(d-2));
        var car=new RaceCar();
        AddChild(car);
        PlaceCar(car,spot,forward);
        int[] paints=[0,5,4,3,2,1,0,2,4];
        for(int i=0;i<9;i++)
        {
            int kind=i/3,variant=i%3,paint=paints[i];
            car.SetDriver(i%2==1);
            car.Setup((CarClass)kind,variant);
            Color Paint(int c)=>new(garage.Colour(kind,variant,paint,c));
            car.SetLivery(paint,Paint(0),Paint(1),Paint(2));
            var aim=car.Position+Vector3.Up*(kind==2?1.27f:.57f);
            var arm=forward*.78f+SurfaceMap.Right(forward)*.65f;
            camera.SetPerspective(29,.08f,3000);
            camera.LookAtFromPosition(aim+World(arm,kind==2?.38f:.44f)*(kind==2?11.2f:8.7f),aim);
            QueueRedraw();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);
            using var picture=GetViewport().GetTexture().GetImage();
            picture.Convert(Image.Format.Rgba8);
            picture.Resize(512,320,Image.Interpolation.Lanczos);
            grid.BlitRect(picture,new Rect2I(0,0,512,320),new Vector2I(variant*512,kind*320));
        }
        car.Hide();car.QueueFree();
        showingLineup=false;
        UpdateCamera();
        QueueRedraw();
        if(grid.SavePng(ProjectSettings.GlobalizePath("res://Builds/Lineup.png"))!=Error.Ok)
            throw new InvalidOperationException("Garage lineup capture failed");
    }

    void TickCapture(float dt)
    {
        captureLeft-=dt;
        if(recordRace)
        {
            controlsTime=0;
            if(recordIncident)
            {
                if(race.LapTime>=5 && race.LapTime<5.5f && race.AutoDrive) SwitchDriver();
                if(race.LapTime>=8.25f && !race.AutoDrive) SwitchDriver();
            }
            else if (captureLeft<11.96f && angle!=Chase.Director)
            {
                SetBroadcast(1);
                CameraMode(Chase.Director);
            }
        }
        if(captureLeft<=0)
        {
            muted=true;
            if(recordRace) sound.Stop();
        }
    }

    // Only runs on explicit --smoke or --gallery, in a separate throwaway storage directory.
    async void Verify()
    {
        try
        {
            async Task Frame()
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            async Task Capture(string name)
            {
                QueueRedraw();
                await Frame();
                // FramePostDraw can be suspended indefinitely when a window is covered.
                RenderingServer.ForceDraw(false);
                using Image image=GetViewport().GetTexture().GetImage();
                var result=image.SavePng(ProjectSettings.GlobalizePath("res://Builds/"+name+".png"));
                if (result!=Error.Ok) throw new Exception(result.ToString());
                GD.Print($"Captured {name}");
            }
            void Check(bool success,string label)
            {
                if (!success) throw new InvalidOperationException(label);
            }
            void Mouse(Vector2 pos, bool down, bool twice=false) => _GuiInput(new InputEventMouseButton
                { Position=pos, ButtonIndex=MouseButton.Left, Pressed=down, DoubleClick=twice });
            void Click(Vector2 pos,bool twice=false) { Mouse(pos,true,twice); Mouse(pos,false); }
            void Move(Vector2 pos) => _GuiInput(new InputEventMouseMotion { Position=pos });
            await Frame();
            if (OS.GetCmdlineUserArgs().Contains("--close-probe"))
            {
                StartSession();
                for(int i=0;i<75;i++) TickSession(.1);
                await ToSignal(GetTree().CreateTimer(.28),SceneTreeTimer.SignalName.Timeout);
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                GetWindow().PropagateNotification((int)NotificationWMCloseRequest);
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--gallery"))
            {
                Welcome(true);
                Check(music.Stream!=null && Math.Abs(music.Stream.GetLength()-Sting)<.05,"theme duration");
                async Task Scene(float t,string name)
                {
                    while (opening<t) await Frame();
                    await Capture(name);
                }
                await Scene(1.37f,"Intro-Design");
                await Scene(3.30f,"Intro-Livery");
                await Scene(5.43f,"Intro-Grid");
                await Scene(6.11f,"Intro-Pass");
                await Scene(7.18f,"Intro-Chase");
                await Scene(8.03f,"Intro-Truck");
                await Scene(9.59f,"Intro");
                while(opening<Sting || orbitTime<.8f) await Frame();
                await Capture("Start"); EnterStudio();
                await Capture("Designer");
                await CaptureLineup();
                Open(Dialog.Library); await Capture("Library");
                Open(Dialog.Themes); await Capture("Themes");
                Open(Dialog.None);
                ToggleGuide();
                ApplyPalette(1); await Capture("Papaya");
                ToggleGuide(); ApplyPalette(0);
                Open(Dialog.None);
                SetView(View.Orbit); await Capture("Overview");
                SetView(View.Lap); paused=true;
                lapDistance=440; UpdateCamera(); await Capture("Lap");
                SetView(View.Plan);
                PrepareRace(); await Capture("Setup");
                inspectDriver=true; showroomYaw=.34f; showroomPitch=.42f;
                femaleDriver=true; previewCar!.SetDriver(true); AimShowroom();
                await Capture("Driver");
                inspectDriver=false; showroomYaw=.85f; showroomPitch=.4f;
                garage.SelectVariant(2,1); garage.SelectPattern(2,2);
                ShowCar(CarClass.Truck);await Capture("Truck");
                garage.SelectVariant(1,1); garage.SelectPattern(1,3);
                ShowCar(CarClass.GT);await Capture("GT");
                inspectDriver=true; showroomYaw=.34f; showroomPitch=.11f; AimShowroom();
                await Capture("Driver-GT");
                femaleDriver=false; inspectDriver=false; showroomYaw=.85f; showroomPitch=.4f; AimShowroom();
                mixing=true; channel=2; SyncPaint(); QueueRedraw(); await Capture("Mix");
                mixing=false;
                ShowCar(CarClass.Formula); StartSession();
                await Capture("Box");
                Desk(1); await Capture("Flags"); Desk(1);
                void Simulate(int limit,Func<bool> done)
                {
                    for(int i=0;i<limit && !done();i++)
                    {
                        var oldPosition=race.Position;
                        race.Step(StepTime,0,0,0);
                        ControlStep(oldPosition);
                        if(race.SplitCount!=recordedGates) RecordSplit();
                        LeaveMarks();
                    }
                    WriteRecords();
                    SyncCapture();
                }
                Simulate(120*275,()=>race.Lap==1 && race.Sector==2 && race.SectorTime>3);
                Check(race.BestLap==0 && race.LatestSectors[0]>0 && race.SectorTime>0,"practice splits before a timed lap");
                controlsTime=0;
                await Capture("Live-split");
                Simulate(120*405,()=>race.Lap>=3);
                Check(race.BestLap>0 && times.Best[0]>0 && race.Learned>0,"timed hotlap, splits and adaptive driver");
                Simulate(120*8,()=>false);
                GD.Print($"Flying lap in {TimeLabel(race.BestLap)}, tyre marks {rubber.Multimesh.VisibleInstanceCount}");
                for(int j=0;j<22;j++) await Frame();
                var begin=Time.GetTicksUsec();
                for(int j=0;j<120;j++)
                {
                    if(!DisplayServer.WindowCanDraw()) RenderingServer.ForceDraw(false);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                GD.Print($"Chase scene over 120 frames {120000000.0/(Time.GetTicksUsec()-begin):F1} FPS");
                PauseRace(true); await Frame(); PauseRace(false);
                controlsTime=0;
                await Capture("Hotlap");
                playtest?.Write("marker","Live G and timing check · "+DrivingContext());
                Desk(0); await Capture("Session-log"); Desk(0);
                CameraMode(Chase.Aerial); await Capture("Aerial");
                CameraMode(Chase.Circuit); await Capture("Circuit");
                CameraMode(Chase.Director); await Capture("TV");
                for(int i=0;i<4;i++)
                {
                    Simulate(120*3,()=>false);
                    await Capture("TV-angle-"+i);
                }
                EndSession();
                PrepareRace(); StartSession();
                Check(times.Best[0]>0 && race.Learned>0,"reload driver learning and record");
                EndSession();
                Switch(examples[3].Copy()); ApplyPalette(2); await Capture("Eifel-GP");
                Switch(examples[4].Copy()); ApplyPalette(3); await Capture("Spa");
                selected=4;
                ToggleElevation(); await Capture("Elevation"); ToggleElevation();
                PrepareRace(); ShowCar(CarClass.GT); StartSession(); CameraMode(Chase.Chase);
                Simulate(120*60,()=>race.Progress>=knotDistance[3]-layout.StartDistance-37 && race.Phase=="OUT LAP" && race.Progress<layout.Length*.5f);
                controlsTime=0;
                await Capture("Spa-drive");
                for (int i=0;i<4;i++)
                {
                    SetBroadcast(i); controlsTime=3;
                    await Capture("Broadcast-"+i);
                }
                SetBroadcast(2); EndSession();
                Switch(examples[5].Copy()); ApplyPalette(0); await Capture("Zolder");
                Switch(examples[0].Copy()); ApplyPalette(0); await Frame();
            }
            Check(track.Closed && !layout.Intersects && layout.Pit.Length>0,"initial layout");
            Welcome(true);
            Check(music.Playing && music.Stream!=null && Math.Abs(music.Stream.GetLength()-Sting)<.05,"intro and soundtrack");
            Skip();
            Check(opening==Sting && film==null && !music.Playing,"skip intro and restore original scene");
            EnterStudio();
            muted=true;
            Welcome(true);
            Check(!music.Playing,"intro respects mute");
            Skip();
            muted=false;
            EnterStudio();
            PrepareRace(); await Frame();
            Vector2 origin=(Size-new Vector2(1030,690))/2+new Vector2(30,0);
            Click(origin+new Vector2(850,39)); await Frame();
            Check(femaleDriver && inspectDriver && previewCar!.DriverHead.IsFinite(),"driver selection");
            Click(origin+new Vector2(724,39)); await Frame();
            Check(!femaleDriver,"switch driver appearance");
            Click(origin+new Vector2(431,438)); await Frame();
            Click(origin+new Vector2(266,116)); await Frame();
            Click(origin+new Vector2(478,527)); await Frame();
            Click(origin+new Vector2(775,400)); await Frame();
            Check(carClass==CarClass.GT && Variant==2 && Pattern==1,"garage model and pattern");
            Click(origin+new Vector2(899,495)); await Frame();
            Click(origin+new Vector2(935,547)); await Frame();
            Check(channel==2 && mixing,"open paint mixer");
            var sample=toneArea.GetCenter();
            Mouse(sample,true); Move(sample+new Vector2(30,20)); Mouse(sample,false);
            var custom=garage.Colour(1,2);
            Check(custom==new Garage(System.IO.Path.GetDirectoryName(configPath)!).Colour(1,2),"persist paint");
            Click(origin+new Vector2(917,358)); await Frame();
            Check(custom!=garage.Colour(1,2),"reset paint");
            ShowCar(CarClass.Formula);
            StartSession();
            Check(race.AutoDrive && race.Phase=="PIT BOX","automatic pit launch");
            TickSession(.1); RaceInput(new InputEventKey{Keycode=Key.Space});
            Check(!race.AutoDrive,"brake takeover");
            SwitchDriver(); for (int i=0;i<60;i++) TickSession(.1);
            Check(race.Speed>0,"AI drive");
            CameraMode(Chase.Chase);
            int filter=broadcast;
            for(int i=0;i<4;i++)
            {
                RaceInput(new InputEventKey{Keycode=Key.C});
                RaceInput(new InputEventKey{Keycode=Key.V});
                TickSession(.1);
                Check(camera.GlobalTransform.IsFinite(),"finite camera");
            }
            Check(angle==Chase.Chase && broadcast==filter,"camera and broadcast cycle");
            Check(!menuTrack.Playing,"menu music stops during lap");
            Desk(0); await Frame();
            Check(deskOpen && filtered.Any(e=>e.Kind=="radio"),"radio in live session log");
            Desk(0);
            if(OS.GetCmdlineUserArgs().Contains("--tyre-probe")) await VerifyTyreAudio();
            _Input(new InputEventKey { Keycode=Key.F8, Pressed=true });
            multiplier=8;
            for (int i=0;i<600 && race.Lap<3;i++) TickSession(.1);
            Check(race.Lap>=3 && race.BestLap>0,"timed lap through the gameplay loop");
            Box();
            for (int i=0;i<300 && race.Phase!="SERVICE";i++) TickSession(.1);
            Check(race.Phase=="SERVICE","pit service through the gameplay loop");
            Check(details.Boards.Length>0,"braking boards placed");
            var board=details.Boards[0];
            Check(details.StrikeBoard(board.Position-board.Forward*3,board.Position,board.Forward,1,2,31)==board.Metres
                && details.BoardDown(0),"board collision");
            details.UpdateEquipment(.1f,0,false,"striped");
            details.ResetEquipment();
            Check(!details.BoardDown(0),"board restoration");
            RecoverCar();
            SwitchDriver();
            for(int i=0;i<400 && race.Damage==0;i++)
            {
                var previous=race.Position;
                race.Step(StepTime,-layout.PitSide*.5f,1,0);
                ControlStep(previous);
                UpdateVehicle(StepTime);
            }
            Check(race.Damage>0 && model.DetachedPartCount>0 && race.Flag==TrackFlag.DoubleYellow,"panels detach on impact");
            model.TickDebris(.1f);
            RecoverCar();
            Check(model.DetachedPartCount==0 && race.Damage==0,"restored panels");
            EndSession();
            await Frame();
            var point=track.Points[2];
            selected=2; ToggleElevation(); await Frame();
            var dot=new Vector2(117+(MapWidth-168)*knotDistance[2]/layout.Length,
                Size.Y-Footer-98-67*(point.Elevation-graphLow)/(graphHigh-graphLow));
            Mouse(dot,true); Move(dot-new Vector2(0,14)); Mouse(dot,false);
            Check(track.Points[2].Elevation>point.Elevation && Math.Abs(world.HeightAt(apex[2])-track.Points[2].Elevation)<.1f,"elevation graph drag");
            Undo(); Check(track.Points[2].Elevation==point.Elevation,"undo elevation");
            ToggleElevation();
            await Frame();
            Vector2 start=Project(apex[2]);
            Mouse(start,true);
            Move(start+new Vector2(18,9));
            Move(start+new Vector2(24,6));
            await Frame();
            Mouse(start+new Vector2(24,6),false);
            Check(track.Points[2]!=point,"drag");
            Undo(); Check(track.Points[2]==point,"undo grouped drag");
            Undo(true); Check(track.Points[2]!=point,"redo");
            Undo();
            await Frame();
            Click(new Vector2(Size.X-34,Header+258));
            Check(!track.AutoKerbs,"toggle kerbs");
            SetKerb(2,KerbMode.Both);
            Check(layout.Road.Any(s => s.LeftKerb && s.RightKerb),"manual kerbs");
            Switch(new Circuit());
            await Frame();
            foreach (var p in new Vector2[]{new(250,220),new(720,235),new(730,525),new(275,533),new(250,220)}) Click(p);
            Check(track.Closed && !layout.Intersects && layout.Pit.Length>0,"draw and close");
            Click(Project(OnLap(layout.StartDistance)),true);
            Check(track.Points.Count==5,"double-click insert");
            Delete(selected); Check(track.Points.Count==4,"remove point");
            Open(Dialog.Save); nameBox.Text="Editor test"; Save();
            Check(store.Load("Editor test")?.Points.Count==4 && store.LoadSession()?.Closed==true,"save and reopen");
            SetView(View.Orbit); SetView(View.Lap);
            Check(view==View.Lap,"lap");
            await Frame();
            Check(lapDistance>0,"playback");
            SetView(View.Plan);
            muted=true;
            for(int i=0;i<6;i++) await Frame();

            var logPath=playtest?.FilePath ?? throw new InvalidOperationException("No playtest log");
            var testProfile=System.IO.Path.GetDirectoryName(configPath)!;
            Check(isolated && System.IO.Path.GetFileName(testProfile).StartsWith("TrackLab-test-",StringComparison.Ordinal)
                && System.IO.Path.GetDirectoryName(logPath)==System.IO.Path.Combine(testProfile,"runs")
                && System.IO.File.Exists(logPath),"isolated playtest log");
            GD.Print("TRACKLAB_RUN_LOG="+logPath);
            var args=OS.GetCmdlineUserArgs();
            bool probe=args.Contains("--smoke") && !args.Contains("--gallery") && args.Contains("--log-probe");
            const string testWarning="TrackLab diagnostic probe warning";
            const string testError="TrackLab diagnostic probe managed exception";
            if (probe)
            {
                GD.PushWarning(testWarning);
                try { throw new InvalidOperationException(testError); }
                catch (InvalidOperationException error) { diagnostics!.ReportException(error); }
                await Frame();
            }

            // Read while the real game logger still owns its open write handle.
            var entries=new System.Collections.Generic.List<(string Kind,string Message)>();
            using (var reader=new System.IO.StreamReader(System.IO.File.Open(logPath,System.IO.FileMode.Open,
                System.IO.FileAccess.Read,System.IO.FileShare.ReadWrite)))
            {
                while (reader.ReadLine() is string line)
                {
                    using var document=System.Text.Json.JsonDocument.Parse(line);
                    var entry=document.RootElement;
                    entries.Add((entry.GetProperty("kind").GetString()!,entry.GetProperty("message").GetString()!));
                }
            }
            bool Logged(string kind,string text) => entries.Any(e=>e.Kind==kind && e.Message.Contains(text,StringComparison.Ordinal));
            Check(Logged("startup",BuildInfo.Id),"logged launch build");
            Check(Logged("session","layout="),"logged hotlap");
            Check(Logged("camera","camera=Aerial"),"logged camera selection");
            Check(Logged("driver","driver=manual"),"logged driver takeover");
            Check(Logged("marker","camera=Chase"),"logged F8 marker in driving context");
            Check(Logged("sector","S2") && Logged("tyres","scrub="),"live splits and tyre feedback logged");
            Check(Logged("impact","parts=") && Logged("driver-error","offsetM="),"logged impact and driver corrections");
            Check(Logged("radio","Box this lap") && Logged("radio","Coming in") && Logged("flag","Green")
                && Logged("marker","peakG="),"radio, flags and G readings");
            Check(Logged("lap","Lap 2 · valid") && Logged("lap","splits ") && Logged("pit","phase=SERVICE"),
                "playtest log includes timed crossing, sector times and service");
            if (probe)
            {
                Check(Logged("warning",testWarning),"logged Godot warning probe");
                Check(Logged("error",testError),"logged managed exception probe");
            }
            GD.Print("TrackLab editor smoke test passed");
            GetTree().Quit();
        }
        catch (Exception ex) { GD.PushError(ex.ToString()); GetTree().Quit(1); }
    }
}

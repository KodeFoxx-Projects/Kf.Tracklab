using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    async Task VerifyLandscape(Action<bool,string> Check,Func<Task> Frame,Func<string,Task> Capture)
    {
        EnterStudio();
        var original=track;
        double delay=saveDelay;
        Open(Dialog.Library);
        await Frame();
        Activate(targets.Single(t=>t.Click==BlankCircuit));
        await Frame();
        Check(dialog==Dialog.Landscape && landDraft.Preset==LandPreset.Flat,"library terrain preview");
        PreviewLand(LandRecipe.Create(LandPreset.Lakeside,41));
        var first=landDraft;
        selectedPad=3;
        usingPad=true;
        await Frame();
        ulong start=Time.GetTicksUsec();
        for(int i=0;i<20;i++)
        {
            var last=landDraft;
            using var a=new InputEventJoypadButton {Device=3,Pressed=true,ButtonIndex=JoyButton.A};
            HandlePad(a);
            a.Pressed=false;
            HandlePad(a);
            Check(last.Seed!=landDraft.Seed && last==landDraft with {Seed=last.Seed},"seed only, press "+i);
            if(i<10) await Frame();
        }
        GD.Print($"20 previews incl. 10 redraws in {(Time.GetTicksUsec()-start)/1000} ms");
        await Frame();
        Check(landHistory.Count==21 && FocusedTarget().Click==RerollLand,"reroll history and focus");
        for(int i=0;i<20;i++) PreviousLand();
        Check(landDraft==first,"recover initial choice");
        await Capture("07-lake-dialog-960");
        // #311: verify rich lake counts (up to 6-8 and Varied), Vast sizes, all 7 shapes, TL1 backward compatibility, and preservation.
        Check(LandRecipe.TryParse("TL1-1200-00000029-21223",out var legacyCode) &&
            legacyCode.Preset==LandPreset.Lakeside && legacyCode.Seed==41 && legacyCode.Lakes==2 && legacyCode.Size==3 && legacyCode.Shape==0,
            "legacy 23-char TL1 code");
        var twinVast=new LandRecipe(LandPreset.Lakeside,41,1,2,5,4){Shape=5};
        Check(twinVast.Code.Length==24 && LandRecipe.TryParse(twinVast.Code,out var parsedTwin) && parsedTwin==twinVast,
            "24-char shape/vast/multi-lake TL1 code round-trip");
        var smallC=LandRecipe.Create(LandPreset.Lakeside,41) with { Lakes=1, Size=0, Shape=1 };
        var vastC=LandRecipe.Create(LandPreset.Lakeside,41) with { Lakes=1, Size=4, Shape=4 };
        var smallProp=smallC.NewCircuit().Props![0];
        var vastProp=vastC.NewCircuit().Props![0];
        Check(PropPlacement.Size(vastProp).Width>PropPlacement.Size(smallProp).Width*3.5f,"pond vs vast lake footprint");
        var manyLakes=new LandRecipe(LandPreset.Lakeside,77,2,2,5,3){Shape=0}.NewCircuit();
        Check((manyLakes.Props?.Count??0)>=6,"6-8 lakes mode generates rich multi-lake cluster");
        var variedCounts=Enumerable.Range(10,12).Select(s=>new LandRecipe(LandPreset.Lakeside,s,1,2,6,3).NewCircuit().Props!.Count).Distinct().Count();
        Check(variedCounts>=3,"varied lake count changes across seeds");
        var shapeRadii=Enumerable.Range(0,7).Select(s=>
            PropPlacement.Shore(PropKind.Lake,(WaterShape)s,-MathF.PI*.5f).Length()+
            PropPlacement.Shore(PropKind.Lake,(WaterShape)s,.2f).Length()*10f).ToArray();
        Check(shapeRadii.Distinct().Count()==7,"all 7 shoreline silhouettes are distinct");
        var crescent=first with { Lakes=5, Size=3, Shape=0 };
        PreviewLand(crescent,action:"option");
        await Capture("07-lake-dialog-rich");
        RerollLand();
        Check(landDraft.Shape==crescent.Shape && landDraft.Size==crescent.Size && landDraft.Lakes==crescent.Lakes && landDraft.Seed!=crescent.Seed,
            "reroll preserves lake count, size and shape");
        PreviousLand();
        Check(landDraft==crescent,"previous restores lake count, size and shape");
        CancelDialog();
        await Frame();
        Check(dialog==Dialog.Library && original==track && saveDelay==delay && FocusedTarget().Click==BlankCircuit,
            "cancel touched original or lost focus");
        CancelDialog();
        _Input(new InputEventKey{CtrlPressed=true,Keycode=Key.N,Pressed=true});
        Check(dialog==Dialog.Landscape,"editor terrain preview");
        PreviewLand(first,action:"option");
        UseLand();
        int expectedLakes=track.Props?.Count(pr=>PropPlacement.IsWater(pr.Kind))??0;
        Check(track.Land==first && track.Points.Count==0 && expectedLakes>=2 && world.WaterBodyCount==expectedLakes,"accept before road");
        StartSculpt();
        var lake0=track.Props![0];
        var basin0=new LandRecipe.Basin(track,lake0);
        // #309: verify carved underwater basin and rising shoreline bank around the perimeter.
        Check(basin0.Depth(new(lake0.X,lake0.Y))>=2.4f,"lake centre depth");
        Check(world.HeightAt(new(lake0.X,lake0.Y))<basin0.Level-1.5f,"terrain mesh carved below water surface");
        // #312: rejected sculpt on water + valid sculpt on dry land + undo/redo.
        int strokesBefore=track.Sculpt?.Count??0;
        SculptAt(new(lake0.X,lake0.Y));
        Check((track.Sculpt?.Count??0)==strokesBefore,"sculpt on water must be rejected");
        System.Numerics.Vector2 p=new(325,340);
        float before=LandRecipe.Ground(track,p);
        SculptAt(p);
        Check(LandRecipe.Ground(track,p)>before,"raise");
        Undo();
        Check(LandRecipe.Ground(track,p)==before,"undo stroke");
        Undo(true);
        Check(LandRecipe.Ground(track,p)>before,"redo stroke");
        await Capture("Landscape-Brush");

        // #310: auto-build lake bridge during normal drawing (including single undo/redo),
        // unsafe endpoint rejection, closing-edge auto-bridge, and one-step crossing repair.
        SetMode(Mode.Draw);
        float ly=lake0.Y;
        var (lw,ld)=PropPlacement.Size(lake0);
        float bankOff=Math.Max(lw,ld)*.5f+135f;
        Check(AddPoint(0,new(lake0.X-bankOff,ly)),"first dry bank point");
        Check(AddPoint(1,new(lake0.X+bankOff,ly)),"second dry bank point across lake");
        Check(track.Points[0].WaterBridge && layout.Road.Any(s=>s.OnBridge && LandRecipe.OnWater(track,s.Position)),
            "auto-bridge built during normal drawing");
        Undo();
        Check(track.Points.Count==1 && !track.Points[0].WaterBridge,"single undo removes point and auto-bridge");
        Undo(true);
        Check(track.Points.Count==2 && track.Points[0].WaterBridge,"single redo restores point and auto-bridge");
        // Unsafe landing inside water produces an explicit rejection in the log, then undo cleanly.
        Check(AddPoint(2,new(lake0.X,ly)),"place unsafe point on water");
        Check(!track.Points[1].WaterBridge,"unsafe water endpoint must not build a bridge");
        Undo();
        // Complete loop with a dry southern straight and close; verify save/reload preserves bridge & shapes.
        Check(AddPoint(2,new(lake0.X+bankOff,ly+360)),"south-east point");
        Check(AddPoint(3,new(lake0.X-bankOff,ly+360)),"south-west point");
        CloseLoop();
        Check(track.Closed && layout.Conflict==null && layout.HasBridge,"closed loop with auto-built lake bridge");
        // Show 3D orbit view AND a true perspective low-bank view of the auto-built bridge and horizontal lake.
        toastTime=0;
        SetView(View.Orbit);
        orbitCentre=new(lake0.X,ly);
        yaw=-.55f; pitch=.42f; orbitScale=.95f;
        UpdateCamera();
        await Capture("07-lake-bridge-auto");
        // True perspective low-bank camera beside the water looking across shallows, deep water and bridge.
        camera.SetPerspective(50,.2f,3500);
        float eyeY=Math.Max(basin0.Level+3.4f,world.HeightAt(new(lake0.X-lw*.42f,ly+ld*.68f))+2.4f);
        camera.LookAtFromPosition(new Vector3(lake0.X-lw*.42f,eyeY,ly+ld*.68f),
            new Vector3(lake0.X+lw*.12f,basin0.Level+1.8f,ly-ld*.12f));
        await Frame();
        await Capture("07-lake-bank-lowcam");

        // Test closing-edge auto-bridge on a fresh Lakeside layout.
        var closeTest=first.NewCircuit();
        Switch(closeTest);
        SetMode(Mode.Draw);
        Check(AddPoint(0,new(lake0.X-bankOff,ly)),"close-test p1");
        Check(AddPoint(1,new(lake0.X-bankOff,ly+340)),"close-test p2");
        Check(AddPoint(2,new(lake0.X+bankOff,ly+340)),"close-test p3");
        Check(AddPoint(3,new(lake0.X+bankOff,ly)),"close-test p4");
        Check(!track.Points.Any(k=>k.WaterBridge),"dry edges must not mark water bridge");
        CloseLoop();
        Check(track.Closed && track.Points[3].WaterBridge && layout.Conflict==null,"closing edge auto-builds lake bridge");

        // Test crossing repair on a low deck + steep short approach + higher road preservation.
        float highBench=basin0.Level+18f;
        Change(()=>{
            track.Points[3]=track.Points[3] with { Elevation=basin0.Level+1f };
            track.Points[0]=track.Points[0] with { Elevation=basin0.Level+1f };
            track.Points[2]=track.Points[2] with { Elevation=highBench };
            track.Points[1]=track.Points[1] with { Elevation=basin0.Level-20f };
        });
        Check(layout.Conflict is { Kind:ConflictKind.WaterSpan },"low bridge deck triggers WaterSpan conflict");
        toastTime=0;
        SetView(View.Plan);
        Fit();
        await Capture("07-lake-bridge-banner");
        BridgeLake();
        Check(layout.Conflict==null && track.Points[3].Elevation>=basin0.Level+Geometry.BridgeClearance+2f &&
            track.Points[2].Elevation>=highBench,"repair raises low deck, eases approach and preserves higher road");
        Undo();
        Check(layout.Conflict is { Kind:ConflictKind.WaterSpan },"single undo reverts bridge repair");
        Undo(true);
        Check(layout.Conflict==null,"redo restores bridge repair");
        // Verify save/reload round-trip with shapes and bridge.
        track.Name="Probe Lakeside";
        store.Save(track);
        var reloaded=store.Load("Probe Lakeside");
        Check(reloaded!=null && reloaded.Land==first && reloaded.Props!.SequenceEqual(track.Props!) &&
            Geometry.Build(reloaded).HasBridge && Geometry.Build(reloaded).Conflict==null,"save/reload preserves lakes and bridge");

        // #309: Steep Ridge seed with lakes checked from low downhill bank at High and Reduced detail.
        var ridgeRecipe=new LandRecipe(LandPreset.Ridge,97,3,1,2,2){Shape=2};
        var ridgeTrack=ridgeRecipe.NewCircuit();
        Switch(ridgeTrack);
        var ridgeLake=ridgeTrack.Props![0];
        var ridgeBasin=new LandRecipe.Basin(ridgeTrack,ridgeLake);
        var (rw,rd)=PropPlacement.Size(ridgeLake);
        var rf=PropPlacement.Forward(ridgeLake.Angle);
        var rr=new System.Numerics.Vector2(-rf.Y,rf.X);
        float minBank=float.MaxValue;
        for(int k=0;k<16;k++)
        {
            var uv=PropPlacement.Shore(ridgeLake,k*MathF.Tau/16f)*1.08f;
            var bankPt=new System.Numerics.Vector2(ridgeLake.X,ridgeLake.Y)+rr*(uv.X*rw*.5f)+rf*(uv.Y*rd*.5f);
            minBank=Math.Min(minBank,LandRecipe.Ground(ridgeTrack,bankPt));
        }
        Check(minBank>=ridgeBasin.Level+.1f,"ridge lake perimeter bank stays above water level");
        Check(world.HeightAt(new(ridgeLake.X,ridgeLake.Y))<ridgeBasin.Level-2f,"ridge lake bed carved below water level");
        SetQuality(2);
        toastTime=0;
        SetView(View.Orbit);
        orbitCentre=new(ridgeLake.X,ridgeLake.Y);
        yaw=1.1f; pitch=.32f; orbitScale=.85f;
        UpdateCamera();
        await Capture("07-lake-ridge-high");
        // Also capture a true low-side perspective view on the steep Ridge hillside.
        camera.SetPerspective(48,.2f,3500);
        var lowCamXZ=new System.Numerics.Vector2(ridgeLake.X+rw*.52f,ridgeLake.Y+rd*.75f);
        float lowCamY=Math.Max(ridgeBasin.Level+4.8f,world.HeightAt(lowCamXZ)+3.2f);
        camera.LookAtFromPosition(new Vector3(lowCamXZ.X,lowCamY,lowCamXZ.Y),
            new Vector3(ridgeLake.X,ridgeBasin.Level,ridgeLake.Y));
        await Frame();
        await Capture("07-lake-ridge-bank");
        SetQuality(0);
        world.Rebuild(track,layout);
        UpdateCamera();
        await Capture("07-lake-ridge-low");
        SetQuality(2);

        // Capture a sweeping 3D overview of a rich 6-8 lake varied-shape archipelago.
        Switch(manyLakes);
        toastTime=0;
        SetView(View.Orbit);
        orbitCentre=default;
        yaw=-.42f; pitch=.48f; orbitScale=.58f;
        UpdateCamera();
        await Capture("07-lake-archipelago-3d");

        // #312: Verify actionable editor entries in JSONL and readable report.
        string? flushed=playtest?.FlushedPath();
        Check(flushed!=null,"flushed run log path");
        var logged=RunLog.ReadForReport(flushed!);
        var designEvents=logged.Where(e=>e.Kind=="design").Select(e=>e.Message).ToArray();
        Check(designEvents.Any(m=>m.StartsWith("Terrain preview",StringComparison.Ordinal)),"log terrain preview");
        Check(designEvents.Any(m=>m.StartsWith("Terrain cancelled",StringComparison.Ordinal)),"log terrain cancel");
        Check(designEvents.Any(m=>m.StartsWith("Terrain accepted",StringComparison.Ordinal)),"log terrain accept");
        Check(designEvents.Any(m=>m.StartsWith("Terrain edit ·",StringComparison.Ordinal)),"log terrain sculpt");
        Check(designEvents.Any(m=>m.StartsWith("Terrain edit rejected",StringComparison.Ordinal) && m.Contains("on water")),"log rejected terrain sculpt");
        Check(designEvents.Any(m=>m.StartsWith("Road edit ·",StringComparison.Ordinal)),"log road edit");
        Check(designEvents.Any(m=>m.StartsWith("Bridge built",StringComparison.Ordinal) && m.Contains("mode=auto")),"log auto bridge built");
        Check(designEvents.Any(m=>m.StartsWith("Bridge built",StringComparison.Ordinal) && m.Contains("mode=auto-close")),"log closing bridge built");
        Check(designEvents.Any(m=>m.StartsWith("Bridge repaired",StringComparison.Ordinal)),"log bridge repaired");
        Check(designEvents.Any(m=>m.StartsWith("Bridge rejected",StringComparison.Ordinal) && m.Contains("reason=")),"log rejected bridge with reason");
        Check(designEvents.Any(m=>m.StartsWith("Editor undo",StringComparison.Ordinal)),"log editor undo");
        Check(designEvents.Any(m=>m.StartsWith("Editor redo",StringComparison.Ordinal)),"log editor redo");
        string reportDir=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"reports");
        using(var readable=ReadableRunLog.Open(System.IO.Path.GetDirectoryName(configPath)!,reportDir,flushed!)!)
        {
            foreach(var entry in logged) readable.Append(entry);
        }
        string reportFile=System.IO.Path.Combine(reportDir,System.IO.Path.GetFileNameWithoutExtension(flushed!)+".txt");
        string reportText=System.IO.File.ReadAllText(reportFile);
        Check(reportText.Contains("Terrain accepted") && reportText.Contains("Bridge rejected") && reportText.Contains("Bridge built"),
            "readable report contains actionable design entries");
        GD.Print(FormattableString.Invariant($"Design log summary: total={designEvents.Length}, ridgeLevel={ridgeBasin.Level:F2}m, ridgeDepth={ridgeBasin.Depth(new(ridgeLake.X,ridgeLake.Y)):F2}m, minBank={minBank:F2}m"));
        GD.Print("Landscape probe passed");
    }

    void VerifySprayWake()
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Spray wake · "+detail);
        }
        foreach(var vehicle in Enum.GetValues<CarClass>())
        {
            int Sample(float time,float metres,Vector2 strength=default) =>
                BuildSpray(new Transform3D(Basis.Identity,Vector3.Forward*metres),strength,time,vehicle);
            Array.Clear(sprayTrail);
            Check(Sample(0,0,new(.2f,1))==2,"two rear patches");
            float left=sprayBuffer[3],right=sprayBuffer[15],z=sprayBuffer[11];
            Check(left<0 && right>0 && z>0,"axle orientation");
            Check(Sample(.1f,3)==2 && (sprayBuffer[10]-SprayTag) is >0 and <.2f &&
                (sprayBuffer[22]-SprayTag) is >.7f and <1 && sprayBuffer[11]==z,"dry edge keeps the wake in place");
            Check(Sample(.3f,9)==1 && sprayBuffer[3]>0 && Mathf.IsEqualApprox(sprayBuffer[10]-SprayTag,.5f),
                "lighter side disperses first");
            Check(Sample(.61f,18)==0,"elapsed time expires both sides");
            Check(Sample(.7f,19,new(1,0))==1 && Sample(.74f,21,Vector2.One)==3 &&
                Mathf.IsEqualApprox(sprayBuffer[6],2f) && sprayBuffer[18]==0,"connect only consecutive wet contacts");
            Check(Sample(.78f,35,Vector2.One)==5 && sprayBuffer[6]==0,"no streak across a discontinuity");
            Array.Clear(sprayTrail);
            Check(Sample(1,20,Vector2.One)==2 && Sample(1.1f,150)==0 && Sample(1.2f,20)==0,
                "no reappearance after relocation");
            for(int i=0;i<120;i++)
                Check(Sample(2+i/30f,20+i*.5f,Vector2.One)==2*Math.Min(i+1,SprayPairs),"bounded rolling wake");
        }
        Array.Clear(sprayTrail);
        sprayIndex=0;
        GD.Print("Spray wake passed · dry edge, asymmetric depth, time, relocation and ring capacity");
    }

    bool recordRace,recordIncident;
    bool showingLineup;
    float captureLeft;

    // Exported applications may be read-only and must remain signed. Keep
    // generated media alongside the disposable test log, never in the app.
    string ProbePath(string relative)
    {
        if(!isolated) throw new InvalidOperationException("Captures require an isolated profile");
        string file=OS.HasFeature("editor") && !OS.GetCmdlineUserArgs().Contains("--temporary-captures")
            ? ProjectSettings.GlobalizePath("res://"+relative)
            : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,relative);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        return file;
    }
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
            femaleEngineer=false;
            StartSession();
            SetBroadcast(1);
            race.SetFirstLapTimed(false); // Match the gallery's prepared impact trajectory.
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
        ResetRadio();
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
        if(grid.SavePng(ProbePath("Builds/Lineup.png"))!=Error.Ok)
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
            }
            else if (captureLeft<28f && angle!=Chase.Director)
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

    void VerifyAutosave(Action<bool,string> Check)
    {
        Switch(examples[5].Copy());
        StartSession();
        TickAutosave(.5);
        Check(sessionSave!=null && saveDelay<0,"queue one race autosave");
        string original=track.Name;
        var knot=track.Points[0];
        track.Name="Later edit";
        track.Points[0]=knot with { X=knot.X+1 };
        EndSession();
        Check(sessionSave==null && store.LoadSession() is {} snapshot && snapshot.Name==original &&
            snapshot.Points[0]==knot,"drain detached circuit on return to editor");
        Open(Dialog.Save);
        nameBox.Text="Autosave probe";
        Save();
        Check(store.LoadSession()?.Name==track.Name && store.Load(track.Name)?.Points[0]==track.Points[0],
            "manual save supersedes race snapshot");
        Switch(new Circuit());
        TickAutosave(.5);
        Check(sessionSave!=null && saveDelay<0,"queue one editor autosave");
        FinishSessionSave();
        Check(store.LoadSession()?.Points.Count==0 && sessionSave==null,"new blank circuit");
        Switch(store.Load("Autosave probe")!);
        StartSession();
        TickAutosave(.5);
        _Notification((int)NotificationApplicationFocusOut);
        _Notification((int)NotificationApplicationFocusIn);
        Check(sessionSave==null && !saveFailed && store.LoadSession()?.Name==track.Name,"open and drain on focus loss");
        track.PreviewTitle="Private test";
        track.Name="Private draft";
        saveDelay=0;
        TickAutosave(.1);
        Check(sessionSave==null && store.LoadSession()?.Name=="Autosave probe","private previews stay out of autosave");
        track.PreviewTitle=null;
        track.Name="Recovered";
        var workingStore=store;
        var workingLog=playtest!;
        using(var faultLog=new RunLog(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"fault-probe")))
        {
            try
            {
                store=new ProjectStore(workingLog.FilePath!);
                playtest=faultLog;
                saveDelay=0;
                TickAutosave(.1);
                GoHome();
                CompleteHome();
                Check(confirmExit && returnToStart && view==View.Race && saveFailed && sessionSave==null,
                    "failed autosave prevents returning home");
                CancelExit();
                BeginShutdown();
                Check(confirmExit && !closing && saveFailed && sessionSave==null,"failed autosave prevents exit");
                CancelExit();
            }
            finally { store=workingStore; playtest=workingLog; }
        }
        FlushSession(force:false);
        Check(!saveFailed && store.LoadSession()?.Name=="Recovered","retry after storage recovers");
        track.Name="Final session";
        saveDelay=0;
        TickAutosave(.1);
        BeginShutdown();
        Check(closing && sessionSave==null && store.LoadSession()?.Name==track.Name &&
            store.ListRevisions().First().Circuit.Name==track.Name,"drain final race save and revision at shutdown");
        GD.Print("Autosave passed · snapshot, manual, new, open, focus, private, retry and shutdown");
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
                if(DisplayServer.GetName()=="headless") return;
                // FramePostDraw can be suspended indefinitely when a window is covered.
                RenderingServer.ForceDraw(false);
                using Image image=GetViewport().GetTexture().GetImage();
                var result=image.SavePng(ProbePath("Builds/"+name+".png"));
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
            if(OS.GetCmdlineUserArgs().Contains("--landscape-probe"))
            {
                SetProcess(false);
                try
                {
                    await VerifyLandscape(Check,Frame,Capture);
                }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--fps-probe"))
            {
                await VerifyPerformanceDisplay(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--first-drive-probe"))
            {
                SetProcess(false);
                try { await VerifyFirstDrive(Check,Frame,Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--director-replay-probe"))
            {
                await VerifyDirectorReplay(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--line-adoption-probe"))
            {
                SetProcess(false);
                try { await VerifyLineAdoption(Check,Frame); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--practice-lesson-probe"))
            {
                SetProcess(false);
                try { await VerifyPracticeLesson(Check,Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--timing-hud-probe"))
            {
                SetProcess(false);
                try { await VerifyTimingHud(Check,Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--autosave-probe"))
            {
                VerifyAutosave(Check);
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--pit-radio-probe"))
            {
                SetProcess(false);
                try { await VerifyPitRadio(); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--vehicle-stress-probe"))
            {
                VerifyVehicleStress();
                BeginShutdown(); return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--auto-benchmark-probe"))
            {
                await VerifyAutoTune(Frame,Capture);
                BeginShutdown(); return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--drive-benchmark-probe"))
            {
                Check(isolated && DisplayServer.GetName()!="headless","Driving benchmark requires real rendering");
                Switch(examples.Single(c=>c.Name=="Circuit Zolder").Copy());
                Welcome();
                GraphicsOptions();
                SetQuality(1);
                tvConditions=1;
                var saved=(conditions,autopilot,program,muted,broadcast);
                await Capture("Drive-Settings");
                StartTrackPass(true,true);
                Check(tvInteractive && angle==Chase.Chase && race.Wetness==0,"dry chase start");
                var carStart=race.Position;
                var deadline=Time.GetTicksMsec()+65000;
                foreach(int pass in new[]{1,2})
                {
                    while(tvInteractive && PassWeather<pass && Time.GetTicksMsec()<deadline) await Frame();
                    Check(PassWeather==pass && race.AutoDrive && model.Visible && runId.Length==0,"isolated driving pass "+pass);
                    Check(pass==1 || race.Compound==TyreCompound.Wet && rainLevel==1,"rain and wet tyres");
                    await Capture(pass==1?"Drive-Dry":"Drive-Rain");
                    await Frame();
                    Check(race.Position!=carStart && race.Speed>0,"moving car");
                }
                while(tvInteractive && Time.GetTicksMsec()<deadline) await Frame();
                Check(!tvTest && home && dialog==Dialog.Graphics && tvConditions==1 && rainLevel==0 &&
                    saved==(conditions,autopilot,program,muted,broadcast),"driving benchmark restored settings");
                Check(previousPass.Fps>0 && latestPass.Fps>0 && previousPass.Mode=="Chase · Dry" &&
                    latestPass.Mode=="Chase · Heavy rain" && PassComparison().Contains("Weather"),"dry/rain comparison");
                await Capture("Drive-Results");
                SetProcessInput(false);
                selectedPad=-1;
                void BenchmarkKey(Key code)
                {
                    using var key=new InputEventKey{Keycode=code,Pressed=true};
                    _Input(key);
                }
                void BenchmarkPad(JoyButton code)
                {
                    using var button=new InputEventJoypadButton{Device=3,ButtonIndex=code,Pressed=true};
                    Check(HandlePad(button),"benchmark controller "+code);
                }
                for(int i=0;i<=targets.Count && (!keyboardFocus || !FocusedTarget().Hint.Contains(previousPass.Mode));i++)
                    BenchmarkKey(Key.Tab);
                foreach(var pass in new[]{previousPass,latestPass})
                {
                    bool pad=pass==latestPass;
                    if(pad) { selectedPad=3; BenchmarkPad(JoyButton.DpadDown); }
                    var row=FocusedTarget();
                    Check(row.Area==padArea && row.Hint.Contains(pass.Mode),"focus GPU row "+pass.Mode);
                    // A later device change must not replace the measured driver.
                    var live=device;
                    try
                    {
                        device=live with {Driver="Changed after measurement"};
                        if(pad) BenchmarkPad(JoyButton.A); else BenchmarkKey(Key.Enter);
                    }
                    finally { device=live; }
                    await Frame();
                    Check(settingsPage==ResultDevicePage && resultDevice==pass.Device && deviceCaption.Contains(pass.Mode) &&
                        FocusedTarget().Pad==PadFocus.Initial,"saved GPU and Back focus "+pass.Mode);
                    if(pad) await Capture("Drive-GPU");
                    if(pad) BenchmarkPad(JoyButton.B); else BenchmarkKey(Key.Escape);
                    await Frame();
                    Check(dialog==Dialog.Graphics && settingsPage==0 && padArea==row.Area &&
                        FocusedTarget().Hint==row.Hint && (pad?usingPad:keyboardFocus),"restore GPU row "+pass.Mode);
                }
                selectedPad=-1;
                GD.Print($"Driving benchmark passed · dry {previousPass.Fps:F1} fps · rain {latestPass.Fps:F1} fps");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--keyboard-probe"))
            {
                await VerifyKeyboardMenus(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--scene-lab-probe"))
            {
                SetProcess(false);
                try { await VerifySceneLab(Frame,Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--hotlap-setup-probe"))
            {
                try { await VerifyHotlapSetup(Frame,Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--pit-crew-probe"))
            {
                try { await VerifyPitCrew(Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--spray-probe"))
            {
                VerifySprayWake();
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--surface-probe"))
            {
                await VerifySurface(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--lighting-probe"))
            {
                await VerifyLighting(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--wheel-damage-probe"))
            {
                try { await VerifyWheelDamage(Capture); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--incident-audio-probe"))
            {
                Check(isolated,"Audio checks require an isolated profile");
                SetProcess(false);
                try { await sound.VerifyIncidentMix(ProbePath); }
                finally { SetProcess(true); }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--engine-probe"))
            {
                if(OS.GetCmdlineUserArgs().Contains("--shift-feedback")) await sound.VerifyShiftFeedback(Frame);
                else await sound.VerifyEngines(ProbePath);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--gamepad-probe"))
            {
                await VerifyPadMenus(Frame,Capture);
                await VerifyControllerPanel(Frame,name=>Capture("Pad-"+name));
                VerifyPadInput();
                GD.Print("Gamepad probe passed");
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--logbook-probe"))
            {
                await VerifyLogbook();
                GD.Print("Logbook probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--navigation-probe"))
            {
                await VerifyNavigation(Frame,Capture);
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--edge-probe"))
            {
                try {await VerifyEdgeReferences(Frame,Capture);}
                finally {SetProcess(true);}
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--stand-probe"))
            {
                try {await VerifyTerraces(Frame,Capture);}
                finally {SetProcess(true);}
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--circuit-probe"))
            {
                await VerifyCircuitFeatures(Capture);
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--board-probe"))
            {
                await VerifyBoards(Capture);
                GD.Print("Distance board probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--session-probe"))
            {
                await VerifySessions(Frame);
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--radio-stint-probe"))
            {
                await VerifyRadioStints();
                GD.Print("Radio stint probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--engineer-probe"))
            {
                // Only the probe may tick the race while it waits on SQLite.
                bool processing=IsProcessing();
                SetProcess(false);
                try { await VerifyEngineer(); }
                finally { SetProcess(processing); }
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--hard-push-probe"))
            {
                await VerifyHardPush(Frame,Capture);
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--development-probe"))
            {
                await VerifyDevelopment(Frame,Capture);
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--loading-probe"))
            {
                await VerifyLoading(Frame,Capture);
                await VerifyLoadingAudio(Frame);
                GD.Print("Loading screen probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--intro-controls-probe"))
            {
                await VerifyIntroControls(Frame);
                GD.Print("Intro controls probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--intro-probe"))
            {
                var introArgs=OS.GetCmdlineUserArgs();
                if(!await VerifyLiveIntro(introArgs.Contains("--hold-size")))
                {
                    BeginShutdown();
                    return;
                }
                GD.Print("Live intro probe passed");
                // Exercise a first recovery with exactly the player's startup
                // draws. A separate TV launch has its own carrier warm-up.
                if(introArgs.Contains("--tow"))
                {
                    tvTest=true;
                    BeginTVTest(introArgs);
                    return;
                }
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--camera-probe"))
            {
                if(OS.GetCmdlineUserArgs().Contains("--mount-test"))
                    await VerifyMount(Frame,OS.GetCmdlineUserArgs().Contains("--camera-capture")?Capture:null);
                else await VerifyCameraGrid(OS.GetCmdlineUserArgs().Contains("--camera-capture") ? Capture : null);
                GD.Print("Camera grid passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--weather-probe"))
            {
                if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("Weather probe requires a graphical window");
                await VerifyWeather(Capture);
                GD.Print("Weather probe passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--broadcast-probe"))
            {
                if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("Broadcast probe requires a graphical window");
                await VerifyFocus();
                await VerifyBroadcast(Capture);
                GD.Print("Broadcast probe passed");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--elevation-probe"))
            {
                await VerifyElevation(Frame);
                GD.Print("Elevation probe passed");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--private-panel-probe"))
            {
                Check(isolated && testTracks.Length==0,"isolated startup");
                var dir=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"private-test");
                DiscoverTestTracks(dir,"Development 0.4");
                Check(testTracks.Length==0,"no debug panel without a local test folder");
                System.IO.Directory.CreateDirectory(dir);
                var file=System.IO.Path.Combine(dir,"fixture.tracklab");
                var fixture=examples[0].Copy();
                fixture.KerbStripe=0x1464da;
                fixture.KerbBand=0xffd833;
                fixture.KerbAccent=0x161b22;
                fixture.Pattern=KerbPattern.Grouped;
                fixture.KerbEmblem=true;
                fixture.Flag=CircuitFlag.Diamond;
                ProjectStore.ExportCircuit(fixture,file);
                DiscoverTestTracks(dir,"Release 0.4");
                Check(testTracks.Length==0,"release hides debug tracks");
                DiscoverTestTracks(dir,"Beta 0.4");
                Check(testTracks.Length==1 && !testTracksEnabled,"opt in at each launch");
                FlushSession();
                string? previousName=store.LoadSession()?.Name;
                selectedPad=3;
                void PressTestPanel(JoyButton button)
                {
                    using var input=new InputEventJoypadButton {Device=3,Pressed=true,ButtonIndex=button};
                    Check(HandlePad(input),$"private panel input {button}");
                }
                Welcome();
                await Frame();
                Check(home && dialog==Dialog.None && padArea!=default,"private panel starts on Welcome");
                // Hotlap → designer → First drive → history → Exit game → test circuits.
                PressTestPanel(JoyButton.DpadUp);
                PressTestPanel(JoyButton.DpadUp);
                Check(padArea==firstDriveButton,"controller reaches First drive above designer");
                PressTestPanel(JoyButton.DpadUp);
                for(int i=0;i<4;i++) PressTestPanel(JoyButton.DpadRight);
                PressTestPanel(JoyButton.DpadDown);
                PressTestPanel(JoyButton.A);
                await Frame();
                Check(dialog==Dialog.TestTracks && !testTracksEnabled,"controller opens private panel with access off");
                PressTestPanel(JoyButton.DpadDown);
                PressTestPanel(JoyButton.A);
                Check(testTracksEnabled,"controller enables private circuits");
                await Capture("Beta-circuits");
                PressTestPanel(JoyButton.DpadDown);
                PressTestPanel(JoyButton.DpadLeft);
                PressTestPanel(JoyButton.A);
                Check(track.DisplayTitle==fixture.Name && track.Name!=fixture.Name &&
                    KerbStyle.From(track)==KerbStyle.From(fixture) && dialog==Dialog.None,"portable custom paint");
                track.KerbBand=null;
                FlushSession();
                Check(previousName!=null && store.LoadSession()?.Name==previousName,"preserve the normal autosave");
                Check(ProjectStore.PreviewImport(file).KerbBand==fixture.KerbBand,"private original unchanged");
                Open(Dialog.TestTracks);
                LoadTestTrack(true);
                Check(dialog==Dialog.Setup && track.KerbBand==fixture.KerbBand,"fresh copy for hotlap setup");
                CancelDialog();
                System.IO.File.WriteAllText(file,"{}");
                Open(Dialog.TestTracks);
                var previousTrack=track;
                LoadTestTrack(false);
                Check(dialog==Dialog.TestTracks && ReferenceEquals(previousTrack,track) &&
                    toast=="Could not read this test circuit.","bad file rejected without replacing the circuit");
                GD.Print("Private panel passed");
                BeginShutdown();
                return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--flyover-probe"))
            {
                await VerifyCircuitFlyover(Frame,Capture);
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--layouts-probe"))
            {
                async Task Choose(string hint)
                {
                    await Frame();
                    var target=targets.Single(t=>t.Hint==hint);
                    Check(GetViewportRect().Encloses(target.Area),"clipped "+hint);
                    Click(target.Area.GetCenter());
                }
                Open(Dialog.Library);
                await Capture("Library04");
                await Choose("Explore Heathrow GP, Club and Runway");
                Check(dialog==Dialog.Layouts && venueRoutes.Length==3,"all three airfield layouts");
                await Capture("Heathrow-Layouts");
                var ids=new System.Collections.Generic.HashSet<string>();
                foreach(var c in airfield)
                {
                    var plan=Geometry.Build(c);
                    Check(plan.Conflict==null && plan.Pit.Length>1 && ids.Add(LapRecords.Key(c,plan,CarClass.Formula)),
                        "independent timing and pit route "+c.Name);
                }
                await Choose("New layout from Heathrow Club");
                Check(dialog==Dialog.Save && addingLayout,"new layout name");
                CancelDialog();
                Check(dialog==Dialog.Layouts && venueRoutes.Length==3,"cancel retains venue");
                await Choose("New layout from Heathrow Club");
                nameBox.Text="Club Sprint";
                Save();
                Check(track.Name=="Club Sprint" && track.VenueId==Heathrow.Id,"layout copy saved");
                Change(()=>track.Width=19);
                store.Save(track);
                Check(airfield[1].Width==17 && store.Load("Club Sprint")?.Width==19,"independent route edits");
                Open(Dialog.Library);
                await Choose("Explore Heathrow GP, Club and Runway");
                await Choose("More layouts");
                await Choose("Open layout  ·  Club Sprint");
                Check(track.Name=="Club Sprint" && track.Width==19 && track.Flag==CircuitFlag.UK,"open saved sibling");
                await Capture("Heathrow-Plan");
                Open(Dialog.Library);
                await Choose("See or create alternate routes for Club Sprint");
                await Choose("Open layout  ·  Heathrow GP");
                Check(track.Name=="Heathrow GP" && track.Width==17,"original on return");
                Switch(examples[0].Copy());
                Open(Dialog.Library);
                await Choose("Open or add a layout at your current venue");
                await Choose("New layout from "+track.Name);
                nameBox.Text="Briarfall Short";
                Save();
                Check(track.Name=="Briarfall Short" && track.VenueName==examples[0].Name &&
                    store.LayoutsAt(examples[0]).Single().Name==track.Name,"alternate at a different venue");
                await Choose("Trace a map or add objects  ·  M");
                Check(mode==Mode.Align,"visible map tool");
                var fixturePath=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"private-layout.png");
                using(var fixture=Image.CreateEmpty(640,320,false,Image.Format.Rgba8))
                {
                    fixture.Fill(new Color("2c4355"));
                    fixture.FillRect(new Rect2I(30,40,520,18),new Color("d7b87a"));
                    fixture.FillRect(new Rect2I(80,0,18,320),new Color("d7b87a"));
                    Check(fixture.SavePng(fixturePath)==Error.Ok,"private PNG fixture");
                }
                LoadReference(fixturePath);
                Check(mapVisible && mapTexture!=null,"private image loaded");
                var prior=mapState;
                var mapPoint=MapCentre+new Vector2(102,50);
                await Frame();
                Mouse(mapPoint,true); Move(mapPoint+Vector2.Right*26); Mouse(mapPoint,false);
                Check(mapState.X>prior.X && mapState.Y==prior.Y,"align without editing the circuit");
                AdjustReference(1,-.1f,1.05f);
                await Capture("Designer-Reference");
                await Choose("Measure a known distance");
                Click(mapPoint);
                Check(mapAnchor.HasValue,"measurement point");
                Click(mapPoint+new Vector2(58,0));
                var calibration=GetChildren().OfType<ConfirmationDialog>().Single(w=>w.Visible);
                calibration.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
                calibration.Hide();
                Check(Math.Abs(mapState.MetresPerPixel/prior.MetresPerPixel-1.05f*100*zoom/58)<.001f,"correct scale");
                var calibrated=mapState;
                Switch(examples[0].Copy());
                Check(!mapVisible && mapTexture==null,"reference hidden on switch");
                LoadReference();
                Check(mapState==calibrated && mapVisible,"sibling map calibration");
                SetMode(Mode.Align);
                await Choose("Place trackside objects");
                Check(mode==Mode.Props,"object panel");
                // Built-in circuits can already contain user-editable scenery.
                TrackProp[] originalProps=track.Props?.ToArray()??[];
                int waterBefore=world.WaterBodyCount;
                bool Added(PropKind kind)=>track.Props?.Count==originalProps.Length+1 && track.Props[^1].Kind==kind;
                bool Restored()=>(track.Props??[]).SequenceEqual(originalProps) && world.WaterBodyCount==waterBefore;
                PickProp(PropKind.Tree);
                pointer=Project(layout.Road[0].Position+new System.Numerics.Vector2(3000,3000));
                PropClick();
                Check(Added(PropKind.Tree) && PropKey(Key.Q) && track.Props![^1].Angle==15,"placed tree rotation");
                await Capture("Designer-Objects");
                Undo();
                Check(Added(PropKind.Tree) && track.Props![^1].Angle==0,"undo rotation");
                Undo();
                Check(Restored(),"undo placement");
                foreach(var kind in new[]{PropKind.Pond,PropKind.Lake})
                {
                    PickProp(kind);
                    pointer=Project(layout.Road[0].Position+new System.Numerics.Vector2(3000,3000));
                    PropClick();
                    Check(Added(kind) && world.WaterBodyCount==waterBefore+1,"placed "+kind);
                    Check(PropKey(Key.Q) && track.Props![^1].Angle==15 && world.WaterBodyCount==waterBefore+1,"rotated "+kind);
                    Undo();
                    Undo();
                    Check(Restored(),"removed "+kind);
                }
                Switch(airfield[0].Copy());
                Check(!mapVisible && !referenceMaps.Exists(Heathrow.Id),"private map does not cross venues");
                Open(Dialog.Library);
                await Choose("Explore Antwerp GP, Historic and Docks");
                Check(venueRoutes.Length==3 && venueRoutes.All(r=>r.Design.VenueId==Antwerp.Id),"separate Antwerp routes");
                await Capture("Antwerp-Layouts");
                await Choose("Open layout  ·  Antwerp GP");
                Check(track.VenueId==Antwerp.Id && track.Flag==CircuitFlag.Belgium,"independent city");
                await Capture("Antwerp-Plan");
                foreach(var c in city)
                {
                    Switch(c.Copy());
                    Check(world.Clearance.Street && !referenceMaps.Exists(Antwerp.Id),"street venue");
                    Check(world.CityStandCount>=2 && world.WaterBodyCount>=11,"grandstands and river "+c.Name);
                    Check(layout.Conflict==null && layout.Pit.Length>1 && ids.Add(LapRecords.Key(c,layout,CarClass.Formula)),
                        "independent city timing "+c.Name);
                }
                Switch(airfield[0].Copy());
                Check(!world.Clearance.Street && world.CityStandCount==0 && world.WaterBodyCount==0,"street scenery cleared");
                foreach(var c in snetterton)
                {
                    Open(Dialog.Library);
                    await Choose("Explore Snetterton 300, 200 and 100");
                    if(c==snetterton[0])
                    {
                        Check(venueRoutes.Length==3 && !referenceMaps.Exists(Snetterton.Id),"separate Norfolk routes");
                        await Capture("Snetterton-Layouts");
                    }
                    await Choose("Open layout  ·  "+c.Name);
                    Check(track.Name==c.Name && track.VenueId==Snetterton.Id && track.Flag==CircuitFlag.UK &&
                        layout.Conflict==null && layout.Pit.Length>1 && ids.Add(LapRecords.Key(track,layout,CarClass.Formula)),
                        "independent timing and pit route "+c.Name);
                    Open(Dialog.Library);
                    await Choose("Explore Snetterton 300, 200 and 100");
                    await Choose("New layout from "+c.Name);
                    string name="Norfolk "+c.Name[^3..];
                    nameBox.Text=name;
                    Save();
                    float original=c.Width;
                    Change(()=>track.Width=original+1);
                    store.Save(track);
                    Open(Dialog.Library);
                    await Choose("Explore Snetterton 300, 200 and 100");
                    await Choose("More layouts");
                    await Choose("Open layout  ·  "+name);
                    Check(track.VenueId==Snetterton.Id && track.Name==name && track.Width==original+1 &&
                        c.Width==original && layout.Conflict==null && track.Points.SequenceEqual(c.Points),
                        "independent edited layout "+name);
                }
                Welcome();
                ChooseHotlap();
                page=Array.IndexOf(saved,"Norfolk 100")/3;
                await Choose("Choose saved circuit  ·  Norfolk 100");
                Check(!home && dialog==Dialog.Setup && track.Name=="Norfolk 100","Hotlap opens edited and saved circuit");
                CancelDialog();
                Welcome();
                ChooseHotlap();
                await Choose("Explore Snetterton 300, 200 and 100");
                await Choose("Open layout  ·  Snetterton 200");
                Check(!home && dialog==Dialog.Setup && track.Name=="Snetterton 200","Hotlap opens selected layout");
                await Capture("Hotlap-Snetterton");
                CancelDialog();
                Welcome();
                ChooseHotlap();
                await Choose("Start a blank circuit");
                Check(dialog==Dialog.Landscape && landDraft.Preset==LandPreset.Flat,"new circuit offers flat terrain");
                await Frame();
                var drawTrack=targets.Single(t=>t.Click==UseLand);
                Check(GetViewportRect().Encloses(drawTrack.Area),"clipped Draw track");
                Click(drawTrack.Area.GetCenter());
                Check(!home && dialog==Dialog.None && view==View.Plan && mode==Mode.Draw && track.Points.Count==0,
                    "new circuit opens blank designer");
                Check(store.Load("Norfolk 100")!=null,"blank design keeps saved layouts");
                Undo();
                Check(track.Name=="Snetterton 200","new circuit can be undone");
                GD.Print("Venue layouts passed · nine routes, three Norfolk edits, Hotlap choice, blank design and undo");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--club-probe"))
            {
                await VerifyClubCars(Frame,Capture);
                BeginShutdown(); return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--library-idle-probe"))
            {
                await VerifyLibraryIdle(Frame);
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--cards-probe"))
            {
                await VerifyCards(Frame,Capture);
                BeginShutdown(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--driver-look-probe"))
            {
                await VerifyDriverLook(Frame,Capture);
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--scenery-editor-probe"))
            {
                await VerifySceneryEditor(Frame,Capture);
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--workshop-probe"))
            {
                await VerifyWorkshop(Frame,Capture);
                GD.Print("Workshop probe passed");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--kerb-paint-probe"))
            {
                selectedPad=3;
                void PressPaint(JoyButton button)
                {
                    using var input=new InputEventJoypadButton {Device=3,Pressed=true,ButtonIndex=button};
                    Check(HandlePad(input),$"kerb paint input {button}");
                }
                foreach(string circuit in new[]{"Circuit Zolder","Briarfall Park"})
                {
                    Switch(examples.Single(c=>c.Name==circuit).Copy());
                    var road=layout.Road;
                    string key=LapRecords.Key(track,layout,CarClass.Formula);
                    OpenKerbPaint();
                    await Frame();
                    Check(dialog==Dialog.KerbPaint && FocusedTarget().Pad==PadFocus.Initial &&
                        !targets.Any(t=>t.Hint.StartsWith("Accent · ")),"classic has only two active palettes");
                    PressPaint(JoyButton.DpadUp);
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Flag==FlagOptions[^1],"controller wraps to last circuit flag");
                    PressPaint(JoyButton.DpadRight);
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Flag==CircuitFlag.None,"controller wraps back to no circuit flag");
                    PressPaint(JoyButton.DpadLeft);
                    PressPaint(JoyButton.A);
                    for(int i=0;i<3;i++) PressPaint(JoyButton.DpadUp);
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Pattern==KerbPattern.Tricolour,"controller reaches three-colour pattern");
                    PressPaint(JoyButton.DpadUp);
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Emblem,"controller toggles emblem");
                    await Capture("Kerb-tricolour");
                    PressPaint(JoyButton.DpadDown);
                    PressPaint(JoyButton.DpadRight);
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Pattern==KerbPattern.Grouped,"controller reaches grouped pattern");
                    for(int i=0;i<3;i++) PressPaint(JoyButton.DpadDown);
                    Check(FocusedTarget().Hint.StartsWith("Accent · "),"controller reaches accent");
                    PressPaint(JoyButton.A);
                    Check(kerbStyle.Accent!=null && KerbStyle.From(track)==default,"live preview leaves circuit untouched");
                    await Capture("Kerb-colours");
                    PressPaint(JoyButton.B);
                    Check(dialog==Dialog.None && KerbStyle.From(track)==default,"cancel paint");
                    await Frame();
                    OpenKerbPaint();
                    var paint=new KerbStyle(0x161b22,0xffd833,0x1464da,KerbPattern.Grouped,true,CircuitFlag.Belgium);
                    PreviewPaint(paint);
                    await Frame();
                    PressPaint(JoyButton.A);
                    Check(dialog==Dialog.None && KerbStyle.From(track)==paint &&
                        key==LapRecords.Key(track,layout,CarClass.Formula) && road.SequenceEqual(layout.Road),
                        "kerb paint preserves records and geometry");
                    Undo();
                    Check(KerbStyle.From(track)==default,"undo paint");
                    Undo(true);
                    Check(KerbStyle.From(track)==paint,"redo paint");
                    if(DisplayServer.GetName()!="headless")
                    {
                        SetView(View.Lap);
                        paused=true;
                        showingLineup=true;
                        var span=layout.Road.Where(s=>s.LeftKerb || s.RightKerb).GroupBy(s=>s.Segment)
                            .OrderByDescending(g=>g.Count()).First().ToArray();
                        var apexSample=span[span.Length/2];
                        var side=SurfaceMap.Right(apexSample.Tangent)*(apexSample.LeftKerb?-1:1);
                        var aim=apexSample.Position+side*(track.Width*.5f+.6f);
                        camera.SetPerspective(44,.1f,4000);
                        camera.LookAtFromPosition(World(aim-side*7-apexSample.Tangent*4,apexSample.Height+7),
                            World(aim,apexSample.Height));
                        await Capture("Kerb-grouped");
                        var gantry=TrackEquipment.Gantry(layout);
                        camera.LookAtFromPosition(World(gantry.Position-gantry.Tangent*21,gantry.Height+4),
                            World(gantry.Position,gantry.Height+6.6f));
                        await Capture("Kerb-gantry");
                        showingLineup=false;
                        SetView(View.Plan);
                    }
                }
                GD.Print("Circuit kerb paint passed");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--design-probe"))
            {
                await VerifyDesign(Frame,Capture);
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                GD.Print("Design probe passed");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--workshop") || OS.GetCmdlineUserArgs().Contains("--garage-reel"))
            {
                if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("Capture requires a graphical window");
                if(OS.GetCmdlineUserArgs().Contains("--workshop")) await CaptureWorkshop();
                else await CaptureGarage();
                GD.Print("Captured README sequence");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--graphics-probe"))
            {
                Welcome();
                await Frame();
                GraphicsOptions();
                await Frame();
                var window=GetWindow();
                var hd=new Vector2I(1920,1080);
                var uhd=new Vector2I(3840,2160);
                Check(quality==1 && edgeMode==0 && RequestedSamples==Viewport.Msaa.Msaa2X,"default AA");
                SetQuality(0);
                Check(window.Msaa3D==Viewport.Msaa.Disabled,"performance AA");
                SetQuality(2);
                Check(SceneScale(uhd)==1 && RequestedSamples==Viewport.Msaa.Msaa2X,"native AA");
                SetQuality(3);
                Check(SceneScale(hd)==1.25f && RequestedSamples==Viewport.Msaa.Msaa4X,"125% preset");
                await Frame();
                var topLeft=(Size-new Vector2(640,556))/2;
                Click(topLeft+new Vector2(550,117));
                await Frame();
                Check(quality==4 && SceneScale(hd)==1.5f && SceneScale(uhd)<1.34f &&
                    SceneScale(new(7680,4320))==1,"150% preset and high resolution caps");
                Click(topLeft+new Vector2(564,161));
                await Frame();
                Check(edgeMode==4 && SceneSamples(hd,1)==Viewport.Msaa.Msaa8X &&
                    SceneSamples(uhd,1)==Viewport.Msaa.Msaa4X &&
                    SceneSamples(uhd,SceneScale(uhd))==Viewport.Msaa.Msaa2X,"MSAA selection and memory budget");
                quality=edgeMode=0;
                Preferences(System.IO.Path.GetDirectoryName(configPath)!);
                Check(quality==4 && edgeMode==4,"persisted 3D options");
                PrimeGraphics();
                EndGraphicsWarmup();
                Check(window.Msaa3D==SceneSamples(window.Size,SceneScale(window.Size)) &&
                    Mathf.IsEqualApprox(window.Scaling3DScale,SceneScale(window.Size)),"restore AA after opening");
                await Capture("GraphicsUltra");
                GraphicsOptions();
                selectedPad=3;
                await Frame();
                void Press(JoyButton button)
                {
                    using var e=new InputEventJoypadButton {Device=3,Pressed=true,ButtonIndex=button};
                    Check(HandlePad(e),$"graphics input {button}");
                }
                Press(JoyButton.Start);
                await Frame();
                Check(dialog==Dialog.Graphics && padArea!=default,"open graphics via pad");
                // Down visits GPU & FPS, then the first quality option.
                Press(JoyButton.DpadDown);
                Check(FocusedTarget().Area==graphicsDeviceButton,"D-pad reaches GPU & FPS");
                Press(JoyButton.DpadDown);
                for(int i=0;i<QualityNames.Length;i++)
                {
                    if(i>0) Press(JoyButton.DpadRight);
                    Press(JoyButton.A);
                    await Frame();
                    Check(quality==i && edgeMode==4,$"D-pad selects {QualityNames[i]} without changing AA");
                }
                Press(JoyButton.DpadDown);
                for(int i=EdgeNames.Length-1;i>=0;i--)
                {
                    if(i<EdgeNames.Length-1) Press(JoyButton.DpadLeft);
                    Press(JoyButton.A);
                    await Frame();
                    Check(edgeMode==i && quality==4,$"D-pad selects {EdgeNames[i]} without changing 3D quality");
                }
                await Capture("GraphicsPad");
                Press(JoyButton.B);
                Check(dialog==Dialog.None,"B closes graphics");
                GD.Print($"Graphics probe passed · {window.Size} · {window.Scaling3DScale:P0} · {EdgeLabel}");
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--display-probe"))
            {
                if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("Display probe needs a native window");
                Welcome();
                await Frame();
                async Task Mode(bool full)
                {
                    for(int i=0;i<60 && IsFullScreen!=full;i++) await Frame();
                    await ToSignal(GetTree().CreateTimer(1.0),SceneTreeTimer.SignalName.Timeout);
                    Check(IsFullScreen==full && fullScreenPreference==full,"full screen toggle");
                    using var config=new ConfigFile();
                    Check(config.Load(configPath)==Error.Ok && config.GetValue("app","fullscreen").AsBool()==full,
                        "full screen persisted");
                }
                Check(!IsFullScreen,"start display probe windowed");
                Check(!GetWindow().FullscreenShortcutEnabled,"only TrackLab handles fullscreen shortcuts");
                // Use the window's input path. Calling _Input directly misses the
                // engine fullscreen handler that runs before the game's handler.
                void DisplayShortcut(Key key, bool alt=false)
                {
                    foreach(bool pressed in new[]{true,false})
                        Input.ParseInputEvent(new InputEventKey{WindowId=GetWindow().GetWindowId(),
                            Pressed=pressed,AltPressed=alt,Keycode=key});
                    Input.FlushBufferedEvents();
                }
                DisplayShortcut(Key.F11);
                await Mode(true);
                GraphicsOptions();
                SetQuality(1);
                await Frame();
                RunBenchmark();
                var deadline=Time.GetTicksMsec()+45000;
                while(benchmarking && Time.GetTicksMsec()<deadline) await Frame();
                Check(resultFps>0 && resultP95>0 && dialog==Dialog.Graphics,"benchmark completion");
                GD.Print($"Benchmark · {resultLabel} · {resultFps:F1} fps · P95 {resultP95:F1} ms · {resultSlow} slow frames");
                await Capture("Benchmark");
                DisplayShortcut(Key.Enter,true);
                await Mode(false);
                Check(dialog==Dialog.Graphics,"mode keeps graphics panel");
                GraphicsOptions(); RequestExit(); await Frame();
                Check(confirmExit,"exit prompt");
                _Input(new InputEventKey{Pressed=true,Keycode=Key.Enter});
                Check(closing,"confirmed shutdown");
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                GD.Print("Display probe passed");
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--close-probe"))
            {
                StartSession();
                for(int i=0;i<75;i++) TickSession(.1);
                await ToSignal(GetTree().CreateTimer(.28),SceneTreeTimer.SignalName.Timeout);
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                GetWindow().PropagateNotification((int)NotificationWMCloseRequest);
                return;
            }
            var gridArgs=OS.GetCmdlineUserArgs();
            bool gridLow=gridArgs.Contains("--low-power"),gridNative=gridArgs.Contains("--quality=2");
            bool pairedGrid=gridArgs.Contains("--grid-probe") && (gridLow || gridNative);
            // The lamp sweep constructs every body. Keep it after a measured grid.
            if(!pairedGrid) VerifyLamps();
            if(OS.GetCmdlineUserArgs().Contains("--memory-probe"))
            {
                await VerifyMemory(Frame);
                BeginShutdown();
                return;
            }
            if(gridArgs.Contains("--grid-probe"))
            {
                if(pairedGrid)
                {
                    Check(gridLow!=gridNative && DisplayServer.GetName()!="headless",
                        "A measured grid needs one preset and a renderer");
                    // The grid owns the simulation clock during measured draws.
                    var gridWindow=GetWindow();
                    bool interrupted=!focused || !gridWindow.HasFocus();
                    void InterruptGrid()=>interrupted=true;
                    gridWindow.FocusExited+=InterruptGrid;
                    gridWindow.SizeChanged+=InterruptGrid;
                    SetProcess(false);
                    try { await VerifyGrid(Capture,gridLow); }
                    finally
                    {
                        SetProcess(true);
                        gridWindow.FocusExited-=InterruptGrid;
                        gridWindow.SizeChanged-=InterruptGrid;
                    }
                    Check(!interrupted,"Discard measured grid after focus loss or resize");
                    VerifyLamps();
                }
                else await VerifyGrid(Capture);
                GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
                BeginShutdown();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--gallery"))
            {
                await VerifyLensOcclusion();
                await VerifyFocus();
                Welcome(true);
                Check(music.Stream!=null && Math.Abs(music.Stream.GetLength()-Sting)<.05,"theme duration");
                while(studioAge<1f) await Frame();
                await Capture("KodeFoxx");
                async Task Scene(float t,string name)
                {
                    while (opening<t) await Frame();
                    await Capture(name);
                }
                await Scene(1.37f,"Intro-Design");
                await Scene(2.95f,"Intro-Livery");
                await Scene(4.06f,"Intro-Helmet");
                await Scene(4.98f,"Intro-Brakes");
                await Scene(5.86f,"Intro-Airport");
                await Scene(6.64f,"Intro-Corner");
                await Scene(7.74f,"Intro-Pass");
                await Scene(CupStart+.71f,"Intro-Brands");
                await Scene(DoningtonStart+.79f,"Intro-Donington");
                await Scene(MonsterStart+.83f,"Intro-Monster");
                await Scene(JumpStart+1.4f,"Intro-Jump");
                await Scene(JumpStart+FilmTouchdown+.30f,"Intro-Landing");
                await Scene(KyalamiStart+.88f,"Intro-Kyalami");
                await Scene(FilmPitStart+.56f,"Intro-PitHub");
                await Scene(FilmPitStart+1.77f,"Intro-PitRelease");
                await Scene(StormStart+.39f,"Intro-Sunset");
                await Scene(StormStart+2.32f,"Intro-Approach");
                await Scene(StormPass-.03f,"Intro-Trackside");
                await Scene(RainPeak-.08f,"Intro-Green");
                await Scene(RainPeak+KerbApex+.01f,"Intro-Kerb");
                await Scene(Incident+.31f,"Intro-Cockpit");
                await Scene(Incident+1.32f,"Intro-Slide");
                await Scene(Incident+FilmHit+.30f,"Intro-Impact");
                Check(filmCars[filmIndex][0].DetachedWheelCount==1,"film incident staged");
                await Scene(Reveal-.83f,"Intro");
                while(opening<Sting || orbitTime<.8f) await Frame();
                await Capture("Start");
                Open(Dialog.About); await Capture("About"); CancelDialog();
                GraphicsOptions(); await Capture("Graphics"); GraphicsOptions();
                EnterStudio();
                await Capture("Designer");
                await CaptureLineup();
                Open(Dialog.Library); await Capture("Library");
                Click(targets.Single(t=>t.Hint=="Copy track  ·  "+examples[0].Name).Area.GetCenter());
                Check(dialog==Dialog.Save && copySource?.Name==examples[0].Name,"example copy");
                await Capture("Copy"); CancelDialog();
                Check(dialog==Dialog.Library,"cancel copy returns to library");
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
                if(OS.GetCmdlineUserArgs().Contains("--brake-view"))
                {
                    PauseRace(true);
                    var transform=camera.GlobalTransform;
                    float angleBefore=camera.Fov;
                    model.BrakeHeat(1,1,55);
                    camera.SetPerspective(32,.1f,4000);
                    camera.LookAtFromPosition(model.ToGlobal(new(4,.7f,-2)),model.ToGlobal(new(0,.4f,-.5f)));
                    showingLineup=true;
                    await Capture("Brakes");
                    showingLineup=false;
                    camera.GlobalTransform=transform; camera.Fov=angleBefore;
                    PauseRace(false);
                }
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
                PauseRace(true); await Capture("Pause"); PauseRace(false);
                controlsTime=0;
                await Capture("Hotlap");
                playtest?.Write("marker","Live G and timing check · "+DrivingContext());
                Desk(0); await Capture("Session-log"); Desk(0);
                CameraMode(Chase.Aerial); await Capture("Aerial");
                CameraMode(Chase.Circuit); await Capture("Circuit");
                CameraMode(Chase.Director); await Capture("TV");
                for(int i=0;i<9;i++)
                {
                    for(int j=0;j<90;j++) TickSession(1d/30);
                    GD.Print($"TV angle {i} · {tvShot} held {tvAge:F1} s");
                    await Capture("TV-angle-"+i);
                }
                GiveOrder(PaceOrder.Push); await Capture("Pit-wall"); GiveOrder(PaceOrder.Plan);
                if(OS.GetCmdlineUserArgs().Contains("--brake-view"))
                {
                    CameraMode(Chase.Chase);
                    for(int i=0;i<30*90 && !(race.Brake>.25f && model.DiscGlow(0)>.48f);i++)
                        TickSession(1d/30);
                    Check(race.Brake>.25f && model.DiscGlow(0)>.48f,"visible disc under actual braking");
                    GD.Print($"On-track brake · input {race.Brake:P0} · {race.Speed*3.6f:F0} km/h · heat {model.DiscGlow(0):P0}");
                    PauseRace(true); showingLineup=true;
                    SetCinematicFocus(0,0,0);
                    camera.SetPerspective(29,.1f,4000);
                    camera.LookAtFromPosition(model.ToGlobal(new(5,.9f,-3)),model.ToGlobal(new(0,.45f,-.2f)));
                    await Capture("Braking-zone");
                    showingLineup=false; PauseRace(false);
                }
                EndSession();
                PrepareRace(); StartSession();
                Check(times.Best[0]>0 && race.Learned>0,"reload driver learning and record");
                EndSession();
                Switch(examples[3].Copy()); ApplyPalette(2); await Capture("Eifel-GP");
                Switch(examples[4].Copy()); ApplyPalette(3); await Capture("Spa");
                selected=4;
                ToggleElevation(); await Capture("Elevation"); ToggleElevation();
                PrepareRace(); ShowCar(CarClass.GT); StartSession(); CameraMode(Chase.Director);
                controlsTime=0;
                await Capture("TV-Headlights");
                Check(shown>=2 && focusScreen.Visible,"TV headlamps and focus");
                var tvStart=Time.GetTicksUsec();
                for(int i=0;i<120;i++)
                {
                    if(!DisplayServer.WindowCanDraw()) RenderingServer.ForceDraw(false);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                GD.Print($"TV scene with lamps over 120 frames {120000000.0/(Time.GetTicksUsec()-tvStart):F1} FPS");
                CameraMode(Chase.Chase);
                await Frame();
                Check(shown==0 && !focusScreen.Visible,"no TV effects after switching to chase");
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
            Check(studioLogo.GetWidth()>0 && titleLogo.GetWidth()==124 && Math.Abs(studioChime.Stream.GetLength()-StudioDuration-StudioTail)<.05,"studio assets");
            Check((studioAge<StudioDuration ? studioChime.Playing : music.Playing) && music.Stream!=null && Math.Abs(music.Stream.GetLength()-Sting)<.05,"intro and soundtrack");
            Skip();
            Check(!music.Playing && !studioChime.Playing,"skip stops both scores");
            _Input(new InputEventKey{Pressed=true,Keycode=Key.A});
            Check(dialog==Dialog.About,"About shortcut");
            _Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            Check(dialog==Dialog.None && home,"About returns to menu");
            GraphicsOptions(); SetQuality(0);
            Check(!useFocus && !useShadows && !useFlares && GetWindow().Scaling3DScale<1,"lighter graphics preset");
            SetQuality(2);
            Check(useFocus && useFlares && useShadows && GetWindow().Scaling3DScale==1,"native graphics preset");
            SetQuality(1); RunBenchmark();
            Check(benchmarking && dialog==Dialog.None,"start benchmark");
            _Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            Check(!benchmarking && home && dialog==Dialog.Graphics && resultFps==0,"cancel benchmark restores menu");
            GraphicsOptions(); RequestExit();
            _Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            Check(home && !closing && !confirmExit,"cancel exit at home");
            // A file in place of the profile folder simulates a failed write
            // without touching the actual profile or requiring permissions.
            var workingStore=store;
            var workingLog=playtest!;
            using(var faultLog=new RunLog(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"fault-probe")))
            {
                try
                {
                    store=new ProjectStore(workingLog.FilePath!);
                    playtest=faultLog;
                    saveDelay=0;
                    BeginShutdown();
                    Check(confirmExit && !closing && saveFailed,"keep unsaved work on failed exit");
                    _Input(new InputEventKey{Pressed=true,Keycode=Key.Enter});
                    Check(!closing && saveFailed && faultLog.Snapshot().Count(e=>e.Kind=="error")==2,
                        "Enter retries instead of discarding work");
                    CancelExit();
                    toastTime=0;
                }
                finally { store=workingStore; playtest=workingLog; }
            }
            playtest.Write("test","Blocked autosave and retry both reported the simulated write failure");
            _Notification((int)NotificationApplicationFocusOut);
            _Notification((int)NotificationApplicationFocusIn);
            Check(!saveFailed && store.LoadSession()?.Name==track.Name,"retry after storage recovers");
            Check(opening==Sting && film==null && cast.Count==0 && !music.Playing,"skip intro and restore original scene");
            EnterStudio();
            muted=true;
            Welcome(true);
            Check(!studioChime.Playing && !music.Playing,"studio splash respects mute");
            UpdateWelcome(StudioDuration);
            Check(!music.Playing && studioAge==StudioDuration,"intro respects mute");
            VerifyOpening();
            Skip();
            muted=false;
            EnterStudio();
            PrepareRace(); await Frame();
            Vector2 origin=(Size-new Vector2(1030,690))/2+new Vector2(30,0);
            foreach(int i in new[]{2,0,3,1})
            {
                int engineerBefore=EngineerSpeaker;
                Click(origin+new Vector2(355,47)); await Frame();
                Click(origin+new Vector2(355,102+42*i)); await Frame();
                Check(DriverSpeaker==i && EngineerSpeaker==engineerBefore && femaleDriver==(i>=2)
                    && inspectDriver && previewCar!.DriverHead.IsFinite(),"driver voice "+RadioNames[i]);
            }
            foreach(int i in new[]{0,2,1,TrackAudio.GpSpeaker,TrackAudio.GpFemaleSpeaker,3})
            {
                Click(origin+new Vector2(613,47)); await Frame();
                Click(origin+new Vector2(613,102+42*i));
                if(i>=TrackAudio.GpSpeaker) await WaitForSpeech();
                await Frame();
                Check(EngineerSpeaker==i && DriverSpeaker==1 && femaleEngineer==(i is 2 or 3 or TrackAudio.GpFemaleSpeaker),
                    "engineer voice "+RadioNames[i]);
                if(i>=TrackAudio.GpSpeaker)
                {
                    PickSpeaker(i,true);
                    Check(DriverSpeaker==1,"engineer unavailable as driver");
                    SelectEngineer(0);
                    Preferences(System.IO.Path.GetDirectoryName(configPath)!);
                    Check(EngineerSpeaker==i && DriverSpeaker==1,"GP and driver preferences reload");
                }
            }
            foreach(int listen in new[]{525,887})
            {
                sound.StopVoice();
                Click(origin+new Vector2(listen,19));
                await WaitForSpeech();
                Check(sound.SpeechPlaying && DriverSpeaker==1 && EngineerSpeaker==3,
                    "listen to selected speaker without changing the garage");
            }
            sound.StopVoice();
            using(var voicesSaved=new ConfigFile())
            {
                Check(voicesSaved.Load(configPath)==Error.Ok && voicesSaved.GetValue("app","alternate_driver",false).AsBool()
                    && voicesSaved.GetValue("app","alternate_engineer",false).AsBool()
                    && !voicesSaved.GetValue("app","gp_engineer",true).AsBool(),"persist alternate radio speakers");
            }
            ToggleMix(); await Frame(); Check(mixOpen,"open mix desk");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Mix-desk");
            var mixOrigin=(Size-new Vector2(882,548))*.5f;
            Click(mixOrigin+new Vector2(775,144)); await Frame();
            Check(song==1 && fullSong.Playing,"menu song playback");
            Check(workshop.Stream!=null && uiVoices.All(p=>p.Stream!=null),"garage and interface samples");
            for(int i=0;i<4;i++) Check(Math.Abs(arrangement.GetSyncStream(i).GetLength()-30)<.01,"synchronized layers");
            Click(mixOrigin+new Vector2(630,414)); await Frame();
            Check(raceMusic,"optional race playlist");
            Click(mixOrigin+new Vector2(525,274)); await Frame();
            Check(song==0,"layered arrangement");
            AdjustMix(4,.59f); ToggleMix(); await Frame();
            using(var cfg=new ConfigFile())
            {
                cfg.Load(configPath);
                Check(cfg.GetValue("audio","race_music").AsBool() && Math.Abs(cfg.GetValue("audio",MixKeys[4]).AsDouble()-.59)<.001,"saved mix");
            }
            DefaultMix();
            Click(origin+new Vector2(431,438)); await Frame();
            // Select the GT tab by its place in the current class list.
            Click(origin+new Vector2(548f*(Array.IndexOf(ClassOrder,CarClass.GT)+.5f)/ClassOrder.Length,116)); await Frame();
            Click(origin+new Vector2(478,527)); await Frame();
            Click(origin+new Vector2(775,400)); await Frame();
            Check(carClass==CarClass.GT && Variant==2 && Pattern==1,"garage model and pattern");
            Click(origin+new Vector2(775,358)); await Frame();
            Check(Pattern==Garage.Comet && new Garage(System.IO.Path.GetDirectoryName(configPath)!).Pattern(1)==Garage.Comet,
                "GT Comet swatch and saved selection");
            var comet=targets.Last(t=>t.Pad==PadFocus.Item && t.Area.HasPoint(origin+new Vector2(775,358))).Area;
            padArea=comet;
            MovePadFocus(Vector2.Right);
            Check(padArea!=comet && padArea.GetCenter().Y==comet.GetCenter().Y,$"Comet to reset {comet} -> {padArea}");
            MovePadFocus(Vector2.Left);
            Check(padArea==comet,"reset to Comet");
            padArea=default;
            Click(origin+new Vector2(775,400)); await Frame();
            Check(Pattern==1,"switch back from Comet");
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
            await WaitForSpeech();
            Check(sound.SpeechPlaying,"opening radio playing");
            int stands=AudioServer.GetBusIndex("TrackLab crowd");
            Check(stands>=0 && AudioServer.GetBusSend(stands)==TrackAudio.ProgramBus,"independent stand microphones");
            AdjustMix(3,.5f);
            sound.MixVoice(.1f);
            Check(Math.Abs(AudioServer.GetBusVolumeDb(stands)-Mathf.LinearToDb(.5f))<.01f &&
                sound.CrowdDuckDb < -5,"crowd fader and radio ducking");
            CheckRaceMusic(speaking:true);
            float releasing=TrackAudio.RadioEnvelope(sound.CrowdDuckDb,false,.1f);
            Check(releasing>sound.CrowdDuckDb && releasing<0 &&
                TrackAudio.RadioEnvelope(releasing,false,2f)==0,"gradual music return after speech");
            AdjustMix(3,1);
            var caption=transmission;
            PauseRace(true); PauseRace(false);
            Check(sound.SpeechPlaying && transmission==caption,"paused call can resume");
            SoundToggle();
            Check(sound.CrowdPaused && sound.CrowdDuckDb==0,"muted stands and cleared radio duck");
            SoundToggle();
            Check(!sound.CrowdPaused,"stands resume after mute");
            Check(!muted && !sound.SpeechPlaying && transmission==caption,"mute dismisses stale voice only");
            CheckRaceMusic(speaking:false);
            TickSession(.1); RaceInput(new InputEventKey{Keycode=Key.Space});
            Check(!race.AutoDrive,"brake takeover");
            SwitchDriver(); for (int i=0;i<60;i++) TickSession(.1);
            Check(race.Speed>0,"AI drive");
            CameraMode(Chase.Chase);
            int filter=broadcast;
            for(int i=0;i<Math.Max(CameraNames.Length,BroadcastNames.Length);i++)
            {
                if(i<CameraNames.Length) RaceInput(new InputEventKey{Keycode=Key.C});
                if(i<BroadcastNames.Length) RaceInput(new InputEventKey{Keycode=Key.V});
                TickSession(.1);
                Check(camera.GlobalTransform.IsFinite(),"finite camera");
            }
            Check(angle==Chase.Chase && broadcast==filter,"camera and broadcast cycle");
            Check(!menuTrack.Playing,"menu music stops during lap");
            Desk(0); await Frame();
            Check(deskOpen && filtered.Any(e=>e.Kind=="radio"),"radio in live session log");
            Desk(0);
            if(OS.GetCmdlineUserArgs().Contains("--tyre-probe")) await VerifyTyreAudio();
            RaceInput(new InputEventKey{Keycode=Key.Key4});
            Check(race.Order==PaceOrder.Qualifying && race.QualifyingQueued,"radio qualifying call on out lap");
            RaceInput(new InputEventKey{Keycode=Key.Key2});
            Check(race.Order==PaceOrder.Conserve && !race.QualifyingQueued,"radio conserve");
            RaceInput(new InputEventKey{Keycode=Key.Key3});
            Check(race.Order==PaceOrder.Push,"radio push");
            RaceInput(new InputEventKey{Keycode=Key.Key1});
            Check(race.Order==PaceOrder.Plan,"radio plan");
            GiveOrder(PaceOrder.Qualifying);
            SwitchDriver(); GiveOrder(PaceOrder.Push);
            Check(race.Order==PaceOrder.Plan && !race.QualifyingQueued,"manual takeover clears pending orders");
            SwitchDriver();
            foreach(string cue in new[]{"lapbest","offpace","slow2","strong1","checkdriver","thanks","pushing"})
            {
                string last="";
                for(int take=0;take<24;take++)
                {
                    var (id,subtitle)=sound.ChooseDialogue(cue);
                    Check(id!=last && subtitle.Length>0,"no consecutive identical "+cue+" readings");
                    last=id;
                }
            }
            for(int voice=0;voice<RadioNames.Length;voice++)
            {
                using var orders=sound.RenderSpeech("paceplan pacecare pacepush pacequali pacenext understood pushing building stintlaps 3",voice);
                Check(orders.GetLength()>5,"spoken order bank");
            }
            _Input(new InputEventKey { Keycode=Key.F8, Pressed=true });
            Desk(0); await Frame();
            Click(DeskArea.Position+new Vector2(409,126)); await Frame();
            Check(logFilter==MarksFilter && filtered.Length>0,"F9 marker list");
            Click(DeskArea.End-new Vector2(200,34));
            if(pendingReport!=null) await pendingReport;
            PollDesk(0); await Frame();
            Check(report!=null && report.Contains(BuildInfo.Id) && report.Contains("Formula") &&
                report.Contains("Camera Chase") && !copiedReport,"private marker preview");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Marker-report");
            CloseReport();
            await Frame();
            Click(DeskArea.Position+new Vector2(346,82));
            if(pendingReport!=null) await pendingReport;
            PollDesk(0); await Frame();
            Check(report!=null && report.Contains(BuildInfo.Id) && report.Contains("Pad takeovers") &&
                report.Contains("F8 markers") && !copiedReport,"launch playtest summary preview");
            if(DisplayServer.GetName()!="headless") await Capture("Playtest-summary");
            CloseReport(); logFilter=0; Desk(0);
            multiplier=8;
            for (int i=0;i<600 && race.Lap<3;i++) TickSession(.1);
            Check(race.Lap>=3 && race.BestLap>0,"timed lap through the gameplay loop");
            multiplier=1;
            CameraMode(Chase.Director);
            float minPitch=1,maxPitch=1,panLeft=0,panRight=0,wet=0,braking=0;
            float previousCrowdPan=0;
            for(int i=0;i<600;i++)
            {
                TickSession(1.0/30);
                SampleFocusMotion(i);
                Check(float.IsFinite(sound.CrowdPan) && sound.CrowdLevel>0 &&
                    (!OnTripod(tvShot) || tvAge<1 || Math.Abs(sound.CrowdPan-previousCrowdPan)<.006f),
                    "grandstand sound stays with the fixed camera");
                previousCrowdPan=sound.CrowdPan;
                Check(camera.GlobalTransform.IsFinite() && float.IsFinite(sound.BroadcastGain),"finite TV camera and microphone");
                minPitch=Math.Min(minPitch,sound.BroadcastPitch); maxPitch=Math.Max(maxPitch,sound.BroadcastPitch);
                panLeft=Math.Min(panLeft,sound.BroadcastPan); panRight=Math.Max(panRight,sound.BroadcastPan);
                wet=Math.Max(wet,sound.BroadcastWet); braking=Math.Max(braking,sound.BroadcastBrake);
            }
            GD.Print(FormattableString.Invariant($"TV mix · pitch {minPitch:F2} to {maxPitch:F2} · pan {panLeft:F2} to {panRight:F2} · wet {wet:F2} · brake {braking:F2}"));
            Check(wet>.03f && braking>.01f && minPitch<.98f && maxPitch>1.02f && panLeft<-.25f && panRight>.25f,"TV approach, pass and braking");
            CameraMode(Chase.Chase);
            TickSession(.04);
            Check(sound.BroadcastWet==0 && sound.BroadcastPitch==1 && sound.BroadcastPan==0,"reset listener on return to chase");
            multiplier=8;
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
            VerifySuspensionAndCones();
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
            Check(SpokenTime(78.5681f,true)=="1 18 point 5 6 8" && SpokenTime(65.0042f,true)=="1 0 5 point 0 0 4","spoken lap clocks");
            for(int voice=0;voice<RadioNames.Length;voice++)
            {
                using var clip=sound.RenderSpeech("lapbest 1 18 point 5 6 8",voice);
                Check(clip.GetLength()>2 && clip.Data.Length>64000,"radio samples");
                if(voice==2 && OS.GetCmdlineUserArgs().Contains("--gallery"))
                    clip.SaveToWav(ProbePath("Builds/TrackLab-Radio.wav"));
            }
            // Drive the same run-off as the demonstration film, from a cold
            // profile so a prior test's pace corrections cannot move the hit.
            autopilot=true;
            recordIncident=true;
            toastTime=0;
            StartSession();
            race.LoadLearning(new float[race.ExportLearning().Length]);
            Check(race.SetFirstLapTimed(false),"reproducible warm-up before impact");
            for(int i=0;i<120*380 && race.Lap<2;i++) race.Step(StepTime,0,0,0);
            SyncCapture();
            // Same dual wheel-loss scenario as the finite-barrier signal fixture.
            for(int i=0;i<560;i++) TickSession(StepTime);
            SwitchDriver();
            for(int i=0;i<430 && !race.NeedsRecovery;i++) TickSession(StepTime);
            Check(race.NeedsRecovery && model.DetachedWheelCount>0 && model.TornTyreCount>0 && model.CrushAmount>.3f,"severe crash, wheel loss and deformation");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Wreck");
            for(int i=0;i<82 && !inRecovery;i++) TickSession(.1);
            Check(inRecovery && doubleCar!=null && historyCount==historyFrames.Length && coastCount>0 &&
                afterContact[coastCount-1].Point==race.Position && afterContact[coastCount-1].Speed==0,"physics replay to rest");
            int firstShot=recoveryShot,firstFleet=recoveryFleet;
            float stopped=race.LapTime;
            while(reel<ContactCut*.78f) TickSession(.05);
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Impact-replay");
            if(OS.GetCmdlineUserArgs().Contains("--gallery"))
            {
                while(reel<(TruckCut+LiftCut)*.5f) TickSession(.05);
                await Capture("Recovery-lights");
            }
            while(reel<(LiftCut+DriveCut)*.5f) TickSession(.05);
            Check(rig!=null && model.Visible && race.LapTime==stopped && model.Position.Y>wreckAt.Origin.Y+1 && camera.GlobalTransform.IsFinite(),"lift and frozen clock");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Recovery");
            while(reel<(PitCut+UnloadCut)*.5f) TickSession(.05);
            Check(model.Position.DistanceTo(OnDeck().Origin)<.02f,"loaded chassis remains on bed");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Tow-pits");
            while(reel<UnloadCut+.33f*(GarageCut-UnloadCut)) TickSession(.05);
            Check(model.Position.Y>OnDeck().Origin.Y+.4f,"crane lifts chassis clear of deck at pit bay");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Tow-unload");
            var stoppedCarrier=rig!.Position;
            for(int i=0;i<30 && !backInPit;i++) TickSession(.1);
            Check(backInPit && race.Phase=="PIT BOX","garage prompt");
            var bay=PitBay.For(layout);
            Check(World(bay.Position,world.HeightAt(bay.Position)).DistanceTo(model.Position)<.01f &&
                rig.Position.DistanceTo(stoppedCarrier)>1 && model.Position.DistanceTo(OnDeck().Origin)>3 &&
                System.Numerics.Vector2.Distance(race.Position,bay.Position)<.01f,
                "crane unloads chassis into service square and flatbed rolls clear");
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Garage-return");
            recordIncident=false;
            RaceInput(new InputEventKey{Keycode=Key.Enter});
            Check(!inRecovery && rig==null && race.Damage==0 && race.Phase=="PIT BOX","post-recovery restart");
            Check(times.Best[0]>0 && race.Learned>0,"restored timing after incident");
            // The optional demonstration goes through the normal collision
            // and recovery, preserving the player's current records.
            var beforeDemo=race.ExportLearning();
            float bestBefore=times.Best[0];
            PauseRace(true); AskCrash();
            Check(recoveryPrompt==RecoveryPrompt.Crash,"force crash requires confirmation");
            RaceInput(new InputEventKey{Keycode=Key.Escape});
            Check(!ConfirmingRecovery && racePaused && !race.StagingCrash,"cancel stunt without changing run");
            AskCrash(); ConfirmCrash();
            Check(!racePaused && race.StagingCrash && race.Phase=="STUNT","stage crash");
            for(int i=0;i<140 && !inRecovery;i++) TickSession(.1);
            Check(recoveryShot!=firstShot && recoveryFleet!=firstFleet,"replay and recovery variation");
            Check(inRecovery && race.NeedsRecovery && race.ExportLearning().SequenceEqual(beforeDemo) &&
                times.Best[0]==bestBefore,"forced incident preserves learning and records");
            RecoveryInput(Key.Space);
            RecoveryInput(Key.Enter);
            Check(!inRecovery && race.Damage==0 && !race.StagingCrash,"resume after crash demo");
            Check(times.Best[0]==bestBefore,"record preserved after tow");
            // Another incident, this time skipping before the lift.
            race.LoadLearning(new float[race.ExportLearning().Length]);
            race.AutoDrive=autopilot=true;
            Check(race.SetFirstLapTimed(false),"repeat impact preparation after tow");
            for(int i=0;i<120*380 && race.Lap<2;i++) race.Step(StepTime,0,0,0);
            SyncCapture();
            recordIncident=true;
            for(int i=0;i<240;i++) TickSession(StepTime);
            SwitchDriver();
            for(int i=0;i<108 && !inRecovery;i++) TickSession(.1);
            Check(inRecovery && shotNumber==3 && model.DetachedWheelCount==2,"alternate replay and two lost wheels");
            RecoveryInput(Key.Space);
            Check(backInPit && race.Damage==0,"skip tow");
            recordIncident=false;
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
            Click(new Vector2(Size.X-22-114-20,Header+258));
            Check(!track.AutoKerbs,"toggle kerbs");
            SetKerb(2,KerbMode.Both);
            Check(layout.Road.Any(s => s.LeftKerb && s.RightKerb),"manual kerbs");
            Switch(new Circuit {Closed=true,Points=[
                new Knot(0,0,20),new Knot(140,0,20,Elevation:50),
                new Knot(140,75,20,Elevation:50),new Knot(0,75,20)]});
            PrepareRace(); ShowCar(CarClass.Truck); await Frame();
            var startButton=Hit(origin+new Vector2(854,635));
            if(OS.GetCmdlineUserArgs().Contains("--gallery")) await Capture("Pitch-check");
            Check(dialog==Dialog.Setup && startButton is { Click:null } && !Vehicle.CanLaunch(layout,CarClass.Truck,program),"impossible pit launch is explained");
            ShowCar(CarClass.Formula); await Frame();
            Check(Hit(origin+new Vector2(854,635))?.Click!=null,"switching to a viable class restores launch");
            Open(Dialog.None);
            Switch(new Circuit());
            await Frame();
            foreach (var p in new Vector2[]{new(250,220),new(720,235),new(730,525),new(275,533),new(250,220)}) Click(p);
            Check(track.Closed && !layout.Intersects && layout.Pit.Length>0,"draw and close");
            Click(Project(OnLap(layout.StartDistance)),true);
            Check(track.Points.Count==5,"double-click insert");
            Delete(selected); Check(track.Points.Count==4,"remove point");
            Open(Dialog.Save); nameBox.Text="Editor test"; Save();
            Check(store.Load("Editor test")?.Points.Count==4 && store.LoadSession()?.Closed==true,"save and reopen");
            if (OS.GetCmdlineUserArgs().Contains("--archive-probe"))
            {
                Check(telemetry is { Available:true },"packaged SQLite provider is unavailable");
                var sessions=await telemetry!.Runs();
                Check(sessions.Any(s=>s.Build==BuildInfo.Id),"packaged SQLite run not saved");
                bool sawData=false;
                foreach(var run in sessions)
                    if((await telemetry.Load(run)).Samples.Length>0) { sawData=true; break; }
                Check(sawData,"packaged SQLite samples not readable");
                GD.Print("TRACKLAB_PACKAGED_CHECKS=radio-4,sqlite,save-reopen");
            }
            _Input(new InputEventKey{Pressed=true,CtrlPressed=true,Keycode=Key.D});
            Check(dialog==Dialog.Save && nameBox.Text=="Editor test copy","suggest copy name");
            nameBox.Text="Editor test"; Save();
            Check(dialog==Dialog.Save,"copy cannot overwrite its source");
            nameBox.Text="Editor test copy"; Save();
            Check(track.Name=="Editor test copy" && store.Load(track.Name)?.Closed==true &&
                store.LoadSession()?.Name==track.Name,"save and edit copy");
            Undo();
            Check(track.Name=="Editor test" && store.Load("Editor test copy")!=null,"undo to original");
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
            Check(Logged("stunt","Force crash") && Logged("pace","Qualifying") && Logged("display","3D scale"),
                "stunt, pit wall and display log");
            Check(Logged("startup",BuildInfo.Id),"logged launch build");
            Check(Logged("session","layout="),"logged hotlap");
            Check(Logged("camera","camera=Aerial"),"logged camera selection");
            Check(Logged("driver","driver=manual"),"logged driver takeover");
            Check(Logged("marker","camera=Chase"),"logged F8 marker in driving context");
            Check(Logged("sector","S2") && Logged("tyres","scrub="),"live splits and tyre feedback logged");
            Check(Logged("impact","parts=") && Logged("driver-error","offsetM="),"logged impact and driver corrections");
            Check(Logged("recovery","Back in garage") && Logged("radio","impactcheck") &&
                Logged("radio","flatbed") && Logged("radio","garagecheck"),"engineer stays on the radio through recovery");
            Check(Logged("radio","· box") && Logged("radio","· copy") && Logged("flag","Green")
                && Logged("marker","peakG="),"radio, flags and G readings");
            Check(Logged("lap","Lap 2 · valid") && Logged("lap","splits ") && Logged("pit","phase=SERVICE"),
                "playtest log includes timed crossing, sector times and service");
            if (probe)
            {
                Check(Logged("warning",testWarning),"logged Godot warning probe");
                Check(Logged("error",testError),"logged managed exception probe");
            }
            GD.Print("TrackLab editor smoke test passed");
            BeginShutdown();
        }
        catch (Exception ex) { GD.PushError(ex.ToString()); GetTree().Quit(1); }
    }
}

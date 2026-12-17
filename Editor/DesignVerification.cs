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
        Click(MapCentre+new Vector2(-85,Header+38-MapCentre.Y));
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
            var card=targets.SingleOrDefault(t=>t.Hint=="Open example  ·  "+name);
            Check(card.Click!=null,"missing example card for "+name);
            Check(GetViewportRect().Encloses(card.Area),"example card clipped");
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
        GraphicsOptions();
        ControllerOptions();
        await Shot("Controller");
        ControllerOptions();
        GraphicsOptions();
        VerifyPadInput();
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
            return HandlePad(e);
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
        Send(JoyButton.B); await frame();
        Check(dialog==Dialog.None && padArea==hotlap,"back from settings");
        await capture("Pad-Home");
        Send(JoyButton.A); Send(JoyButton.A);
        Check(dialog==Dialog.Setup && view!=View.Race,"stale button after screen change");
        await frame();
        var initial=carClass;
        Send(JoyButton.RightShoulder); Check(carClass!=initial,"next class");
        Send(JoyButton.LeftShoulder); Send(JoyButton.Y);
        Check(carClass==initial && !autopilot,"previous class and manual choice");
        Send(JoyButton.Y);
        await capture("Pad-Garage");
        Send(JoyButton.A); await frame();
        Check(view==View.Race && race.AutoDrive && !racePaused,"start AI hotlap");
        Send(JoyButton.Start); await frame();
        Check(racePaused,"pause on track");
        await capture("Pad-Pause");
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

    void VerifyPadInput()
    {
        void Check(bool success,string reason)
        {
            if (!success) throw new InvalidOperationException("Controller · "+reason);
        }
        StartSession();
        selectedPad=-1;
        padSlot=0;
        padGuid="";
        ConnectPad([new(2,"unmapped",false),new(3,"xbox-bluetooth",true)]);
        Check(selectedPad==3 && padSlot==1,"prefer the mapped pad over an unknown device");
        multiplier=8;
        float steer=0, gas=0, brake=0;
        void Poll(float stick, float left, float right)
        {
            steer=gas=brake=0;
            DriveWithPad(PadValues(stick,new(left,right)),ref steer,ref gas,ref brake);
        }
        void Press(Key code)
        {
            using var e=new InputEventKey{Keycode=code,Pressed=true};
            _Input(e);
        }
        void Send(int id,JoyButton button)
        {
            using var e=new InputEventJoypadButton { Device=id, Pressed=true, ButtonIndex=button };
            HandlePad(e);
        }
        Poll(.95f,0,0);
        Check(race.AutoDrive && multiplier==8,"held input took over before neutral");
        for (int i=0;i<60;i++) Poll(.11f,.016f,.03f);
        Check(race.AutoDrive && multiplier==8,"small drift interrupted the AI");
        Poll(-.6f,0,.8f);
        Check(!race.AutoDrive && race.GamepadDriving && multiplier==1 && steer<-.4f && gas>.7f && brake==0,"deliberate handoff");
        AssignButton(2,JoyButton.X);
        Check(padButtons[1]==JoyButton.Start && padButtons[2]==JoyButton.X,"button collision");
        Send(2,JoyButton.X);
        Check(!racePaused,"another pad paused the race");
        Send(3,JoyButton.X);
        Check(racePaused,"remapped pause ignored");
        Send(3,JoyButton.X);
        Press(Key.F9);
        Poll(-.6f,0,.8f);
        Check(deskOpen && deskTab==0 && !racePaused && steer<-.4f && gas>.7f,"live log interrupted manual input");
        Press(Key.F7);
        Poll(.7f,.9f,0);
        Check(deskOpen && deskTab==1 && steer>.5f && brake>.8f && gas==0,"flag guide interrupted braking");
        var cameraBefore=angle;
        Send(3,JoyButton.Y); Send(3,JoyButton.Back);
        Check(!race.AutoDrive && angle==cameraBefore,"panel leaked camera or driver shortcut");
        Send(3,JoyButton.X);
        Check(racePaused && !deskOpen,"pause unavailable in the flag guide");
        Press(Key.F9);
        Send(3,JoyButton.X);
        Check(racePaused && !deskOpen,"closing a paused log resumed the car");
        Send(3,JoyButton.X);
        Poll(.7f,.9f,0);
        Check(!racePaused && steer>.5f && brake>.8f,"resume dropped held manual controls");
        Send(3,JoyButton.Back);
        Check(!racePaused && race.AutoDrive && !race.GamepadDriving,"remapped resume and AI handoff");
        Poll(-.6f,0,.8f);
        Check(race.AutoDrive,"held trigger took control back from the AI");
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
        Poll(0,.1f,.2f);
        Poll(-.6f,.1f,.93f);
        Check(steer<-.4f && gas>.99f && brake==0,"calibration lost on reconnect");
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
        ChoosePad(pair,1);
        Check(stickDead==.14f && triggerRest==Vector2.Zero && triggerFull==Vector2.One,
            "second pad inherited the first pad's calibration");
        stickDead=.08f;
        CalibratePad(new(.05f,0)); CalibratePad(new(.95f,1));
        CalibratePad(new(.05f,0)); CalibratePad(new(.06f,.8f));
        Check(triggerFull==new Vector2(.95f,1),"failed calibration changed saved values");
        ChoosePad(pair,-1);
        ChoosePad(pair,0);
        Check(stickDead==.21f && triggerRest==new Vector2(.12f,.1f) &&
            triggerFull==new Vector2(.88f,.9f),"restoring the first pad after keyboard-only");
        ChoosePad(pair,1);
        Check(stickDead==.08f && triggerRest==new Vector2(.05f,0) &&
            triggerFull==new Vector2(.95f,1),"restoring the second pad");
        PadConnection(8,false);
        ConnectPad([pair[0]]);
        Check(selectedPad==-1,"missing second pad claimed the first controller");
        ConnectPad([new(6,"other",true),pair[0],pair[1]],8);
        Check(selectedPad==8 && padSlot==2 && stickDead==.08f,"second pad after unrelated device reorder");
        ChoosePad(pair,-1);
        Press(Key.F10); Press(Key.Escape);
        Check(dialog==Dialog.None && racePaused,"keyboard settings resumed a disconnected manual car");
        EndSession();
        GD.Print("Simulated controller handoff and disconnect passed · Bluetooth reorder, neutral and calibration");
    }
}

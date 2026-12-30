using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    enum PadFocus { None, Item, Initial }
    readonly record struct Target(Rect2 Area, Action? Click, string Hint, PadFocus Pad);
    readonly List<Target> targets = new();
    Target? Hit(Vector2 p)
    {
        for (int i = targets.Count-1; i >= 0; i--)
            if (targets[i].Area.HasPoint(p)) return targets[i];
        return null;
    }
    int Handle(Vector2 p)
    {
        if (hidePoints) return -1;
        float best = 18*18;
        int found = -1;
        for (int i=0; i<apex.Length; i++)
        {
            float d = p.DistanceSquaredTo(Project(apex[i]));
            if (d < best) { found = i; best = d; }
        }
        return found;
    }
    int PickRoad(Vector2 pos, float range = 15)
    {
        float best = float.PositiveInfinity;
        V p = Ground(pos);
        int found = -1;
        for (int i=0; i<layout.Road.Length-1; i++)
        {
            float d = V.DistanceSquared(layout.Road[i].Position,p);
            float radius=Math.Max(range/zoom,layout.Road[i].Width/2+3);
            if (d < best && d<radius*radius) { best = d; found = i; }
        }
        return found;
    }
    public override void _GuiInput(InputEvent e)
    {
        if(!confirmExit && (playback!=null || libraryOpen)) return;
        if(bootStep!=0) return;
        if((circuitFlyover || loadingVenue!=null) && !confirmExit) return;
        if(DismissVenueCover(e)) return;
        if(closing || benchmarking || tvTest && !tvInteractive) return;
        if (!confirmExit && MixInput(e)) return;
        if (!confirmExit && deskOpen && DeskInput(e)) return;
        if(controllerOpen && TuneDrag(e)) return;
        if(WorkshopPointer(e)) { AcceptEvent(); return; }
        if(PanMenu(e)) { AcceptEvent(); return; }
        if (e is InputEventMouseMotion m)
        {
            if(lapScreen) LapMap.FollowMouse();
            if(dialog==Dialog.Telemetry && reviewTab==ReviewTab.Times) historyMap?.FollowMouse();
            if(dialog==Dialog.Telemetry && reviewTab==ReviewTab.Graphs && m.Relative.LengthSquared()>0)
                historyGraphCursor=-1;
            if(racePaused) sessionMap?.FollowMouse();
            if (view==View.Race && pointer.DistanceSquaredTo(m.Position)>.1f) controlsTime=3.6f;
            pointer = m.Position;
            if(lapScreen && rangeDragging && !confirmExit) MoveLapRange();
            still = 0;
            if (drag != Drag.None) UpdateDrag(m.ShiftPressed);
            lastPointer = pointer;
            QueueRedraw();
            return;
        }
        if ((home || view==View.Race) && e is not InputEventMouseButton) return;
        if (e is InputEventMagnifyGesture pinch && drag==Drag.None && dialog == Dialog.None &&
            Canvas.HasPoint(pinch.Position) && Hit(pinch.Position)==null)
            ZoomAt(pinch.Factor, pinch.Position);
        if (e is InputEventPanGesture swipe && drag==Drag.None && dialog == Dialog.None &&
            Canvas.HasPoint(swipe.Position) && Hit(swipe.Position)==null)
            Pan(-swipe.Delta * 18);
        if (e is not InputEventMouseButton click) return;
        pointer = lastPointer = click.Position;
        still = 0;
        QueueRedraw();
        if(lapScreen && !confirmExit && !mixOpen && !deskOpen && HandleLapRange(click)) return;
        if (!click.Pressed)
        {
            if (click.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle) FinishDrag();
            return;
        }
        if (drag != Drag.None) return;
        // A press can arrive before the first draw or after a fullscreen resize.
        // The entire intro is clickable, even if the previous hit targets are stale.
        if (home && opening<Sting && !confirmExit && !deskOpen && dialog==Dialog.None &&
            click.ButtonIndex==MouseButton.Left)
        {
            targets.Clear();
            Skip(IntroSkip.Pointer);
            return;
        }
        if (!confirmExit && view==View.Race && !racePaused && controlsTime<=0 && !deskOpen && !inRecovery && Hit(pointer)==null)
        {
            controlsTime=3.6f;
            return;
        }
        if(lapScreen && listRect.HasPoint(pointer) && !confirmExit && click.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
        {
            ScrollLaps(click.ButtonIndex==MouseButton.WheelDown?1:-1);
            return;
        }
        if (Hit(pointer) is { } target)
        {
            if (click.ButtonIndex == MouseButton.Left) Activate(target);
            return;
        }
        if (confirmExit || home || view==View.Race || dialog != Dialog.None || !Canvas.HasPoint(pointer) || view == View.Lap) return;
        switch (click.ButtonIndex)
        {
            case MouseButton.WheelUp:
            case MouseButton.WheelDown:
                float sign = click.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
                ZoomAt(MathF.Pow(1.16f,sign*(click.Factor > 0 ? click.Factor : 1)), pointer);
                return;
            case MouseButton.Middle: case MouseButton.Right: drag = Drag.Pan; return;
            case MouseButton.Left: break;
            default: return;
        }
        if (Input.IsKeyPressed(Key.Space) || (Plan && mode == Mode.Pan)) { drag = Drag.Pan; return; }
        if (view == View.Orbit) { drag = Drag.Orbit; return; }
        if(mode==Mode.Sculpt) { SculptAt(Ground(pointer)); return; }
        if (mode==Mode.Props) { PropPress(); return; }
        if (mode==Mode.Calibrate) { MeasureReference(); return; }
        if (mode==Mode.Align)
        {
            if(mapVisible) { mapBefore=mapState; drag=Drag.Align; }
            return;
        }
        int handle = Handle(pointer), sample = PickRoad(pointer);
        int segment = sample >= 0 ? layout.Road[sample].Segment : -1;
        if (mode == Mode.Chicane)
        {
            if (!Chicane.TryStart(track,layout,sample,out chicane,out string reason))
            {
                LogDesign($"Road edit rejected · chicane · reason={reason}");
                Notify(reason);
            }
            else { toastTime = 0; BeginDrag(Drag.Chicane); }
            return;
        }
        if (mode == Mode.Pit)
        {
            if (segment < 0 || !track.Closed)
            {
                LogDesign("Road edit rejected · pit straight · reason=select a straight on a closed circuit");
                Notify("Select a straight on a closed circuit");
                return;
            }
            Change(() => { track.PitSegment = segment; track.PitEntryDistance=track.PitExitDistance=null; track.PitEnabled = true; });
            SetMode(Mode.Edit);
            LogDesign($"Road edit · pit straight span={segment+1} pitLength={Number(layout.Pit.Length>0?layout.Pit[^1].Distance:0)}m");
            if (layout.Pit.Length == 0) Notify("Lengthen the straight for the pit lane");
            return;
        }
        if (mode == Mode.Kerbs)
        {
            if (sample < 0 && handle < 0) { Notify("Click a road edge near a corner"); return; }
            int next = (segment + 1) % apex.Length;
            V p = Ground(pointer);
            selected = handle >= 0 ? handle :
                V.DistanceSquared(p,apex[segment]) <= V.DistanceSquared(p,apex[next]) ? segment : next;
            if (click.ShiftPressed) SetKerb(selected, KerbMode.Auto);
            else if (sample >= 0)
            {
                Sample s = layout.Road[sample];
                V offset = p - s.Position;
                var side = V.Dot(new V(-s.Tangent.Y,s.Tangent.X),offset) > 0 ? KerbMode.Right : KerbMode.Left;
                SetKerb(selected, track.Points[selected].Kerb == side ? KerbMode.None : side);
            }
            return;
        }
        if (mode == Mode.Draw && !track.Closed && handle == 0 && track.Points.Count >= 3)
        {
            CloseLoop(); return;
        }
        if (handle >= 0)
        {
            selected = handle;
            BeginDrag(Drag.Knot);
            pivot = track.Points[selected].Position;
            return;
        }
        if (mode == Mode.Draw && !track.Closed)
            AddPoint(track.Points.Count, Snap(Ground(pointer), click.ShiftPressed));
        else if (sample >= 0 && (click.DoubleClick || mode == Mode.Draw))
        {
            hidePoints = false;
            if (AddPoint(segment+1,Snap(layout.Road[sample].Position, click.ShiftPressed),layout.Road[sample].Height))
            {
                BeginDrag(Drag.Knot);
                pivot = track.Points[selected].Position;
            }
        }
        else if (sample >= 0)
        {
            int next = (segment + 1) % apex.Length;
            var p = Ground(pointer);
            selected = V.DistanceSquared(p,apex[segment]) < V.DistanceSquared(p,apex[next]) ? segment : next;
            hidePoints = false;
        }
        else if (mode == Mode.Draw) Notify("Click on the road to insert a corner");
        else selected = -1;
    }
    void Pan(Vector2 d)
    {
        if (Plan) centre -= Data(d)/zoom;
        else if (view == View.Orbit) orbitCentre -= OrbitDelta(d);
        UpdateCamera();
        QueueRedraw();
    }
    void BeginDrag(Drag kind)
    {
        drag = kind;
        grab = pointer;
        draggingChanged = false;
        beforeDrag = track.Copy();
        if (kind is Drag.Elevation or Drag.Graph) StartHeightDrag();
        else if (kind is Drag.Width or Drag.Radius or Drag.Seek or Drag.Banking) UpdateDrag(false);
    }
    Rect2 slider;
    void UpdateDrag(bool shift)
    {
        float fraction = Math.Clamp((pointer.X-slider.Position.X)/Math.Max(slider.Size.X,1),0,1);
        Vector2 delta = pointer-lastPointer;
        switch (drag)
        {
            case Drag.Prop: DragProp(shift); return;
            case Drag.River: DragRiver(shift); return;
            case Drag.Align: MoveReference(Data(delta)/zoom); return;
            case Drag.Chicane: PreviewChicane(); return;
            case Drag.Turntable:
                showroomYaw+=delta.X*.011f; showroomPitch=Math.Clamp(showroomPitch+delta.Y*.009f,.06f,1.53f);
                AimShowroom(); return;
            case Drag.PaintHue: case Drag.PaintTone: UpdatePaint(); return;
            case Drag.Pan: Pan(delta); return;
            case Drag.Orbit:
                yaw -= delta.X * .007f;
                pitch = Math.Clamp(pitch+delta.Y*.006f, .22f, 1.53f);
                UpdateCamera();
                return;
            case Drag.Knot:
                if ((pointer-grab).LengthSquared() < 4 && !draggingChanged) return;
                V q = Snap(pivot + Data(pointer-grab)/zoom,shift);
                for (int i=0; i<track.Points.Count; i++)
                    if (i != selected && V.DistanceSquared(track.Points[i].Position,q) < 36) return;
                if (q == track.Points[selected].Position) return;
                track.Points[selected] = track.Points[selected] with { X=q.X, Y=q.Y };
                break;
            case Drag.Elevation:
                MoveHeight(delta.X,shift); return;
            case Drag.Graph:
                MoveHeight(-delta.Y,shift); return;
            case Drag.Width:
                float width = 12 + MathF.Round(fraction*20)*.5f;
                if (width == track.Width) return;
                track.Width = width;
                break;
            case Drag.Radius:
                float radius = 12 + MathF.Round(288*fraction);
                if (radius == track.Points[selected].Radius) return;
                track.Points[selected] = track.Points[selected] with { Radius = radius };
                break;
            case Drag.Banking:
                float roll=MathF.Round((fraction*2-1)*Geometry.MaxBanking,1);
                if(roll==track.Points[selected].Banking) return;
                track.Points[selected]=track.Points[selected] with { Banking=roll };
                break;
            case Drag.Seek: lapDistance = fraction * layout.Length; UpdateCamera(); return;
            default: return;
        }
        draggingChanged = true;
        Rebuild(true);
    }
    void FinishDrag(bool cancel = false)
    {
        if(drag==Drag.Prop) FinishProp(cancel);
        if(drag==Drag.River) FinishRiverDrag(cancel);
        if (drag == Drag.Align)
        {
            if(cancel) { mapState=mapBefore; LogDesign("Map reference · align cancelled"); }
            else if(mapState!=mapBefore) { PersistReference(); LogMapAdjusted(); }
        }
        if (drag == Drag.Chicane) FinishChicane(cancel);
        if(drag is Drag.PaintHue or Drag.PaintTone)
        {
            SaveGarage();
            LogDesign($"Garage paint saved · class={carClass} channel={channel+1}");
        }
        Drag finished = drag;
        bool heightEdit=drag is Drag.Elevation or Drag.Graph;
        drag = Drag.None;
        if (draggingChanged && beforeDrag != null)
        {
            if (cancel || (heightEdit && Selected && track.Points[selected]==beforeDrag.Points[selected]))
            {
                track = beforeDrag;
                Rebuild();
                if (cancel && finished != Drag.Chicane)
                    LogDesign($"Road edit cancelled · {finished} · point={selected+1}");
            }
            else
            {
                history.Push(beforeDrag);
                Commit();
                if(finished!=Drag.Chicane)
                {
                    string value = finished switch
                    {
                        Drag.Width => $" width={Number(track.Width)}m",
                        Drag.Radius when Selected => $" radius={Number(track.Points[selected].Radius)}m",
                        Drag.Elevation or Drag.Graph when Selected => $" elev={Number(track.Points[selected].Elevation,"0.0")}m",
                        Drag.Banking when Selected => $" bank={Number(track.Points[selected].Banking,"0.0")}°",
                        _ => ""
                    };
                    LogDesign($"Road edit · {finished} · point={selected+1} points={track.Points.Count}{value}" +
                        (layout.Conflict is {} conflict ? $" · conflict={conflict.Kind}" : ""));
                }
            }
        }
        beforeDrag = null;
        draggingChanged = false;
    }

    public override void _Input(InputEvent e)
    {
        if(closing) return;
        // Replay and other overlays can consume the release of a driving shortcut.
        if(selectedPad>=0 && e is InputEventJoypadButton { Pressed:false } released && released.Device==selectedPad)
            heldShortcuts.Remove(released.ButtonIndex);
        if(!confirmExit && (playback!=null || libraryOpen))
        {
            if((isolated || focused) && !ReplayLibraryInput(e) && playback is {} player)
                DirectorReplayInput(player,e);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(bootStep!=0)
        {
            if(focused && FlyoverSkipPressed(e))
                Skip(e is InputEventKey ? IntroSkip.Keyboard :
                    e is InputEventJoypadButton ? IntroSkip.Gamepad : IntroSkip.Pointer);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(loadingVenue!=null && !confirmExit)
        {
            if(focused && loadingPit && FlyoverSkipPressed(e)) skipOnArrival=true;
            GetViewport().SetInputAsHandled();
            return;
        }
        if(DismissVenueCover(e)) { GetViewport().SetInputAsHandled(); return; }
        if(circuitFlyover && !confirmExit)
        {
            if(focused) CircuitFlyoverInput(e);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(tvTest)
        {
            if(e is InputEventKey {Keycode:Key.Escape,Pressed:true}) StopTVPass(true);
            else if(tvInteractive && selectedPad>=0 &&
                e is InputEventJoypadButton {ButtonIndex:JoyButton.B,Pressed:true} cancel && cancel.Device==selectedPad)
                StopTVPass(true);
            return;
        }
        bool pointerInput=e is InputEventMouseButton {Pressed:true} ||
            e is InputEventMouseMotion motion && motion.Relative.LengthSquared()>4;
        if (usingPad && e is InputEventKey {Pressed:true} && sceneLab is not { Live:true } ||
            (usingPad || keyboardFocus) && pointerInput)
        {
            usingPad=keyboardFocus=false;
            padArea=default;
            QueueRedraw();
        }
        if (!closing && focused && !isolated && e is (InputEventJoypadButton or InputEventJoypadMotion) && HandlePad(e))
        {
            GetViewport().SetInputAsHandled(); return;
        }
        if (closing || e is not InputEventKey k || !k.Pressed ||
            k.Echo && !((lapScreen || ReviewingCorner && k.ShiftPressed) && k.Keycode is Key.Left or Key.Right) &&
            !(Plan && mode==Mode.Props && dialog==Dialog.None && k.Keycode is Key.Left or Key.Right or Key.Up or Key.Down)) return;
        if (benchmarking)
        {
            if(k.Keycode==Key.Escape) CancelBenchmark();
            GetViewport().SetInputAsHandled(); return;
        }
        if(!confirmExit && k.CtrlPressed && k.Keycode==Key.F3 && (sceneLab!=null || CanOpenLab))
        {
            if(sceneLab==null) OpenLab(); else CloseLab(false);
            GetViewport().SetInputAsHandled(); return;
        }
        if(!confirmExit && sceneLab is { Live:true })
        {
            // These panels replace the lab. Let their usual shortcuts open them.
            if(k.Keycode is Key.F6 or Key.F7 or Key.F9 or Key.F10)
            {
                if(k.Keycode==Key.F9) { logSource=0; logFilter=MarksFilter; }
                CloseLab(false);
            }
            else
            {
                if(DisplayKey(k)) ToggleFullScreen();
                else if(k.Keycode==Key.F8 && k.ShiftPressed) Bookmark(true);
                else if(k.Keycode==Key.F8) MarkLabSample();
                else if(!LiveLabKey(k.Keycode)) RaceInput(k);
                GetViewport().SetInputAsHandled(); return;
            }
        }
        else if(!confirmExit && sceneLab!=null)
        {
            if(k.Keycode==Key.Escape) CloseLab(false);
            else if(DisplayKey(k)) ToggleFullScreen();
            else if(k.Keycode==Key.F8) Bookmark(k.ShiftPressed);
            else MenuKey(k);
            GetViewport().SetInputAsHandled(); return;
        }
        if (MenuKey(k))
        {
            GetViewport().SetInputAsHandled(); return;
        }
        if (!confirmExit && ConfirmingRecovery)
        {
            if(k.Keycode==Key.Escape) DismissRecoveryPrompt();
            GetViewport().SetInputAsHandled(); return;
        }
        if (DisplayKey(k))
        {
            ToggleFullScreen();
            GetViewport().SetInputAsHandled(); return;
        }
        if (confirmExit)
        {
            if(k.Keycode==Key.Escape) CancelExit();
            if(k.Keycode is Key.Enter or Key.KpEnter) { if(returnToStart) CompleteHome(); else BeginShutdown(); }
            GetViewport().SetInputAsHandled(); return;
        }
        if(mixOpen) { MixKey(k); GetViewport().SetInputAsHandled(); return; }
        if(dialog==Dialog.Graphics || k.Keycode==Key.F10 && !deskOpen)
        {
            if(!controllerOpen && k.Keycode==Key.F6) MixKey(k);
            else if(controllerOpen && k.Keycode==Key.Escape && (padTesting || calibrating || bindAction>=0 || driftAxis>=0))
            {
                ClearPadTest();
                calibrating=false;
                bindAction=-1;
                QueueRedraw();
            }
            else if(k.Keycode==Key.Escape && controllerOpen) ControllerOptions();
            else if(k.Keycode is Key.Escape or Key.F10) GraphicsOptions();
            GetViewport().SetInputAsHandled(); return;
        }
        if (MixKey(k)) { GetViewport().SetInputAsHandled(); return; }
        if(k.Keycode is Key.F7 or Key.F9 || (deskOpen && k.Keycode==Key.Escape))
        {
            Desk(k.Keycode==Key.Escape?deskTab:k.Keycode==Key.F7?1:0);
            GetViewport().SetInputAsHandled(); return;
        }
        if (k.Keycode == Key.F8)
        {
            Bookmark(k.ShiftPressed);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (home && dialog==Dialog.None)
        {
            if (opening<Sting)
            {
                // Alt+Enter and Ctrl+Cmd+F deliver their modifiers before the shortcut.
                if (k.Keycode is not (Key.Alt or Key.Ctrl or Key.Meta or Key.Shift)) Skip(IntroSkip.Keyboard);
            }
            else if (k.Keycode is Key.Enter or Key.Space or Key.F5) ChooseHotlap();
            else if (k.Keycode==Key.Escape) EnterStudio();
            else if (k.Keycode==Key.R) OpenHistory();
            else if (k.Keycode==Key.A) Open(Dialog.About);
            else if (k.Keycode==Key.T) Open(Dialog.Themes);
            GetViewport().SetInputAsHandled(); return;
        }
        if (view==View.Race && dialog==Dialog.None)
        {
            RaceInput(k);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (k.Keycode == Key.Escape)
        {
            if (dialog==Dialog.Setup && mixing) { FinishDrag(); mixing=false; QueueRedraw(); }
            else if (dialog != Dialog.None) CancelDialog();
            else if (drag != Drag.None) FinishDrag(true);
            else if (EditingRoad) ToggleRoadTools();
            else if (Plan && mode==Mode.Props) CancelScenery();
            else if (view == View.Lap) SetView(beforeLap);
            else if (view == View.Orbit) SetView(View.Plan);
            else { selected = -1; SetMode(Mode.Edit); }
            GetViewport().SetInputAsHandled();
            return;
        }
        if(dialog==Dialog.Telemetry && !loadingHistory && detail!=null)
        {
            if(k.Keycode==Key.Tab) SetReview((ReviewTab)(((int)reviewTab+(k.ShiftPressed?3:1))%4));
            else if(reviewTab==ReviewTab.Graphs && k.Keycode is Key.Left or Key.Right)
                StepHistoryGraph(k.Keycode==Key.Left?-1:1,k.ShiftPressed);
            else if(reviewTab==ReviewTab.Corners && k.Keycode is Key.Left or Key.Right)
                SelectTurn(turnIndex+(k.Keycode==Key.Left?-1:1));
            else if(reviewTab==ReviewTab.Times && k.Keycode is Key.Left or Key.Right)
            {
                int direction=k.Keycode==Key.Left?-1:1;
                if(k.ShiftPressed) historyMap?.Scrub(direction*.001f);
                else historyMap?.Step(direction);
                QueueRedraw();
            }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (dialog != Dialog.None || drag != Drag.None) return;
        if (k.CtrlPressed || k.MetaPressed)
        {
            switch (k.Keycode)
            {
                case Key.Z: Undo(k.ShiftPressed); break;
                case Key.Y: Undo(true); break;
                case Key.S: Open(Dialog.Save); break;
                case Key.D: CopyTrack(track); break;
                case Key.O: Open(Dialog.Library); break;
                case Key.N: BlankCircuit(); break;
                default: return;
            }
        }
        else if (view == View.Lap)
        {
            if (k.Keycode == Key.Space) paused = !paused;
            else return;
        }
        else if (k.Keycode == Key.T) Open(Dialog.Themes);
        else if (k.Keycode == Key.B) ToggleGuide();
        else if (k.Keycode == Key.F5) PrepareRace();
        else if (k.Keycode == Key.Tab) SetView(Plan ? View.Orbit : View.Plan);
        else if (k.Keycode == Key.F) Fit();
        else if (k.Keycode == Key.L) SetView(View.Lap);
        else if (Plan)
        {
            if(SculptKey(k.Keycode)) { GetViewport().SetInputAsHandled(); return; }
            if(mode==Mode.Props && PropKey(k.Keycode)) { GetViewport().SetInputAsHandled(); return; }
            if(RoadToolKey(k.Keycode,k.ShiftPressed)) { GetViewport().SetInputAsHandled(); return; }
            if(BridgeKey(k.Keycode)) { GetViewport().SetInputAsHandled(); return; }
            switch (k.Keycode)
            {
                case Key.Delete: case Key.Backspace: if(mode is not (Mode.Align or Mode.Calibrate)) Delete(selected); break;
                case Key.M: SetMode(Mode.Align); break;
                case Key.O: OpenObjectTools(); break;
                case Key.Enter: case Key.KpEnter: if (!track.Closed) CloseLoop(); break;
                case Key.V: SetMode(Mode.Edit); break;
                case Key.D: SetMode(Mode.Draw); break;
                case Key.H: SetMode(Mode.Pan); break;
                case Key.K when k.ShiftPressed: OpenKerbPaint(); break;
                case Key.K: SetMode(Mode.Kerbs); break;
                case Key.J: OpenBarriers(); break;
                case Key.S: OpenPaving(); keyboardFocus=dialog==Dialog.Paving; break;
                case Key.U: StartGuidedCorner(); break;
                case Key.Pageup when EstimateVisible: StepEstimate(-1); break;
                case Key.Pagedown when EstimateVisible: StepEstimate(1); break;
                case Key.Left when !profile: SelectLessonTurn(-1); break;
                case Key.Right when !profile: SelectLessonTurn(1); break;
                case Key.P: SetMode(Mode.Pit); break;
                case Key.C: SetMode(Mode.Chicane); break;
                case Key.E: ToggleElevation(); break;
                case Key.Up when profile && Selected: NudgeHeight(1,k.ShiftPressed); break;
                case Key.Down when profile && Selected: NudgeHeight(-1,k.ShiftPressed); break;
                case Key.Left when profile && track.Points.Count>0:
                    selected=selected<=0?track.Points.Count-1:selected-1; break;
                case Key.Right when profile && track.Points.Count>0:
                    selected=(selected+1)%track.Points.Count; break;
                case Key.G: grid = !grid; break;
                case Key.I: hidePoints = !hidePoints; break;
                default: return;
            }
        }
        QueueRedraw();
        GetViewport().SetInputAsHandled();
    }
}

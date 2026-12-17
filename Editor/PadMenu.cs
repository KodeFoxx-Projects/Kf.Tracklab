using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    bool usingPad, stickLatched;
    readonly StyleBoxFlat padOutline=new() { DrawCenter=false, BorderColor=Colors.White,
        BorderWidthLeft=3, BorderWidthTop=3, BorderWidthRight=3, BorderWidthBottom=3,
        CornerRadiusTopLeft=10, CornerRadiusTopRight=10, CornerRadiusBottomLeft=10, CornerRadiusBottomRight=10 };
    Rect2 padArea;
    // Targets are rebuilt on every draw. Never activate a callback from
    // the previous screen if another button arrives before the next draw.
    readonly record struct PadPage(Dialog Dialog, bool Home, bool Controller, bool Paused,
        bool Pit, bool Crash, bool Exit, bool Mix, bool Desk, bool Help, bool Weather);
    PadPage drawnPage;
    PadPage CurrentPage => new(dialog,home,controllerOpen,view==View.Race && racePaused,
        pitPanel,confirmCrash,confirmExit,mixOpen,deskOpen,pauseHelp,weatherChoice>=0);
    bool PadMenuOpen => confirmExit || (!mixOpen && !deskOpen && !benchmarking &&
        (dialog!=Dialog.None || (home && opening>=Sting) || (view==View.Race && racePaused)));

    void DrawPadFocus()
    {
        if (selectedPad<0 || !PadMenuOpen) { padArea=default; return; }
        var page=CurrentPage;
        if (drawnPage!=page) padArea=default;
        drawnPage=page;
        Target best=default;
        foreach (var target in targets)
        {
            if (target.Pad==PadFocus.None) continue;
            if (target.Area==padArea) { best=target; break; }
            if (target.Pad>best.Pad) best=target;
        }
        padArea=best.Area;
        if (!usingPad || best.Click==null || controllerOpen && (bindAction>=0 || padTesting)) return;
        DrawStyleBox(padOutline,padArea.Grow(4));
    }

    void MovePadFocus(Vector2 direction)
    {
        if (padArea==default || drawnPage!=CurrentPage) return;
        float score=float.PositiveInfinity;
        var next=padArea;
        foreach (var target in targets)
        {
            if (target.Pad==PadFocus.None) continue;
            var delta=target.Area.GetCenter()-padArea.GetCenter();
            float forward=delta.Dot(direction);
            if (forward<1) continue;
            // Prefer a neighbour in the same row or column even for wide buttons.
            float side=Math.Abs(delta.Cross(direction));
            // The graphics rows have different cell widths. Keep left/right
            // in the current row so Native → 125% cannot jump to MSAA Off.
            if(dialog==Dialog.Graphics && !controllerOpen && direction.X!=0 && side>=1) continue;
            float cost=forward+side*2;
            if (cost>=score) continue;
            score=cost;
            next=target.Area;
        }
        if (next!=padArea) PlayCue(Cue.Focus);
        padArea=next;
        QueueRedraw();
    }

    bool PadMotion(InputEventJoypadMotion motion)
    {
        if (controllerOpen) QueueRedraw();
        if (motion.Axis is not (JoyAxis.LeftX or JoyAxis.LeftY)) return controllerOpen;
        // A held steering input must not scroll through a newly opened menu.
        if (Math.Abs(motion.AxisValue)<.3f)
        {
            var other=motion.Axis==JoyAxis.LeftX?JoyAxis.LeftY:JoyAxis.LeftX;
            if (Math.Abs(Input.GetJoyAxis(selectedPad,other))<.3f) stickLatched=false;
            return controllerOpen;
        }
        if (stickLatched || Math.Abs(motion.AxisValue)<.65f) return controllerOpen;
        stickLatched=true;
        if (!PadMenuOpen || controllerOpen || drag!=Drag.None) return controllerOpen;
        usingPad=true;
        MovePadFocus((motion.Axis==JoyAxis.LeftX?Vector2.Right:Vector2.Down)*Math.Sign(motion.AxisValue));
        return true;
    }

    void RotateGarageCar(float dt)
    {
        if (selectedPad<0 || !focused || isolated || drag!=Drag.None || confirmExit || mixOpen || deskOpen) return;
        float x=Input.GetJoyAxis(selectedPad,JoyAxis.RightX), y=Input.GetJoyAxis(selectedPad,JoyAxis.RightY);
        var stick=new Vector2(x,y).LimitLength();
        if (stick.Length()<=stickDead) return;
        usingPad=true;
        showroomYaw+=stick.X*dt*2.7f;
        showroomPitch=Math.Clamp(showroomPitch+stick.Y*dt*1.6f,.06f,1.53f);
        AimShowroom();
        QueueRedraw();
    }

    bool PadMenuButton(JoyButton button)
    {
        if(controllerOpen && !padBindings && button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            SelectTuneAxis((tuneAxis+(button==JoyButton.LeftShoulder?2:1))%3);
            return true;
        }
        if (button==JoyButton.B)
        {
            if (confirmExit) CancelExit();
            else if (confirmCrash) CancelCrash();
            else if (controllerOpen) ControllerOptions();
            else if (dialog==Dialog.Graphics) GraphicsOptions();
            else if (dialog==Dialog.Setup && mixing) mixing=false;
            else if (dialog!=Dialog.None) CancelDialog();
            else if (weatherChoice>=0) PreviewWeather(-1);
            else if (pitPanel) pitPanel=false;
            else if (view==View.Race && pauseHelp) pauseHelp=false;
            else if (view==View.Race) PauseRace(false);
            else return false;
            return true;
        }
        if(!confirmExit && !confirmCrash && dialog==Dialog.None && weatherChoice>=0 &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            StepWeather(button==JoyButton.LeftShoulder?-1:1);
            return true;
        }
        if(!confirmExit && !confirmCrash && !pitPanel && !pauseHelp && practice==null &&
            dialog==Dialog.None && view==View.Race && racePaused && sessionMap!=null &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            sessionMap.Step(button==JoyButton.LeftShoulder?-1:1,coach);
            return true;
        }
        if(!confirmExit && dialog==Dialog.Telemetry && !loadingHistory && detail!=null &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            SetReview((ReviewTab)(((int)reviewTab+(button==JoyButton.LeftShoulder?3:1))%4));
            return true;
        }
        if (!confirmExit && dialog==Dialog.Setup && !mixing)
        {
            if (button==JoyButton.Y) { autopilot=!autopilot; return true; }
            if (button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
            {
                int step=button==JoyButton.LeftShoulder?-1:1;
                ShowCar((CarClass)((ClassId+step+CarNames.Length)%CarNames.Length));
                return true;
            }
        }
        if (button==JoyButton.A)
        {
            if (drawnPage==CurrentPage)
                foreach (var target in targets)
                    if (target.Pad!=PadFocus.None && target.Area==padArea)
                    {
                        Activate(target);
                        break;
                    }
            return true;
        }
        var direction=button switch {
            JoyButton.DpadLeft=>Vector2.Left, JoyButton.DpadRight=>Vector2.Right,
            JoyButton.DpadUp=>Vector2.Up, JoyButton.DpadDown=>Vector2.Down, _=>Vector2.Zero
        };
        if (direction==Vector2.Zero) return false;
        MovePadFocus(direction);
        return true;
    }
}

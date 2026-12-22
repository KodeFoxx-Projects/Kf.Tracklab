using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    bool ReplayLibraryInput(InputEvent e)
    {
        if(!libraryOpen) return false;
        GetViewport().SetInputAsHandled();
        QueueRedraw();
        if(e is InputEventMouseMotion motion)
        {
            usingPad=keyboardFocus=false;
            pointer=motion.Position;
        }
        else if(e is InputEventPanGesture swipe && clipBounds.HasPoint(swipe.Position) &&
            Math.Abs(swipe.Delta.Y)>Math.Abs(swipe.Delta.X))
            ChangeClipPage(ListStep(swipe.Delta.Y,4));
        else if(e is InputEventMouseButton {Pressed:true} mouse)
        {
            usingPad=keyboardFocus=false;
            pointer=mouse.Position;
            if(mouse.ButtonIndex==MouseButton.Left && Hit(pointer) is {Click:not null} target)
            {
                padArea=target.Area;
                Activate(target);
            }
            else if(clipBounds.HasPoint(pointer) && mouse.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
                ChangeClipPage(mouse.ButtonIndex==MouseButton.WheelDown?1:-1);
        }
        else if(e is InputEventJoypadButton {Pressed:true} button && selectedPad>=0 && selectedPad==button.Device)
        {
            usingPad=true;
            keyboardFocus=false;
            ClipKey(button.ButtonIndex switch {
                JoyButton.A=>Key.Enter, JoyButton.B=>Key.Escape, JoyButton.DpadLeft=>Key.Left,
                JoyButton.DpadRight=>Key.Right, JoyButton.DpadDown=>Key.Down, JoyButton.DpadUp=>Key.Up,
                JoyButton.LeftShoulder=>Key.Pageup, JoyButton.RightShoulder=>Key.Pagedown,
                JoyButton.X=>Key.Backspace, _=>Key.None
            });
        }
        else if(e is InputEventKey {Pressed:true} key)
        {
            if(key.Echo && key.Keycode is Key.Enter or Key.KpEnter or Key.Escape) return true;
            usingPad=false;
            keyboardFocus=true;
            if(clipView is ClipView.Save or ClipView.Rename && !key.CtrlPressed && !key.MetaPressed &&
                key.Unicode is >=32 and <=0xffff && !char.IsSurrogate((char)key.Unicode))
            {
                EditClipName(((char)key.Unicode).ToString());
                padArea=default;
            }
            else ClipKey(key.Keycode,key.ShiftPressed);
        }
        return true;
    }

    void ClipKey(Key code,bool backwards=false)
    {
        if(code==Key.Escape) { ClipBack(); return; }
        if(code==Key.Backspace && clipView is ClipView.Save or ClipView.Rename) { EditClipName(""); return; }
        if(targets.Count==0) return;
        switch(code)
        {
            case Key.Tab: CycleMenuFocus(backwards); break;
            case Key.Pageup: ChangeClipPage(-1); break;
            case Key.Pagedown: ChangeClipPage(1); break;
            case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                padArea=NextMenuFocus(padArea,code switch {
                    Key.Left=>Vector2.Left,Key.Right=>Vector2.Right,Key.Up=>Vector2.Up,_=>Vector2.Down});
                break;
            case Key.Enter: case Key.KpEnter: case Key.Space:
                var target=FocusedTarget();
                if(target.Click!=null && target.Area==padArea) Activate(target);
                break;
        }
    }
}

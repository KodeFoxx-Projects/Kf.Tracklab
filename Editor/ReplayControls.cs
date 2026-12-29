using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    Rect2 replayTimeline;
    enum ReplayView { Recorded, Chase, Overhead, Onboard, Circuit, TV, PitPan, PitWheel }
    static readonly string[] ReplayViews=["Recorded","Chase","Overhead","Onboard","Circuit","TV","Pit pan","Pit wheel"];
    static int ReplayViewCount(Playback p)=>p.Tape[p.Index].Remaining>0?ReplayViews.Length:(int)ReplayView.PitPan;
    static string ReplayTime(double seconds)=>TimeSpan.FromMilliseconds(Math.Round(seconds*100)*10).ToString(@"m\:ss\.ff");

    void CycleReplayCamera(Playback p)
    {
        p.Angle=(ReplayView)(((int)p.Angle+1)%ReplayViewCount(p));
        SeekReplay(p,p.Time);
    }

    void ToggleReplay(Playback p)
    {
        if(!p.Playing && p.Index==p.Tape.Count-1) SeekReplay(p,p.Tape[0].At);
        p.Playing=!p.Playing;
        if(!p.Playing) sound.StopReplayContact();
        QueueRedraw();
    }

    void ReplayJump(Playback p,int delta)
    {
        p.Playing=false;
        int i=p.Index+delta;
        while(i>0 && i<p.Tape.Count-1 && p.Tape[i].Events==ClipEvent.None) i+=delta;
        SeekReplay(p,p.Tape[Math.Clamp(i,0,p.Tape.Count-1)].At);
    }

    void DrawDirectorReplay(Playback p)
    {
        var tape=p.Tape;
        int last=tape.Count-1;
        double start=tape[0].At,span=tape[last].At-start;
        float x=(Size.X-880)/2,y=Size.Y-176;
        if(p.Angle==ReplayView.Circuit)
        {
            var car=camera.UnprojectPosition(p.Body.GlobalPosition);
            Dot(car,9,Shade); Dot(car,7.3f,White); Dot(car,5.4f,Accent);
        }
        Box(new(x-16,y-10,912,174),Panel,12);
        Label("REPLAY",x,y+11,16,Accent,bold);
        Label($"{ReplayTime(p.Time-start)}  /  {ReplayTime(span)}",x+90,y+11,14,Text,bold);
        var sample=tape[p.Index];
        DrawTyreReadings(Size.X-24,y-18,p);
        string driver=sample.Auto?"AI":"Driver";
        if(sample.Owners==3) driver+=" (shared)";
        string timing=sample.Timing switch { null=>"", SplitStatus.Empty=>" · Untimed", _=>" · "+sample.Timing };
        Label($"Lap {sample.Lap} · {driver} · {sample.Compound}{timing}",x+256,y+11,14,Text,bold,limit:316);
        int eventIndex=p.Index;
        while(eventIndex>0 && tape[eventIndex].Events==ClipEvent.None) eventIndex--;
        var reason=tape[eventIndex].Events;
        Label(reason==ClipEvent.None?"Start of recording":reason.ToString(),x+880,y+11,14,High,bold,1,300);
        replayTimeline=new(x,y+24,880,28);
        float Position(double t)=>x+880*(float)((t-start)/span);
        Line(x,y+38,x+880,y+38,Divider,5);
        Line(Position(tape[p.First].At),y+38,Position(tape[p.Last].At),y+38,Accent,5);
        for(int i=0;i<tape.Count;i++)
        {
            if(tape[i].Events==ClipEvent.None) continue;
            float at=Position(tape[i].At);
            Line(at,y+30,at,y+46,High,2);
        }
        DrawCircle(new(Position(p.Time),y+38),7,Text);
        Button(new(x,y+56,95,36),p.Playing?"Pause":"Play",()=>ToggleReplay(p),padDefault:true);
        Button(new(x+102,y+56,113,36),"Prev event",()=>ReplayJump(p,-1));
        Button(new(x+222,y+56,113,36),"Next event",()=>ReplayJump(p,1));
        Button(new(x+342,y+56,81,36),Number(ReplayRates[p.Rate],"0.##")+"×",()=>p.Rate=(p.Rate+1)%ReplayRates.Length);
        int angle=(int)p.Angle,count=ReplayViewCount(p);
        Button(new(x+430,y+56,146,36),$"{ReplayViews[angle]}   {angle+1}/{count}",()=>CycleReplayCamera(p),
            hint:$"Next camera · {ReplayViews[(angle+1)%count]} · C / Y");
        Button(new(x+583,y+56,129,36),"Saved clips",()=>OpenReplayLibrary(false));
        Button(new(x+719,y+56,161,36),"Return to live",ReturnToLive,primary:true);
        Button(new(x,y+101,114,32),"Set start",p.Index<p.Last?()=>p.First=p.Index:null);
        Button(new(x+121,y+101,106,32),"Set end",p.Index>p.First?()=>p.Last=p.Index:null);
        Button(new(x+234,y+101,94,32),"Reset trim",()=>{p.First=0;p.Last=last;});
        Button(new(x+335,y+101,162,32),$"Save clip · {ReplayTime(ReplayDuration)}",()=>OpenReplayLibrary(true));
        Label(usingPad?"LB / RB   Seek     Y   Camera     A   Choose     B   Return":"← →  Seek    C  Camera    Space  Play/pause    Esc  Return",
            x+880,y+117,13,Dim,medium,1);
        if(!libraryOpen) padArea=FocusedTarget().Area;
        if(!libraryOpen && padArea.HasArea() && (usingPad || keyboardFocus)) DrawStyleBox(padOutline,padArea.Grow(3));
    }

    void DirectorReplayInput(Playback p,InputEvent e)
    {
        QueueRedraw();
        void Seek(double t) { p.Playing=false; SeekReplay(p,t); }
        void Scrub(float x)
        {
            double a=p.Tape[0].At,b=p.Tape[p.Tape.Count-1].At;
            Seek(a+(b-a)*Math.Clamp((x-replayTimeline.Position.X)/replayTimeline.Size.X,0,1));
        }
        if(e is InputEventMouseMotion motion)
        {
            usingPad=keyboardFocus=false;
            pointer=motion.Position;
            if(p.Scrubbing) Scrub(pointer.X);
            return;
        }
        if(e is InputEventPanGesture swipe) { Seek(p.Time+(swipe.Delta.X+swipe.Delta.Y)*.12); return; }
        if(e is InputEventMouseButton mouse)
        {
            pointer=mouse.Position;
            usingPad=keyboardFocus=false;
            if(!mouse.Pressed) { p.Scrubbing=false; return; }
            if(mouse.ButtonIndex==MouseButton.Left)
            {
                if(replayTimeline.HasPoint(pointer)) { p.Scrubbing=true; Scrub(pointer.X); }
                else if(Hit(pointer) is {Click:not null} target) Activate(target);
            }
            else if(mouse.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
                Seek(p.Time+(mouse.ButtonIndex==MouseButton.WheelDown?.25:-.25));
            return;
        }
        Key code;
        if(e is InputEventKey {Pressed:true} key)
        {
            if(key.Echo && key.Keycode is not (Key.Left or Key.Right)) return;
            usingPad=false; keyboardFocus=true; code=key.Keycode;
        }
        else if(e is InputEventJoypadButton {Pressed:true} pad && selectedPad>=0 && pad.Device==selectedPad)
        {
            keyboardFocus=false; usingPad=true;
            code=pad.ButtonIndex switch {
                JoyButton.A=>Key.Enter,JoyButton.B=>Key.Escape,JoyButton.X=>Key.Space,
                JoyButton.Y=>Key.C,
                JoyButton.LeftShoulder=>Key.Left,JoyButton.RightShoulder=>Key.Right,
                JoyButton.DpadLeft=>Key.A,JoyButton.DpadRight=>Key.D,
                JoyButton.DpadUp=>Key.Up,JoyButton.DpadDown=>Key.Down,_=>Key.None};
        }
        else return;
        switch(code)
        {
            case Key.Escape: ReturnToLive(); break;
            case Key.Space: ToggleReplay(p); break;
            case Key.C: CycleReplayCamera(p); break;
            case Key.Home: Seek(p.Tape[0].At); break;
            case Key.End: Seek(p.Tape[p.Tape.Count-1].At); break;
            case Key.Left: case Key.Right: Seek(p.Time+(code==Key.Left?-.25:.25)); break;
            case Key.Pageup: case Key.Pagedown: ReplayJump(p,code==Key.Pageup?-1:1); break;
            case Key.Tab: CycleMenuFocus(e is InputEventKey {ShiftPressed:true}); break;
            case Key.Enter: case Key.KpEnter:
                if(targets.Count>0 && FocusedTarget() is {Click:not null} item) Activate(item);
                break;
            case Key.A: case Key.D: case Key.Up: case Key.Down:
                padArea=NextMenuFocus(padArea,code switch {
                    Key.A=>Vector2.Left,Key.D=>Vector2.Right,Key.Up=>Vector2.Up,_=>Vector2.Down});
                break;
        }
    }
}

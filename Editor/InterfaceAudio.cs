using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // One instance per sound keeps a click from stacking with itself. Hover only
    // reacts to a pointer crossing into a control, never to a redraw or a drag.
    enum Cue { Click, Focus, Confirm, Skip, Back }
    readonly AudioStreamPlayer[] uiVoices = new AudioStreamPlayer[5];
    ulong nextFocus, nextAction;
    Rect2? hoverControl;
    void InitInterfaceAudio()
    {
        foreach (Cue cue in Enum.GetValues<Cue>())
        {
            var player=uiVoices[(int)cue]=new AudioStreamPlayer {
                Stream=InterfaceSample(cue.ToString().ToLowerInvariant())
            };
            AddChild(player);
        }
    }

    void PlayCue(Cue cue)
    {
        if (muted || levels[0]<=0 || closing || !focused) return;
        var now=Time.GetTicksMsec();
        var player=uiVoices[(int)cue];
        if (player?.Stream==null) return;
        if (cue==Cue.Focus)
        {
            if (now<nextFocus) return;
            nextFocus=now+145;
        }
        else
        {
            if (now<nextAction && cue==Cue.Click) return;
            nextAction=now+63;
            nextFocus=now+228;
            uiVoices[(int)Cue.Focus].Stop();
        }
        player.VolumeLinear=levels[0]*(cue switch {
            Cue.Focus=>.14f, Cue.Click=>.30f, Cue.Back=>.29f, Cue.Skip=>.38f, _=>.17f
        });
        player.Play();
    }
    void SkipCue() => PlayCue(Cue.Skip);
    void Activate(Target target)
    {
        if (target.Click==null) return;
        bool skip=home && opening<Sting;
        bool wasHome=home, wasMix=mixOpen, wasPaused=racePaused, wasDesk=deskOpen;
        var previous=dialog;
        var oldView=view;
        target.Click.Invoke();
        if (skip || mixDrag>=0 || drag!=Drag.None || closing) return;
        bool confirm=wasHome && !home || oldView!=View.Race && view==View.Race ||
            previous==Dialog.Save && dialog==Dialog.None || !wasMix && mixOpen || target.Click==AcceptMix ||
            previous==Dialog.Library && dialog==Dialog.None && target.Hint!="" ||
            wasPaused && view==View.Race && !racePaused;
        bool back=wasMix && !mixOpen || wasDesk && !deskOpen || previous!=Dialog.None && dialog==Dialog.None ||
            oldView==View.Race && view!=View.Race || !wasHome && home;
        PlayCue(confirm?Cue.Confirm:back?Cue.Back:Cue.Click);
    }
    void HoverCue(Vector2 position)
    {
        var target=Hit(position);
        Rect2? next=target is {Click:not null} t && t.Area.Size.Y<=94 && t.Area.Size.X<=480 ? t.Area : null;
        if (next!=null && next!=hoverControl && drag==Drag.None && mixDrag<0 && !(home && opening<Sting))
            PlayCue(Cue.Focus);
        hoverControl=next;
    }

    bool mixOpen, resumeMix, restoreName, raceMusic;
    int mixDrag=-1, mixRow;
    static readonly float[] DefaultLevels=[.80f,.76f,.75f,1,1,1,1,1];
    readonly float[] levels=[..DefaultLevels];
    static readonly string[] MixKeys=["interface","music","garage","crowd","engine","tyres","radio","effects"];
    static readonly string[] MixLabels=["Interface","Music","Garage","Crowd","Engine","Tyres","Team radio","Effects"];
    float MusicGain=>levels[1];
    Rect2 MixArea=>new((Size-new Vector2(882,548))*.5f,new Vector2(882,548));
    void ReadMix(ConfigFile cfg)
    {
        for (int i=0;i<levels.Length;i++)
        {
            float value=cfg.GetValue("audio",MixKeys[i],DefaultLevels[i]).AsSingle();
            if(float.IsFinite(value)) levels[i]=Math.Clamp(value,0,1);
        }
        raceMusic=cfg.GetValue("audio","race_music",false).AsBool();
        song=Math.Clamp(cfg.GetValue("audio","song",0).AsInt32(),0,Songs.Length-1);
        for(int i=0;i<layers.Length;i++)
            layers[i]=cfg.GetValue("audio","layer_"+i,true).AsBool();
    }
    void WriteMix(ConfigFile cfg)
    {
        for(int i=0;i<levels.Length;i++) cfg.SetValue("audio",MixKeys[i],levels[i]);
        cfg.SetValue("audio","race_music",raceMusic);
        cfg.SetValue("audio","song",song);
        for(int i=0;i<layers.Length;i++) cfg.SetValue("audio","layer_"+i,layers[i]);
    }
    void ApplyLevels() => sound.Mix(levels[4],levels[5],levels[6],levels[7],levels[3]);
    void DefaultMix()
    {
        DefaultLevels.CopyTo(levels,0);
        raceMusic=false;
        Array.Fill(layers,true);
        song=0;
        ApplyLevels();
        SavePreferences();
    }
    void ToggleMix()
    {
        if(mixOpen) playtest?.Write("audio",FormattableString.Invariant($"ui={levels[0]:F2} music={levels[1]:F2} garage={levels[2]:F2} crowd={levels[3]:F2} engine={levels[4]:F2} tyres={levels[5]:F2} team={levels[6]:F2} effects={levels[7]:F2} song={song} raceMusic={raceMusic}"));
        mixOpen=!mixOpen;
        mixDrag=-1;
        hoverControl=null;
        if(mixOpen)
        {
            if(home && opening<Sting) Skip(IntroSkip.Mixer);
            FinishDrag();
            deskOpen=false;
            restoreName=nameBox.Visible;
            nameBox.Hide();
            resumeMix=view==View.Race && !racePaused;
            if(resumeMix) PauseRace(true);
        }
        else
        {
            keyboardFocus=false;
            if(restoreName && dialog==Dialog.Save) { nameBox.Show(); nameBox.GrabFocus(); }
            if(resumeMix && view==View.Race && focused) PauseRace(false);
            SavePreferences();
        }
        targets.Clear();
        QueueRedraw();
    }
    void AcceptMix() => ToggleMix();
    void AdjustMix(int row,float value)
    {
        mixRow=row;
        levels[row]=Math.Clamp(MathF.Round(value*100)/100,0,1);
        ApplyLevels();
        QueueRedraw();
    }
    void MixPosition()
    {
        var rail=Rail(mixDrag);
        AdjustMix(mixDrag,(pointer.X-rail.Position.X)/rail.Size.X);
    }
    bool MixKey(InputEventKey key)
    {
        var code=key.Keycode;
        if(code==Key.F6)
        {
            bool skipping=home && opening<Sting;
            ToggleMix();
            if(!skipping) PlayCue(mixOpen?Cue.Confirm:Cue.Back);
            return true;
        }
        if(!mixOpen)
        {
            if (home && opening<Sting) return false;
            if (code==Key.Escape && (dialog!=Dialog.None || view!=View.Plan || deskOpen)) PlayCue(Cue.Back);
            if (code==Key.F5 || code is Key.Enter or Key.KpEnter && (home || dialog==Dialog.Save)) PlayCue(Cue.Confirm);
            return false;
        }
        keyboardFocus=true;
        return NavigateMix(code,key.ShiftPressed);
    }

    bool NavigateMix(Key code,bool shift=false)
    {
        if(code==Key.Escape || code==Key.F10 && dialog==Dialog.Graphics)
        {
            ToggleMix();
            PlayCue(Cue.Back);
            return true;
        }
        if(mixDrag>=0 || drawnPage!=CurrentPage || targets.Count==0) return true;
        padArea=FocusedTarget().Area;
        bool channel=padArea==Rail(mixRow).Grow(14);
        switch(code)
        {
            case Key.Pageup: case Key.Pagedown: case Key.Enter when channel && usingPad:
                padArea=code==Key.Pageup?Rail(mixRow).Grow(14):SongArea(song);
                PlayCue(Cue.Focus);
                break;
            case Key.Enter: case Key.KpEnter:
                // Faders use mouse position only for actual pointer presses.
                if(channel) { AcceptMix(); PlayCue(Cue.Confirm); }
                else ActivateMenuFocus();
                return true;
            case Key.Left or Key.Right when channel:
                AdjustMix(mixRow,levels[mixRow]+(code==Key.Left?-1:1)*(shift?.01f:.05f));
                PlayCue(Cue.Click);
                break;
            case Key.Tab: CycleMenuFocus(shift); break;
            case Key.Up: MovePadFocus(Vector2.Up); break;
            case Key.Down: MovePadFocus(Vector2.Down); break;
            case Key.Left: MovePadFocus(Vector2.Left); break;
            case Key.Right: MovePadFocus(Vector2.Right); break;
            case Key.M: SoundToggle(); PlayCue(Cue.Click); break;
            case Key.R: raceMusic=!raceMusic; PlayCue(Cue.Click); break;
        }
        for(int i=0;i<levels.Length;i++)
            if(padArea==Rail(i).Grow(14)) mixRow=i;
        QueueRedraw();
        return true;
    }
    bool MixInput(InputEvent e)
    {
        if(e is InputEventMouseMotion move) HoverCue(move.Position);
        if(!mixOpen) return false;
        if(e is InputEventMouse mouse)
        {
            pointer=lastPointer=mouse.Position;
            still=0;
            QueueRedraw();
        }
        if(e is InputEventMouseMotion)
        {
            if(mixDrag>=0) MixPosition();
        }
        else if(e is InputEventMouseButton click)
        {
            if(click.ButtonIndex==MouseButton.Left)
            {
                if(click.Pressed)
                {
                    if(Hit(pointer) is { } target) Activate(target);
                }
                else if(mixDrag>=0)
                {
                    MixPosition();
                    mixDrag=-1;
                    PlayCue(Cue.Click);
                    SavePreferences();
                }
            }
            else if(click.Pressed && click.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                for(int i=0;i<levels.Length;i++)
                    if(Rail(i).Grow(14).HasPoint(pointer))
                        AdjustMix(i,levels[i]+(click.ButtonIndex==MouseButton.WheelUp?.05f:-.05f));
            }
        }
        return true;
    }

    Rect2 Rail(int row)=>new(MixArea.Position+new Vector2(142,140+41*row),new Vector2(230,6));
    void DrawMix()
    {
        if(!mixOpen) return;
        drawingDialog=true;
        targets.Clear();
        var screen=new Rect2(Vector2.Zero,Size);
        Box(screen,new Color("03070fc9"));
        Register(screen,ToggleMix);
        var body=MixArea;
        FloatBox(body,16);
        Box(body,Panel,16);
        Register(body);
        var x=body.Position.X;
        var y=body.Position.Y;
        var end=body.End.X;
        // A small fader bank ties the header to the console below.
        for(int i=0;i<3;i++)
        {
            float fx=x+34+9*i;
            Line(fx,y+27,fx,y+51,High,2);
            Dot(new(fx,y+(i==0?35:i==1?44:31)),3.6f,High);
        }
        Label(dialog==Dialog.Graphics?"Settings   /   Mix desk":"Mix desk",x+69,y+39,25,Text,bold);
        Button(new(end-244,y+20,153,39),muted?"Unmute all":"Mute all",SoundToggle,muted?"mute":"sound",bare:!muted);
        IconButton(new(end-66,y+20,40,40),"close",ToggleMix,"Close mix desk  ·  Esc");
        Line(x+28,y+77,end-28,y+77,Divider);
        Label("CHANNELS",x+31,y+105,13,Dim,bold);
        Label("LEVEL",x+428,y+105,13,Dim,bold,1);
        for(int i=0;i<levels.Length;i++)
        {
            int row=i;
            var rail=Rail(i);
            float cy=rail.GetCenter().Y;
            var hit=rail.Grow(14);
            bool active=mixDrag==i || Hot(hit);
            if(active || mixRow==i) Box(new(x+19,cy-19,421,38),active?Hover:Ink,8);
            float used=levels[i]*rail.Size.X;
            Label(MixLabels[i],x+31,cy,15,Text,bold);
            Box(rail,Divider,3);
            if(used>0) Box(new(rail.Position,new(used,rail.Size.Y)),muted?Dim:Accent,3);
            var handle=new Vector2(rail.Position.X+used,cy);
            if(active) Dot(handle,11,Active);
            Dot(handle,active?8:6.5f,muted?Dim:Text);
            Label(MathF.Round(levels[i]*100)+"%",x+428,cy,14,mixRow==i?High:Text,bold,1);
            Register(hit,()=>{mixDrag=row;MixPosition();},pad:mixRow==i?PadFocus.Initial:PadFocus.Item);
        }
        DrawScore(x+464,y+98);
        Line(x+28,y+472,end-28,y+472,Divider);
        Button(new(x+21,y+489,163,40),"Reset to defaults",DefaultMix,"undo",bare:true);
        Label(usingPad?"↑ ↓ Move    ← → Level    LB Channels    RB Music    A Select    B Back":
            "↑ ↓ Channel    ← → Level    Tab Move    Enter Select    Esc Back",x+455,y+509,13,Text,medium,.5f,508);
        Button(new(end-154,y+487,126,43),dialog==Dialog.Graphics?"Settings":"Done",AcceptMix,
            dialog==Dialog.Graphics?"back":"check",true);
        drawingDialog=false;
        MouseDefaultCursorShape=mixDrag>=0 ? CursorShape.Hsize :
            Hit(pointer)?.Click!=null ? CursorShape.PointingHand : CursorShape.Arrow;
    }
}

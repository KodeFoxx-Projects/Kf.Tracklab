using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    readonly AudioStreamPlayer menuTrack = new(), venue = new();
    void InitAtmosphere()
    {
        void Loop(AudioStreamPlayer player,string name)
        {
            var stream=GD.Load<AudioStreamWav>("res://Assets/"+name+".wav");
            stream.LoopMode=AudioStreamWav.LoopModeEnum.Forward;
            stream.LoopEnd=30*32000;
            player.Stream=stream;
            player.VolumeDb=-80;
            AddChild(player);
        }
        Loop(menuTrack,"AfterHours"); Loop(venue,"PitLane");
    }
    void MixAmbience(float dt)
    {
        bool inPit=view==View.Race && !racePaused && layout.Pit.Length>1;
        float gain=0;
        if (inPit)
        {
            var d=V.Distance(race.Position,layout.Pit[layout.Pit.Length/2].Position);
            gain=.13f*(1-Mathf.SmoothStep(25,150,d));
        }
        bool menus=home?opening>=Reveal:view!=View.Race && view!=View.Lap;
        bool garage=home && opening>=Reveal || dialog==Dialog.Setup;
        void Set(AudioStreamPlayer player,float target,bool instant=false)
        {
            if (muted || instant) target=0;
            if (target>0 && !player.Playing) player.Play();
            if (!player.Playing) return;
            player.VolumeLinear=muted || instant ? 0 : Mathf.Lerp(player.VolumeLinear,target,1-MathF.Exp(-3*dt));
            if (target==0 && player.VolumeLinear<.0005f) player.Stop();
        }
        Set(menuTrack,menus ? home?.125f:.063f : 0,view==View.Race);
        Set(venue,garage?.083f:gain);
    }
}

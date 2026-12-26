using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TrackLab;

public partial class Studio
{
    const float FilmReplyAt=Incident+FilmHit+.28f;
    float lastEffectTime;
    bool filmEffectsPlaying;

    void PrepareFilmEffects()
    {
        lastEffectTime=0;
        filmEffectsPlaying=false;
        sound.PrepareFilmMix();
    }

    void MixFilmEffects(float dt)
    {
        float t=opening,previous=lastEffectTime;
        lastEffectTime=t;
        if(t<StormStart) return; // the pit shot owns the engine up to release
        if(muted || (!focused && captureLeft<=0) || confirmExit || t>=Reveal)
        {
            if(filmEffectsPlaying) sound.Stop();
            filmEffectsPlaying=false;
            return;
        }
        filmEffectsPlaying=true;

        // All envelopes follow the picture clock, including fixed frame export.
        // A seek or lost focus must not replay old impacts or engineer calls.
        bool Crossed(float at)=>previous<at && t>=at && t-at<.15f;
        float Fade(float start,float end)=>Mathf.SmoothStep(start,end,t);
        float pass=1-Fade(StormPass,StormPass+.66f);
        float gt=Fade(RainPeak-.08f,RainPeak+.04f)*(1-Fade(Incident-.08f,Incident));
        float cabin=Fade(Incident-.04f,Incident+.04f)*(1-Fade(Incident+CockpitDuration-.04f,Incident+CockpitDuration+.04f));
        if(t>=RainPeak && t<Incident) cabin=1-Fade(RainPeak+KerbCabin-.04f,RainPeak+KerbCabin+.04f);
        float rain=Fade(RainIn,RainPeak);
        float splash=1-Mathf.SmoothStep(.04f,.42f,Math.Abs(t-RainPeak-KerbApex));
        float slide=Fade(Incident+.09f,Incident+.64f);
        float hit=Incident+FilmHit;
        float throttle=t<hit?1-Fade(hit-.08f,hit):0;
        float fade=1-Fade(Reveal-.36f,Reveal);
        float motor=t<Incident ? (.09f+.08f*pass)*(1-gt) : (.15f+.09f*cabin)*(1-.59f*slide);
        float pitch=t<Incident ? 1.01f+.31f*Fade(StormStart,StormPass)-.48f*(1-pass) : .48f+.88f*slideRpm;
        sound.FilmMotors(motor*throttle,pitch,.17f*gt,t<RainPeak?.98f:.48f+.88f*kerbRpm);
        sound.FilmWater(rain*(.12f+.10f*cabin)*fade,
            rain*(.07f+.13f*splash+.08f*cabin)*(1-Fade(Incident+.5f,Incident+1.16f)),
            slide*(1-Fade(hit-.08f,hit+.19f)));
        if(Crossed(hit)) sound.FilmStrike(filmImpact,filmWheel);
        if(Crossed(FilmReplyAt)) sound.FilmReply();
        sound.MixVoice(dt);
        float lift=Fade(OpeningShots[^1].At,Reveal-.31f);
        sound.CraneMotion(lift,false);
        sound.TowEngine(0,lift>0 && fade>.01f);
    }

    void DrawFilmResponse()
    {
        if(captionMode==0 || opening<FilmReplyAt || opening>FilmReplyAt+1.82f) return;
        const string text="PIT WALL    /    Recovery is on the way.";
        int px=CaptionPixels;
        float x=Size.X*.045f,y=Size.Y*.90f;
        Glass(x,y-px,Measure(text,px,bold)+28,2*px,captionContrast?1:.92f,captionContrast?1:.7f);
        Label(text,x+14,y,px,White,bold);
    }

    void StopFilmEffects()=>sound.EndFilmMix();
}

public partial class TrackAudio
{
    AudioStreamWav? filmReply;
    readonly List<(AudioStreamPlayer player,AudioStream stream,float db,float pitch,bool paused)> filmLevels=new();

    internal void PrepareFilmMix()
    {
        PreparePitAudio();
        PrepareTrackRecordings();
        // Keep the intro independent of the selected race voices. Read just
        // this take from the existing team recording, without loading a crew.
        if(filmReply==null)
        {
            const string bank=RadioFolder+"EngineerGPMore";
            var cue=JsonSerializer.Deserialize<Dictionary<string,int[]>>(Godot.FileAccess.GetFileAsString(bank+".json"))!["recovery"];
            using var source=GD.Load<AudioStreamWav>(bank+".wav");
            filmReply=new AudioStreamWav { MixRate=RadioRate, Format=AudioStreamWav.FormatEnum.Format16Bits,
                Data=source.Data.AsSpan(cue[0]*2,cue[1]*2).ToArray() };
        }
        foreach(var p in channels)
        {
            filmLevels.Add((p,p.Stream,p.VolumeDb,p.PitchScale,p.StreamPaused));
            p.StreamPaused=false;
        }
        high.Stream=LoadClip("v12_supercar_loop");
        low.Stream=LoadClip("v8_rev_loop");
    }

    internal void EndFilmMix()
    {
        Stop();
        foreach(var (player,stream,db,pitch,paused) in filmLevels)
        {
            player.Stream=stream;
            player.VolumeDb=db;
            player.PitchScale=pitch;
            player.StreamPaused=paused;
        }
        filmLevels.Clear();
    }

    static void FilmLoop(AudioStreamPlayer player,float level,float pitch)
    {
        if(level<=.001f)
        {
            if(player.Playing) player.Stop();
            return;
        }
        player.VolumeLinear=level;
        player.PitchScale=pitch;
        if(!player.Playing) player.Play();
    }

    internal void FilmMotors(float formula,float formulaPitch,float gt,float gtPitch)
    {
        FilmLoop(high,formula,formulaPitch);
        FilmLoop(low,gt,gtPitch);
    }

    internal void FilmWater(float rain,float spray,float slide)
    {
        FilmLoop(roofRain!,rain,.97f);
        FilmLoop(wind,spray,1.3f);
        FilmLoop(skid,.24f*slide,.83f+.18f*slide);
    }

    internal void FilmStrike(BarrierImpact hit,WheelDamage wheel)
    {
        Impact(true,hit.ClosingSpeed,wheel,hit.Material);
        // The score joins after the race limiter. Leave 4 dB of headroom
        // on the two coincident strikes in this shot only.
        impact.VolumeLinear*=.63f;
        fragments!.VolumeLinear*=.63f;
    }

    internal void FilmReply()
    {
        voice.Stream=filmReply;
        voice.VolumeLinear=.63f;
        Radio(false);
        voice.Play();
    }
}

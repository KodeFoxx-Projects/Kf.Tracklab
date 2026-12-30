using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TrackLab;

public partial class Studio
{
    const float FilmShiftAt=24.10f;
    internal const int FilmShiftVariant=(int)GearAccent.Blade-(int)GearAccent.Jet;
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
        var cue=OpeningShots[filmIndex];
        if(previous<CupStart && t>=CupStart) sound.EndFilmRoad();
        if(previous>=CupStart && previous<KyalamiStart && (t<CupStart || t>=KyalamiStart)) sound.EndFilmRun();
        // The pit crew runs its own clock and takes over the Formula loop.
        if(muted || (!focused && captureLeft<=0) || confirmExit || t>=Reveal ||
            cue.Camera is FilmCamera.CornerEdit or FilmCamera.Livery or FilmCamera.PitService)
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
        if(t<FilmPitStart)
        {
            float age=t-cue.At;
            if(t>=CupStart && t<KyalamiStart)
            {
                // Hold the same compact engine through the cut between British circuits.
                const float touch=JumpStart+FilmTouchdown;
                bool cup=t<MonsterStart, jump=t>=JumpStart;
                float start=cup?CupStart:jump?JumpStart:MonsterStart;
                float end=cup?MonsterStart:jump?KyalamiStart:JumpStart;
                float level=Fade(start,start+.09f)*(1-Fade(end-.11f,end));
                float rev=cup ? .65f+.25f*Fade(CupStart,DoningtonStart)-.16f*Fade(DoningtonStart,DoningtonStart+.17f)
                    +.21f*Fade(DoningtonStart+.17f,MonsterStart) :
                    jump ? .78f+.16f*Fade(JumpStart,JumpStart+.78f)-.23f*Fade(touch-.09f,touch+.12f) :
                    .39f+.18f*Fade(MonsterStart,MonsterStart+.61f)-.17f*Fade(MonsterStart+.97f,JumpStart);
                float ground=jump ? 1-Fade(JumpStart+.76f,JumpStart+.89f)+Fade(touch,touch+.08f) : 1;
                float scrub=cup ? 0 : jump ? Fade(touch,touch+.04f)*(1-Fade(touch+.04f,touch+.23f)) :
                    Fade(MonsterStart,MonsterStart+.31f)*(1-Fade(JumpStart-.49f,JumpStart));
                sound.FilmRun(cue.Cars[0].Class,level,rev,ground,scrub);
                if(Crossed(touch)) sound.FilmLanding();
                return;
            }
            bool monza=t>=BankStart && t<CupStart;
            float brake=cue.Camera==FilmCamera.Braking ? 1-Fade(cue.At+.58f,cue.At+.75f) : 0;
            float rpm=cue.Camera switch
            {
                FilmCamera.Helmet=>.81f+.45f*Fade(cue.At,OpeningShots[filmIndex+1].At),
                FilmCamera.Braking=>1.26f-.39f*Math.Min(1,age/.66f),
                FilmCamera.Kyalami=>.92f+.32f*Fade(KyalamiStart,FilmPitStart),
                _=>1.02f+.19f*Fade(BankStart,CupStart)
            };
            float formula=.17f*(1-.48f*brake)*(1-Fade(FilmPitStart-.14f,FilmPitStart));
            if(monza) formula*=1-Fade(CupStart-.08f,CupStart);
            sound.FilmPass(formula,rpm,brake);
            if(monza)
            {
                float station=shotOrigin+age*cue.Speed;
                var sample=shot.Road[SurfaceMap.Interval(shot.Road,station)];
                sound.FilmRoad(RoadPaving.At(film!,sample,station,cue.Cars[0].Lane),station,cue.Speed,
                    Vehicle.For(cue.Cars[0].Class).Wheelbase*.5f,sample.Covered,dt);
            }
            return;
        }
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
        float cut=t<FilmShiftAt ? 1 : .26f+.74f*Fade(FilmShiftAt+.038f,FilmShiftAt+.126f);
        sound.FilmMotors(motor*throttle,pitch,.17f*gt*cut,t<RainPeak?.98f:.48f+.88f*kerbRpm);
        if(Crossed(FilmShiftAt)) sound.FilmShift();
        float gravel=Fade(Incident+.87f,Incident+1.08f);
        sound.FilmWater(rain*(.12f+.10f*cabin)*fade,
            rain*(.07f+.13f*splash+.08f*cabin)*(1-Fade(Incident+.5f,Incident+1.16f)),
            slide*(1-gravel),gravel*(1-Fade(hit-.04f,hit+.18f)));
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
    AudioStreamWav? filmReply,filmShift;
    readonly List<(AudioStreamPlayer player,AudioStream stream,float db,float pitch,bool paused)> filmLevels=new();

    internal void PrepareFilmMix()
    {
        PreparePitAudio();
        PrepareTrackRecordings();
        gravel??=Ambience("gravel");
        filmShift??=Wave(MotorSynth.Shift(CarClass.GT,GearAccent.Jet+Studio.FilmShiftVariant),false);
        // Keep the intro independent of the selected race voices. Read just
        // this take from the existing team recording, without loading a crew.
        if(filmReply==null)
        {
            const string bank=RadioFolder+"EngineerGPMore";
            var cue=JsonSerializer.Deserialize<Dictionary<string,int[]>>(Godot.FileAccess.GetFileAsString(bank+".json"))!["recovery"];
            using var source=GD.Load<AudioStreamWav>(bank+".wav");
            byte[] pcm=new byte[checked(cue[1]*2)];
            if(source.Format==AudioStreamWav.FormatEnum.Qoa)
                QoaDecoder.DecodeMonoRange(source.Data,cue[0],cue[1],pcm);
            else if(source.Format==AudioStreamWav.FormatEnum.Format16Bits)
                source.Data.AsSpan(cue[0]*2,pcm.Length).CopyTo(pcm);
            else throw new InvalidOperationException("Film radio requires a PCM16 or QOA recording");
            filmReply=SpeechWave(pcm);
        }
        foreach(var p in channels)
        {
            filmLevels.Add((p,p.Stream,p.VolumeDb,p.PitchScale,p.StreamPaused));
            p.StreamPaused=false;
        }
        high.Stream=LoadClip("v12_supercar_loop");
        low.Stream=LoadClip("v8_rev_loop");
        exhaust.Stream=LoadClip("v6_sport_loop");
        intake.Stream=LoadClip("v8_idle_loop");
        bark.Stream=filmShift;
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

    internal void FilmPass(float formula,float rpm,float brake)
    {
        FilmLoop(high,formula,rpm);
        FilmLoop(brakeAir,.18f*brake,1.05f);
        FilmLoop(brakeTone,.065f*brake,1.16f);
    }

    // The same idle/rev recordings and pitch curves as FollowMotor. Keep
    // the race's selected engine and gearbox state intact through the film.
    internal void FilmRun(CarClass type,float level,float rev,float ground,float scrub)
    {
        bool cup=type==CarClass.FunCup, monster=type==CarClass.MonsterTruck;
        FilmLoop(high,0,1);
        FilmLoop(brakeAir,0,1);
        FilmLoop(brakeTone,0,1);
        FilmLoop(exhaust,cup?.14f*level:0,.57f+.74f*rev);
        FilmLoop(intake,cup?0:(monster?.21f:.13f)*level,monster?.57f+.74f*rev:.68f+.87f*rev);
        FilmLoop(low,(cup?.055f:.095f)*level*rev,monster?.32f+.41f*rev:cup?.34f+.48f*rev:.36f+.53f*rev);
        FilmLoop(texture,(monster?.04f:.08f)*level*ground,monster?.53f:1.10f);
        FilmLoop(skid,(monster?.085f:.115f)*scrub*level,monster?.69f:.91f);
    }

    internal void EndFilmRun()
    {
        low.Stop();
        exhaust.Stop();
        intake.Stop();
        skid.Stop();
        texture.Stop();
        joint.Stop();
    }

    internal void FilmLanding()
    {
        // The damped tyre compression used on slab joints, pitched down for both axles.
        joint.VolumeLinear=.42f;
        joint.PitchScale=.76f;
        joint.Play();
    }

    internal void FilmRoad(RoadFinish finish,float station,float speed,float reach,bool covered,float dt)
    {
        bool slab=finish==RoadFinish.Concrete;
        FilmLoop(texture,slab?.12f:.08f,(.43f+speed/52f)*(slab?1.04f:1));
        FollowJoints(station,speed,reach,1,slab,slab);
        BlendBridge(covered,false,dt);
    }

    internal void FilmShift()
    {
        shift.PitchScale=bark.PitchScale=1;
        shift.VolumeLinear=.12f;
        bark.VolumeLinear=.43f;
        shift.Play();
        bark.Play();
    }

    internal void EndFilmRoad()
    {
        texture.Stop();
        joint.Stop();
        jointStation=float.NaN;
        ResetBridge();
    }

    internal void FilmWater(float rain,float spray,float slide,float stones)
    {
        FilmLoop(roofRain!,rain,.97f);
        FilmLoop(wind,spray,1.3f);
        FilmLoop(skid,.24f*slide,.83f+.18f*slide);
        // The quiet gravel field recording runs at 2.9× in live driving.
        FilmLoop(gravel,2.1f*stones,1.12f);
    }

    internal void FilmStrike(BarrierImpact hit,WheelDamage wheel)
    {
        Impact(true,hit.ClosingSpeed,wheel,hit.Material);
        // The score joins after the race limiter. Leave nearly 5 dB of headroom
        // on the two coincident strikes in this shot only.
        impact.VolumeLinear*=.58f;
        fragments!.VolumeLinear*=.58f;
    }

    internal void FilmReply()
    {
        voice.Stream=filmReply;
        voice.VolumeLinear=.63f;
        Radio(false);
        voice.Play();
    }
}

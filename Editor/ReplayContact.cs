using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Reconstruct from recorded contact births instead of microphone audio.
    // Reconstruct cues only on forward playback. Seeking never fires a hit.
    void AdvanceReplay(Playback p,double delta)
    {
        if(!(delta>0) || !p.Playing || p.Scrubbing)
        {
            sound.StopReplayContact();
            return;
        }
        int prior=p.Index;
        float rate=ReplayRates[p.Rate];
        SeekReplay(p,p.Time+delta*rate,advancing:true);
        if(muted || !p.Playing || p.Index>=p.Tape.Count-1)
        {
            sound.StopReplayContact();
            return;
        }
        var tape=p.Tape;
        ref readonly var a=ref tape[p.Index];
        ref readonly var b=ref tape[p.Index+1];
        int onset=0;
        ClipFrame hit=default;
        for(int i=prior+1;i<=p.Index;i++)
        {
            ref readonly var frame=ref tape[i];
            if((frame.Events&ClipEvent.Impact)!=0 && frame.ImpactSpeed>hit.ImpactSpeed) hit=frame;
            onset|=frame.RimOnset;
        }

        float rubber=0,grass=0,gravel=0,rim=0,dirt=0,speed=0;
        int ticks=b.MarkTick-a.MarkTick;
        if(ticks>0 && a.Camera!=-10 && a.Remaining<=0)
        {
            // Cover the last tenth of a simulated second. Only four patches
            // can be born per tick. Bound work for imported clips as well.
            for(int i=shownThrough-1;i>=Math.Max(0,shownThrough-48);i--)
            {
                ref readonly var m=ref tape.MarkAt(i);
                int age=shownMarkTick-m.Tick;
                if(age>=12) break;
                float gain=m.Opacity*(1-age/12f);
                if(m.Surface==0) rubber=Math.Max(rubber,gain);
                else if(m.Surface==1) grass=Math.Max(grass,gain);
                else gravel=Math.Max(gravel,gain);
            }
            speed=a.Car.Origin.DistanceTo(b.Car.Origin)/(ticks*StepTime);
            // Steady rolling leaves no marks. The tape has motion per tyre
            // but no normal load, so weight supported dirt contacts equally.
            if(track.DirtCourse && speed>0 && !p.Body.Airborne && a.Tyres is {} tyres)
            {
                var pose=p.Body.Transform;
                var road=SurfaceMap.Project(layout.Road,new(pose.Origin.X,pose.Origin.Z),p.DirtRoadIndex);
                p.DirtRoadIndex=road.Index;
                float edge=road.HalfWidth(track.Width*.5f)-SurfaceMap.Inset(layout,road);
                var vehicle=Vehicle.For(carClass);
                var right=new Vector3(-road.Forward.Y,0,road.Forward.X);
                float side=right.Dot(pose.Basis.X)*vehicle.HalfTrack;
                float axle=-right.Dot(pose.Basis.Z)*vehicle.Wheelbase*.5f;
                for(int i=0;i<4;i++)
                    if(tyres[i].Motion!=TyreMotion.Unknown &&
                        Math.Abs(road.Offset+(i<2?axle:-axle)+(i%2==0?-side:side))<=edge)
                        dirt+=.25f;
            }
            if(a.RimMask>0) rim=Mathf.SmoothStep(1,16,speed);
            else if(a.RimMask<0) // Pre-contact clips only recorded the wheel state.
                foreach(ref readonly var wheel in tape.Wheels(p.Index))
                    if(wheel.Bare || wheel.Stage is WheelDamage.Torn or WheelDamage.Hanging or WheelDamage.Detached)
                        rim=Mathf.SmoothStep(1,16,speed);
        }
        sound.ReplayContact(rubber,grass,gravel,rim,hit.ImpactSpeed,rate,hit.Cue,hit.Side,onset,dirt,speed);
    }
}

public partial class TrackAudio
{
    // Separate players leave every live voice and paused playback position
    // intact. Reuse the precomputed tyre loops and collision samples.
    AudioStreamPlayer? replaySkid,replayGrass,replayGravel,replayRim,replayImpact,replayTap,replayKnock;
    bool replayContactActive;

    internal void ReplayContact(float skid,float grass,float gravel,float scrape,float hit,float rate,
        ImpactCue cue,float side,int onset,float dirt,float speed)
    {
        if(!replayContactActive && skid+grass+gravel+scrape+hit+onset+dirt<=0) return;
        replayContactActive=true;
        float pitch=Math.Clamp(MathF.Sqrt(rate),.55f,1.35f);
        void Loop(ref AudioStreamPlayer? voice,AudioStreamPlayer? source,float gain,float tone=1)
        {
            if(source==null || gain<=.001f)
            {
                if(voice?.Playing==true) voice.Stop();
                return;
            }
            if(voice==null)
            {
                voice=new AudioStreamPlayer { Bus=TyreBus,Stream=source.Stream };
                AddChild(voice);
            }
            voice.VolumeLinear=gain;
            voice.PitchScale=pitch*tone;
            if(!voice.Playing) voice.Play();
        }
        var mix=DirtMix(dirt,speed,skid,1);
        Loop(ref replaySkid,rubber,.55f*skid*mix.skid);
        Loop(ref replayGrass,brush,.6f*grass);
        Loop(ref replayGravel,stones,.75f*gravel+mix.bed,mix.pitch);
        Loop(ref replayRim,rim,.38f*scrape);
        AudioStreamPlayer Effect()
        {
            var player=new AudioStreamPlayer { Bus=EffectsBus };
            AddChild(player);
            return player;
        }
        if(onset!=0) Touch(replayTap??=Effect(),onset,pitch);
        if(hit<=1) return;
        if(cue.Damaged && fragments!=null) replayKnock??=Effect();
        PlayStrike(replayImpact??=Effect(),replayKnock,true,hit,side,cue,pitch);
    }

    internal void StopReplayContact()
    {
        if(!replayContactActive) return;
        replayContactActive=false;
        replaySkid?.Stop();
        replayGrass?.Stop();
        replayGravel?.Stop();
        replayRim?.Stop();
        replayImpact?.Stop();
        replayTap?.Stop();
        replayKnock?.Stop();
    }
}

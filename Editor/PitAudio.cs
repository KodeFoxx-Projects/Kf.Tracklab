using System;
using Godot;

namespace TrackLab;

public partial class TrackAudio
{
    [Flags]
    enum PitCue { None=0, Undo=1, Latch=2, Tighten=4, Drop=8, SetDown=16 }

    // Sample simulation time, never wall time. One render frame can span
    // both wheel fitting and tightening or even the final drop and release.
    struct PitClock
    {
        PitCue played;
        public int Stop { get; private set; }
        public bool Servicing { get; private set; }

        public PitCue Advance(float duration,float remaining,int completed,bool muted=false)
        {
            if(remaining<=0)
            {
                bool released=Servicing && completed>Stop && !muted && (played&PitCue.Drop)==0;
                Servicing=false;
                return released ? PitCue.Drop : PitCue.None;
            }
            if(!Servicing || Stop!=completed)
            {
                played=PitCue.None;
                Servicing=true;
                Stop=completed;
            }
            float elapsed=duration-remaining;
            var due=PitCue.None;
            if(elapsed>=.72f) due|=PitCue.Undo;
            if(elapsed>=1.53f) due|=PitCue.SetDown;
            if(elapsed>=2.15f) due|=PitCue.Latch;
            if(elapsed>=2.38f) due|=PitCue.Tighten;
            if(remaining<=.48f) due|=PitCue.Drop;
            var next=due & ~played;
            played|=due;
            return muted ? PitCue.None : next;
        }
    }

    PitClock pitClock;
    AudioStreamPlayer[] pitPlayers=[];
    AudioStreamPlayer pitAir=null!;

    void PreparePitAudio()
    {
        if(pitPlayers.Length!=0) return;
        pitAir=Channel(EffectsBus);
        pitAir.Stream=Wave(MotorSynth.PitAir());
        pitPlayers=new AudioStreamPlayer[5];
        for(int i=0;i<pitPlayers.Length;i++)
        {
            var player=pitPlayers[i]=Channel(EffectsBus);
            player.Stream=i switch {
                0=>Recording("gun_release"),
                2=>Recording("gun_tighten"),
                _=>Wave(PitSound((PitCue)(1<<i)),false)
            };
        }
    }

    internal void CancelPitAudio()
    {
        pitClock=default;
        pitAir?.Stop();
        foreach(var player in pitPlayers) player.Stop();
    }

    internal void FollowPitAudio(HotLap car,bool muted=false) =>
        FollowPitAudio(car.LastService.Duration,car.ServiceRemaining,car.CompletedStops,muted);

    void FollowPitAudio(float duration,float remaining,int completed,bool muted)
    {
        float scale=PitService.RoutineSeconds(model)/4;
        if(pitClock.Servicing && remaining<=0)
        {
            // At 8× a real-time wrench recording can outlast the stop.
            // Preserve only the jack drop on an actual release.
            if(completed<=pitClock.Stop) { CancelPitAudio(); return; }
            pitAir.Stop();
            for(int i=0;i<pitPlayers.Length;i++)
                if(i!=3) pitPlayers[i].Stop();
        }
        if(remaining>0)
        {
            if(muted) pitAir.Stop();
            else
            {
                // Air lines load up around the two gun passes. Keep a quiet
                // compressor under the wheel exchange and any extra repairs.
                float t=(duration-remaining)/scale;
                float load=Mathf.SmoothStep(.52f,.72f,t)*(1-Mathf.SmoothStep(.98f,1.31f,t))+
                    Mathf.SmoothStep(2.23f,2.38f,t)*(1-Mathf.SmoothStep(2.68f,3.04f,t));
                pitAir.VolumeLinear=(.13f+.065f*load)*Mathf.SmoothStep(0,.14f,duration-remaining)*Mathf.SmoothStep(0,.16f,remaining);
                if(!pitAir.Playing) pitAir.Play();
            }
        }
        var due=pitClock.Advance(duration/scale,remaining/scale,completed,muted);
        if(due!=PitCue.None) PlayPitCues(due);
    }

    void PlayPitCues(PitCue due)
    {
        if((due&PitCue.Latch)!=0) due&=~PitCue.SetDown;
        if((due&PitCue.Tighten)!=0)
        {
            pitPlayers[0].Stop();
            due&=~PitCue.Undo;
        }
        for(int i=0;i<pitPlayers.Length;i++)
        {
            if(((int)due & (1<<i))==0) continue;
            var player=pitPlayers[i];
            float pitch=model==CarClass.Truck?.87f:model==CarClass.Formula?1.09f:1f;
            player.PitchScale=pitch*(i==0?.94f:i==2?1.07f:1);
            player.VolumeLinear=i is 0 or 2?.79f:i==3?.49f:.58f;
            player.Play();
        }
    }

    // The old tyre lands on rubber. The incoming rim clicks against the
    // hub twice, with a much shorter ring than the jack unloading.
    static byte[] PitSound(PitCue cue)
    {
        const int rate=MotorSynth.Rate;
        float duration=cue==PitCue.Latch?.145f:.25f;
        var pcm=new byte[2*(int)(duration*rate)];
        var random=new Random(200+(int)cue);
        float air=0;
        for(int i=0;i<pcm.Length/2;i++)
        {
            float t=(float)i/rate;
            float noise=random.NextSingle()*2-1;
            air+=.31f*(noise-air);
            float v;
            if(cue==PitCue.SetDown)
            {
                float bounce=Math.Max(0,t-.068f);
                v=(.82f*MathF.Sin(660*t)+.47f*air)*MathF.Exp(-26*t)+
                    .32f*MathF.Sin(830*bounce)*MathF.Exp(-42*bounce);
            }
            else if(cue==PitCue.Latch)
            {
                float strike=t<.045f?t:t-.045f;
                v=.49f*MathF.Sin(t*1160)*MathF.Exp(-t*29)+.86f*noise*MathF.Exp(-strike*180)+MathF.Exp(-strike*36)*
                    (.30f*MathF.Sin(t*3780)+.20f*MathF.Sin(t*11320));
            }
            else
            {
                float impact=Math.Max(0,t-.038f);
                v=.42f*air*MathF.Exp(-t*26)+MathF.Exp(-impact*20)*
                    (.68f*MathF.Sin(impact*498)+.32f*MathF.Sin(impact*844));
            }
            float fade=Math.Clamp(t*1200,0,1)*Math.Clamp((duration-t)*48,0,1);
            short sample=(short)(31000*MathF.Tanh(v)*fade);
            pcm[2*i]=(byte)sample;
            pcm[2*i+1]=(byte)(sample>>8);
        }
        return pcm;
    }
}

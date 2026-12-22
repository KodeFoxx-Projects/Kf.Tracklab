using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // The full smoke reaches the grid with an actual radio call on air.
    // Exercise both optional music sources without changing saved preferences.
    void CheckRaceMusic(bool speaking)
    {
        var previous=(song,raceMusic);
        try
        {
            for(song=0;song<Songs.Length;song++)
            {
                raceMusic=true;
                MixAmbience(speaking?.25f:1f);
                var player=song==0?menuTrack:fullSong;
                float level=player.VolumeLinear/(.073f*MusicGain*(song==0?1:1.16f));
                if(!player.HasStreamPlayback() || (speaking ? level is <.42f or >.6f : level is <.985f or >1.015f))
                    throw new InvalidOperationException($"Unexpected radio mix for {Songs[song]} at {level}, speaking={speaking}");
                raceMusic=false;
                MixAmbience(0);
                if(menuTrack.HasStreamPlayback() || fullSong.HasStreamPlayback())
                    throw new InvalidOperationException("Music still playing after opting out");
            }
        }
        finally
        {
            (song,raceMusic)=previous;
            MixAmbience(0);
        }
    }

    // --loading-probe checks actual Godot players even with the Dummy driver.
    // Advance only the mix clock so a slow machine cannot miss a short fade.
    async Task VerifyLoadingAudio(Func<Task> frame)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Loading audio · "+detail);
        }
        Check(isolated && !home && !circuitFlyover && view==View.Plan,"fresh isolated profile");
        var saved=(song,levels[1],muted,raceMusic,focused,confirmExit,opening,studioAge,warmupFrames,flyoverClock);
        try
        {
            focused=true;
            confirmExit=false;
            for(song=0;song<Songs.Length;song++)
            {
                var chosen=song==0?menuTrack:fullSong;
                var other=song==0?fullSong:menuTrack;
                StopAtmosphere();
                muted=true;
                BeginLoadingAudio();
                Check(!chosen.Playing && !other.Playing,"mute");
                muted=false;
                levels[1]=0;
                BeginLoadingAudio();
                Check(!chosen.Playing,"zero gain");
                levels[1]=.42f;
                BeginLoadingAudio();
                await frame();
                Check(chosen.Playing && !other.Playing && chosen.VolumeLinear>0,"selected theme");
                ulong Playback()=>chosen.GetStreamPlayback().GetInstanceId();
                ulong first=Playback();
                BeginLoadingAudio();
                Check(chosen.HasStreamPlayback() && Playback()==first,"venue continuity");
                StopAtmosphere();
                home=true;
                opening=studioAge=0;
                warmupFrames=3;
                MixAmbience(20);
                Check(!chosen.HasStreamPlayback() && !other.HasStreamPlayback() &&
                    !music.Playing && !studioChime.Playing,"silent studio warm-up");
                warmupFrames=0;
                MixAmbience(.04f);
                Check(!chosen.HasStreamPlayback() && !other.HasStreamPlayback(),"theme over studio voice");
                home=false;
                studioAge=StudioDuration;
                foreach(bool keep in new[]{false,true})
                {
                    raceMusic=keep;
                    BeginLoadingAudio();
                    first=Playback();
                    flyoverClock=0;
                    BeginFlightAudio();
                    float held=chosen.VolumeLinear;
                    flyoverClock=.12f;
                    MixFlightAudio();
                    Check(chosen.VolumeLinear>0 && chosen.VolumeLinear<held,"crossfade");
                    confirmExit=true;
                    MixFlightAudio();
                    Check(chosen.StreamPaused,"pause");
                    confirmExit=false;
                    MixFlightAudio();
                    // Playing also reflects the asynchronous audio thread.
                    // The player's live playback is stable across a rapid pause.
                    Check(chosen.HasStreamPlayback() && !chosen.StreamPaused && Playback()==first,"resume");
                    if(keep) { flyoverClock=.3f; MixFlightAudio(); }
                    else EndFlightAudio(); // rapid skip
                    Check(!fadingGarage && !other.HasStreamPlayback() && chosen.HasStreamPlayback()==keep &&
                        chosen.VolumeLinear<.0005f && (!keep || Playback()==first),"race music preference");
                }
            }
        }
        finally
        {
            EndFlightAudio();
            StopAtmosphere();
            home=false;
            (song,levels[1],muted,raceMusic,focused,confirmExit,opening,studioAge,warmupFrames,flyoverClock)=saved;
        }
        GD.Print("Loading audio passed · silent ident warm-up, both venue themes, mute, flyover hold, skip and race music preference");
    }
}

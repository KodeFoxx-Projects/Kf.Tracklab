using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] Songs=["After Hours","Racing Game Menu"];
    static readonly string[] LayerNames=["Keys","Bass","Beat","Lead"];
    static readonly float[] LayerLevels=[1,.9f,.795f,.925f];
    const float EditorMusicLevel=.092f;
    readonly bool[] layers=[true,true,true,true];
    readonly float[] stemGain=new float[4];
    readonly AudioStreamSynchronized arrangement=new() { StreamCount=4 };
    readonly AudioStreamPlayer menuTrack=new(), fullSong=new(), venue=new(), workshop=new(), filmCrowd=new();
    int song;
    bool quietUi;

    static AudioStreamOggVorbis? InterfaceSample(string name,bool loop=false)
    {
        string path="res://Assets/Interface/"+name+".ogg";
        if(!ResourceLoader.Exists(path)) return null;
        var stream=GD.Load<AudioStreamOggVorbis>(path);
        stream.Loop=loop;
        return stream;
    }
    void InitAtmosphere()
    {
        static AudioStreamWav Original(string name)
        {
            var stream=GD.Load<AudioStreamWav>("res://Assets/"+name+".wav");
            stream.LoopMode=AudioStreamWav.LoopModeEnum.Forward;
            stream.LoopEnd=30*32000;
            return stream;
        }
        // Every instrument spans the same twelve bars. Running a silent stem
        // inside the same playback keeps live switches on the same audio frame.
        for(int i=0;i<layers.Length;i++)
        {
            AudioStream? stem=InterfaceSample(LayerNames[i].ToLowerInvariant(),true);
            if(stem==null && i==0) stem=Original("AfterHours");
            arrangement.SetSyncStream(i,stem);
            stemGain[i]=layers[i]?LayerLevels[i]:0;
            arrangement.SetSyncStreamVolume(i,Mathf.LinearToDb(Math.Max(.00001f,stemGain[i])));
        }
        void Channel(AudioStreamPlayer player,AudioStream? stream)
        {
            player.Stream=stream;
            player.VolumeDb=-80;
            AddChild(player);
        }
        Channel(menuTrack,arrangement);
        Channel(fullSong,InterfaceSample("menu",true));
        AddChild(flyoverScore);
        Channel(venue,Original("PitLane"));
        Channel(workshop,InterfaceSample("garage",true));
        Channel(filmCrowd,GD.Load<AudioStreamMP3>("res://Assets/SurfaceAudio/crowd.mp3"));
        InitInterfaceAudio();
        ApplyLevels();
    }

    void BridgeCue()
    {
        // A short switch snap under the confirmation. PlayCue also suppresses
        // the extra click that mouse activation would otherwise add.
        PlayCue(Cue.Click);
        PlayCue(Cue.Confirm);
    }

    void StopAtmosphere()
    {
        if(mixOpen) { SavePreferences(); mixOpen=false; }
        menuTrack.Stop();
        fullSong.Stop();
        flyoverScore.Stop();
        venue.Stop();
        filmCrowd.Stop();
        workshop.Stop();
        foreach(var player in uiVoices) player?.Stop();
    }

    // Let the audio thread carry the selected loop through synchronous scene
    // creation too. Skip and the designer keep this exact playback position.
    void BeginLoadingAudio()
    {
        if(muted || MusicGain<=0) return;
        var player=song==0?menuTrack:fullSong;
        if(player.Stream==null || player.HasStreamPlayback()) return;
        player.VolumeLinear=EditorMusicLevel*MusicGain*(song==0?1:1.16f);
        player.Play();
    }

    // Snapshot the actual mix, including a song switch already in progress.
    // A held or cancelled flight must also hand back its audio channels.
    (float stems,float song,float pit,float tools) flightMix;
    bool fadingGarage;
    void BeginFlightAudio()
    {
        flightMix=(menuTrack.VolumeLinear,fullSong.VolumeLinear,venue.VolumeLinear,workshop.VolumeLinear);
        fadingGarage=true;
    }
    void MixFlightAudio()
    {
        if(!fadingGarage) return;
        if(muted || flyoverClock>=.27f) { EndFlightAudio(); return; }
        float fade=1-Mathf.SmoothStep(0,.27f,flyoverClock);
        void Fade(AudioStreamPlayer player,float level)
        {
            // A paused or just-resumed stream still owns its playback.
            if(!player.HasStreamPlayback()) return;
            player.StreamPaused=!focused || confirmExit;
            player.VolumeLinear=level*fade;
        }
        Fade(menuTrack,flightMix.stems);
        Fade(fullSong,flightMix.song);
        Fade(venue,flightMix.pit);
        Fade(workshop,flightMix.tools);
    }
    void EndFlightAudio()
    {
        if(!fadingGarage) return;
        fadingGarage=false;
        // The usual ambience mixer brings the pit bed back under the engine.
        // Race music is opt-in. A fast skip must obey it on this very frame.
        void Release(AudioStreamPlayer player,bool keep)
        {
            player.VolumeDb=-80;
            player.StreamPaused=false;
            if(muted || !keep) player.Stop();
        }
        Release(menuTrack,raceMusic && song==0);
        Release(fullSong,raceMusic && song==1);
        Release(venue,true);
        Release(workshop,true);
    }
    void MixAmbience(float dt)
    {
        if(!focused && mixDrag>=0) { mixDrag=-1; SavePreferences(); }
        bool silence=muted || levels[0]<=0;
        if(!quietUi && silence) foreach(var player in uiVoices) player.Stop();
        quietUi=silence;
        float gain=0;
        if(view==View.Race && !racePaused && layout.Pit.Length>1)
        {
            float d=V.Distance(race.Position,layout.Pit[layout.Pit.Length/2].Position);
            gain=.13f*(1-Mathf.SmoothStep(25,150,d));
        }
        bool racing=view==View.Race;
        // Start the chosen loop one beat before the title clears. The last
        // orchestral chord and the default theme share F-sharp minor.
        float menuIn=home?Mathf.SmoothStep(Reveal-(song==0?60f/96:60f/165),Sting-.21f,opening):0;
        bool menus=!home && !racing && (view!=View.Lap || loadingVenue!=null);
        bool garage=home && opening>=Reveal || dialog==Dialog.Setup;
        float musicLevel=(mixOpen?.147f:menus?EditorMusicLevel:home?.147f*menuIn:racing && raceMusic?.073f:0)*MusicGain;
        float radioGain=racing && raceMusic && !mixOpen?sound.RadioGain:1;
        bool cut=racing && !requestFlyover && !raceMusic && !mixOpen;
        for(int i=0;i<layers.Length;i++)
        {
            float target=layers[i]?LayerLevels[i]:0;
            if(stemGain[i]==target) continue;
            stemGain[i]=Mathf.MoveToward(stemGain[i],target,dt*10);
            arrangement.SetSyncStreamVolume(i,Mathf.LinearToDb(Math.Max(.00001f,stemGain[i])));
        }
        void Set(AudioStreamPlayer player,float target,bool instant=false,float narration=1)
        {
            if(player.Stream==null) return;
            if(muted || instant) target=0;
            if(target>0 && !player.Playing)
            {
                // Stop() retains the last gain. A restarted theme must fade
                // up from silence even after skipping, lowering the mixer or
                // backing out of a different song.
                player.VolumeDb=-80;
                player.Play();
            }
            if(!player.Playing) return;
            // Follow the voice envelope quickly enough to clear the first word.
            target*=narration;
            float rate=narration<1?32:mixOpen?15:home && studioAge<StudioDuration?13:6;
            float next=muted || instant?0:Mathf.Lerp(player.VolumeLinear,target,1-MathF.Exp(-rate*dt));
            if(target==0 && next<.0005f)
            {
                player.VolumeDb=-80;
                player.Stop();
            }
            else player.VolumeLinear=next;
        }
        // The stands rise behind the main straight. Leave the hit and
        // final chord clear, and cut immediately when the film is skipped.
        float audience=Mathf.SmoothStep(4.6f,6.6f,opening)*(1-Mathf.SmoothStep(25.2f,26.5f,opening));
        float close=Mathf.SmoothStep(19.0f,21.8f,opening)*(1-Mathf.SmoothStep(22.1f,23.2f,opening));
        Set(filmCrowd,audience*(.076f+.13f*close)*levels[2],!home || film==null || silence);
        Set(menuTrack,song==0?musicLevel:0,cut,radioGain);
        Set(fullSong,song==1?musicLevel*1.16f:0,cut,radioGain);
        // Let the theme settle before the garage tools and pit engines enter.
        // Both loops still start at the reveal so the mix opens on their beds.
        float room=home?.025f+.975f*Mathf.SmoothStep(1.05f,4.2f,orbitTime):1;
        Set(venue,(garage?.068f*room:gain)*levels[2]);
        Set(workshop,(garage?.13f*room:gain*.70f)*levels[2]);
        if(mixOpen) QueueRedraw();
    }

    Rect2 SongArea(int index)=>new(MixArea.Position+new Vector2(464+index*199,125),new(191,42));
    void DrawScore(float x,float y)
    {
        const float width=390;
        bool loops=song==0;
        int bpm=loops?96:165;
        var player=loops?menuTrack:fullSong;
        bool audible=!muted && MusicGain>0 && player.Playing && (!loops || Array.IndexOf(layers,true)>=0);
        Label("SOUNDTRACK",x,y+7,13,Dim,bold);
        Label(bpm+" BPM",x+width,y+7,13,Dim,bold,1);
        for(int i=0;i<Songs.Length;i++)
        {
            int id=i;
            var slot=SongArea(i);
            bool selected=song==i;
            Box(slot,selected?Accent:Hot(slot)?Divider:Hover,8);
            Center(Songs[i],slot,14,selected?OnAccent:Text,bold);
            Register(slot,()=>{song=id;SavePreferences();},pad:PadFocus.Item);
        }
        int beat=audible?(int)(player.GetPlaybackPosition()*bpm/60)%16:-1;
        string artist=loops?"TrackLab":"MintoDog";
        Label(artist,x,y+92,14,Text,bold);
        float start=x+width-219;
        for(int i=0;i<16;i++)
        {
            float at=start+13*i+(i/4)*4;
            int h=i==beat?18:i%4==0?12:7;
            Box(new(at,y+92-h*.5f,9,h),i==beat?High:i<beat?Dim:Divider,2);
        }
        Label("AFTER HOURS",x,y+136,13,Dim,bold);
        Label(loops?"Live layers":"Select a layer to switch",x+width,y+136,13,Dim,medium,1);
        for(int i=0;i<layers.Length;i++)
        {
            int id=i;
            var slot=new Rect2(x+i%2*199,y+159+i/2*54,191,46);
            bool active=loops && layers[i];
            Box(slot,Hot(slot)?Divider:active?Active:Ink,8);
            float cy=slot.GetCenter().Y;
            float lx=slot.Position.X;
            Icon(active?"sound":"mute",new(lx+23,cy),active?High:Dim,19);
            Label(LayerNames[i],lx+46,cy,14,active?Text:Dim,bold);
            if(active) Icon("check",new(slot.End.X-22,cy),High,17);
            Register(slot,()=>{
                layers[id]=song!=0 || !layers[id];
                song=0;
                SavePreferences();
            },pad:PadFocus.Item);
        }
        var raceSwitch=new Rect2(x,y+278,width,75);
        Box(raceSwitch,Hot(raceSwitch)?Hover:Ink,10);
        Label("Music while racing",x+16,y+302,16,Text,bold);
        Label("Keep this soundtrack on during hotlaps",x+16,y+328,13,Dim);
        float sx=x+width-63;
        Box(new(sx,y+302,46,26),raceMusic?Accent:Divider,13);
        Dot(new(sx+(raceMusic?33:13),y+315),9,raceMusic?OnAccent:Text);
        Register(raceSwitch,()=>{raceMusic=!raceMusic;SavePreferences();},pad:PadFocus.Item);
    }
}

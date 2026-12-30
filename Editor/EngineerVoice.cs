using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace TrackLab;

public partial class TrackAudio
{
    const string MotorBus="TrackLab motor", CrowdBus="TrackLab crowd", VoiceBus="TrackLab voice", EffectsBus="TrackLab effects";
    const int RadioRate=16000;
    AudioStreamPlayer voice=null!, diesel=null!;
    public const int GpSpeaker=4;
    public const int GpFemaleSpeaker=5;
    static readonly string[] RadioBanks=["Engineer","EngineerB","EngineerF","EngineerK","EngineerGP","EngineerGPF"];
    const string RadioFolder="res://Assets/Radio/";
    readonly record struct VoiceClip(byte[] Buffer,int StartSample,int SampleCount,bool IsQoa);
    readonly Dictionary<string,VoiceClip>?[] speech=new Dictionary<string,VoiceClip>?[RadioBanks.Length];
    Dictionary<string,string[]>? dialogue;
    readonly Dictionary<string,TakeCycle> takeCycles = new();
    float duck;
    // The menu loops stay on Master and bypass the positional race effects.
    internal float RadioGain => duck==0?1:Mathf.DbToLinear(duck);
    void InitRadioMix()
    {
        foreach(string name in new[]{MotorBus,CrowdBus,EffectsBus,VoiceBus})
        {
            int bus=AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(bus,name);
            // The stands bypass car pan, distance loss, Doppler and reflections.
            AudioServer.SetBusSend(bus,name is VoiceBus or CrowdBus?ProgramBus:RaceBus);
            if(name==CrowdBus)
            {
                AudioServer.AddBusEffect(bus,standStereo);
                AudioServer.AddBusEffect(bus,standDuck);
            }
        }
        foreach(var player in new[]{low,high,exhaust,intake,bark,overrun,shift}) player.Bus=MotorBus;
        impact.Bus=texture.Bus=wind.Bus=EffectsBus;
        comms.Bus=VoiceBus;
        voice=Channel(VoiceBus);
        diesel=Channel(EffectsBus);
        crane=Channel(EffectsBus);
        crane.Stream=Wave(CollisionSynth.Hydraulic());
    }
    void RemoveMix()
    {
        foreach(string name in new[]{VoiceBus,EffectsBus,CrowdBus,MotorBus})
        {
            int index=AudioServer.GetBusIndex(name);
            if(index>0) AudioServer.RemoveBus(index);
        }
    }
    public void Mix(float engine,float tyres,float radio,float effects,float crowd)
    {
        static void Set(string name,float gain)
        {
            int index=AudioServer.GetBusIndex(name);
            if(index>0) AudioServer.SetBusVolumeDb(index,Mathf.LinearToDb(Math.Clamp(gain,.00001f,1)));
        }
        Set(MotorBus,engine); Set(TyreBus,tyres); Set(VoiceBus,radio); Set(EffectsBus,effects); Set(CrowdBus,crowd);
        voiceAudible=radio>.01f;
        if(!voiceAudible && SpeechBusy) StopVoice();
    }
    bool voiceAudible=true;
    public bool SpeechPlaying => voice?.Playing==true;
    internal bool SpeechBusy => requestedSpeech!=null || SpeechPlaying;
    internal static float RadioEnvelope(float current,bool speaking,float dt)
    {
        float target=speaking?-6.5f:0;
        float next=Mathf.Lerp(current,target,1-MathF.Exp(-dt*(target<current?27:4)));
        return Math.Abs(next-target)<.01f?target:next;
    }
    public void MixVoice(float dt)
    {
        duck=RadioEnvelope(duck,voiceAudible && SpeechPlaying,dt);
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(RaceBus),duck);
        standDuck.VolumeDb=duck;
    }
    public void StopVoice()
    {
        requestedSpeech=null;
        voice?.Stop(); comms?.Stop();
        duck=0;
        standDuck.VolumeDb=0;
        int bus=AudioServer.GetBusIndex(RaceBus);
        if(bus>0) AudioServer.SetBusVolumeDb(bus,0);
    }
    AudioStreamPlayer crane=null!;
    bool engineStopped;
    internal void CutEngine()
    {
        if(engineStopped) return;
        ResetBridge();
        engineStopped=true;
        low.Stop(); high.Stop(); exhaust.Stop(); intake.Stop(); overrun.Stop();
        shift.Stop(); bark.Stop();
        CancelPitAudio();
    }

    public void ShutDownWreck()
    {
        CutEngine();
        rim.Stop();
        wind.Stop(); texture.Stop(); skid.Stop(); rubber.Stop();
    }
    public void CraneMotion(float lift,bool muted)
    {
        if(lift<=0 || lift>=1) { crane.Stop(); return; }
        if(muted) return;
        if(!crane.Playing) crane.Play();
        float winch=.45f+.55f*MathF.Abs(MathF.Sin(lift*3*Mathf.Pi));
        crane.PitchScale=.84f+.21f*winch;
        crane.VolumeLinear=.24f*winch;
    }
    public void TowEngine(float speed,bool active)
    {
        if(!active) { diesel.Stop(); return; }
        if(!diesel.Playing) { diesel.Stream=LoadClip("diesel_truck_idle_loop"); diesel.Play(); }
        diesel.VolumeLinear=.12f+.044f*Math.Min(speed,8);
        diesel.PitchScale=.72f+.087f*Math.Min(speed,8);
    }

    void PrepareRadio()
    {
        dialogue??=JsonSerializer.Deserialize<Dictionary<string,string[]>>(Godot.FileAccess.GetFileAsString(RadioFolder+"Dialogue.json"))!;
    }

    public static int VoiceIndex(bool useFemale,bool alternate)=>(useFemale?2:0)+(alternate?1:0);

    // Load both selected speakers before the race. Keep just those two
    // sets of PCM when the player auditions several voices in the garage.
    public void PrepareVoices(int driver,int engineer)
    {
        while(PrepareNextVoice(driver,engineer)) { }
    }

    // The pit loading screen can yield between speakers. LoadVoice only
    // publishes a bank after validating all its cues.
    internal bool PrepareNextVoice(int driver,int engineer)
    {
        if(driver>=GpSpeaker) throw new ArgumentException("GP voices are engineer only",nameof(driver));
        for(int i=0;i<speech.Length;i++)
            if(i!=driver && i!=engineer) speech[i]=null;
        if(speech[driver]==null) LoadVoice(driver);
        else if(speech[engineer]==null) LoadVoice(engineer);
        else return false;
        return true;
    }

    Dictionary<string,VoiceClip> LoadVoice(int speaker)
    {
        if(speech[speaker] is {} loaded) return loaded;
        PrepareRadio();
        string name=RadioBanks[speaker];
        var clips=new Dictionary<string,VoiceClip>();
        foreach(string suffix in new[]{"","Extra","More","Pit","Coach","Impact","Flags","Technique","Weather","Forecast","Lessons","Diagnostics","Service","Cooling","Rubber"})
        {
            if(suffix=="More" && speaker<GpSpeaker) continue;
            string part=name+suffix;
            string path=RadioFolder+part;
            using var stream=GD.Load<AudioStreamWav>(path+".wav");
            var index=JsonSerializer.Deserialize<Dictionary<string,int[]>>(Godot.FileAccess.GetFileAsString(path+".json"))!;
            var raw=stream.Data;
            bool qoa=stream.Format==AudioStreamWav.FormatEnum.Qoa;
            int totalSamples;
            if(qoa)
            {
                if(stream.Stereo || stream.MixRate!=RadioRate || !QoaDecoder.TryValidateMono(raw,RadioRate,out totalSamples))
                    throw new InvalidOperationException("Radio bank "+part+" needs mono QOA at 16 kHz");
            }
            else if(stream.Format==AudioStreamWav.FormatEnum.Format16Bits && stream.MixRate==RadioRate && !stream.Stereo)
            {
                totalSamples=raw.Length/2;
            }
            else
                throw new InvalidOperationException("Radio bank "+part+" needs mono PCM16 or QOA at 16 kHz");
            foreach(var (key,range) in index)
            {
                if(range is not [>=0,>0] || range[0]>totalSamples-range[1])
                    throw new InvalidOperationException("Bad radio cue "+key);
                clips.Add(key,new(raw,range[0],range[1],qoa));
            }
        }
        foreach(var (cue,takes) in dialogue!)
        {
            if(takes.Length<3) throw new InvalidOperationException("Missing alternate radio takes for "+cue);
            for(int i=0;i<takes.Length;i++)
            {
                string id=TakeId(cue,i);
                if(!clips.ContainsKey(id)) throw new InvalidOperationException("Missing radio take "+name+" "+id);
            }
        }
        return speech[speaker]=clips;
    }

    static string TakeId(string cue,int index)=>index==0?cue:cue+"_"+(index+1);

    sealed class TakeCycle
    {
        readonly int[] order;
        int next;
        public TakeCycle(int count)
        {
            order=new int[count];
            for(int i=0;i<count;i++) order[i]=i;
            Random.Shared.Shuffle(order);
        }

        public int Next()
        {
            if(next==order.Length)
            {
                int last=order[^1];
                Random.Shared.Shuffle(order);
                if(order[0]==last)
                {
                    int other=Random.Shared.Next(1,order.Length);
                    (order[0],order[other])=(order[other],order[0]);
                }
                next=0;
            }
            return order[next++];
        }
    }

    // Choose only when a call goes on air. Replaced orders must not consume
    // a take, otherwise two consecutive audible lines could still repeat.
    public (string Key,string Caption) ChooseDialogue(string cue,bool linked=false)
    {
        var takes=dialogue![cue];
        // The first take says "both". A linked section can cover as many as
        // four turns, so shuffle only the three applicable takes together.
        int first=linked && cue=="linkgain"?1:0;
        string group=first==0?cue:"linkgain-section";
        if(!takeCycles.TryGetValue(group,out var cycle)) takeCycles[group]=cycle=new TakeCycle(takes.Length-first);
        int index=first+cycle.Next();
        return (TakeId(cue,index),takes[index]);
    }

    const int LeadSamples=1760, TailSamples=1920;
    sealed record SpeechPlan(VoiceClip[] Clips,int Samples,bool Driver);
    SpeechPlan? requestedSpeech, renderingSpeech;
    Task<byte[]>? speechTask;
    bool speechPaused, speechFocused=true;

    // Resolve the bank and exact duration on the main thread. The worker
    // holds read-only ranges even if the garage evicts the speaker's bank.
    SpeechPlan PlanSpeech(string keys,int speaker,bool driver)
    {
        var bank=LoadVoice(speaker);
        var tokens=keys.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        // The banks include 40 ms of padding at each end. Tighten the
        // internal pauses of spoken clocks without clipping any consonants.
        const int trim=RadioRate*32/1000;
        bool Number(string key)=>char.IsAsciiDigit(key[0]) || key=="point";
        var clips=new VoiceClip[tokens.Length];
        int length=LeadSamples+TailSamples;
        for(int i=0;i<tokens.Length;i++)
        {
            var clip=bank[tokens[i]];
            int cut=Number(tokens[i])?trim:0;
            clips[i]=clip with { StartSample=clip.StartSample+cut, SampleCount=clip.SampleCount-2*cut };
            length+=clips[i].SampleCount;
        }
        return new(clips,length,driver);
    }

    // A single contiguous PCM buffer keeps number groups sample-accurate.
    static byte[] RenderPcm(SpeechPlan plan)
    {
        int length=plan.Samples;
        var pcm=new byte[length*2];
        int cursor=LeadSamples;
        foreach(var clip in plan.Clips)
        {
            int offset=clip.StartSample, samples=clip.SampleCount;
            var dest=pcm.AsSpan(2*cursor,2*samples);
            if(clip.IsQoa) QoaDecoder.DecodeMonoRange(clip.Buffer,offset,samples,dest);
            else clip.Buffer.AsSpan(2*offset,2*samples).CopyTo(dest);
            cursor+=samples;
        }
        // The handset and receiver share a narrow passband. Keep a little
        // carrier hiss under the voice, with short, irregular crackle bursts
        // that are quieter under consonants. Release the squelch after speech.
        float bass=0, mid=0, lowNoise=0, highNoise=0, burst=0, envelope=0;
        var random=new Random(length+plan.Clips.Length);
        for(int i=0;i<length;i++)
        {
            float x=(short)(pcm[i*2]|pcm[i*2+1]<<8)/32768f;
            bass+=.105f*(x-bass);
            mid+=.72f*((x-bass)-mid);
            envelope+=(Math.Abs(mid)-envelope)*.014f;
            float gain=Math.Min(1,Math.Min(i,length-i)/145f);
            float hiss=random.NextSingle()*2-1;
            lowNoise+=.19f*(hiss-lowNoise);
            highNoise+=.79f*(hiss-highNoise);
            burst*=.981f;
            if(random.Next(2100)==0) burst=.06f+.13f*random.NextSingle();
            float bed=i<1000 || i>=cursor ? .102f : .042f-.018f*Math.Min(1,envelope*11);
            float staticMix=(highNoise-lowNoise)*(bed+burst/(1+envelope*12));
            short v=(short)(gain*30000*MathF.Tanh(2.15f*mid+staticMix));
            pcm[2*i]=(byte)v;
            pcm[2*i+1]=(byte)(v>>8);
        }
        return pcm;
    }
    static AudioStreamWav SpeechWave(byte[] pcm) =>
        new(){MixRate=RadioRate,Data=pcm,Format=AudioStreamWav.FormatEnum.Format16Bits};

    // Synchronous reference for PCM comparisons in the audio probes.
    internal AudioStreamWav RenderSpeech(string keys,int speaker) =>
        SpeechWave(RenderPcm(PlanSpeech(keys,speaker,false)));

    public float Transmit(string keys,int speaker,bool driver)
    {
        if(driver && speaker>=GpSpeaker) throw new ArgumentException("GP voices are engineer only",nameof(speaker));
        var plan=PlanSpeech(keys,speaker,driver);
        if(voiceAudible && speechFocused)
        {
            voice.Stop(); comms.Stop();
            requestedSpeech=plan;
            if(speechTask==null) StartSpeech(plan);
        }
        return (float)plan.Samples/RadioRate;
    }

    void StartSpeech(SpeechPlan plan)
    {
        renderingSpeech=plan;
        speechTask=Task.Run(()=>RenderPcm(plan));
        SetProcess(true);
    }

    // At most one render and one replacement. StopVoice invalidates even a
    // finished render awaiting publication. Repeated keys are distinct calls.
    public override void _Process(double delta)
    {
        if(speechTask is not { IsCompleted:true } done) return;
        if(done.IsFaulted) GD.PushError("Radio PCM failed: "+done.Exception!.GetBaseException().Message);
        if(requestedSpeech is {} plan && ReferenceEquals(plan,renderingSpeech))
        {
            if(speechPaused && done.IsCompletedSuccessfully) return;
            requestedSpeech=null;
            if(done.IsCompletedSuccessfully)
            {
                voice.Stream=SpeechWave(done.Result);
                voice.VolumeLinear=.63f;
                Radio(plan.Driver);
                voice.Play();
            }
        }
        speechTask=null;
        renderingSpeech=null;
        if(requestedSpeech is {} next) StartSpeech(next);
        else SetProcess(false);
    }

    public override void _Notification(int what)
    {
        if(what==NotificationApplicationFocusIn) speechFocused=true;
        if(what==NotificationApplicationFocusOut)
        {
            speechFocused=false;
            if(voice!=null) StopVoice();
        }
    }
}

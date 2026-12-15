using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TrackLab;

public partial class TrackAudio
{
    const string MotorBus="TrackLab motor", CrowdBus="TrackLab crowd", VoiceBus="TrackLab voice", EffectsBus="TrackLab effects";
    const int RadioRate=16000;
    AudioStreamPlayer voice=null!, diesel=null!;
    sealed record VoiceBank(byte[] Pcm,Dictionary<string,int[]> Index);
    VoiceBank? male,female;
    float duck;
    void InitRadioMix()
    {
        foreach(string name in new[]{MotorBus,CrowdBus,EffectsBus,VoiceBus})
        {
            int bus=AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(bus,name);
            AudioServer.SetBusSend(bus,name==VoiceBus?"Master":RaceBus);
        }
        foreach(var player in new[]{low,high,exhaust,bark,overrun,shift}) player.Bus=MotorBus;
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
    }
    bool voiceAudible=true;
    public bool SpeechPlaying => voice?.Playing==true;
    public void MixVoice(float dt)
    {
        float target=voiceAudible && SpeechPlaying?-6.5f:0;
        duck=Mathf.Lerp(duck,target,1-MathF.Exp(-dt*(target<duck?27:4)));
        if(Math.Abs(duck-target)<.01f) duck=target;
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(RaceBus),duck);
    }
    public void StopVoice()
    {
        voice?.Stop(); comms?.Stop();
        duck=0;
        int bus=AudioServer.GetBusIndex(RaceBus);
        if(bus>0) AudioServer.SetBusVolumeDb(bus,0);
    }
    AudioStreamPlayer crane=null!;
    public void ShutDownWreck()
    {
        low.Stop(); high.Stop(); exhaust.Stop(); overrun.Stop(); rim.Stop();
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
        static VoiceBank Load(string name)
        {
            string path="res://Assets/Radio/"+name;
            var stream=GD.Load<AudioStreamWav>(path+".wav");
            var index=JsonSerializer.Deserialize<Dictionary<string,int[]>>(Godot.FileAccess.GetFileAsString(path+".json"))!;
            var pcm=stream.Data;
            if(stream.Format!=AudioStreamWav.FormatEnum.Format16Bits || stream.MixRate!=RadioRate || stream.Stereo)
                throw new InvalidOperationException("Radio bank needs mono PCM16 at 16 kHz");
            foreach(var pair in index)
                if(pair.Value is not [>=0,>0] || pair.Value[0]+pair.Value[1]>pcm.Length/2)
                    throw new InvalidOperationException("Bad radio cue "+pair.Key);
            return new(pcm,index);
        }
        male??=Load("Engineer"); female??=Load("EngineerF");
    }

    // One contiguous PCM buffer keeps number groups sample-accurate even during
    // frame stalls. Both banks include short handles around every word.
    public AudioStreamWav RenderSpeech(string keys,bool useFemale)
    {
        var bank=(useFemale?female:male)!;
        var tokens=keys.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        int start=1760, end=1920, length=start+end;
        foreach(var key in tokens) length+=bank.Index[key][1];
        var pcm=new byte[length*2];
        int cursor=start;
        foreach(var key in tokens)
        {
            var range=bank.Index[key];
            Buffer.BlockCopy(bank.Pcm,2*range[0],pcm,2*cursor,2*range[1]);
            cursor+=range[1];
        }
        // Filter and compress the handset signal. Add low-level static, a
        // squelch tail and occasional short interference bursts between words.
        float bass=0, mid=0, noise=0;
        var random=new Random(length+tokens.Length);
        for(int i=0;i<length;i++)
        {
            float x=(short)(pcm[i*2]|pcm[i*2+1]<<8)/32768f;
            bass+=.095f*(x-bass);
            mid+=.74f*((x-bass)-mid);
            float gain=Math.Min(1,Math.Min(i,length-i)/145f);
            float hiss=random.NextSingle()*2-1;
            noise+=.40f*(hiss-noise);
            float level=i<1000 || i>=cursor?.081f:.014f;
            if(random.Next(1400)==0) level=.18f;
            short v=(short)(gain*30000*MathF.Tanh(2.15f*mid+level*(hiss-noise)));
            pcm[2*i]=(byte)v;
            pcm[2*i+1]=(byte)(v>>8);
        }
        return new(){MixRate=RadioRate,Data=pcm,Format=AudioStreamWav.FormatEnum.Format16Bits};
    }
    public float Transmit(string keys,bool useFemale,bool driver)
    {
        voice.Stream=RenderSpeech(keys,useFemale);
        voice.VolumeLinear=.63f;
        Radio(driver);
        voice.Play();
        return (float)voice.Stream.GetLength();
    }
}

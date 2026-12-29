using Godot;
using System;

namespace TrackLab;

internal readonly record struct ImpactCue(BarrierMaterial Material,WheelDamage Wheel,bool Damaged,bool Glancing)
{
    internal static ImpactCue From(BarrierImpact hit,WheelDamage wheel,bool damaged) =>
        new(hit.Material,wheel,damaged,hit.ClosingSpeed<.32f*hit.Incoming.Length());
}

public partial class TrackAudio
{
    AudioStreamPlayer comms=null!, impact=null!, rim=null!;
    AudioStreamPlayer? fragments,roofRain;
    AudioStreamWav sheetMetal=null!,iron=null!,dampedPanel=null!;
    static AudioStreamWav Recording(string name) =>
        GD.Load<AudioStreamWav>("res://Assets/Audio/"+name+".wav");

    // Strike recordings ship as mono PCM16. Pad once so the audio
    // mixer can schedule the lighter knock independently of frame rate.
    // Pause, mute and skip still control the same one-shot player.
    // At 2× replay the longest 235 ms delay needs up to 346 ms
    // of source silence (1.35 replay pitch × 1.09 strike pitch).
    const float KnockLead=.35f;
    static AudioStreamWav Knock(string name)
    {
        var source=Recording(name);
        var pcm=source.Data;
        int offset=2*(int)(source.MixRate*KnockLead);
        var padded=new byte[pcm.Length+offset];
        pcm.CopyTo(padded,offset);
        return new AudioStreamWav { MixRate=source.MixRate, Format=source.Format, Data=padded };
    }

    void PrepareTrackRecordings()
    {
        if(fragments!=null) return;
        sheetMetal=Knock("panel_strike");
        iron=Knock("rim_strike");
        dampedPanel=Knock("plate_damped");
        fragments=Channel(EffectsBus);
        roofRain=Channel(EffectsBus);
        var rain=Recording("roof_rain");
        rain.LoopMode=AudioStreamWav.LoopModeEnum.Forward;
        rain.LoopEnd=rain.Data.Length/2;
        roofRain.Stream=rain;
    }

    void FollowRain(float rainfall,float speed,float dt)
    {
        if(roofRain==null) return;
        float rain=Mathf.SmoothStep(0,.9f,rainfall);
        float exposed=model==CarClass.Formula?.45f:1;
        float level=rain*exposed*Mathf.Lerp(.29f,.08f,Mathf.SmoothStep(0,40,speed));
        roofRain.VolumeLinear=Mathf.Lerp(roofRain.VolumeLinear,level,1-MathF.Exp(-5*dt));
    }
    AudioStreamWav send=null!, copy=null!, crack=null!;
    AudioStreamWav[] crunch=[],tear=[],breakaway=[],graze=[],tap=[];
    AudioStreamPlayer rimTouch=null!;

    // Prepare the three stereo positions once. Keep localisation on the
    // individual event so it never pans the radio or a second simultaneous hit.
    static AudioStreamWav[] Positions(byte[] pcm)
    {
        AudioStreamWav Side(int channel)
        {
            var pair=new byte[pcm.Length*2];
            for(int i=0;i<pcm.Length;i+=2)
            {
                short value=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(i));
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pair.AsSpan(i*2+channel),value);
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pair.AsSpan(i*2+2-channel),(short)(value*.52f));
            }
            var stream=Wave(pair,false);
            stream.Stereo=true;
            return stream;
        }
        return [Side(0),Wave(pcm,false),Side(2)];
    }

    // Original two-way radio squelch and acknowledgements. Subtitles carry the
    // words, including when muted. No voice service or microphone is involved.
    void PrepareCues()
    {
        comms=Channel(); impact=Channel();
        send=Wave(Squelch(false),false);
        copy=Wave(Squelch(true),false);
        crack=Wave(CollisionSynth.Strike(false),false);
        crunch=Positions(CollisionSynth.Strike(true));
        tear=Positions(CollisionSynth.Strike(true,WheelDamage.Torn));
        breakaway=Positions(CollisionSynth.Strike(true,WheelDamage.Detached));
        graze=Positions(CollisionSynth.SkidMetal(false));
        tap=Positions(CollisionSynth.SkidMetal(true));
        rim=Detail(CollisionSynth.Rim());
    }

    public void Radio(bool reply)
    {
        comms.Stream=reply?copy:send;
        comms.VolumeLinear=.37f;
        comms.Play();
    }

    public void Impact(bool barrier, float speed=20, WheelDamage wheel=WheelDamage.Intact,
        BarrierMaterial material=BarrierMaterial.Concrete,bool damaged=true)
        => PlayStrike(impact,fragments,barrier,speed,0,new(material,wheel,damaged,false),1);

    internal void WallStrike(float speed,float side,ImpactCue cue)
        => PlayStrike(impact,fragments,true,speed,side,cue,1);

    void PlayStrike(AudioStreamPlayer voice,AudioStreamPlayer? fragment,bool barrier,float speed,float side,ImpactCue cue,float pitch)
    {
        var (material,wheel,damaged,glancing)=cue;
        float force=Mathf.SmoothStep(1,barrier?34:52,speed);
        // The same contact selects the resonant body, its level and how much
        // loose metal cuts through. Use exactly the same mix on the replay.
        var (tone,body,ring,delay)=material switch {
            BarrierMaterial.SteelRail => (1.23f,.91f,1.3f,.145f),
            BarrierMaterial.BeltedTyres => (.69f,.67f,.18f,.235f),
            BarrierMaterial.Modular => (.81f,.78f,.36f,.205f),
            BarrierMaterial.SteelFoam => (.92f,.84f,.72f,.175f),
            BarrierMaterial.PitEnd => (.76f,.7f,.45f,.215f),
            _ => (1f,1f,1f,.125f)
        };
        int pan=side<-.18f?0:side>.18f?2:1;
        voice.Stream=!barrier?crack:glancing?graze[pan]:wheel switch
        {
            WheelDamage.Detached or WheelDamage.Hanging => breakaway[pan],
            WheelDamage.Torn or WheelDamage.Punctured => tear[pan],
            _ => crunch[pan]
        };
        // A replay derives the same small variation from recorded inputs.
        int take=((int)(speed*11)+pan*7+(int)material*3)&7;
        voice.PitchScale=pitch*(barrier ? (1.105f+.01f*take-force*.21f)*tone : 1.04f-force*.21f);
        voice.VolumeLinear=barrier ? (glancing?.33f+.43f*force:.18f+.81f*force)*body : .33f+.45f*force;
        voice.Play();
        if(barrier && damaged && fragment!=null && force>.04f)
        {
            bool metal=wheel is WheelDamage.Cracked or WheelDamage.Hanging or WheelDamage.Detached;
            // On deformable barriers a short body knock replaces the ringing
            // secondary strike. The wheel break stays in the primary voice.
            bool damped=material is BarrierMaterial.BeltedTyres or BarrierMaterial.Modular;
            fragment.Stream=damped?dampedPanel:metal?iron:sheetMetal;
            fragment.PitchScale=pitch*((damped?1.09f:metal?.91f:.81f)-force*.24f);
            fragment.VolumeLinear=(damped?(metal?.53f:.41f)*ring:metal?.31f*Math.Max(.65f,ring):.48f*ring)*force;
            fragment.Play(Math.Max(0,KnockLead-delay*fragment.PitchScale));
        }
    }

    void Touch(AudioStreamPlayer player,int mask,float pitch)
    {
        int side=(mask&5)==0?2:(mask&10)==0?0:1;
        player.Stream=tap[side];
        player.PitchScale=pitch*((mask&3)!=0?1.09f:.89f);
        player.VolumeLinear=.49f;
        player.Play();
    }

    void FollowRims(HotLap race,float dt,int mask,int onset)
    {
        if(onset!=0) Touch(rimTouch,onset,1);
        float gain=0;
        if(mask!=0)
        {
            float speed=race.Speed;
            float road=race.Surface is Surface.Grass or Surface.Gravel ? .48f : 1;
            // Eight contacts per loop. Rubber carcass slap follows wheel speed,
            // dragging suspension makes a longer, lower metallic scrape.
            float circumference=model==CarClass.Truck?2.54f:1.66f;
            rim.PitchScale=race.HasLostWheel ? .57f+Math.Min(.52f,speed*.017f)
                : Math.Clamp(speed/(8*circumference),.32f,2.1f);
            gain=road*Mathf.SmoothStep(.15f,3,speed)*(.32f+.18f*race.Slip+.22f*Mathf.SmoothStep(3,18,speed));
        }
        float current=rim.VolumeLinear;
        if(gain==0 && current<.0002f)
        {
            if(current>0) rim.VolumeLinear=0;
            return;
        }
        rim.VolumeLinear=Mathf.Lerp(current,gain,1-MathF.Exp((gain>0?-21:-90)*dt));
    }

    static byte[] Squelch(bool reply)
    {
        int count=MotorSynth.Rate/3;
        var pcm=new byte[2*count];
        var random=new Random(reply?1401:1400);
        float lo=0,mid=0;
        for(int i=0;i<count;i++)
        {
            float t=(float)i/MotorSynth.Rate;
            float n=random.NextSingle()*2-1;
            lo+=.045f*(n-lo);
            mid+=.46f*(n-mid);
            float WaveAt(float hz)=>MathF.Sin(MathF.Tau*t*hz);
            float Pulse(float at,float len)=>Math.Clamp((t-at)*400,0,1)*Math.Clamp((at+len-t)*240,0,1);
            float pitch=reply?910:1180;
            float v=.27f*(mid-lo)*(Pulse(0,.162f)+Pulse(.21f,.09f))
                +.21f*(Pulse(.041f,.058f)*WaveAt(pitch)+Pulse(.12f,.064f)*WaveAt(pitch*1.25f));
            short value=(short)(31500*MathF.Tanh(v)*Pulse(0,.33f));
            pcm[i*2]=(byte)value;
            pcm[i*2+1]=(byte)(value>>8);
        }
        return pcm;
    }
}

// Original mono PCM. A sharp initial strike excites several damped body modes.
// The shorter, higher board fracture gets a spray of lightweight bouncing shards.
internal static class CollisionSynth
{
    const int Rate=MotorSynth.Rate;
    static float Sin(float phase) => MathF.Sin(MathF.Tau*phase);

    static void Write(byte[] pcm,int i,float value)
    {
        short sample=(short)(31400*MathF.Tanh(value));
        pcm[2*i]=(byte)sample;
        pcm[2*i+1]=(byte)(sample>>8);
    }

    public static byte[] SkidMetal(bool tap)
    {
        int frames=Rate*(tap?9:39)/100;
        byte[] pcm=new byte[frames*2];
        var noise=new Random(tap?248:824);
        float low=0;
        for(int i=0;i<frames;i++)
        {
            float t=(float)i/Rate;
            float n=noise.NextSingle()*2-1;
            low+=.35f*(n-low);
            float strike=(.49f*Sin(1631*t)+.21f*Sin(2711*t)+.63f*(n-low))*MathF.Exp(-46*t);
            float drag=(low+.11f*Sin(716*t))*(.8f+.2f*Sin(43*t))*MathF.Exp(-5*t);
            float envelope=Math.Min(1,i/18f)*Math.Min(1,(frames-i-1)/420f);
            Write(pcm,i,envelope*(tap?strike:.46f*strike+drag));
        }
        return pcm;
    }

    public static byte[] Strike(bool barrier,WheelDamage wheel=WheelDamage.Intact)
    {
        int frames=barrier?Rate*3/2:Rate*4/5;
        var pcm=new byte[frames*2];
        var random=new Random(984+(int)wheel);
        float bass=0,body=0,air=0,shards=0,snap=0;
        int nextBurst=Rate/40;
        for (int i=0;i<frames;i++)
        {
            float t=(float)i/Rate;
            float noise=random.NextSingle()*2-1;
            bass+=.022f*(noise-bass);
            body+=.14f*(noise-body);
            air+=.58f*(noise-air);
            if (i>=nextBurst)
            {
                shards=.3f+random.NextSingle()*.7f;
                nextBurst+=random.Next(Rate/150,Rate/18)+(int)(i*.08f);
            }
            shards*=barrier?.9985f:.9968f;
            float v;
            if(barrier)
            {
                // Crush, rail vibration, a second load as the chassis comes round.
                float rebound=Math.Max(0,t-.072f);
                float crush=MathF.Exp(-13*t)+.64f*MathF.Exp(-21*rebound)*Math.Min(1,540*rebound);
                float rail=.21f*Sin(184*t)+.17f*Sin(327*t)+.092f*Sin(963*t);
                v=1.28f*(air-body)*MathF.Exp(-73*t)
                    +crush*(bass*3.4f+body*1.4f+.73f*Sin(t*48+.85f*(1-MathF.Exp(-15*t))))
                    +rail*MathF.Exp(-5.4f*t)
                    +shards*(air*1.1f+body*1.9f+rail)*MathF.Exp(-2.8f*t);
                if (wheel!=WheelDamage.Intact)
                {
                    float delay=wheel==WheelDamage.Torn?.056f:.109f;
                    if(t>delay)
                    {
                        float age=t-delay;
                        if(wheel==WheelDamage.Torn)
                            v+=(air-body)*(.8f+Math.Abs(Sin(17*age)))*MathF.Exp(-5*age);
                        else
                        {
                            // Suspension crack, then increasingly close wheel bounces.
                            if(i==(int)(delay*Rate)+1) snap=1;
                            if(i==19440 || i==30564 || i==38200 || i==43730) snap=.7f*(1-t*.55f);
                            v+=(2.3f*body+.48f*Sin(112*age)+.27f*Sin(641*age))*snap
                                +.22f*Sin(1037*age)*MathF.Exp(-4*age);
                            snap*=.99942f;
                        }
                    }
                }
            }
            else
            {
                float panel=.58f*Sin(211*t)+.29f*Sin(577*t)+.14f*Sin(1011*t);
                v=(2*air+3*body)*MathF.Exp(-75*t)+panel*MathF.Exp(-20*t)
                    +shards*(2.1f*(air-body)+panel)*MathF.Exp(-4*t);
            }
            Write(pcm,i,v*Math.Min(1,i/24f)*Math.Min(1,(frames-1-i)/720f));
        }
        return pcm;
    }

    public static byte[] Hydraulic()
    {
        // Pump, cable under load and a hydraulic hiss at the return valve.
        var pcm=new byte[Rate*2];
        var random=new Random(136);
        float fluid=0,mechanism=0;
        for(int i=0;i<Rate;i++)
        {
            float t=(float)i/Rate;
            float n=random.NextSingle()*2-1;
            fluid+=.19f*(n-fluid);
            mechanism+=.041f*(n-mechanism);
            float tooth=Sin(18*t);
            float pump=.16f*Sin(154*t)+.06f*Sin(304*t+.02f*tooth)+.042f*Sin(459*t);
            float motion=(.75f+.25f*tooth)*(fluid-.3f*mechanism)+pump;
            Write(pcm,i,motion*Math.Min(1,Math.Min(i,Rate-1-i)/140f));
        }
        return pcm;
    }

    public static byte[] Rim()
    {
        var pcm=new byte[2*Rate];
        var random=new Random(128);
        float grit=0,ring=0;
        for(int i=0;i<Rate;i++)
        {
            float t=(float)i/Rate;
            float phase=(float)(i%(Rate/8))/Rate;
            float n=random.NextSingle()*2-1;
            grit+=.32f*(n-grit);
            ring+=.074f*(n-ring);
            float skid=.42f+.18f*Sin(8*t)+.15f*Sin(5*t)+.07f*Sin(21*t);
            float slap=Math.Min(1,phase*650)*MathF.Exp(-phase*89);
            float scrape=(grit-ring)*1.23f+.14f*Sin(939*t+.21f*Sin(15*t))+.09f*Sin(1712*t);
            float hit=ring*2.7f+.46f*Sin(109*phase)+.20f*Sin(583*phase);
            float seam=Math.Min(1,Math.Min(i,Rate-1-i)/80f);
            Write(pcm,i,(skid*scrape+slap*hit)*seam);
        }
        return pcm;
    }
}

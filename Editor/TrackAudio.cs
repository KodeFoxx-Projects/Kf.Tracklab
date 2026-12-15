using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

/// <summary>Mix recorded engine loops with a crank-synchronous exhaust layer and shift transients.</summary>
public partial class TrackAudio : Node
{
    const string RaceBus = "TrackLab engines";
    readonly List<AudioStreamPlayer> channels = new();
    readonly AudioStreamWav?[] motors = new AudioStreamWav?[3];
    readonly AudioStreamWav?[] bursts = new AudioStreamWav?[3];
    AudioStreamPlayer low=null!, high=null!, skid=null!, shift=null!, texture=null!, exhaust=null!, bark=null!;
    AudioStreamPlayer crowd=null!, grass=null!, gravel=null!, kerb=null!, wind=null!, overrun=null!;
    float rev, load, shiftAge;
    bool upshift;
    int gear;
    CarClass model;

    public override void _Ready()
    {
        // Leave the menu/music path untouched. Limit the sum, including
        // short peaks where the clunk, exhaust bark and tyres coincide.
        int bus=AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(bus,RaceBus);
        AudioServer.SetBusSend(bus,"Master");
        AudioServer.AddBusEffect(bus,new AudioEffectHighPassFilter {CutoffHz=29});
        var eq=new AudioEffectEQ6();
        eq.SetBandGainDb(1,2.4f);  // 100 Hz exhaust body
        eq.SetBandGainDb(3,-3);   // soften the 1 kHz whine
        eq.SetBandGainDb(4,-2);
        AudioServer.AddBusEffect(bus,eq);
        AudioServer.AddBusEffect(bus,new AudioEffectHardLimiter {CeilingDb=-1.5f,Release=.095f});

        low=Channel(); high=Channel(); exhaust=Channel(); bark=Channel();
        skid=Channel(); shift=Channel(); texture=Channel(); wind=Channel(); overrun=Channel();
        texture.Stream=Wave(MotorSynth.Road());
        wind.Stream=Wave(MotorSynth.Wind());
        overrun.Stream=Wave(MotorSynth.Overrun());
        skid.Stream=LoadClip("drift_skid_long");
        shift.Stream=LoadClip("gear_shift_clunk",false);
    }

    public override void _ExitTree()
    {
        int bus=AudioServer.GetBusIndex(RaceBus);
        if(bus>0) AudioServer.RemoveBus(bus);
    }

    AudioStreamPlayer Channel()
    {
        var channel=new AudioStreamPlayer {VolumeDb=-80,Bus=RaceBus};
        AddChild(channel);
        channels.Add(channel);
        return channel;
    }

    AudioStreamPlayer Ambience(string name,bool loop=true)
    {
        var player=Channel();
        var stream=GD.Load<AudioStreamMP3>("res://Assets/SurfaceAudio/"+name+".mp3");
        stream.Loop=loop;
        player.Stream=stream;
        return player;
    }

    static AudioStreamWav Wave(byte[] pcm,bool loop=true) => new()
    {
        MixRate=MotorSynth.Rate, Data=pcm, Format=AudioStreamWav.FormatEnum.Format16Bits,
        LoopMode=loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
        LoopEnd=pcm.Length/2
    };

    static AudioStreamOggVorbis LoadClip(string id,bool loop=true)
    {
        var sound=GD.Load<AudioStreamOggVorbis>("res://Assets/Audio/"+id+".ogg");
        sound.Loop=loop;
        return sound;
    }

    public void Start(CarClass car)
    {
        Stop();
        model=car;
        crowd ??= Ambience("crowd"); gravel ??= Ambience("gravel");
        grass ??= Ambience("grass"); kerb ??= Ambience("kerb",false);
        var (idle,drive)=car switch {
            CarClass.Formula=>("v6_sport_loop","v12_supercar_loop"),
            CarClass.GT=>("v8_idle_loop","v8_rev_loop"),
            _=>("diesel_truck_idle_loop","diesel_truck_drive_loop")
        };
        low.Stream=LoadClip(idle); high.Stream=LoadClip(drive);
        exhaust.Stream=motors[(int)car] ??= Wave(MotorSynth.Engine(car));
        bark.Stream=bursts[(int)car] ??= Wave(MotorSynth.Shift(car),false);
        gear=0; rev=.14f; load=0; shiftAge=1;
        foreach(var player in channels)
        {
            player.StreamPaused=false;
            player.VolumeDb=-80;
            if(player!=shift && player!=bark && player!=kerb) player.Play();
        }
    }

    public void Silence(bool pause)
    {
        foreach(var player in channels) player.StreamPaused=pause;
    }

    public void Stop()
    {
        foreach(var player in channels) player.Stop();
    }

    public void Follow(HotLap car,float delta,float audience)
    {
        float t=1-MathF.Exp(-15*delta);
        Surfaces(car,t,audience);
        shiftAge+=delta;
        if(gear!=0 && car.Gear!=gear)
        {
            upshift=car.Gear>gear;
            shiftAge=0;
            float ratio=1+.016f*(Math.Abs(car.Gear)-3);
            shift.VolumeLinear=.24f;
            shift.PitchScale=(upshift?1.12f:.91f)*ratio;
            shift.Play();
            if(gear>0 && car.Gear>0)
            {
                bark.VolumeLinear=(upshift?.45f:.37f)*(.77f+.23f*load);
                bark.PitchScale=(upshift?1:.86f)*ratio;
                bark.Play();
            }
        }
        gear=car.Gear;

        float duration=model switch {CarClass.Formula=>.085f,CarClass.GT=>.125f,_=>.185f};
        float recovery=Mathf.SmoothStep(.022f,duration,shiftAge);
        float cut=.22f+.78f*recovery;
        float blip=upshift?0:.1f*(1-recovery);
        rev=Mathf.Lerp(rev,Math.Clamp(car.Rpm+blip,0,1.04f),1-MathF.Exp(-24*delta));
        load=Mathf.Lerp(load,car.Throttle,t);
        float rpm=Mathf.SmoothStep(.15f,.95f,rev);
        float drive=(.57f+.43f*load)*cut;
        low.PitchScale=model switch
        {
            CarClass.Formula=>.49f+.72f*rev,
            CarClass.GT=>.7f+.83f*rev,
            _=>.72f+.55f*rev
        };
        high.PitchScale=model==CarClass.Formula ? .42f+.64f*rev : .34f+.48f*rev;
        low.VolumeLinear=.37f*(1-.67f*rpm)*drive;
        high.VolumeLinear=(.01f+.11f*rpm)*drive;

        // The reference loops contain 30, 60 and 12 complete four-stroke
        // cycles. Pitch tracks the crank, including the rev drop on upshifts.
        exhaust.PitchScale=model switch
        {
            CarClass.GT=>Math.Max(.3f,1.63f*rev),
            CarClass.Formula=>.22f+1.12f*rev,
            _=>.38f+1.13f*rev
        };
        float valve=model switch {CarClass.GT=>.52f,CarClass.Formula=>.40f,_=>.47f};
        exhaust.VolumeLinear=valve*(.56f+.44f*load)*cut;
        // Closed throttle at speed drives the engine from the wheels. A lower
        // compression growl and irregular exhaust burbles replace the rev loop.
        float coast=(1-Mathf.SmoothStep(.04f,.4f,load))*Mathf.SmoothStep(5,20,car.Speed);
        overrun.PitchScale=(model==CarClass.Formula?.66f:.48f)+rev*.62f;
        overrun.VolumeLinear=coast*(.20f+.26f*rpm+.08f*car.Brake)*cut;
    }

    void Surfaces(HotLap car,float t,float audience)
    {
        float rolling=Mathf.SmoothStep(0,16,car.Speed);
        crowd.VolumeLinear=Mathf.Lerp(crowd.VolumeLinear,.115f*audience,t);
        gravel.VolumeLinear=Mathf.Lerp(gravel.VolumeLinear,car.Surface==Surface.Gravel?3.5f*rolling:0,t);
        grass.VolumeLinear=Mathf.Lerp(grass.VolumeLinear,car.Surface==Surface.Grass?18f*rolling:0,t);
        grass.PitchScale=1.35f;
        gravel.PitchScale=.75f+Math.Min(.7f,car.Speed/50);
        if(car.Surface==Surface.Kerb && rolling>.05f)
        {
            // The audible rumble strip occupies the centre of a longer pass-by.
            if(!kerb.Playing || kerb.GetPlaybackPosition()>8.6f) kerb.Play(7.05f);
            kerb.VolumeLinear=.29f*rolling;
            kerb.PitchScale=.72f+Math.Min(.85f,car.Speed/67);
        }
        else if(kerb.Playing)
        {
            kerb.VolumeLinear=Mathf.Lerp(kerb.VolumeLinear,0,t);
            if(kerb.VolumeLinear<.01f) kerb.Stop();
        }
        bool loose=car.Surface is Surface.Grass or Surface.Gravel;
        float corner=Math.Abs(car.Steering)*Mathf.SmoothStep(14,32,car.Speed);
        float scrub=Math.Max(car.Slip,Math.Max(car.Brake*.78f,corner*.56f));
        float slide=Mathf.SmoothStep(.13f,.87f,scrub)*rolling;
        skid.VolumeLinear=Mathf.Lerp(skid.VolumeLinear,loose?0:.36f*slide,t);
        skid.PitchScale=.62f+.27f*slide+.12f*rolling;
        float airspeed=Math.Clamp(car.Speed/85,0,1.2f);
        wind.VolumeLinear=Mathf.Lerp(wind.VolumeLinear,.37f*airspeed*airspeed+(loose?.22f*rolling:0),t);
        wind.PitchScale=.65f+.6f*airspeed;
        float gain=car.Surface switch {Surface.Gravel=>.78f,Surface.Grass=>.56f,Surface.Kerb=>.72f,Surface.WhiteLine=>.29f,_=>.11f+.19f*slide};
        texture.VolumeLinear=Mathf.Lerp(texture.VolumeLinear,gain*Mathf.SmoothStep(0,29,car.Speed),t);
        texture.PitchScale=.43f+Math.Min(2f,car.Speed/52f)+(car.Surface==Surface.Gravel?.68f:0);
    }
}

/// <summary>Render the extra voices once per vehicle. No profile synthesis on the audio thread.</summary>
internal static class MotorSynth
{
    public const int Rate=48000;
    const float Tau=MathF.Tau;

    static byte[] Pcm(float[] samples)
    {
        var bytes=new byte[samples.Length*2];
        for(int i=0;i<samples.Length;i++)
        {
            short v=(short)(31800*MathF.Tanh(samples[i]));
            bytes[i*2]=(byte)v;
            bytes[i*2+1]=(byte)(v>>8);
        }
        return bytes;
    }

    public static byte[] Engine(CarClass model)
    {
        // An uneven sequence of left and right exhaust pulses gives the
        // cross-plane V8 its offbeat burble. The two banks differ in path length.
        bool gt=model==CarClass.GT, formula=model==CarClass.Formula;
        int cycles=gt?30:formula?60:12;
        float[] banks=gt ? [1,-1,-1,1,-1,1,1,-1] : [1,-1,1,-1,1,-1];
        float ring=gt?122:formula?186:82;
        float damp=gt?136:formula?205:93;
        var wave=new float[Rate];
        var random=new Random(314+(int)model);
        int events=cycles*banks.Length;
        int samples=(int)(7*Rate/damp);
        var pulse=new float[samples];
        for(int j=0;j<samples;j++)
        {
            float t=(float)j/Rate;
            float body=MathF.Sin(Tau*ring*t+.52f*(1-MathF.Exp(-830*t)));
            float edge=MathF.Sin(Tau*ring*3.6f*t)*MathF.Exp(-t*630);
            pulse[j]=(body+.52f*edge)*MathF.Exp(-t*damp);
        }
        for(int n=0;n<events;n++)
        {
            bool near=banks[n%banks.Length]>0;
            int start=n*Rate/events+(near?0:gt?37:11)+random.Next(5);
            float strength=(near?1:gt?.59f:.82f)*(.72f+.48f*random.NextSingle());
            for(int j=0;j<samples;j++)
                wave[(start+j)%Rate]+=strength*pulse[j];
        }
        // Reinforce the half-order and crank harmonics. At 7,200 rpm the
        // half-order is 60 Hz, with enough upper harmonics for laptop speakers.
        float mean=0;
        for(int i=0;i<Rate;i++)
        {
            float t=(float)i/Rate;
            float phase=Tau*cycles*t+.07f*MathF.Sin(Tau*7*t);
            float bottom=(gt?.57f:formula?.42f:.25f)*MathF.Sin(phase)
                +.36f*MathF.Sin(phase*2+.2f)+.17f*MathF.Sin(phase*4+.75f);
            float air=(random.NextSingle()-.5f)*.18f*Math.Abs(wave[i]);
            wave[i]=.87f*wave[i]+bottom+air;
            mean+=wave[i];
        }
        for(int i=0;i<Rate;i++) wave[i]-=mean/Rate;
        return Pcm(wave);
    }

    public static byte[] Shift(CarClass model)
    {
        // A fast falling pressure thump, three exhaust pops, then a short
        // turbine chirp and air release. The diesel valve has a longer tail.
        bool diesel=model==CarClass.Truck, formula=model==CarClass.Formula;
        var random=new Random(9364+(int)model);
        var samples=new float[Rate*3/10];
        float hiss=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=(float)i/Rate;
            float n=random.NextSingle()*2-1;
            hiss+=.23f*(n-hiss);
            float punch=MathF.Sin(Tau*(62*t+1.66f*(1-MathF.Exp(-78*t))))*MathF.Exp(-37*t);
            float p=t-.013f;
            float pop=Pop(p,n)+.67f*Pop(p-.025f,n)+.41f*Pop(p-.071f,n);
            float a=Math.Max(0,t-.021f);
            float f=formula?1610:diesel?750:1060;
            float chirp=MathF.Sin(Tau*f*(.36f*a+.032f*(1-MathF.Exp(-21*a))));
            float valve=(.16f*chirp+.56f*(n-hiss))*(1-MathF.Exp(-130*a))*MathF.Exp(-(diesel?17:27)*a);
            samples[i]=(1.38f*punch+pop+valve)*(1-MathF.Exp(-2200*t))*Math.Min(1,(.3f-t)*100);
        }
        return Pcm(samples);
    }

    static float Pop(float t,float noise) => t<0?0:
        (MathF.Sin(Tau*188*t)+noise*1.6f)*MathF.Exp(-153*t)*(1-MathF.Exp(-5100*t));

    public static byte[] Overrun()
    {
        var random=new Random(79001);
        var samples=new float[Rate*3];
        // Irregular firing on the overrun. Resonant exhaust pulses carry
        // further than the brief pressure crack at the start of each pop.
        for(int i=0;i<samples.Length;i+=random.Next(240,430))
        {
            bool pop=random.NextSingle()<.06f;
            float gain=pop?1.04f:.2f+random.NextSingle()*.23f;
            float pitch=random.Next(88,127);
            for(int j=0;j<1750;j++)
            {
                float t=(float)j/Rate;
                float rumble=MathF.Sin(Tau*pitch*t)*MathF.Exp(-130*t);
                float crack=pop?.65f*Pop(t,random.NextSingle()*2-1):0;
                samples[(i+j)%samples.Length]+=gain*(rumble+crack);
            }
        }
        return Pcm(samples);
    }

    public static byte[] Wind()
    {
        var random=new Random(20581);
        var samples=new float[Rate*3];
        float low=0, mid=0, hiss=0;
        for(int i=0;i<samples.Length;i++)
        {
            float n=random.NextSingle()*2-1;
            low+=.005f*(n-low);
            mid+=.068f*(n-mid);
            hiss+=.42f*(n-hiss);
            float t=Tau*i/samples.Length;
            float gust=.84f+.14f*MathF.Sin(t*5)+.1f*MathF.Sin(t*13);
            samples[i]=(1.28f*(mid-low)+.18f*(hiss-mid))*gust;
        }
        return Pcm(samples);
    }

    public static byte[] Road()
    {
        const int blend=Rate/100;
        var samples=new float[Rate+blend];
        var random=new Random(71031);
        float slow=0, fast=0;
        for(int i=0;i<samples.Length;i++)
        {
            float n=random.NextSingle()*2-1;
            slow+=.04f*(n-slow); fast+=.31f*(n-fast);
            samples[i]=(slow*1.35f+fast*.32f)*(.75f+.23f*MathF.Sin(i*Tau*39/Rate));
        }
        for(int i=0;i<blend;i++)
        {
            float t=(float)i/blend;
            samples[i]=samples[Rate+i]*(1-t)+samples[i]*t;
        }
        return Pcm(samples[..Rate]);
    }
}

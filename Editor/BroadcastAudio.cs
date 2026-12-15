using Godot;
using System;

namespace TrackLab;

/// <summary>Trackside microphones for director shots. Radio and soundtrack bypass RaceBus.</summary>
public partial class TrackAudio
{
    readonly AudioEffectAmplify micLevel=new();
    readonly AudioEffectLowPassFilter airLoss=new() { CutoffHz=19000 };
    readonly AudioEffectPanner stereoMic=new();
    readonly AudioEffectDelay reflection=new()
    {
        Dry=1, Tap1Active=true, Tap1DelayMs=53, Tap1LevelDb=-80, Tap1Pan=-.62f,
        Tap2Active=true, Tap2DelayMs=127, Tap2LevelDb=-80, Tap2Pan=.69f, FeedbackActive=false
    };
    readonly AudioEffectReverb environment=new()
    {
        Dry=1, Wet=0, RoomSize=.59f, Damping=.67f, Spread=.91f, Hipass=.24f,
        PredelayMsec=31, PredelayFeedback=.08f
    };
    AudioStreamPlayer brakeAir=null!, brakeTone=null!;
    int micBus=-1, firstEffect, effectCount;
    bool micLive, cutPending;
    float micBlend, micRoom, micRange, hiss, squeal, pressure, pan, pitch=1;
    Vector3 previousRay, relativeVelocity;

    public float BroadcastPan { get; private set; }
    public float BroadcastPitch { get; private set; }=1;
    public float BroadcastGain { get; private set; }=1;
    public float BroadcastWet { get; private set; }
    public float BroadcastBrake => Math.Max(hiss,squeal);

    void InitBroadcastAudio()
    {
        micBus=AudioServer.GetBusIndex(RaceBus);
        // Keep the existing safety limiter last and leave the user's individual
        // engine, effects, tyre, and crowd faders upstream of the microphone.
        firstEffect=Math.Max(0,AudioServer.GetBusEffectCount(micBus)-1);
        foreach(var effect in new AudioEffect[]{airLoss,micLevel,stereoMic,reflection,environment})
        {
            int index=firstEffect+effectCount++;
            AudioServer.AddBusEffect(micBus,effect,index);
            AudioServer.SetBusEffectEnabled(micBus,index,false);
        }
        brakeAir=Channel(EffectsBus);
        brakeAir.Stream=Wave(Brakes(false));
        brakeTone=Channel(EffectsBus);
        brakeTone.Stream=Wave(Brakes(true));
    }

    void RemoveBroadcastAudio()
    {
        if(micBus<0) return;
        while(effectCount>0) AudioServer.RemoveBusEffect(micBus,firstEffect+ --effectCount);
        micBus=-1;
    }
    void EnableMicrophone(bool active)
    {
        if(micLive==active || micBus<0) return;
        for(int i=0;i<effectCount;i++)
            AudioServer.SetBusEffectEnabled(micBus,firstEffect+i,active);
        micLive=active;
    }

    public void BroadcastCut() => cutPending=true;
    public void ResetBroadcastSound()
    {
        EnableMicrophone(false);
        micBlend=micRoom=micRange=hiss=squeal=pressure=pan=0;
        pitch=BroadcastPitch=BroadcastGain=1;
        BroadcastPan=BroadcastWet=0;
        relativeVelocity=Vector3.Zero;
        cutPending=true;
        if(micBus<0) return;
        brakeAir.VolumeDb=brakeTone.VolumeDb=-80;
        micLevel.VolumeDb=stereoMic.Pan=environment.Wet=0;
        reflection.Tap1LevelDb=reflection.Tap2LevelDb=-80;
        airLoss.CutoffHz=19000;
    }

    // Follow writes the unshifted motor and contact pitches every frame. Scale
    // these sources once at the end of the frame, leaving the crowd at rest.
    void Doppler(float factor)
    {
        low.PitchScale*=factor; high.PitchScale*=factor;
        exhaust.PitchScale*=factor; overrun.PitchScale*=factor;
        texture.PitchScale*=factor; wind.PitchScale*=factor;
        skid.PitchScale*=factor; rubber.PitchScale*=factor;
        if(Gains.Kerb>.007f) { kerb.PitchScale*=factor; ridges.PitchScale*=factor; }
        if(Gains.Gravel>0) { gravel.PitchScale*=factor; stones.PitchScale*=factor; }
        if(Gains.Grass>0) { grass.PitchScale*=factor; brush.PitchScale*=factor; }
    }

    public void BroadcastSound(HotLap car,Camera3D camera,Vector3 carPosition,float delta,bool enabled,float enclosure)
    {
        if(micBus<0 || !enabled && !micLive) return;
        float dt=Math.Clamp(delta,.0001f,.1f);
        if(!micLive) { cutPending=true; EnableMicrophone(true); }
        micBlend=Mathf.MoveToward(micBlend,enabled?1:0,dt*7);
        if(micBlend<=0) { ResetBroadcastSound(); return; }

        Vector3 ray=carPosition+Vector3.Up*(model==CarClass.Truck?1.15f:.59f)-camera.GlobalPosition;
        float range=Math.Max(.15f,ray.Length());
        Vector3 line=ray/range;
        Vector3 motion=ray-previousRay;
        bool jump=cutPending || motion.LengthSquared()>Mathf.Pow(2+dt*155,2);
        previousRay=ray;
        cutPending=false;
        float response=1-MathF.Exp(-21*dt);
        if(jump)
        {
            // A shot change teleports the listener. Treat the first sample as
            // stationary so it cannot produce a spurious supersonic pitch bend.
            relativeVelocity=Vector3.Zero;
        }
        else relativeVelocity=relativeVelocity.Lerp((motion/dt).LimitLength(112),1-MathF.Exp(-34*dt));
        float radial=relativeVelocity.Dot(line);
        float rate=343f/(343f+Math.Clamp(radial,-92,102));
        pitch=Mathf.Lerp(pitch,rate,response);
        BroadcastPitch=Mathf.Lerp(1,pitch,micBlend);
        Doppler(BroadcastPitch);

        // A tripod operator follows the car with the lens. The trackside stereo
        // pair stays aimed across its path, even when the picture is centred.
        Vector3 axis=relativeVelocity.Normalized();
        Vector3 closest=ray-axis*axis.Dot(ray);
        Vector3 across=closest.Cross(Vector3.Up).Normalized();
        float tripod=Mathf.SmoothStep(4,17,relativeVelocity.Length())*Mathf.SmoothStep(1,5,closest.Length());
        float direct=line.Dot(camera.GlobalBasis.X);
        float bearing=Mathf.Lerp(direct,across.Dot(line),tripod);
        // Keep some direct sound in the far ear on headphones. A hard pan
        // would leave that channel almost silent for the full approach.
        pan=Mathf.Lerp(pan,.90f*MathF.Tanh(1.05f*bearing),response);
        stereoMic.Pan=BroadcastPan=pan*micBlend;

        micRoom=Mathf.Lerp(micRoom,Math.Clamp(enclosure,0,1),1-MathF.Exp(-6*dt));
        micRange=Mathf.Lerp(micRange,range,response);
        float distant=Mathf.SmoothStep(5,150,micRange);
        // A lightly compressed outside feed keeps the long lens shot audible
        // while the approach has a pronounced peak at the closest point.
        float distanceGain=1.10f/MathF.Sqrt(1+MathF.Pow(micRange/24,2));
        float tail=1+.13f*Mathf.SmoothStep(1,46,radial);
        float attenuation=Math.Clamp(distanceGain*tail,.105f,1.08f);
        micLevel.VolumeLinear=BroadcastGain=Mathf.Lerp(1,attenuation,micBlend);
        float cutoff=Mathf.Lerp(16700,3600,distant)*(1-.18f*Mathf.SmoothStep(1,44,radial));
        airLoss.CutoffHz=Mathf.Lerp(19000,cutoff,micBlend);
        float room=.035f+.15f*micRoom+.06f*distant;
        environment.Wet=BroadcastWet=room*micBlend;
        reflection.Tap1LevelDb=Mathf.LinearToDb((.059f+.167f*micRoom)*micBlend);
        reflection.Tap2LevelDb=Mathf.LinearToDb((.031f+.091f*micRoom)*micBlend);

        float brake=Math.Clamp(car.Brake,0,1);
        float rolling=Mathf.SmoothStep(1,9,car.Speed);
        float contact=Mathf.SmoothStep(.09f,.76f,brake)*rolling;
        float proximity=1-Mathf.SmoothStep(10,64,micRange);
        // Follow also restores the raw levels of these two sources. Let the
        // exhaust open as the tail faces the mic and emphasise loaded rubber.
        exhaust.VolumeLinear*=1+micBlend*(tail-1+.10f*car.Throttle);
        rubber.VolumeLinear*=1+micBlend*(.17f*proximity+.19f*contact);
        skid.VolumeLinear*=1+.18f*micBlend*contact;

        float release=Math.Max(0,pressure-brake);
        pressure=Mathf.Lerp(pressure,brake,1-MathF.Exp(-9*dt));
        float air=(model==CarClass.Truck?.32f:.12f)*(contact+.88f*release);
        float tone=contact*(.041f+.044f*proximity)*(.64f+.36f*(1-Mathf.SmoothStep(9,53,car.Speed)));
        hiss=Mathf.Lerp(hiss,air,1-MathF.Exp(-dt*(air>hiss?34:9)));
        squeal=Mathf.Lerp(squeal,tone,1-MathF.Exp(-dt*(tone>squeal?19:13)));
        brakeAir.VolumeLinear=hiss*micBlend;
        brakeTone.VolumeLinear=squeal*micBlend;
        brakeAir.PitchScale=(.73f+.22f*brake)*BroadcastPitch;
        brakeTone.PitchScale=(model==CarClass.Truck?.68f:model==CarClass.GT?.92f:1.04f)*
            (1+.051f*brake+.049f*Mathf.SmoothStep(3,62,car.Speed))*BroadcastPitch;
    }

    static byte[] Brakes(bool tone)
    {
        const int rate=MotorSynth.Rate;
        var samples=new byte[rate*2];
        var random=new Random(2184);
        float low=0,high=0;
        for(int i=0;i<rate;i++)
        {
            float t=(float)i/rate;
            float noise=random.NextSingle()*2-1;
            low+=.16f*(noise-low);
            high+=.73f*(noise-high);
            float value=high-low;
            if(tone)
            {
                float phase=MathF.Tau*t;
                float wobble=.63f*MathF.Sin(phase*11);
                float vibration=.52f*MathF.Sin(phase*1944+wobble)+.28f*MathF.Sin(phase*3127+2*wobble);
                float pulse=.55f+.27f*MathF.Sin(phase*7)+.18f*MathF.Sin(phase*13);
                value=vibration*pulse+.12f*value;
            }
            float seam=Math.Min(1,Math.Min(i,rate-i-1)/100f);
            short sample=(short)(30000*value*seam);
            samples[i*2]=(byte)sample;
            samples[i*2+1]=(byte)(sample>>8);
        }
        return samples;
    }
}

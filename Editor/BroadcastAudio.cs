using Godot;
using System;

namespace TrackLab;

/// <summary>Trackside microphones for director shots. Radio and soundtrack bypass RaceBus.</summary>
public partial class TrackAudio
{
    readonly AudioEffectAmplify micLevel=new();
    readonly AudioEffectLowPassFilter airLoss=new() { CutoffHz=19000 };
    readonly AudioEffectPanner stereoMic=new();
    readonly AudioEffectPanner standStereo=new();
    readonly AudioEffectAmplify standDuck=new();
    Vector3 standRight, standAnchor;
    float onboardCrowd;
    public float CrowdPan => standStereo.Pan;
    public float CrowdLevel => crowd.VolumeLinear;
    internal bool CrowdPaused => crowd.StreamPaused;
    internal float CrowdDuckDb => standDuck.VolumeDb;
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
    // Close concrete reflections follow the car, upstream of the camera
    // microphone. Radio, crowd, weather and tyre cues bypass this return.
    readonly AudioEffectReverb bridge=new()
    {
        Dry=1, Wet=0, RoomSize=.16f, Damping=.65f, Spread=.61f, Hipass=.18f,
        PredelayMsec=8, PredelayFeedback=.04f
    };
    int bridgeSlot=-1;

    internal void FollowBridge(bool covered,bool cabin,float dt)
    {
        if(!engineStopped) BlendBridge(covered,cabin,dt);
    }

    void BlendBridge(bool covered,bool cabin,float dt)
    {
        if(!covered && bridgeSlot<0) return;
        if(bridgeSlot<0)
        {
            int bus=AudioServer.GetBusIndex(MotorBus);
            bridgeSlot=AudioServer.GetBusEffectCount(bus);
            AudioServer.AddBusEffect(bus,bridge);
        }
        float target=covered?(cabin?.18f:.34f):0;
        bridge.Wet=Mathf.MoveToward(bridge.Wet,target,dt*(covered?5.5f:2.5f));
        if(!covered && bridge.Wet==0) ResetBridge();
    }

    void ResetBridge()
    {
        if(bridgeSlot<0) return;
        // Removing the instance discards its delay line between sessions.
        bridge.Wet=0;
        AudioServer.RemoveBusEffect(AudioServer.GetBusIndex(MotorBus),bridgeSlot);
        bridgeSlot=-1;
    }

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
        // engine, effects and tyre faders upstream of the microphone.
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
        CabinMicrophone=false;
        EnableMicrophone(false);
        micBlend=micRoom=micRange=hiss=squeal=pressure=pan=0;
        pitch=BroadcastPitch=BroadcastGain=1;
        BroadcastPan=BroadcastWet=0;
        relativeVelocity=Vector3.Zero;
        standStereo.Pan=0;
        standRight=Vector3.Zero;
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
        exhaust.PitchScale*=factor; intake.PitchScale*=factor; overrun.PitchScale*=factor;
        texture.PitchScale*=factor; wind.PitchScale*=factor;
        skid.PitchScale*=factor; rubber.PitchScale*=factor;
        brakeAir.PitchScale*=factor; brakeTone.PitchScale*=factor;
        if(Gains.Kerb>.007f) { kerb.PitchScale*=factor; ridges.PitchScale*=factor; }
        if(Gains.Gravel>0) { gravel.PitchScale*=factor; stones.PitchScale*=factor; }
        if(Gains.Grass>0) { grass.PitchScale*=factor; brush.PitchScale*=factor; }
    }

    internal bool CabinMicrophone {get; private set;}

    public void BroadcastSound(HotLap car,Camera3D camera,Vector3 carPosition,float delta,bool enabled,float enclosure,bool cabin=false)
    {
        if(micBus<0) return;
        // The cockpit is a fixed listener. Soften exterior transients without
        // applying passing-car Doppler or filtering the separate engineer bus.
        if(cabin)
        {
            if(CabinMicrophone) return;
            ResetBroadcastSound();
            EnableMicrophone(true);
            airLoss.CutoffHz=4900;
            micLevel.VolumeDb=-2.5f;
            CabinMicrophone=true;
            return;
        }
        if(CabinMicrophone) ResetBroadcastSound();
        if(!enabled && !micLive) return;
        float dt=Math.Clamp(delta,.0001f,.1f);
        if(!micLive) { cutPending=true; EnableMicrophone(true); }
        micBlend=Mathf.MoveToward(micBlend,enabled?1:0,dt*7);
        if(micBlend<=0) { ResetBroadcastSound(); return; }

        float sourceHeight=model switch {CarClass.MonsterTruck=>1.59f,CarClass.StadiumTruck=>.85f,
            CarClass.Truck=>1.15f,_=>.59f};
        Vector3 ray=carPosition+Vector3.Up*sourceHeight-camera.GlobalPosition;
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
            standRight=camera.GlobalBasis.X;
            standAnchor=camera.GlobalPosition;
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

        float contact=pressure;
        float proximity=1-Mathf.SmoothStep(10,64,micRange);
        // Follow also restores the raw levels of these two sources. Let the
        // exhaust open as the tail faces the mic and emphasise loaded rubber.
        exhaust.VolumeLinear*=1+micBlend*(tail-1+.10f*car.Throttle);
        rubber.VolumeLinear*=1+micBlend*(.17f*proximity+.19f*contact);
        skid.VolumeLinear*=1+.18f*micBlend*contact;
        brakeAir.VolumeLinear*=1+.18f*proximity*micBlend;
        brakeTone.VolumeLinear*=1+.27f*proximity*micBlend;
    }

    public void FollowStands(Trackside track,Camera3D camera,bool tv,float seconds)
    {
        float level=onboardCrowd, direction=0;
        if(tv)
        {
            // Keep the stereo pair on the tripod while the operator pans.
            // A travelling rig carries its own local right axis.
            var listener=camera.GlobalPosition;
            if(listener.DistanceSquaredTo(standAnchor)>1 || standRight==Vector3.Zero)
                standRight=camera.GlobalBasis.X;
            (level,direction)=track.StandMix(listener,standRight);
        }
        float response=1-MathF.Exp(-13*seconds);
        standStereo.Pan=Mathf.Lerp(standStereo.Pan,direction,response);
        // Attendance changes the audience, leaving physical enclosure and
        // stereo placement independent of the number of people present.
        float gain=MathF.Sqrt(track.Attendance/.72f);
        crowd.VolumeLinear=Mathf.Lerp(crowd.VolumeLinear,(.012f+.128f*level)*gain,response);
    }

    // Pad friction is an on-car source in every camera. TV adds its pass-by
    // processing after this, just as for the engine and contact layers.
    void FollowBrakes(HotLap car,float dt)
    {
        float brake=car.Gear<0?0:Math.Clamp(car.Brake,0,1);
        float rolling=Mathf.SmoothStep(.6f,6,car.Speed);
        float speed=Mathf.SmoothStep(3,65,car.Speed);
        float contact=MathF.Sqrt(brake)*rolling;
        float bite=Math.Max(0,contact-pressure);
        float release=Math.Max(0,pressure-contact);
        bool truck=model==CarClass.Truck;
        pressure=Mathf.Lerp(pressure,contact,1-MathF.Exp(-dt*(truck?7:11)));
        // A broad rubbing sound follows load. The brief high note is most
        // apparent on application, and on a heavy vehicle's last few metres.
        float air=(truck?.39f:.32f)*contact+.11f*bite+(truck?.48f:.05f)*release;
        float tone=(.13f-.056f*speed)*contact+.136f*bite+
            .034f*Mathf.SmoothStep(.45f,.97f,brake)*rolling;
        hiss=Mathf.Lerp(hiss,air,1-MathF.Exp(-dt*(air>hiss?38:14)));
        squeal=Mathf.Lerp(squeal,tone,1-MathF.Exp(-dt*(tone>squeal?27:18)));
        if(hiss<.0005f) hiss=0;
        if(squeal<.0005f) squeal=0;
        brakeAir.VolumeLinear=hiss;
        brakeTone.VolumeLinear=squeal;
        brakeAir.PitchScale=(truck?.61f:.74f)+.22f*speed+.09f*pressure;
        brakeTone.PitchScale=(truck?.69f:model==CarClass.M2CS?.95f:model==CarClass.ClioCup?1.09f:model==CarClass.GT?.92f:1.05f)*
            (1+.047f*pressure+.087f*speed);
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
            low+=.042f*(noise-low);
            high+=.47f*(noise-high);
            float value=high-low;
            if(tone)
            {
                float phase=MathF.Tau*t;
                float wobble=.85f*MathF.Sin(phase*13)+.41f*MathF.Sin(phase*31);
                float vibration=.46f*MathF.Sin(phase*1393+wobble)+.23f*MathF.Sin(phase*2092-2*wobble)
                    +.21f*MathF.Sin(phase*462+.36f*wobble);
                float pulse=.44f+.32f*MathF.Sin(phase*3)+.19f*MathF.Sin(phase*7)+.1f*MathF.Sin(phase*19);
                value=vibration*Math.Max(0,pulse)+.11f*value;
            }
            float seam=Math.Min(1,Math.Min(i,rate-i-1)/100f);
            short sample=(short)(31000*MathF.Tanh(value)*seam);
            samples[i*2]=(byte)sample;
            samples[i*2+1]=(byte)(sample>>8);
        }
        return samples;
    }
}

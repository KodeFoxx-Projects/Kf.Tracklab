using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

/// <summary>Linear gains of the four contact layers after attack, hold and release.</summary>
public readonly record struct TyreGains(float Kerb,float Grass,float Gravel,float Scrub);

/// <summary>Mix recorded engine loops with a crank-synchronous exhaust layer and shift transients.</summary>
public partial class TrackAudio : Node
{
    const string RaceBus = "TrackLab engines";
    internal const string ProgramBus = "TrackLab race mix";
    public const string TyreBus = "TrackLab tyres";
    public TyreGains Gains { get; private set; }
    readonly List<AudioStreamPlayer> channels = new();
    readonly AudioStreamWav?[] motors = new AudioStreamWav?[Garage.Cars];
    readonly AudioStreamWav?[] intakes = new AudioStreamWav?[Garage.Cars];
    readonly AudioStreamWav[][] bursts = new AudioStreamWav[Garage.Cars][];
    Task<(byte[] Kerb,byte[] Gravel,byte[] Grass,byte[] Scrub,byte[][] Scatter)>? tyreLoops;
    readonly Task<(byte[] Motor,byte[] Intake,byte[][] Shifts)>?[] voices = new Task<(byte[],byte[],byte[][])>?[Garage.Cars];
    AudioStreamPlayer intake=null!;
    AudioStreamPlayer low=null!, high=null!, skid=null!, shift=null!, texture=null!, exhaust=null!, bark=null!;
    AudioStreamPlayer crowd=null!, grass=null!, gravel=null!, kerb=null!, wind=null!, overrun=null!;
    AudioStreamPlayer ridges=null!, stones=null!, brush=null!, rubber=null!;
    AudioStreamPlayer joint=null!;
    float jointStation=float.NaN, roadTone=1;
    Envelope kerbLevel, grassLevel, gravelLevel, scrubLevel;
    const float SkidOnset=.12f;
    float skidPitch=1, skidWeight=1, skidMix=.4f, skidPhase;
    float rev, load, shiftAge, attackAge;
    bool upshift;
    int gear;
    CarClass model;

    public override void _Ready()
    {
        SetProcess(false); // Only poll while a radio render is outstanding.
        // Generate only PCM in the background. All Godot resource and node
        // operations stay on the main thread, including first playback.
        tyreLoops=Task.Run(()=>(TyreSynth.Kerb(),TyreSynth.Gravel(),TyreSynth.Friction(true),TyreSynth.Friction(false),
            Array.ConvertAll(Enum.GetValues<StoneStrike>(),TyreSynth.Scatter)));
        // Leave the menu/music path untouched. Limit the sum, including
        // short peaks where a shift, exhaust bark and tyres coincide.
        int bus=AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(bus,ProgramBus);
        AudioServer.SetBusSend(bus,"Master");
        // Radio and crowd stay clear of the trackside microphone. Protect
        // their sum with the car, even when a call overlaps the first hit.
        AudioServer.AddBusEffect(bus,new AudioEffectHardLimiter {CeilingDb=-1.5f,Release=.095f});
        bus++;
        AudioServer.AddBus();
        AudioServer.SetBusName(bus,RaceBus);
        AudioServer.SetBusSend(bus,ProgramBus);
        AudioServer.AddBusEffect(bus,new AudioEffectHighPassFilter {CutoffHz=29});
        var eq=new AudioEffectEQ6();
        eq.SetBandGainDb(1,1.3f);  // keep room for the gearbox and the voice bus
        eq.SetBandGainDb(3,-3);   // soften the 1 kHz whine
        eq.SetBandGainDb(4,-2);
        AudioServer.AddBusEffect(bus,eq);
        AudioServer.AddBusEffect(bus,new AudioEffectHardLimiter {CeilingDb=-1.5f,Release=.095f});

        // Tame isolated stone strikes before they reach the engine mix.
        int tyres=AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(tyres,TyreBus);
        AudioServer.SetBusSend(tyres,RaceBus);
        AudioServer.AddBusEffect(tyres,new AudioEffectHardLimiter {CeilingDb=-3.8f,Release=.055f});

        low=Channel(); high=Channel(); exhaust=Channel(); intake=Channel(); bark=Channel();
        skid=Channel(TyreBus); shift=Channel(); texture=Channel(); wind=Channel(); overrun=Channel();
        texture.Stream=Wave(MotorSynth.Road());
        wind.Stream=Wave(MotorSynth.Wind());
        overrun.Stream=Wave(MotorSynth.Overrun());
        skid.Stream=LoadClip("drift_skid_long");
        shift.Stream=Wave(MotorSynth.Coupling(),false);
        PrepareCues();
        InitRadioMix();
        rimTouch=Channel(EffectsBus);
        joint=Channel(EffectsBus);
        scatter=Channel(TyreBus);
        joint.Stream=Wave(MotorSynth.SlabJoint(),false);
        joint.MaxPolyphony=2;
        InitBroadcastAudio();
    }

    public override void _ExitTree()
    {
        Stop();
        recordedLoops.Clear();
        RemoveBroadcastAudio();
        RemoveMix();
        int tyres=AudioServer.GetBusIndex(TyreBus);
        if(tyres>0) AudioServer.RemoveBus(tyres);
        int bus=AudioServer.GetBusIndex(RaceBus);
        if(bus>0) AudioServer.RemoveBus(bus);
        int program=AudioServer.GetBusIndex(ProgramBus);
        if(program>0) AudioServer.RemoveBus(program);
    }

    AudioStreamPlayer Channel(string bus=RaceBus)
    {
        var channel=new AudioStreamPlayer {VolumeDb=-80,Bus=bus};
        AddChild(channel);
        channels.Add(channel);
        return channel;
    }

    AudioStreamPlayer Ambience(string name,bool loop=true)
    {
        var player=Channel(name=="crowd" ? CrowdBus : TyreBus);
        var stream=GD.Load<AudioStreamMP3>("res://Assets/SurfaceAudio/"+name+".mp3");
        stream.Loop=loop;
        player.Stream=stream;
        return player;
    }

    AudioStreamPlayer Detail(byte[] pcm)
    {
        var player=Channel(TyreBus);
        player.Stream=Wave(pcm);
        return player;
    }

    static AudioStreamWav Wave(byte[] pcm,bool loop=true) => new()
    {
        MixRate=MotorSynth.Rate, Data=pcm, Format=AudioStreamWav.FormatEnum.Format16Bits,
        LoopMode=loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
        LoopEnd=pcm.Length/2
    };

    // Keep a managed owner across car switches. Godot can otherwise reuse
    // a cached dependency between wrapper collection and finalization (#115).
    // Only the six engine loops and skid loop use this path. Recovery shares
    // the truck idle loop. The much larger speech banks stay on demand.
    readonly Dictionary<string,AudioStreamOggVorbis> recordedLoops=new(7);
    AudioStreamOggVorbis LoadClip(string id)
    {
        if(recordedLoops.TryGetValue(id,out var cached)) return cached;
        var sound=GD.Load<AudioStreamOggVorbis>("res://Assets/Audio/"+id+".ogg");
        sound.Loop=true;
        recordedLoops.Add(id,sound);
        return sound;
    }

    public void Prepare(CarClass car)
    {
        PrepareRadio();
        if(motors[(int)car]==null)
            voices[(int)car] ??= Task.Run(()=>MotorSynth.Engine(car));
    }

    public void Start(CarClass car)
    {
        Stop();
        PreparePitAudio();
        PrepareTrackRecordings();
        Prepare(car);
        model=car;
        engineStopped=false;
        crowd ??= Ambience("crowd"); gravel ??= Ambience("gravel");
        grass ??= Ambience("grass"); kerb ??= Ambience("kerb",false);
        if(tyreLoops!=null)
        {
            var clips=tyreLoops.GetAwaiter().GetResult();
            ridges=Detail(clips.Kerb);
            stones=Detail(clips.Gravel);
            brush=Detail(clips.Grass);
            rubber=Detail(clips.Scrub);
            strikes=Array.ConvertAll(clips.Scatter,pcm=>Wave(pcm,false));
            tyreLoops=null;
        }
        var (idle,drive)=car switch {
            CarClass.Formula=>("v6_sport_loop","v12_supercar_loop"),
            CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup=>("v6_sport_loop","v8_rev_loop"),
            CarClass.GT or CarClass.StadiumTruck or CarClass.MonsterTruck=>("v8_idle_loop","v8_rev_loop"),
            _=>("diesel_truck_idle_loop","diesel_truck_drive_loop")
        };
        low.Stream=LoadClip(idle); high.Stream=LoadClip(drive);
        if(voices[(int)car] is { } pending)
        {
            var clips=pending.GetAwaiter().GetResult();
            motors[(int)car]=Wave(clips.Motor);
            intakes[(int)car]=Wave(clips.Intake);
            bursts[(int)car]=Array.ConvertAll(clips.Shifts,pcm=>Wave(pcm,false));
            voices[(int)car]=null;
        }
        exhaust.Stream=motors[(int)car];
        intake.Stream=intakes[(int)car];
        bark.Stream=bursts[(int)car][(int)GearAccent.Cut];
        shiftSequence=0;
        gear=0; rev=.14f; load=0; shiftAge=attackAge=1;
        foreach(var player in channels)
        {
            player.StreamPaused=false;
            player.VolumeDb=-80;
            if(player!=shift && player!=bark && player!=kerb && player!=joint && player!=scatter && player!=impact && player!=rimTouch && player!=comms &&
                player!=voice && player!=diesel && player!=crane && player!=fragments && player!=pitAir &&
                Array.IndexOf(pitPlayers,player)<0) player.Play();
        }
    }

    public void CancelOneShots()
    {
        ExhaustPulse=0;
        pitAir?.Stop();
        foreach(var player in pitPlayers) player.Stop();
        StopVoice();
        impact.Stop();
        rimTouch.Stop();
        fragments?.Stop();
        shift.Stop();
        bark.Stop();
        ResetScatter();
        joint.Stop();
        jointStation=float.NaN;
        gear=0;
        shiftAge=attackAge=1;
        // The mixer is available during the intro, before the first race
        // creates the surface players.
        kerb?.Stop();
    }

    public void PauseDriving()
    {
        ExhaustPulse=0;
        ResetBridge();
        ResetBroadcastSound();
        foreach(var player in channels)
            if(player!=voice && player!=comms) player.StreamPaused=true;
    }

    public void Silence(bool pause)
    {
        speechPaused=pause;
        if(pause)
        {
            ExhaustPulse=0;
            ResetBridge();
            ResetBroadcastSound();
        }
        foreach(var player in channels) player.StreamPaused=pause;
    }

    public void Stop()
    {
        speechPaused=false;
        ExhaustPulse=0;
        StopReplayContact();
        pitClock=default;
        ResetBridge();
        ResetBroadcastSound();
        foreach(var player in channels) player.Stop();
        StopVoice();
        kerbLevel=grassLevel=gravelLevel=scrubLevel=default;
        skidPitch=skidWeight=1;
        skidMix=.4f; skidPhase=0;
        jointStation=float.NaN;
        roadTone=1;
        Gains=default;
        ResetScatter();
    }

    public void Follow(HotLap car,float delta,float audience,TyreContact tyres=default,int rate=1,int rimMask=0,
        int rimOnset=0,bool dirtCourse=false)
    {
        ExhaustPulse=0;
        FollowPitAudio(car);
        FollowRain(car.Rainfall,car.Speed,delta);
        FollowRims(car,delta,rimMask,rimOnset);
        float t=1-MathF.Exp(-15*delta);
        Surfaces(car,tyres==default ? car.Tyres : tyres,delta,t,audience,dirtCourse);
        FollowBrakes(car,delta);
        if(car.EngineCut) CutEngine();
        if(!engineStopped) FollowMotor(car.Gear,car.Rpm,car.Throttle,car.Brake,car.Speed,delta,rate,car);
    }

    // Keep the live gear and debounce clock in step with the exhaust effects.
    // A shift made while muted must not play when audio comes back.
    internal float ExhaustPulse { get; private set; }
    internal int ExhaustVariant { get; private set; }

    internal void FollowMutedShift(HotLap car,float delta,int rate)
    {
        ExhaustPulse=0;
        if(!engineStopped && !car.EngineCut) AdvanceShift(car.Gear,delta,rate,car,muted:true);
    }

    void AdvanceShift(int nextGear,float delta,int rate,HotLap? car,bool muted=false)
    {
        if(delta<=0 || delta>.17f)
        {
            gear=nextGear;
            shiftAge=attackAge=1;
            return;
        }
        attackAge+=delta;
        shiftAge+=delta*rate;
        // Debounce threshold reversals in simulation time. Fast-forward can
        // put two legal shifts a frame apart. Each drives the motor envelope,
        // but the clutch and bark share one attack per real-time burst.
        bool rising=nextGear>gear;
        bool sameDirection=rate>1 && nextGear>0 && gear>0 && rising==upshift;
        if(gear!=0 && nextGear!=gear && (shiftAge>=.17f || sameDirection))
        {
            upshift=rising;
            shiftAge=0;
            if(attackAge>=.17f)
            {
                attackAge=0;
                ExhaustPulse=rate!=1 || car==null ? 0 :
                    model==CarClass.Truck ? RaceCar.DieselPuff(gear,car) : Afterfire(model,gear,car);
                ExhaustVariant=ExhaustPulse>0 && model!=CarClass.Truck && car!=null ? AfterfireVariant(gear,car) : 0;
                if(!muted) GearSound(nextGear,ExhaustPulse,ExhaustVariant);
            }
        }
        gear=nextGear;
    }

    void FollowMotor(int nextGear,float targetRev,float throttle,float brake,float speed,float delta,int rate=1,HotLap? car=null)
    {
        AdvanceShift(nextGear,delta,rate,car);
        var (response,breathing,duration,flare)=model switch
        {
            CarClass.Formula=>(39f,26f,.081f,.083f),
            CarClass.GT=>(28f,19f,.126f,.113f),
            CarClass.FunCup=>(27f,20f,.112f,.086f),
            CarClass.ClioCup=>(22f,16f,.144f,.095f),
            CarClass.M2CS=>(31f,21f,.097f,.104f),
            CarClass.MonsterTruck=>(21f,16f,.158f,.095f),
            CarClass.StadiumTruck=>(30f,22f,.109f,.121f),
            _=>(15f,11f,.195f,.059f)
        };
        float recovery=Mathf.SmoothStep(duration*.30f,duration,shiftAge);
        float cut=Mathf.Lerp(upshift?.26f:.70f,1,recovery);
        float blip=upshift?0:flare*(1-recovery)*Mathf.SmoothStep(4,17,speed);
        rev=Mathf.Lerp(rev,Math.Clamp(targetRev+blip,0,1.04f),1-MathF.Exp(-response*delta));
        load=Mathf.Lerp(load,throttle,1-MathF.Exp(-breathing*delta));
        float rpm=Mathf.SmoothStep(.15f,.95f,rev);
        float drive=(.57f+.43f*load)*cut;
        low.PitchScale=model switch
        {
            CarClass.Formula=>.49f+.72f*rev,
            CarClass.GT=>.7f+.83f*rev,
            CarClass.FunCup=>.57f+.74f*rev,
            CarClass.ClioCup=>.62f+.67f*rev,
            CarClass.M2CS=>.56f+.77f*rev,
            CarClass.MonsterTruck=>.57f+.74f*rev,
            CarClass.StadiumTruck=>.68f+.87f*rev,
            _=>.72f+.55f*rev
        };
        high.PitchScale=model switch {
            CarClass.Formula=>.42f+.64f*rev,CarClass.MonsterTruck=>.32f+.41f*rev,
            CarClass.StadiumTruck=>.36f+.53f*rev,_=>.34f+.48f*rev
        };
        // Keep the low intake audible under load. Let the contact layers
        // through on rough ground without a sudden change in engine note.
        float contact=Math.Max(Math.Max(Gains.Kerb,Gains.Scrub),Math.Max(Gains.Grass,Gains.Gravel));
        float space=1-.16f*contact;
        bool club=model is CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup;
        low.VolumeLinear=(club?.24f:.395f)*(1-.49f*rpm)*drive*space;
        high.VolumeLinear=(.01f+(model==CarClass.Truck?.15f:club?.068f:.11f)*rpm)*drive*space;

        // Pitch tracks the crank, including the rev drop on upshifts.
        exhaust.PitchScale=model switch
        {
            CarClass.GT=>Math.Max(.3f,1.63f*rev),
            CarClass.FunCup=>Math.Max(.31f,1.56f*rev),
            CarClass.ClioCup=>Math.Max(.34f,1.51f*rev),
            CarClass.M2CS=>Math.Max(.32f,1.57f*rev),
            CarClass.MonsterTruck=>Math.Max(.36f,1.69f*rev),
            CarClass.StadiumTruck=>Math.Max(.31f,1.74f*rev),
            CarClass.Formula=>.22f+1.12f*rev,
            _=>.38f+1.13f*rev
        };
        float valve=model switch {CarClass.GT=>.49f,CarClass.Formula=>.41f,_=>.46f};
        exhaust.VolumeLinear=valve*(.48f+.52f*load)*cut*space;
        // Opening the throttle brings out the intake before the revs rise.
        // Cut the rasp harder than the exhaust during a gear change.
        float opening=Math.Max(0,throttle-load);
        float induction=.029f+(.136f+.103f*rpm)*load*load+.27f*opening+blip;
        intake.PitchScale=exhaust.PitchScale;
        intake.VolumeLinear=induction*cut*cut*space;
        // Closed throttle at speed drives the engine from the wheels. A lower
        // compression growl and irregular exhaust burbles replace the rev loop.
        float coast=(1-Mathf.SmoothStep(.04f,.4f,load))*Mathf.SmoothStep(5,20,speed);
        overrun.PitchScale=(model switch {CarClass.Formula=>.61f,CarClass.GT=>.46f,CarClass.ClioCup=>.55f,
            CarClass.FunCup=>.53f,
            CarClass.M2CS=>.49f,CarClass.MonsterTruck=>.39f,CarClass.StadiumTruck=>.51f,_=>.36f})+rev*.56f;
        overrun.VolumeLinear=coast*(.17f+.29f*rpm+.08f*brake)*cut;
    }

    // The cockpit may cross a kerb in a single video frame. Retain the peak
    // long enough to hear two or three ridges, even under fast-forward.
    struct Envelope
    {
        float level, hold;

        public float Update(float target,float delta,bool stopped)
        {
            if(stopped) hold=0;
            if(target>level)
            {
                hold=.042f;
                level=Mathf.Lerp(level,target,1-MathF.Exp(-delta/.005f));
            }
            else if(hold>0) hold-=delta;
            else level=Mathf.Lerp(level,target,1-MathF.Exp(-delta/(stopped?.016f:.069f)));
            if(level<.001f) level=0;
            return level;
        }
    }

    // Water displaced by rolling tyres brightens the existing road-noise
    // layer on the effects bus. Keep the driver's tyre-slip cues independent.
    internal static float SprayLevel(float water,TyreContact tyres)=>
        water*Mathf.SmoothStep(3,56,tyres.Speed)*Math.Clamp(1-tyres.Gravel-tyres.Grass,0,1);

    // Keep the frame peak for brief contacts at 8x. Use the current patches
    // for the tone so an unloaded inside wheel cannot voice the whole axle.
    void FollowSkid(HotLap car,float speed,float delta)
    {
        float gain=Gains.Scrub;
        if(gain<=0)
        {
            skid.VolumeLinear=rubber.VolumeLinear=0;
            // TV applies Doppler after this update, even on a silent straight.
            skid.PitchScale=rubber.PitchScale=1;
            skidPitch=skidWeight=1;
            skidMix=.4f;
            return;
        }
        float load=0, force=0, peak=0, front=0, lockup=0, spin=0, corner=0, wet=0;
        for(int i=0;i<4;i++)
        {
            var patch=car.Patch(i);
            load+=patch.Load;
            float slip=patch.Scrub-SkidOnset;
            if(slip<=0) continue;
            float weight=patch.Load*slip;
            force+=weight;
            peak=Math.Max(peak,slip);
            if(i<2) front+=weight;
            lockup+=weight*(patch.Locked?1:Mathf.SmoothStep(.26f,.96f,-patch.LongitudinalSlip));
            spin+=weight*Mathf.SmoothStep(.16f,.86f,patch.LongitudinalSlip);
            corner+=weight*Mathf.SmoothStep(.035f,.2f,Math.Abs(patch.LateralSlip));
            wet+=weight*patch.Water;
        }
        if(force>0)
        {
            front/=force; lockup/=force; spin/=force; corner/=force; wet/=force;
            float carried=force/(load*peak);
            float t=1-MathF.Exp(-delta*32);
            // A lateral slide rings. Locked tread drags with a lower, rougher
            // sound. Positive slip follows the driven axle, including FWD.
            float tone=.93f+.13f*front+.10f*spin+.06f*corner-.16f*lockup-.09f*wet;
            float mix=.35f+.29f*corner+.14f*spin-.16f*lockup;
            skidPitch=Mathf.Lerp(skidPitch,tone,t);
            skidMix=Mathf.Lerp(skidMix,mix*(1-.46f*wet),t);
            skidWeight=Mathf.Lerp(skidWeight,(.35f+.65f*MathF.Sqrt(carried))*(1-.43f*wet),t);
        }
        // Independent, shallow pitch movement breaks the repeated recording
        // on long slides. Keep advancing from the last contact on re-entry.
        skidPhase+=delta*(9+Math.Min(speed,90)*.22f);
        float variation=MathF.Sin(skidPhase)+.54f*MathF.Sin(skidPhase*1.713f);
        float size=model switch {CarClass.Truck=>.78f,CarClass.ClioCup=>1.1f,CarClass.Formula=>1.05f,
            CarClass.MonsterTruck=>.68f,CarClass.StadiumTruck=>.89f,_=>1};
        float pitch=size*skidPitch*(.77f+.15f*gain+.09f*Mathf.SmoothStep(4,64,speed));
        float level=gain*skidWeight;
        skid.VolumeLinear=level*skidMix*(1+.055f*variation);
        skid.PitchScale=pitch*(1+.021f*variation);
        rubber.VolumeLinear=level*(.65f-.22f*skidMix);
        rubber.PitchScale=pitch*(1.025f-.014f*variation);
    }

    void Surfaces(HotLap car,TyreContact tyres,float delta,float t,float audience,bool dirtCourse)
    {
        float speed=tyres.Speed;
        bool stopped=speed<.45f;
        float rolling=Mathf.SmoothStep(.45f,7,speed)*(.66f+.34f*Mathf.SmoothStep(6,48,speed));
        // A single tyre should be audible against the engine. Four tyres add
        // weight without quadrupling the amplitude when the whole car runs wide.
        float Weight(float fraction) => rolling*MathF.Pow(Math.Clamp(fraction,0,1),.3f);
        float slide=Mathf.SmoothStep(SkidOnset,.8f,tyres.Scrub)*rolling;
        Gains=new(kerbLevel.Update(Weight(tyres.Kerb),delta,stopped),
            grassLevel.Update(Weight(tyres.Grass),delta,stopped),
            gravelLevel.Update(Weight(tyres.Gravel),delta,stopped),
            scrubLevel.Update(slide,delta,stopped));

        onboardCrowd=audience;
        // The grass and gravel field recordings average -61 and -43 dBFS.
        // Give each a steady contact layer so their quiet sections still read.
        grass.VolumeLinear=12*Gains.Grass;
        grass.PitchScale=1.03f+Math.Min(.65f,speed/85);
        brush.VolumeLinear=.63f*Gains.Grass;
        brush.PitchScale=.57f+Math.Min(1.05f,speed/54);
        GravelSound(tyres,delta);
        ridges.VolumeLinear=.74f*Gains.Kerb;
        ridges.PitchScale=Math.Clamp(speed/36,.36f,2.38f);
        if(Gains.Kerb>.007f)
        {
            kerb.VolumeLinear=.38f*Gains.Kerb;
            kerb.PitchScale=.72f+Math.Min(.85f,speed/67);
            if(!kerb.Playing || kerb.GetPlaybackPosition()>8.32f) kerb.Play(7.26f);
        }
        else if(kerb.Playing) kerb.Stop();

        FollowSkid(car,speed,delta);

        float airspeed=Math.Clamp(car.Speed/85,0,1.2f);
        wind.VolumeLinear=Mathf.Lerp(wind.VolumeLinear,airspeed*(.07f+.315f*airspeed),t);
        wind.PitchScale=.65f+.6f*airspeed;
        FollowRoad(car,tyres,t,dirtCourse);
    }

    // Packed dirt borrows the loose-stone bed. Only gravel entry triggers one-shots.
    static (float bed,float pitch,float skid) DirtMix(float fraction,float speed,float scrub,float gravelPitch)
    {
        float motion=Mathf.SmoothStep(.6f,12,speed);
        return (fraction*motion*(.21f+.13f*scrub),
            Mathf.Lerp(gravelPitch,.51f+Math.Min(.84f,speed/69),fraction),1-.73f*fraction);
    }

    void FollowRoad(HotLap car,TyreContact tyres,float t,bool dirtCourse)
    {
        float speed=car.Speed;
        // Blend the road microphone by supported load. A single tyre
        // brushing a line should not switch the entire car to painted tarmac.
        float supported=0,road=0,rolling=0,level=0,pitch=0,wet=0,dirtLoad=0;
        bool frontSlab=false,rearSlab=false;
        for(int i=0;i<4;i++)
        {
            var patch=car.Patch(i);
            supported+=patch.Load;
            if(patch.Load<=0) continue;
            // A loaded rim or locked tyre still strikes the slab.
            var finish=car.WheelFinish(i);
            bool dirt=dirtCourse && patch.Surface is Surface.Asphalt or Surface.WhiteLine;
            if(!dirt && finish==RoadFinish.Concrete)
            {
                if(i<2) frontSlab=true; else rearSlab=true;
            }
            if(!patch.Rubber || patch.Surface is Surface.Grass or Surface.Gravel) continue;
            road+=patch.Load;
            wet+=patch.Water*patch.Load;
            if(dirt) dirtLoad+=patch.Load;
            if(patch.Locked) continue; // drag comes from the scrub layer
            rolling+=patch.Load;
            if(dirt)
            {
                level+=.10f*patch.Load;
                pitch+=.74f*patch.Load;
                continue;
            }
            var (amplitude,tone)=finish switch {
                RoadFinish.Fresh=>(.098f,.93f),
                RoadFinish.Worn=>(.166f,1.12f),
                RoadFinish.Patched=>(.208f,.81f),
                RoadFinish.Concrete=>(.141f,1.04f),
                _=>(.125f,1f)
            };
            level+=(patch.Surface==Surface.WhiteLine?.29f:amplitude)*patch.Load;
            pitch+=tone*patch.Load;
        }
        if(dirtLoad>0)
        {
            var mix=DirtMix(dirtLoad/supported,speed,Gains.Scrub,stones.PitchScale);
            stones.VolumeLinear+=mix.bed;
            stones.PitchScale=mix.pitch;
            skid.VolumeLinear*=mix.skid;
        }
        float water=SprayLevel(road>0 ? wet/road : 0,tyres);
        level=supported>0 ? level/supported : 0;
        pitch=rolling>0 ? pitch/rolling : 1;
        texture.VolumeLinear=Mathf.Lerp(texture.VolumeLinear,level*Mathf.SmoothStep(0,29,speed)+.16f*water,t);
        roadTone=Mathf.Lerp(roadTone,pitch,t);
        texture.PitchScale=(.43f+Math.Min(2f,speed/52f))*roadTone+.42f*water;

        FollowJoints(car.SceneStation,speed,car.JointReach,car.JointImpact,frontSlab,rearSlab);
    }

    void FollowJoints(float station,float speed,float reach,float impact,bool frontSlab,bool rearSlab)
    {
        // A seam can fall entirely between pictures. Detect each axle crossing
        // by distance, keeping the suspension's sampled impact as the accent.
        float previous=jointStation;
        jointStation=(frontSlab || rearSlab) && speed>2 && texture.Playing && !texture.StreamPaused
            ? station : float.NaN;
        if(!float.IsFinite(jointStation) || !float.IsFinite(previous) ||
            Math.Abs(station-previous)>2*RoadPaving.SlabLength) return;
        bool Crossed(float axle)=>MathF.Floor((previous+axle)/RoadPaving.SlabLength)!=
            MathF.Floor((station+axle)/RoadPaving.SlabLength);
        bool front=frontSlab && Crossed(reach);
        if(!front && (!rearSlab || !Crossed(-reach))) return;
        float weight=.78f+.22f*impact;
        joint.VolumeLinear=(front?.13f:.10f)*weight*Mathf.SmoothStep(2,20,speed);
        joint.PitchScale=(front?.91f:.83f)+.19f*Mathf.SmoothStep(4,78,speed);
        joint.Play();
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

    public static (byte[] Motor,byte[] Intake,byte[][] Shifts) Engine(CarClass model)
    {
        // An uneven sequence of left and right exhaust pulses gives the
        // cross-plane V8 its offbeat burble. The two banks differ in path length.
        bool monster=model==CarClass.MonsterTruck, stadium=model==CarClass.StadiumTruck;
        bool v8=model==CarClass.GT || monster || stadium, formula=model==CarClass.Formula;
        bool fun=model==CarClass.FunCup, hatch=model==CarClass.ClioCup, coupe=model==CarClass.M2CS;
        int cycles=monster?26:stadium?33:v8?30:formula?60:fun?34:hatch?36:coupe?38:12;
        float[] banks=hatch || fun ? [1,-1,1,-1] : v8 ? [1,-1,-1,1,-1,1,1,-1] : [1,-1,1,-1,1,-1];
        float ring=monster?97:stadium?142:v8?122:formula?186:fun?167:hatch?154:coupe?133:82;
        float damp=monster?115:stadium?151:v8?136:formula?205:fun?161:hatch?184:coupe?152:93;
        var wave=new float[Rate];
        var induction=new float[Rate];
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
            int start=n*Rate/events+(near?0:v8?37:11)+random.Next(5);
            float strength=(near?1:v8?.59f:.82f)*(.72f+.48f*random.NextSingle());
            for(int j=0;j<samples;j++)
                wave[(start+j)%Rate]+=strength*pulse[j];
            // Stagger the short intake pulses by the same bank timing. The
            // Formula inlet rings higher, while the diesel knocks more slowly.
            int width=formula?190:monster?317:stadium?248:v8?270:fun?395:470;
            for(int j=0;j<width;j++)
            {
                float t=(float)j/width;
                float attack=MathF.Sin(Tau*5*t+.81f*MathF.Sin(Tau*2*t));
                induction[(start+j)%Rate]+=strength*attack*(1-t)*(1-t);
            }
        }
        // Reinforce the exhaust in the 60–100 Hz range at speed. This takes
        // half a crank order for Formula, one for GT and two for the diesel.
        // Vary the pressure slightly over the loop to break up steady tones.
        float halfOrder=fun?.29f:hatch?.35f:coupe?.52f:v8?.58f:formula?.61f:.25f;
        float crank=fun?.41f:hatch?.47f:coupe?.65f:v8?.58f:formula?.49f:.385f;
        float second=fun?.48f:hatch?.37f:coupe?.22f:v8?.252f:formula?.195f:.49f;
        float mean=0, intakeMean=0;
        for(int i=0;i<Rate;i++)
        {
            float t=(float)i/Rate;
            float phase=Tau*cycles*t+.07f*MathF.Sin(Tau*7*t);
            float bottom=halfOrder*MathF.Sin(phase)+crank*MathF.Sin(phase*2+.2f)
                +second*MathF.Sin(phase*4+.75f);
            if(model==CarClass.Truck) bottom+=.18f*MathF.Sin(3*phase+.3f);
            bottom*=1+.067f*MathF.Sin(Tau*9*t)+.055f*MathF.Sin(Tau*17*t);
            float air=(random.NextSingle()-.5f)*.18f*Math.Abs(wave[i]);
            wave[i]=.96f*wave[i]+.85f*bottom+air;
            mean+=wave[i];
            // Keep the dominant bass order around 50–90 Hz under load. A
            // turbulent edge follows the pulses and recedes between firings.
            float bass=hatch||coupe?MathF.Sin(2*phase):formula?MathF.Sin(phase):v8?.92f*MathF.Sin(2*phase+.2f)+.60f*MathF.Sin(phase):
                MathF.Sin(4*phase+.75f);
            float pulseEdge=induction[i];
            float grain=(random.NextSingle()-.5f)*Math.Abs(pulseEdge);
            induction[i]=.67f*bass+.20f*bottom+2.10f*pulseEdge+.85f*grain;
            intakeMean+=induction[i];
        }
        for(int i=0;i<Rate;i++)
        {
            wave[i]-=mean/Rate;
            induction[i]-=intakeMean/Rate;
        }
        var accents=Enum.GetValues<GearAccent>();
        if(model==CarClass.Truck) accents=accents[..(int)GearAccent.Jet];
        return (Pcm(wave),Pcm(induction),Array.ConvertAll(accents,accent=>Shift(model,accent)));
    }

    // One short, damped load transfer in place of the recorded double
    // strike, whose second hit arrived after the next gear was engaged.
    public static byte[] Coupling()
    {
        var samples=new float[Rate*14/100];
        for(int i=0;i<samples.Length;i++)
        {
            float t=(float)i/Rate;
            float phase=Tau*(48*t+1.26f*(1-MathF.Exp(-62*t)));
            float weight=MathF.Sin(phase)+.32f*MathF.Sin(2*phase+.17f);
            samples[i]=weight*(1-MathF.Exp(-580*t))*MathF.Exp(-32*t)*Math.Min(1,(.14f-t)*85);
        }
        return Pcm(samples);
    }

    internal static byte[] Shift(CarClass model,GearAccent accent)
    {
        // A dog-box cut drops the pressure quickly. On a downshift the
        // inlet opens and the engine briefly climbs to the lower gear.
        var (note,decay,hiss)=model switch
        {
            CarClass.Formula=>(219f,49f,.42f),
            CarClass.GT=>(126f,31f,.29f),
            CarClass.M2CS=>(156f,39f,.53f),
            CarClass.FunCup=>(166f,41f,.39f),
            CarClass.ClioCup=>(178f,35f,.31f),
            CarClass.MonsterTruck=>(107f,27f,.39f),
            CarClass.StadiumTruck=>(147f,36f,.32f),
            _=>(92f,23f,.65f)
        };
        var random=new Random(9364+11*(int)model+(int)accent);
        var samples=new float[Rate/5];
        // Crack onset, pipe resonance, decay and a possible second report.
        // Timings follow the six visible pressure pulses in Afterfire.cs.
        var (onset,pitch,fade,second)=accent switch
        {
            GearAccent.Jet=>(.003f,1.21f,33f,0f),
            GearAccent.Bloom=>(.007f,.82f,40f,0f),
            GearAccent.Fork=>(.005f,1.09f,29f,.023f),
            GearAccent.Double=>(.004f,.96f,24f,.076f),
            GearAccent.Blade=>(.011f,.91f,23f,0f),
            GearAccent.Fan=>(.008f,1.12f,27f,.036f),
            _=>(0f,0f,0f,0f)
        };
        float ring=note*pitch;
        float body=0, air=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=(float)i/Rate;
            float n=random.NextSingle()*2-1;
            body+=.083f*(n-body);
            air+=.39f*(n-air);
            float phase=Tau*(note*t+.52f*(1-MathF.Exp(-86*t)));
            float pressure=(.74f*MathF.Sin(phase)+.29f*MathF.Sin(3*phase))*MathF.Exp(-decay*t);
            float valve=hiss*(air-body)*(1-MathF.Exp(-92*t))*MathF.Exp(-.64f*decay*t);
            float extra=accent switch
            {
                GearAccent.Rumble=>(.62f*MathF.Sin(phase*.72f)+.29f*MathF.Sin(phase*1.52f)+body)*
                    MathF.Exp(-.46f*decay*t),
                GearAccent.Blip=>(MathF.Sin(Tau*note*t*(1.1f+t))+2*body)*(1-MathF.Exp(-110*t))*MathF.Exp(-.57f*decay*t),
                _ when t>=onset && ring>0=>1.28f*Pop(t-onset,air,ring*1.43f)+
                    (second>0 ? (accent==GearAccent.Double?1.13f:.63f)*Pop(t-second,air,ring*1.17f) : 0)+
                    (.65f*MathF.Sin(Tau*ring*(t-onset)*(accent==GearAccent.Blade?1+2.7f*t:1))+
                      (accent==GearAccent.Fan?1.8f:.9f)*body)*MathF.Exp(-fade*(t-onset)),
                _=>0
            };
            samples[i]=(pressure+valve+extra)*(1-MathF.Exp(-690*t))*Math.Min(1,(.2f-t)*75);
        }
        return Pcm(samples);
    }

    static float Pop(float t,float noise,float pitch=188) => t<0?0:
        (MathF.Sin(Tau*pitch*t)+noise*1.6f)*MathF.Exp(-153*t)*(1-MathF.Exp(-5100*t));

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
                float crack=pop?.49f*Pop(t,random.NextSingle()*2-1):0;
                samples[(i+j)%samples.Length]+=gain*(rumble+crack);
            }
        }
        return Pcm(samples);
    }

    // Low compressor harmonics and band-limited air. Crossfade the noise
    // seam so a long service has no repeating click.
    public static byte[] PitAir()
    {
        const int length=Rate*2;
        var samples=new float[length+Rate/100];
        var random=new Random(244);
        float low=0,high=0;
        for(int i=0;i<samples.Length;i++)
        {
            float n=random.NextSingle()*2-1;
            low+=.032f*(n-low);
            high+=.32f*(n-high);
            float t=Tau*i/Rate;
            float pump=.12f*MathF.Sin(97*t)+.048f*MathF.Sin(194*t);
            samples[i]=pump+(.49f+.08f*MathF.Sin(t*3.5f))*(high-low);
        }
        return Loop(samples,length);
    }

    public static byte[] Wind()
    {
        const int length=Rate*3, blend=Rate/100;
        var random=new Random(20581);
        var samples=new float[length+blend];
        float low=0, mid=0, hiss=0;
        for(int i=0;i<samples.Length;i++)
        {
            float n=random.NextSingle()*2-1;
            low+=.005f*(n-low);
            mid+=.068f*(n-mid);
            hiss+=.42f*(n-hiss);
            float t=Tau*i/length;
            float gust=.84f+.14f*MathF.Sin(t*5)+.1f*MathF.Sin(t*13);
            samples[i]=(1.28f*(mid-low)+.18f*(hiss-mid))*gust;
        }
        return Loop(samples,length);
    }

    // Short, damped tyre compression. A soft attack keeps concrete joints
    // distinct from the metallic shift and collision transients.
    public static byte[] SlabJoint()
    {
        var samples=new float[Rate/20];
        var random=new Random(1451);
        float grain=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=(float)i/Rate;
            grain+=.055f*(2*random.NextSingle()-1-grain);
            float body=MathF.Sin(Tau*(64*t+.48f*(1-MathF.Exp(-112*t))));
            samples[i]=(.76f*body+.48f*grain)*(1-MathF.Exp(-1150*t))*
                MathF.Exp(-95*t)*Math.Min(1,(.05f-t)*240);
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
        return Loop(samples,Rate);
    }

    static byte[] Loop(float[] samples,int length)
    {
        int blend=samples.Length-length;
        for(int i=0;i<blend;i++)
        {
            float t=(float)i/blend;
            samples[i]=samples[length+i]*(1-t)+samples[i]*t;
        }
        return Pcm(samples[..length]);
    }
}

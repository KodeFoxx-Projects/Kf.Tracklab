using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class TrackAudio
{
    // Measure the real submix after the final limiter. Drive the same service
    // clock as the race from mixer samples, independent of render cadence.
    internal async Task VerifyIncidentMix(Func<string,string> probePath)
    {
        int bus=AudioServer.GetBusIndex(ProgramBus), slot=AudioServer.GetBusEffectCount(bus);
        int rate=(int)AudioServer.GetMixRate();
        using var capture=new AudioEffectCapture { BufferLength=2 };
        AudioServer.AddBusEffect(bus,capture);
        int checks=0;
        var frames=new List<Vector2>();
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException("Incident mix · "+message);
        }
        try
        {
            Mix(.72f,.7f,1,.92f,.5f);
            foreach(var type in new[]{CarClass.Formula,CarClass.ClioCup,CarClass.GT,CarClass.Truck})
            foreach(int rain in new[]{0,1})
            foreach(int speed in new[]{1,8})
            {
                Start(type);
                Check(!pitAir.Playing,"pit air outside service");
                crowd.VolumeLinear=.12f;
                FollowRain(rain,0,2);
                Check((roofRain!.VolumeLinear>.05f)==(rain==1),"rain response");
                float duration=PitService.RoutineSeconds(type);
                FollowPitAudio(duration,duration,0,false);
                if(speed==1) Transmit("pithold",0,false);
                var service=await Measure(duration/speed,(time,dt)=>{
                    FollowMotor(1,.17f,0,1,0,dt);
                    FollowPitAudio(duration,Math.Max(.0001f,duration-time*speed),0,false);
                    MixVoice(dt);
                });
                Check(pitAir.Playing,"pit ambience cut short");
                FollowPitAudio(duration,0,1,false);
                Check(!pitClock.Servicing && !pitAir.Playing && !pitPlayers[0].Playing && !pitPlayers[2].Playing,
                    "tools or pit air on release");
                if(type is CarClass.Formula or CarClass.ClioCup && speed==1 && rain==0)
                    SaveListeningCopy(probePath($"Builds/{type}-service.wav"),frames,rate,fadeEdges:true);
                Transmit("pitgo",0,false);
                var go=await Measure(.45f,(_,dt)=>MixVoice(dt));
                Check(RadioGain<.75f,"radio priority");
                StopVoice();
                CutEngine();
                Check(!low.Playing && !high.Playing && !exhaust.Playing && !intake.Playing &&
                    !shift.Playing && !bark.Playing && !overrun.Playing,"engine cut");
                var wheel=rain==1?WheelDamage.Detached:WheelDamage.Intact;
                var material=type switch {
                    CarClass.Formula=>rain==0?BarrierMaterial.Concrete:BarrierMaterial.SteelRail,
                    CarClass.GT=>rain==0?BarrierMaterial.BeltedTyres:BarrierMaterial.Modular,
                    _=>rain==0?BarrierMaterial.SteelFoam:BarrierMaterial.PitEnd
                };
                Impact(true,32,wheel,material);
                var hit=await Measure(.36f);
                Silence(true);
                Check(impact.StreamPaused && fragments!.StreamPaused && roofRain.StreamPaused,"pause");
                await Measure(.16f);
                var quiet=await Measure(.14f);
                Check(quiet.rms < -60,"pause leaked sound");
                CancelOneShots();
                Silence(false);
                Check(!impact.Playing && !fragments!.Playing,"stale hit on unmute");
                Impact(true,32,wheel,material);
                var replay=await Measure(.36f);
                Check(service.rms > -55 && go.rms > -55 && hit.rms > -40 && replay.rms > -40 &&
                    Math.Abs(hit.rms-replay.rms)<4,"missing or inconsistent sound");
                GD.Print(FormattableString.Invariant($"Incident mix · {type} {material} rain={rain} {speed}x · dBFS RMS service={service.rms:F2} go={go.rms:F2} hit={hit.rms:F2} replay={replay.rms:F2} paused={quiet.rms:F2} peak={Math.Max(Math.Max(service.peak,go.peak),Math.Max(hit.peak,replay.peak)):F2}"));
                checks++;
                CancelOneShots();
            }
            Check(capture.GetDiscardedFrames()==0,"capture overrun");
            GD.Print($"Incident mix passed · {checks} services, releases, impacts and replay cues");
        }
        finally
        {
            Stop();
            AudioServer.RemoveBusEffect(bus,slot);
        }

        async Task<(double rms,double peak)> Measure(float seconds,Action<float,float>? update=null)
        {
            frames.Clear();
            capture.ClearBuffer();
            ulong start=Time.GetTicksMsec();
            while(frames.Count<rate*seconds)
            {
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                Check(Time.GetTicksMsec()-start<seconds*2000+3000,"inactive mixer");
                int count=capture.GetFramesAvailable();
                if(count==0) continue;
                frames.AddRange(capture.GetBuffer(count));
                update?.Invoke(Math.Min(seconds,frames.Count/(float)rate),count/(float)rate);
            }
            double energy=0,peak=0;
            foreach(var pair in frames)
            {
                energy+=pair.LengthSquared();
                peak=Math.Max(peak,Math.Max(Math.Abs(pair.X),Math.Abs(pair.Y)));
            }
            Check(double.IsFinite(energy) && peak<.86,"clipping or invalid sample");
            return (10*Math.Log10(Math.Max(1e-12,energy/(frames.Count*2))),20*Math.Log10(Math.Max(1e-6,peak)));
        }
    }

    internal void VerifyPitAudio()
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Pit audio · "+detail);
        }
        var clock=new PitClock();
        int stops=0;
        foreach(var type in Enum.GetValues<CarClass>())
        foreach(float extra in new[]{0f,8f})
        foreach(float frame in new[]{1f/60,8f/60,.8f})
        {
            float scale=PitService.RoutineSeconds(type)/4;
            float duration=4+extra/scale;
            var heard=PitCue.None;
            for(float t=0;t<duration;t+=frame/scale)
            {
                var due=clock.Advance(duration,duration-t,stops);
                Check((heard&due)==0,"repeated cue");
                heard|=due;
                Check(clock.Advance(duration,duration-t,stops)==PitCue.None,"paused clock");
                Check(heard.HasFlag(PitCue.Undo)==(duration-(duration-t)>=.72f) &&
                    heard.HasFlag(PitCue.SetDown)==(duration-(duration-t)>=1.53f) &&
                    heard.HasFlag(PitCue.Latch)==(duration-(duration-t)>=2.15f) &&
                    heard.HasFlag(PitCue.Tighten)==(duration-(duration-t)>=2.38f) &&
                    heard.HasFlag(PitCue.Drop)==(duration-t<=.48f),"mistimed service");
            }
            var release=clock.Advance(duration,0,++stops);
            Check((heard&release)==0 && (heard|release)==
                (PitCue.Undo|PitCue.SetDown|PitCue.Latch|PitCue.Tighten|PitCue.Drop),"release across a large step");
        }
        Check(clock.Advance(4,1.4f,stops,muted:true)==PitCue.None && clock.Advance(4,.9f,stops)==PitCue.None,
            "no catch-up after unmute");
        Check(clock.Advance(4,0,stops)==PitCue.None,"cancel without a drop");
        Check(clock.Advance(4,3,stops)==PitCue.Undo,"restart after cancel");
        PreparePitAudio();
        PrepareTrackRecordings();
        Check(pitAir.Bus==EffectsBus && pitAir.Stream is AudioStreamWav {LoopMode:AudioStreamWav.LoopModeEnum.Forward},
            "pit ambience uses the radio-ducked effects mix");
        model=CarClass.ClioCup;
        FollowPitAudio(10,8,0,false);
        Check(pitAir.Playing && pitPlayers[0].Playing,"release gun over pit ambience");
        float loaded=pitAir.VolumeLinear;
        FollowPitAudio(10,6,0,false);
        Check(pitPlayers[4].Playing && !pitPlayers[1].Playing && pitAir.VolumeLinear>0 && pitAir.VolumeLinear<loaded,
            "old wheel down before new rim seats");
        Silence(true);
        Check(pitAir.StreamPaused && pitPlayers[4].StreamPaused,"pit tools pause with service");
        Silence(false);
        FollowPitAudio(10,4,0,false);
        Check(pitPlayers[1].Playing && pitPlayers[2].Playing && pitPlayers[2].PitchScale>pitPlayers[0].PitchScale,
            "incoming rim and tightening gun");
        FollowPitAudio(10,0,0,false);
        Check(!pitAir.Playing && !pitPlayers[3].Playing,"cancel stops pit ambience without a release");
        model=CarClass.Formula;
        FollowPitAudio(3.2f,1,0,false);
        Check(pitPlayers[2].Playing && !pitPlayers[0].Playing,"tightening supersedes release gun");
        FollowPitAudio(3.2f,0,1,false);
        Check(!pitPlayers[2].Playing && pitPlayers[3].Playing,"only drop survives release");
        CancelPitAudio();
        FollowPitAudio(3.2f,1,1,true);
        Check(!pitAir.Playing,"muted pit ambience");
        FollowPitAudio(3.2f,.7f,1,false);
        Check(pitAir.Playing,"continuous ambience resumes after mute");
        foreach(var player in pitPlayers) Check(!player.Playing,"muted start stays silent");
        CancelPitAudio();
        Check(roofRain?.Stream is AudioStreamWav {LoopMode:AudioStreamWav.LoopModeEnum.Forward,LoopEnd:384000},
            "eight second rain bed");
        foreach(var recording in new[]{sheetMetal,iron,dampedPanel,(AudioStreamWav)roofRain!.Stream,
            (AudioStreamWav)pitPlayers[0].Stream,(AudioStreamWav)pitPlayers[2].Stream})
        {
            Check(recording.Format==AudioStreamWav.FormatEnum.Format16Bits && recording.MixRate==48000 &&
                !recording.Stereo,"uncompressed mono effect");
            var data=recording.Data;
            int peak=0;
            for(int i=0;i<data.Length;i+=2)
                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(data,i)));
            Check(peak is >7000 and <32000,"missing or clipped recording");
        }
        Impact(true,25);
        Check(fragments!.Stream==sheetMetal,"body panel strike");
        Impact(true,35,WheelDamage.Detached);
        Check(fragments.Stream==iron,"wheel strike");
        CancelOneShots();
        Check(!fragments.Playing,"mute clears debris");
        foreach(var player in pitPlayers)
        {
            Check(player.Bus==EffectsBus && player.Stream is AudioStreamWav {LoopMode:AudioStreamWav.LoopModeEnum.Disabled},
                "non-looping effects channel");
            var pcm=((AudioStreamWav)player.Stream).Data;
            int peak=0;
            for(int i=0;i<pcm.Length;i+=2)
                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(pcm,i)));
            Check(peak is >7000 and <32000,"missing or clipped transient");
        }
        GD.Print($"Pit audio passed · {stops} stops, five one-shots, pit ambience, pause, mute, cancel and retry");
    }

    // --smoke --engine-probe isolates the motor fader. Measure after the
    // broadcast bus limiter, including both recorded and generated voices.
    internal async Task VerifyEngines(Func<string,string> probePath)
    {
        VerifyPitAudio();
        int bus=AudioServer.GetBusIndex(RaceBus);
        int slot=AudioServer.GetBusEffectCount(bus);
        float rate=AudioServer.GetMixRate();
        var playback=new List<Vector2>();
        var loops=new Dictionary<CarClass,(WeakReference Idle,WeakReference Drive)>();
        using var capture=new AudioEffectCapture { BufferLength=2 };
        AudioServer.AddBusEffect(bus,capture);
        try
        {
            Mix(1,0,0,0,0);
            foreach(var type in Enum.GetValues<CarClass>())
            {
                Start(type);
                loops.Add(type,(new(low.Stream),new(high.Stream)));
                playback.Clear();
                int upshift=Math.Min(4,Vehicle.For(type).Gears);
                var steady=await Measure("cruise",.2f,upshift-1,.84f);
                var loaded=await Measure("loaded",1,upshift-1,.84f);
                await Measure("shift",1,upshift,.63f,true);
                await Measure("lift",0,upshift,.63f);
                if(loaded.rms<steady.rms*1.25 || loaded.bass<steady.bass*1.2 || loaded.edge<steady.edge*1.1)
                    throw new InvalidOperationException($"{type} engine lacks contrast at matched rpm");
                string path=probePath($"Builds/Engine-{type}.wav");
                SaveListeningCopy(path,playback,(int)rate,fadeEdges:true);
                GD.Print($"Engine listening copy {path}");
                Mix(0,0,0,0,0);
                await Measure("muted",1,upshift,.84f);
                Mix(1,0,0,0,0);
            }
            // Only the isolated probe forces collection. Revisit each pairing
            // after the players have switched away from earlier classes.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            foreach(var (type,pair) in loops)
            {
                Start(type);
                if(!ReferenceEquals(pair.Idle.Target,low.Stream) || !ReferenceEquals(pair.Drive.Target,high.Stream) ||
                    !IsInstanceValid(low.Stream) || !IsInstanceValid(high.Stream))
                    throw new InvalidOperationException($"Engine loop lifetime changed for {type}");
            }
            if(!ReferenceEquals(loops[CarClass.Truck].Idle.Target,LoadClip("diesel_truck_idle_loop")) ||
                recordedLoops.Count!=7)
                throw new InvalidOperationException("Recovery and engine audio must share seven recorded loops");
            foreach(var cup in new[]{CarClass.ClioCup,CarClass.M2CS,CarClass.FunCup})
                if(!ReferenceEquals(loops[cup].Idle.Target,loops[CarClass.Formula].Idle.Target) ||
                    !ReferenceEquals(loops[cup].Drive.Target,loops[CarClass.GT].Drive.Target))
                    throw new InvalidOperationException($"{cup} should reuse the existing sport and rev recordings");
            GD.Print($"Engine loop reuse passed · {loops.Count} classes and one shared recovery idle");
            GD.Print("Engine audio probe passed");
        }
        finally
        {
            Stop();
            AudioServer.RemoveBusEffect(bus,slot);
        }

        async Task<(double rms,double bass,double edge)> Measure(string state,float throttle,int next,float rpm,bool transient=false)
        {
            ulong start=Time.GetTicksMsec(),last=start;
            bool measuring=transient, muted=state=="muted";
            capture.ClearBuffer();
            while(!measuring || capture.GetFramesAvailable()<rate*.42f)
            {
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                ulong now=Time.GetTicksMsec();
                if(now-start>4000) throw new InvalidOperationException("Engine probe needs an active audio mixer");
                if(now==last) continue;
                FollowMotor(next,rpm,throttle,0,35,(now-last)*.001f);
                last=now;
                if(!measuring && now-start>380)
                {
                    if(!muted) playback.AddRange(capture.GetBuffer(capture.GetFramesAvailable()));
                    else capture.ClearBuffer();
                    measuring=true;
                }
            }
            int n=capture.GetFramesAvailable();
            double energy=0,bass=0,edge=0,peak=0,low=0,mid=0;
            double a=1-Math.Exp(-Math.Tau*125/rate), b=1-Math.Exp(-Math.Tau*900/rate);
            var frames=capture.GetBuffer(n);
            if(!muted) playback.AddRange(frames);
            foreach(var pair in frames)
            {
                double x=(pair.X+pair.Y)*.5;
                low+=a*(x-low);
                mid+=b*(x-mid);
                energy+=x*x;
                bass+=low*low;
                edge+=(x-mid)*(x-mid);
                peak=Math.Max(peak,Math.Max(Math.Abs(pair.X),Math.Abs(pair.Y)));
            }
            double Db(double power)=>10*Math.Log10(power/n+1e-12);
            GD.Print($"{model} {state} RMS {Db(energy):F1}, bass {Db(bass):F1}, edge {Db(edge):F1} dBFS, peak {peak:F3}");
            if(!double.IsFinite(energy) || peak>.86 || (muted?Db(energy)>-75:Db(energy)<-38))
                throw new InvalidOperationException($"{model} {state} outside expected level");
            return (Math.Sqrt(energy/n),Math.Sqrt(bass/n),Math.Sqrt(edge/n));
        }
    }

    // Keep the gain and transitions from the same mixer run as the
    // measurements so listening comparisons preserve class differences.
    internal static void SaveListeningCopy(string path,List<Vector2> playback,int rate,bool fadeEdges=false)
    {
        var pcm=new byte[playback.Count*4];
        int cursor=0;
        void Append(float sample)
        {
            short value=(short)Math.Round(Math.Clamp(sample,-1,1)*32767);
            pcm[cursor++]=(byte)value;
            pcm[cursor++]=(byte)(value>>8);
        }
        for(int i=0;i<playback.Count;i++)
        {
            float fade=fadeEdges?Math.Min(1,Math.Min(i,playback.Count-1-i)/(.012f*rate)):1;
            Append(playback[i].X*fade);
            Append(playback[i].Y*fade);
        }
        using var wav=new AudioStreamWav { Data=pcm,MixRate=rate,Stereo=true,Format=AudioStreamWav.FormatEnum.Format16Bits };
        if(wav.SaveToWav(path)!=Error.Ok) throw new InvalidOperationException("Failed to save "+path);
    }
}

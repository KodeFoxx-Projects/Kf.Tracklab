using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task WaitForSpeech()
    {
        ulong deadline=Time.GetTicksMsec()+1500;
        while(!sound.SpeechPlaying && sound.SpeechBusy && Time.GetTicksMsec()<deadline)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if(!sound.SpeechPlaying) throw new InvalidOperationException("Radio player did not start · "+activeCue);
    }

    // --smoke --radio-stint-probe. Capture the game's master output, never a
    // microphone. A second tap measures speech on its way into the same mix.
    // Time-skip only the silent setup. Leave real-time driving and radio
    // playback running through _Process for every recorded exchange.
    async Task VerifyRadioStints()
    {
        if(!isolated) throw new InvalidOperationException("Run the radio probe in an isolated profile");
        const string busName="TrackLab voice";
        int bus=AudioServer.GetBusIndex(busName),rate=(int)AudioServer.GetMixRate();
        if(bus<1 || rate<16000) throw new InvalidOperationException("Need the game audio mixer for the radio probe");
        int masterSlot=AudioServer.GetBusEffectCount(0), voiceSlot=AudioServer.GetBusEffectCount(bus);
        using var master=new AudioEffectCapture { BufferLength=6 };
        using var radio=new AudioEffectCapture { BufferLength=6 };
        string directory=ProbePath(".tools/radio-stint");
        Directory.CreateDirectory(directory);
        var spoken=new HashSet<int>();
        var mix=new List<Vector2>();
        var subtitles=new StringBuilder();
        // The reply may already be playing when Listen returns. A slow
        // console write here adds mixer frames while the caption clock stalls.
        var report=new List<string>();
        int number=0;
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException($"Radio stint · {carClass} · {activeCue} · {label}");
        }
        void Prepare(CarClass car,int driver,int engineer,bool fullCircuit=false)
        {
            muted=autopilot=teamVoice=mechanicalTrouble=true;
            captionMode=2;
            carClass=car;
            program=RunPlan.Push;
            femaleDriver=driver>=2; alternateDriverVoice=driver%2==1;
            SelectEngineer(engineer);
            if(fullCircuit) StartSession();
            else if(car==CarClass.Formula)
            {
                selected=Enumerable.Range(0,track.Points.Count).First(k=>CornerPractice.CanStart(layout,k));
                StartCornerPractice();
            }
            else
            {
                StartSession();
                multiplier=2;
                bool Ready()=>car==CarClass.GT ? race.WarmingTyres :
                    race.SectorStatus!=SplitStatus.Empty && race.Speed is >12 and <32 && race.Slip<.4f;
                for(int i=0;i<1800 && !Ready();i++) TickSession(.05);
                Check(Ready(),"no suitable out-lap section");
                multiplier=1;
            }
            ResetRadio();
            muted=false;
            sound.Silence(false);
            master.ClearBuffer(); radio.ClearBuffer();
            mix.Clear(); subtitles.Clear(); number=0;
        }
        static string Stamp(int frames,int rate)=>TimeSpan.FromSeconds((double)frames/rate).ToString(@"hh\:mm\:ss\,fff");
        async Task Listen(string cue,bool reply=false)
        {
            string from=reply?"DRIVER":"PIT WALL";
            float hold=radioTime;
            await WaitForSpeech();
            Check(activeCue==cue && speaker==from && radioTime>0 && transmission.Length>0 &&
                captionMode==2 && !hudHidden && sound.SpeechPlaying,"missing speech or caption for "+cue);
            string caption=transmission;
            string log=playtest!.Snapshot().Last(e=>e.Kind=="radio").Message;
            string prefix=from+" · "+(activeSection.Length>0?activeSection+" · ":"")+caption+" · ";
            Check(log.StartsWith(prefix,StringComparison.Ordinal),"caption differs from transcript");
            string take=log[prefix.Length..];
            Check(take==cue || take.StartsWith(cue+"_",StringComparison.Ordinal),"unexpected recorded take");
            int speakerIndex=reply?DriverSpeaker:EngineerSpeaker;
            spoken.Add(speakerIndex);
            // Compare the clip actually playing (including crackle and the
            // selected voice) against the keys attached to this caption.
            var player=sound.GetChildren().OfType<AudioStreamPlayer>().Single(p=>p.Bus==busName &&
                p.Playing && p.Stream is AudioStreamWav { MixRate:16000 });
            using var expected=sound.RenderSpeech(take,speakerIndex);
            Check(((AudioStreamWav)player.Stream).Data.AsSpan().SequenceEqual(expected.Data),
                "voice or take differs from the caption");
            double duration=expected.GetLength();
            Check(hold>=duration-.03 && hold<=Math.Max(1.95,duration+.1),"caption hold");
            int start=mix.Count;
            ulong deadline=Time.GetTicksMsec()+6500;
            bool picture=DisplayServer.GetName()!="headless" && (cue is "cooling" or "aerofront");
            while(activeCue==cue)
            {
                Check(Time.GetTicksMsec()<deadline && transmission==caption,"caption changed or stuck");
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                if(picture && radioTime<duration*.60 && activeCue==cue)
                {
                    picture=false;
                    using var image=GetViewport().GetTexture().GetImage();
                    Check(image.SavePng(ProbePath($"Builds/Radio-{cue}.png"))==Error.Ok,"damage HUD capture");
                }
            }
            int frames=master.GetFramesAvailable(),samples=radio.GetFramesAvailable();
            Check(frames>rate*.5 && samples>rate*.4,"mixer produced too little audio");
            Check(mix.Count+frames<rate*24,"unexpectedly long recording");
            mix.AddRange(master.GetBuffer(frames));
            var speech=radio.GetBuffer(samples);
            double rms=10*Math.Log10(speech.Average(v=>(double)v.LengthSquared())*.5+1e-12);
            double seconds=(double)frames/rate;
            Check(double.IsFinite(rms) && rms is > -43 and < -8,"radio bus silent or overloaded");
            Check(seconds>=duration-.055 && seconds<Math.Max(2,duration)+.85,
                FormattableString.Invariant($"{take} cut short or delayed (speech={duration:F3}s, mix={seconds:F3}s)"));
            subtitles.AppendLine((++number).ToString()).AppendLine(Stamp(start,rate)+" --> "+Stamp(mix.Count,rate))
                .AppendLine(from+" · "+caption).AppendLine();
            report.Add(FormattableString.Invariant($"RADIO {carClass} {RadioNames[speakerIndex]} {take} speech={duration:F2}s caption={seconds:F2}s voice={rms:F1}dBFS · {caption}"));
        }
        async Task ListenAlerts()
        {
            // A sector warning may correctly preempt the next routine
            // radio turn. Verify its live caption and audio as well.
            while(activeCue=="clearagain" || activeCue.StartsWith("double",StringComparison.Ordinal) ||
                activeCue.StartsWith("yellow",StringComparison.Ordinal))
                await Listen(activeCue);
        }
        void Save(string suffix="")
        {
            // Each stereo file starts a separate stint, so the subtitle
            // timestamps follow its mixer frames rather than simulated time.
            string file=Path.Combine(directory,carClass+suffix);
            TrackAudio.SaveListeningCopy(file+".wav",mix,rate);
            File.WriteAllText(file+".srt",subtitles.ToString());
            double peak=mix.Max(v=>Math.Max(Math.Abs(v.X),Math.Abs(v.Y)));
            Check(double.IsFinite(peak) && peak>.05,"silent master mix");
            report.Add(FormattableString.Invariant($"RADIO mix {file}.wav · {mix.Count/(double)rate:F2}s · peak {peak:F3}"));
            EndSession();
        }

        AudioServer.AddBusEffect(0,master);
        AudioServer.AddBusEffect(bus,radio);
        try
        {
            Switch(examples.Single(c=>c.Name=="Circuit Zolder").Copy());
            Prepare(CarClass.Formula,0,TrackAudio.GpSpeaker);
            SetDrill(LineChoice.LateApex);
            await Listen("lateapex");
            await Listen("tryline",true);
            // Advance just the frame clock to simulate a lagging audio
            // device. A reply waits for speech, a safety override must not.
            SetDrill(LineChoice.WideEntry);
            await WaitForSpeech();
            RadioFrame(radioTime);
            Check(activeCue=="wideentry" && radioTime>0 && sound.SpeechPlaying,"cut off a playing instruction");
            Radio("","red",priority:3);
            Check(activeCue=="red" && radioQueue.Count==0 && messagePriority==3,"safety call delayed");
            RadioFrame(radioTime+1);
            Check(ClearRadio && !sound.SpeechBusy,"stalled mixer retained expired audio");
            Save();

            Prepare(CarClass.GT,3,1);
            SampleCoaching();
            await Listen("prepare");
            await Listen("prepdriver",true);
            Radio("","heard",true);
            await WaitForSpeech();
            Check(sound.SpeechPlaying,"driver reply failed to start");
            RadioFrame(radioTime+1);
            Check(!sound.SpeechPlaying,"expired driver reply survived the mixer deadline");
            Radio("","heard",true);
            SwitchDriver();
            Check(!sound.SpeechBusy && !race.AutoDrive && radioQueue.Count==0,"driver audible after handoff");
            Save();

            // Recreate a fast TV stint followed by a confirmed screen takeover.
            // The engineer should go straight from the welfare check to dispatch.
            Prepare(CarClass.Formula,2,TrackAudio.GpSpeaker,true);
            race.AutoDrive=false;
            ScreenDriver();
            await Listen("check");
            await Listen("readback",true);
            CameraMode(Chase.Director);
            multiplier=8;
            ScreenDriver();
            Check(race.AutoDrive && multiplier==1 && ConfirmingTakeover,"AI lost control on first click");
            confirmTakeoverUntil=Time.GetTicksMsec()+1800;
            ScreenDriver();
            Check(!race.AutoDrive,"manual confirmation");
            PauseRace(true);
            AskCrash();
            ConfirmCrash();
            muted=true;
            // The red call starts 0.48 s after the flag. The car can still
            // be rotating then, before the recovery camera takes over.
            for(int i=0;i<350 && race.Flag!=TrackFlag.Red;i++) TickSession(.1);
            Check(race.Flag==TrackFlag.Red && !race.AutoDrive && !sound.SpeechPlaying,"manual impact");
            muted=false;
            master.ClearBuffer(); radio.ClearBuffer();
            ulong deadline=Time.GetTicksMsec()+3500;
            while(activeCue=="" && reel<2 && Time.GetTicksMsec()<deadline)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await Listen("red");
            Check(inRecovery && !race.AutoDrive,"manual recovery");
            await Listen(race.ImpactSpeed>=18?"impactcheck":"checkdriver");
            await Listen("flatbed");
            Save("-Handover");

            Prepare(CarClass.Truck,2,TrackAudio.GpFemaleSpeaker);
            race.AddKerbStress(2,1);
            ControlStep(race.Position);
            Check(race.KerbFailure && !race.NeedsRecovery && race.SuspensionWheel==1,"expected repairable suspension fault");
            Check(DamageRegion()=="FR SUSPENSION","kerb fault maps to right front");
            if(race.DriverRequestsHelp) await Listen("boxdamage",true);
            await Listen("damage");
            await Listen("copy",true);
            ParkCar();
            await Listen("park");
            await Listen("parkreply",true);
            Save();

            // Exercise the real barrier, panel and radio paths. Simulate the
            // approach silently, then hand the damaged car back to the AI.
            Switch(examples[0].Copy());
            selectedTyres=TyreCompound.Medium;
            Prepare(CarClass.Formula,1,TrackAudio.GpSpeaker,true);
            race.AutoDrive=false;
            for(int i=0;i<600 && race.ImpactCount==0;i++)
                race.Step(StepTime,-layout.PitSide*.5f,1,0);
            race.AutoDrive=true;
            Check(race.FrontAeroLost && !race.RearAeroLost && !race.HasTornTyre &&
                race.PitRequested && !race.NeedsRecovery && DamageRegion()=="FRONT PANEL",
                "repairable front-wing strike already called to box");
            SyncCapture();
            multiplier=8;
            ControlStep(race.Position);
            Check(multiplier==1,"repairable impact stayed accelerated");
            if(race.DriverRequestsHelp) await Listen("inspectcar",true);
            await ListenAlerts();
            await Listen("aerofront");
            Save("-Aero");

            // Use the same fixed-step glancing hit as SignalChecks. Hold
            // engine load long enough for an advisory, short of a red flag.
            Prepare(CarClass.Formula,2,TrackAudio.GpFemaleSpeaker,true);
            mechanicalTrouble=race.MechanicalTrouble=false;
            Check(race.SetFirstLapTimed(false),"cooling test out lap");
            for(int i=0;i<120*300 && race.Lap<2;i++) race.Step(StepTime,0,0,0);
            for(int i=0;i<490;i++) race.Step(StepTime,0,0,0);
            race.AutoDrive=false;
            for(int i=0;i<180 && race.ImpactCount==0;i++)
            {
                bool gas=race.LapTime<4.75f;
                for(int tick=0;tick<4 && race.ImpactCount==0;tick++)
                    race.Step(StepTime,0,gas?1:0,gas?0:.93f);
            }
            race.AutoDrive=true;
            Check(race.CoolingDamaged && race.HasTornTyre && race.Wheel(1)==WheelDamage.Torn &&
                race.PitRequested && !race.NeedsRecovery && DamageRegion()=="FR TYRE","right-front torn tyre and cooling damage");
            SyncCapture();
            ControlStep(race.Position);
            Check(activeSection=="FR · Torn","torn tyre corner in radio header");
            await Listen("damage");
            await ListenAlerts();
            await Listen("copy",true);
            ResetRadio();
            for(int i=0;i<16*120;i++) race.UpdateCooling(StepTime,1,1);
            Check(race.ThermalWarning && !race.ThermalFailure,"warning before engine failure");
            ObserveHeatWarning();
            await Listen("cooling");
            await Listen("coolcopy",true);
            Check(!radioQueue.Any(call=>call.Cue=="cooling"),"heat warning repeated during one event");
            var events=playtest!.Snapshot();
            Check(events.Count(e=>e.Kind=="heat" && e.Message.Contains("Cooling warning"))==1,
                "one coolant warning per incident in the live log");
            Check(events.Any(e=>e.Kind=="briefing" && e.Message.Contains("FRONT PANEL") && e.Message.Contains("Downforce reduced")) &&
                events.Any(e=>e.Kind=="impact" && e.Message.Contains("Front left") && e.Message.Contains("normalMps=")),
                "live log links the front-wing strike with its aero consequences");

            // Ignore the advice and deliberately overheat the engine. A tow
            // should keep the existing damage without staging a second hit.
            int strikes=race.ImpactCount;
            for(int i=0;i<30*120 && !race.ThermalFailure;i++) race.UpdateCooling(StepTime,1,1);
            Check(race.ThermalFailure && race.NeedsRecovery && DamageRegion()=="ENGINE OVERHEATED",
                "failed cooling retires the car");
            for(int i=0;i<100 && !inRecovery;i++) TickSession(.1);
            Check(inRecovery && race.Flag==TrackFlag.Red && doubleCar==null && rig!=null &&
                reel>=TruckCut && !replayedHit && race.ImpactCount==strikes && model.TornTyreCount==1,
                "direct thermal recovery keeps the original torn tyre");
            Check(activeCue=="red" && radioQueue.Select(call=>call.Cue).SequenceEqual(["parkreply","flatbed"]),
                "red flag with stop confirmation and a tow, without collision calls");
            Check(playtest.Snapshot().Any(e=>e.Kind=="recovery" && e.Message.StartsWith("Engine overheated")),
                "thermal stop logged as a recovery");
            Save("-Cooling");
            Check(spoken.Count==RadioNames.Length,"not all voice banks were heard");
            report.Add("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        }
        finally
        {
            AudioServer.RemoveBusEffect(bus,voiceSlot);
            AudioServer.RemoveBusEffect(0,masterSlot);
            if(report.Count>0) GD.Print(string.Join("\n",report));
        }
    }
}

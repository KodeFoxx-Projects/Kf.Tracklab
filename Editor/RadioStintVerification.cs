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
        string directory=ProjectSettings.GlobalizePath("res://.tools/radio-stint");
        Directory.CreateDirectory(directory);
        var spoken=new HashSet<int>();
        var mix=new List<Vector2>();
        var subtitles=new StringBuilder();
        int number=0;
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException($"Radio stint · {carClass} · {activeCue} · {label}");
        }
        void Prepare(CarClass car,int driver,int engineer)
        {
            muted=autopilot=teamVoice=mechanicalTrouble=true;
            captionMode=2;
            carClass=car;
            program=RunPlan.Push;
            femaleDriver=driver>=2; alternateDriverVoice=driver%2==1;
            femaleEngineer=engineer>=2; alternateEngineerVoice=engineer%2==1;
            if(car==CarClass.Formula)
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
            Check(activeCue==cue && speaker==from && radioTime>0 && transmission.Length>0 &&
                captionMode==2 && !hudHidden && sound.SpeechPlaying,"missing speech or caption for "+cue);
            string caption=transmission;
            string log=playtest!.Snapshot().Last(e=>e.Kind=="radio").Message;
            string prefix=from+" · "+caption+" · ";
            Check(log.StartsWith(prefix,StringComparison.Ordinal),"caption differs from transcript");
            string take=log[prefix.Length..];
            Check(take==cue || take.StartsWith(cue+"_",StringComparison.Ordinal),"unexpected recorded take");
            int speakerIndex=reply?DriverSpeaker:EngineerSpeaker;
            spoken.Add(speakerIndex);
            // Compare the clip actually playing (including crackle and the
            // selected voice) against the keys attached to this caption.
            var player=sound.GetChildren().OfType<AudioStreamPlayer>().Single(p=>p.Bus==busName &&
                p.Playing && p.Stream is AudioStreamWav { MixRate:16000 });
            using var expected=sound.RenderSpeech(take,speakerIndex>=2,speakerIndex%2==1);
            Check(((AudioStreamWav)player.Stream).Data.AsSpan().SequenceEqual(expected.Data),
                "voice or take differs from the caption");
            double duration=expected.GetLength();
            Check(radioTime>=duration-.03 && radioTime<=Math.Max(1.95,duration+.1),"caption hold");
            int start=mix.Count;
            ulong deadline=Time.GetTicksMsec()+6500;
            while(activeCue==cue)
            {
                Check(Time.GetTicksMsec()<deadline && transmission==caption,"caption changed or stuck");
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            }
            int frames=master.GetFramesAvailable(),samples=radio.GetFramesAvailable();
            Check(frames>rate*.5 && samples>rate*.4,"mixer produced too little audio");
            Check(mix.Count+frames<rate*24,"unexpectedly long recording");
            mix.AddRange(master.GetBuffer(frames));
            var speech=radio.GetBuffer(samples);
            double rms=10*Math.Log10(speech.Average(v=>(double)v.LengthSquared())*.5+1e-12);
            double seconds=(double)frames/rate;
            Check(double.IsFinite(rms) && rms is > -43 and < -8,"radio bus silent or overloaded");
            Check(seconds>=duration-.055 && seconds<Math.Max(2,duration)+.85,"line cut short or excessive delay");
            subtitles.AppendLine((++number).ToString()).AppendLine(Stamp(start,rate)+" --> "+Stamp(mix.Count,rate))
                .AppendLine(from+" · "+caption).AppendLine();
            GD.Print(FormattableString.Invariant($"RADIO {carClass} {RadioNames[speakerIndex]} {take} speech={duration:F2}s caption={seconds:F2}s voice={rms:F1}dBFS · {caption}"));
        }
        void Save()
        {
            // Each stereo file starts a separate stint, so the subtitle
            // timestamps follow its mixer frames rather than simulated time.
            var pcm=new byte[mix.Count*4];
            int cursor=0;
            void Append(float value)
            {
                short x=(short)Math.Round(Math.Clamp(value,-1,1)*32767);
                pcm[cursor++]=(byte)x; pcm[cursor++]=(byte)(x>>8);
            }
            foreach(var pair in mix) { Append(pair.X); Append(pair.Y); }
            using var wav=new AudioStreamWav { Data=pcm,MixRate=rate,Stereo=true,Format=AudioStreamWav.FormatEnum.Format16Bits };
            string file=Path.Combine(directory,carClass.ToString());
            Check(wav.SaveToWav(file+".wav")==Error.Ok,"could not save listening copy");
            File.WriteAllText(file+".srt",subtitles.ToString());
            double peak=mix.Max(v=>Math.Max(Math.Abs(v.X),Math.Abs(v.Y)));
            Check(double.IsFinite(peak) && peak>.05,"silent master mix");
            GD.Print(FormattableString.Invariant($"RADIO mix {file}.wav · {mix.Count/(double)rate:F2}s · peak {peak:F3}"));
            EndSession();
        }

        AudioServer.AddBusEffect(0,master);
        AudioServer.AddBusEffect(bus,radio);
        try
        {
            Switch(examples.Single(c=>c.Name=="Circuit Zolder").Copy());
            Prepare(CarClass.Formula,0,2);
            SetDrill(LineChoice.LateApex);
            await Listen("lateapex");
            await Listen("tryline",true);
            // Advance just the frame clock to simulate a lagging audio
            // device. A reply waits for speech, a safety override must not.
            SetDrill(LineChoice.WideEntry);
            RadioFrame(radioTime);
            Check(activeCue=="wideentry" && radioTime>0 && sound.SpeechPlaying,"cut off a playing instruction");
            Radio("","red",priority:3);
            Check(activeCue=="red" && radioQueue.Count==0 && messagePriority==3,"safety call delayed");
            RadioFrame(radioTime+1);
            Check(ClearRadio,"stalled mixer blocked the queue");
            Save();

            Prepare(CarClass.GT,3,1);
            SampleCoaching();
            await Listen("prepare");
            await Listen("prepdriver",true);
            Save();

            Prepare(CarClass.Truck,2,0);
            race.AddKerbStress(2,1);
            ControlStep(race.Position);
            Check(race.KerbFailure && !race.NeedsRecovery && race.SuspensionWheel==1,"expected repairable suspension fault");
            if(race.DriverRequestsHelp) await Listen("boxdamage",true);
            await Listen("damage");
            await Listen("copy",true);
            ParkCar();
            await Listen("park");
            await Listen("parkreply",true);
            Save();
            Check(spoken.Count==4,"not all voice banks were heard");
            GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        }
        finally
        {
            AudioServer.RemoveBusEffect(bus,voiceSlot);
            AudioServer.RemoveBusEffect(0,masterSlot);
        }
    }
}

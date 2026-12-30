using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyPitRadio()
    {
        if(!isolated) throw new InvalidOperationException("Use an isolated test profile");
        void Check(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException($"Pit radio · {carClass} · {RadioNames[EngineerSpeaker]} · {label}");
        }
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        recordTelemetry=false;
        autopilot=mechanicalTrouble=teamVoice=true;
        program=RunPlan.Push;
        int checks=0;
        void Approach(bool damaged=false)
        {
            race.AutoDrive=true;
            for(int i=0;i<120*480 && !race.ArrivingAtPit;i++)
            {
                race.Step(StepTime,0,0,0);
                if(race.Lap<1 || race.PitRequested) continue;
                if(!damaged) race.RequestPit();
                else if(race.Speed<45 && System.Math.Abs(race.LateralG)<1 && race.Slip<.4f)
                    race.AddKerbStress(3,1);
            }
            Check(race.ArrivingAtPit && (!damaged || race.Damage>0),"approach");
            ResetRadio();
            phaseBefore=race.Phase;
        }
        void Step()
        {
            var position=race.Position;
            race.Step(StepTime,0,0,0);
            runTick++;
            ControlStep(position);
            RadioFrame(StepTime/multiplier);
        }
        foreach(var type in Enum.GetValues<CarClass>())
        {
            carClass=type;
            StartSession();
            for(int voice=0;voice<RadioNames.Length;voice++)
            {
                SelectEngineer(voice);
                WarmRadio();
                int stops=race.CompletedStops;
                // Skip only the approach to the lane. From entry on, drive
                // the real control and voice handlers on every physics tick.
                Approach();
                muted=false;
                sound.Silence(false);
                var calls=new List<string>();
                string previous="";
                for(int i=0;i<120*80 && race.CompletedStops==stops;i++)
                {
                    if(voice==1 && race.ServiceRemaining>0) race.AutoDrive=false;
                    Step();
                    if(activeCue==previous) continue;
                    previous=activeCue;
                    if(!previous.StartsWith("pit",StringComparison.Ordinal)) continue;
                    calls.Add(activeCue);
                    string log=playtest!.Snapshot().Last(e=>e.Kind=="radio").Message;
                    string prefix="PIT WALL · "+transmission+" · ";
                    Check(log.StartsWith(prefix+activeCue,StringComparison.Ordinal),"wrong caption "+activeCue);
                    await WaitForSpeech();
                    var player=sound.GetChildren().OfType<AudioStreamPlayer>().Single(p=>p.Bus=="TrackLab voice" &&
                        p.Playing && p.Stream is AudioStreamWav { MixRate:16000 });
                    using var expected=sound.RenderSpeech(log[prefix.Length..],voice);
                    Check(((AudioStreamWav)player.Stream).Data.AsSpan().SequenceEqual(expected.Data) &&
                        Math.Abs(player.VolumeLinear-.63f)<.001f && radioTime>=expected.GetLength(),
                        "wrong speaker, gain or hold time "+activeCue);
                    if(activeCue=="pithold")
                    {
                        PauseRace(true);
                        var frozen=(race.ServiceRemaining,radioTime,activeCue);
                        TickSession(.1);
                        Check(frozen==(race.ServiceRemaining,radioTime,activeCue),"pause advanced service");
                        PauseRace(false);
                    }
                    Check((activeCue=="pitgo")==(race.CompletedStops>stops),"premature release");
                }
                float seconds=(runTick-serviceStartTick)/120f;
                Check(race.CompletedStops==stops+1 && Math.Abs(seconds-race.LastService.Duration)<.01f &&
                    (voice!=1 || race.Phase=="PIT BOX"),"service did not finish on time");
                Check(calls.SequenceEqual(type==CarClass.Formula?["pitentry","pithold","pitgo"]:
                    ["pitentry","pithold","pitwheels","pitwait","pitgo"]),"sequence "+string.Join(",",calls));
                Check(transmission.Contains("Go, go, go!") && radioQueue.Count==0,"distinct release");
                Radio("","red",priority:3);
                Check(activeCue=="red" && radioQueue.Count==0,"red overrides clearance");
                Check(sound.SpeechBusy && !sound.SpeechPlaying,"red must replace clearance before PCM publication");
                await WaitForSpeech();
                checks++;
            }
            var extended=race.LastService with { Duration=PitService.RoutineSeconds(type)+6,Reason=PitWork.Repair };
            Check(WorkPrompt(extended,5,type)=="pitrepair" && WorkPrompt(extended,2,type)=="pitwait" &&
                WorkPrompt(extended,0,type)=="","extended repair stages");
            GD.Print(FormattableString.Invariant($"Pit radio · {type} · {race.LastService.Duration:F1} s · {RadioNames.Length} voices"));
            EndSession();
        }
        carClass=CarClass.GT;
        StartSession();
        foreach(string variant in new[]{"cancel","repair","red","mute","fast"})
        {
            Approach(variant=="repair");
            for(int i=0;i<120*60 && race.ServiceRemaining==0;i++) Step();
            Check(race.ServiceRemaining>0 && activeCue=="pithold","service lock "+variant);
            if(variant=="cancel")
            {
                RecoverCar();
                for(int i=0;i<120*3;i++) Step();
                Check(race.CompletedStops==0 && activeCue=="" && radioQueue.Count==0,"reset cancelled service");
                continue;
            }
            CameraMode(Chase.Director);
            Check(activeCue=="pithold","camera preserves hold");
            if(variant=="mute") SoundToggle();
            if(variant=="fast") multiplier=8;
            bool repair=false;
            for(int i=0;i<120*30 && race.ServiceRemaining>0;i++)
            {
                if(variant=="red" && race.ServiceRemaining<.1f && activeCue!="red") Radio("","red",priority:3);
                Step();
                repair|=activeCue=="pitrepair";
                if(variant=="fast") Check(activeCue is not ("pitwait" or "pitwheels"),"compressed chatter");
            }
            Check(race.ServiceRemaining==0 && repair==(variant=="repair") && activeCue==(variant=="red"?"red":"pitgo"),
                "release "+variant+" · "+activeCue);
            if(variant=="mute")
            {
                SoundToggle();
                Check(!sound.SpeechBusy,"unmute resumed old release");
            }
            multiplier=1;
            ResetRadio();
            inRecovery=true;
            pitPrompt="";
            PitRadio(true);
            inRecovery=false;
            Check(activeCue=="" && radioQueue.Count==0,"recovery blocked clearance");
        }
        // Mute and restore within one frame. A completed worker result
        // must stay invalid even after the channel is audible again.
        Radio("","red",priority:3);
        Check(sound.SpeechBusy && !sound.SpeechPlaying,"missing pending safety call");
        SoundToggle(); SoundToggle();
        ulong deadline=Time.GetTicksMsec()+1500;
        while(sound.IsProcessing() && Time.GetTicksMsec()<deadline)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        Check(!muted && !sound.IsProcessing() && !sound.SpeechBusy,"stale safety call after mute");
        EndSession();
        GD.Print($"Pit radio passed · {checks} services · PCM, gain, captions, hold, repairs and release");
    }
}

using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifySurface(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Surface check · "+detail);
        }
        SetProcess(false);
        try
        {
            Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
            SetQuality(2);
            carClass=CarClass.Formula;
            PrepareRace();
            conditions=3;
            SelectRunPlan(RunPlan.Push);
            autopilot=true;
            StartSession();
            muted=true;
            sound.Silence(true);
            CameraMode(Chase.Chase);
            SetBroadcast(0);
            hudHidden=true;
            void Run(int ticks)
            {
                for(int i=0;i<ticks;i++)
                {
                    TickSession(.05);
                    UpdateWeather(.05f);
                    Check(!inRecovery && !race.NeedsRecovery,"AI control");
                }
            }
            Run(720);
            Check(rainLevel==1 && race.TrackWetness==1 && race.LocalWetness>0 &&
                lensRain?.Visible==true && lensWater>.9f && drops?.Visible==true,"rain, tyre contact and lens");
            if(DisplayServer.GetName()!="headless")
            {
                var beads=lensRain!.Multimesh;
                var streaks=drops!.Multimesh;
                Check(streaks.GetInstanceTransform(0)==Transform3D.Identity &&
                    streaks.GetInstanceTransform(streaks.InstanceCount-1)==Transform3D.Identity &&
                    beads.GetInstanceTransform2D(0)==Transform2D.Identity &&
                    beads.GetInstanceTransform2D(beads.InstanceCount-1)==Transform2D.Identity,"packed rain transforms");
            }
            await capture("Surface-Wet");
            hudHidden=false;
            PauseRace(true);
            selectedPad=3;
            usingPad=true;
            PreviewWeather(conditions);
            await frame();
            float clock=lensClock;
            var oldRun=runId;
            var oldKey=lineKey;
            var car=race;
            int changingSector=race.Sector;
            var position=race.Position;
            Run(4);
            Check(lensClock==clock && position==race.Position,"frozen rain and position");
            await capture("Surface-Weather");
            Check(PadMenuButton(JoyButton.DpadDown) && PadMenuButton(JoyButton.DpadDown) &&
                PadMenuButton(JoyButton.A),"pad forecast");
            Check(racePaused && changingWeather && clearingSky && race==car && position==race.Position &&
                weatherChoice<0 && race.Compound==TyreCompound.Wet,"keep car, tyres and position");
            Check(toast==WeatherPracticeNotice,"changing the sky explains the move to practice once");
            Check(runId.Length>0 && oldRun!=runId && lineKey!=oldKey && coach==null && ghostBest==null &&
                (await telemetry!.Runs()).Any(r=>r.Id==oldRun),"separate forecast telemetry");
            recordWriter.Finish();
            byte[] TimingSnapshot()=>System.IO.File.Exists(timingFile)?System.IO.File.ReadAllBytes(timingFile):[];
            var fixedRecords=TimingSnapshot();
            Check(mixedWeatherSector,"partial gate at forecast boundary");
            PauseRace(false);
            Run(420);
            toastTime=0;
            Check(rainLevel is >.4f and <.7f && race.TrackWetness>rainLevel,"taper");
            Check(forecastCall=="","engineer gave clearing advice");
            await capture("Surface-Clearing");
            Run(700);
            Check(rainLevel==0 && race.TrackWetness>0 && lensWater==0 && drops?.Visible==false,
                "sun after rain with water remaining");
            hudHidden=true;
            await capture("Surface-Drying");
            Run(2100);
            Check(race.TrackWetness==0 && race.LocalWetness==0 && times.Best[0]==0,
                "sun dries track without updating records");
            await capture("Surface-Sun");
            PauseRace(true);
            PreviewWeather(conditions);
            ChangeSky();
            Check(toast!=WeatherPracticeNotice,"another sky change keeps the current weather message");
            PauseRace(false);
            Run(660);
            Check(rainLevel==1 && race.TrackWetness>0 && lensWater>0 && !clearingSky,"rain replenishes surface");
            FlushTelemetry();
            var variable=(await telemetry!.Runs()).Single(r=>r.Id==runId);
            var recording=await telemetry.Load(variable);
            Check(recording.Samples.Any(p=>p.Rainfall==0 && p.LocalWater>0) &&
                recording.Laps.Length>0 && recording.Laps.All(l=>!l.Valid),"practice telemetry only");
            var first=recording.Laps[0];
            Check(first.Seconds==0 && first.Timing is {} gates &&
                first.S1==0 && gates.S1.Owner==0 &&
                (changingSector<2 || first.S2==0 && gates.S2.Owner==0) &&
                (changingSector<3 || first.S3==0 && gates.S3.Owner==0),
                "first practice lap excludes fixed-weather gates");
            EndSession();
            recordWriter.Finish();
            Check(TimingSnapshot().SequenceEqual(fixedRecords),"forecast leaves fixed records unchanged");
            var entries=playtest!.Snapshot();
            Check(entries.Any(e=>e.Kind=="lap" && e.Message.Contains("weather practice · untimed")) &&
                entries.Last(e=>e.Kind=="end").Message.EndsWith("weather practice · untimed") &&
                entries.Last(e=>e.Kind=="sector").Message.Contains("weather practice · untimed"),
                "F9 lap, end and sector labels stay untimed");
            Check(!changingWeather && rainLevel==0 && lensRain?.Visible==false && !spray.Visible,"clear on exit");
            PrepareRace();
            conditions=0;
            SelectRunPlan(RunPlan.Push);
            StartSession();
            CameraMode(Chase.Chase);
            SetBroadcast(0);
            Run(480);
            PauseRace(true);
            PreviewWeather(0);
            await frame();
            PadMenuButton(JoyButton.DpadUp);
            PadMenuButton(JoyButton.A);
            await frame();
            Check(forecastOpen,"pad opens forecast");
            var origin=(Size-new Vector2(704,512))/2;
            async Task Choose(int x,int y)
            {
                foreach(bool down in new[]{true,false})
                    _GuiInput(new InputEventMouseButton{Position=origin+new Vector2(x,y),ButtonIndex=MouseButton.Left,Pressed=down});
                await frame();
            }
            await Choose(525,86);
            await Choose(625,218);
            Check(draft.Randomise && draft.Rain==4 && draft.Sun==0 && draft.Pick(5)>=2,"all-rain forecast");
            await Choose(625,273);
            Check(draft.Sun==4 && draft.Rain==0 && draft.Pick(9)==0,"all-sun forecast");
            await Choose(399,218);
            await capture("Surface-Random");
            PadMenuButton(JoyButton.B);
            Check(!forecastOpen && !changingWeather && weatherChoice==0,"cancel leaves run unchanged");
            await frame();
            await Choose(564,40+72);
            Check(forecastOpen && !draft.Randomise,"open with mouse");
            await Choose(203,143);
            Check(draft.Duration==0,"one minute slots");
            await capture("Surface-Plan");
            await Choose(455,460);
            Check(schedule!=null && changingWeather && SecondsLeft==60 && sky==0 && nextSky==4,"timed plan");
            Run(3);
            Check(SecondsLeft==60 && slotTicks==7200 && race.Sunlight==1,"paused sunshine keeps the dry sky");
            PauseRace(false);
            Run(3);
            Check(race.Sunlight==1 && SkyLabel=="Sunshine" && race.TrackWetness==0,
                "first surface update stays clear after resuming");
            Run(1147);
            Check(slot==1 && forecastReported && trackTempC>34 && race.Rainfall==0 &&
                race.NextCompound==TyreCompound.Medium,"forecast alone keeps the dry set");
            Run(850);
            Check(slot==2 && race.Rainfall==1 && race.TrackWetness>.4f && rainLevel==1 &&
                race.Compound==TyreCompound.Medium && lensRain?.Visible==true,"rain from dry, preserve slicks");
            Run(280);
            Check(TyreAdvice()=="boxwet" && !race.PitRequested && race.NextCompound==TyreCompound.Wet &&
                model.Compound==TyreCompound.Medium,"queue wets without forcing service");
            toastTime=0;
            await capture("Surface-Storm");
            TogglePitPanel();
            await frame();
            await capture("Surface-Auto");
            // Pin the currently mounted set with the keyboard, then cancel
            // that override on the pad. Neither action fits anything yet.
            void KeyPress(Key key)=>_Input(new InputEventKey{Keycode=key,Pressed=true});
            var medium=Size/2+new Vector2(-48,-121);
            for(int i=0;i<targets.Count && (!keyboardFocus || !padArea.HasPoint(medium));i++) KeyPress(Key.Tab);
            Check(keyboardFocus && padArea.HasPoint(medium),"keyboard reaches Medium");
            KeyPress(Key.Enter);
            await frame();
            Check(race.ManualStopTyres && race.NextCompound==TyreCompound.Medium,"manual dry override");
            await capture("Surface-Manual");
            PadMenuButton(JoyButton.DpadLeft);
            PadMenuButton(JoyButton.DpadLeft);
            PadMenuButton(JoyButton.A);
            await frame();
            Check(!race.ManualStopTyres && race.NextCompound==TyreCompound.Wet &&
                model.Compound==race.Compound && race.Compound==TyreCompound.Medium,"pad restores Auto");
            TogglePitPanel();
            Run(240);
            Check(tyreAdvice=="boxwet" && !race.PitRequested,"engineer issued the wet-tyre call");
            Check(slot==3 && race.Rainfall<1 && sky==0 && race.Sunlight is >0 and <1,
                "new clearing slot restores sunlight gradually");
            // Keep the storm over the circuit for the whole approach.
            schedule=new Forecast { Slots=[4,4,4] };
            nextSky=4;
            NextWeatherSlot();
            Box();
            for(int i=0;i<5000 && race.Phase!="SERVICE";i++) Run(1);
            Check(race.Phase=="SERVICE" && race.LastService.NewSet==TyreCompound.Wet &&
                race.Compound==TyreCompound.Medium && model.Compound==race.Compound,"wet service locked");
            for(int i=0;i<300 && race.Phase=="SERVICE";i++) Run(1);
            Check(race.Phase=="OUT LAP" && race.Compound==TyreCompound.Wet && model.Compound==race.Compound,
                "release updates the car and simulation together");
            GD.Print("Wet stop passed · keyboard override, pad Auto, mounted Medium to Wet on release");
            EndSession();
            GD.Print("Surface probe passed · wet, paused, clearing, sunny, rain returns and timing isolation");
        }
        finally { SetProcess(true); }
    }
}

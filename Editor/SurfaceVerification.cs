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
            if(!isolated) throw new InvalidOperationException("Surface checks require an isolated profile");
            var args=OS.GetCmdlineUserArgs();
            bool low=args.Contains("--low-power");
            if(low) SetPowerProfile(true);
            else SetQuality(2);
            var window=GetWindow();
            bool render=DisplayServer.GetName()!="headless";
            await frame();
            Check(!low || quality==0 && renderLimit==720 && economyScenery && !useShadows && !useFlares &&
                !useFocus && (!render || window.Msaa3D==Viewport.Msaa.Disabled &&
                Mathf.IsEqualApprox(window.Scaling3DScale,SceneScale(window.Size))),"low power controls");
            GD.Print($"Surface settings renderer={RenderingServer.GetCurrentRenderingMethod()} lowPower={low} window={window.Size} scale={window.Scaling3DScale:F3} msaa={window.Msaa3D}");
            if(args.Contains("--wet-cycle"))
            {
                await VerifyRainLaps(frame,capture,low,args.Contains("--wet-profile"));
                return;
            }
            Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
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
            // Use the rendered tyre row so a new pit-wall column cannot shift these probes to another compound.
            Vector2 TyreSlot(int index)=>targets.Where(t=>Math.Abs(t.Area.GetCenter().Y-(Size.Y/2-121))<.5f)
                .OrderBy(t=>t.Area.Position.X).ElementAt(index).Area.GetCenter();
            KeyPress(Key.P);
            await frame();
            Check(race.Phase=="PIT BOX" && !race.PitRequested && pitPanel && racePaused &&
                keyboardFocus && padArea.HasPoint(TyreSlot(4)),"pit key focuses fitted Wet in box");
            KeyPress(Key.Left); KeyPress(Key.Enter);
            Check(race.Compound==TyreCompound.Intermediate && race.Compound==model.Compound,"fit now from keyboard");
            await frame();
            KeyPress(Key.Right); KeyPress(Key.Enter);
            Check(race.Compound==TyreCompound.Wet && race.Compound==model.Compound,"restore the starting set");
            KeyPress(Key.E);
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
                (lensRain?.Visible==true)==!low && lensWater>.9f && drops?.Visible==true,"rain, tyre contact and lens");
            if(render)
            {
                var streaks=drops!.Multimesh;
                Check(streaks.GetInstanceTransform(0)==Transform3D.Identity &&
                    streaks.GetInstanceTransform(streaks.InstanceCount-1)==Transform3D.Identity,"packed rain transforms");
                if(!low)
                {
                    var beads=lensRain!.Multimesh;
                    Check(beads.GetInstanceTransform2D(0)==Transform2D.Identity &&
                        beads.GetInstanceTransform2D(beads.InstanceCount-1)==Transform2D.Identity,"packed lens beads");
                }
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
            Check(!changingWeather && rainLevel==0 && lensRain?.Visible!=true && !spray.Visible,"clear on exit");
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
                race.Compound==TyreCompound.Medium && (lensRain?.Visible==true)==!low && drops?.Visible==true,
                "rain from dry, preserve slicks");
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
            var medium=TyreSlot(2);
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
            KeyPress(Key.P);
            Check(race.PitRequested && !racePaused && race.AutoDrive,"first box call keeps driving");
            KeyPress(Key.P);
            await frame();
            var auto=TyreSlot(0);
            Check(pitPanel && racePaused && keyboardFocus && padArea.HasPoint(auto),"repeat pit key focuses Auto");
            KeyPress(Key.E);
            for(int i=0;i<5000 && race.Surface!=Surface.Pit;i++) Run(1);
            Check(race.Surface==Surface.Pit && race.Phase=="IN LAP","entered pit lane before service");
            controlsTime=0;
            await frame();
            var pick=new Vector2(Size.X/2-7,82);
            Check(Hit(pick)?.Click==PitAction,"pit tyre action stays visible when controls fade");
            await capture("Surface-ChooseTyres");
            foreach(bool down in new[]{true,false})
                _GuiInput(new InputEventMouseButton{Position=pick,ButtonIndex=MouseButton.Left,Pressed=down});
            Check(pitPanel && racePaused,"pointer opens tyre choice on approach");
            TogglePitPanel();
            await frame();
            void Pad(JoyButton button)=>Check(HandlePad(new InputEventJoypadButton{
                Device=selectedPad,Pressed=true,ButtonIndex=button}),"mapped pit control");
            Pad(padButtons[1]);
            await frame();
            Check(pitPanel && racePaused && padArea.HasPoint(auto),"mapped request reaches tyres");
            await capture("Surface-PitFocus");
            Pad(JoyButton.DpadRight); Pad(JoyButton.A);
            await frame();
            Check(race.ManualStopTyres && race.NextCompound==TyreCompound.Soft &&
                race.Compound==TyreCompound.Medium,"queue a preferred set in the pit lane");
            Pad(JoyButton.DpadLeft); Pad(JoyButton.A);
            Check(!race.ManualStopTyres && race.NextCompound==TyreCompound.Wet,"back to Auto in the lane");
            TogglePitPanel();
            for(int i=0;i<5000 && !race.ArrivingAtPit;i++) Run(1);
            for(int i=0;i<5000 && System.Numerics.Vector2.Distance(race.Position,race.Bay.Position)>65;i++) Run(1);
            var waiting=model.GetNode<Node3D>("PitCrew");
            var bay=waiting.GlobalPosition;
            Run(3);
            Check(waiting.IsVisibleInTree() && race.ArrivingAtPit &&
                waiting.GlobalPosition.DistanceTo(bay)<.005f,"team stays at bay during approach");
            for(int i=0;i<5000 && race.Phase!="SERVICE";i++) Run(1);
            KeyPress(Key.P);
            Check(!racePaused && !pitPanel,"service remains locked");
            Check(race.Phase=="SERVICE" && race.LastService.NewSet==TyreCompound.Wet &&
                race.Compound==TyreCompound.Medium && model.Compound==race.Compound,"wet service locked");
            var crew=model.GetNode<Node3D>("PitCrew");
            var spare=crew.GetNode<MeshInstance3D>("Incoming0");
            Check(crew.IsVisibleInTree(),"pit team appears on service lock");
            float scale=PitService.RoutineSeconds(carClass)/4;
            for(int i=0;i<100 && race.ServiceRemaining>race.LastService.Duration-1.55f*scale;i++) Run(1);
            var hold=(race.ServiceRemaining,spare.GlobalTransform,model.Transform);
            PauseRace(true);
            TickSession(.05);
            await capture("Surface-Exchange");
            Check(hold==(race.ServiceRemaining,spare.GlobalTransform,model.Transform) &&
                model.GetNode<MeshInstance3D>("FrontLeftWheel").Layers==0,"paused with wheel removed");
            PauseRace(false);
            multiplier=8;
            Run(3);
            Check(race.ServiceRemaining>0 && spare.GlobalPosition.DistanceTo(
                model.GetNode<MeshInstance3D>("FrontLeftWheel").GlobalPosition)<.001f,"8x seats the replacement");
            for(int i=0;i<300 && race.Phase=="SERVICE";i++) Run(1);
            Check(crew.IsVisibleInTree() && model.GetNode<MeshInstance3D>("FrontLeftWheel").Layers!=0 &&
                race.Phase=="OUT LAP" && race.Compound==TyreCompound.Wet && model.Compound==race.Compound,
                "release keeps the team visible and updates the car and simulation together");
            GD.Print("Wet stop passed · keyboard override, pad Auto, mounted Medium to Wet on release");
            EndSession();
            GD.Print("Surface probe passed · wet, paused, clearing, sunny, rain returns and timing isolation");
        }
        finally { SetProcess(true); }
    }

    // --surface-probe --wet-cycle [--low-power] [--wet-profile]. Match
    // RainLapChecks at 45 m beyond the stripe, including the no-car reservoir.
    async Task VerifyRainLaps(Func<Task> frame,Func<string,Task> capture,bool low,bool profile)
    {
        bool render=DisplayServer.GetName()!="headless";
        if(profile && !render) throw new InvalidOperationException("Wet frame sampling requires a renderer");
        var window=GetWindow();
        var output=window.Size;
        bool moving=render && OS.GetCmdlineUserArgs().Contains("--wet-motion");
        showFps=mechanicalTrouble=false;
        fpsText.Hide();
        carClass=CarClass.GT;
        muted=true;
        const float dt=1f/120;
        foreach(var (id,course) in new[]{("Spa",examples.Single(c=>c.Name=="Spa-Francorchamps")),
            ("Zolder",examples.Single(c=>c.Name=="Circuit Zolder")),("Antwerp",city[0])})
        {
            void Check(bool valid,string why)
            {
                if(!valid) throw new InvalidOperationException($"Wet cycle {id} · {why}");
            }
            Switch(course.Copy());
            PrepareRace();
            conditions=0;
            program=RunPlan.LongRun;
            selectedTyres=TyreCompound.Wet;
            autopilot=false;
            StartSession();
            CancelCircuitFlyover();
            sound.Silence(true);
            BeginVariableWeather();
            SetBroadcast(0);
            SetCinematicFocus(0,0,0);
            hudHidden=true;
            controlsTime=0;
            CameraMode(Chase.Chase);
            route.Hide();
            Check(race.TrackWetness==0 && race.Compound==TyreCompound.Wet,"dry start on wets");
            float half=track.Width*.5f,d=layout.StartDistance+45,offset=0,clearing=0;
            var control=new WetTrack(track,layout,0);
            var lowSpot=layout.Road.MinBy(s=>s.Height);
            int crossings=0,motionFrames=0;
            bool approach=false;
            Vector3 Road(float distance,float height)
            {
                var s=TrackEquipment.At(layout.Road,d+distance);
                return World(s.Position,s.Height+height);
            }
            ulong SubmitRoad()
            {
                world.UpdateTrackWater(race,true);
                SetRainIntensity(race.Rainfall);
                UpdateVehicle(0);
                camera.SetPerspective(42,.2f,4000);
                camera.LookAtFromPosition(Road(-17,2.4f),Road(9,.4f));
                UpdateWeather(1/30f);
                ulong submitted=Time.GetTicksUsec();
                Check((drops?.Visible==true)==(race.Rainfall>0) &&
                    (lensRain?.Visible==true)==(!low && race.Rainfall>0),"sky and lens separation");
                return submitted;
            }
            async Task ProfileRoad(string label)
            {
                await frame();
                // Latch interruptions even if the original focus and size return
                // between draws. Include the first submission, exclude readback.
                bool lost=!focused || !window.HasFocus(),resized=window.Size!=output;
                void LoseFocus()=>lost=true;
                void Resize()=>resized=true;
                window.FocusExited+=LoseFocus;
                window.SizeChanged+=Resize;
                try
                {
                    var samples=new ulong[40];
                    ulong start=Time.GetTicksUsec();
                    ulong submitted=SubmitRoad();
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    ulong first=Time.GetTicksUsec(),previous=first;
                    lost|=!focused;
                    for(int i=0;i<samples.Length;i++)
                    {
                        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                        ulong now=Time.GetTicksUsec();
                        lost|=!focused;
                        samples[i]=now-previous;
                        previous=now;
                    }
                    lost|=!window.HasFocus();
                    resized|=window.Size!=output;
                    bool valid=!lost && !resized;
                    Array.Sort(samples);
                    ulong Count(RenderingServer.RenderingInfo key)=>RenderingServer.GetRenderingInfo(key);
                    GD.Print($"WetCost {label} focused={valid} submitMs={(submitted-start)/1000f:F2} firstMs={(first-start)/1000f:F2} p95Ms={samples[37]/1000f:F2} draws={Count(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} video={Count(RenderingServer.RenderingInfo.VideoMemUsed)} focusLost={lost} resized={resized}");
                    Check(valid,$"{label} interrupted · focusLost={lost} resized={resized} expected={output} final={window.Size}");
                }
                finally
                {
                    window.FocusExited-=LoseFocus;
                    window.SizeChanged-=Resize;
                }
            }
            async Task Stage(string stage)
            {
                var label=$"Wet-{id}-{stage}";
                showingLineup=true;
                if(profile) await ProfileRoad(label);
                else SubmitRoad();
                await capture(label+"-Road");
                if(stage=="Repeat" && OS.GetCmdlineUserArgs().Contains("--wet-lamps"))
                {
                    camera.LookAtFromPosition(model.GlobalTransform*new Vector3(0,1.35f,9),
                        model.GlobalTransform*new Vector3(0,.35f,0));
                    model.Animate(0,0,true);
                    Check(world.RoadLights(model)==4,"wet headlights and brakes");
                    await capture(label+"-Brake");
                    world.RoadLights(null);
                    await capture(label+"-Control");
                    model.Animate(0,0,false);
                    Check(world.RoadLights(model)==2,"wet brake release");
                }
                camera.SetPerspective(32,.2f,4000);
                camera.LookAtFromPosition(Road(-20,12),Road(2,0));
                await capture(label+"-High");
                showingLineup=false;
                CameraMode(Chase.Chase);
                route.Hide();
            }
            race.SetRain(0,1);
            await Stage("Dry");
            race.SetRain(1);
            for(int i=0;i<120*1800 && crossings<5;i++)
            {
                if(i==120*60)
                {
                    Check(race.TrackWetness==1 && race.WaterAt(d,0)==control.Sample(d,0),"downpour");
                    await Stage("Storm");
                    race.AutoDrive=true;
                }
                race.Step(dt,0,0,0);
                control.Advance(dt,race.Rainfall,race.Sunlight);
                // Run contact effects at normal cadence near the station.
                // Keep glass drainage progressing between approaches too.
                if(race.Lap>crossings && i%4==0)
                {
                    UpdateVehicle(4*dt);
                    FollowCar(4*dt);
                    RefreshSurface(4*dt);
                    UpdateWeather(4*dt);
                    if(moving)
                    {
                        if(!approach && race.Progress>=10)
                        {
                            approach=true;
                            showingLineup=true;
                            await capture($"Wet-{id}-Approach{crossings+1}");
                            showingLineup=false;
                        }
                        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                        motionFrames++;
                    }
                }
                else if(i>=120*60 && race.Lap<=crossings && i%12==0)
                {
                    UpdateVehicle(12*dt);
                    UpdateWeather(12*dt);
                }
                if(race.Lap<=crossings || race.Progress<45) continue;
                crossings++;
                approach=false;
                Check(race.Lap==crossings && race.Progress<46 && race.LapValid &&
                    race.ImpactCount==0 && !race.PitRequested,"valid crossing");
                if(crossings==1)
                {
                    float best=0;
                    for(float x=-half;x<=half;x+=.05f)
                    {
                        float displaced=control.Sample(d,x)-race.WaterAt(d,x);
                        if(displaced>best) {best=displaced;offset=x;}
                    }
                    Check(best>.02f,"traffic displacement");
                }
                float on=race.WaterAt(d,offset),untouched=control.Sample(d,offset);
                float opposite=offset>0?-half*.96f:half*.96f;
                float margin=race.WaterAt(d,opposite);
                // Beyond the road the physics grid extends the last edge
                // cell. Runoff has no separate drainage reservoir.
                float flank=Math.Sign(opposite)*half;
                float runoff=race.WaterAt(d,flank+Math.Sign(flank));
                float hollow=race.WaterAt(lowSpot.Distance,0);
                Check(runoff==race.WaterAt(d,flank) &&
                    hollow<=control.Sample(lowSpot.Distance,0),"runoff clamp or low-spot depth");
                Check(race.TrackWetness==control.Level && on<=untouched &&
                    margin==control.Sample(d,opposite),"no-car control and opposite edge");
                if(crossings==3)
                {
                    clearing=on;
                    Check(race.TrackWetness<1,"water did not clear");
                }
                if(crossings>=4) Check(race.TrackWetness==1 && on>clearing,"rain did not return");
                float Grip(float depth)=>TyreSetup.Select(CarClass.GT,TyreCompound.Wet,depth).Grip;
                GD.Print(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"WetTrack {id} pass={crossings} bulk={race.TrackWetness:F3} offset={offset:F2} " +
                    $"on={on:F3} control={untouched:F3} edge={margin:F3} runoff={runoff:F3} low={hollow:F3} " +
                    $"grip={Grip(on):F3}/{Grip(margin):F3} controlGrip={Grip(untouched):F3} " +
                    $"runoffGrip={Grip(runoff):F3} lowGrip={Grip(hollow):F3}"));
                string stage=crossings switch {1=>"First",2=>"Repeat",3=>"Clearing",4=>"Return",_=>"Refilled"};
                await Stage(stage);
                if(crossings==2) {race.SetRain(0,.35f);SetRainIntensity(0);}
                if(crossings==3) {race.SetRain(1);SetRainIntensity(1);}
            }
            Check(crossings==5 && race.Damage==0 && race.Compound==TyreCompound.Wet,"completion");
            if(moving) GD.Print($"WetMotion {id} frames={motionFrames}");
            EndSession();
            await frame();
            Check(!weatherActive && lensWater==0 && lensRain?.Visible!=true &&
                drops?.Visible!=true && spray?.Visible!=true,"stale rain on return to dry");
        }
        GD.Print("Wet renderer cycle passed · 15 crossings · 3 dry resets");
    }
}

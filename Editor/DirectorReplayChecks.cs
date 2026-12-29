using Godot;
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    sealed partial class ReplayTape
    {
        internal int SampleBytes=>Capacity*(sizeof(byte)+Unsafe.SizeOf<ClipFrame>())+
            wheels.Slots*Unsafe.SizeOf<RaceCar.WheelPose>()+hits.Slots*Unsafe.SizeOf<RaceCar.ShellStrike>()+
            panels.Slots*Unsafe.SizeOf<Transform3D>()+StampLimit*Unsafe.SizeOf<TreadMark>();
    }

    void VerifyReplayDamage(ClipFrame sample)
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Replay damage · "+detail);
        }
        var source=new RaceCar();
        AddChild(source);
        source.Setup(carClass,Variant,DriverIdentity.Female);
        var tape=new ReplayTape();
        void Record(int hits,float distance,float cut=0)
        {
            tape.Clock+=.1;
            var pose=sample.Car;
            var lens=sample.Lens;
            pose.Origin.X+=distance;
            lens.Origin.X+=distance+cut;
            source.Transform=pose;
            tape.Record(source,sample with {At=tape.Clock,Car=pose,Lens=lens,Hits=hits});
        }
        try
        {
            source.SetRevLights(RaceCar.LightCount(.96f));
            Record(0,0);
            Record(0,48); // 60 m/s at 8x over one 100 ms picture.
            Record(0,48,70);
            Check(tape[1].Events==ClipEvent.None && tape[2].Events==ClipEvent.Cut,"moving camera versus true cut");
            source.StrikeShell(new(-1,18,0,true,true));
            source.MatchWheel(0,WheelDamage.Cracked,true,true,18,default);
            source.TickDebris(.08f);
            Record(1,48,70);
            float first=source.CrushAmount;
            source.StrikeShell(new(1,29,3,true,false,true,3,true,29));
            source.MatchWheel(0,WheelDamage.Detached,true,true,29,default);
            source.TickDebris(.15f);
            source.SetRevLights(RaceCar.LightCount(.73f));
            Record(2,48,70);
            float both=source.CrushAmount;
            int detached=source.DetachedPartCount;
            source.ClearDebris();
            Record(2,48,70);
            StartReplay(tape);
            var p=playback!;
            SeekReplay(p,tape[4].At);
            Check(p.Body.RevLights==2,"rev lamps after shift");
            Check(p.Body.CrushAmount==both && both>first && p.Body.DetachedPartCount==detached,"both corners restored");
            SeekReplay(p,tape[3].At);
            Check(p.Body.CrushAmount==first,"rewind removes only second hit");
            Check(p.Body.RevLights==5,"rewind restores rev lamps");
            p.First=4;
            VerifyReplayPayload(SaveReplayBytes());
            Check(PlayReplayBytes(SaveReplayBytes()),"play trim with both impacts before start");
            p=playback!;
            var panels=new Transform3D[RaceCar.PanelLimit];
            var wheels=new RaceCar.WheelPose[4];
            foreach(int i in new[]{0,1,0})
            {
                SeekReplay(p,p.Tape[i].At);
                Check(p.Body.RevLights==0,"TLR1 has no rev data");
                p.Body.RecordPanels(panels);
                p.Body.RecordWheels(wheels);
                Check(p.Body.CrushAmount==both && tape.Panels(i+4).SequenceEqual(panels) &&
                    tape.Wheels(i+4).SequenceEqual(wheels),"debris visibility and poses "+i);
                Check(p.Body.GetNode<Node3D>("FrontLeftWheel").Visible==(i==0),"wheel hidden on pickup");
            }
            GD.Print("Replay damage passed · 8x chase, true cut, two strikes, trimmed history, hidden debris, rev lamps and rewind");
            ReturnToLive();
            source.Repair();
            tape.Clear();
            // Frequent cuts bypass the normal 30 Hz sampler. Exercise both
            // time expiry and physical ring wrap with a compressed clip.
            for(int i=0;i<=60*321;i++)
            {
                tape.Clock=i/60d;
                tape.Record(source,sample with {At=tape.Clock,Camera=i%2});
            }
            StartReplay(tape);
            Check(ReplayDuration is >299.9 and <=300 && tape[0].At>=21,"five minutes after rollover");
            byte[] data=SaveReplayBytes();
            Check(PlayReplayBytes(data) && playback!.Tape.Count==tape.Count &&
                ReplayDuration is >299.9 and <=300,"reopen long clip");
            Check(ReadReplayBytes(data[..^1])==null && ReadReplayBytes([..data,0])==null,"packed clip bounds");
            GD.Print($"Replay rollover passed · {tape.Count} frames · {ReplayDuration:F3} s · {data.Length} bytes");
        }
        finally { ReturnToLive(); source.Free(); }
    }

    async Task VerifyDirectorReplay(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool success,string detail)
        {
            if(!success) throw new InvalidOperationException("Director replay · "+detail);
        }
        Check(isolated,"requires a private profile");
        SetProcess(false);
        SetProcessInput(false);
        muted=true;
        autopilot=true;
        carClass=CarClass.Formula;
        program=RunPlan.Push;
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        PrepareRace();
        conditions=0;
        selectedTyres=TyreCompound.Medium;
        StartSession();
        SetBroadcast(0);
        useFocus=true;
        void KeyDown(Key key)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            using var e=new InputEventJoypadButton {Device=selectedPad,ButtonIndex=button,Pressed=true};
            _Input(e);
        }
        void Click(Vector2 point)
        {
            foreach(bool down in new[]{true,false})
            {
                using var e=new InputEventMouseButton{Position=point,Pressed=down,ButtonIndex=MouseButton.Left};
                _Input(e);
            }
        }
        void Until(Func<bool> done,int limit,double dt,string part)
        {
            for(int i=0;i<limit && !done();i++) TickSession(dt);
            Check(done(),part);
        }
        int Find(ClipEvent marker)
        {
            for(int i=1;i<liveTape!.Count;i++)
                if((liveTape[i].Events&marker)!=0) return i;
            throw new InvalidOperationException("Director replay missing "+marker);
        }
        Action BeginReview()
        {
            var live=(race.Position,race.Forward,race.Speed,race.Lap,race.BestLap,race.Compound,
                race.CompletedStops,race.Fuel,race.Wear,race.ImpactCount,race.AutoDrive,autopilot,racePaused,
                multiplier,pendingTicks,model.Transform,runId,runTick,runLap,owners,radioTime,inRecovery,reel,backInPit);
            var visual=(camera.Transform,camera.Fov,camera.Near,camera.Far,camera.Projection,model.Visible,
                doubleCar?.Visible,rig?.Visible,route.Visible,ghostCar?.Visible,rubber.Visible,mark,markTick,
                rubber.Multimesh.VisibleInstanceCount,liveTape!.Count,liveTape.Clock);
            var memory=race.ExportLearning();
            string records=JsonSerializer.Serialize(times);
            string previousScene=FrameScene;
            WatchReplay();
            Check(playback!=null && playback.Body!=model && !model.Visible && !rubber.Visible,"separate playback scene");
            Check(!focusScreen.Visible && focusSettings==default && shown==0,"live lens cleared on replay entry");
            playback!.Playing=false;
            Check(FrameScene=="Replay" && fpsText.IsVisibleInTree(),"FPS in replay");
            return ()=>
            {
                KeyDown(Key.Escape);
                Check(FrameScene==previousScene && fpsText.IsVisibleInTree(),"FPS after replay");
                Check(playback==null && live==(race.Position,race.Forward,race.Speed,race.Lap,race.BestLap,race.Compound,
                    race.CompletedStops,race.Fuel,race.Wear,race.ImpactCount,race.AutoDrive,autopilot,racePaused,
                    multiplier,pendingTicks,model.Transform,runId,runTick,runLap,owners,radioTime,inRecovery,reel,backInPit),
                    "live simulation, telemetry and input state restored");
                Check(visual==(camera.Transform,camera.Fov,camera.Near,camera.Far,camera.Projection,model.Visible,
                    doubleCar?.Visible,rig?.Visible,route.Visible,ghostCar?.Visible,rubber.Visible,mark,markTick,
                    rubber.Multimesh.VisibleInstanceCount,liveTape.Count,liveTape.Clock),"camera, marks and vehicle visibility");
                Check(memory.SequenceEqual(race.ExportLearning()) && records==JsonSerializer.Serialize(times),
                    "no lap credit or AI learning");
            };
        }
        try
        {
            multiplier=8;
            Until(()=>race.BestLap>0,1200,.1,"timed flying lap");
            Check(race.Learned>0,"real driver memory to protect");
            race.RequestPit();
            Until(()=>race.ArrivingAtPit,750,.05,"arrival");
            Check(race.QueueTyres(TyreCompound.Soft),"queue Soft");
            multiplier=1;
            CameraMode(Chase.Director);
            Until(()=>System.Numerics.Vector2.Distance(race.Position,race.Bay.Position)<40,1600,.05,"pit approach");
            Check(race.ArrivingAtPit && camera.Fov>=58,"wide TV lead-in before service");
            await capture("Replay-Approach");
            int crossings=runCrossings;
            Until(()=>race.ServiceRemaining>0,1600,.05,"service begins");
            Until(()=>race.CompletedStops==1,120,.05,"service releases");
            Check(runCrossings==crossings,"a pit reset is not a timing-line crossing");
            for(int i=0;i<8;i++) TickSession(.05);
            CameraMode(Chase.Aerial); TickSession(.06);
            CameraMode(Chase.Circuit); TickSession(.06);
            CameraMode(Chase.Director);
            TickSession(.06);
            UpdateLensFlares();
            var liveFocus=focusSettings;
            Check(focusScreen.Visible && liveFocus.X>0,"live TV enters replay with a focused car");
            controlsTime=5;
            await capture("Replay-TV");
            var tv=targets.Single(t=>t.Hint=="Pause live driving and review this run");
            Check(Hit(tv.Area.GetCenter())?.Area==tv.Area,"visible TV replay action");
            var liveReturn=BeginReview();
            bool hadFocus=focused;
            double firstTime=playback!.Time;
            try { focused=true; playback.Playing=true; _Process(.05); }
            finally { focused=hadFocus; }
            Check(playback.Time>firstTime && !racePaused,"TV advances the replay while a live run is held");
            KeyDown(Key.Space);
            int service=Find(ClipEvent.Service),fit=Find(ClipEvent.Fitted),release=Find(ClipEvent.Release);
            int mid=(service+fit)/2;
            SeekReplay(playback,playback.Tape[mid].At);
            Check(!playback.Playing && playback.Angle==ReplayView.Recorded && playback.Body.GetNode<Node3D>("PitCrew").Visible &&
                !focusScreen.Visible && focusSettings==default && shown==0,"paused recorded pit seek stays sharp");
            await capture("Replay-Service");
            // Simulate one dip with the counter off. Exercise the real frame
            // sampler and do not advance the replay clock or live physics.
            ToggleFps();
            try
            {
                focused=true;
                ResetFrameWindow();
                lastDip=0;
                frameDip=false;
                stableFrames=0;
                long before=playtest!.Revision;
                ObserveFrames(1);
                ObserveFrames(93);
                Check(!fpsText.IsVisibleInTree() && playtest.Revision==before+1 &&
                    playtest.Snapshot()[^1] is {Kind:"fps-dip"} dip && dip.Message.Contains("scene=Replay "),
                    "replay dip classified with FPS hidden");
            }
            finally
            {
                focused=hadFocus;
                ResetFrameWindow();
                lastDip=0;
                frameDip=false;
                stableFrames=0;
                ToggleFps();
            }
            liveReturn();
            Check(focusScreen.Visible && focusSettings.IsEqualApprox(liveFocus),"live TV focus restored");
            PauseRace(true);
            UpdateLensFlares();
            await capture("Replay-Pause");
            Check(service<fit && release==fit && race.Compound==TyreCompound.Soft,"lock, fit and release order");
            var restore=BeginReview();
            var p=playback!;
            var tape=p.Tape;
            await frame();
            Check(replayTimeline.HasArea() && GetViewportRect().Encloses(replayTimeline),"timeline fits viewport");
            KeyDown(Key.Space); Check(p.Playing,"keyboard play");
            selectedPad=3;
            Pad(JoyButton.X); Check(!p.Playing,"pad pause");
            Pad(JoyButton.RightShoulder); Check(p.Time>tape[0].At,"pad scrub");
            KeyDown(Key.Home); KeyDown(Key.Pagedown);
            Check(p.Index>0 && tape[p.Index].Events!=ClipEvent.None,"keyboard next event");
            KeyDown(Key.Pageup);
            Check(p.Index==0,"keyboard previous event");
            Click(replayTimeline.GetCenter());
            double middle=p.Time;
            Check(p.Index>0 && p.Index<tape.Count-1 && !p.Scrubbing,"pointer scrub and release");
            using(var swipe=new InputEventPanGesture {Position=replayTimeline.GetCenter(),Delta=Vector2.Right})
                _Input(swipe);
            Check(p.Time>middle && !p.Playing,"trackpad scrub without resuming");
            for(int i=0;i<3;i++) Pad(JoyButton.DpadRight);
            await frame();
            Pad(JoyButton.A); Pad(JoyButton.A);
            Check(ReplayRates[p.Rate]==.25f,"pad slow motion");
            Pad(JoyButton.DpadRight);
            await frame();
            double angleTime=p.Time;
            var lens=camera.Transform;
            Pad(JoyButton.A);
            Check(p.Angle==ReplayView.Chase && p.Time==angleTime && camera.Transform!=lens,"same moment from chase");
            Pad(JoyButton.A); Pad(JoyButton.A);
            Check(p.Angle==ReplayView.Onboard && p.Time==angleTime && camera.Near==p.Body.CameraMount.Near,"same moment onboard");
            Pad(JoyButton.Y);
            Check(p.Angle==ReplayView.Circuit && p.Time==angleTime && !p.Body.InCabin &&
                camera.Projection==Camera3D.ProjectionType.Orthogonal,"circuit map from the same frame");
            await capture("Replay-Circuit");
            Pad(JoyButton.Y);
            Check(p.Angle==ReplayView.TV && p.Time==angleTime && camera.Transform.IsFinite() &&
                camera.Projection==Camera3D.ProjectionType.Perspective,"independent TV lens");
            await capture("Replay-Trackside");
            var tripod=camera.Transform;
            SeekReplay(p,tape[0].At);
            SeekReplay(p,angleTime);
            Check(camera.Transform.IsEqualApprox(tripod),"TV tripod independent of seek direction");
            for(int i=0;i<3 && p.Angle!=ReplayView.Recorded;i++) Pad(JoyButton.Y);
            Check(p.Angle==ReplayView.Recorded && p.Time==angleTime && camera.Transform.IsEqualApprox(lens),
                "recorded angle wraps without a time jump");
            selectedPad=-1;
            foreach(var kind in new[]{Chase.Aerial,Chase.Circuit})
            {
                int at=Enumerable.Range(fit,tape.Count-fit).Last(i=>tape[i].Camera==(int)kind);
                SeekReplay(p,tape[at].At);
                Check(camera.Projection==Camera3D.ProjectionType.Orthogonal && camera.Size==tape[at].OrthoSize &&
                    camera.Far==tape[at].Far,"recorded projection "+kind);
            }
            SeekReplay(p,tape[mid].At);
            Check(p.Body.Compound==TyreCompound.Medium && p.Body.GetNode<Node3D>("PitCrew").Visible,
                "pit crew before fitting");
            SeekReplay(p,tape[fit].At);
            Check(p.Body.Compound==TyreCompound.Soft && !p.Body.GetNode<Node3D>("PitCrew").Visible,
                "release updates the visible set");
            SeekReplay(p,tape[mid].At);
            Check(p.Body.Compound==TyreCompound.Medium,"rewind across fitted tyres");
            SeekReplay(p,tape[service-1].At);
            await frame();
            Click(replayTimeline.Position+new Vector2(56,92));
            SeekReplay(p,tape[tape.Count-2].At);
            await frame();
            Click(replayTimeline.Position+new Vector2(172,92));
            Check(p.First==service-1 && p.Last==tape.Count-2,"inclusive trim controls");
            var serviceBytes=SaveReplayBytes();
            VerifyReplayPayload(serviceBytes);
            Check(PlayReplayBytes(serviceBytes),"reopen trim with pit service");
            var pit=playback!;
            KeyDown(Key.Space);
            Check(ReplayViewCount(pit)==6,"pit cameras hidden on approach");
            SeekReplay(pit,pit.Tape[mid-p.First].At);
            double stopTime=pit.Time;
            Check(ReplayViewCount(pit)==8,"service cameras available on saved clip");
            for(int i=0;i<6;i++) KeyDown(Key.C);
            Check(!pit.Playing && pit.Angle==ReplayView.PitPan && pit.Time==stopTime && camera.Near==.12f,"same service from pan");
            await capture("Replay-PitPan");
            var pan=camera.Transform;
            KeyDown(Key.C);
            Check(pit.Angle==ReplayView.PitWheel && pit.Time==stopTime && camera.Near==.045f &&
                camera.Transform!=pan,"same service from wheel");
            await capture("Replay-PitWheel");
            SeekReplay(pit,pit.Tape[release-p.First].At);
            Check(pit.Angle==ReplayView.TV && ReplayViewCount(pit)==6,"release leaves the wheel camera");
            KeyDown(Key.C);
            Check(pit.Angle==ReplayView.Recorded,"non-service camera cycle");
            restore();
            VerifyReplayDamage(tape[tape.Count-1]);
            VerifyReplayContact(tape[tape.Count-1]);
            PauseRace(false);
            multiplier=8;
            Until(()=>race.CanApproachCrash,350,.05,"clear pit lane");
            PauseRace(true);
            AskCrash(); ConfirmCrash();
            Check(race.StagingCrash,"controlled impact");
            multiplier=8;
            Until(()=>inRecovery,650,.05,"impact and coast");
            Until(()=>rig!=null && reel>LiftCut+1,720,.05,"recovery lift");
            PauseRace(true);
            int impact=Find(ClipEvent.Impact),recovery=Find(ClipEvent.Recovery),cut=Find(ClipEvent.Cut);
            restore=BeginReview();
            p=playback!;
            tape=p.Tape;
            SeekReplay(p,(tape[cut-1].At+tape[cut].At)*.5);
            Check(camera.Transform.IsEqualApprox(tape[cut-1].Lens),"no interpolation through a cut");
            SeekReplay(p,tape[cut].At);
            Check(camera.Transform.IsEqualApprox(tape[cut].Lens),"cut reaches new camera");
            SeekReplay(p,tape[impact].At);
            Check(tape[impact].Hits>0 && p.Body.DetachedPartCount>0,"impact restored");
            await capture("Replay-Impact");
            SeekReplay(p,tape[impact-1].At);
            Check(p.Body.DetachedPartCount==0 && p.Rig?.Visible!=true,"rewind before impact");
            int end=tape.Count-1;
            SeekReplay(p,tape[end].At);
            Check(impact<recovery && p.Rig?.Visible==true && p.Rig.Fleet==tape[end].Fleet,"recovery appears");
            await capture("Replay-Recovery");
            ulong start=Time.GetTicksUsec();
            for(int i=0;i<tape.Count;i++) SeekReplay(p,tape[i].At);
            double us=(Time.GetTicksUsec()-start)/(double)tape.Count;
            GD.Print(FormattableString.Invariant($"Replay storage · sample arrays {tape.SampleBytes} bytes · seek CPU {us:F1} us/frame over {tape.Count} frames"));
            p.First=Math.Max(0,impact-6);
            p.Last=end;
            Check(SaveReplayBytes().Length>0,"impact tape encoding");
            await VerifyReplayLibrary(frame,capture);
            var saved=playback!;
            Check(saved.Tape!=tape && saved.Tape.Count==end-p.First+1,"disk playback uses its own selected interval");
            SeekReplay(saved,saved.Tape[saved.Last].At);
            Check(saved.Rig?.Visible==true,"reopened lift");
            restore();
            float resumeAt=reel;
            PauseRace(false);
            TickSession(.05);
            Check(reel>resumeAt && inRecovery,"recovery resumes");
            FinishTow(true);
            await capture("Replay-Summary");
            EndSession();
            GD.Print("Director replay passed · live lap, service, cut, impact, rewind, lift, saved clip, learning, telemetry and return");
        }
        finally { SetProcess(true); }
    }
}

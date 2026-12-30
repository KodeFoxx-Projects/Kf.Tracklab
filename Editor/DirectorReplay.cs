using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    sealed class Playback(ReplayTape tape,RaceCar car)
    {
        internal readonly ReplayTape Tape=tape;
        internal int First, Last=tape.Count-1;
        internal readonly RaceCar Body=car;
        internal RecoveryRig? Rig;
        internal Transform3D Camera;
        internal Camera3D.ProjectionType Projection;
        internal float Fov,Near,Far,Size;
        internal float Rain,Rush;
        internal CircuitWorld.SkyState Sky;
        internal bool Weather, Spray, Lens, Scrubbing;
        internal bool Model,Double,Truck,Ghost,Route,Playing=true,KeyFocus,Pad;
        internal Rect2 Focus;
        internal ReplayView Angle;
        internal int Rate=2,Index=-1,TvInterval=-1;
        internal int DirtRoadIndex=-1;
        internal Vector3? TvEye;
        internal double Time=tape[0].At;
    }
    Playback? playback;
    bool CanReplay=>practice==null && liveTape is {Count:>=2};
    double ReplayDuration=>playback is {} p?p.Tape[p.Last].At-p.Tape[p.First].At:0;
    static readonly float[] ReplayRates=[.25f,.5f,1,2];

    void WatchReplay()
    {
        if(playback!=null || practice!=null || liveTape is not {Count:>=2} tape) return;
        StartReplay(tape);
    }

    void StartReplay(ReplayTape tape)
    {
        ReturnToLive();
        var copy=new RaceCar{PitAssets=pitAssets,DebrisHeight=world.HeightAt};
        AddChild(copy);
        copy.Setup(carClass,Variant,DriverIdentity.Female);
        copy.SetDriver(DriverIdentity);
        ApplyPaint(copy);
        var p=playback=new(tape,copy)
        {
            Camera=camera.Transform,Projection=camera.Projection,Fov=camera.Fov,
            Near=camera.Near,Far=camera.Far,Size=camera.Size,
            Model=model.Visible,Double=doubleCar?.Visible==true,Truck=rig?.Visible==true,
            Ghost=ghostCar?.Visible==true,Route=route.Visible,
            Sky=world.CurrentSky,Rain=rainLevel,Weather=weatherActive,Spray=spray?.Visible==true,Lens=lensRain?.Visible==true,
            Rush=rainLevel>0?rainPaint.GetShaderParameter(rainRushParam).AsSingle():0,
            KeyFocus=keyboardFocus,Pad=usingPad,Focus=padArea
        };
        sound.Silence(true);
        model.StopExhaust();
        // Clips store camera poses, but no focus plane or flare sources.
        // The live lens pass is suspended during playback, including seeks.
        SetCinematicFocus(0,0,0);
        submitted=0;
        EndLensFrame();
        spray?.Hide(); lensRain?.Hide();
        model.Hide(); doubleCar?.Hide(); rig?.Hide(); ghostCar?.Hide(); route.Hide();
        targets.Clear();
        padArea=default;
        SeekReplay(p,p.Time);
    }

    void ReturnToLive()
    {
        if(playback is not {} p) return;
        playback=null;
        p.Body.Free();
        p.Rig?.Free();
        sound.StopReplayContact();
        HideReplayMarks();
        camera.Transform=p.Camera;
        camera.Fov=p.Fov; camera.Size=p.Size; camera.Near=p.Near; camera.Far=p.Far;
        camera.Projection=p.Projection;
        model.Visible=p.Model;
        if(doubleCar!=null) doubleCar.Visible=p.Double;
        if(rig!=null) rig.Visible=p.Truck;
        if(ghostCar!=null) ghostCar.Visible=p.Ghost;
        route.Visible=p.Route;
        SetRainIntensity(p.Rain);
        CabinRain(model.InCabin);
        ShowRain(rainTime,p.Rush);
        weatherActive=p.Weather;
        world.UpdateTrackWater(race);
        world.ApplySky(p.Sky);
        world.RoadLights(race.TrackWetness>0 && !inRecovery?model:null);
        if(spray!=null) spray.Visible=p.Spray;
        if(lensRain!=null) lensRain.Visible=p.Lens;
        UpdateLensFlares();
        sound.Silence(racePaused || muted);
        keyboardFocus=p.KeyFocus; usingPad=p.Pad; padArea=p.Focus;
        padArmed=false;
        targets.Clear();
        QueueRedraw();
    }

    void SeekReplay(Playback p,double time,bool advancing=false)
    {
        if(!advancing)
        {
            p.DirtRoadIndex=-1;
            sound.StopReplayContact();
        }
        var tape=p.Tape;
        int last=tape.Count-1;
        p.Time=Math.Clamp(time,tape[0].At,tape[last].At);
        int i=Math.Max(0,p.Index);
        if(tape[i].At>p.Time || i<last && tape[i+1].At<=p.Time)
        {
            int lo=0,hi=tape.Count;
            while(lo+1<hi)
            {
                int mid=(lo+hi)/2;
                if(tape[mid].At<=p.Time) lo=mid;
                else hi=mid;
            }
            i=lo;
        }
        ref readonly var a=ref tape[i];
        ref readonly var b=ref tape[Math.Min(i+1,last)];
        float u=i==last?0:(float)((p.Time-a.At)/(b.At-a.At));
        float blend=b.Events.HasFlag(ClipEvent.Cut)?0:u;
        var body=p.Body;
        body.Transform=a.Car.InterpolateWith(b.Car,blend);
        // Use the same interpolation as the chassis. At 8× the interval
        // between pictures spans dozens of tyre contact samples.
        int tick=a.MarkTick+(int)((b.MarkTick-a.MarkTick)*(double)blend);
        ShowReplayMarks(tape,tick);
        if(p.Index!=i)
        {
            SetRainIntensity(a.Rain);
            if(a.Sky is {} sky) world.ApplySky(sky);
            else world.WetSurface(a.Wetness); // Legacy clips used bulk water as their lighting cue.
            world.ReplayWater(a.Wetness);
            var history=tape.Strikes(i);
            if(p.Index<0 || !history.SequenceEqual(tape.Strikes(p.Index)) || tape[p.Index].Stops!=a.Stops ||
                i<p.Index && !SameReplayWheels(tape.Wheels(p.Index),tape.Wheels(i)))
            {
                if(p.Index>=0) body.Repair();
                foreach(ref readonly var hit in history) body.StrikeShell(hit);
            }
            if(body.Compound!=a.Compound) body.SetCompound(a.Compound);
            body.ServiceVariation=a.Stops%3;
            body.ServicePose(a.Service,a.Remaining,layout.PitSide,quality==0);
            p.Index=i;
        }
        float steering=Mathf.Lerp(a.Steering,b.Steering,blend);
        body.ReplayRoll(Mathf.LerpAngle(a.Roll,b.Roll,blend),steering,Mathf.Lerp(a.Speed,b.Speed,blend),a.Brake);
        // Pose from the frame, independent of how fast or in which direction
        // it was reached. Legacy clips carry steering but no measured G load.
        body.PoseDriver(steering,0,0,1);
        body.SetRevLights(tape.RevLights(i));
        body.ApplyRecordedSpin(a.Angles,b.Angles,blend);
        body.ReplayWheels(tape.Wheels(i));
        body.ReplayPanels(tape.Panels(i));
        body.ShowFlight(blend<.5f?a.Airborne:b.Airborne);
        body.ReplaySuspension(Mathf.Lerp(a.SuspensionPitch,b.SuspensionPitch,blend),Mathf.Lerp(a.CabRoll,b.CabRoll,blend),
            Mathf.Lerp(a.Compression,b.Compression,blend));
        world.RoadLights(a.Wetness>0?body:null);
        if(a.Fleet>=0)
        {
            if(p.Rig==null || p.Rig.Fleet!=a.Fleet)
            {
                p.Rig?.Free();
                p.Rig=new RecoveryRig{Fleet=a.Fleet};
                AddChild(p.Rig);
            }
            p.Rig.Show();
            p.Rig.Transform=b.Fleet==a.Fleet?a.Truck.InterpolateWith(b.Truck,blend):a.Truck;
            p.Rig.SetBed(Math.Clamp(a.Bed.Basis.GetEuler().X/(.038f+.003f*a.Fleet),0,1),false,carHalfWidth,carHalfLength);
        }
        else p.Rig?.Hide();
        if(a.Remaining<=0 && p.Angle is ReplayView.PitPan or ReplayView.PitWheel) p.Angle=ReplayView.TV;
        bool recordedOnboard=p.Angle==ReplayView.Recorded && a.Camera==(int)Chase.Onboard;
        body.CabinView(recordedOnboard || p.Angle==ReplayView.Onboard);
        CabinRain(body.InCabin);
        switch(p.Angle)
        {
            case ReplayView.Recorded:
                if(a.OrthoSize>0)
                    camera.SetOrthogonal(b.OrthoSize>0?Mathf.Lerp(a.OrthoSize,b.OrthoSize,blend):a.OrthoSize,a.Near,a.Far);
                else camera.SetPerspective(Mathf.Lerp(a.Fov,b.Fov,blend),a.Near,a.Far);
                camera.Transform=a.Lens.InterpolateWith(b.Lens,blend);
                break;
            case ReplayView.Onboard: body.MountLens(camera); break;
            case ReplayView.Circuit: FrameCircuit(85); break; // clear the replay panel
            case ReplayView.TV: FrameReplayTV(p); break;
            case ReplayView.PitWheel: FramePitWheel(body); break;
            case ReplayView.PitPan:
                FramePitLens(ServiceLens(carClass,layout.PitSide,body.ServiceVariation,a.Service.Duration,a.Remaining),body);
                break;
            default:
                // A recorded telephoto shot must not crop the independent chase view.
                var (height,chase)=carClass switch {
                    CarClass.MonsterTruck=>(1.88f,new Vector3(0,5.47f,11.8f)),
                    CarClass.StadiumTruck=>(1.17f,new Vector3(0,4.01f,9.3f)),
                    _=>(1f,new Vector3(0,3,8))
                };
                var aim=body.Position+Vector3.Up*height;
                var eye=p.Angle==ReplayView.Chase?body.Transform*chase:aim+new Vector3(6,16,5);
                camera.SetPerspective(p.Angle==ReplayView.Chase?58:48,.12f,4500);
                camera.LookAtFromPosition(eye,aim);
                break;
        }
        // The clip owns its own clock. Seeking or changing replay speed must
        // move the streaks without advancing the live weather behind it.
        if(rainLevel>0)
        {
            bool moving=p.Angle is ReplayView.Chase or ReplayView.Onboard ||
                p.Angle==ReplayView.Recorded && (recordedOnboard || a.Camera==(int)Chase.Chase);
            float speed=moving && b.At>a.At && !b.Events.HasFlag(ClipEvent.Cut)
                ?a.Car.Origin.DistanceTo(b.Car.Origin)/(float)(b.At-a.At):0;
            ShowRain((float)p.Time,Mathf.SmoothStep(4,74,speed));
        }
        if(p.Time>=tape[last].At) p.Playing=false;
        QueueRedraw();
    }

    void FrameReplayTV(Playback p)
    {
        // Choose a fixed tripod for each three seconds of simulated motion.
        // Reconstruct from the tape on a seek, without advancing the live director.
        const int interval=3*120;
        int shot=p.Tape[p.Index].MarkTick/interval;
        if(p.TvInterval!=shot)
        {
            p.TvInterval=shot;
            p.TvEye=null;
            int i=p.Index;
            while(i>0 && p.Tape[i-1].MarkTick/interval==shot) i--;
            var start=p.Tape[i].Car;
            var subject=start.Origin+Vector3.Up;
            var ahead=subject-start.Basis.Z*45;
            BuildStands();
            float best=90*90;
            foreach(var station in stands)
            {
                float score=station.Lens.DistanceSquaredTo(ahead);
                if(score>=best || !world.InSight(station.Lens,subject)) continue;
                best=score;
                p.TvEye=station.Lens;
            }
        }
        var body=p.Body;
        var (height,frame)=carClass switch {
            CarClass.MonsterTruck=>(1.88f,15.2f),CarClass.StadiumTruck=>(1.12f,11.6f),
            CarClass.Truck=>(1.55f,14f),_=>(.82f,10f)
        };
        var aim=body.Position+Vector3.Up*height;
        var eye=p.TvEye.GetValueOrDefault();
        if(!p.TvEye.HasValue || eye.DistanceTo(aim) is <8 or >175 || !world.InSight(eye,aim))
        {
            eye=body.Transform*new Vector3(4,4,12);
            if(!world.InSight(eye,aim)) eye=body.Transform*new Vector3(0,3,7);
        }
        float fov=Mathf.RadToDeg(2*MathF.Atan(frame*.5f/eye.DistanceTo(aim)));
        camera.SetPerspective(Math.Clamp(fov,2.1f,80),.24f,4500);
        camera.LookAtFromPosition(eye,aim);
    }

    static bool SameReplayWheels(ReadOnlySpan<RaceCar.WheelPose> a,ReadOnlySpan<RaceCar.WheelPose> b)
    {
        for(int i=0;i<4;i++)
            if(a[i].Stage!=b[i].Stage || a[i].Bare!=b[i].Bare || a[i].Cracked!=b[i].Cracked) return false;
        return true;
    }
}

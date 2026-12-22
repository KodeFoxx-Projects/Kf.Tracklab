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
        internal float Rain;
        internal bool Weather, Spray, Lens, Scrubbing;
        internal bool Model,Double,Truck,Ghost,Route,Playing=true,KeyFocus,Pad;
        internal Rect2 Focus;
        internal int Angle,Rate=2,Index=-1;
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
            Rain=rainLevel,Weather=weatherActive,Spray=spray?.Visible==true,Lens=lensRain?.Visible==true,
            KeyFocus=keyboardFocus,Pad=usingPad,Focus=padArea
        };
        sound.Silence(true);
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
        weatherActive=p.Weather;
        world.UpdateTrackWater(race,changingWeather);
        world.RoadLights(race.TrackWetness>0 && !inRecovery?model:null);
        if(spray!=null) spray.Visible=p.Spray;
        if(lensRain!=null) lensRain.Visible=p.Lens;
        sound.Silence(racePaused || muted);
        keyboardFocus=p.KeyFocus; usingPad=p.Pad; padArea=p.Focus;
        padArmed=false;
        targets.Clear();
        QueueRedraw();
    }

    void SeekReplay(Playback p,double time,bool advancing=false)
    {
        if(!advancing) sound.StopReplayContact();
        var tape=p.Tape;
        int last=tape.Count-1;
        p.Time=Math.Clamp(time,tape[0].At,tape[last].At);
        int i=Math.Max(0,p.Index);
        while(i<last && tape[i+1].At<=p.Time) i++;
        while(i>0 && tape[i].At>p.Time) i--;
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
            if(p.Index<0 || tape[p.Index].Wetness!=a.Wetness) world.WetSurface(a.Wetness);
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
        body.ReplayRoll(Mathf.LerpAngle(a.Roll,b.Roll,blend),steering*.39f,a.Brake);
        // Pose from the frame, independent of how fast or in which direction
        // it was reached. Legacy clips carry steering but no measured G load.
        body.PoseDriver(steering,0,0,1);
        body.SetRevLights(tape.RevLights(i));
        body.ApplyRecordedSpin(a.Angles,b.Angles,blend);
        body.ReplayWheels(tape.Wheels(i));
        body.ReplayPanels(tape.Panels(i));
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
        if(p.Angle==0 && a.OrthoSize>0)
            camera.SetOrthogonal(b.OrthoSize>0?Mathf.Lerp(a.OrthoSize,b.OrthoSize,blend):a.OrthoSize,a.Near,a.Far);
        else camera.SetPerspective(Mathf.Lerp(a.Fov,b.Fov,blend),a.Near,a.Far);
        bool recordedOnboard=p.Angle==0 && a.Camera==(int)Chase.Onboard;
        body.CabinView(recordedOnboard || p.Angle==3);
        CabinRain(body.InCabin);
        if(p.Angle==3) body.MountLens(camera);
        else if(p.Angle==0) camera.Transform=a.Lens.InterpolateWith(b.Lens,blend);
        else
        {
            var aim=body.Position+Vector3.Up;
            var eye=p.Angle==1?body.Transform*new Vector3(0,3,8):aim+new Vector3(6,16,5);
            camera.LookAtFromPosition(eye,aim);
        }
        if(p.Time>=tape[last].At) p.Playing=false;
        QueueRedraw();
    }

    static bool SameReplayWheels(ReadOnlySpan<RaceCar.WheelPose> a,ReadOnlySpan<RaceCar.WheelPose> b)
    {
        for(int i=0;i<4;i++)
            if(a[i].Stage!=b[i].Stage || a[i].Bare!=b[i].Bare || a[i].Cracked!=b[i].Cracked) return false;
        return true;
    }
}

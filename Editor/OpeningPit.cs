using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    const float DeskCut=1.46f;
    float deskFocus;
    RaceCar? filmPitCar;
    PitBay filmBay;
    PitService filmService;

    void PrepareFilmPit(RaceCar car)
    {
        filmPitCar=car;
        filmBay=PitBay.For(miniatures["Briarfall Park"]);
        filmService=new(PitWork.Routine,PitService.RoutineSeconds(CarClass.Formula),0,.4f,.56f,
            car.Compound,TyreCompound.Medium);
        car.PitAssets=pitAssets;
        car.CrewGarage=garage;
        // Plan the stop once. Hiding this dedicated car after the covered
        // draw keeps the team's footsteps ready for the cut to the hub.
        PlaceCar(car,filmBay.Position,filmBay.Forward,-.1f);
        car.ServiceBay=car.GlobalTransform;
        car.ServicePose(filmService,filmService.Duration*.60f,filmBay.Side,quality==0);
        car.StaffGarage(filmBay.Side,quality==0,filmBay.Offset,0,false);
        if(warmupFrames==0) return;
        foreach(var other in cast) other.Hide();
        car.Show();
        FramePitLens(new(new(-filmBay.Side*8,4,4),new(0,.8f,-1.5f),52),car);
        car.UpdateGarageScreens(miniatures["Briarfall Park"],null,filmSurface!,0);
    }

    void FilmPit(float age,float dt)
    {
        var car=filmPitCar!;
        // Use the live stop's four-beat clock. Start with the socket seated
        // and hold the final pose for the wipe into the pass down the straight.
        // Finish the release signal before cutting to the desk. Keep
        // the tools, car and board on the same compressed service clock.
        float beat=Math.Min(3.999f,.50f+2.55f*age);
        float remaining=filmService.Duration*(1-beat*.25f);
        PlaceCar(car,filmBay.Position,filmBay.Forward,-.1f);
        if(age<DeskCut)
        {
            car.ServicePose(filmService,remaining,filmBay.Side,quality==0);
            car.PoseDriver(0,0,0,dt);
        }
        else car.CancelService(); // The off-camera wheel crew can stop animating.
        sound.FilmPitAudio(filmService.Duration,remaining,muted || (!focused && captureLeft<=0) || confirmExit);

        int tick=(int)(age*SimulationHz);
        car.StaffGarage(filmBay.Side,quality==0,filmBay.Offset,tick,age>=1.43f);
        if(age>=DeskCut)
        {
            // Hold the real pit box in the background as the engineer raises
            // a hand to the headset. Look over the right shoulder at the PC.
            float t=Mathf.SmoothStep(DeskCut,1.98f,age);
            int wall=filmBay.Side;
            var station=new Vector3(wall*(14.8f-filmBay.Offset),0,-1.03f);
            var eyeAtDesk=station+new Vector3(wall*(-.20f+.26f*t),1.69f,wall*(1.17f-.16f*t));
            var monitor=station+new Vector3(wall*.28f,1.46f,0);
            deskFocus=eyeAtDesk.DistanceTo(monitor);
            FramePitLens(new(eyeAtDesk,monitor,45),car);
            if(filmSurface!.Speed>0) filmSurface.ResetCar();
            car.UpdateGarageScreens(shot,null,filmSurface,tick);
            return;
        }

        // Cross above the axle as the old tyre clears. The fitter brings
        // the spare from behind, so watch the handoff from the front.
        int side=-filmBay.Side;
        var hub=car.ServiceWheel(side);
        float rise=Mathf.SmoothStep(0,.62f,age);
        float cross=Mathf.SmoothStep(.23f,.72f,age);
        float wide=Mathf.SmoothStep(.73f,1.29f,age);
        var eye=hub+new Vector3(side*(.76f+.66f*rise),.31f+1.77f*rise,.69f-1.79f*cross);
        var aim=hub+new Vector3(side*(.19f+.32f*rise),-.06f*rise,0);
        eye=eye.Lerp(new(side*7.65f,3.8f,2.4f+age),wide);
        aim=aim.Lerp(new(side*.55f,1.04f,-1.78f),wide);
        FramePitLens(new(eye,aim,43+5*rise-3*wide),car);
    }

    void CloseFilmPit()
    {
        if(filmPitCar is not {} car) return;
        sound.EndFilmPitAudio();
        car.CancelService();
        car.Hide();
        filmPitCar=null;
    }
}

public partial class TrackAudio
{
    internal void FilmPitAudio(float duration,float remaining,bool muted)
    {
        // The last driven car may have used a different service clock.
        var previous=model;
        model=CarClass.Formula;
        FollowPitAudio(duration,remaining,0,muted);
        model=previous;
        if(muted)
        {
            foreach(var player in pitPlayers) player.Stop();
            high.Stop();
            return;
        }
        float pickup=1-Mathf.SmoothStep(0,.1f*duration,remaining);
        high.PitchScale=.52f+.44f*pickup;
        high.VolumeLinear=.018f+.12f*pickup;
        if(!high.Playing) high.Play();
    }

    internal void EndFilmPitAudio()
    {
        CancelPitAudio();
        high.Stop();
    }
}

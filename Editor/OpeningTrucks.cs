using Godot;
using System;
using System.Linq;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    const string FilmTruckVenue="Porto Mare";
    const float FilmTouchdown=1.82f;
    FilmLocation? filmTrucks;
    readonly record struct TruckFrame(Transform3D Pose,Vector4 Wheels,float Speed,float Steer,
        float Lateral,float Longitudinal,float Pitch,float Roll,float Compression,float Lift);
    TruckFrame[] filmTurn=[],filmJump=[];
    int landingTick;

    Circuit TruckFilmCourse()
    {
        var source=examples.First(c=>c.Name==FilmTruckVenue);
        return Geometry.JumpCopy(source,Geometry.Build(source),0,true)
            ?? throw new InvalidOperationException("No clear film straight at Porto Mare");
    }

    // Record the actual rack, four tyre rotations and sprung chassis behind
    // the slate. Playback can seek or drop frames without changing the stunt.
    void StageTruckFilm(FilmLocation site)
    {
        var road=site.Layout.Road;
        var bar=site.Layout.JumpBars.Single();
        var crest=SurfaceMap.Project(road,bar.Center-8*bar.Forward).Distance;
        var guide=new RaceLine(site.Course,site.Layout);
        TruckFrame[] Record(CarClass type,int ticks)
        {
            bool jump=type==CarClass.StadiumTruck;
            var run=new HotLap(site.Course,site.Layout,guide,type,RunPlan.Push);
            var line=road.Select(s=>jump?s.Position:s.Position-SurfaceMap.Right(s.Tangent)*2.5f).ToArray();
            run.RollingStart(new(line,guide.Speeds),crest-(jump?18:43),jump?38:5.6f);
            run.AutoDrive=false;
            float radius=Vehicle.TyreRadius(type),span=Vehicle.For(type).Wheelbase;
            float Angle(int wheel)=>(float)(-run.WheelTravel(wheel)/radius%Math.Tau);
            var frames=new TruckFrame[ticks+1];
            for(int i=0;i<=ticks;i++)
            {
                if(i>0)
                {
                    float lockIn=1-Mathf.SmoothStep(124,172,i);
                    run.Step(StepTime,jump?0:lockIn,jump?0:Math.Clamp((5.6f-run.Speed)*.5f,0,.5f),0);
                }
                var p=run.Position;
                var f=run.Forward;
                var axle=f*(span*.5f);
                float h=site.World.HeightAt(p);
                float front=site.World.HeightAt(p+axle),rear=site.World.HeightAt(p-axle);
                float free=Mathf.SmoothStep(0,.35f,run.Lift);
                float support=Math.Max(0,(front+rear)*.5f-h)*(1-free);
                float pitch=Mathf.LerpAngle(MathF.Atan2(front-rear,span),run.FlightPitch,free);
                var basis=Basis.FromEuler(new Vector3(pitch,MathF.Atan2(-f.X,-f.Y),run.FlightRoll*free));
                frames[i]=new(new(basis,World(p,h+support+run.Lift)),new(Angle(0),Angle(1),Angle(2),Angle(3)),
                    run.Speed,run.Steering,run.LateralG,run.LongitudinalG,run.PitchLoad,run.CabRoll,run.Compression,run.Lift);
                if(jump && i>0 && run.Lift==0 && frames[i-1].Lift>0 && V.Dot(p-bar.Center,bar.Forward)>0)
                    landingTick=i;
            }
            return frames;
        }
        landingTick=0;
        filmTurn=Record(CarClass.MonsterTruck,174);
        filmJump=Record(CarClass.StadiumTruck,240);
    }

    void FrameFilmTrucks(FilmShot cue,float age,float duration,float dt)
    {
        bool jump=cue.Camera==FilmCamera.Jump;
        var frames=jump?filmJump:filmTurn;
        float u=Math.Clamp(age/duration,0,1);
        float tick=jump && landingTick>0?age*landingTick/FilmTouchdown:u*(frames.Length-1);
        int i=Math.Clamp((int)tick,0,frames.Length-2);
        float t=Math.Clamp(tick-i,0,1);
        var a=frames[i]; var b=frames[i+1];
        var car=filmCars[filmIndex][0];
        car.Transform=a.Pose.InterpolateWith(b.Pose,t);
        car.ShowFlight(Mathf.Lerp(a.Lift,b.Lift,t)>.06f);
        float steer=Mathf.Lerp(a.Steer,b.Steer,t);
        car.DriveWheels(0,steer,Mathf.Lerp(a.Speed,b.Speed,t),false);
        car.ApplyRecordedSpin(a.Wheels,b.Wheels,t);
        car.PoseSuspension(Mathf.Lerp(a.Pitch,b.Pitch,t),Mathf.Lerp(a.Roll,b.Roll,t),
            Mathf.Lerp(a.Compression,b.Compression,t));
        car.PoseDriver(steer,Mathf.Lerp(a.Lateral,b.Lateral,t),Mathf.Lerp(a.Longitudinal,b.Longitudinal,t),dt);

        var bar=shot.JumpBars[0];
        var along=World(bar.Forward);
        var left=-World(SurfaceMap.Right(bar.Forward));
        float pan=Mathf.SmoothStep(0,1,u);
        if(!jump)
        {
            // Hold the outside of the turn so both opposed racks sweep past the lens.
            var eye=frames[0].Pose.Origin+along*(8.1f+1.6f*u)+left*(3.6f+.8f*pan);
            Shot(eye+Vector3.Up*(1.55f-.73f*pan),car.Position+Vector3.Up*1.52f,39);
            return;
        }
        // The tracking camera stays at road level as the truck rises. Cross
        // broadside over the striped bar, then chase the rebound from behind.
        var lens=car.Position+left*6.3f+along*(6.8f-12.5f*u);
        lens.Y=bar.BaseHeight+.84f+.7f*pan;
        var aim=car.Position+Vector3.Up*.88f+along*.32f;
        Shot(lens,aim,33+7*MathF.Sin(Mathf.Pi*u));
    }
}

using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    RecoveryRig? filmCarrier;
    Transform3D filmLiftStart;
    RecoveryPath filmLiftPath;
    MeshInstance3D? filmContactShadow;
    float filmLiftAge;
    bool FilmLiftVisible=>filmCarrier?.Visible==true;

    // Share the replay's rig and paint shader. Prepare the hidden carrier
    // only when the film reaches the incident, never at the start screen.
    void PrepareFilmLift()
    {
        if(filmCarrier==null)
        {
            filmCarrier=new RecoveryRig{Visible=false,Fleet=0};
            AddChild(filmCarrier);
        }
        filmCarrier.Hide();
        filmLiftAge=0;
    }

    void FrameFilmLift(float age,float duration)
    {
        float dt=Math.Max(0,age-filmLiftAge);
        filmLiftAge=age;
        FilmShower(dt);
        spray.Hide();
        spray.Multimesh.VisibleInstanceCount=0;
        var car=filmCars[filmIndex][0];
        if(filmCarrier==null) PrepareFilmLift();
        var carrier=filmCarrier!;
        if(!carrier.Visible)
        {
            filmLiftStart=car.Transform;
            var point=new V(car.Position.X,car.Position.Z);
            var heading=V.Normalize(new V(-car.Basis.Z.X,-car.Basis.Z.Z));
            filmLiftPath=RecoveryPath.Plan(shot,world.Clearance,film!.Width,point,heading,1,2.63f,0);
            if(!filmLiftPath.Available)
            {
                Shot(car.Position+World(-filmOut*8-filmTangent*5,4),car.Position,39);
                return;
            }
            filmContactShadow=CarShadow(car);
            carrier.Show();
        }
        float t=ProgressAt(age,0,duration);
        // Match cut to slings already taut. The same damaged car and loose
        // parts stay at the impact location until the hook raises the chassis.
        float lift=Mathf.SmoothStep(0,.35f,t);
        float shift=Mathf.SmoothStep(.15f,.7f,t);
        float lower=Mathf.SmoothStep(.62f,.82f,t);
        float extension=1-Mathf.SmoothStep(.82f,1,t);
        float travel=Math.Min(1.6f,filmLiftPath.Departure)*Mathf.SmoothStep(.83f,1,t);
        var pose=filmLiftPath.At(travel);
        PlaceCarrier(carrier,pose.Point,pose.Heading);
        carrier.Drive(dt,pose.Heading,world,false);
        // Secure the wreck at touchdown, before the carrier pulls away.
        carrier.SetBed(0,t>=.82f,1,2.63f);
        var deck=carrier.Transform*carrier.BedPose*
            new Transform3D(Basis.Identity,new Vector3(0,RecoveryRig.Deck,RecoveryPath.DeckOffset));
        var load=filmLiftStart.InterpolateWith(deck,Mathf.SmoothStep(.32f,.96f,shift));
        var origin=filmLiftStart.Origin.Lerp(deck.Origin,shift);
        float top=Math.Max(filmLiftStart.Origin.Y,deck.Origin.Y)+1.2f;
        origin.Y=Mathf.Lerp(Mathf.Lerp(filmLiftStart.Origin.Y,top,lift),deck.Origin.Y,lower);
        load.Origin=origin;
        car.Transform=load;
        car.TickDebris(dt*FilmRate);
        car.BrakeHeat(dt,0,0);
        GroundShadow(filmContactShadow,car);
        // Release the slings on touchdown, then retract along the live crane's arc.
        var hook=carrier.ToLocal(origin+Vector3.Up*(RecoveryRig.SlingDrop+.31f));
        carrier.Animate(dt,0,hook,.93f,1.58f,RecoveryRig.SlingDrop,carrier.Transform.AffineInverse()*load,extension);
        // Move up and back on the roadway side. Leave the centre clear for
        // the title, while keeping the damaged car and cab in the last third.
        var f=filmLiftPath.Forward;
        var side=filmLiftPath.Inward;
        var middle=origin.Lerp(carrier.Position,.47f)+Vector3.Up*1.1f;
        var eye=middle+World(-f*(8+3*t)+side*(7+6*t),5.4f+5*t);
        var right=(middle-eye).Cross(Vector3.Up).Normalized();
        var aim=middle-right*(1.9f+3.1f*t);
        Shot(eye,aim,49-4*t);
    }

    void CloseFilmLift()
    {
        if(filmStruck) world.ShowBarrierHit();
        filmContactShadow=null;
        filmCarrier?.Hide();
        filmCarrier?.QueueFree();
        filmCarrier=null;
    }
}

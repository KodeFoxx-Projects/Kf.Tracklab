using Godot;
namespace TrackLab;

public partial class RaceCar
{
    // Eye point and pitch relative to the chassis in metres and degrees.
    // These are physical mounts. Driver stature and animated head do not
    // change the horizon. Body damage and actual road banking still apply.
    internal readonly record struct DriverLens(Vector3 Eye,float Pitch,float Fov,float Near);
    internal DriverLens CameraMount=>(_model,_variant) switch
    {
        (CarClass.Formula,0)=>new(new(0,1.34f,.46f),10,64,.12f),
        (CarClass.Formula,1)=>new(new(0,1.33f,.42f),10,64,.12f),
        (CarClass.Formula,_)=>new(new(0,1.19f,.43f),10,64,.12f),
        // The extra 20–38 mm behind the driver eye line keeps the lower
        // edge of the light bank visible at full lock with the shorter rig.
        (CarClass.GT,0)=>new(new(-.317f,1.088f,.121f),6,68,.08f),
        (CarClass.GT,1)=>new(new(-.323f,1.133f,.104f),6,68,.08f),
        (CarClass.GT,_)=>new(new(-.169f,.893f,.051f),6,68,.08f),
        (CarClass.Truck,0)=>new(new(-.487f,2.035f,-1.757f),9,68,.09f),
        (CarClass.Truck,1)=>new(new(-.453f,2.091f,-.127f),9,68,.09f),
        (CarClass.MonsterTruck,_)=>new(new(0,2.91f,.041f),10,72,.09f),
        (CarClass.StadiumTruck,_)=>new(new(-.325f,1.834f,.041f),8,71,.08f),
        (CarClass.Truck,_)=>new(new(-.496f,2.175f,-.749f),9,68,.09f),
        (CarClass.ClioCup,_)=>new(new(-.341f,1.18f,.08f),6,68,.08f),
        (CarClass.FunCup,_)=>new(new(0,1.145f,.068f),7,73,.08f),
        _=>new(new(-.362f,1.125f,.154f),6,68,.08f)
    };
    ShaderMaterial? _windowPaint;
    internal bool InCabin { get; private set; }

    internal void CabinView(bool mounted)
    {
        bool inside=mounted && _model!=CarClass.Formula;
        if(InCabin==inside) return;
        InCabin=inside;
        if(_pilot!=null) _head.Visible=!inside;
        _windowPaint?.SetShaderParameter("interior_view",inside);
        _paint.SetShaderParameter("cabin",inside);
    }

    // Filtered loads in g. RoadRotation already supplies the slope and banking.
    // The chassis carries the full kerb height, so add only a small pitch impulse.
    internal static Vector2 MountLoad(float lateral,float longitudinal,float altitude)=>new(
        Mathf.Clamp(longitudinal*.28f-Mathf.Clamp(altitude,0,.08f)*3.5f,-.95f,.95f),
        Mathf.Clamp(lateral*.32f,-1.15f,1.15f));

    internal void MountLens(Camera3D camera,Vector2 load=default)
    {
        var mount=CameraMount;
        camera.SetPerspective(mount.Fov,mount.Near,2500);
        var attitude=new Basis(Vector3.Right,Mathf.DegToRad(load.X-mount.Pitch))
            *new Basis(Vector3.Back,Mathf.DegToRad(load.Y));
        camera.GlobalTransform=_chassis.GlobalTransform*new Transform3D(attitude,mount.Eye);
    }
}

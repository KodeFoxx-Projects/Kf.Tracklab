using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

// Positions and velocities in world metres and m/s. Load is estimated normal
// force in newtons. Longitudinal slip is negative under braking (-1 locked),
// lateral slip positive towards the right of the tyre, both dimensionless.
internal readonly record struct WheelPatch(V Position,V Velocity,float Load,float LongitudinalSlip,
    float LateralSlip,float Water,Surface Surface,WheelDamage Damage)
{
    internal bool Locked=>LongitudinalSlip<=-.92f && Load>0;
    internal bool Rubber=>Damage is WheelDamage.Intact or WheelDamage.Punctured;
    internal float Scrub=>!Rubber || Load<=0 || Surface is Surface.Grass or Surface.Gravel or Surface.Pit ? 0 :
        Math.Clamp(Math.Max(Math.Abs(LongitudinalSlip)*1.24f,Math.Abs(LateralSlip)*5.5f),0,1);
}

public sealed partial class HotLap
{
    readonly WheelPatch[] _patches=new WheelPatch[4];
    internal WheelPatch Patch(int corner)=>_patches[corner];
    readonly double[] _wheelTravel=new double[4];
    internal double WheelTravel(int corner)=>_wheelTravel[corner];

    // Resolve the bicycle model's two axle budgets into four contact patches
    // after pedal assistance. The wheel-speed estimate drives sound and
    // rubber only, so it cannot change the path or double-count a grip loss.
    void UpdateWheelPatches(float dt,float mass,float normal,float height,float lateral,
        float curvature,float fx,float fy,float rx,float ry,float frontGrip,float rearGrip,float roadGrip)
    {
        if(_predictingCrash) return;
        float speed=Speed;
        float spacing=.84f*_car.HalfWidth;
        float transfer=Math.Clamp(lateral*height/(2*spacing*normal),-.43f,.43f);
        var right=SurfaceMap.Right(Forward);
        bool centre=Math.Abs(_road.Offset)+_car.TyreReach+SurfaceMap.WhiteLineInner<_halfWidth && Surface==Surface.Asphalt;
        float rolling=Math.Clamp((speed-2)/4,0,1);
        for(int i=0;i<4;i++)
        {
            bool front=i<2;
            float side=(i&1)==0?-1:1;
            float x=spacing*side,z=(front?.5f:-.5f)*_car.Wheelbase;
            var point=Position+Forward*z+right*x;
            float along=_velocity-YawRate*x,across=SideSpeed+YawRate*z;
            var velocity=Forward*along+right*across;
            Surface surface=Surface.Asphalt;
            float water=0;
            if(!centre || _water!=null)
            {
                var road=SurfaceMap.Project(_layout.Road,point,_road.Index);
                if(!centre) surface=_map.At(road,_map.PitContact(point,_pit.Index));
                water=WaterAt(road.Distance,road.Offset);
            }
            var damage=Wheel(i);
            float fraction=.5f-side*transfer;
            float load=mass*normal*(front?FrontLoadShare:1-FrontLoadShare)*fraction;
            if(damage is WheelDamage.Detached or WheelDamage.Hanging) load=0;
            float longitudinal=0,slip=0;
            if(load>0 && rolling>0)
            {
                // Brake torque is shared across the axle even when the inside
                // tyre unloads. Surface friction and the tyre's remaining
                // lateral budget determine how much it can transmit.
                float scale=_car.Patch(surface).grip/Math.Max(.1f,roadGrip);
                if(_water!=null) scale*=TyreSetup.Select(_class,Compound,water).Grip/_rubber.Grip;
                float limit=Math.Max(.01f,(front?frontGrip:rearGrip)*fraction*scale);
                float lateralUse=(front?fy:ry)*fraction/limit;
                float drive=(front?fx:rx)*.5f;
                float capacity=limit*MathF.Sqrt(Math.Max(0,1-lateralUse*lateralUse));
                float excess=Math.Max(0,Math.Abs(drive)-capacity);
                float previous=_patches[i].LongitudinalSlip;
                float target=Math.Clamp(drive/limit,-1,1)*.11f;
                // Tyre inertia delays a lock, and the wheel spins back up
                // after the driver releases the brake.
                longitudinal=excess>.001f ? previous+MathF.CopySign(dt*excess*30/Math.Max(5,speed),drive) :
                    float.Lerp(previous,target,Math.Min(1,dt*22));
                longitudinal=Math.Clamp(longitudinal,-1,1)*rolling;
                float rack=front?curvature*_car.Wheelbase:0;
                float sideSpeed=(across-along*rack)/MathF.Sqrt(1+rack*rack);
                slip=rolling*Math.Clamp(sideSpeed/Math.Max(4,Math.Abs(along))-.063f*Math.Clamp(lateralUse,-1,1),-1,1);
            }
            if(load>0) _wheelTravel[i]+=along*dt*(1+longitudinal);
            _patches[i]=new(point,velocity,load,longitudinal,slip,water,surface,damage);
        }
    }

    float PatchScrub()
    {
        float peak=0;
        foreach(var patch in _patches) peak=Math.Max(peak,patch.Scrub);
        return peak;
    }
}

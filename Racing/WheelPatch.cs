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
    // Let the tread flex under normal load. At full lateral grip the
    // .063 slip ratio gives a faint .18 cue, below the .24 mark threshold.
    internal float Scrub=>!Rubber || Load<=0 || Surface is Surface.Grass or Surface.Gravel or Surface.Pit ? 0 :
        Math.Clamp(Math.Max((Math.Abs(LongitudinalSlip)-.06f)*1.5f,(Math.Abs(LateralSlip)-.045f)*10),0,1);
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
        bool centre=Math.Abs(_road.Offset)+_car.TyreReach+SurfaceMap.WhiteLineInner<_halfWidth-SurfaceMap.Inset(_layout,_road) && Surface==Surface.Asphalt;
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
            Contact road=default;
            if(!centre || _water!=null || RubberActive)
            {
                road=SurfaceMap.Project(_layout.Road,point,_road.Index);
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
                float scale=_car.Patch(surface).grip/Math.Max(.1f,roadGrip);
                if(_water!=null || RubberActive) scale*=SurfaceGrip(water,RubberAt(road.Distance,road.Offset))/_rubber.Grip;
                float limit=Math.Max(.01f,(front?frontGrip:rearGrip)*fraction*scale);
                float lateralUse=(front?fy:ry)*fraction/limit;
                // Distribute usable axle force by load and split any excess
                // evenly. Brake pressure stays equal across the axle, so the
                // unloaded tyre can still lock on a kerb or painted stripe.
                float axle=front?fx:rx;
                float utilisation=front?FrontUtilisation:RearUtilisation;
                bool braking=axle<0 && AppliedBrake>0;
                float drive=axle*(braking ? .5f : .5f+(fraction-.5f)/Math.Max(1,utilisation));
                float use=drive/limit;
                float demand=MathF.Sqrt(use*use+lateralUse*lateralUse);
                float excess=braking ? Math.Max(0,-drive-limit*MathF.Sqrt(Math.Max(0,1-lateralUse*lateralUse))) :
                    Math.Abs(drive)*(1-1/Math.Max(1,demand));
                float previous=_patches[i].LongitudinalSlip;
                float target=Math.Clamp(use,-1,1)*.11f;
                float response=Math.Min(1,dt*22);
                if(excess<=.001f) longitudinal=float.Lerp(previous,target,response);
                else
                {
                    // Inertia delays lockup. Under power the wheel can only
                    // overspeed by the ratio of requested to available force.
                    float change=dt*excess*30/Math.Max(5,speed);
                    longitudinal=drive<0?previous-change:
                        Math.Min(previous+change,float.Lerp(previous,target+demand-1,response));
                }
                longitudinal=Math.Clamp(longitudinal,-1,1)*rolling;
                // The bicycle model advances at the chassis centre. Each
                // patch rolls tangent to its own arc about the turn centre.
                float rack=curvature*z/(1-curvature*x);
                float sideSpeed=(across-along*rack)/MathF.Sqrt(1+rack*rack);
                slip=rolling*Math.Clamp(sideSpeed/Math.Max(4,Math.Abs(along))-.063f*lateralUse,-1,1);
            }
            if(load>0) _wheelTravel[i]+=along*dt*(1+longitudinal);
            _patches[i]=new(point,velocity,load,longitudinal,slip,water,surface,damage);
            if(RubberActive) LeaveDeposit(road,_patches[i],dt);
        }
    }

    float PatchScrub()
    {
        float peak=0;
        foreach(var patch in _patches) peak=Math.Max(peak,patch.Scrub);
        return peak;
    }
}

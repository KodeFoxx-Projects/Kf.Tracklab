using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

// Positions and velocities in world metres and m/s. Load is estimated normal
// force in newtons. Longitudinal slip is negative under braking (-1 locked),
// lateral slip positive towards the right of the tyre, both dimensionless.
internal readonly record struct WheelPatch(V Position,V Velocity,float Load,float LongitudinalSlip,
    float LateralSlip,float Water,Surface Surface,WheelDamage Damage)
{
    internal float Utilisation { get; init; }
    internal float SurfaceFactor { get; init; }
    internal float Joint { get; init; }
    internal bool Locked=>LongitudinalSlip<=-.92f && Load>0;
    internal bool Rubber=>Damage is WheelDamage.Intact or WheelDamage.Punctured;
    // Let the tread flex under normal load. At full lateral grip the
    // .063 slip ratio gives a faint .18 cue, below the .24 mark threshold.
    internal float Scrub=>!Rubber || Load<=0 || Surface is Surface.Grass or Surface.Gravel or Surface.Pit ? 0 :
        Math.Clamp(Math.Max((Math.Abs(LongitudinalSlip)-.06f)*1.5f,(Math.Abs(LateralSlip)-.045f)*10),0,1);
}

public sealed partial class HotLap
{
    WheelPatch[] _patches=new WheelPatch[4];
    internal WheelPatch Patch(int corner)=>_patches[corner];
    readonly double[] _wheelTravel=new double[4];
    internal double WheelTravel(int corner)=>_wheelTravel[corner];

    // Past the peak of the slip curve, sliding rubber loses grip. Use last
    // tick's signed wheel speed so releasing the brake can spin it up again.
    // The dry and wet tails are gameplay estimates, not measured tyre data.
    static float SlidingGrip(in WheelPatch patch)
    {
        if (!patch.Rubber || patch.Load <= 0) return 1;
        float slide = Math.Clamp((-patch.LongitudinalSlip - .14f) / .78f, 0, 1);
        return 1 - (.12f + .08f * patch.Water) * slide * slide * (3 - 2 * slide);
    }

    // The axle budget already contains mean road grip. Split it back into
    // left/right limits before saturation, then return the net force scale.
    // An imbalance produces a moment even under a straight steering rack.
    float BrakingScale(int first, float use, float demand, float left, float right, ref float yaw)
    {
        float mean = (left + right) * .5f;
        float required = Math.Max(.0001f, use * mean);
        float l = Math.Min(1, left * SlidingGrip(_patches[first]) / required);
        float r = Math.Min(1, right * SlidingGrip(_patches[first+1]) / required);
        yaw += .5f * demand * (l - r);
        return .5f * (l + r);
    }

    // Resolve the bicycle model's two axle budgets into four contacts.
    void UpdateWheelPatches(float dt,float mass,float normal,float height,float lateral,
        float curvature,float fx,float fy,float rx,float ry,float frontGrip,float rearGrip,float roadGrip)
    {
        float speed=Speed;
        float spacing=_car.HalfTrack;
        float transfer=Math.Clamp(lateral*height/(2*spacing*normal),-.43f,.43f);
        var right=SurfaceMap.Right(Forward);
        bool centre=Math.Abs(_road.Offset)+_car.TyreReach+SurfaceMap.WhiteLineInner<RoadHalf-SurfaceMap.Inset(_layout,_road) && Surface==Surface.Asphalt;
        float rolling=Math.Clamp((speed-2)/4,0,1);
        bool slabs=_jointed && _state==State.Running && speed>2;
        float pairGrip=0;
        var roadRight=SurfaceMap.Right(_road.Forward);
        float trackLen=_layout.Length;
        for(int i=0;i<4;i++)
        {
            bool front=i<2;
            // Both wheels use the previous step's joint response.
            if((i&1)==0) pairGrip=WheelGrip(i)+WheelGrip(i+1);
            float side=(i&1)==0?-1:1;
            float x=spacing*side,z=(front?.5f:-.5f)*_car.Wheelbase;
            var point=Position+Forward*z+right*x;
            float along=_velocity-YawRate*x,across=SideSpeed+YawRate*z;
            var velocity=Forward*along+right*across;
            Surface surface=Surface.Asphalt;
            float water=0;
            Contact road=default;
            if(!centre || slabs)
            {
                road=SurfaceMap.Project(_layout.Road,point,_road.Index);
                if(!centre) surface=_map.At(road,_map.PitContact(point,_pit.Index));
                water=WaterAt(road.Distance,road.Offset);
            }
            else if(_water!=null || RubberActive)
            {
                V rel=point-Position;
                float dist=_road.Distance+V.Dot(rel,_road.Forward);
                if(trackLen>0) dist=(dist%trackLen+trackLen)%trackLen;
                float off=_road.Offset+V.Dot(rel,roadRight);
                road=_road with { Distance=dist, Offset=off };
                water=WaterAt(dist,off);
            }
            var damage=Wheel(i);
            float fraction=.5f-side*transfer;
            float load=mass*normal*(front?FrontLoadShare:1-FrontLoadShare)*fraction;
            if(damage is WheelDamage.Detached or WheelDamage.Hanging) load=0;
            float longitudinal=0,slip=0,used=0;
            float factor=_car.Patch(surface,_circuit.DirtCourse).grip;
            if(_water!=null || RubberActive) factor*=SurfaceGrip(water,RubberAt(road.Distance,road.Offset));
            else factor*=_rubber.Grip;
            if(load>0 && rolling>0)
            {
                float local=WheelGrip(i);
                float ratio=2*local/Math.Max(.01f,pairGrip);
                float scale=ratio*factor/Math.Max(.01f,roadGrip*_rubber.Grip);
                float limit=Math.Max(.01f,(front?frontGrip:rearGrip)*fraction*scale);
                float lateralUse=(front?fy:ry)*fraction/limit;
                // Equal direct brake pressure lets the unloaded tyre lock.
                // The pedal regulator biases pressure towards the loaded wheel.
                float axle=front?fx:rx;
                float utilisation=front?FrontUtilisation:RearUtilisation;
                bool braking=axle<0 && AppliedBrake>0;
                float drive=axle*(braking ? (BrakeLimited ? fraction : .5f) :
                    .5f+(fraction-.5f)/Math.Max(1,utilisation));
                float use=drive/limit;
                float demand=MathF.Sqrt(use*use+lateralUse*lateralUse);
                used=Math.Min(1,demand)*rolling;
                float excess=braking ? Math.Max(0,-drive-limit*MathF.Sqrt(Math.Max(0,1-lateralUse*lateralUse))) :
                    Math.Abs(drive)*(1-1/Math.Max(1,demand));
                float previous=_patches[i].LongitudinalSlip;
                float target=Math.Clamp(use,-1,1)*.11f;
                float response=Math.Min(1,dt*22);
                // Lift-off drag alone cannot keep a released brake locked.
                if(excess<=.001f || drive<0 && !braking) longitudinal=float.Lerp(previous,target,response);
                else
                {
                    // Inertia delays lockup. Under power the wheel can only
                    // overspeed by the ratio of requested to available force.
                    float change=dt*excess*30/Math.Max(5,speed);
                    longitudinal=drive<0?previous-change:
                        Math.Min(previous+change,float.Lerp(previous,target+demand-1,response));
                }
                longitudinal=Math.Clamp(longitudinal,-1,1)*rolling;
                // Patch velocity is relative to the centre trajectory, so
                // use the difference of the axle tangents (curvature times
                // wheelbase). Rear countersteer is already included here.
                float rack=curvature*z/(1-curvature*x);
                float sideSpeed=(across-along*rack)/MathF.Sqrt(1+rack*rack);
                slip=rolling*Math.Clamp(sideSpeed/Math.Max(4,Math.Abs(along))-.063f*lateralUse,-1,1);
            }
            if(load>0 && !_predictingCrash) _wheelTravel[i]+=along*dt*(1+longitudinal);
            float joint=slabs && load>0 && surface is Surface.Asphalt or Surface.WhiteLine ? SlabPulse(road,speed) : 0;
            _patches[i]=new(point,velocity,load,longitudinal,slip,water,surface,damage)
                { Utilisation=used, SurfaceFactor=factor, Joint=joint };
            if(RubberActive && !_predictingCrash) LeaveDeposit(road,_patches[i],dt);
        }
    }

    float PatchScrub()
    {
        float peak=0;
        foreach(var patch in _patches) peak=Math.Max(peak,patch.Scrub);
        return peak;
    }
}

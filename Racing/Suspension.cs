using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    // Game tuning. Effective heave frequency (Hz), damping ratio, usable bump
    // travel (m). Cab motion on the truck is separate from axle suspension.
    readonly record struct Ride(float Hz,float Damping,float Travel);
    Ride Suspension => _class switch
    {
        CarClass.Formula=>new(5,.78f,.035f),
        CarClass.GT=>new(3.4f,.72f,.065f),
        CarClass.M2CS=>new(2.8f,.68f,.080f),
        CarClass.ClioCup=>new(2.5f,.66f,.090f),
        CarClass.Truck=>new(2.1f,.60f,.135f),
        _=>throw new ArgumentOutOfRangeException(nameof(_class))
    };

    internal float Lift { get; private set; }
    internal float FlightPitch { get; private set; }
    internal float FlightRoll { get; private set; }
    internal float Compression { get; private set; }
    float _verticalSpeed, _bumpSpeed;
    V _flightVelocity;

    // Filter the actual cross-section over an 8 m approach and departure.
    // Avoid deriving acceleration from individual ~2 m mesh joints. On a
    // changing bank, the two edges can have opposite vertical curvature.
    (float height,float roll) RoadProfileAt(float d)
    {
        var road=_layout.Road;
        d=Wrap(d);
        int i=SurfaceMap.Interval(road,d);
        ref readonly var a=ref road[i];
        ref readonly var b=ref road[i+1];
        float t=(d-a.Distance)/Math.Max(.0001f,b.Distance-a.Distance);
        return (float.Lerp(a.Height,b.Height,t),-MathF.Tan(float.Lerp(a.Banking,b.Banking,t)*DegreesToRadians));
    }

    float FloorHeight(Contact at)
    {
        var road=_layout.Road;
        return float.Lerp(road[at.Index].HeightAtOffset(at.Offset),road[at.Index+1].HeightAtOffset(at.Offset),at.Fraction);
    }

    bool VerticalStep(float dt,float cosine,float rollCos,ref float normalGrip)
    {
        if(Lift>0)
        {
            Fly(dt);
            return true;
        }
        var spring=Suspension;
        float omega=2*MathF.PI*spring.Hz;
        if(Compression!=0 || _bumpSpeed!=0)
        {
            float bump=omega*(omega*Compression+2*spring.Damping*_bumpSpeed);
            _bumpSpeed-=dt*bump;
            Compression=Math.Clamp(Compression+dt*_bumpSpeed,-spring.Travel,spring.Travel);
            if(Math.Abs(Compression)<.00005f && Math.Abs(_bumpSpeed)<.001f) Compression=_bumpSpeed=0;
            normalGrip+=_car.Grip*Math.Clamp(bump/Gravity,-.25f,1);
        }
        if(_state!=State.Running || !_hasVerticalProfile || OnPitLane || _spinning || Speed<4 || Math.Abs(_road.Offset)>RoadHalf+1) return false;
        const float span=8;
        if(_layout.Length<=2*span) return false;
        var (h0,b0)=RoadProfileAt(_road.Distance-span);
        var (h2,b2)=RoadProfileAt(_road.Distance+span);
        float offset=_road.Offset;
        float before=h0+b0*offset,after=h2+b2*offset,now=FloorHeight(_road);
        var velocity=Forward*(_velocity*cosine)+SurfaceMap.Right(Forward)*SideSpeed;
        float along=V.Dot(velocity,_road.Forward),across=V.Dot(velocity,SurfaceMap.Right(_road.Forward));
        float bend=(before+after-2*now)/(span*span);
        float rise=along*along*bend+along*across*(b2-b0)/span;
        if(rise==0) return false;
        float support=normalGrip+_car.Grip*(rise*cosine*rollCos/Gravity);
        if(support>0 || RedStop)
        {
            normalGrip=Math.Clamp(support,.02f*_car.Grip,normalGrip+_car.Grip);
            return false;
        }

        // A tyre cannot pull the car down. Carry the tangent velocity into
        // free flight and intersect the road again at the actual new offset.
        _verticalSpeed=along*(after-before)/(2*span)-across*MathF.Tan(Banking*DegreesToRadians);
        // The filtered curvature can turn negative just before a mesh
        // joint. Keep contact if the next surface still supports the car.
        var ahead=SurfaceMap.Project(_layout.Road,Position+velocity*dt,_road.Index);
        if(now-FloorHeight(ahead)+dt*(_verticalSpeed-.5f*Gravity*GripWithDamage(Speed)/_car.Grip*dt)<=0)
        {
            normalGrip=.02f*_car.Grip;
            return false;
        }
        FlightPitch=MathF.Atan2(_verticalSpeed,Math.Max(1,Speed));
        FlightRoll=-CarRoll;
        _flightVelocity=velocity;
        Fly(dt);
        return true;
    }

    void Fly(float dt)
    {
        float floor=FloorHeight(_road);
        float gravity=Gravity*GripWithDamage(Speed)/_car.Grip;
        float drag=_car.Power/(_car.TopSpeed*_car.TopSpeed*_car.TopSpeed)/(_car.Mass+_car.FuelMass*Fuel);
        _flightVelocity*=Math.Max(0,1-dt*drag*_flightVelocity.Length());
        Position+=dt*_flightVelocity;
        var (s,c)=MathF.SinCos(dt*YawRate);
        Forward=V.Normalize(Forward*c+SurfaceMap.Right(Forward)*s);
        _velocity=V.Dot(_flightVelocity,Forward);
        SideSpeed=V.Dot(_flightVelocity,SurfaceMap.Right(Forward));
        var contact=SurfaceMap.Project(_layout.Road,Position,_road.Index);
        float delta=dt*(_verticalSpeed-.5f*gravity*dt)+(floor-FloorHeight(contact));
        _verticalSpeed-=gravity*dt;
        // Pitch follows the free trajectory rather than the road underneath.
        FlightPitch=float.Lerp(FlightPitch,MathF.Atan2(_verticalSpeed,Math.Max(1,_flightVelocity.Length())),Math.Min(1,dt*4));
        Lift=Math.Max(0,Lift+delta);
        AppliedThrottle=AppliedBrake=Slip=FrontUtilisation=RearUtilisation=0;
        BrakeLimited=TractionLimited=false;
        for(int i=0;i<4;i++)
        {
            var arm=Forward*((i<2?.5f:-.5f)*_car.Wheelbase)+SurfaceMap.Right(Forward)*((i%2==0?-.84f:.84f)*_car.HalfWidth);
            _patches[i]=_patches[i] with {Position=Position+arm,Velocity=_flightVelocity+SurfaceMap.Right(arm)*YawRate,
                Load=0,Utilisation=0,LongitudinalSlip=0,LateralSlip=0,Joint=0};
            if(!_predictingCrash) _wheelTravel[i]+=dt*_velocity;
        }
        if(Lift>0) return;

        _bumpSpeed=Math.Max(0,-delta/dt);
        _verticalSpeed=0;
        // Only a landing that exhausts suspension energy capacity adds stress.
        var spring=Suspension;
        float limit=2*MathF.PI*spring.Hz*spring.Travel*(1+spring.Damping);
        float excess=Math.Max(0,_bumpSpeed*_bumpSpeed/(limit*limit)-1);
        if(excess>0) AddKerbStress(.18f*excess,contact.Offset<0?0:1);
    }
}

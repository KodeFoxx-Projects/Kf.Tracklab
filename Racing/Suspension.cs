using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    // Game tuning. Effective heave frequency (Hz), damping ratio, usable bump
    // travel (m). Cab motion on the truck is separate from axle suspension.
    readonly record struct Ride(float Hz,float Damping,float Travel,float Droop=0);
    Ride Suspension => _class switch
    {
        CarClass.Formula=>new(5,.78f,.035f),
        CarClass.GT=>new(3.4f,.72f,.065f),
        CarClass.M2CS=>new(2.8f,.68f,.080f),
        CarClass.ClioCup=>new(2.5f,.66f,.090f),
        CarClass.FunCup=>new(2.65f,.67f,.085f),
        CarClass.Truck=>new(2.1f,.60f,.135f),
        // Effective wheel travel, not a measured damper motion ratio. The
        // stadium heave combines .457 m front and .610 m rear wheel travel.
        CarClass.MonsterTruck=>new(1.65f,.73f,.45f,.30f),
        CarClass.StadiumTruck=>new(1.9f,.69f,.315f,.2185f),
        _=>throw new ArgumentOutOfRangeException(nameof(_class))
    };

    internal float Lift { get; private set; }
    internal float FlightPitch { get; private set; }
    internal float FlightRoll { get; private set; }
    internal float Compression { get; private set; }
    float _verticalSpeed, _bumpSpeed;
    V _flightVelocity, _flightHeight;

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
            Compression=Math.Clamp(Compression+dt*_bumpSpeed,spring.Droop>0?-spring.Droop:-spring.Travel,spring.Travel);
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
        float rise=dt*(_verticalSpeed-.5f*gravity*dt);
        _flightHeight=new(floor+Lift,floor+Lift+rise);
        float delta=rise+(floor-FloorHeight(contact));
        _verticalSpeed-=gravity*dt;
        // Pitch follows the free trajectory rather than the road underneath.
        float pitchSpeed=Math.Max(1,_flightVelocity.Length());
        // A wheel snag can stop forward motion in one tick. Keep some of
        // the approach speed for pitch only, otherwise the near-vertical
        // trajectory rotates the same axle back into the bar on every step.
        if(_impactCooldown>0 && LastBarrierHit.Material==BarrierMaterial.Modular)
            foreach(var bar in _layout.JumpBars)
                if(V.Distance(LastBarrierHit.Point,bar.Center)<=bar.HalfWidth+JumpBar.HalfDepth)
                    pitchSpeed=Math.Max(pitchSpeed,.5f*LastBarrierHit.Incoming.Length());
        FlightPitch=float.Lerp(FlightPitch,MathF.Atan2(_verticalSpeed,pitchSpeed),Math.Min(1,dt*4));
        Lift=Math.Max(0,Lift+delta);
        AppliedThrottle=AppliedBrake=Slip=FrontUtilisation=RearUtilisation=0;
        BrakeLimited=TractionLimited=false;
        for(int i=0;i<4;i++)
        {
            var arm=Forward*((i<2?.5f:-.5f)*_car.Wheelbase)+SurfaceMap.Right(Forward)*(i%2==0?-_car.HalfTrack:_car.HalfTrack);
            _patches[i]=_patches[i] with {Position=Position+arm,Velocity=_flightVelocity+SurfaceMap.Right(arm)*YawRate,
                Load=0,Utilisation=0,LongitudinalSlip=0,LateralSlip=0,Joint=0};
            if(!_predictingCrash) _wheelTravel[i]+=dt*_velocity;
        }
        var spring=Suspension;
        if(Lift>0)
        {
            // Unloaded long-travel axles extend towards the droop stop.
            // Keep the extension on touchdown so short hops and landings
            // share the same continuous spring pose as the airborne frame.
            if(spring.Droop>0)
            {
                float omega=2*MathF.PI*spring.Hz;
                _bumpSpeed-=dt*omega*(omega*(Compression+spring.Droop)+2*spring.Damping*_bumpSpeed);
                Compression=Math.Clamp(Compression+dt*_bumpSpeed,-spring.Droop,spring.Travel);
                if(Compression<=-spring.Droop) _bumpSpeed=0;
            }
            return;
        }

        _bumpSpeed=Math.Max(0,-delta/dt);
        _verticalSpeed=0;
        // Only a landing that exhausts suspension energy capacity adds stress.
        float limit=2*MathF.PI*spring.Hz*spring.Travel*(1+spring.Damping);
        if(spring.Droop>0)
        {
            // Compare the flying wheel plane with the road under each tyre.
            // A missing corner cannot take the initial load. Transfer its
            // share to the tyres within compression reach of first contact.
            Span<float> gap=stackalloc float[4];
            int first=-1;
            float pitch=MathF.Sin(FlightPitch)*_car.Wheelbase*.5f;
            float roll=MathF.Sin(FlightRoll)*_car.HalfTrack;
            for(int i=0;i<4;i++)
            {
                if(Wheel(i) is WheelDamage.Detached or WheelDamage.Hanging)
                {
                    gap[i]=float.PositiveInfinity;
                    continue;
                }
                var patch=SurfaceMap.Project(_layout.Road,_patches[i].Position,contact.Index);
                gap[i]=(i<2?pitch:-pitch)+(i%2==0?-roll:roll)-FloorHeight(patch);
                if(first<0 || gap[i]<gap[first]) first=i;
            }
            if(first<0) return;
            float support=0;
            for(int i=0;i<4;i++)
            {
                float travel=spring.Travel;
                if(_class==CarClass.StadiumTruck) travel=i<2?.27f:.36f;
                if(i==SuspensionWheel || Wheel(i)!=WheelDamage.Intact) travel*=.55f;
                float usable=Math.Max(0,travel-(gap[i]-gap[first]));
                support+=usable*usable;
            }
            float capacity=2*MathF.PI*spring.Hz*(1+spring.Damping)*.5f*MathF.Sqrt(support);
            float overload=_bumpSpeed*_bumpSpeed/(capacity*capacity)-1;
            if(overload>0) AddKerbStress(.42f*overload,first%2,first);
            return;
        }
        float excess=Math.Max(0,_bumpSpeed*_bumpSpeed/(limit*limit)-1);
        if(excess>0) AddKerbStress(.18f*excess,contact.Offset<0?0:1);
    }
}

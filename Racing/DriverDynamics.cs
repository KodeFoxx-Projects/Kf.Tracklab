using System;
using System.Numerics;

namespace TrackLab;

public sealed partial class HotLap
{
    /// <summary>Acceleration in the car frame, in standard gravities. Positive is rightwards.</summary>
    public float LateralG { get; private set; }
    /// <summary>Positive towards the nose, negative towards the rear, including reverse.</summary>
    public float LongitudinalG { get; private set; }
    /// <summary>Highest combined longitudinal and lateral acceleration since leaving the box.</summary>
    public float PeakG { get; private set; }
    /// <summary>AI's signed departure from the planned target, in metres to the right.</summary>
    public float DriverError { get; private set; }
    public int DriverMistakes { get; private set; }
    private bool _missingApex;

    // Visual travel of the sprung truck body about the axle line. The
    // kerb lifts the loaded wheels on one side. A barrier impulse gives
    // the body angular velocity, then the mounts damp the rebound.
    internal float CabRoll { get; private set; }
    float _cabVelocity;
    int _cabImpact;

    internal const float OffRoadRollLimit=.09f;
    float _bodyPitchLoad, _bodyPitchVelocity;

    // The chassis follows load transfer at physics frequency. Keep the
    // sprung response separate from the tyre forces that caused it.
    void OffRoadSuspension(float dt)
    {
        float fl=Patch(0).Load, fr=Patch(1).Load, rl=Patch(2).Load, rr=Patch(3).Load;
        // Both axles share the same lateral transfer. Use an intact pair so
        // a missing wheel doesn't counteract the broken corner's collapse.
        float transfer=fl>0 && fr>0 ? fl/(fl+fr)-.5f : rl>0 && rr>0 ? rl/(rl+rr)-.5f : 0;
        float roll=transfer*(_class==CarClass.MonsterTruck?.19f:.16f);
        float pitch=fl+fr+rl+rr>0 ? Math.Clamp(Vehicle.Balance(_class).front-FrontLoadShare,-.25f,.25f) : 0;
        var spring=Suspension;
        float omega=2*MathF.PI*spring.Hz;
        float Follow(float value,float target,ref float velocity)
        {
            velocity+=dt*omega*(omega*(target-value)-2*spring.Damping*velocity);
            return value+dt*velocity;
        }
        _bodyPitchLoad=Follow(_bodyPitchLoad,pitch,ref _bodyPitchVelocity);
        CabRoll=Math.Clamp(Follow(CabRoll,roll,ref _cabVelocity),-OffRoadRollLimit,OffRoadRollLimit);
    }

    void TruckSuspension(float dt)
    {
        float Raised(int i)=>Patch(i) is { Surface:Surface.Kerb, Load:>0 } ? 1 : 0;
        float kerb=Raised(1)-Raised(0)+Raised(3)-Raised(2);
        float target=Math.Clamp(.015f*LateralG+.009f*kerb,-.028f,.028f);
        if(ImpactCount!=_cabImpact)
        {
            _cabImpact=ImpactCount;
            var change=LastBarrierHit.Outgoing-LastBarrierHit.Incoming;
            float lateral=Vector2.Dot(change,SurfaceMap.Right(Forward));
            _cabVelocity+=Math.Clamp(lateral*.063f,-1.45f,1.45f);
        }
        // About 6 cm maximum movement per side, separate from a broken
        // suspension corner. None of this changes tyre loads or steering.
        _cabVelocity+=(180*(target-CabRoll)-15*_cabVelocity)*dt;
        CabRoll=Math.Clamp(CabRoll+dt*_cabVelocity,-.056f,.056f);
    }

    private bool _spinning;

    // Solve the two slipping axles in ground coordinates while the body
    // turns across its trajectory. Each lateral force opposes the motion
    // at its axle, including rotation about the centre of mass.
    void SlideAfterImpact(float dt,float front,float cosine,float gravity,float downhill,float coast,
        float frontGrip,float rearGrip,float curvature,ref float fx,ref float fy,ref float rx,ref float ry)
    {
        float speed=_velocity*cosine;
        float initialYaw=YawRate;
        float arm=(1-front)*_car.Wheelbase, tail=front*_car.Wheelbase;
        float angle=curvature*_car.Wheelbase;
        float c=1/MathF.Sqrt(1+angle*angle),s=c*angle;
        float frontSide=SideSpeed+initialYaw*arm;
        float along=speed*c+frontSide*s;
        float across=frontSide*c-speed*s;
        // Each pedal force consumes part of that axle’s grip circle.
        float Force(float slip,float speed,float capacity,ref float pedal)
        {
            if(RedStop)
            {
                // With the wheels locked, friction opposes the actual
                // motion of this axle, including the car's rotation.
                float drag=capacity/Math.Max(.5f,float.Hypot(speed,slip));
                pedal=-speed*drag;
                return -slip*drag;
            }
            if(pedal<0) pedal*=Math.Clamp(speed,-1,1);
            pedal=Math.Clamp(pedal,-capacity,capacity);
            float lateral=MathF.Sqrt(Math.Max(0,capacity*capacity-pedal*pedal));
            return -lateral*Math.Clamp(slip/(.8f+.075f*Math.Abs(speed)),-1,1);
        }
        float lateral=Force(across,along,frontGrip,ref fx);
        fy=fx*s+lateral*c;
        fx=fx*c-lateral*s;
        ry=Force(SideSpeed-initialYaw*tail,speed,rearGrip,ref rx);
        float inertia=(_car.Wheelbase*_car.Wheelbase+4*_car.HalfWidth*_car.HalfWidth)/12;
        float torque=arm*fy-tail*ry;
        YawRate+=dt*torque/inertia;
        float heading=(initialYaw+YawRate)*dt*.5f;
        var (sn,cs)=MathF.SinCos(heading);
        var right=SurfaceMap.Right(Forward);
        var previous=Forward*speed+right*SideSpeed;
        var velocity=previous+dt*(Forward*((fx+rx+gravity)*cosine)+right*(fy+ry+downhill));
        velocity*=Math.Max(0,1-dt*coast/Math.Max(.01f,velocity.Length()));
        if(RedStop)
        {
            // Keep the normal recovery guarantee on extreme downhill
            // layouts without clamping the sign of a backwards rebound.
            float limit=Math.Max(0,previous.Length()-2*dt);
            float next=velocity.Length();
            if(next>limit) velocity*=limit/next;
            if(velocity.LengthSquared()<.01f && Math.Abs(YawRate)<.1f)
            {
                velocity=Vector2.Zero;
                YawRate=0;
                _spinning=false;
            }
        }
        Position+=dt*.5f*(previous+velocity);
        Forward=Vector2.Normalize(Forward*cs+right*sn);
        SideSpeed=Vector2.Dot(velocity,SurfaceMap.Right(Forward));
        _velocity=Vector2.Dot(velocity,Forward)/cosine;
        Slip=Math.Max(Slip,Math.Clamp(Math.Abs(SideSpeed)/4,0,1));
        // Return to the ordinary tyre model only once the rear aligns
        // or the car is almost stopped. A backwards slide keeps its momentum.
        if(!RedStop && (velocity.LengthSquared()<1 || Math.Abs(SideSpeed)<1 && Math.Abs(YawRate)<.35f && _velocity>=-5))
            _spinning=false;
    }

    private float SteeringResponse(float target)
    {
        if (AutoDrive) return 52;
        // Build and release lock sooner in tight corners. Use current rack
        // travel so a brief key tap or a small correction starts as before.
        float low = RedStop || StagingCrash ? 0 :
            Math.Clamp((26 - Speed) / 8, 0, 1) * Math.Clamp((Math.Abs(Steering) - .20f) / .22f, 0, 1);
        float unwind = 16 + 14 * low;
        // A nudge past centre must unwind at least as fast as letting go.
        // Keep the existing rate for a large countersteer.
        if (target * Steering < 0) return Math.Max(20, unwind * Steering / (Steering - target));
        if (Math.Abs(target) < Math.Abs(Steering)) return unwind;
        float turnIn = 13 - 4 * Math.Min(1, Speed / 55) + 12 * low;
        if (Assist==DriveAssist.Off || RedStop || StagingCrash) return turnIn;

        // A slower turn-in than unwind biases small stick corrections toward
        // straight ahead. Match the rates for fine adjustments, tapering back
        // to the normal rate at large angles, on a sharp turn-in and at
        // manoeuvring speed.
        float margin = Math.Min(.375f - Math.Abs(target - Steering), .55f - Math.Abs(target));
        float fine = Math.Clamp(margin / .30f, 0, 1);
        return float.Lerp(turnIn, unwind, fine * Math.Clamp((Speed - 12) / 16, 0, 1)*AssistStrength);
    }

    private void ResetSuspension()
    {
        FlightPitch=FlightRoll=Lift=Compression=_verticalSpeed=_bumpSpeed=0;
        _bodyPitchLoad=_bodyPitchVelocity=CabRoll=_cabVelocity=0;
        _barStall=_barGap=0;
        _jumpRun=null;
        _flightVelocity=default;
    }

    private void ResetDynamics()
    {
        LateralG = LongitudinalG = PeakG = DriverError = 0;
        _spinning=false;
        _pitchLoad = YawRate = SideSpeed = FrontUtilisation = RearUtilisation = 0;
        JointImpact=_jointPitch=0;
        ResetSuspension();
        _cabImpact=ImpactCount;
        GamepadDriving = BrakeLimited = TractionLimited = false;
        keyGas=keyBrake=PadStick=0;
        Array.Clear(_patches);
        Array.Clear(_wheelTravel);
        _tractionCeiling=1;
        AppliedBrake = AppliedThrottle = 0;
        FrontLoadShare = Vehicle.Balance(_class).front;
        DriverMistakes = 0;
        _missingApex = false;
    }

    // Track coordinates are horizontal X,Y and elevation Z. The velocity includes
    // pitch so a change of slope is not itself reported as longitudinal braking.
    private Vector3 CarVelocity() => Vector3.Normalize(new Vector3(Forward, Grade)) * _velocity +
        new Vector3(SurfaceMap.Right(Forward),0)*SideSpeed;

    private void MeasureDynamics(Vector3 previousVelocity, float dt)
    {
        var nose = Vector3.Normalize(new Vector3(Forward, Grade));
        var right = new Vector3(SurfaceMap.Right(Forward), 0);
        var acceleration = (nose * _velocity + right * SideSpeed - previousVelocity) / (dt * Gravity);
        LongitudinalG = Vector3.Dot(acceleration, nose);
        LateralG = Vector3.Dot(acceleration, right);
        float roll = CarRoll;
        if (roll != 0)
        {
            var (sin,cos) = MathF.SinCos(roll);
            LateralG = LateralG * cos - (1 + acceleration.Z) * sin;
        }
        if(_class==CarClass.Truck) TruckSuspension(dt);
        else if(_car.TyreWidth>0) OffRoadSuspension(dt);
        PeakG = Math.Max(PeakG, MathF.Sqrt(LongitudinalG * LongitudinalG + LateralG * LateralG));

        // A single correction spans many physics steps. Count the onset only.
        if (!AutoDrive) DriverError = 0;
        if (Math.Abs(DriverError) < .05f) _missingApex = false;
        if (!_missingApex && Math.Abs(DriverError) >= .15f)
        {
            ++DriverMistakes;
            _missingApex = true;
        }
    }
}

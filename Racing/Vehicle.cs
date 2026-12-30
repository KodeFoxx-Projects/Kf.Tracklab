using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum CarClass { Formula=0, GT=1, Truck=2, ClioCup=3, M2CS=4, MonsterTruck=5, StadiumTruck=6, FunCup=7 }
public enum RunPlan { LongRun, Push, Qualifying }

// SI units. Grip and downforce are expressed as available lateral acceleration
// at rest and the additional acceleration available at top speed respectively.
internal readonly record struct Vehicle(float Mass, float FuelMass, float Wheelbase, float HalfWidth,
    float Power, float DriveForce, float TopSpeed, float Grip, float Downforce, int Gears, float Pace,
    float ImpactResistance, bool FrontDrive=false, float KerbCompliance=0, bool OpenWheel=false,
    bool AllWheelDrive=false, float TyreWidth=0, float RearLock=0)
{
    public static Vehicle For(CarClass car) => car switch
    {
        CarClass.Formula => new(798, 100, 3.45f, 1, 745000, 13500, 96, 17.8f, 62, 8, 1.15f, 1, OpenWheel:true),
        CarClass.Truck => new(5300, 200, 3.7f, 1.2f, 810000, 24000, 46, 9.1f, 0, 10, .775f, 1.16f),
        // Original chassis. Reference engine outputs are 1,500 hp supercharged
        // and 600 hp naturally aspirated. Final drives and grip are game tuning.
        CarClass.MonsterTruck => new(5440, 110, 3.8f, 1.9f, 1118500, 56500, 40, 9.0f, 0, 2, .74f, 1.35f,
            KerbCompliance:.85f, AllWheelDrive:true, TyreWidth:1.09f, RearLock:.35f),
        CarClass.StadiumTruck => new(1360, 65, 2.94f, 1.125f, 447400, 10300, 58, 10.6f, 0, 3, .82f, 1.19f,
            KerbCompliance:.72f, TyreWidth:.318f),
        // Cup trim with driver. The power limits are 200 bhp on the Clio V
        // and 365 PS on the F87, with less aero than the GT field.
        CarClass.ClioCup => new(1120, 45, 2.579f, .9f, 149000, 7500, 62, 12.35f, .65f, 5, .89f, 1.09f,
            FrontDrive:true, KerbCompliance:.46f),
        CarClass.M2CS => new(1550, 59, 2.693f, .927f, 268000, 11000, 69.5f, 13.35f, 2.7f, 7, .955f, 1.12f,
            KerbCompliance:.16f),
        // UK 1.8-litre taster car, 130 bhp and five sequential gears.
        // Evo 3 dimensions approximate the shell. Grip and aero are game tuning.
        CarClass.FunCup => new(740, 46, 2.41f, .87f, 97000, 4600, 53, 11.6f, .95f, 5, .845f, 1.04f,
            KerbCompliance:.34f),
        _ => new(1320, 85, 2.8f, .98f, 455000, 11100, 80, 14.8f, 14.5f, 6, 1, 1.08f)
    };

    // Body overhang matters when a recovery crew swings the wreck onto the bed.
    internal static float HalfLengthFor(CarClass car) => car switch
    {
        CarClass.Truck => 3.16f,
        CarClass.MonsterTruck => 2.85f,
        CarClass.StadiumTruck => 2.35f,
        CarClass.GT => 2.45f,
        CarClass.ClioCup => 2.03f,
        CarClass.M2CS => 2.23f,
        CarClass.FunCup => 1.925f,
        _ => 2.63f
    };

    internal const float Gravity = 9.80665f;
    internal static float TyreRadius(CarClass car) => car switch
    {
        CarClass.Formula=>.36f, CarClass.GT=>.335f, CarClass.Truck=>.5f,
        CarClass.ClioCup=>.309f, CarClass.M2CS=>.325f, CarClass.FunCup=>.288f,
        CarClass.MonsterTruck=>.84f, CarClass.StadiumTruck=>.445f,
        _=>throw new ArgumentOutOfRangeException(nameof(car))
    };
    internal float HalfTrack => TyreWidth>0 ? HalfWidth-.5f*TyreWidth : .84f*HalfWidth;
    public static (float Min,float Max) CompressionRange(CarClass type) => type switch
    {
        CarClass.MonsterTruck => (-.30f,.45f),
        CarClass.StadiumTruck => (-.2185f,.315f),
        _ => (-.14f,.14f)
    };
    // Maximum centre offset at which a yawed car could still have a tyre
    // on the line. The four actual contacts decide whether it does.
    internal float TyreReach => float.Hypot(Wheelbase * .5f, HalfWidth);
    internal float TrackLimit(float halfWidth) => SurfaceMap.TrackEdge(halfWidth) + TyreReach;
    internal static float TyreFactor(float temperature, float wear) =>
        Math.Clamp(1 - .0032f * Math.Abs(temperature - 89) - .19f * wear, .58f, 1f);

    /// <summary>Can full throttle overcome gravity at the pit box on fresh tyres?</summary>
    public static bool CanLaunch(Layout layout, CarClass type, RunPlan plan,
        TyreCompound? compound = null, float wetness = 0,
        SessionMode mode = SessionMode.PracticeDay, float? startingFuel = null)
    {
        var pit = layout.Pit;
        if (pit.Length < 2 || pit[^1].Distance <= 0) return false;
        float distance = pit[^1].Distance * .5f;
        int i = SurfaceMap.Interval(pit, distance);
        float fraction = (distance - pit[i].Distance) / Math.Max(.0001f, pit[i+1].Distance - pit[i].Distance);
        float grade = pit[i].Grade + fraction * (pit[i+1].Grade - pit[i].Grade);
        if (grade <= 0) return true;

        // Match ResetCar's fuel and tyre temperature. At rest there is no
        // aerodynamic or rolling drag, and steering uses no lateral grip.
        float fuel = startingFuel ?? HotLap.FuelFor(layout, plan, mode);
        var car = For(type);
        float cosine = 1 / MathF.Sqrt(1 + grade * grade);
        float drive = Math.Min(car.DriveForce, car.Power) / (car.Mass + car.FuelMass * fuel);
        var rubber = TyreSetup.Select(type, compound ?? TyreOptions.Default(type), Math.Clamp(wetness, 0, 1));
        float grip = car.Grip * cosine * (mode == SessionMode.Hotlap ? 1 : TyreFactor(52 + (89 - rubber.Optimum), 0))
            * ContactPatch(Surface.Pit).grip * rubber.Grip;
        var (front,height,_) = Balance(type);
        float loadedFront = Math.Clamp(front - grade * height / car.Wheelbase, .18f, .82f);
        float drivenGrip = grip * (car.AllWheelDrive ? 1 : car.FrontDrive ? loadedFront : 1 - loadedFront);
        return Math.Min(drive, drivenGrip) > Gravity * grade * cosine;
    }

    // Tuned game thresholds in equivalent m/s. The nose absorbs part of a head-on
    // blow, whereas oblique hits load an exposed wheel and its suspension more directly.
    public (int damage, WheelDamage wheel, WheelDamage secondary, bool severe) Impact(float normalSpeed, float side)
    {
        float load = normalSpeed / ImpactResistance;
        float wheelLoad = load * (.75f + .35f * Math.Abs(side));
        // Exposed Formula uprights lack the protection of a wheel arch.
        float separation=OpenWheel?32:40;
        WheelDamage wheel = wheelLoad >= separation ? WheelDamage.Detached :
            wheelLoad >= 16 ? WheelDamage.Torn : WheelDamage.Intact;
        // A sufficiently hard strike spreads along the side or across the axle.
        // Retain the second rim until its own suspension threshold is reached.
        WheelDamage secondary = wheelLoad >= 49 ? WheelDamage.Detached :
            wheelLoad >= 45 ? WheelDamage.Torn : WheelDamage.Intact;
        int damage = load switch { >=72=>4, >=55=>3, >=22=>2, >=9=>1, _=>0 };
        return (damage, wheel, secondary, load > 39 || wheel == WheelDamage.Detached);
    }

    public float GripAt(float speed) => Grip + Downforce * speed * speed / (TopSpeed * TopSpeed);

    // Approximate static front weight and centre-of-mass height in metres.
    // The tall, front-heavy truck pitches much more under braking.
    internal static (float front,float height,float yawTime) Balance(CarClass car) => car switch
    {
        CarClass.Formula => (.455f,.30f,.026f),
        CarClass.Truck => (.585f,.94f,.054f),
        CarClass.MonsterTruck => (.50f,1.18f,.070f),
        CarClass.StadiumTruck => (.46f,.74f,.052f),
        CarClass.ClioCup => (.625f,.445f,.038f),
        CarClass.M2CS => (.516f,.495f,.039f),
        CarClass.FunCup => (.44f,.415f,.034f),
        _ => (.51f,.51f,.035f)
    };

    // Speed-sensitive steering lets a keyboard request full lock in a hairpin
    // without giving a single tap on a straight the same steering angle.
    const float SteeringReserve = 1.32f;
    // Lock values are tangents. The monster's opposite rear rack adds
    // about 19 degrees at parking speed and centres by 36 km/h.
    const float FrontLock=.70f;
    float RearLockAt(float speed)
    {
        if(RearLock==0) return 0;
        float t=Math.Clamp((10-Math.Abs(speed))/5,0,1);
        return RearLock*t*t*(3-2*t);
    }

    float LockCurvature(float speed)=>(FrontLock+RearLockAt(speed))/Wheelbase;
    public float MaxCurvature(float speed) =>
        Math.Min(LockCurvature(speed), SteeringReserve * GripAt(speed) / Math.Max(1f, speed * speed));

    // The same speed-limited demand steers the live and replay axles.
    // tan(front) - tan(rear) = wheelbase * requested curvature.
    internal (float Front,float Rear) SteerAngles(float steering,float speed)
    {
        float rear=RearLockAt(speed);
        float scale=Math.Clamp(steering,-1,1)*MaxCurvature(speed)*Wheelbase/(FrontLock+rear);
        return (MathF.Atan(scale*FrontLock),-MathF.Atan(scale*rear));
    }

    // Keep fine inputs and parking lock. At speed the extra steering travel
    // for recovery would demand 132% grip even with both pedals released.
    // Compress the outer stick range smoothly towards the loaded tyre limit.
    internal float PadSteering(float stick,float speed,float tyreFactor)
    {
        float curve=.34f*Math.Clamp((speed-8)/42,0,1);
        float input=stick*(1-curve+curve*stick*stick);
        if (speed<=8) return input;
        // A tight bend at 50 km/h is already tyre-limited. Blend away
        // parking lock as the speed rises, but keep the full range while
        // the rack itself limits the available lateral acceleration.
        float blend=Math.Clamp((speed-8)/2.5f,0,1);
        blend*=blend*(3-2*blend);
        float demand=Math.Min(SteeringReserve,LockCurvature(speed)*speed*speed/GripAt(speed));
        // A warm rain tyre at full water has about 0.78 of dry grip.
        // Keep full stick near that tyre's load instead of forcing dry
        // steering demand. A floor above half the reserve keeps the
        // response monotonic even on slicks in standing water.
        float limit=Math.Min(1,1.01f*Math.Clamp(tyreFactor,.72f,1.04f)/demand);
        return input/(1+blend*(1/limit-1)*input*input);
    }

    public static (float grip, float drag) ContactPatch(Surface surface) => surface switch
    {
        Surface.WhiteLine => (.82f, .19f),
        Surface.Kerb => (.74f, .8f),
        Surface.Grass => (.38f, 2.4f),
        Surface.Gravel => (.44f, 4.7f),
        Surface.Pit => (.88f, .21f),
        _ => (1f, .16f)
    };

    // More suspension travel keeps the tyre in contact across a kerb.
    // Wide off-road tread improves loose-surface traction without helping on paint.
    public (float grip,float drag) Patch(Surface surface,bool dirtCourse=false)
    {
        // Packed dirt replaces only the road bed. The pit apron, painted
        // lines, kerbs and outside runoff retain their own contact values.
        // Tuned friction multipliers and rolling deceleration in m/s².
        if(dirtCourse && surface==Surface.Asphalt)
            return AllWheelDrive ? (.88f,.51f) : TyreWidth>0 ? (.81f,.46f) : (.57f,.78f);
        var (grip,drag)=ContactPatch(surface);
        if(TyreWidth>0 && surface is Surface.Grass or Surface.Gravel)
        {
            float tread=AllWheelDrive?.56f:.38f;
            return (float.Lerp(grip,.93f,tread),float.Lerp(drag,.55f,tread));
        }
        return surface==Surface.Kerb && KerbCompliance>0
            ? (float.Lerp(grip,1,KerbCompliance),float.Lerp(drag,.16f,KerbCompliance))
            : (grip,drag);
    }
}

public sealed partial class HotLap
{
    private float _velocity, _reverseHold;
    private float _pitchLoad;
    internal bool GamepadDriving { get; set; }
    internal float PadStick { get; set; }
    float _tractionCeiling=1;
    internal bool BrakeLimited { get; private set; }
    internal bool TractionLimited { get; private set; }
    internal float AppliedBrake { get; private set; }
    internal float AppliedThrottle { get; private set; }

    // Reserve lateral force as the driver turns in. At full steering demand
    // keep some braking authority, then let the same friction circle as the
    // unassisted car resolve any remaining overload. Grip is per axle.
    static float PedalLimit(float grip,float lateral,float reserve,float minimumUse=0)
    {
        float use=Math.Clamp(Math.Abs(lateral)/Math.Max(.001f,grip),minimumUse,1);
        return .985f*grip*MathF.Sqrt(1-reserve*use*use);
    }
    public float FrontLoadShare { get; private set; }
    // Chassis and mounted camera only. Tyre force uses _pitchLoad directly.
    internal float PitchLoad => _state==State.Service ? 0 : (_car.TyreWidth>0?_bodyPitchLoad:_pitchLoad)+_jointPitch+TreadPitch;
    RoadFinish FinishAt(Contact contact) =>
        RoadPaving.At(_circuit,_layout.Road[contact.Index] with { Width=contact.Width },contact.Distance,contact.Offset);

    // Sample at audio cadence. Dry, uniform surfaces can skip projecting the
    // wheels during integration, so use the last actual contact positions.
    internal RoadFinish WheelFinish(int i) =>
        _state==State.Running && _patches[i].Surface is (Surface.Asphalt or Surface.WhiteLine)
        ? FinishAt(SurfaceMap.Project(_layout.Road,_patches[i].Position,_road.Index))
        : RoadFinish.Asphalt;
    internal float JointImpact { get; private set; }
    internal float JointReach => .5f*_car.Wheelbase*V.Dot(Forward,_road.Forward);
    readonly bool _jointed;
    float _jointPitch;

    float SlabPulse(Contact road,float speed)
    {
        float t=1-RoadPaving.JointDistance(road.Distance)/.55f;
        if(t<=0 || FinishAt(road)!=RoadFinish.Concrete) return 0;
        return t*t*(3-2*t)*Math.Min(1,(speed-2)/18);
    }

    void UpdateJoints(float dt)
    {
        if(!_jointed) return;
        // A wheel straddling a painted strip must not shake both sides.
        float front=.5f*(_patches[0].Joint+_patches[1].Joint);
        float rear=.5f*(_patches[2].Joint+_patches[3].Joint);
        JointImpact=Math.Max(front,rear);
        _jointPitch+=((front-rear)*.03f-_jointPitch)*Math.Min(1,dt*34);
    }
    public float YawRate { get; private set; }
    public float SideSpeed { get; private set; }
    public float FrontUtilisation { get; private set; }
    public float RearUtilisation { get; private set; }
    private float TyreGrip => TyreGripFactor * (1-.025f*Damage);
    private const float Gravity = Vehicle.Gravity;
    private const float DegreesToRadians = MathF.PI / 180;

    // Positive roll lowers the right edge in the forward track direction.
    // At a pit merge follow the apron as it transitions to the banked road.
    private bool OnPitLane => Surface == Surface.Pit && _pit.Index >= 0;
    public float Banking
    {
        get
        {
            bool pit=OnPitLane;
            var contact=pit?_pit:_road;
            var samples=pit?_layout.Pit:_layout.Road;
            float bank=float.Lerp(samples[contact.Index].Banking,samples[contact.Index+1].Banking,contact.Fraction);
            return pit || bank==0 || Math.Abs(contact.Offset)<=RoadHalf+3 ? bank : _map.VergeBank(contact,bank);
        }
    }

    private float CarRoll => Banking * DegreesToRadians * V.Dot(Forward, OnPitLane ? _pit.Forward : _road.Forward);

    // Grade is measured along the track. Steering across the slope reduces
    // its longitudinal component, and driving the other way reverses its sign.
    public float Grade
    {
        get
        {
            var contact = OnPitLane ? _pit : _road;
            var samples = OnPitLane ? _layout.Pit : _layout.Road;
            float start = samples[contact.Index].Grade;
            float slope = start + (samples[contact.Index + 1].Grade - start) * contact.Fraction;
            float grade = slope * V.Dot(Forward, contact.Forward);
            float bank = Banking;
            if (bank != 0)
                grade -= MathF.Tan(bank * DegreesToRadians) * V.Dot(Forward, SurfaceMap.Right(contact.Forward));
            return grade;
        }
    }

    // Approximate water displacement from local wetness (0..1). Extra drag
    // saturates at 80 km/h at most .035 m/s² above the dry rolling term.
    static float WaterDrag(float speed,float filmSquared)
    {
        float v=Math.Min(1,speed*.045f);
        return .035f*v*(2-v)*filmSquared;
    }

    // Use the last completed contact sample. A bare rim still carries load,
    // but no longer displaces water through a tyre contact patch.
    float WetContactDrag()
    {
        if(TrackWetness<=0)return 0;
        float loaded=0,wet=0;
        foreach(ref readonly var p in _patches.AsSpan())
        {
            if(p.Load<=0)continue;
            loaded+=p.Load;
            if(p.Rubber && p.Surface is Surface.Asphalt or Surface.WhiteLine)
                wet+=p.Load*p.Water*p.Water;
        }
        return loaded>0?WaterDrag(Speed,wet/loaded):0;
    }

    float WetLineDrag(V[] path,int i,float speed)
    {
        if(TrackWetness<=0)return 0;
        var s=_layout.Road[i];
        float offset=V.Dot(path[i]-s.Position,SurfaceMap.Right(s.Tangent));
        float halfTrack=_car.HalfTrack;
        float left=WaterAt(s.Distance,offset-halfTrack),right=WaterAt(s.Distance,offset+halfTrack);
        return WaterDrag(speed,.5f*(left*left+right*right));
    }

    // A bicycle model with a combined tyre force limit. Both the human driver
    // and the line follower have to share grip between steering and pedals.
    private void Integrate(float dt, float steer, float throttle, float brake, float rearSlide=0, float frontSlide=0)
    {
        _beforeHeading=Forward;
        if(_layout.JumpBars.Length!=0) BeforeJumpStep(dt);
        var (left, dragLeft) = _car.Patch(_map.At(_road, _pit, -_car.HalfTrack),_circuit.DirtCourse);
        var (right, dragRight) = _car.Patch(_map.At(_road, _pit, _car.HalfTrack),_circuit.DirtCourse);
        float grade = Grade;
        float cosine = 1 / MathF.Sqrt(1 + grade * grade);
        float gravity = -Gravity * grade * cosine;
        float mass = _car.Mass + _car.FuelMass * Fuel;
        float drive = Math.Min(_car.DriveForce, _car.Power / Math.Max(Speed, 1)) / mass;
        drive*=EngineCut?0:1-.55f*EngineDamage;
        float drag = _car.Power / (_car.TopSpeed * _car.TopSpeed * _car.TopSpeed) * Speed * Speed / mass
            + (dragLeft + dragRight) * .5f * Math.Min(1, Speed / 10);
        drag+=WetContactDrag();
        if (HasTornTyre || HasLostWheel)
        {
            // Extra drag grows with road speed. A damaged front pulls more strongly
            // at the steering rack, even when the driver is trying to go straight.
            float rolling = Math.Min(1, Speed / 8);
            if(HasLostWheel) drag+=rolling*4;
            if (!RedStop) steer += rolling * _wheelPull;
        }
        if (SuspensionWheel >= 0 && !RedStop)
        {
            steer += SuspensionPull;
            drag += .45f * Math.Min(1, Speed / 8);
        }
        Throttle = Math.Clamp(throttle, 0, 1);
        Brake = Math.Clamp(brake, 0, 1);
        float target=Math.Clamp(steer,-1,1)*(1-SteeringDamage*.6f);
        float response=SteeringResponse(target);
        Steering += (target - Steering) * Math.Min(1f, dt * response);
        float curvature = Steering * _car.MaxCurvature(Speed);
        float turn = Speed * Speed * curvature;
        float normalGrip = GripWithDamage(Speed) - _car.Grip * (1 - cosine);
        float roll = CarRoll, downhill = 0, roadCos = 1;
        if (roll != 0)
        {
            // Project the requested horizontal acceleration onto the road.
            // A correctly banked turn adds normal load and lets gravity
            // supply part of the lateral acceleration. Bound load transfer
            // so excess steering cannot manufacture limitless traction.
            var (sin, cos) = MathF.SinCos(roll);
            roadCos = cos;
            downhill = Gravity * cosine * sin;
            normalGrip += _car.Grip * (cosine * (cos - 1) + Math.Clamp(turn * sin / Gravity, -.35f, .35f));
            turn = turn * cos - downhill;
        }
        if(VerticalStep(dt,cosine,roadCos,ref normalGrip)) return;
        float grip = normalGrip * TyreGrip * .5f * (left + right);

        if (!AutoDrive && !RedStop && Brake > .5f && Throttle == 0 && _velocity < .2f) _reverseHold += dt;
        else _reverseHold = 0;
        bool reverse = _reverseHold > .6f;
        float power = Fuel > 0 ? 1f : .23f;
        float overrun = (1 - Throttle) * Rpm * Math.Clamp(_velocity / 8, 0, 1);
        bool manual=!AutoDrive && !RedStop && !StagingCrash && !reverse && _velocity>0;
        float assist=manual?AssistStrength*Math.Clamp((_velocity-2)/6,0,1):0;
        BrakeLimited=TractionLimited=false;
        AppliedBrake=Brake*(1-.18f*assist*(1-Brake));
        AppliedThrottle=Throttle;
        float brakeForce=_car.GripAt(Speed)*1.04f*(1-.62f*BrakeDamage)*BrakeEfficiency;
        float engine = reverse ? -Brake * 3.4f : Throttle * drive * power - overrun;
        float service = reverse ? 0 : AppliedBrake * brakeForce;
        float acceleration = engine - service;
        // All drivers start this step on the loads established by the previous
        // tyre forces. Aero adds vertical load without raising the centre of mass.
        var (front,height,yawTime)=Vehicle.Balance(_class);
        float normal=Gravity*Math.Max(.4f,normalGrip/_car.Grip);
        float aeroShift=DownforceLoss>0 ? _aero.FrontBias(_car,Speed,front) : 0;
        // A stationary uphill car already carries the load transfer from
        // holding the slope. Once moving, delivered tyre forces take over.
        if (_velocity==0 && grade>0) _pitchLoad=grade*height/_car.Wheelbase;
        FrontLoadShare=Math.Clamp(front-_pitchLoad+aeroShift,.18f,.82f);
        float fl=WheelGrip(0),fr=WheelGrip(1),rl=WheelGrip(2),rr=WheelGrip(3);
        float axleGrip=grip/ConditionGrip;
        float frontGrip=axleGrip*FrontLoadShare*.5f*(fl+fr);
        float rearGrip=axleGrip*(1-FrontLoadShare)*.5f*(rl+rr);
        // Only a requested miss reduces an axle's grip. The force budgets
        // below still decide how much that axle can turn, brake and slide.
        frontGrip*=1-.8f*frontSlide;
        rearGrip*=1-.8f*rearSlide;
        // Baseline brake split at a nominal 0.8 g stop. Model load-sensitive
        // distribution as a blend towards the current front load. Keep the
        // driveline on its own axle, even on lift-off and overlapping pedals.
        float tractionRamp=reverse ? 0 : Math.Clamp((Speed-5)/10,0,1);
        float baseline=front+.8f*height/_car.Wheelbase;
        // Rear-heavy vehicles unload their driven wheels under braking.
        // Add front bias as the chassis pitches, leaving initial bite intact.
        float margin=.025f;
        if(_class is CarClass.StadiumTruck or CarClass.FunCup)
            margin+=Math.Clamp((FrontLoadShare-front)*.2f,0,.02f);
        float brakeBias=Math.Clamp(float.Lerp(baseline,FrontLoadShare,.85f)+margin,.35f,.83f);
        // Account for engine drag already braking the driven axle. Hydraulic
        // pressure stays non-negative and cannot exceed the pedal request.
        // Split drive and lift-off by supported axle load on the four-wheel drive.
        float driveShare=_car.AllWheelDrive ? FrontLoadShare : _car.FrontDrive ? 1 : 0;
        float frontBrake=Math.Clamp((service+overrun)*brakeBias-driveShare*overrun,0,service);
        float fx=engine*driveShare-frontBrake;
        float rx=engine*(1-driveShare)-(service-frontBrake);
        float frontTurnShare=front;
        float fy=turn*front, ry=turn-fy;
        if(assist<=0 || tractionRamp<=0 || Throttle<=0 || acceleration<=0) _tractionCeiling=1;
        if (assist>0 && acceleration<0 && Brake>0)
        {
            // Bound pressure independently as the rear unloads under braking.
            // Release immediately with the pedal, including a partial trail-off.
            // Keep the loaded front from taking over the entire brake
            // demand while the rear is at its cornering limit.
            float corner=Math.Min(1,Math.Abs(turn)/grip);
            // A short, front-heavy hatch unloads its rear axle early on entry.
            float reserve=_class switch { CarClass.Truck=>.80f,CarClass.MonsterTruck=>.85f,CarClass.ClioCup=>.82f,_=>.73f };
            fx=float.Lerp(fx,Math.Max(fx,-PedalLimit(frontGrip,fy,reserve,corner)),assist);
            rx=float.Lerp(rx,Math.Max(rx,-PedalLimit(rearGrip,ry,reserve,corner)),assist);
            // As braking unloads the rear, spend unused front grip on the
            // excess rear turn demand. Keep the requested total unchanged
            // and respect each tyre circle after applying brake pressure.
            if(Math.Abs(turn)>.01f && FrontLoadShare>front)
            {
                float spare=MathF.Sqrt(Math.Max(0,frontGrip*frontGrip-fx*fx))-Math.Abs(fy);
                float excess=Math.Abs(ry)-MathF.Sqrt(Math.Max(0,rearGrip*rearGrip-rx*rx));
                float shift=Math.Max(0,Math.Min(spare,excess))/Math.Abs(turn);
                frontTurnShare+=Math.Min(shift,FrontLoadShare-front)*assist*Math.Min(1,Brake*2);
                fy=turn*frontTurnShare;
                ry=turn-fy;
            }
            float release=fx+rx-acceleration;
            AppliedBrake=Math.Max(0,AppliedBrake-release/brakeForce);
            BrakeLimited=release>.01f*brakeForce;
            acceleration=fx+rx;
        }
        else if (assist>0 && acceleration>0 && Throttle>0)
        {
            // Only trim driven torque. Restore it as the stick unwinds.
            // The truck needs more torque to overcome rolling resistance.
            float reserve=_class switch {
                CarClass.ClioCup=>.955f, // Front axle also has to steer.
                CarClass.Truck=>.80f,
                CarClass.MonsterTruck=>.98f,
                CarClass.GT=>.91f,
                CarClass.M2CS or CarClass.FunCup=>1f,
                _=>.875f
            };
            // Rear-drive Cup cars can unload their fronts under power.
            // Reserve grip for the whole turn until the rack unwinds.
            float corner=(_class switch { CarClass.M2CS=>.96f,CarClass.FunCup=>.97f,_=>0f })
                *Math.Min(1,Math.Abs(turn)/grip);
            float capacity=_car.FrontDrive ? PedalLimit(frontGrip,fy,reserve) : PedalLimit(rearGrip,ry,reserve,corner);
            if(_car.AllWheelDrive) capacity+=PedalLimit(frontGrip,fy,reserve);
            float traction=_car.AllWheelDrive?fx+rx:_car.FrontDrive?fx:rx;
            float cut=tractionRamp*Math.Max(0,traction-capacity)*AssistStrength;
            // A small correction or the edge of a kerb can suddenly free
            // grip. Restore only previously limited torque over ~45 ms.
            // A lift, a new loss of grip or releasing the trigger is immediate.
            _tractionCeiling+=Math.Min(1,dt/.045f)*(1-_tractionCeiling);
            if(cut>0) _tractionCeiling=Math.Min(_tractionCeiling,Throttle-cut/(drive*power));
            cut=Math.Clamp((Throttle-_tractionCeiling)*drive*power,cut,traction);
            if(_car.AllWheelDrive) { fx-=cut*driveShare; rx-=cut*(1-driveShare); }
            else if(_car.FrontDrive) fx-=cut; else rx-=cut;
            AppliedThrottle=Math.Max(0,Throttle-cut/(drive*power));
            TractionLimited=cut>.01f*drive*power;
            acceleration=fx+rx;
        }
        FrontUtilisation=MathF.Sqrt(fx*fx+fy*fy)/Math.Max(.0001f,frontGrip);
        RearUtilisation=MathF.Sqrt(rx*rx+ry*ry)/Math.Max(.0001f,rearGrip);
        // A puncture or bare rim can resist rolling only within its
        // remaining contact budget. A spin already solves sliding friction.
        float rollingDrag=0;
        if(HasTornTyre && !HasLostWheel && !_spinning)
        {
            float rolling=(1.05f+Speed*.055f)*Math.Min(1,Speed/8);
            for(int i=0;i<4;i++)
            {
                ref var patch=ref _patches[i];
                var damage=Wheel(i);
                if(damage is not (WheelDamage.Punctured or WheelDamage.Torn or WheelDamage.Cracked) || patch.Load<=0) continue;
                float fraction=patch.Load/(mass*normal);
                float limit=axleGrip*fraction*WheelGrip(i)*SlidingGrip(patch);
                float turnForce=(i<2?fy:ry)*.5f;
                float braking=Math.Max(0,-MathF.CopySign(.5f,_velocity)*(i<2?fx:rx));
                float reserve=MathF.Sqrt(Math.Max(0,limit*limit-turnForce*turnForce))-braking;
                rollingDrag+=Math.Clamp(reserve,0,damage==WheelDamage.Punctured ? .3f*rolling : rolling);
            }
            drag+=rollingDrag;
            rollingDrag=MathF.CopySign(rollingDrag,_velocity);
        }
        float fs=1/Math.Max(1,FrontUtilisation), rs=1/Math.Max(1,RearUtilisation);
        float splitForce=0;
        if (AppliedBrake > 0 && _velocity > 0 && !_spinning)
        {
            if (fx<0) fs=BrakingScale(0,FrontUtilisation,fx,left*fl,right*fr,ref splitForce);
            if (rx<0) rs=BrakingScale(2,RearUtilisation,rx,left*rl,right*rr,ref splitForce);
        }
        float longitudinal=fx*fs+rx*rs;
        float available=frontTurnShare*fs+(1-frontTurnShare)*rs;
        float demand=MathF.Sqrt(turn*turn+acceleration*acceleration)/grip;
        demand=Math.Max(demand,Math.Min(1.35f,Math.Max(FrontUtilisation,RearUtilisation))*.78f);
        float slip = Math.Clamp((demand - .79f) * 1.85f, 0, 1) * Math.Min(1, Speed / 4);
        Slip += (slip - Slip) * Math.Min(1, dt * 15);
        float lateral;
        if(_spinning)
        {
            SlideAfterImpact(dt,front,cosine,gravity,downhill,drag,frontGrip,rearGrip,curvature,ref fx,ref fy,ref rx,ref ry);
            longitudinal=fx+rx;
            lateral=fy+ry;
        }
        else
        {
            float next = _velocity + (longitudinal + gravity) * dt;
            // Braking must not turn into reverse until the driver deliberately holds it.
            if (!reverse && _velocity >= 0 && next < 0)
            {
                // A held brake cannot keep pitching a stationary car forward.
                if (longitudinal < 0) longitudinal = Math.Min(0, -_velocity / dt - gravity);
                next = 0;
            }
            if (!reverse && _velocity < 0 && Throttle == 0)
            {
                next = _velocity + Math.Min(-_velocity, Brake * grip * dt);
                longitudinal = (next - _velocity) / dt;
            }
            // Even an extreme custom downhill must settle before the tow starts.
            if (RedStop) next = Math.Clamp(next, 0, Math.Max(0, _velocity - 2*dt));
            float limit = Surface == Surface.Pit ? 16.67f : _car.TopSpeed;
            if (HasTornTyre) limit = Math.Min(limit, 22);
            // A speed limiter must neither override service braking nor
            // add invisible stopping power on a wet or damaged wheel.
            if (next > limit) next = Math.Min(next, Math.Max(limit, AppliedBrake>0 ? _velocity : _velocity-6*dt));
            _velocity = Math.Max(-6f, MathF.CopySign(Math.Max(0, Math.Abs(next) - drag * dt), next));

            float horizontal = _velocity * cosine;
            // A saturated front washes wide. Rear saturation frees the nose, but
            // cannot generate more cornering force than both patches together.
            float desiredYaw=horizontal*curvature*available*(1+.38f*(fs-rs));
            if (splitForce!=0)
            {
                float inertia=(_car.Wheelbase*_car.Wheelbase+4*_car.HalfWidth*_car.HalfWidth)/12;
                float torque=_car.TyreWidth>0 ? splitForce*_car.HalfTrack : splitForce*.84f*_car.HalfWidth;
                desiredYaw+=torque/inertia*yawTime*Math.Clamp(_velocity/6,0,1);
            }
            // Only a saturated tyre lets the car slide down the bank. Static
            // friction holds it in place at rest, including on an adverse camber.
            if (downhill != 0 && available < 1)
                desiredYaw += horizontal * downhill * (1 - available) / (roadCos * Math.Max(4, Speed * Speed));
            YawRate+=(desiredYaw-YawRate)*Math.Min(1,dt/yawTime);
            if (Speed<.25f) YawRate=desiredYaw;
            // The velocity need not point along the nose. In the rotating car frame
            // dv_side/dt = lateral tyre acceleration - forward speed * yaw rate.
            // Restore alignment as the tyres recover, without snapping out of a slide.
            lateral=(fy*fs+ry*rs+downhill)/roadCos;
            float previousSide=SideSpeed;
            float relaxation=yawTime*(2+4*Slip);
            float slide=Math.Clamp((Speed-8)/10,0,1);
            SideSpeed=(SideSpeed+dt*slide*(lateral-horizontal*YawRate))/(1+dt/relaxation);
            if (Speed<1) SideSpeed=0;
            float yaw=YawRate*dt;
            var (s, c) = MathF.SinCos(yaw);
            V forward = Forward * c + SurfaceMap.Right(Forward) * s;
            Position += (horizontal * dt * .5f) * (Forward + forward);
            Position += (.5f*dt)*(previousSide*SurfaceMap.Right(Forward)+SideSpeed*SurfaceMap.Right(forward));
            Forward = V.Normalize(forward);
        }
        // Pitch follows the longitudinal force the tyres actually delivered
        // after combined braking and cornering, including a post-impact slide.
        // Gravity, aerodynamic drag and the pit speed cap are separate forces.
        // Contact drag shifts load without putting heat into the brake discs.
        float pitch=(longitudinal-rollingDrag)*height/(_car.Wheelbase*normal);
        _pitchLoad+=(pitch-_pitchLoad)*Math.Min(1,dt/(yawTime*2));
        UpdateWheelPatches(dt,mass,Math.Max(.02f,normalGrip/_car.Grip)*Gravity,height,lateral,curvature,fx,fy,rx,ry,frontGrip,rearGrip,.5f*(left+right));
        if(_class==CarClass.Truck && !_predictingCrash)
        {
            // Net deceleration misses brake work opposing throttle. Subtract
            // axle output from signed engine demand so overrun stays separate.
            float delivered=AppliedBrake>0 && _velocity>0 && !_spinning && !RedStop
                ? Math.Clamp(engine-longitudinal,0,AppliedBrake*brakeForce) : 0;
            UpdateTruckBrakes(dt,mass*delivered);
        }
        if (!FixedConsumables)
        {
            float load = Math.Min(1, demand);
            WorkTyres(dt,load,longitudinal/grip);
            Fuel = Math.Max(0, Fuel - FuelBurn(dt, Speed, Throttle));
        }

        float upshift = _car.TopSpeed / (_car.Gears + 1);
        // Rolling backwards in a spin does not engage reverse.
        int nextGear = _spinning ? Gear : _velocity < -.1f ? -1 : Math.Clamp((int)(Speed / upshift), 1, _car.Gears);
        // A shallow dip through the shift point shouldn't blip the engine twice.
        // Leave reverse and multi-gear speed changes (e.g. after a hit) immediate.
        if (nextGear > 0 && nextGear == Gear - 1 && Speed >= Gear * upshift - .5f)
            nextGear = Gear;
        // When easing off, a brief crest can just touch the next ratio.
        // Require 1% more speed at part throttle. A fixed margin would
        // hold the lower gears too long on a slow corner exit.
        if (Gear > 0 && nextGear == Gear + 1 && Throttle < 1 && Speed < nextGear * upshift * 1.01f)
            nextGear = Gear;
        Gear = nextGear;
        Rpm = EngineCut ? 0 : Math.Clamp(Speed / (upshift * (Math.Abs(Gear) + 1)) + Throttle * .045f, .14f, 1);
    }


    private BarrierImpact Response(BarrierContact hit,out float load)
    {
        V centre=Position;
        V side=SurfaceMap.Right(Forward);
        var arm=hit.Point-centre;
        int corner=(V.Dot(arm,Forward)<0?2:0)+(V.Dot(arm,side)<0?0:1);
        var linear=CarVelocity();
        V velocity=hit.IsJumpBar && Lift>0?_flightVelocity:new(linear.X,linear.Y);
        return BarrierResponse.For(hit.Material).Resolve(hit,centre,velocity,YawRate,
            _car.Mass+Fuel*_car.FuelMass,(_car.Wheelbase*_car.Wheelbase+4*_car.HalfWidth*_car.HalfWidth)/12,
            LocalWetness,corner,out load);
    }

    private void ResolveImpact(V previous)
    {
        if(!BodyContact(previous,out var hit)) return;
        var impact=Response(hit,out float load);
        if(hit.Edge.Y>0)
        {
            Position+=hit.Normal*(hit.Edge.X*hit.Depth);
            Lift+=hit.Edge.Y*hit.Depth;
            _verticalSpeed+=Math.Min(impact.ClosingSpeed*hit.Edge.Y,Math.Max(0,hit.RiseLimit-_verticalSpeed));
        }
        else Position+=hit.Normal*(hit.Depth+.012f);
        if(impact.ClosingSpeed>0)
        {
            BarrierHit(impact,load);
            var side=SurfaceMap.Right(Forward);
            _velocity=V.Dot(Forward,impact.Outgoing);
            SideSpeed=V.Dot(side,impact.Outgoing);
            YawRate=impact.Yaw;
            if(Lift>0) _flightVelocity=impact.Outgoing;
            // A terminal strike cuts the engine, but the body can still
            // rebound backwards or slide broadside. Staged crashes call
            // the red immediately after this step. Driveable cars with a
            // damaged wheel keep their limp-home steering model.
            _spinning=RedStop || Damage>0 && (StagingCrash ||
                !HasTornTyre && !HasLostWheel && Math.Abs(YawRate)>2.5f &&
                impact.Outgoing.LengthSquared()>15*15);
            Slip=1;
            LapValid=false;
            // A short jump can leave the line follower pushing into the bar.
            if(hit.IsJumpBar && AutoDrive && !IsPractice && !RedStop && Speed<1 && Math.Abs(SideSpeed)<1)
            {
                _barStall=Math.Max(_barStep,_barStall);
                _barGap=0;
                if(_barStall>2.5f && !ParkForRecovery()) RequestFlatbed();
            }
        }
        RefreshContacts();
    }
}

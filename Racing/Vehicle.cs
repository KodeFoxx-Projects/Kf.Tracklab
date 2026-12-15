using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum CarClass { Formula, GT, Truck }
public enum RunPlan { LongRun, Push, Qualifying }

// SI units. Grip and downforce are expressed as available lateral acceleration
// at rest and the additional acceleration available at top speed respectively.
internal readonly record struct Vehicle(float Mass, float FuelMass, float Wheelbase, float HalfWidth,
    float Power, float DriveForce, float TopSpeed, float Grip, float Downforce, int Gears, float Pace,
    float ImpactResistance)
{
    public static Vehicle For(CarClass car) => car switch
    {
        CarClass.Formula => new(798, 100, 3.45f, 1, 745000, 13500, 96, 17.8f, 23, 8, 1.15f, 1),
        CarClass.Truck => new(5300, 200, 3.7f, 1.2f, 810000, 24000, 46, 9.1f, 0, 10, .775f, 1.16f),
        _ => new(1320, 85, 2.8f, .98f, 455000, 11100, 80, 14.8f, 4, 6, 1, 1.08f)
    };

    internal const float Gravity = 9.80665f;
    internal static float TyreFactor(float temperature, float wear) =>
        Math.Clamp(1 - .0032f * Math.Abs(temperature - 89) - .19f * wear, .58f, 1f);

    /// <summary>Can full throttle overcome gravity at the pit box on fresh tyres?</summary>
    public static bool CanLaunch(Layout layout, CarClass type, RunPlan plan)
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
        float fuel = plan switch
        {
            RunPlan.LongRun => 1,
            RunPlan.Push => .56f,
            _ => Math.Clamp(.22f + layout.Length * .000013f, .31f, .55f)
        };
        var car = For(type);
        float cosine = 1 / MathF.Sqrt(1 + grade * grade);
        float drive = Math.Min(car.DriveForce, car.Power) / (car.Mass + car.FuelMass * fuel);
        float grip = car.Grip * cosine * TyreFactor(52, 0) * ContactPatch(Surface.Pit).grip;
        return Math.Min(drive, grip) > Gravity * grade * cosine;
    }

    // Tuned game thresholds in equivalent m/s. The nose absorbs part of a head-on
    // blow, whereas oblique hits load an exposed wheel and its suspension more directly.
    public (int damage, WheelDamage wheel, WheelDamage secondary, bool severe) Impact(float normalSpeed, float side)
    {
        float load = normalSpeed / ImpactResistance;
        float wheelLoad = load * (.75f + .35f * Math.Abs(side));
        WheelDamage wheel = wheelLoad >= 40 ? WheelDamage.Detached :
            wheelLoad >= 16 ? WheelDamage.Torn : WheelDamage.Intact;
        // A sufficiently hard strike spreads along the side or across the axle.
        // Retain the second rim until its own suspension threshold is reached.
        WheelDamage secondary = wheelLoad >= 49 ? WheelDamage.Detached :
            wheelLoad >= 45 ? WheelDamage.Torn : WheelDamage.Intact;
        return (load >= 22 ? 2 : load >= 9 ? 1 : 0, wheel, secondary, load > 39 || wheel == WheelDamage.Detached);
    }

    public float GripAt(float speed) => Grip + Downforce * speed * speed / (TopSpeed * TopSpeed);

    // Speed-sensitive steering lets a keyboard request full lock in a hairpin
    // without giving a single tap on a straight the same steering angle.
    public float MaxCurvature(float speed) =>
        Math.Min(.70f / Wheelbase, 1.32f * GripAt(speed) / Math.Max(1f, speed * speed));

    public static (float grip, float drag) ContactPatch(Surface surface) => surface switch
    {
        Surface.WhiteLine => (.82f, .19f),
        Surface.Kerb => (.74f, .8f),
        Surface.Grass => (.38f, 2.4f),
        Surface.Gravel => (.44f, 4.7f),
        Surface.Pit => (.88f, .21f),
        _ => (1f, .16f)
    };
}

public sealed partial class HotLap
{
    private float _velocity, _reverseHold;
    private float TyreGrip => Vehicle.TyreFactor(TyreTemp, Wear)
        * (1-.025f*Damage) * (HasLostWheel ? .8f : HasTornTyre ? .72f : 1f);
    private const float Gravity = Vehicle.Gravity;

    // Grade is measured along the track. Steering across the slope reduces
    // its longitudinal component, and driving the other way reverses its sign.
    public float Grade
    {
        get
        {
            bool pit = Surface == Surface.Pit && _pit.Index >= 0;
            var contact = pit ? _pit : _road;
            var samples = pit ? _layout.Pit : _layout.Road;
            float start = samples[contact.Index].Grade;
            float slope = start + (samples[contact.Index + 1].Grade - start) * contact.Fraction;
            return slope * V.Dot(Forward, contact.Forward);
        }
    }

    // A bicycle model with a combined tyre force limit. Both the human driver
    // and the line follower have to share grip between steering and pedals.
    private void Integrate(float dt, float steer, float throttle, float brake)
    {
        var (left, dragLeft) = Vehicle.ContactPatch(_map.At(_road, _pit, -.84f * _car.HalfWidth));
        var (right, dragRight) = Vehicle.ContactPatch(_map.At(_road, _pit, .84f * _car.HalfWidth));
        if (HasLostWheel)
        {
            // Each side represents two wheel patches in the bicycle model.
            float Load(int wheel) => Wheel(wheel) switch
            {
                WheelDamage.Detached => 0,
                WheelDamage.Torn => .1f,
                _ => .5f
            };
            float l = Load(0) + Load(2), r = Load(1) + Load(3);
            left *= l; dragLeft *= l;
            right *= r; dragRight *= r;
        }
        float grade = Grade;
        float cosine = 1 / MathF.Sqrt(1 + grade * grade);
        float gravity = -Gravity * grade * cosine;
        float normalGrip = _car.GripAt(Speed) - _car.Grip * (1 - cosine);
        float grip = normalGrip * TyreGrip * .5f * (left + right);
        float mass = _car.Mass + _car.FuelMass * Fuel;
        float drive = Math.Min(_car.DriveForce, _car.Power / Math.Max(Speed, 1)) / mass;
        float drag = _car.Power / (_car.TopSpeed * _car.TopSpeed * _car.TopSpeed) * Speed * Speed / mass
            + (dragLeft + dragRight) * .5f * Math.Min(1, Speed / 10);
        if (HasTornTyre || HasLostWheel)
        {
            // Extra drag grows with road speed. A damaged front pulls more strongly
            // at the steering rack, even when the driver is trying to go straight.
            float rolling = Math.Min(1, Speed / 8);
            drag += rolling * (HasLostWheel ? 4 : 1.05f + Speed * .055f);
            if (!RedStop) steer += rolling * _wheelPull;
        }
        Throttle = Math.Clamp(throttle, 0, 1);
        Brake = Math.Clamp(brake, 0, 1);
        Steering += (Math.Clamp(steer, -1, 1) - Steering) * Math.Min(1f, dt * (AutoDrive ? 25 : 8));
        float curvature = Steering * _car.MaxCurvature(Speed);
        float turn = Speed * Speed * curvature;

        if (!AutoDrive && !RedStop && Brake > .5f && Throttle == 0 && _velocity < .2f) _reverseHold += dt;
        else _reverseHold = 0;
        bool reverse = _reverseHold > .6f;
        float power = Fuel > 0 ? 1f : .23f;
        float overrun = (1 - Throttle) * Rpm * Math.Clamp(_velocity / 8, 0, 1);
        float acceleration = reverse ? -Brake * 3.4f :
            Throttle * drive * power - Brake * _car.GripAt(Speed) * 1.04f - overrun;
        float demand = MathF.Sqrt(turn * turn + acceleration * acceleration) / grip;
        float available = 1f / Math.Max(1, demand);
        float slip = Math.Clamp((demand - .79f) * 1.85f, 0, 1) * Math.Min(1, Speed / 4);
        Slip += (slip - Slip) * Math.Min(1, dt * 15);
        float next = _velocity + (acceleration * available + gravity) * dt;
        // Braking must not turn into reverse until the driver deliberately holds it.
        if (!reverse && _velocity >= 0) next = Math.Max(0, next);
        if (!reverse && _velocity < 0 && Throttle == 0) next = _velocity + Math.Min(-_velocity, Brake * grip * dt);
        // Even an extreme custom downhill must settle before the tow starts.
        if (RedStop) next = Math.Clamp(next, 0, Math.Max(0, _velocity - 2*dt));
        float limit = Surface == Surface.Pit ? 16.67f : _car.TopSpeed;
        if (HasTornTyre) limit = Math.Min(limit, 22);
        if (next > limit) next = Math.Max(limit, _velocity - 6 * dt);
        _velocity = Math.Max(-6f, MathF.CopySign(Math.Max(0, Math.Abs(next) - drag * dt), next));

        float horizontal = _velocity * cosine;
        float yaw = horizontal * curvature * available * dt;
        var (s, c) = MathF.SinCos(yaw);
        V forward = Forward * c + SurfaceMap.Right(Forward) * s;
        Position += (horizontal * dt * .5f) * (Forward + forward);
        Forward = V.Normalize(forward);
        float load = Math.Min(1, demand);
        float heating = Speed * (.014f + load * .058f + Slip * .1f);
        // Prolonged keyboard lock-ups used to feed heat back into ever lower grip.
        // Leave the normal operating range alone and increase heat loss during a slide.
        float excess = Math.Max(0, TyreTemp - 125);
        float cooling = (TyreTemp - 26f) * (.009f + Speed * .00035f) + excess * (.05f + .001f * Speed);
        TyreTemp += (heating - cooling) * dt;
        Wear = Math.Min(1, Wear + dt * Speed * (.000003f + .000009f * load * load + Slip * .00002f));
        Fuel = Math.Max(0, Fuel - dt * (.000012f + Speed * (.0000016f + .0000032f * Throttle)));

        float upshift = _car.TopSpeed / (_car.Gears + 1);
        Gear = _velocity < -.1f ? -1 : Math.Clamp((int)(Speed / upshift), 1, _car.Gears);
        Rpm = Math.Clamp(Speed / (upshift * (Math.Abs(Gear) + 1)) + Throttle * .045f, .14f, 1);
    }

    private void ResolveImpact(V previous)
    {
        V penetration = _map.Collision(previous, Position, _road, _car.HalfWidth);
        if (penetration.LengthSquared() < 1e-10f) return;
        V normal = V.Normalize(penetration);
        BarrierHit(normal);
        Position -= penetration + normal * .03f;
        float hit = V.Dot(Forward, normal);
        Forward = V.Normalize(Forward - 1.28f * hit * normal);
        _velocity *= .72f - .48f * Math.Abs(hit);
        Slip = 1;
        LapValid = false;
        RefreshContacts();
    }
}

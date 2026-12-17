using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    private const float CrashStep = 1f / 120;
    // Keep successive stunts away from the previous impact, even when the
    // player starts a fresh session with the same circuit and vehicle.
    [ThreadStatic] private static V? previousDemoImpact;
    private int _crashTicks;
    private const int ApproachLimit = 18 * 120;
    private bool _approaching;
    private float _missSteer;
    public bool StagingCrash => _crashTicks > 0 && _state == State.Running && !RedStop;
    public bool ApproachingCrash => StagingCrash && _approaching;
    public bool CanApproachCrash => _state == State.Running && Damage == 0 && WithinTrackLimits &&
        Surface != Surface.Pit && !PitRequested && _velocity > 0 && V.Dot(_road.Forward, Forward) > .5f;

    // Look for a missed braking point with enough run-up for the replay.
    // The probe only advances scalar vehicle state and reads the surface map.
    // It never writes to the shared wheels, driver memory or timing arrays.
    public bool TryStageCrash()
    {
        if (IsPractice || RedStop || StagingCrash) return false;
        // On a live lap keep the actual pose, momentum, tyres and driver
        // ownership. The automatic approach is part of the unscored stunt.
        // Only a parked, damaged or stranded car needs a separate launch.
        if (CanApproachCrash)
        {
            ResetSignals();
            _observing = -1;
            _crashTicks = ApproachLimit;
            _approaching = true;
            LapValid = LastCrossingTimed = false;
            InvalidateSplits();
            return true;
        }
        var probe = (HotLap)MemberwiseClone();
        int best = 0, ticks = 0, launch = 0;
        V heading = default, impact = default;
        int offset = Random.Shared.Next(48);
        float launchSpeed = Math.Max(60, _car.TopSpeed * .94f);
        float trialSpeed = launchSpeed * (1f + Random.Shared.NextSingle() * .045f);
        ReadOnlySpan<float> angles = [0, -.13f, .13f, -.34f, .34f, -.7f, .7f, -1.12f, 1.12f];
        // A randomized first pass, then the original speed and angles if a
        // compact custom circuit has only a narrow viable approach.
        for (int pass = 0; pass < 2 && ticks == 0; ++pass)
        foreach (float angle in angles)
        {
            float yaw=angle+(pass==0 ? (Random.Shared.NextSingle()-.5f)*.052f : 0);
            var (sin, cos) = MathF.SinCos(yaw);
            for (int i = 0; i < 48 && best < 265; ++i)
            {
                float d = Wrap(_road.Distance + ((i+offset)%48) * (_layout.Length / 48));
                int index = SurfaceMap.Interval(_layout.Road, d);
                var tangent = _layout.Road[index].Tangent;
                var direction = V.Normalize(tangent * cos + SurfaceMap.Right(tangent) * sin);
                float velocity=pass==0 ? trialSpeed : launchSpeed;
                probe.LaunchDemo(index, direction, velocity);
                for (int n = 1; n <= 246; ++n)
                {
                    var previous = probe.Position;
                    probe.Integrate(CrashStep, 0, 1, 0);
                    probe.RefreshContacts();
                    var vector = _map.Collision(previous, probe.Position, probe._road, _car.HalfWidth);
                    if (vector.LengthSquared() < 1e-10f) continue;
                    var normal = V.Normalize(vector);
                    float speed = probe.NormalSpeed(normal);
                    var hit = _car.Impact(speed, V.Dot(normal, SurfaceMap.Right(probe.Forward)));
                    int score = n + (hit.wheel == WheelDamage.Detached ? 70 : 0) + Random.Shared.Next(56);
                    if(previousDemoImpact is V old && V.DistanceSquared(old,probe.Position)<25*25)
                        score=Math.Max(1,score/4);
                    if (hit.severe && score > best)
                        (best, ticks, launch, heading, impact, launchSpeed) = (score, n, index, direction,probe.Position,velocity);
                    break;
                }
            }
        }
        if (ticks == 0) return false;

        ResetSignals();
        ResetOrders();
        previousDemoImpact=impact;
        LaunchDemo(launch, heading, launchSpeed);
        _state = State.Running;
        _crashTicks = ticks;
        _approaching = false;
        _missSteer = 0;
        _observing = -1;
        TargetSpeed = DriverError = LateralG = LongitudinalG = 0;
        LapValid = LastCrossingTimed = PitRequested = false;
        InvalidateSplits();
        return true;
    }

    private void LaunchDemo(int index, V heading, float speed)
    {
        RepairMechanics();
        Position = _layout.Road[index].Position;
        Forward = heading;
        _road = _road with { Index = index };
        _pit = default;
        RefreshContacts();
        Damage = 0;
        HasLostWheel = HasTornTyre = false;
        _wheelPull = _reverseHold = Steering = Brake = Slip = Wear = 0;
        _pitchLoad = YawRate = SideSpeed = _frontBias = 0;
        TyreTemp = 85;
        Fuel = .5f;
        // A rolling stunt start. Give the speed-limited truck a downhill
        // overspeed, then let its regular governor, drag and grade slow it.
        _velocity = speed;
        Rpm = Throttle = 1;
        Gear = _car.Gears;
    }

    // Sample a missed braking point from the moving car. Start by looking
    // straight through a bend. On slower circuits allow a run wide after
    // turn-in too. Never move the car to the probe's predicted position.
    private bool TryMissedTurn(float steer, int elapsed)
    {
        var probe = (HotLap)MemberwiseClone();
        for (int tick = 1; tick <= 360; ++tick)
        {
            var before = probe.Position;
            probe.Integrate(CrashStep, steer, 1, 0);
            probe.RefreshContacts();
            var contact = _map.Collision(before, probe.Position, probe._road, _car.HalfWidth);
            if (contact.LengthSquared() < 1e-10f) continue;
            if (tick < 96) return false;
            // A steering miss must line up with a genuine change of heading.
            // Do not yank the car into a parallel wall on a long straight.
            if (V.Dot(_road.Forward, probe._road.Forward) > .98f) return false;
            float speed = probe.NormalSpeed(V.Normalize(contact));
            // A truck can seldom reach the severe-impact threshold at
            // racing speed. A genuine damaging hit still warrants a demo tow.
            if (speed < (elapsed < 6 * 120 ? 32 : 14) * _car.ImpactResistance) return false;
            _missSteer = steer;
            _crashTicks = tick;
            previousDemoImpact = probe.Position;
            return true;
        }
        return false;
    }

    // Run the same steering, propulsion, barrier and damage calculations.
    // Keep clocks and learning frozen until the normal red-flag tow takes over.
    public void StepCrash(float dt)
    {
        if (!StagingCrash || dt <= 0) return;
        int elapsed = ApproachLimit - _crashTicks;
        if (ApproachingCrash && elapsed >= 3 * 120 && elapsed % 36 == 0 && WithinTrackLimits &&
            (TryMissedTurn(0, elapsed) || elapsed >= 6 * 120 &&
                (TryMissedTurn(.65f, elapsed) || TryMissedTurn(-.65f, elapsed))))
            _approaching = false;
        var (steer, throttle, brake) = ApproachingCrash ? Drive(dt) : (_missSteer, 1f, 0f);
        var previous = Position;
        var velocity = CarVelocity();
        Integrate(dt, steer, throttle, brake);
        RefreshContacts();
        MeasureDynamics(velocity, dt);
        ResolveImpact(previous);
        if (Damage > 0) _stoppage = TrackFlag.Red;
        UpdateSignals(dt);
        --_crashTicks;
    }
}

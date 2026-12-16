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
    public bool StagingCrash => _crashTicks > 0 && _state == State.Running && !RedStop;

    // Look for a missed braking point with enough run-up for the replay.
    // The probe only advances scalar vehicle state and reads the surface map.
    // It never writes to the shared wheels, driver memory or timing arrays.
    public bool TryStageCrash()
    {
        if (IsPractice || RedStop || StagingCrash) return false;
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

    // Run the same steering, propulsion, barrier and damage calculations.
    // Keep clocks and learning frozen until the normal red-flag tow takes over.
    public void StepCrash(float dt)
    {
        if (!StagingCrash || dt <= 0) return;
        var previous = Position;
        var velocity = CarVelocity();
        Integrate(dt, 0, 1, 0);
        RefreshContacts();
        MeasureDynamics(velocity, dt);
        ResolveImpact(previous);
        UpdateSignals(dt);
        --_crashTicks;
    }
}

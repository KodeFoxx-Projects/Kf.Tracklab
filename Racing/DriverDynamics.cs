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

    private float SteeringResponse(float target)
    {
        if (AutoDrive) return 52;
        if (target * Steering < 0) return 20;
        const float unwind = 16;
        if (Math.Abs(target) < Math.Abs(Steering)) return unwind;
        float turnIn = 13 - 4 * Math.Min(1, Speed / 55);
        if (!GamepadDriving || RedStop || StagingCrash) return turnIn;

        // A slower turn-in than unwind biases small stick corrections toward
        // straight ahead. Match the rates for fine adjustments, tapering back
        // to the normal rate at large angles, on a sharp turn-in and at
        // manoeuvring speed. Full stick keeps the original load build-up.
        float margin = Math.Min(.375f - Math.Abs(target - Steering), .55f - Math.Abs(target));
        float fine = Math.Clamp(margin / .30f, 0, 1);
        return float.Lerp(turnIn, unwind, fine * Math.Clamp((Speed - 12) / 16, 0, 1));
    }

    private void ResetDynamics()
    {
        LateralG = LongitudinalG = PeakG = DriverError = 0;
        _pitchLoad = YawRate = SideSpeed = FrontUtilisation = RearUtilisation = 0;
        GamepadDriving = BrakeLimited = TractionLimited = false;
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

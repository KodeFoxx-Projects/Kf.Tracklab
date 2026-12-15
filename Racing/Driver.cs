using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    private struct Section
    {
        public float Adjustment, Confidence, PeakSlip, Error;
        public bool Observed;
    }

    private readonly Section[] _memory;
    public float Learned { get; private set; }
    public float TargetSpeed { get; private set; }

    public string DriverStatus => _state switch
    {
        State.Box => "IN BOX",
        State.Service => "TYRE CHANGE",
        _ when Gear < 0 => "REVERSE",
        _ when Surface is Surface.Grass or Surface.Gravel => "RECOVERING",
        _ when Brake > .08f => Math.Abs(Steering) > .25f ? "TRAIL BRAKING" : "BRAKING",
        _ when Throttle > .82f => "FULL THROTTLE",
        _ when Math.Abs(Steering) > .38f => "CORNERING",
        _ when Throttle > .12f => "ACCELERATING",
        _ => "COASTING"
    };

    public float[] ExportLearning()
    {
        var values = new float[_memory.Length * 2];
        for (int i = 0; i < _memory.Length; ++i)
        {
            values[i * 2] = _memory[i].Adjustment;
            values[i * 2 + 1] = _memory[i].Confidence;
        }
        return values;
    }

    public void LoadLearning(float[] values)
    {
        if (values.Length != _memory.Length * 2 || Array.Exists(values, v => !float.IsFinite(v))) return;
        float confidence = 0;
        for (int i = 0; i < _memory.Length; ++i)
        {
            _memory[i].Adjustment = Math.Clamp(values[i * 2], -.18f, .09f);
            _memory[i].Confidence = Math.Clamp(values[i * 2 + 1], 0, 1);
            confidence += _memory[i].Confidence;
        }
        Learned = confidence / _memory.Length;
    }

    private int Cell(float distance) => Math.Min(_memory.Length - 1, (int)(distance * _memory.Length / _layout.Length));

    private void Observe()
    {
        ref var section = ref _memory[Cell(_road.Distance)];
        var point = V.Lerp(_line.Positions[_road.Index], _line.Positions[_road.Index + 1], _road.Fraction);
        float error = V.Distance(point, Position);
        if (Surface is Surface.Grass or Surface.Gravel) error += _halfWidth;
        section.Error = section.Observed ? Math.Max(section.Error, error) : error;
        section.PeakSlip = section.Observed ? Math.Max(section.PeakSlip, Slip) : Slip;
        section.Observed = true;
    }

    // Each ~24 m section remembers how close the last run came to saturating
    // the tyres or missing the line. Ease into new corners, back off locally
    // after a slide, and feed the change into the preceding braking zone.
    private void Learn()
    {
        float confidence = 0;
        foreach (ref var section in _memory.AsSpan())
        {
            if (section.Observed)
            {
                float risk = Math.Max(section.PeakSlip, section.Error / Math.Max(1f, _halfWidth * .4f));
                float change = Math.Clamp((.46f - risk) * .052f, -.07f, .021f);
                section.Adjustment = Math.Clamp(section.Adjustment + change, -.18f, .09f);
                section.Confidence = Math.Min(1, section.Confidence + .2f);
                section.Observed = false;
            }
            confidence += section.Confidence;
        }
        Learned = confidence / _memory.Length;
    }

    private float SpeedAt(float d)
    {
        d = Wrap(d);
        int i = SurfaceMap.Interval(_layout.Road, d);
        float span = _layout.Road[i + 1].Distance - _layout.Road[i].Distance;
        float t = (d - _layout.Road[i].Distance) / Math.Max(.0001f, span);
        float speed = _line.Speeds[i] + t * (_line.Speeds[i + 1] - _line.Speeds[i]);
        float pace = Lap switch
        {
            0 => .72f,
            1 => .82f,
            _ when _plan == RunPlan.Qualifying => .936f,
            _ when _plan == RunPlan.Push => .903f,
            _ => .86f
        };
        int cell = Cell(d);
        float adjust = _memory[cell].Adjustment;
        float next = _memory[(cell + 1) % _memory.Length].Adjustment;
        pace += adjust * .6f + next * .4f;
        return Math.Clamp(speed * _car.Pace * pace * MathF.Sqrt(TyreGrip), 5, _car.TopSpeed);
    }

    private (float steer, float throttle, float brake) Drive()
    {
        V target;
        float steeringDistance = 3.2f + Speed * .32f;
        if (_state is State.Arriving or State.Departing)
        {
            float s = _pit.Distance;
            target = SurfaceMap.AtDistance(_layout.Pit, s + 2.5f + Speed * .22f);
            TargetSpeed = _pitLimit;
            if (_state == State.Arriving)
                TargetSpeed = Math.Min(TargetSpeed, MathF.Sqrt(7.5f * Math.Max(0, _boxDistance - s - .32f)));
        }
        else
        {
            float d = _road.Distance;
            float look = Wrap(d + steeringDistance);
            target = SurfaceMap.AtDistance(_layout.Road, look, _line.Positions);
            float ahead = Math.Max(2, Speed * .16f);
            TargetSpeed = SpeedAt(d + ahead);
            // Descents lengthen the braking zone. Use the same slope force
            // as the vehicle, leaving some grip for turning into the corner.
            float slope = Grade;
            float safeBrake = Math.Max(2, _car.Grip * TyreGrip * .78f
                + Gravity * slope / MathF.Sqrt(1 + slope * slope));
            // Look beyond the immediate target for slower entries, especially
            // when a past lap identified a poor grip section.
            for (float horizon = 16; horizon < Speed * Speed / (2 * safeBrake); horizon += 16)
            {
                float future = SpeedAt(d + ahead + horizon);
                TargetSpeed = Math.Min(TargetSpeed, MathF.Sqrt(future * future + 2 * horizon * safeBrake));
            }
            if (PitRequested)
            {
                float remaining = Wrap(_pitEntry - d);
                float blend = Math.Clamp((60 + steeringDistance - remaining) / 60, 0, 1);
                target = V.Lerp(target, SurfaceMap.AtDistance(_layout.Road, look), blend);
                TargetSpeed = Math.Min(TargetSpeed,
                    MathF.Sqrt(_pitLimit * _pitLimit + 2 * safeBrake * Math.Max(0, remaining - 8)));
            }
            if (Math.Abs(_road.Offset) > _halfWidth + 1)
            {
                TargetSpeed = Math.Min(TargetSpeed, 7);
                target = SurfaceMap.AtDistance(_layout.Road, Wrap(d + 10));
            }
        }

        V delta = target - Position;
        float side = V.Dot(SurfaceMap.Right(Forward), delta);
        float curvature = 2 * side / Math.Max(.1f, delta.LengthSquared());
        float steer = curvature / _car.MaxCurvature(Speed);
        if (V.Dot(delta, Forward) < 0)
        {
            steer = MathF.CopySign(1f, side);
            TargetSpeed = Math.Min(TargetSpeed, 5);
        }
        // Ease the brake off as the front tyres take a set. Feed power back
        // in as steering unwinds. Pedals share the same tyre budget as steering.
        float turn = Math.Abs(curvature) * Speed * Speed / (_car.GripAt(Speed) * TyreGrip);
        float reserve = MathF.Sqrt(Math.Max(.05f, 1 - turn * turn));
        float error = TargetSpeed - _velocity;
        float throttle = Math.Clamp(error * .46f + .035f, 0, Math.Min(1, reserve * 1.65f));
        float brake = Math.Clamp(-error * .31f, 0, Math.Min(1, reserve + .12f));
        return (steer, throttle, brake);
    }
}

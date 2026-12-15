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
    private V[]? _attackLine;
    private float[]? _attackSpeeds;
    private float[]? _apexMiss;
    private bool Attacking => Lap >= 2 && _plan != RunPlan.LongRun;
    public float Learned { get; private set; }
    /// <summary>Mean signed correction across the lap, as a fraction of reference speed.</summary>
    public float LearnedPace { get; private set; }
    public float TargetSpeed { get; private set; }

    public string DriverStatus => _state switch
    {
        State.Box => "IN BOX",
        State.Service => "TYRE CHANGE",
        _ when RedStop => Speed >= .15f ? "STOPPING" : "AWAITING TOW",
        _ when HasTornTyre => "TORN TYRE",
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
        float confidence = 0, correction = 0;
        for (int i = 0; i < _memory.Length; ++i)
        {
            _memory[i].Adjustment = Math.Clamp(values[i * 2], -.18f, .09f);
            _memory[i].Confidence = Math.Clamp(values[i * 2 + 1], 0, 1);
            confidence += _memory[i].Confidence;
            correction += _memory[i].Adjustment;
        }
        Learned = confidence / _memory.Length;
        LearnedPace = correction / _memory.Length;
    }

    private int Cell(float distance) => Math.Min(_memory.Length - 1, (int)(distance * _memory.Length / _layout.Length));

    private void Observe()
    {
        ref var section = ref _memory[Cell(_road.Distance)];
        V[] line = Attacking && _attackLine != null ? _attackLine : _line.Positions;
        var point = V.Lerp(line[_road.Index], line[_road.Index + 1], _road.Fraction);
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
        float confidence = 0, correction = 0;
        // A slow out lap says little about grip at the limit. Allow a larger
        // upward step only once we've observed the actual flying line at speed.
        float step = _plan == RunPlan.LongRun ? .021f : Lap < 2 ? .0075f : .026f;
        foreach (ref var section in _memory.AsSpan())
        {
            if (section.Observed)
            {
                float risk = Math.Max(section.PeakSlip, section.Error / Math.Max(1f, _halfWidth * .32f));
                float change = Math.Clamp((.42f - risk) * .09f, -.07f, step);
                section.Adjustment = Math.Clamp(section.Adjustment + change, -.18f, .09f);
                section.Confidence = Math.Min(1, section.Confidence + .2f);
                section.Observed = false;
            }
            confidence += section.Confidence;
            correction += section.Adjustment;
        }
        Learned = confidence / _memory.Length;
        LearnedPace = correction / _memory.Length;
    }

    // At a painted inside apex put the inner tyres over the edge. Smooth the approach and
    // departure over tens of metres, and keep the car's centre on the asphalt.
    private void PlanApexes()
    {
        var road = _layout.Road;
        int n = road.Length - 1;
        float limit = _halfWidth - .32f;
        var depth = new V[n];
        var offset = new float[n];
        _apexMiss = new float[road.Length];
        for (int i = 0; i < n; ++i)
            offset[i] = V.Dot(_line.Positions[i] - road[i].Position, SurfaceMap.Right(road[i].Tangent));
        for (int i = 0; i < n; ++i)
        {
            int sign = Math.Sign(offset[i]);
            if (Math.Abs(offset[i]) < 1) continue;
            int prev = (i+n-1)%n, next = (i+1)%n;
            if (offset[prev]*sign > offset[i]*sign || offset[next]*sign >= offset[i]*sign) continue;
            float turn = V.Dot(road[next].Tangent-road[prev].Tangent, SurfaceMap.Right(road[i].Tangent));
            if (turn*sign <= .001f) continue;
            bool painted = sign > 0 ? road[i].RightKerb : road[i].LeftKerb;
            float move = painted && Math.Abs(offset[i]) >= _halfWidth - 3.5f ? limit - Math.Abs(offset[i]) : 0;
            // Some apexes are harder to judge on a first visit. A fixed per-bend
            // seed gives repeatable mistakes independent of frame rate or replay speed.
            uint key = unchecked((uint)(i + road[i].Segment * 31) * 2654435761u);
            float miss = Math.Max(0, (key >> 24) / 255f * 1.3f - .4f);
            if (move == 0 && miss == 0) continue;
            float reach = Math.Clamp(_line.Speeds[i]*1.95f, 26, 95);
            for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k < n/2; ++k)
            {
                int j = (i+n+k*side)%n;
                float d = Math.Abs(road[j].Distance-road[i].Distance);
                float u = Math.Min(d,_layout.Length-d) / reach;
                if (u >= 1) break;
                float shift = move*(1-u*u*(3-2*u));
                // Taper both sides independently so linked apexes blend across a chicane.
                if (sign > 0) depth[j].X = Math.Max(depth[j].X, shift);
                else depth[j].Y = Math.Max(depth[j].Y, shift);
                // Miss towards the centre of the road, never further onto the kerb.
                float wide = Math.Min(sign*offset[j]*.5f, miss*(1-u*u)*(1-u*u));
                if (wide > Math.Abs(_apexMiss[j])) _apexMiss[j] = -sign*wide;
            }
        }
        var line = new V[road.Length];
        for (int i = 0; i < n; ++i)
            line[i] = road[i].Position + SurfaceMap.Right(road[i].Tangent)*
                Math.Clamp(offset[i]+depth[i].X-depth[i].Y, -limit, limit);
        line[n] = line[0];
        _apexMiss[n] = _apexMiss[0];
        _attackLine = line;
        _attackSpeeds = AttackSpeeds(line);
    }

    private V AimAt(float look)
    {
        var road = _layout.Road;
        int i = SurfaceMap.Interval(road, look);
        float u = Math.Clamp((look - road[i].Distance) / Math.Max(.0001f, road[i+1].Distance-road[i].Distance), 0, 1);
        var line = Attacking ? _attackLine! : _line.Positions;
        V target = V.Lerp(line[i], line[i+1], u);
        if (PitRequested || !LapValid || Math.Abs(_road.Offset) > _halfWidth || _apexMiss == null)
            return target;
        float miss = _apexMiss[i] + u*(_apexMiss[i+1]-_apexMiss[i]);
        if (miss == 0) return target;
        int cell = Cell(look);
        float fraction = look * _memory.Length / _layout.Length - cell;
        float confidence = _memory[cell].Confidence;
        confidence += fraction * (_memory[(cell+1)%_memory.Length].Confidence-confidence);
        DriverError = miss * (1-confidence) * (1-confidence);
        return target + SurfaceMap.Right(V.Lerp(road[i].Tangent, road[i+1].Tangent, u)) * DriverError;
    }

    // Solve v² / radius = mechanical grip + downforce * (v / top speed)²,
    // then work backwards from each apex to find the latest safe braking point.
    // On exit, let the actual powertrain determine how quickly the car can accelerate.
    private float[] AttackSpeeds(V[] line)
    {
        int n = line.Length - 1;
        var v2 = new float[n+1];
        var bend = new float[n];
        float top2 = _car.TopSpeed * _car.TopSpeed;
        for (int i = 0; i < n; ++i)
        {
            V a = line[i] - line[(i+n-4)%n], b = line[(i+4)%n] - line[i];
            float denominator = a.Length()*b.Length()*(a+b).Length();
            bend[i] = 2*Math.Abs(V.Dot(SurfaceMap.Right(a),b))/Math.Max(.0001f,denominator);
            // Apply the powertrain speed limit only after tyre and driver margins.
            // Otherwise a cautious apex target also throttles the car on every straight.
            v2[i] = Math.Min(top2*1.6f, _car.Grip / Math.Max(.0001f, bend[i] - _car.Downforce/top2));
        }
        for (int pass = 0; pass < 2; ++pass)
        for (int i = n-1; i >= 0; --i)
        {
            int j = (i+1)%n;
            float grip = _car.Grip + _car.Downforce*Math.Min(1,v2[j]/top2);
            float turn = bend[j]*v2[j]/grip;
            float slope = _layout.Road[i].Grade;
            float decel = grip*.85f*MathF.Sqrt(Math.Max(.05f,1-turn*turn))
                        + Gravity*slope/MathF.Sqrt(1+slope*slope);
            v2[i] = Math.Min(v2[i], v2[j] + 2*Math.Max(1,decel)*V.Distance(line[i],line[j]));
        }
        for (int i = 0; i < n; ++i) v2[i] = MathF.Sqrt(v2[i]);
        v2[n] = v2[0];
        return v2;
    }

    private float SpeedAt(float d)
    {
        d = Wrap(d);
        int i = SurfaceMap.Interval(_layout.Road, d);
        float span = _layout.Road[i + 1].Distance - _layout.Road[i].Distance;
        float t = (d - _layout.Road[i].Distance) / Math.Max(.0001f, span);
        float[] speeds = Attacking ? _attackSpeeds! : _line.Speeds;
        float speed = speeds[i] + t * (speeds[i + 1] - speeds[i]);
        float pace = Lap switch
        {
            0 => .72f,
            1 => .82f,
            _ when _plan == RunPlan.Qualifying => .90f,
            _ when _plan == RunPlan.Push => .88f,
            _ => .86f
        };
        int cell = Cell(d);
        float adjust = _memory[cell].Adjustment;
        float next = _memory[(cell + 1) % _memory.Length].Adjustment;
        float fraction = d * _memory.Length / _layout.Length - cell;
        pace += adjust + (next-adjust)*fraction;
        float grip = TyreGrip;
        if (Attacking)
        {
            // A worn tyre slows a high-downforce car twice: it also loses aero load
            // as it slows. Re-solve the lateral limit at the current grip level.
            float aero = _car.Downforce * Math.Min(1, speed*speed/(_car.TopSpeed*_car.TopSpeed));
            grip /= 1 + (1-grip)*aero/_car.Grip;
        }
        return Math.Clamp(speed * (Attacking ? 1 : _car.Pace) * pace * MathF.Sqrt(grip), 5, _car.TopSpeed);
    }

    private (float steer, float throttle, float brake) Drive()
    {
        DriverError = 0;
        if (_apexMiss == null) PlanApexes();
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
            target = AimAt(look);
            float ahead = Math.Max(2, Speed * .16f);
            TargetSpeed = SpeedAt(d + ahead);
            // Descents lengthen the braking zone. Use the same slope force
            // as the vehicle, leaving some grip for turning into the corner.
            float slope = Grade;
            float braking = Attacking ? _car.GripAt(Speed*.7f)*.92f : _car.Grip*.78f;
            float safeBrake = Math.Max(2, braking * TyreGrip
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
        if (HasTornTyre) steer -= _wheelPull * Math.Min(1, Speed / 8);
        if (V.Dot(delta, Forward) < 0)
        {
            steer = MathF.CopySign(1f, side);
            TargetSpeed = Math.Min(TargetSpeed, 5);
        }
        // Ease the brake off as the front tyres take a set. Feed power back
        // in as steering unwinds. Pedals share the same tyre budget as steering.
        float turn = Math.Abs(curvature) * Speed * Speed / (_car.GripAt(Speed) * TyreGrip);
        float reserve = MathF.Sqrt(Math.Max(.05f, 1 - turn * turn));
        if (HasTornTyre) TargetSpeed=Math.Min(TargetSpeed,16);
        else if (_stoppage!=TrackFlag.None) TargetSpeed=Math.Min(TargetSpeed,22);
        else if (Damage>0) TargetSpeed=Math.Min(TargetSpeed,38);
        float error = TargetSpeed - _velocity;
        float throttle = Math.Clamp(error * .46f + .035f, 0, Math.Min(1, reserve * 1.65f));
        float brake = Math.Clamp(-error * .31f, 0, Math.Min(1, reserve + .12f));
        if (Attacking && _state == State.Running && !PitRequested)
        {
            float drive = Math.Min(_car.DriveForce, _car.Power / Math.Max(Speed, 1)) / (_car.Mass + _car.FuelMass * Fuel);
            float available = _car.GripAt(Speed) * TyreGrip * reserve;
            throttle = Math.Min(throttle, available*.87f/drive);
            brake = Math.Min(brake, available*.93f/(_car.GripAt(Speed)*1.04f));
        }
        return (steer, throttle, brake);
    }
}

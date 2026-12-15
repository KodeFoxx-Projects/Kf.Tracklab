using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum PaceOrder { Plan, Conserve, Push, Qualifying }

public sealed partial class HotLap
{
    public PaceOrder Order { get; private set; }
    /// <summary>A full lap eligible for timing. The count still reflects real line crossings.</summary>
    public bool FlyingLap { get; private set; }
    public bool QualifyingQueued => Order == PaceOrder.Qualifying && !FlyingLap && !FinishRequested && !PitRequested;
    public bool WarmingTyres => _weave > .04f && AutoDrive && !PitRequested && _state == State.Running && Lap == 0;
    public bool ManagingHeat { get; private set; }
    public bool CorrectingLine => _correctionTime > 0;
    private float _weave;
    private float _heatRelief, _errorTime, _correctionTime, _lineRelief, _hotTime, _coolTime;

    public bool SetPaceOrder(PaceOrder order)
    {
        if (!AutoDrive || StagingCrash || _state is State.Arriving or State.Service || PitRequested || FinishRequested ||
            Damage > 0 || !Enum.IsDefined(order)) return false;
        Order = order;
        return true;
    }

    private void ResetOrders()
    {
        Order = PaceOrder.Plan;
        FlyingLap = false;
        ManagingHeat = false;
        _weave = _heatRelief = _errorTime = _correctionTime = _lineRelief = _hotTime = _coolTime = 0;
    }

    // Both drivers get the same diagnosis. Only Drive applies it to the car.
    // A cold reset or service clears the latch independently of the radio.
    private void CheckFeedback(float dt)
    {
        // A high-downforce car can sit above 110°C indefinitely under load.
        // Accept sustained recovery too, with at least 5°C of hysteresis.
        bool highLoad = _car.Downforce > _car.Grip;
        float recovery = highLoad || _hotTime > 55 ? 120 : 116;
        _coolTime = ManagingHeat && TyreTemp < recovery ? _coolTime + dt : 0;
        ManagingHeat = ManagingHeat ? TyreTemp >= 110 && _coolTime < 1.5f : TyreTemp >= 125;
        bool running = _state == State.Running && !PitRequested && !RedStop && Damage == 0;
        // A qualifying request trades a little more tyre life for speed until 130°C.
        float heat = ManagingHeat && _state == State.Running ? Math.Clamp((TyreTemp - 110) / 15, .2f, 1.25f) : 0;
        _hotTime = ManagingHeat ? _hotTime + dt : 0;
        bool qualifying = Order == PaceOrder.Qualifying || (Order == PaceOrder.Plan && _plan == RunPlan.Qualifying);
        if (Order == PaceOrder.Push || qualifying)
            heat *= 1 - (qualifying ? .22f : .12f) * Math.Clamp((130 - TyreTemp) / 5, 0, 1);
        // If a light lift cannot shed the heat, take a deeper lift. The
        // downforce car needs this sooner because of its heavy corner loads.
        if (_hotTime > (highLoad ? 10 : 70)) heat = 1.35f;
        _heatRelief += Math.Clamp(heat - _heatRelief, -.65f * dt, .55f * dt);

        // Ignore small corrections and brief kerb strikes. Require sustained
        // lateral slip or an actual missed target before easing off the power.
        bool sliding = Slip > .60f && Math.Abs(LateralG) > .35f;
        bool mistake = Math.Abs(DriverError) >= .43f;
        _errorTime = running && Speed > 12 && (sliding || mistake) ? _errorTime + dt : 0;
        _correctionTime = !running ? 0 : _errorTime >= .12f ? 1.8f : Math.Max(0, _correctionTime - dt);
        _lineRelief += Math.Clamp((CorrectingLine ? 1 : 0) - _lineRelief, -1.6f * dt, 2.4f * dt);
    }

    // Keep the selected fuel load. Change the driver's margin, including
    // on preparation laps, without removing the tyre or braking limits.
    private float PlannedPace()
    {
        if (!FlyingLap)
        {
            float preparation = Lap == 0 ? .755f : .845f;
            return preparation + (Order switch
            {
                PaceOrder.Conserve => -.06f,
                PaceOrder.Push => .025f,
                PaceOrder.Qualifying => .045f,
                _ => 0
            });
        }
        return Order switch
        {
            PaceOrder.Conserve => .78f,
            PaceOrder.Push => _plan == RunPlan.Qualifying ? .902f : .892f,
            PaceOrder.Qualifying => .905f,
            _ when _plan == RunPlan.Qualifying => .90f,
            _ when _plan == RunPlan.Push => .88f,
            _ => .86f
        };
    }

    // A cold car on a clear straight can gently work the tyres. Cap lateral
    // demand using a = v² A (2π / wavelength)². Heat comes from Integrate's
    // normal steering load and slip, never from an artificial temperature bonus.
    private V WarmTarget(V target, float look, float dt)
    {
        // Use unwrapped distance from the timing line to keep the weave
        // continuous when the road sample index wraps back to zero.
        const float frequency = MathF.Tau / 82;
        var right = SurfaceMap.Right(_road.Forward);
        float width = 0;
        if (!PitRequested && !CorrectingLine && LapValid && Damage == 0 && TyreTemp < 85 &&
            Speed > 12 && Throttle > .08f && Brake < .01f && Slip < .14f &&
            Surface == Surface.Asphalt && Gear > 0)
        {
            var road = _layout.Road;
            int ahead = SurfaceMap.Interval(road, Wrap(look + Speed * .7f + 6));
            float offset = _road.Offset + V.Dot(target - Position, right);
            float clearance = _halfWidth - _car.HalfWidth - Math.Max(Math.Abs(_road.Offset), Math.Abs(offset));
            if (clearance > 2 && road[_road.Index].Segment == road[ahead].Segment &&
                V.Dot(_road.Forward, road[ahead].Tangent) > .9998f && V.Dot(_road.Forward, Forward) > .994f)
            {
                float capacity = .40f * _car.Grip / (Speed * Speed * frequency * frequency);
                width = Math.Min(1.12f, Math.Min(clearance - 2, capacity)) *
                    Math.Min(1, Math.Min((85 - TyreTemp) * .15f, (_layout.Length - Progress) / 30));
            }
        }
        _weave += Math.Clamp(width - _weave, -3.2f * dt, 1.8f * dt);
        float distance = Progress + Wrap(look - _road.Distance);
        return target + right * (_weave * MathF.Sin(distance * frequency));
    }
}

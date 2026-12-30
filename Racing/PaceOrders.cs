using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum PaceOrder { Plan, Conserve, Push, Qualifying }
internal enum LineAdvice { None, ColdTyres, Throttle, Steering, BrakeEntry }

public sealed partial class HotLap
{
    public PaceOrder Order { get; private set; }
    /// <summary>A full lap eligible for timing. The count still reflects real line crossings.</summary>
    public bool FlyingLap { get; private set; }
    public bool QualifyingQueued => Order == PaceOrder.Qualifying && !FlyingLap &&
        (Lap>0 || timeFirstLap!=false) && !FinishRequested && !PitRequested;
    // Timing is a stint choice for either driver. Pace orders only affect
    // the AI, and handing over the wheel cannot cancel an armed attempt.
    bool? timeFirstLap;
    public bool CanChooseFirstLap => Lap==0 && !FlyingLap && !IsPractice && !PitRequested &&
        !FinishRequested && !StagingCrash && !RedStop && Damage==0;
    public bool NextLapTimed => !IsPractice && !PitRequested && !FinishRequested &&
        (Lap>0 || (timeFirstLap ?? (_plan==RunPlan.Push || QualifyingQueued)));

    public bool SetFirstLapTimed(bool timed)
    {
        if(!CanChooseFirstLap) return false;
        timeFirstLap=timed;
        return true;
    }
    public bool WarmingTyres => _weave > .04f && CanWeave;
    // Advise a cooldown before a forced lift. Do not flicker between
    // readiness states as the driver alternates straights and bends.
    public string TyreReadiness => ManagingHeat || WindowTemp >= 115 ? "Cool down" :
        WindowTemp < 78 ? "Preparing tyres" : "Ready";
    public float WeaveSeconds { get; private set; }
    /// <summary>Largest actual lateral offset from the line during preparation.</summary>
    public float PeakWeaveMetres { get; private set; }
    public bool ManagingHeat { get; private set; }
    public bool CorrectingLine => _correctionTime > 0;
    internal int CorrectionNumber { get; private set; }
    internal LineAdvice Correction { get; private set; }
    float _overshootTime;
    private float _weave, _weavePhase;
    private float _heatRelief, _errorTime, _correctionTime, _lineRelief, _hotTime, _coolTime;

    public bool SetPaceOrder(PaceOrder order)
    {
        if (IsPractice || !AutoDrive || StagingCrash || _state is State.Arriving or State.Service || PitRequested || FinishRequested ||
            Damage > 0 || !Enum.IsDefined(order)) return false;
        Order = order;
        return true;
    }

    private void ResetOrders()
    {
        Order = PaceOrder.Plan;
        CoachedKnot = -1;
        FlyingLap = false;
        timeFirstLap = null;
        ManagingHeat = false;
        Correction = LineAdvice.None;
        _overshootTime = 0;
        _weave = _heatRelief = _errorTime = _correctionTime = _lineRelief = _hotTime = _coolTime = 0;
        WeaveSeconds = PeakWeaveMetres = _weavePhase = 0;
    }

    public int CoachedKnot { get; private set; } = -1;
    public void CancelCoaching() => CoachedKnot = -1;
    public bool CoachingActive => CornerRelief(_road.Distance) > 0;
    private float _coachedApex, _coaching;

    public void CoachCorner(int knot)
    {
        if (!AutoDrive || IsPractice || RedStop || Damage > 0 || PitRequested ||
            !CornerPractice.CanStart(_layout, knot)) return;
        CoachedKnot = knot;
        _coachedApex = _layout.Road[Array.FindIndex(_layout.Road, s => s.Segment == knot)].Distance;
        _coaching = 1;
    }

    // Apply to the same approach on every lap. Query at the driver's
    // preview distance too, so slowing begins before the apex.
    private float CornerRelief(float distance)
    {
        if (CoachedKnot < 0 || !AutoDrive || PitRequested || Damage > 0 || _state != State.Running) return 0;
        float offset = distance - _coachedApex;
        if (offset > _layout.Length / 2) offset -= _layout.Length;
        if (offset < -_layout.Length / 2) offset += _layout.Length;
        float u = Math.Abs(offset) / Math.Min(_layout.Length * .25f, offset < 0 ? 95 : 70);
        return u >= 1 ? 0 : _coaching * (1 - u * u * (3 - 2 * u));
    }

    public void ReportCoaching(int knot, bool improved)
    {
        if (!AutoDrive || CoachedKnot < 0 || knot != CoachedKnot || _coaching < 1 ||
            !LapValid || PitRequested || Damage > 0) return;
        // Only a completed comparison is evidence. Do not count repeat UI
        // notifications twice or use nearby straights to change local trust.
        int i = Cell(_coachedApex);
        ref var section = ref _memory[i];
        float confidence = Math.Clamp(section.Confidence + (improved ? .08f : -.06f), 0, 1);
        _confidenceSum += (double)confidence - section.Confidence;
        section.Confidence = confidence;
        if (improved) _coaching = .5f;
        else CoachedKnot = -1;
    }

    // Both drivers get the same diagnosis. Only Drive applies it to the car.
    // A cold reset or service clears the latch independently of the radio.
    private void CheckFeedback(float dt)
    {
        if (WarmingTyres)
        {
            WeaveSeconds += dt;
            PeakWeaveMetres = Math.Max(PeakWeaveMetres, PreparationOffset());
        }
        // A high-downforce car can sit above 110°C indefinitely under load.
        // Accept sustained recovery too, with at least 5°C of hysteresis.
        bool highLoad = _car.Downforce > _car.Grip;
        float recovery = highLoad || _hotTime > 55 ? 120 : 116;
        _coolTime = ManagingHeat && WindowTemp < recovery ? _coolTime + dt : 0;
        ManagingHeat = ManagingHeat ? WindowTemp >= 110 && _coolTime < 1.5f : WindowTemp >= 125;
        bool running = _state == State.Running && !PitRequested && !RedStop && Damage == 0;
        // A qualifying request trades a little more tyre life for speed until 130°C.
        float heat = ManagingHeat && _state == State.Running ? Math.Clamp((WindowTemp - 110) / 15, .2f, 1.25f) : 0;
        _hotTime = ManagingHeat ? _hotTime + dt : 0;
        bool qualifying = Order == PaceOrder.Qualifying || (Order == PaceOrder.Plan && _plan == RunPlan.Qualifying);
        if (Order == PaceOrder.Push || qualifying)
            heat *= 1 - (qualifying ? .22f : .12f) * Math.Clamp((130 - WindowTemp) / 5, 0, 1);
        // If a light lift cannot shed the heat, take a deeper lift. The
        // downforce car needs this sooner because of its heavy corner loads.
        if (_hotTime > (highLoad ? 10 : 70)) heat = 1.35f;
        _heatRelief += Math.Clamp(heat - _heatRelief, -.65f * dt, .55f * dt);

        // Ignore small corrections and brief kerb strikes. Require sustained
        // lateral slip or an actual missed target before easing off the power.
        bool sliding = Slip > .60f && Math.Abs(LateralG) > .35f;
        bool mistake = Math.Abs(DriverError) >= .43f;
        _errorTime = running && Speed > 12 && (sliding || mistake) ? _errorTime + dt : 0;
        bool wasCorrecting = CorrectingLine;
        _correctionTime = !running ? 0 : _errorTime >= .12f ? 1.8f : Math.Max(0, _correctionTime - dt);
        _lineRelief += Math.Clamp((CorrectingLine ? 1 : 0) - _lineRelief, -1.6f * dt, 2.4f * dt);

        // The driver can be off the pedal by the time a sustained slide is
        // detected. Remember actual overspeed under braking for the approach.
        // A manual driver has no AI target. Use the same on-road pace guide.
        _overshootTime = running && FlyingLap ? Math.Max(0, _overshootTime - dt) : 0;
        if (running && FlyingLap && Brake > .18f && LongitudinalG < -.22f && WindowTemp >= 78)
        {
            float target = AutoDrive ? TargetSpeed : SpeedAt(_road.Distance);
            if (target > 0 && Speed > target + Math.Max(2, target * .05f)) _overshootTime = .4f;
        }
        if (!CorrectingLine) Correction = LineAdvice.None;
        else if (!wasCorrecting)
        {
            ++CorrectionNumber;
            // Diagnose at the physics tick, independently of controller type,
            // rendering rate or how long the radio queue is busy.
            Correction = !sliding ? LineAdvice.None :
                WindowTemp < 78 ? LineAdvice.ColdTyres :
                _overshootTime > 0 && Throttle < .1f ? LineAdvice.BrakeEntry :
                Throttle > .2f && Brake < .05f && RearUtilisation >= 1 ? LineAdvice.Throttle :
                Math.Abs(Steering) > .35f && Brake < .05f && FrontUtilisation >= 1 ? LineAdvice.Steering :
                LineAdvice.None;
            if(sliding && Correction!=LineAdvice.BrakeEntry) NoteSlide();
        }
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

    private bool CanWeave => !IsPractice && AutoDrive && _state == State.Running && Lap == 0 && LapValid &&
        !PitRequested && !FinishRequested && !StagingCrash && Damage == 0 && !CorrectingLine && Brake <= .05f &&
        Flag is TrackFlag.None or TrackFlag.Green && Surface == Surface.Asphalt && Gear > 0;

    private float PreparationOffset()
    {
        V line = V.Lerp(PreparationLine[_road.Index], PreparationLine[_road.Index + 1], _road.Fraction);
        return Math.Abs(V.Dot(Position - line, SurfaceMap.Right(_road.Forward)));
    }

    // Limit both heading change and lateral acceleration (A * angular speed²).
    // Lengthen the weave on fast straights so it stays visible without using
    // the whole grip budget. All heat comes from actual load and slip.
    private V WarmTarget(V target, float look, float dt)
    {
        if (!CanWeave)
        {
            _weave = 0;
            return target;
        }
        float frequency = Math.Min(MathF.Tau / 88, MathF.Tau / (Math.Max(1, Speed) * 3f));
        _weavePhase = (_weavePhase + Speed * frequency * dt) % MathF.Tau;
        var right = SurfaceMap.Right(_road.Forward);
        float width = 0;
        if (WindowTemp < 85 && Speed > 12 && Throttle > .08f && Brake < .01f && Slip < .14f)
        {
            var road = _layout.Road;
            int ahead = SurfaceMap.Interval(road, Wrap(look + Speed * .95f + 6));
            float offset = _road.Offset + V.Dot(target - Position, right);
            float clearance = RoadHalf - _car.HalfWidth - Math.Max(Math.Abs(_road.Offset), Math.Abs(offset));
            // Settle onto the normal line first after a merge from the pits.
            if (clearance > 2 && (_weave > 0 || PreparationOffset() < .75f) &&
                road[_road.Index].Segment == road[ahead].Segment &&
                V.Dot(_road.Forward, road[ahead].Tangent) > .9998f && V.Dot(_road.Forward, Forward) > .993f &&
                SpeedAt(look + Speed * .5f) > Speed * .96f)
            {
                float capacity = .40f * _car.Grip * Math.Min(1, _rubber.Grip) / (Speed * Speed * frequency * frequency);
                float toLine = (_layout.Length - Progress) / Speed;
                width = Math.Min(1.55f, Math.Min(clearance - 2, capacity)) *
                    Math.Clamp(Math.Min((85 - WindowTemp) * .125f, toLine - .55f), 0, 1);
            }
        }
        _weave += Math.Clamp(width - _weave, -3.2f * dt, 1.8f * dt);
        float phase = _weavePhase + Wrap(look - _road.Distance) * frequency;
        return target + right * (_weave * MathF.Sin(phase));
    }
}

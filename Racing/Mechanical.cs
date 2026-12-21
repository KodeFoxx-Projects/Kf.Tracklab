using System;

namespace TrackLab;

public sealed partial class HotLap
{
    // Kerb stress and suspension damage are opt-in. Wall collisions, pit
    // service and the red-flag / flatbed sequence are shared by both modes.
    public bool MechanicalTrouble { get; set; }
    public float MechanicalRisk { get; private set; }
    public int SuspensionWheel { get; private set; } = -1;
    public bool SuspensionBroken { get; private set; }
    public bool ParkedByEngineer { get; private set; }
    public bool KerbFailure { get; private set; }
    public bool DriverRequestsHelp { get; private set; }
    public int DamageEvent { get; private set; }

    private float SuspensionPull => SuspensionWheel < 0 || SuspensionBroken ? 0 :
        (SuspensionWheel % 2 == 0 ? -1 : 1) * (SuspensionWheel < 2 ? .035f : .02f) * Math.Min(1, Speed / 8);

    private void RepairMechanics()
    {
        MechanicalRisk = 0;
        SuspensionWheel = -1;
        SuspensionBroken = DriverRequestsHelp = KerbFailure = ParkedByEngineer = false;
    }

    private void ReportDamage(bool kerb)
    {
        KerbFailure = kerb;
        ++DamageEvent;
        // The decision belongs to this incident. Reading the flag, changing
        // cameras or skipping radio playback never rolls the dice again.
        DriverRequestsHelp = RedStop || HasLostWheel || SuspensionBroken || AskForService(Random.Shared.Next(100));
    }

    internal static bool AskForService(int roll) => roll < 72;

    // Equivalent stress in this simulation, not a component life rating.
    // Stay off the four-patch sampler until the car is near a kerb.
    private void CheckKerbLoad(float dt)
    {
        if (!MechanicalTrouble || IsPractice || _state != State.Running || RedStop || PitRequested ||
            Speed < 16 || Math.Abs(_road.Offset) < _halfWidth - _car.HalfWidth - .5f * _car.Wheelbase) return;
        float contact = Tyres.Kerb;
        if (contact == 0) return;
        float speed = Speed / _car.TopSpeed;
        // A brief, settled apex clip adds very little. Repeated high-speed
        // loaded strikes, especially while sliding, are the real risk.
        float hard = Math.Max(0, speed - .5f) * .35f + .85f * Math.Max(0, Slip - .15f);
        float stress = dt * contact * hard * hard * (1 + Math.Abs(LateralG)) * .08f;
        AddKerbStress(stress*(1-_car.KerbCompliance), _road.Offset < 0 ? 0 : 1);
    }

    internal void AddKerbStress(float stress, int side)
    {
        if (!MechanicalTrouble || KerbFailure || RedStop || IsPractice || _state != State.Running ||
            PitRequested || stress <= 0) return;
        MechanicalRisk = Math.Min(1, MechanicalRisk + stress / _car.ImpactResistance);
        if (MechanicalRisk < 1) return;
        // Repeated strikes with a heavily slipping driven tyre tear its
        // carcass. At lower slip the leading suspension takes the blow.
        ImpactSide = side == 0 ? -1 : 1;
        ImpactSpeed = 0;
        ImpactWheel = -1;
        if (Slip > .45f)
        {
            ImpactWheel = _car.FrontDrive ? side : side + 2;
            _wheels[ImpactWheel] = WheelDamage.Torn;
            RecalculateWheels();
        }
        else
        {
            SuspensionWheel = side;
            SuspensionBroken = Speed > _car.TopSpeed * .78f || Math.Abs(LateralG) > 2.2f;
        }
        Damage = Math.Min(4, Damage + (SuspensionBroken ? 2 : 1));
        LapValid = false;
        RequestPit();
        if (SuspensionBroken)
        {
            Hazard(TrackFlag.DoubleYellow, 3);
            _stoppage = TrackFlag.Red;
        }
        ReportDamage(true);
    }

    private void ImpactStress(float normalSpeed, int index, bool severe)
    {
        if (!MechanicalTrouble || IsPractice) return;
        float load = normalSpeed / _car.ImpactResistance;
        MechanicalRisk = Math.Min(1, MechanicalRisk + load * load / 1156);
        if (MechanicalRisk < .45f && !severe) return;
        SuspensionWheel = index;
        SuspensionBroken = severe || MechanicalRisk >= 1;
    }

    /// <summary>Retire a damaged car in place. The normal red-flag deceleration
    /// keeps slowing the car to a stop before dispatching recovery.</summary>
    public bool ParkForRecovery()
    {
        if (IsPractice || RedStop || StagingCrash || Damage == 0 ||
            _state is not (State.Running or State.Departing)) return false;
        ParkedByEngineer = true;
        LapValid = FinishRequested = false;
        InvalidateSplits();
        Hazard(TrackFlag.DoubleYellow, 3);
        _stoppage = TrackFlag.Red;
        return true;
    }

    private void RecalculateWheels()
    {
        HasLostWheel = Array.IndexOf(_wheels, WheelDamage.Detached) >= 0;
        HasTornTyre = Array.IndexOf(_wheels, WheelDamage.Torn) >= 0;
        _wheelPull = 0;
        for (int i = 0; i < 4; ++i)
            if (_wheels[i] == WheelDamage.Torn) _wheelPull += (i % 2 == 0 ? -1 : 1) * (i < 2 ? .04f : .018f);
    }
}

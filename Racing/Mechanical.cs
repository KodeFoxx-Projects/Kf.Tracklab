using System;

namespace TrackLab;

// Fractions of the class's aerodynamic load, not of its mechanical grip.
// These are game tuning parameters. Underfloor and body load survive a lost wing.
internal readonly record struct AeroDamage(bool Front, bool Rear, float FrontLoss, float RearLoss)
{
    public float Loss => FrontLoss + RearLoss;
    public float Grip(Vehicle car,float speed)
    {
        float clean=car.GripAt(speed);
        return clean-(clean-car.Grip)*Loss;
    }

    // The removed load acts at its axle. A missing splitter shifts the
    // remaining balance rearward, a lost rear wing makes the tail less stable.
    public float FrontBias(Vehicle car,float speed,float front)
    {
        float available=Grip(car,speed);
        float aero=(car.GripAt(speed)-car.Grip)/available;
        return (front*Loss-FrontLoss)*aero;
    }

    // Solve v² / radius = mechanical grip + remaining aero × v² for
    // the same corner at the reduced coefficient of downforce.
    public float CornerSpeed(Vehicle car,float speed) =>
        speed/MathF.Sqrt(1+Loss*(car.GripAt(speed)-car.Grip)/car.Grip);

    public AeroDamage Strike(CarClass type,float load,bool rear)
    {
        var (nose,tail,opposite,splitter,wing)=type switch
        {
            CarClass.Formula => (9,12,34,.28f,.33f),
            CarClass.GT => (13,15,37,.21f,.31f),
            CarClass.ClioCup => (17,21,41,.09f,.12f),
            CarClass.M2CS => (16,18,41,.12f,.23f),
            CarClass.FunCup => (15,17,38,.11f,.24f),
            _ => (20,24,44,0f,0f)
        };
        bool front=Front || load>=(rear ? opposite : nose);
        bool back=Rear || load>=(rear ? tail : opposite);
        return new(front,back,front?splitter:0,back?wing:0);
    }
}

public sealed partial class HotLap
{
    // Kerb stress and suspension damage are opt-in. Wall collisions, pit
    // service and the red-flag / flatbed sequence are shared by both modes.
    public bool MechanicalTrouble { get; set; }
    public float MechanicalRisk { get; private set; }
    public int SuspensionWheel { get; private set; } = -1;
    public bool SuspensionBroken { get; private set; }
    public bool ParkedByEngineer { get; private set; }
    public bool DriverRequestedTow { get; private set; }
    public bool KerbFailure { get; private set; }
    public bool DriverRequestsHelp { get; private set; }
    public int DamageEvent { get; private set; }
    private AeroDamage _aero;
    public bool FrontPanelLost => _aero.Front;
    public bool RearPanelLost => _aero.Rear;
    public bool FrontAeroLost => _aero.FrontLoss>0;
    public bool RearAeroLost => _aero.RearLoss>0;
    public float DownforceLoss => _aero.Loss;
    private float GripWithDamage(float speed) => DownforceLoss>0 ? _aero.Grip(_car,speed) : _car.GripAt(speed);
    public float CoolantTempC { get; private set; } = 88;
    public bool CoolingDamaged { get; private set; }
    public bool ThermalWarning { get; private set; }
    public bool ThermalFailure { get; private set; }
    public bool EngineCut => RedStop;
    public float SteeringDamage { get; private set; }
    public float BrakeDamage { get; private set; }
    public float EngineDamage { get; private set; }
    public bool HasHangingWheel { get; private set; }
    public bool UnsafeComponents => HasLostWheel || HasHangingWheel || SuspensionBroken ||
        SteeringDamage>=1 || BrakeDamage>=1 || EngineDamage>=1;
    int _bareRims, _crackedRims;
    public bool BareRim(int index) => (_bareRims & (1<<index))!=0;
    public bool CrackedRim(int index) => (_crackedRims & (1<<index))!=0;

    // Independent of tyre temperature. A compromised radiator still copes
    // with an easy return to the box. Holding power on raises temperature
    // over tens of seconds, with a window to lift before a terminal fault.
    internal void UpdateCooling(float dt,float throttle,float rpm)
    {
        if (RedStop || IsPractice || _state==State.Service) return;
        float load=Math.Clamp(throttle,0,1)*(.45f+.55f*Math.Clamp(rpm,0,1));
        float equilibrium=86+load*(CoolingDamaged?62:14);
        CoolantTempC+=(equilibrium-CoolantTempC)*Math.Min(1,dt*.061f);
        ThermalWarning=CoolingDamaged && CoolantTempC>=(ThermalWarning?105:113);
        if(CoolantTempC>120) EngineDamage=Math.Max(EngineDamage,Math.Clamp((CoolantTempC-120)/13,0,1));
        if (!ThermalWarning || CoolantTempC<133) return;
        ThermalFailure=true;
        Damage=4;
        LapValid=FinishRequested=false;
        InvalidateSplits();
        Hazard(TrackFlag.DoubleYellow,3);
        _stoppage=TrackFlag.Red;
        ReportDamage(false);
    }

    private float SuspensionPull => SuspensionWheel < 0 || SuspensionBroken ? 0 :
        (SuspensionWheel % 2 == 0 ? -1 : 1) * (SuspensionWheel < 2 ? .035f : .02f) * Math.Min(1, Speed / 8);

    private void RepairMechanics()
    {
        MechanicalRisk = 0;
        SteeringDamage=BrakeDamage=EngineDamage=0;
        _bareRims=_crackedRims=0;
        LastBarrierHit=default;
        _aero=default;
        CoolingDamaged=ThermalWarning=ThermalFailure=false;
        CoolantTempC=88;
        SuspensionWheel = -1;
        SuspensionBroken = DriverRequestsHelp = KerbFailure = ParkedByEngineer = DriverRequestedTow = false;
    }

    private void ReportDamage(bool kerb)
    {
        KerbFailure = kerb;
        ++DamageEvent;
        if(EngineCut) CutDrive();
        // The engineer's stop is mandatory. The driver's optional request
        // depends only on the incident, never on a camera or a radio replay.
        DriverRequestsHelp = RedStop || UnsafeComponents ||
            AskForService((ImpactCount*17+Damage*29+(ImpactCorner+1)*11+(int)ImpactSpeed)%100);
    }

    void CutDrive()
    {
        Throttle=AppliedThrottle=Rpm=TargetSpeed=0;
        LapValid=FinishRequested=false;
        InvalidateSplits();
    }

    internal static bool AskForService(int roll) => roll < 72;

    // Equivalent stress in this simulation, not a component life rating.
    // Stay off the four-patch sampler until the car is near a kerb.
    private void CheckKerbLoad(float dt)
    {
        if (Lift>0 || !MechanicalTrouble || IsPractice || _state != State.Running || RedStop || PitRequested ||
            Speed < 16 || Math.Abs(_road.Offset) < RoadHalf - _car.HalfWidth - .5f * _car.Wheelbase) return;
        float contact = Tyres.Kerb;
        if (contact == 0) return;
        float speed = Speed / _car.TopSpeed;
        // A brief, settled apex clip adds very little. Repeated high-speed
        // loaded strikes, especially while sliding, are the real risk.
        float hard = Math.Max(0, speed - .5f) * .35f + .85f * Math.Max(0, Slip - .15f);
        float stress = dt * contact * hard * hard * (1 + Math.Abs(LateralG)) * .08f;
        AddKerbStress(stress*(1-_car.KerbCompliance), _road.Offset < 0 ? 0 : 1);
    }

    internal void AddKerbStress(float stress, int side, int landingCorner=-1)
    {
        if (!MechanicalTrouble || KerbFailure || RedStop || IsPractice || _state != State.Running ||
            PitRequested || stress <= 0) return;
        MechanicalRisk = Math.Min(1, MechanicalRisk + stress / _car.ImpactResistance);
        // Stunt candidates reject a suspension failure before the wall.
        // Their shallow copies must never update live wheels or split times.
        if (MechanicalRisk < 1 || _predictingCrash) return;
        // Repeated strikes with a heavily slipping driven tyre tear its
        // carcass. At lower slip the leading suspension takes the blow.
        ImpactSide = side == 0 ? -1 : 1;
        ImpactSpeed = 0;
        ImpactWheel = -1;
        if (landingCorner<0 && Slip > .45f)
        {
            ImpactWheel = _car.FrontDrive ? side : side + 2;
            _wheels[ImpactWheel] = WheelDamage.Torn;
            _bareRims|=1<<ImpactWheel;
            RecalculateWheels();
        }
        else
        {
            SuspensionWheel = landingCorner>=0 ? landingCorner : side;
            SuspensionBroken = landingCorner>=0 ? stress>=_car.ImpactResistance :
                Speed > _car.TopSpeed * .78f || Math.Abs(LateralG) > 2.2f;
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
        if (IsPractice) return;
        // A structural failure on a heavy barrier strike follows from
        // the impact even with random kerb failures disabled.
        if (MechanicalTrouble)
        {
            float load = normalSpeed / _car.ImpactResistance;
            MechanicalRisk = Math.Min(1, MechanicalRisk + load * load / 1156);
        }
        if (MechanicalRisk < .45f && !severe) return;
        SuspensionWheel = index;
        SuspensionBroken = severe || MechanicalRisk >= 1;
    }

    public bool CanRequestFlatbed => _state == State.Running && Surface != Surface.Pit &&
        !IsPractice && !RedStop && !StagingCrash;

    /// <summary>Commit a confirmed request without adding damage. Red-flag braking
    /// brings the car to rest from its current speed.</summary>
    public bool RequestFlatbed()
    {
        if (!CanRequestFlatbed) return false;
        DriverRequestedTow = true;
        LastCrossingTimed = false;
        StopForRecovery();
        return true;
    }

    /// <summary>Retire a damaged car on the engineer's instruction.</summary>
    public bool ParkForRecovery()
    {
        if (IsPractice || RedStop || StagingCrash || Damage == 0 ||
            _state is not (State.Running or State.Departing)) return false;
        ParkedByEngineer = true;
        StopForRecovery();
        return true;
    }

    private void StopForRecovery()
    {
        Hazard(TrackFlag.DoubleYellow, 3);
        _stoppage = TrackFlag.Red;
        CutDrive();
    }

    // Gameplay loads are relative to the class impact resistance. A torn
    // carcass cannot protect an exposed barrel on a subsequent local strike.
    internal void ApplyWheelImpact(int index,float load,WheelDamage wheel,WheelDamage secondary)
    {
        float local=load*(.75f+.35f*Math.Abs(ImpactSide));
        var old=_wheels[index];
        if(old==WheelDamage.Cracked && local>=8) wheel=WheelDamage.Detached;
        else if(old==WheelDamage.Torn && local>=8 && wheel!=WheelDamage.Detached)
            wheel=local>=20 ? WheelDamage.Detached : WheelDamage.Cracked;
        else if(old==WheelDamage.Punctured && local>=9 && wheel==WheelDamage.Intact)
            wheel=WheelDamage.Torn;
        else if(wheel==WheelDamage.Torn && local>=(_car.OpenWheel?30:36))
            wheel=WheelDamage.Hanging;
        else if(wheel==WheelDamage.Intact && local>=14) wheel=WheelDamage.Punctured;

        void SetCorner(int corner,WheelDamage next)
        {
            if(next<=_wheels[corner]) return;
            if(next is WheelDamage.Torn or WheelDamage.Cracked) _bareRims|=1<<corner;
            if(next==WheelDamage.Cracked || next==WheelDamage.Detached && BareRim(corner)) _crackedRims|=1<<corner;
            _wheels[corner]=next;
        }
        SetCorner(index,wheel);
        if(_wheels[index]!=old) ImpactWheel=index;
        SetCorner(index^(Math.Abs(ImpactSide)>.66f?2:1),secondary);
        RecalculateWheels();

        // Front impacts stress the steering rack, rear impacts the drivetrain.
        // A direct blow to the exposed brake carrier costs more brake authority.
        float stress=Math.Clamp((local-15)/25,0,1);
        if(index<2) SteeringDamage=Math.Min(1,SteeringDamage+stress);
        else EngineDamage=Math.Min(1,EngineDamage+stress*.55f);
        BrakeDamage=Math.Min(1,BrakeDamage+stress*.42f+(old is WheelDamage.Torn or WheelDamage.Cracked?.38f:0));
        if(wheel==WheelDamage.Hanging) SuspensionWheel=index;
    }

    // While coasting after a stop order the same corner can strike again.
    // Only the remaining link fails. Never dispatch a second recovery.
    internal bool BreakHangingWheel(int index,float load)
    {
        if(!RedStop || _wheels[index]!=WheelDamage.Hanging || load<8) return false;
        _wheels[index]=WheelDamage.Detached;
        ImpactCorner=ImpactWheel=index;
        ImpactSpeed=load*_car.ImpactResistance;
        SuspensionBroken=true;
        _impactCooldown=.45f;
        ++ImpactCount;
        RecalculateWheels();
        return true;
    }

    internal Surface DebrisSurface(System.Numerics.Vector2 point) => _map.At(point);

    private void RecalculateWheels()
    {
        HasLostWheel = Array.IndexOf(_wheels, WheelDamage.Detached) >= 0;
        HasHangingWheel = Array.IndexOf(_wheels, WheelDamage.Hanging) >= 0;
        HasTornTyre = false;
        _wheelPull = 0;
        for (int i = 0; i < 4; ++i)
        {
            // Impacts follow the force step. Stop reporting the old tyre's
            // contact, slip and vibration in the impact frame itself.
            ref var patch=ref _patches[i];
            if(patch.Damage!=_wheels[i])
            {
                patch=patch with { Damage=_wheels[i] };
                if(!patch.Rubber)
                    patch=patch with { Load=_wheels[i]>=WheelDamage.Hanging?0:patch.Load,
                        LongitudinalSlip=0, LateralSlip=0, Utilisation=0, Joint=0 };
            }
            if (_wheels[i] is WheelDamage.Punctured or WheelDamage.Torn or WheelDamage.Cracked)
            {
                HasTornTyre=true;
                _wheelPull += (i % 2 == 0 ? -1 : 1) * (i < 2 ? .04f : .018f) *
                    (_wheels[i] switch { WheelDamage.Punctured=>.5f, WheelDamage.Cracked=>1.5f, _=>1 });
            }
        }
    }
}

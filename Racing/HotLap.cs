using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Partial begins at pit exit. Provisional becomes Valid only at a clean flying-lap finish.</summary>
public enum SplitStatus { Empty, Partial, Practice, Provisional, Valid, Invalid }

/// <summary>Full-session rules, independent of pace orders and single-corner drills.</summary>
public enum SessionMode { Hotlap, PracticeDay }

/// <summary>One fixed-step track session. Distances use metres and all clocks use seconds.</summary>
public sealed partial class HotLap
{
    private enum State { Box, Departing, Running, Arriving, Service }
    private readonly Circuit _circuit;
    private readonly Layout _layout;
    readonly bool _hasVerticalProfile;
    private readonly RaceLine _line;
    private readonly Vehicle _car;
    private readonly RunPlan _plan;
    private readonly SurfaceMap _map;
    private readonly float _halfWidth, _boxDistance, _pitEntry, _pitLimit;
    private readonly float _traceLimit, _maxHalfWidth;
    private float RoadHalf => _road.HalfWidth(_halfWidth);
    // Keep the outside shoulder of a wider chassis within the kerb reach
    // used by the 2.4 m road truck, even with a fully learned line.
    private float LineLimit(int i) => Math.Max(0,SurfaceMap.HalfWidth(_layout.Road[i],_halfWidth)
        -.32f-Math.Max(0,_car.HalfWidth-1.2f));
    private readonly V _boxPosition, _boxHeading;
    public PitBay Bay => _map.Bay;
    private readonly float[] _splits = new float[3];
    private Contact _road, _pit;
    private State _state;
    private int _partialSector;
    private float _wait, _sectorStart;
    private double _clock;
    private bool HasPit => _layout.Pit.Length > 1;
    public bool FreeDrive { get; }
    public int PadReturns { get; private set; }
    bool _autoDrive=true;
    public bool AutoDrive { get=>_autoDrive; set=>_autoDrive=value && !FreeDrive; }
    public V Position { get; private set; }
    public V Forward { get; private set; }
    public float Speed => _spinning?float.Hypot(_velocity,SideSpeed):Math.Abs(_velocity);
    public float Slip { get; private set; }
    public float Rpm { get; private set; }
    public float Fuel { get; private set; }
    public SessionMode Mode { get; }
    public bool FixedConsumables => Mode == SessionMode.Hotlap;
    public float StartingFuel { get; }
    public int Gear { get; private set; }
    public float Steering { get; private set; }
    internal float RequestedSteering { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public Surface Surface { get; private set; }
    /// <summary>At least one tyre touches the road or the painted boundary.</summary>
    public bool WithinTrackLimits { get; private set; }

    public float Progress { get; private set; }
    public float LapTime => (float)_clock;
    public bool LastCrossingFlying { get; private set; }
    public bool LastCrossingTimed { get; private set; }
    public float LastLap { get; private set; }
    public float BestLap { get; private set; }
    // Last and best remain the official flying-lap results, including across pit stops.
    public float[] LastSectors { get; } = new float[3];
    public float[] BestSectors { get; } = new float[3];
    /// <summary>Elapsed seconds in the current sector, excluding time on the pit lane.</summary>
    public float SectorTime => _state == State.Running ? Math.Max(0, LapTime - _sectorStart) : 0;
    public SplitStatus SectorStatus =>
        FreeDrive || _state != State.Running ? SplitStatus.Empty :
        !LapValid || PitRequested ? SplitStatus.Invalid :
        Lap == 0 && Sector == _partialSector ? SplitStatus.Partial :
        FlyingLap ? SplitStatus.Provisional : SplitStatus.Practice;
    /// <summary>Latest individual gate times this stint. Check LatestStatus before comparing them.</summary>
    public float[] LatestSectors { get; } = new float[3];
    public SplitStatus[] LatestStatus { get; } = new SplitStatus[3];
    /// <summary>Completed sector crossings this session. Reset and service do not count as crossings.</summary>
    public int SplitCount { get; private set; }
    public int Lap { get; private set; }
    public int Sector { get; private set; }
    public bool LapValid { get; private set; }
    // The limit verdict is independent of surface material and of later
    // marshal flags. Keep the first incident for this lap until the line.
    public (int Sector, int Turn, float Metres)? LapLimit { get; private set; }
    // The sample's segment begins at an editor handle. On a straight or
    // subtle kink the last numbered apex may be several handles behind.
    int LastTurn()
    {
        int knot=_layout.Road[_road.Index].Segment;
        for(int i=0;i<_layout.TurnNumbers.Length;i++)
        {
            int turn=_layout.TurnNumber(knot);
            if(turn>0) return turn;
            if(--knot<0) knot=_layout.TurnNumbers.Length-1;
        }
        return 0;
    }
    // A box call survives a missed entry. Driving into the lane without
    // one only counts as pitting while the car actually follows the lane.
    private bool _pitOrdered;
    public bool PitRequested
    {
        get => _pitOrdered || _state is State.Arriving or State.Service;
        private set => _pitOrdered=value;
    }
    public string Phase => _state switch
    {
        _ when FreeDrive => "FREE DRIVE",
        _ when IsPractice => "PRACTICE",
        State.Box => "PIT BOX",
        _ when RedStop => Speed >= .15f ? "STOPPING" : "STOPPED",
        _ when StagingCrash => "STUNT",
        State.Departing => "OUT LAP",
        State.Service => "SERVICE",
        _ when PitRequested || _state == State.Arriving => "IN LAP",
        _ when Lap == 0 => "OUT LAP",
        _ when !FlyingLap => "WARM-UP",
        _ when Order == PaceOrder.Conserve => "CONSERVE",
        _ when Order == PaceOrder.Qualifying => "QUALIFYING",
        _ when Order == PaceOrder.Push => "PUSH",
        _ when _plan == RunPlan.Qualifying => "QUALIFYING",
        _ when _plan == RunPlan.Push => "PUSH",
        _ => "LONG RUN"
    };

    public static bool CanJump(CarClass type)=>type is CarClass.MonsterTruck or CarClass.StadiumTruck;

    public static Layout DrivingLayout(Circuit track,Layout layout,CarClass type)
    {
        if(!CanJump(type)) return Geometry.WithoutStunts(track,layout);
        return layout.StuntsOmitted ? Geometry.Build(track) : layout;
    }

    public HotLap(Circuit track, Layout layout, RaceLine line, CarClass car, RunPlan plan,
        SessionMode mode = SessionMode.PracticeDay, float? startingFuel = null)
    {
        if (!track.Closed || layout.Length <= 0 || layout.Road.Length < 3)
            throw new ArgumentException("Hot laps require a closed circuit.");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var course=DrivingLayout(track,layout,car);
        if(course!=layout) line=new RaceLine(track,course);
        layout=course;
        Mode = mode;
        StartingFuel = startingFuel ?? FuelFor(layout, plan, mode);
        if (StartingFuel is not (> 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(startingFuel));
        _circuit = track;
        _layout = layout;
        FreeDrive=Lommel.IsTestGround(track);
        if(FreeDrive) { IsPractice=true; AutoDrive=false; }
        _hasVerticalProfile=Array.Exists(layout.Road,s=>s.Banking!=0 || s.Grade!=0);
        _jointed=track.Points.Exists(k=>k.Paving==RoadFinish.Concrete) ||
            Array.Exists(layout.Road,s=>RoadPaving.Base(track,s)==RoadFinish.Concrete);
        _line = line;
        _car = Vehicle.For(car);
        _class = car;
        _drySet = Compound = TyreOptions.Default(car);
        _plan = plan;
        NextFuelPlan = plan;
        _map = new SurfaceMap(track, layout);
        _halfWidth = track.Width * .5f;
        _maxHalfWidth = SurfaceMap.MaxHalfWidth(layout,_halfWidth);
        _traceLimit = _car.TrackLimit(_maxHalfWidth);
        _memory = new Section[Math.Max(1, (int)Math.Ceiling(layout.Length / 24))];
        var pit = layout.Pit;
        _boxDistance = HasPit ? Bay.Distance : layout.StartDistance;
        _boxPosition = HasPit ? Bay.Position : SurfaceMap.AtDistance(layout.Road, _boxDistance);
        _boxHeading = HasPit ? Bay.Forward : SurfaceMap.Project(layout.Road, _boxPosition).Forward;
        if (HasPit)
        {
            _pitEntry = SurfaceMap.Project(layout.Road, pit[0].Position).Distance;
            // Tight merge ramps on short straights require a slower pit approach.
            float ramp = Math.Min(95, V.Distance(pit[0].Position, pit[^1].Position) / 3.6f);
            float side = V.Distance(SurfaceMap.AtDistance(pit,_boxDistance), (pit[0].Position + pit[^1].Position) / 2);
            _pitLimit = Math.Min(16.5f, ramp * MathF.Sqrt(.64f * _car.Grip / Math.Max(1, 6 * side)));
        }
        ResetCar();
    }

    public void RequestPit()
    {
        if (!IsPractice && HasPit && _state is State.Running or State.Departing or State.Arriving)
        {
            PitRequested = true;
            FinishRequested = false;
            InvalidateSplits();
        }
    }

    private void InvalidateSplits()
    {
        // The rows beyond the active sector still refer to the preceding lap.
        for (int i = 0; i < Sector - 1; ++i)
            if (LatestStatus[i] != SplitStatus.Empty) LatestStatus[i] = SplitStatus.Invalid;
    }

    private void ClearSplits()
    {
        _partialSector = 0;
        _clock = _sectorStart = 0;
        Array.Clear(_splits);
        Array.Clear(LatestSectors);
        Array.Clear(LatestStatus);
    }

    // Reset this stint only. The session's best lap and driver memory survive a stop.
    public void ResetCar()
    {
        bool serviced = _state == State.Service;
        if(_class==CarClass.Truck) RefillBrakes(serviced);
        var tyres = NextCompound;
        _crashTicks=0;
        CrashSeed=null;
        Position = FreeDrive ? Lommel.PadCenter-135*V.UnitX : _boxPosition;
        Forward = FreeDrive ? V.UnitX : _boxHeading;
        if(!FreeDrive) _road = SurfaceMap.Project(_layout.Road, Position);
        _pit = _map.PitContact(Position);
        RefreshContacts();
        _state = FreeDrive ? State.Running : State.Box;
        _wait = 2;
        _reverseHold = _velocity = RequestedSteering = Steering = Brake = Throttle = TargetSpeed = Slip = 0;
        ResetDynamics();
        ResetSignals();
        ResetOrders();
        Gear = 1;
        Rpm = .14f;
        PitRequested = false;
        LastCrossingFlying = LastCrossingTimed = false;
        Lap = 0;
        Sector = 1;
        LapValid = true;
        LapLimit = null;
        ClearSplits();
        FitTyres(tyres);
        Fuel = serviced ? LastService.FuelAfter : StartingFuel;
        ForgetPendingBraking();
    }

    private float Wrap(float d) => d < 0 ? d + _layout.Length : d % _layout.Length;

    private void RefreshContacts()
    {
        if(FreeDrive)
        {
            // Flat, uniform asphalt with no reference direction or pit lane.
            _road=new(0,0,0,0,Forward) { Width=2*Lommel.PadRadius };
            Surface=Surface.Asphalt;
            WithinTrackLimits=true;
            return;
        }
        _road = SurfaceMap.Project(_layout.Road, Position, _road.Index);
        _pit = _map.PitContact(Position, _pit.Index);
        Surface = _map.At(_road, _pit);
        WithinTrackLimits = TyreContact.WithinLimits(_layout, _car, _halfWidth, _road, Position, Forward,
            HasTornTyre || HasLostWheel || HasHangingWheel ? _wheels : default);
        Progress = Wrap(_road.Distance - _layout.StartDistance);
    }

    /// <summary>Advance by 1/120 s. Positive steering turns right. Hold brake at rest to reverse.</summary>
    public void Step(float dt, float steer, float throttle, float brake)
    {
        if (dt <= 0) return;
        if (_water != null || RubberActive)
        {
            _water?.Advance(dt,Rainfall,SolarHeat);
            _deposits?.Wash(dt,Rainfall);
            UpdateWaterContact(dt);
        }
        if (_class==CarClass.Truck && _state is State.Service or State.Box) UpdateTruckBrakes(dt,0);
        if (_state == State.Service)
        {
            if ((_wait -= dt) > 0) return;
            ++CompletedStops;
            ResetCar();
            _wait = 0;
        }
        if (_state == State.Box)
        {
            if (AutoDrive ? (_wait -= dt) > 0 : throttle <= 0 && brake <= 0) return;
            _state = HasPit ? State.Departing : State.Running;
        }
        float progress = Progress;
        V previous = Position;
        var previousVelocity = CarVelocity();
        if (DriverRequestedTow && Speed>1) (steer, throttle, brake) = Drive(dt);
        else if (RedStop)
        {
            steer = throttle = TargetSpeed = DriverError = 0;
            brake = 1;
        }
        else if (AutoDrive) (steer, throttle, brake) = Drive(dt);
        else TargetSpeed = _weave = 0;
        RequestedSteering=steer;
        Integrate(dt, steer, throttle, brake);
        UpdateCooling(dt,AppliedThrottle,Rpm);
        RefreshContacts();
        UpdateJoints(dt);
        // The meter measures sustained driving loads. A one-tick barrier
        // correction is not a physical impact-duration or injury model.
        MeasureDynamics(previousVelocity, dt);
        if(FreeDrive)
        {
            // Test the farthest body corner, including in reverse or a slide.
            V delta=Position-Lommel.PadCenter;
            float along=Math.Abs(V.Dot(delta,Forward))+Vehicle.HalfLengthFor(_class);
            float across=Math.Abs(V.Dot(delta,SurfaceMap.Right(Forward)))+_car.HalfWidth;
            if(along*along+across*across>=Lommel.PadRadius*Lommel.PadRadius)
            {
                PadReturns++;
                ResetCar();
            }
            return;
        }
        ResolveImpact(previous);
        CheckKerbLoad(dt);
        CheckFeedback(dt);
        // A drill has its own entry/exit gates. Keep lap, pit, service and
        // driver-learning state out of the trial, even across the start line.
        if (IsPractice)
        {
            UpdateSignals(dt);
            return;
        }
        if (RedStop)
        {
            // Hold the invalid lap and prevent pit entry or a timing gate from
            // clearing the red. A scene-managed tow owns the car until reset.
            UpdateSignals(dt);
            if (Flag == TrackFlag.Red && Speed == 0)
            {
                _redTime += dt;
                if (_redTime >= 5 && AutoDrive && !ExternalRecovery) BeginService();
            }
            return;
        }
        if (HasPit) UpdatePit();
        UpdateSignals(dt);
        if (_state != State.Running) return;
        if (!WithinTrackLimits)
        {
            if (LapValid) LapLimit = (Sector, LastTurn(), Progress);
            LapValid = false;
        }
        if (AutoDrive && !PitRequested) Observe(previous);
        else _observing = -1;
        UpdateClock(progress, dt);
        if (AutoDrive && !FixedConsumables && (Fuel < .09f || NeedsTyres || SprayLow)) RequestPit();
    }

    private void UpdatePit()
    {
        float pitLength = _layout.Pit[^1].Distance;
        if (_state == State.Departing)
        {
            if (_pit.Distance > pitLength - 1.5f || Math.Abs(_pit.Offset) > 8)
            {
                _state = State.Running;
                // Long pit lanes can bypass a gate. Start a partial clock at the merge
                // and leave any skipped sectors empty until the next complete lap.
                Sector = Progress < _line.Sectors[0] ? 1 : Progress < _line.Sectors[1] ? 2 : 3;
                _partialSector = Sector;
            }
            return;
        }
        if (_state == State.Running)
        {
            bool approaching = PitRequested && AutoDrive && Math.Abs(_pit.Offset) < 4
                && _pit.Distance < 8 && V.DistanceSquared(Position, _layout.Pit[0].Position) < 9;
            if (!approaching && !(Surface == Surface.Pit && _pit.Distance < _boxDistance + 4)) return;
            // The entry ramp overlaps the track edge. A brush costs the
            // lap but only commit an unscheduled arrival once the full
            // car has left the racing surface.
            if (!PitRequested)
            {
                LapValid = false;
                if (Math.Abs(_road.Offset) <= RoadHalf + _car.HalfWidth) return;
            }
            _state = State.Arriving;
            InvalidateSplits();
        }
        if (_state != State.Arriving) return;
        if (Math.Abs(_pit.Offset) > 8 || _pit.Distance > _boxDistance + 7 ||
            (!_pitOrdered && Math.Abs(_road.Offset) <= RoadHalf))
        {
            _state = State.Running;
            LapValid = false;
            return;
        }
        if (Math.Abs(_pit.Distance - _boxDistance) > (AutoDrive ? .10f : 5f) ||
            Math.Abs(_pit.Offset * Bay.Side - Bay.Offset) > (AutoDrive ? .5f : 2f) || Speed > (AutoDrive ? .7f : 1)) return;
        BeginService();
    }

    private void BeginService()
    {
        LastService = PrepareService();
        _state = State.Service;
        ResetOrders();
        ResetDynamics();
        ResetSignals();
        ClearSplits();
        _wait = LastService.Duration;
        Position = _boxPosition;
        Forward = _boxHeading;
        _velocity = Brake = Throttle = Steering = TargetSpeed = Slip = 0;
        Spraying=false;
        Rpm = .14f;
        Gear = 1;
        RefreshContacts();
    }

    // Gates are crossed in order, forwards, on a continuous path. Interpolate
    // the crossing instant instead of rounding sector times to a simulation tick.
    private void UpdateClock(float previous, float dt)
    {
        _clock += dt;
        float step = Progress - previous;
        if (step < -_layout.Length / 2) step += _layout.Length;
        if (step > _layout.Length / 2) step -= _layout.Length;
        if (step > Math.Max(5, Speed * dt * 3)) LapValid = false;
        if (!LapValid) InvalidateSplits();
        if (step <= 0) return;
        float gate = Sector < 3 ? _line.Sectors[Sector - 1] : _layout.Length;
        if (previous >= gate || previous + step < gate) return;
        float residual = dt * Math.Clamp((previous + step - gate) / step, 0, 1);
        float elapsed = LapTime - residual;
        _splits[Sector - 1] = elapsed - _sectorStart;
        LatestSectors[Sector - 1] = _splits[Sector - 1];
        LatestStatus[Sector - 1] = SectorStatus;
        ++SplitCount;
        _sectorStart = elapsed;
        if (Sector < 3) { ++Sector; return; }
        LastCrossingFlying = FlyingLap;
        LastCrossingTimed = LastCrossingFlying && LapValid && !PitRequested;
        if (LastCrossingTimed)
        {
            LastLap = elapsed;
            if (BestLap == 0 || elapsed < BestLap) BestLap = elapsed;
            for (int i = 0; i < 3; ++i)
            {
                LatestStatus[i] = SplitStatus.Valid;
                LastSectors[i] = _splits[i];
                if (BestSectors[i] == 0 || _splits[i] < BestSectors[i]) BestSectors[i] = _splits[i];
            }
        }
        FlyingLap = NextLapTimed;
        ++Lap;
        // The end of this step is already on the next lap. Rejoining
        // one step later cannot erase a start outside the painted edge.
        LapValid = WithinTrackLimits;
        LapLimit = LapValid ? null : (1, LastTurn(), Progress);
        Sector = 1;
        _clock = residual;
        _sectorStart = 0;
        if(FinishRequested && !PitRequested)
        {
            Hazard(TrackFlag.Chequered,5);
            RequestPit();
        }
    }
}

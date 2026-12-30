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
    private bool _approaching,_predictingCrash,_shortRun;
    // Brake grip depends on the preceding contact. Advance a private copy
    // while predicting, leaving the live wheel rotation and deposits alone.
    private HotLap CrashProbe()
    {
        var probe=(HotLap)MemberwiseClone();
        probe._patches=(WheelPatch[])_patches.Clone();
        probe._treads=(Tread[])_treads.Clone();
        // A prediction starting in the garage must already use the same
        // unassisted inputs as the staged run, even before a hit is found.
        probe._state=State.Running;
        probe._crashTicks=ApproachLimit;
        probe._predictingCrash=true;
        return probe;
    }

    private float _missSteer, _breakaway;
    private float _firstSlide;
    private enum Miss { LateCorrection, LockedFront, LiftOff }
    private Miss _miss;
    internal int? CrashSeed { get; private set; }
    private int _missTick;
    public float CrashSlip { get; private set; }
    public bool StagingCrash => _crashTicks > 0 && _state == State.Running && !RedStop;
    public bool ApproachingCrash => StagingCrash && _approaching;
    public bool CanApproachCrash => _state == State.Running && Damage == 0 && WithinTrackLimits &&
        Surface != Surface.Pit && !PitRequested && _velocity > 0 && V.Dot(_road.Forward, Forward) > .5f;

    // Look for a missed braking point with enough run-up for the replay.
    // The probe only advances scalar vehicle state and reads the surface map.
    // It never writes to the shared wheels, driver memory or timing arrays.
    public bool TryStageCrash(int? seed=null)
    {
        if (IsPractice || RedStop || StagingCrash) return false;
        int selected=seed??Random.Shared.Next();
        var choices=new Random(selected);
        _miss=(Miss)((uint)selected%3);
        _shortRun=false;
        CrashSlip=0;
        _missTick=0;
        // On a live lap keep the actual pose, momentum, tyres and driver
        // ownership. The automatic approach is part of the unscored stunt.
        // Only a parked, damaged or stranded car needs a separate launch.
        if (CanApproachCrash)
        {
            ResetSignals();
            CrashSeed=selected;
            _firstSlide=(choices.Next(2)==0?-1:1)*(.68f+.32f*choices.NextSingle());
            _observing = -1;
            _crashTicks = ApproachLimit;
            _approaching = true;
            LapValid = LastCrossingTimed = false;
            InvalidateSplits();
            return true;
        }
        var probe = CrashProbe();
        // This is a separate rolling launch, with the same fresh wheels and
        // cleared service request as the accepted run, never the live array.
        probe._wheels=new WheelDamage[4];
        probe.ResetSignals();
        probe.ResetOrders();
        probe.PitRequested=false;
        int best = 0, ticks = 0, launch = 0;
        V heading = default, impact = default;
        int offset = choices.Next(48);
        float launchSpeed = Math.Max(63, _car.TopSpeed * .94f);
        float trialSpeed = launchSpeed * (1f + choices.NextSingle() * .045f);
        ReadOnlySpan<float> angles = [0, -.13f, .13f, -.34f, .34f, -.7f, .7f, -1.12f, 1.12f];
        // A randomized first pass, then the original speed and angles if a
        // compact custom circuit has only a narrow viable approach.
        for (int pass = 0; pass < 2 && ticks == 0; ++pass)
        foreach (float angle in angles)
        {
            float yaw=angle+(pass==0 ? (choices.NextSingle()-.5f)*.052f : 0);
            // A steep rolling start can cross a tight oval's verge in a
            // third of a second. React sooner, without speeding up physics.
            probe._shortRun=Math.Abs(yaw)>.30f;
            var (sin, cos) = MathF.SinCos(yaw);
            float loss=MathF.CopySign(pass==0 ? .78f+.22f*choices.NextSingle() : .44f,yaw);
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
                    probe.MissStep(CrashStep,n,0,loss);
                    if (probe.MechanicalRisk >= 1) break;
                    probe.RefreshContacts();
                    if(!probe.BodyContact(previous,out var contact)) continue;
                    var strike=probe.Response(contact,out float speed);
                    var hit = _car.Impact(speed, V.Dot(-strike.Normal, SurfaceMap.Right(probe.Forward)));
                    // Give the driver time to react before favouring a loose wheel.
                    int score = n<96 ? n : n + (hit.wheel == WheelDamage.Detached ? 70 : 0) + choices.Next(56);
                    if (hit.severe && score > best)
                        (best,ticks,launch,heading,impact,launchSpeed,_breakaway,_shortRun) =
                            (score,n,index,direction,probe.Position,velocity,loss,probe._shortRun);
                    break;
                }
            }
        }
        if (ticks == 0) return false;
        // One bounded retry for a repeat site. The accepted seed alone must
        // reproduce the launch, independent of the last demo on this thread.
        if(seed==null && previousDemoImpact is V old && V.DistanceSquared(old,impact)<25*25 &&
            TryStageCrash(Random.Shared.Next())) return true;

        ResetSignals();
        ResetOrders();
        CrashSeed=selected;
        previousDemoImpact=impact;
        Array.Clear(_wheelTravel);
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
        ResetSuspension();
        Position = _layout.Road[index].Position;
        Forward = heading;
        _road = _road with { Index = index };
        _pit = default;
        RefreshContacts();
        Damage = 0;
        HasLostWheel = HasTornTyre = false;
        _wheelPull = _reverseHold = Steering = Brake = Slip = 0;
        _spinning=false;
        _pitchLoad = YawRate = SideSpeed = 0;
        FreshTreads(FixedConsumables ? TyreOptimum : 85);
        if (!FixedConsumables) Fuel = .5f;
        // A rolling stunt start. Give the speed-limited truck a downhill
        // overspeed, then let its regular governor, drag and grade slow it.
        _velocity = speed;
        Rpm = Throttle = 1;
        Gear = _car.Gears;
    }

    // Sample a missed braking point from the moving car. Start by looking
    // straight through a bend. On slower circuits allow a run wide after
    // turn-in too. Never move the car to the probe's predicted position.
    private bool TryMissedTurn(float steer, int elapsed, float loss)
    {
        var probe = CrashProbe();
        for (int tick = 1; tick <= 360; ++tick)
        {
            var before = probe.Position;
            probe.MissStep(CrashStep,tick,steer,loss);
            if (probe.MechanicalRisk >= 1) return false;
            probe.RefreshContacts();
            if(!probe.BodyContact(before,out var contact)) continue;
            if (tick < 96) return false;
            // A steering miss must line up with a genuine change of heading.
            // Do not yank the car into a parallel wall on a long straight.
            if (V.Dot(_road.Forward, probe._road.Forward) > .98f) return false;
            probe.Response(contact,out float speed);
            // A truck can seldom reach the severe-impact threshold at
            // racing speed. A genuine damaging hit still warrants a demo tow.
            bool truck=_class is CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck;
            float minimum=elapsed<6*120?32:elapsed<9*120 && !truck?24:14;
            // On a broad speedway a truck may only glance the wall. The two
            // off-road chassis need a longer window to find a damaging hit.
            int glanceAfter=_class==CarClass.Truck?15*120:12*120;
            if (speed < minimum * _car.ImpactResistance &&
                (!truck || elapsed<glanceAfter || _car.Impact(speed,0).damage==0)) return false;
            _missSteer = steer;
            _breakaway = loss;
            _crashTicks = tick;
            previousDemoImpact = probe.Position;
            return true;
        }
        return false;
    }

    // Predict and drive the same failed save. Only change the driver's inputs
    // and the affected axle's grip, never the pose or the contact result.
    private void MissStep(float dt,int tick,float steer,float loss)
    {
        static float Ramp(float t)
        {
            t=Math.Clamp(t,0,1);
            return t*t*(3-2*t);
        }
        bool locked=_miss==Miss.LockedFront, lift=_miss==Miss.LiftOff;
        float input=_shortRun?tick*3:tick;
        float load=Ramp(input/32f);
        float unwind=Ramp((input-(locked?44:lift?24:38))/28f);
        float catchUp=Ramp((input-(locked?76:lift?59:74))/37f);
        float magnitude=Math.Abs(loss);
        float rescue=unwind-catchUp;
        // Even a small steering miss can follow a large drop in grip.
        // Load the patches gradually, including on a short run.
        float slide=Math.Max(.86f,magnitude)*Ramp(tick/32f);
        if(locked)
        {
            // Front washout: release the brake and open the steering to
            // recover rolling grip, then try to turn in again too late.
            CrashSlip=slide*(1-.65f*unwind+.23f*catchUp);
            float pressure=magnitude*(.92f*load-.92f*unwind+.12f*catchUp);
            float turn=steer*(1-rescue)+loss*(.48f*(load-unwind)+.21f*catchUp);
            float throttle=1-Math.Min(1,1.6f*magnitude*(load-.84f*unwind+.17f*catchUp));
            Integrate(dt,turn,throttle,pressure,frontSlide:CrashSlip);
            return;
        }
        // Rear breakaway: catch the slide with opposite lock and pick up
        // the throttle as the rack comes back to the intended line.
        CrashSlip=slide*(1-.38f*catchUp);
        float brake=magnitude*(.34f*load-.31f*unwind+.14f*catchUp)*(lift?.24f:1);
        float correction=loss*(.67f*load-1.42f*unwind+.91f*catchUp)*(lift?1.2f:1);
        float pedal=1-Math.Min(1,(lift?2.15f:1.4f)*magnitude*(load-.85f*unwind+.29f*catchUp));
        Integrate(dt,steer*(1-rescue)+correction,pedal,brake,rearSlide:CrashSlip);
    }

    // Run the same steering, propulsion, barrier and damage calculations.
    // Keep clocks and learning frozen until the normal red-flag tow takes over.
    public void StepCrash(float dt)
    {
        if (!StagingCrash || dt <= 0) return;
        int elapsed = ApproachLimit - _crashTicks;
        if (ApproachingCrash && elapsed >= 3 * 120 && elapsed % 36 == 0 && WithinTrackLimits)
        {
            // Short tracks sometimes leave room for only a smaller slide.
            float side=Steering<0 ? -1 : 1;
            if(TryMissedTurn(0,elapsed,_firstSlide*side) ||
                TryMissedTurn(0,elapsed,side) || TryMissedTurn(0,elapsed,-side) ||
                elapsed>=6*120 && (TryMissedTurn(.65f,elapsed,.84f) ||
                    TryMissedTurn(-.65f,elapsed,-.84f) || TryMissedTurn(0,elapsed,.62f*side)) ||
                elapsed>=11*120 && (TryMissedTurn(0,elapsed,-side*.44f) ||
                    TryMissedTurn(.65f,elapsed,.55f) || TryMissedTurn(-.65f,elapsed,-.55f) ||
                    TryMissedTurn(0,elapsed,.32f*side) ||
                    TryMissedTurn(.65f,elapsed,.32f) || TryMissedTurn(-.65f,elapsed,-.32f)) ||
                elapsed>=12*120 && _class is (CarClass.MonsterTruck or CarClass.StadiumTruck) &&
                    (TryMissedTurn(.55f,elapsed,-.28f) || TryMissedTurn(-.55f,elapsed,.28f)))
                _approaching=false;
        }
        var previous = Position;
        var velocity = CarVelocity();
        if (ApproachingCrash)
        {
            var (steer, throttle, brake) = Drive(dt);
            Integrate(dt, steer, throttle, brake);
        }
        else MissStep(dt,++_missTick,_missSteer,_breakaway);
        RefreshContacts();
        MeasureDynamics(velocity, dt);
        ResolveImpact(previous);
        if (Damage > 0 && !RedStop) { _stoppage=TrackFlag.Red; CutDrive(); }
        UpdateSignals(dt);
        --_crashTicks;
    }
}

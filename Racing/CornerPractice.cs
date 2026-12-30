using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Ordered values are persisted in existing practice evidence.
public enum LineChoice { Reference, LateApex, WideEntry, Compromise, VLine, Kerb }

/// <summary>Consecutive comparable AI runs for one layout, vehicle class and knot.</summary>
public readonly record struct LineEvidence(int Knot, LineChoice Choice, int Runs, float BestTime,
    float ExitSpeed, float EntrySpeed);

/// <summary>An isolated rolling drill. Speeds are m/s. Positive delta means slower than the AI reference.</summary>
public sealed partial class CornerPractice
{
    readonly Layout _layout;
    readonly float _launch, _speed, _entry, _apex, _exit, _finish;
    readonly LineEvidence[] _evidence = new LineEvidence[Enum.GetValues<LineChoice>().Length];
    readonly HotLap.Trajectory _reference;
    HotLap.Trajectory _trial;
    float _travel, _clock;
    bool _braking;
    float _driveTime, _driveStart;
    readonly int _insideKerb;
    int _startImpacts;
    bool _cleanKerb, _touched;

    public HotLap Race { get; }
    public int Knot { get; }
    public LineChoice Choice { get; private set; }
    public bool Manual { get; private set; }
    public bool Running { get; private set; }
    public bool Finished { get; private set; }
    public bool Valid { get; private set; }
    public float EntrySpeed { get; private set; }
    public float MinSpeed { get; private set; }
    public float ApexSpeed { get; private set; }
    public float ApexTime { get; private set; }
    public float ExitSpeed { get; private set; }
    // Signed metres from the geometric apex. A lift-only bend need not have
    // a brake release and a brief stab at the throttle is not a pickup.
    internal float? BrakeRelease { get; private set; }
    internal float? ThrottlePickup { get; private set; }
    internal float MinimumAt { get; private set; }
    internal float ExitTime { get; private set; }
    internal float? DownstreamTime { get; private set; }
    internal float DownstreamSpeed { get; private set; }
    internal float DownstreamGate => Math.Min(_exit + 80, _finish);
    internal (float Exit,float Gate) DistancesFromApex => (_exit-_apex,DownstreamGate-_apex);
    public float Time { get; private set; }
    public bool HasReference => _evidence[0].Runs > 0;
    public bool HasInsideKerb => _insideKerb!=0;
    internal bool ClippedKerb => _cleanKerb && _touched;
    public float Delta => HasReference && Finished && Valid ? Time - _evidence[0].BestTime : 0;
    public V[] Path => _trial.Line;

    public static bool CanStart(Layout layout, int knot) => !layout.Intersects && layout.Length >= 10 &&
        (uint)knot < (uint)layout.Radii.Length && layout.Radii[knot] > 0 && layout.TurnNumber(knot)>0 &&
        Array.Exists(layout.Road, s => s.Segment == knot);

    internal static int InsideKerb(Layout layout, int knot)
    {
        if (!CanStart(layout, knot)) return 0;
        var road = layout.Road;
        int i = Array.FindIndex(road, s => s.Segment == knot);
        int n = road.Length - 1;
        float turn = V.Dot(road[(i+1)%n].Tangent-road[(i+n-1)%n].Tangent, SurfaceMap.Right(road[i].Tangent));
        if (turn > .001f && road[i].RightKerb) return 1;
        return turn < -.001f && road[i].LeftKerb ? -1 : 0;
    }

    // The apex sample bisects the circular fillet. Find its exit tangent,
    // then look through the run-out, including across the timing line.
    // Reserve the V for tight turns (at least 60 degrees) with room to
    // accelerate before the next bend. Keep sweepers on a flowing line.
    public static bool VLineCandidate(Layout layout, int knot)
    {
        if (!CanStart(layout, knot) || layout.Radii[knot] > 70 || layout.Length < 240) return false;
        var road = layout.Road;
        int apex = Array.FindIndex(road, s => s.Segment == knot);
        int exit = apex, n = road.Length - 1;
        while (exit < n && V.DistanceSquared(road[exit].Tangent, road[exit + 1].Tangent) > .000001f)
            exit++;
        if (V.Dot(road[apex].Tangent, road[exit].Tangent) > .8661f) return false;
        float distance = 0;
        for (int i = exit % n; distance < 110; i = (i + 1) % n)
        {
            distance += road[i + 1].Distance - road[i].Distance;
            if (V.Dot(road[exit].Tangent, road[i + 1].Tangent) < .978f) return false;
        }
        return true;
    }

    public CornerPractice(Circuit track, Layout layout, RaceLine line, CarClass car, int knot, DriveAssist assist=DriveAssist.Off)
    {
        if (!CanStart(layout, knot)) throw new ArgumentOutOfRangeException(nameof(knot));
        var course=HotLap.DrivingLayout(track,layout,car);
        if(course!=layout) line=new RaceLine(track,course);
        layout=course;
        Race = new HotLap(track, layout, line, car, RunPlan.Push) { Assist=assist };
        Knot = knot;
        _layout = layout;
        _insideKerb = InsideKerb(layout,knot);
        _reference = Race.PlannedTrajectory();
        var model = Vehicle.For(car);
        var speeds = HotLap.BrakingFor(model).Estimate(layout, _reference.Line, model.Power, model.DriveForce,
            model.Mass + .56f * model.FuelMass);
        var road = layout.Road;
        int apex = Array.FindIndex(road, s => s.Segment == knot);
        int brake = BrakeModel.BrakePoint(layout, speeds, apex);
        float before = brake < 0 ? 0 : (road[apex].Distance - road[brake].Distance + layout.Length) % layout.Length;
        // Hand the car over before braking starts. Scale both distances down
        // on short loops to avoid the approach overlapping the exit gate.
        float approach = Math.Min(layout.Length * .32f, Math.Max(95, before + 50));
        _entry = Math.Min(layout.Length * .15f, 110);
        _apex = _entry + approach;
        _finish = _apex + ExitDistance(layout, speeds, apex, out float straight);
        // Measure the initial drive out, before top speed masks a good
        // launch. Keep the clock running up to the next braking zone.
        _exit = _finish - straight + Math.Min(55, straight * .5f);
        _launch = (road[apex].Distance - _apex + layout.Length) % layout.Length;
        PrepareMarkers(apex,model);
        _speed = .84f * speeds[SurfaceMap.Interval(road, _launch)];
        Retry(LineChoice.Reference, false);
    }

    // Follow linked bends through to the next sustained straight. A short
    // burst of acceleration between the two halves of a chicane is not an exit.
    static float ExitDistance(Layout layout, float[] speed, int apex, out float straight)
    {
        var road = layout.Road;
        float limit = layout.Length * .48f;
        float distance = 0;
        straight = 0;
        for (int i = apex; distance < limit; i = (i + 1) % (road.Length - 1))
        {
            float step = road[i + 1].Distance - road[i].Distance;
            float deceleration = speed[i] * speed[i] - speed[i + 1] * speed[i + 1];
            if (deceleration > 4 * step)
            {
                if (straight >= 80) return distance;
                straight = 0;
            }
            else straight += step;
            distance += step;
        }
        straight = Math.Max(0, straight - (distance - limit));
        return limit;
    }

    public void Retry(LineChoice choice, bool manual)
    {
        if (!Enum.IsDefined(choice)) throw new ArgumentOutOfRangeException(nameof(choice));
        Manual = manual;
        Choice = choice;
        Running = Finished = false;
        _touched = false;
        _cleanKerb = true;
        _startImpacts = Race.ImpactCount;
        Valid = true;
        _braking = false;
        BrakeRelease = ThrottlePickup = DownstreamTime = null;
        _driveTime = _driveStart = MinimumAt = ExitTime = DownstreamSpeed = 0;
        EntrySpeed = MinSpeed = ApexSpeed = ApexTime = ExitSpeed = Time = _travel = _clock = 0;
        _trial = choice == LineChoice.Reference ? _reference : Race.Variant(_reference, Knot, choice);
        PlanMarkers();
        Race.RollingStart(_reference, _launch, _speed);
        if(Lesson!=null) StartTrace(Lesson);
    }

    public void Step(float dt, float steer, float throttle, float brake)
    {
        if (Finished || dt <= 0) return;
        bool ai = !Running || !Manual;
        float progress = Race.Progress, speed = Race.Speed;
        var position=Race.Position;
        Race.Step(dt, steer, throttle, brake);
        _clock += dt;
        float step = Race.Progress - progress;
        if (step < -_layout.Length / 2) step += _layout.Length;
        if (step > _layout.Length / 2) step -= _layout.Length;
        if (Race.AutoDrive != ai || !Race.IsPractice || Race.PitRequested || Race.Damage > 0 ||
            Lesson!=null && (Race.Wetness>0 || Race.TrackWetness>0 || Race.Rainfall>0 ||
                Race.ImpactCount!=_startImpacts) ||
            Race.Flag is not (TrackFlag.None or TrackFlag.Green) || Race.Surface == Surface.Pit ||
            !Race.WithinTrackLimits || Race.ManagingHeat ||
            Math.Abs(step) > Math.Max(5, Race.Speed * dt * 3) || _clock > 120 || step < -.05f)
        {
            Finished = true;
            Valid = Running = false;
            ClearMarkers();
            return;
        }

        // Interpolate gate times inside the fixed step, including across lap zero.
        float previous = _travel;
        _travel += step;
        // A legal lap can still be a poor example. Keep the extra checks
        // specific to AI kerb learning, independent of lap validity.
        if (Choice==LineChoice.Kerb && !Manual)
        {
            if (Race.ImpactCount!=_startImpacts || Race.Tyres is not {Grass:0,Gravel:0,Kerb:<=.5f})
                _cleanKerb=false;
            if (Race.Tyres.Kerb>0 && Race.KerbSide==_insideKerb && Math.Abs(_travel-_apex)<25)
                _touched=true;
        }
        float Fraction(float gate) => Math.Clamp((gate - previous) / step, 0, 1);
        float AtGate(float gate) => speed + Fraction(gate) * (Race.Speed - speed);
        if (!Running)
        {
            if (_travel < _entry) return;
            Running = true;
            Race.Follow(_trial);
            Race.AutoDrive = !Manual;
            EntrySpeed = MinSpeed = AtGate(_entry);
            MinimumAt = _entry - _apex;
            Time = (1 - Fraction(_entry)) * dt;
            if(Lesson!=null)
            {
                Lesson.Last=new Pair.Sample(V.Lerp(position,Race.Position,Fraction(_entry)),EntrySpeed,0);
                Lesson.Previous=Lesson.Start;
                SampleTrace(Lesson,_travel-_apex);
            }
            return;
        }

        float current = Math.Min(_travel, _finish);
        RecordMarkers(current-_apex,dt);
        float endSpeed = _travel > _finish ? AtGate(_finish) : Race.Speed;
        if (endSpeed < MinSpeed)
        {
            MinSpeed = endSpeed;
            MinimumAt = current - _apex;
        }
        if (Race.Brake >= .1f) _braking = true;
        if (_braking && Race.Brake < .02f)
        {
            BrakeRelease ??= current - _apex;
            _braking = false;
        }
        // Confirm 100 ms of uninterrupted drive, retaining the first sample.
        // A linked corner may have several throttle applications.
        if (current >= _apex && ThrottlePickup == null)
        {
            if (Race.Throttle >= .5f && Race.Brake < .02f)
            {
                if (_driveTime == 0) _driveStart = Math.Max(0, previous - _apex);
                float start = previous < _apex ? Fraction(_apex) : 0;
                float end = _travel > _finish ? Fraction(_finish) : 1;
                _driveTime += (end - start) * dt;
                if (_driveTime >= .1f) ThrottlePickup = _driveStart;
            }
            else _driveTime = 0;
        }
        if (previous < _apex && _travel >= _apex)
        {
            ApexSpeed = AtGate(_apex);
            ApexTime = Time + Fraction(_apex) * dt;
        }
        if (previous < _exit && _travel >= _exit)
        {
            ExitSpeed = AtGate(_exit);
            ExitTime = Time + Fraction(_exit) * dt;
        }
        if (previous < DownstreamGate && _travel >= DownstreamGate)
        {
            DownstreamTime = Time + Fraction(DownstreamGate) * dt;
            DownstreamSpeed = AtGate(DownstreamGate);
        }
        if (_travel < _finish)
        {
            Time+=dt;
            if(Lesson!=null) SampleTrace(Lesson,current-_apex);
            return;
        }
        Time += Fraction(_finish) * dt;
        Running = false;
        Finished = true;
        if(Lesson!=null) SampleTrace(Lesson,current-_apex,
            new Pair.Sample(V.Lerp(position,Race.Position,Fraction(_finish)),endSpeed,Time));
        else if (!Manual && (Choice!=LineChoice.Kerb || ClippedKerb)) Remember();
    }

    // A faster run must be repeatable from the same approach. Discard a
    // stale streak if a later attempt regresses or the approach has changed.
    void Remember()
    {
        ref var record = ref _evidence[(int)Choice];
        float target = _evidence[0].BestTime - .02f;
        if (record.Runs == 0 || Math.Abs(EntrySpeed - record.EntrySpeed) > .25f ||
            Math.Abs(Time - record.BestTime) > .025f ||
            (Choice != LineChoice.Reference && (record.BestTime < target) != (Time < target)))
            record = new(Knot, Choice, 1, Time, ExitSpeed, EntrySpeed);
        else
            record = new(Knot, Choice, Math.Min(record.Runs + 1, 1000000), Math.Min(record.BestTime, Time),
                Time < record.BestTime ? ExitSpeed : record.ExitSpeed, EntrySpeed);
    }

    public LineChoice LearnedLine => Winner(Knot, _evidence);

    static bool Comparable(int knot, LineEvidence e) => e.Knot == knot && Enum.IsDefined(e.Choice) &&
        e.Runs is > 0 and <= 1000000 && e.BestTime is > 0 and <= 120 &&
        e.EntrySpeed is > 0 and < 150 && e.ExitSpeed is > 0 and < 150;

    public static LineChoice Winner(int knot, LineEvidence[] records)
    {
        var reference = Array.Find(records, e => e.Choice == LineChoice.Reference && Comparable(knot, e));
        var best = reference;
        foreach (var e in records)
            if (Comparable(knot, e) && e.Choice != LineChoice.Reference && e.Runs >= 2 &&
                (e.Choice!=LineChoice.Kerb || e.ExitSpeed>=reference.ExitSpeed) &&
                e.BestTime < reference.BestTime - .02f && e.BestTime < best.BestTime &&
                Math.Abs(e.EntrySpeed - reference.EntrySpeed) <= .25f)
                best = e;
        return best.Choice;
    }

    public LineEvidence[] ExportEvidence() => Array.FindAll(_evidence, e => e.Runs > 0);

    public void LoadEvidence(LineEvidence[] evidence)
    {
        Array.Clear(_evidence);
        foreach (var e in evidence)
            if (Comparable(Knot, e))
                _evidence[(int)e.Choice] = e;
    }
}

public sealed partial class HotLap
{
    internal int KerbSide => Math.Sign(_road.Offset);
    internal float CornerOffset => _road.Offset;
    internal bool LegalLinePoint(V position,V forward,int index) =>
        TyreContact.WithinLimits(_layout,_car,_halfWidth,SurfaceMap.Project(_layout.Road,position,index),position,forward);
    public bool IsPractice { get; private set; }
    internal readonly record struct Trajectory(V[] Line, float[] Speeds);
    readonly SortedDictionary<int, LineChoice> _lines = new();
    Trajectory? _baseTrajectory;
    bool _linesChanged;

    internal Trajectory PlannedTrajectory()
    {
        if (_attackLine == null) PlanApexes();
        // A saved layout can restore many decisions in one frame. Recompute
        // the braking envelope once, after all line changes have arrived.
        if (_linesChanged)
        {
            _baseTrajectory ??= new(_attackLine!, _attackSpeeds!);
            if (_lines.Count == 0 && _demonstrations.Count==0 && _chase==null)
            {
                _paceHints=null;
                Follow(_baseTrajectory.Value);
            }
            else
            {
                var line = (V[])_baseTrajectory.Value.Line.Clone();
                foreach (var item in _lines) ShapeCorner(line, item.Key, item.Value);
                BlendDemonstrations(line);
                BlendChase(line);
                Follow(new(line, BrakingFor(_car).AttackSpeeds(_layout, line)));
            }
            _linesChanged = false;
        }
        return new(_attackLine!, _attackSpeeds!);
    }

    internal void Follow(Trajectory trajectory)
    {
        if(_attackLine!=trajectory.Line) ForgetPendingBraking();
        _attackLine = trajectory.Line;
        _attackSpeeds = trajectory.Speeds;
    }

    internal void RollingStart(Trajectory trajectory, float distance, float speed)
    {
        ResetCar();
        IsPractice = AutoDrive = FlyingLap = true;
        _state = State.Running;
        Follow(trajectory);
        V At(float d) => SurfaceMap.AtDistance(_layout.Road, Wrap(d), trajectory.Line);
        Position = At(distance);
        Forward = V.Normalize(At(distance + 1) - At(distance - 1));
        int hint=_layout.HasBridge?SurfaceMap.Interval(_layout.Road,Wrap(distance)):-1;
        _road = SurfaceMap.Project(_layout.Road, Position,hint);
        RefreshContacts();
        _velocity = speed;
        TyreTemp = 89;
    }

    internal bool UsesVLine(int knot) => _lines.TryGetValue(knot,out var line) && line==LineChoice.VLine;

    // Kerb trials use a dry surface and the class's normal dry tyres.
    // Never carry those clips onto wet paint or through a weather change.
    bool CanClipKerbs => _water==null && Compound is not (TyreCompound.Intermediate or TyreCompound.Wet);
    internal void ClearKerbLines()
    {
        if(!_lines.ContainsValue(LineChoice.Kerb)) return;
        foreach(int knot in new List<int>(_lines.Keys))
            if(_lines[knot]==LineChoice.Kerb) _lines.Remove(knot);
        _linesChanged=true;
    }

    /// <summary>Apply a stored corner decision to the attacking line of this car.</summary>
    public bool UseLine(int knot, LineChoice choice)
    {
        if (IsPractice || !CornerPractice.CanStart(_layout, knot) || !Enum.IsDefined(choice) ||
            choice==LineChoice.Kerb && (!CanClipKerbs || CornerPractice.InsideKerb(_layout,knot)==0)) return false;
        if (choice == LineChoice.Reference) _linesChanged |= _lines.Remove(knot);
        else if (!_lines.TryGetValue(knot, out var current) || current != choice)
        {
            _lines[knot] = choice;
            _linesChanged = true;
        }
        return true;
    }

    internal Trajectory Variant(Trajectory baseline, int knot, LineChoice choice)
    {
        var line = (V[])baseline.Line.Clone();
        ShapeCorner(line, knot, choice);
        return new(line, BrakingFor(_car).AttackSpeeds(_layout, line));
    }

    void ShapeCorner(V[] line, int knot, LineChoice choice)
    {
        if(choice==LineChoice.Kerb && CornerPractice.InsideKerb(_layout,knot)==0) return;
        var road = _layout.Road;
        int apex = Array.FindIndex(road, s => s.Segment == knot);
        float centre = road[apex].Distance;
        float reach = Math.Min(_layout.Length * .18f, Math.Clamp(_layout.Radii[knot] * .7f + 32, 45, 115));
        int before = SurfaceMap.Interval(road, Wrap(centre - reach * .35f));
        int after = SurfaceMap.Interval(road, Wrap(centre + reach * .35f));
        int inside = Math.Sign(V.Dot(SurfaceMap.Right(road[before].Tangent), road[after].Tangent));
        int next = (knot + 1) % _layout.Radii.Length;
        int nextApex = Array.FindIndex(road, s => s.Segment == next);
        float gap = nextApex < 0 ? float.PositiveInfinity :
            (road[nextApex].Distance - centre + _layout.Length) % _layout.Length;
        float nextReach = Math.Min(_layout.Length * .18f, Math.Clamp(_layout.Radii[next] * .7f + 32, 45, 115));
        bool linked = choice == LineChoice.Compromise && gap < 155 && _layout.TurnNumber(next)>0;
        if (linked)
        {
            int entry = SurfaceMap.Interval(road, Wrap(centre + gap - nextReach * .35f));
            int exit = SurfaceMap.Interval(road, Wrap(centre + gap + nextReach * .35f));
            linked = V.Dot(SurfaceMap.Right(road[entry].Tangent), road[exit].Tangent) * inside < 0;
        }
        // A hairpin can tolerate a shorter rotation phase than a medium bend.
        float turnIn = Math.Clamp((_layout.Radii[knot] - 25) / 22, 0, 1);
        float clip = float.Lerp(.4f,-.2f,Math.Clamp((_layout.Radii[knot]-40)/20,0,1));
        for (int i = 0; i < road.Length - 1; ++i)
        {
            float d = road[i].Distance - centre;
            if (d < -_layout.Length / 2) d += _layout.Length;
            if (d > _layout.Length / 2) d -= _layout.Length;
            if (d < -2 * reach || d > (linked ? gap + 2 * nextReach : 2 * reach)) continue;
            float limit = LineLimit(i);
            float x = d / reach;
            static float Blend(float u)
            {
                float v = Math.Max(0, 1 - u * u);
                return v * v;
            }
            static float Late(float u) => .95f * Blend(u - .38f) - 1.65f * Blend(u + .38f);
            float adjustment = choice switch
            {
                LineChoice.LateApex => Late(x),
                LineChoice.WideEntry => -1.6f * Blend(x + .82f),
                // Tight bends need a later clip to straighten the exit.
                // On open bends start the shorter arc before the apex.
                LineChoice.Kerb => .85f * Blend((x - clip) / .65f),
                // Stay wide under braking, concentrate rotation near the
                // apex, then unwind towards the straight from a later clip.
                LineChoice.VLine => float.Lerp(
                    -.75f * Blend((x + .85f) / .8f) - 2f * Blend((x + .17f) / .58f) + 1.6f * Blend((x - .48f) / .72f),
                    -.65f * Blend((x + .90f) / .88f) - 1.65f * Blend((x + .23f) / .83f) + 1.45f * Blend((x - .48f) / .83f),
                    turnIn),
                // Give up the first inside kerb. If the second apex turns
                // the other way, delay it in order to straighten the exit.
                LineChoice.Compromise => -2.35f * Blend(x) - (linked ? Late((d - gap) / nextReach) : 0),
                _ => 0
            };
            if (adjustment == 0) continue;
            var right = SurfaceMap.Right(road[i].Tangent);
            float offset = V.Dot(line[i] - road[i].Position, right);
            line[i] = road[i].Position + right * Math.Clamp(offset + inside * adjustment, -limit, limit);
        }
        line[^1] = line[0];
    }
}

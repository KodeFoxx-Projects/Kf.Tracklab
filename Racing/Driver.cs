using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    private struct Section
    {
        public float Adjustment, Confidence;
        // A single overshoot is evidence for this stint only. Only a
        // repeated clean observation may influence the saved approach.
        public int OverrunLap, BrakingLap, SlideLap;
        public PaceOrder SlideOrder;
        public bool Wet, SlideWet;
    }

    private readonly Section[] _memory;
    private double _confidenceSum, _paceSum;
    private int _observing = -1;
    private float _observedMetres, _peakRisk;
    private bool _managedSection;
    private bool _scriptedMiss, _brakeOverrun, _braked, _sawEntry;
    private V[]? _attackLine;
    private V[]? _preparationLine;
    private V[] PreparationLine=>_preparationLine??=LinkedLine.Plan(_layout,_line.Positions,_halfWidth);
    private float[]? _attackSpeeds;
    private float[]? _apexMiss;
    private byte[]? _apexSeed;
    private bool Attacking => FlyingLap && (_plan != RunPlan.LongRun || Order is PaceOrder.Push or PaceOrder.Qualifying);
    /// <summary>Mean confidence across the lap, updated at each completed section.</summary>
    public float Learned => (float)(_confidenceSum / _memory.Length);
    /// <summary>Mean signed correction across the lap, as a fraction of reference speed.</summary>
    public float LearnedPace => (float)(_paceSum / _memory.Length);
    public float TargetSpeed { get; private set; }
    // Read the physical section under the car, not lap progress relative to the timing line.
    internal const float PaceCeiling=.09f;
    internal bool LoadedPace { get; private set; }
    // The map starts at the timing line, while the memory starts at road knot zero.
    internal (float Familiarity,float Adjustment,bool Slide,bool Overrun) LearningAt(float lapMetres)
    {
        ref var section=ref _memory[Cell(Wrap(_layout.StartDistance+lapMetres))];
        int recent=Math.Max(1,Lap-1);
        return (section.Confidence,section.Adjustment,section.SlideLap>=recent,section.OverrunLap>=recent);
    }
    internal (float Familiarity,float Adjustment)? LocalLearning
    {
        get
        {
            if(!AutoDrive || _state!=State.Running || OnPitLane || RedStop || StagingCrash || _road.Index<0) return null;
            ref var section=ref _memory[Cell(_road.Distance)];
            return (section.Confidence,section.Adjustment);
        }
    }

    public string DriverStatus => _state switch
    {
        State.Box => "IN BOX",
        State.Service => "TYRE CHANGE",
        _ when RedStop => Speed >= .15f ? "STOPPING" : "AWAITING TOW",
        _ when HasTornTyre => Wheel(ServiceWheel) switch
        {
            WheelDamage.Cracked=>"CRACKED RIM", WheelDamage.Torn=>"TORN TYRE", _=>"PUNCTURE"
        },
        _ when Gear < 0 => "REVERSE",
        _ when Surface is Surface.Grass or Surface.Gravel => "RECOVERING",
        _ when NeedsTyres => "REPLACE TYRES",
        _ when CleaningTyres => "CLEANING TYRES",
        _ when AutoDrive && CorrectingLine => "CORRECTING LINE",
        _ when AutoDrive && ManagingHeat && !PitRequested => "COOLING TYRES",
        _ when WarmingTyres => "PREPARING TYRES",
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
        ForgetPendingBraking();
        LoadedPace=Array.Exists(values,v=>v!=0);
        _confidenceSum = _paceSum = 0;
        for (int i = 0; i < _memory.Length; ++i)
        {
            _memory[i].Adjustment = Math.Clamp(values[i * 2], -.18f, PaceCeiling);
            _memory[i].Confidence = Math.Clamp(values[i * 2 + 1], 0, 1);
            _confidenceSum += _memory[i].Confidence;
            _paceSum += _memory[i].Adjustment;
        }
    }

    private int Cell(float distance) => Math.Min(_memory.Length - 1, (int)(distance * _memory.Length / _layout.Length));

    private void ForgetPendingBraking()
    {
        _observing=-1;
        foreach(ref var cell in _memory.AsSpan()) cell.OverrunLap=cell.BrakingLap=cell.SlideLap=0;
    }

    void EaseApproach(ref Section approach)
    {
        float corrected=Math.Max(-.18f,approach.Adjustment-.015f);
        _paceSum+=(double)corrected-approach.Adjustment;
        approach.Adjustment=corrected;
    }

    // A sustained slide can need a slower entry even without a braking
    // overshoot. Count its onset once, before the corrective lift masks it.
    void NoteSlide()
    {
        if(!AutoDrive || !Attacking || Lap<1 || !LapValid || IsPractice || StagingCrash ||
            _missingApex || ManagingHeat || CoachingActive || WindowTemp<78 || DriverRequestedTow ||
            _jumpRun!=null || _chase!=null || DebrisSeconds>0 || Order==PaceOrder.Conserve ||
            Flag is not (TrackFlag.None or TrackFlag.Green) ||
            !WithinTrackLimits || _memory.Length<2) return;
        int i=Cell(_road.Distance);
        ref var section=ref _memory[i];
        if(section.SlideLap==Lap || i==_observing && _scriptedMiss) return;
        bool wet=TrackWetness>=.18f;
        if(Lap>1 && section.SlideLap==Lap-1 && section.SlideOrder==Order && section.SlideWet==wet)
        {
            // When a push lap repeatedly slips on a planned acceleration,
            // trim the learned exit bonus instead of slowing the entry again.
            int next=(i+1)%_memory.Length;
            float target=SpeedAt(_road.Distance);
            bool easeExit=Order==PaceOrder.Push && _memory[next].Adjustment>=.075f &&
                Speed>=target-2 && SpeedAt(_road.Distance+24)>target+2;
            EaseApproach(ref _memory[easeExit?next:(i+_memory.Length-1)%_memory.Length]);
        }
        section.SlideLap=Lap;
        section.SlideOrder=Order;
        section.SlideWet=wet;
    }

    // Close the section behind the car, so a change cannot move the current
    // steering target. Keep the evidence even if this stint ends before the line.
    private void Observe(V previous)
    {
        if(Damage!=0 || StagingCrash || DriverRequestedTow || !WithinTrackLimits ||
            Flag is not (TrackFlag.None or TrackFlag.Green))
        {
            _observing=-1;
            return;
        }
        int cell = Cell(_road.Distance);
        if (cell != _observing)
        {
            // Ignore jumps, reverse crossings and partial observations after
            // a pit exit or a change of driver.
            bool adjacent = _observing >= 0 && cell == (_observing + 1) % _memory.Length;
            if (adjacent && _observedMetres >= .5f * _layout.Length / _memory.Length)
                Learn(ref _memory[_observing]);
            // Partial sections can still build familiarity. They cannot link a
            // braking event to an overrun across an interruption or a handoff.
            _sawEntry = adjacent;
            _observing = cell;
            _observedMetres = _peakRisk = 0;
            _managedSection = false;
            _scriptedMiss=_brakeOverrun=_braked=false;
        }
        _managedSection |= _heatRelief > .75f || _lineRelief > .05f || CoachingActive || DebrisSeconds>0;
        _scriptedMiss |= _missingApex;
        _braked |= FlyingLap && Brake>.18f && LongitudinalG<-.22f;
        _brakeOverrun |= _braked && Correction==LineAdvice.BrakeEntry && _overshootTime>0 &&
            Speed>SpeedAt(_road.Distance)+2;
        _observedMetres += V.Dot(Position - previous, _road.Forward);
        V[] line = _jumpRun?.Line ?? (Attacking && _attackLine != null ? _attackLine : PreparationLine);
        var point = V.Lerp(line[_road.Index], line[_road.Index + 1], _road.Fraction);
        float error = V.Distance(point, Position);
        if (Surface is Surface.Grass or Surface.Gravel) error += RoadHalf;
        float risk = Math.Max(Slip, (error - _weave) / Math.Max(1f, RoadHalf * .32f));
        _peakRisk = Math.Max(_peakRisk, risk);
    }

    // Each ~24 m section remembers how close the last run came to saturating
    // the tyres or missing the line. Ease into new corners, back off locally
    // after a slide, and feed the change into the preceding braking zone.
    private void Learn(ref Section section)
    {
        // The first pass establishes the line. Warm-up confirms it under load.
        // Once familiar, keep small preparation gains so a gentle out lap
        // cannot immediately undo a braking correction from a flying lap.
        float step = Attacking ? .032f : _plan == RunPlan.LongRun ? .021f : Lap switch
        {
            _ when section.Confidence >= .7f => .0075f,
            0 => .0225f,
            _ => .026f
        };
        // A slower lap reveals less about how much grip a high-downforce
        // car can carry into fast turns at racing speed.
        if (!FlyingLap) step /= 1 + _car.Downforce / (3 * _car.Grip);
        float change = Math.Clamp((.42f - _peakRisk) * .09f, -.07f, step);
        // A managed section still teaches the route, but spare grip while
        // coasting isn't evidence that the racing speed should increase.
        if (_managedSection) change = Math.Min(0, change);
        // A deliberately wide apex is not evidence that the braking point
        // is wrong. Retain the section's familiarity without slowing it.
        if(_scriptedMiss) change=Math.Max(0,change);
        bool wet=TrackWetness>=.18f;
        bool overrun=_sawEntry && _brakeOverrun && !_scriptedMiss && !CoachingActive;
        if(overrun && Lap>1 && section.OverrunLap==Lap-1 && section.Wet==wet && _memory.Length>1)
        {
            ref var approach=ref _memory[(_observing+_memory.Length-1)%_memory.Length];
            if(approach.BrakingLap==Lap && approach.Wet==wet) EaseApproach(ref approach);
        }
        section.Wet=wet;
        section.BrakingLap=_sawEntry && _braked && !_scriptedMiss ? Lap : 0;
        section.OverrunLap=overrun ? Lap : 0;
        float confidence = Math.Min(1, section.Confidence + (Lap switch { 0 => .55f, 1 => .35f, _ => .25f }));
        float adjustment = Math.Clamp(section.Adjustment + change, -.18f, PaceCeiling);
        _confidenceSum += (double)confidence - section.Confidence;
        _paceSum += (double)adjustment - section.Adjustment;
        section.Confidence = confidence;
        section.Adjustment = adjustment;
    }

    // At a painted inside apex put the inner tyres over the edge. Smooth the approach and
    // departure over tens of metres, and keep the car's centre on the asphalt.
    private void PlanApexes()
    {
        var road = _layout.Road;
        int n = road.Length - 1;
        var depth = new V[n];
        var offset = new float[n];
        _apexMiss = new float[road.Length];
        _apexSeed = new byte[road.Length];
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
            float half=SurfaceMap.HalfWidth(road[i],_halfWidth);
            float move = painted && Math.Abs(offset[i]) >= half - 3.5f ? LineLimit(i) - Math.Abs(offset[i]) : 0;
            // Some apexes are harder to judge on a first visit. A fixed per-bend
            // seed gives repeatable mistakes independent of frame rate or replay speed.
            uint key = unchecked((uint)(i + road[i].Segment * 31) * 2654435761u);
            float miss = Math.Max(0, (key >> 24) / 255f * 1.3f - .4f);
            if (move == 0 && miss == 0) continue;
            // At a fast apex the aero car can carry more speed on a
            // smooth arc than by pinching the line onto every kerb.
            // At hairpin speeds retain the usual short, deep cut.
            float speed = Math.Min(_car.TopSpeed, _line.Speeds[i] * _car.Pace);
            float aero = 1 - _car.Grip / _car.GripAt(speed);
            move *= 1 - .75f * aero;
            float reach = Math.Clamp(_line.Speeds[i] * (1.95f + .60f * aero), 26, 95);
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
                if (wide > Math.Abs(_apexMiss[j]))
                {
                    _apexMiss[j] = -sign*wide;
                    _apexSeed[j] = (byte)(key >> 16);
                }
            }
        }
        var line = new V[road.Length];
        for (int i = 0; i < n; ++i)
        {
            float limit=LineLimit(i);
            line[i] = road[i].Position + SurfaceMap.Right(road[i].Tangent)*
                Math.Clamp(offset[i]+depth[i].X-depth[i].Y, -limit, limit);
        }
        line[n] = line[0];
        _apexMiss[n] = _apexMiss[0];
        _apexSeed[n] = _apexSeed[0];
        _attackLine = LinkedLine.Plan(_layout,line,_halfWidth);
        _attackSpeeds = BrakingFor(_car).AttackSpeeds(_layout,_attackLine);
    }

    Trajectory? _jumpRun;
    float _barStation;
    bool _bypassBar;

    // Choose the line before turning in. A late swerve across the landing
    // zone is more hazardous than continuing on the committed approach.
    void PlanJumpRun()
    {
        if(_state!=State.Running || IsPractice || StagingCrash || RedStop || !AutoDrive)
        {
            _jumpRun=null;
            return;
        }
        bool ready=!PitRequested && Damage==0 && !NeedsTyres && Rainfall==0 && TrackWetness<.04f &&
            _velocity>=27 && WithinTrackLimits && V.Dot(Forward,_road.Forward)>.95f;
        bool reconsider=_jumpRun!=null;
        if(reconsider)
        {
            float ahead=MathF.IEEERemainder(_barStation-_road.Distance,_layout.Length);
            if(ahead is >-125 and <150 && (_bypassBar || ready || ahead<100)) return;
            _jumpRun=null;
        }
        var road=_layout.Road;
        foreach(var bar in _layout.JumpBars)
        {
            var delta=bar.Center-Position;
            var right=SurfaceMap.Right(bar.Forward);
            float along=V.Dot(delta,bar.Forward);
            if(along<(reconsider?98:136) || along>145 || Math.Abs(V.Dot(delta,right))>RoadHalf+2) continue;
            float station=SurfaceMap.Project(road,bar.Center).Distance;
            if(Wrap(station-_road.Distance) is <95 or >150) continue;
            // Reserve enough straight for a gradual change of line. The
            // standard 1.1 m crest drops about half its height by the bar.
            bool Straight(float d)=>V.Distance(SurfaceMap.AtDistance(road,Wrap(station+d)),
                bar.Center+d*bar.Forward)<.5f;
            float crest=Wrap(station-8);
            bool jump=ready && Straight(-120) && Straight(120) &&
                Geometry.HeightAt(_layout,crest)-bar.BaseHeight is >=.5f and <=.6f;
            var source=Attacking?_attackLine!:PreparationLine;
            float offset=0;
            if(!jump)
            {
                // Preserve an existing escape line. A central line needs
                // enough room for both inner tyres to miss the end cap.
                float current=V.Dot(SurfaceMap.AtDistance(road,station,source)-bar.Center,right);
                float margin=bar.HalfWidth+_car.HalfWidth+.15f;
                if(Math.Abs(current)>=margin) continue;
                offset=MathF.CopySign(margin,current);
            }
            var line=(V[])source.Clone();
            for(int i=0;i<line.Length;i++)
            {
                float d=Math.Abs(MathF.IEEERemainder(road[i].Distance-station,_layout.Length));
                if(d>=120) continue;
                float t=Math.Max(0,(d-30)/90);
                var target=road[i].Position+SurfaceMap.Right(road[i].Tangent)*offset;
                line[i]=V.Lerp(target,line[i],t*t*(3-2*t));
            }
            _barStation=station;
            _bypassBar=!jump;
            _jumpRun=new(line,BrakingFor(_car).AttackSpeeds(_layout,line,jump?crest:null));
            return;
        }
    }

    private V AimAt(float look)
    {
        var road = _layout.Road;
        int i = SurfaceMap.Interval(road, look);
        float u = Math.Clamp((look - road[i].Distance) / Math.Max(.0001f, road[i+1].Distance-road[i].Distance), 0, 1);
        var line = _jumpRun?.Line ?? (Attacking ? _attackLine! : PreparationLine);
        V target = V.Lerp(line[i], line[i+1], u);
        if (IsPractice || PitRequested || !LapValid || Math.Abs(_road.Offset) > RoadHalf || _apexMiss == null)
            return target;
        float miss = _apexMiss[i] + u*(_apexMiss[i+1]-_apexMiss[i]);
        if (miss == 0) return target;
        int cell = Cell(look);
        float fraction = look * _memory.Length / _layout.Length - cell;
        float confidence = _memory[cell].Confidence;
        confidence += fraction * (_memory[(cell+1)%_memory.Length].Confidence-confidence);
        float inexperience = (1-confidence) * (1-confidence);
        if (Order is PaceOrder.Push or PaceOrder.Qualifying)
        {
            // A repeatable chance per corner and lap, independent of how often
            // the game renders. A rushed apex always opens towards the asphalt.
            int roll = (_apexSeed![i] + 97 * Lap) & 255;
            float pressure = Order == PaceOrder.Qualifying ? .65f : .46f;
            if (roll < pressure * 128) inexperience = Math.Max(inexperience, pressure);
        }
        DriverError = miss * inexperience * (1 - .65f * _lineRelief);
        return target + SurfaceMap.Right(V.Lerp(road[i].Tangent, road[i+1].Tangent, u)) * DriverError;
    }

    internal static BrakeModel BrakingFor(Vehicle car)
    {
        return new(car.TopSpeed,car.Grip,car.Downforce,Gravity);
    }

    // The line models the running surface. Actual contacts can be split
    // between that surface and the pit lane, kerbs or runoff.
    float LineGrip => _circuit.DirtCourse ? TyreGrip*_car.Patch(Surface.Asphalt,true).grip : TyreGrip;
    float LineDrag => _car.Patch(Surface.Asphalt,_circuit.DirtCourse).drag;

    internal float SpeedAt(float d)
    {
        d = Wrap(d);
        int i = SurfaceMap.Interval(_layout.Road, d);
        float span = _layout.Road[i + 1].Distance - _layout.Road[i].Distance;
        float t = (d - _layout.Road[i].Distance) / Math.Max(.0001f, span);
        float[] speeds = Attacking ? _jumpRun?.Speeds ?? _attackSpeeds! : _line.Speeds;
        float speed = speeds[i] + t * (speeds[i + 1] - speeds[i]);
        float cooling = .032f * _heatRelief + .115f * Math.Max(0, _heatRelief - 1);
        float ease = Math.Max(cooling, .029f * _lineRelief);
        float pace = PlannedPace() - Math.Max(ease, .038f * CornerRelief(d));
        int cell = Cell(d);
        float adjust = _memory[cell].Adjustment;
        float next = _memory[(cell + 1) % _memory.Length].Adjustment;
        float fraction = d * _memory.Length / _layout.Length - cell;
        float learned = adjust + (next-adjust)*fraction;
        pace += learned;
        float hint = Attacking && _paceHints!=null ? float.Lerp(_paceHints[i],_paceHints[i+1],t) : 0;
        if (hint!=0) pace+=hint;
        else if (Attacking && PushPace!=HardPush.PacePlan.Standard)
            pace+=PushPaceAt((speeds[i+1]-speeds[i])/Math.Max(.0001f,span),learned);
        if(DebrisSeconds>0) pace*=.72f;
        if(DownforceLoss>0) speed=_aero.CornerSpeed(_car,speed);
        float grip = LineGrip;
        var road = _layout.Road;
        float banking = float.Lerp(road[i].Banking, road[i+1].Banking, t);
        if (banking != 0 && !Attacking)
        {
            // Use the signed change of heading, not the sign of the banking
            // alone. The planned speed must decrease on adverse camber.
            float bend = V.Dot(road[i+1].Tangent, SurfaceMap.Right(road[i].Tangent));
            float support = MathF.Sin(banking * DegreesToRadians) * Math.Clamp(bend * 800, -1, 1);
            pace *= 1 + support * (support > 0 ? .35f : .85f);
        }
        if (Attacking)
        {
            // A worn tyre slows a high-downforce car twice: it also loses aero load
            // as it slows. Re-solve the lateral limit at the current grip level.
            float aero = _car.Downforce * (1-DownforceLoss) * Math.Min(1, speed*speed/(_car.TopSpeed*_car.TopSpeed));
            grip /= 1 + (1-grip)*aero/_car.Grip;
        }
        float target=Math.Clamp(speed * (Attacking ? 1 : _car.Pace) * pace * MathF.Sqrt(grip), 5, _car.TopSpeed);
        // On a straight the tyres still limit drive, but there is no need
        // to slow for lost lateral downforce. Preserve the existing approach
        // profile, standing-water caution on slicks and deliberate lifts.
        if(Attacking && _car.Downforce>0 && target<_car.TopSpeed && speed>=BrakingFor(_car).Ceiling &&
            Damage==0 && !PitRequested && !ManagingHeat && Order!=PaceOrder.Conserve &&
            (LocalWetness<.4f || Compound==TyreCompound.Wet))
        {
            if(_straightPath!=_attackLine) StraightMargins();
            float room=float.Lerp(_straightRoom![i],_straightRoom[i+1],t);
            if(room>0)
            {
                float decel=Math.Max(1,_car.Grip*LineGrip*BrakeEfficiency*.68f+Gravity*Math.Min(0,road[i].Grade));
                float upgraded=MathF.Sqrt(target*target+2*decel*room);
                target=Math.Min(Math.Min(_car.TopSpeed,speed*pace*MathF.Sqrt(LineGrip)),upgraded);
            }
        }
        return target;
    }

    // Same four-station span as BrakeModel.AttackSpeeds.
    private static float CurvatureAt(V[] path,int i)
    {
        int n=path.Length-1;
        V a=path[i]-path[(i+n-4)%n],b=path[(i+4)%n]-path[i];
        return 2*V.Dot(SurfaceMap.Right(a),b)/Math.Max(.0001f,a.Length()*b.Length()*(a+b).Length());
    }

    // Unused distance to the next bend or braking envelope in metres,
    // measured on this path, including a straight that crosses the seam.
    V[]? _straightPath;
    float[]? _straightRoom;
    void StraightMargins()
    {
        var path=_straightPath=_attackLine!;
        int n=path.Length-1;
        var room=_straightRoom??=new float[n+1];
        Array.Clear(room);
        for(int i=0;i<n;++i)
        {
            if(Math.Abs(CurvatureAt(path,i))*_car.TopSpeed*_car.TopSpeed<.25f*_car.Grip && _attackSpeeds![i]>=BrakingFor(_car).Ceiling)
                room[i]=1;
        }
        float distance=0;
        for(int pass=0;pass<2;pass++)
        for(int i=n-1;i>=0;i--)
        {
            distance=room[i]>0?distance+V.Distance(path[i],path[i+1]):0;
            room[i]=distance;
        }
        room[n]=room[0];
    }

    // Keep the ribbon read-only. The driver's target already incorporates
    // upcoming corners, the chosen pace, coaching, aero and current tyres.
    // A short preview gives the cue before the driver reaches that station.
    internal void GuideSpeeds(V[] path,float[] speed)
    {
        int n=path.Length-1;
        var road=_layout.Road;
        float grip=LineGrip;
        float mass=_car.Mass+_car.FuelMass*Fuel;
        float drag=_car.Power/(mass*_car.TopSpeed*_car.TopSpeed*_car.TopSpeed);
        var (front,height,_)=Vehicle.Balance(_class);
        float share=_car.AllWheelDrive?1:_car.FrontDrive?front:1-front;
        float limit=HasTornTyre?16:_stoppage!=TrackFlag.None?22:Damage>0?38:_car.TopSpeed;
        for(int i=0;i<n;++i)
        {
            float d=road[i].Distance;
            speed[i]=Math.Min(limit,SpeedAt(d+.06f*SpeedAt(d)));
        }
        // A speed target can be much higher than the car can reach after
        // the apex. Sweep twice to carry the driven axle limit over the seam.
        for(int pass=0;pass<2;++pass)
        for(int i=0;i<n;++i)
        {
            int j=(i+1)%n;
            float v=speed[i],capacity=GripWithDamage(v);
            float drive=Math.Min(_car.DriveForce,_car.Power/Math.Max(1,v))/mass*(1-.55f*EngineDamage);
            float turn=(grip<.9f || _car.FrontDrive || road[i].Banking!=0)?CurvatureAt(path,i)*v*v:0;
            if(road[i].Banking!=0)
            {
                var (sin,cos)=MathF.SinCos(road[i].Banking*DegreesToRadians);
                capacity+=_car.Grip*(cos-1+Math.Clamp(turn*sin/Gravity,-.35f,.35f));
                turn=turn*cos-Gravity*sin;
            }
            float normal=Gravity*capacity/_car.Grip;
            // Approximate partial weight transfer as throttle comes in.
            float transfer=_car.AllWheelDrive?0:.55f*drive*height/(_car.Wheelbase*normal);
            float traction=capacity*grip*(share+(_car.FrontDrive?-transfer:transfer));
            // Estimate the portion of the driven axle already turning.
            if(grip<.9f || _car.FrontDrive)
            {
                float lateral=share*turn;
                traction=MathF.Sqrt(Math.Max(0,traction*traction-lateral*lateral));
            }
            float slope=road[i].Grade;
            float acceleration=Math.Min(drive,traction)-drag*v*v-LineDrag-WetLineDrag(path,i,v)-Gravity*slope/MathF.Sqrt(1+slope*slope);
            float v2=v*v+2*acceleration*V.Distance(path[i],path[j]);
            speed[j]=Math.Min(speed[j],MathF.Sqrt(Math.Max(1,v2)));
        }
        speed[n]=speed[0];
    }

    internal enum GuideCue { Power, Coast, Brake }
    internal static GuideCue Cue(float entry,float exit,float length,float topSpeed)
    {
        float acceleration=(exit*exit-entry*entry)/Math.Max(.1f,2*length);
        if(acceleration< -2) return GuideCue.Brake;
        if(acceleration< -1 || acceleration<.3f && entry<.9f*topSpeed) return GuideCue.Coast;
        return GuideCue.Power;
    }

    // Sample one segment either side of the painted segment, including at the seam.
    // A car slowing uphill or against drag can still be asking for power.
    internal GuideCue LiveCue(V[] path,float[] speeds,int i)
    {
        int n=path.Length-1;
        if(n<4) return Cue(speeds[i],speeds[i+1],V.Distance(path[i],path[i+1]),_car.TopSpeed);
        int a=i==0?n-1:i-1,b=(i+2)%n;
        float v=speeds[a],end=speeds[b];
        float length=V.Distance(path[a],path[b]);
        var cue=Cue(v,end,length,_car.TopSpeed);
        if(cue==GuideCue.Power) return cue;
        float mass=_car.Mass+_car.FuelMass*Fuel;
        float drag=_car.Power/(mass*_car.TopSpeed*_car.TopSpeed*_car.TopSpeed);
        float slope=_layout.Road[i].Grade;
        float acceleration=(end*end-v*v)/Math.Max(.1f,2*length);
        float effort=acceleration+drag*v*v+LineDrag+WetLineDrag(path,i,v)+Gravity*slope/MathF.Sqrt(1+slope*slope);
        if(cue==GuideCue.Brake && effort< -2) return cue;
        float drive=Math.Min(_car.DriveForce,_car.Power/Math.Max(1,v))/mass;
        return effort>=.75f*drive ? GuideCue.Power : GuideCue.Coast;
    }

    private (float steer, float throttle, float brake) Drive(float dt)
    {
        DriverError = 0;
        if (_apexMiss == null || _linesChanged) PlannedTrajectory();
        if(_layout.JumpBars.Length!=0 && _car.TyreWidth>0) PlanJumpRun();
        bool monsterPush=false;
        V target;
        float steeringDistance = 3.2f + Speed * .32f;
        if (DriverRequestedTow)
        {
            // Stay on the driving line through the bend instead of aiming
            // straight at the outside wall or turning into the pits.
            target = AimAt(Wrap(_road.Distance + steeringDistance));
            TargetSpeed = 0;
        }
        else if (_state is State.Arriving or State.Departing)
        {
            float s = _pit.Distance;
            target = Bay.Point(_layout.Pit, s + 2.5f + Speed * .22f);
            TargetSpeed = PitTarget;
            if(Bay.Offset>0)
            {
                // Smoothstep's peak curvature is bounded by 6*offset/reach².
                // A wet, worn or heavy vehicle needs room to turn in before it stops.
                float bend = MathF.Sqrt(.56f * _car.Grip * TyreGrip * Bay.Reach * Bay.Reach / (6 * Bay.Offset));
                float approach = Math.Max(0, _boxDistance - s - Bay.Reach - 4);
                if (s < _boxDistance + Bay.Reach)
                    TargetSpeed = Math.Min(TargetSpeed, MathF.Sqrt(bend * bend + _car.Grip * TyreGrip * approach));
            }
            if (_state == State.Arriving)
            {
                // A truck on slicks in standing water can no longer achieve
                // the standard 3.75 m/s² stop. Leave reserve for pit steering.
                float stop = Math.Clamp(.66f * _car.Grip * TyreGrip + Gravity * Math.Min(0, Grade), .75f, 3.75f);
                float response = Speed / (.31f * 1.04f * _car.GripAt(Speed));
                TargetSpeed = Math.Min(TargetSpeed, MathF.Sqrt(2 * stop * Math.Max(0, _boxDistance - s - response)));
            }
        }
        else
        {
            float d = _road.Distance;
            float look = Wrap(d + steeringDistance);
            target = AimAt(look);
            if (Lap == 0) target = WarmTarget(target, look, dt);
            else _weave = 0;
            // A learned speed gain and adverse camber both need time to
            // release an unloaded wheel before tipping into the corner.
            ref var section = ref _memory[Cell(d)];
            monsterPush=_class==CarClass.MonsterTruck && _plan==RunPlan.Push && Order==PaceOrder.Push &&
                Attacking && !IsPractice && LapValid && section.Confidence>=.9f && _state==State.Running &&
                !PitRequested && !StagingCrash && _jumpRun==null && _chase==null && CoachedKnot<0 &&
                PushPace==HardPush.PacePlan.Standard && Compound==TyreCompound.Standard && TrackWetness==0 &&
                WindowTemp>=78 && !ManagingHeat && !BrakeHot && !CorrectingLine && Damage==0 &&
                DebrisSeconds<=0 && Flag is TrackFlag.None or TrackFlag.Green;
            float gain = Attacking && !PitRequested && Order != PaceOrder.Conserve
                ? Math.Clamp((section.Confidence - .9f) * 10, 0, 1) * Math.Clamp(section.Adjustment / .075f, 0, 1)
                : 0;
            float bankPreview=0;
            if(Attacking)
            {
                var road=_layout.Road;
                int i=SurfaceMap.Interval(road,Wrap(d+Speed*2));
                float bend=V.Dot(road[i+1].Tangent,SurfaceMap.Right(road[i].Tangent));
                bankPreview=Math.Clamp(-road[i].Banking*Math.Clamp(bend*800,-1,1)/9,0,1);
            }
            // Qualifying accepts a shorter recovery margin than a stint.
            float settle=(Order==PaceOrder.Qualifying?1.5f:3f)*Vehicle.Balance(_class).yawTime;
            // The tall truck needs its full settling margin under lateral
            // load. On straights ease only that margin, keeping the braking scan.
            if(monsterPush) settle*=.5f+.5f*Math.Clamp((Math.Abs(LateralG)-.05f)/.2f,0,1);
            float ahead = Math.Max(2, Speed * (.16f + settle * gain + .12f * bankPreview + .12f * _heatRelief));
            TargetSpeed = SpeedAt(d + ahead);
            // Descents lengthen the braking zone. Use the same slope force
            // as the vehicle, leaving some grip for turning into the corner.
            float slope = Grade;
            float braking = Attacking ? GripWithDamage(Speed*.7f)*.92f : _car.Grip*.78f;
            float safeBrake = Math.Max(2, braking * LineGrip * BrakeEfficiency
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
                // Allow one lookahead to settle onto the entry line and one
                // to turn onto the ramp. Fast approaches need a longer lead.
                float brakingRoom = Math.Max(0, remaining - 2 * steeringDistance);
                TargetSpeed = Math.Min(TargetSpeed,
                    MathF.Sqrt(PitTarget * PitTarget + 2 * safeBrake * PitGripScale * brakingRoom));
            }
            if (Math.Abs(_road.Offset) > RoadHalf + 1)
            {
                TargetSpeed = Math.Min(TargetSpeed, 7);
                target = SurfaceMap.AtDistance(_layout.Road, Wrap(d + 10));
                // A long recovery vector can demand almost no steering and
                // leave a damaged car crawling along the outside barrier.
                // Aim down the same bearing but turn within the runoff.
                float distance=V.Distance(Position,target);
                if(distance>15) target=V.Lerp(Position,target,15/distance);
            }
        }

        V delta = target - Position;
        float side = V.Dot(SurfaceMap.Right(Forward), delta);
        float curvature = 2 * side / Math.Max(.1f, delta.LengthSquared());
        float steer = curvature / _car.MaxCurvature(Speed);
        if (HasTornTyre) steer -= _wheelPull * Math.Min(1, Speed / 8);
        steer -= SuspensionPull;
        if (V.Dot(delta, Forward) < 0)
        {
            steer = MathF.CopySign(1f, side);
            TargetSpeed = Math.Min(TargetSpeed, 5);
        }
        // Ease the brake off as the front tyres take a set. Feed power back
        // in as steering unwinds. Pedals share the same tyre budget as steering.
        float sideDemand = curvature * Speed * Speed;
        float capacity = GripWithDamage(Speed);
        float roll = CarRoll;
        if (roll != 0)
        {
            var (sin,cos) = MathF.SinCos(roll);
            capacity += _car.Grip * (cos - 1 + Math.Clamp(sideDemand * sin / Gravity, -.35f, .35f));
            sideDemand = sideDemand * cos - Gravity * sin;
        }
        float grip=OnPitLane ? TyreGrip : LineGrip;
        float turn = Math.Abs(sideDemand) / (capacity * grip);
        float reserve = MathF.Sqrt(Math.Max(.05f, 1 - turn * turn));
        if (DriverRequestedTow)
        {
            // Reserve tyre force for steering, adding brake as the car straightens.
            float available = GripWithDamage(Speed) * grip * reserve;
            return (steer, 0, Math.Clamp(.9f * available / (_car.GripAt(Speed) * 1.04f), 0, 1));
        }
        if (HasTornTyre) TargetSpeed=Math.Min(TargetSpeed,16);
        else if (_stoppage!=TrackFlag.None) TargetSpeed=Math.Min(TargetSpeed,22);
        else if (Damage>0) TargetSpeed=Math.Min(TargetSpeed,38);
        float error = TargetSpeed - _velocity;
        float request=error*.46f+.035f, pressure=-error*.31f;
        // The powertrain ceiling is not a braking target. Reserve two preview
        // steps except during a dry monster push with straight left to use.
        // Axle, traction and cooling limits below still have the final say.
        if(Attacking && TargetSpeed>=_car.TopSpeed && _velocity<_car.TopSpeed && !PitRequested &&
            Order!=PaceOrder.Conserve && _state==State.Running && !ManagingHeat &&
            (LocalWetness<.4f || Compound==TyreCompound.Wet))
        {
            if(_straightPath!=_attackLine) StraightMargins();
            if(_straightRoom![_road.Index]>(monsterPush?0:32)) request=1;
        }
        // Front-drive cars share steering and propulsion at the nose.
        // On rear drive, anticipate low-grip entries but leave the proven
        // dry exit response alone while the tyres have sufficient purchase.
        float anticipation=_car.FrontDrive?1:Math.Clamp((.9f-grip)*10,0,1);
        if(anticipation>0 && Attacking && _state==State.Running &&
            Damage==0 && Speed>8 && (!PitRequested || TargetSpeed>PitTarget))
        {
            // Anticipate the upcoming speed gradient in m/s². Keep error
            // correction dominant and include grade and aerodynamic drag.
            float mass=_car.Mass+_car.FuelMass*Fuel;
            float drive=Math.Min(_car.DriveForce,_car.Power/Speed)/mass;
            float drag=_car.Power*Speed*Speed/(mass*_car.TopSpeed*_car.TopSpeed*_car.TopSpeed)+LineDrag+WetContactDrag();
            float slope=Grade;
            float braking=_car.GripAt(Speed)*1.04f*BrakeEfficiency;
            float d=_road.Distance+Speed*.16f;
            float v=SpeedAt(d),next=SpeedAt(d+6);
            float force=(next*next-v*v)/12+drag+Gravity*slope/MathF.Sqrt(1+slope*slope);
            float pedal=Math.Clamp(force/(force>=0?drive:braking),-1,1);
            // At a steady target the ordinary speed servo remains in
            // control, keeping the terminal speed independent of wear.
            float feed=.18f*anticipation*Math.Min(1,Math.Abs(next-v));
            request+=feed*(pedal-.035f);
            pressure-=feed*pedal;
            // Keep the driven axle within its combined force budget. The
            // vehicle resolves individual contacts and final saturation.
            float driven=_car.AllWheelDrive?1:_car.FrontDrive?FrontLoadShare:1-FrontLoadShare;
            float front=Vehicle.Balance(_class).front;
            float lateral=sideDemand*(_car.AllWheelDrive?1:_car.FrontDrive?front:1-front);
            float limit=driven*capacity*grip;
            float available=MathF.Sqrt(Math.Max(0,limit*limit-lateral*lateral));
            // Integrate includes engine braking at partial throttle. Solve
            // throttle × drive − (1 − throttle) × rpm = available.
            float throttleLimit=(available+Rpm)/(drive+Rpm);
            request=float.Lerp(Math.Min(1,request),Math.Min(request,throttleLimit),anticipation);
            if(pressure>0) request=0;
        }
        float throttle = Math.Clamp(request, 0, Math.Min(1, reserve * 1.65f));
        float brake = Math.Clamp(pressure, 0, Math.Min(1, reserve + .12f));
        // Even a gentle out lap can lock a cold tyre on a soaked banked
        // entry. Keep the pressure limit on wet in-laps as well.
        if (_state == State.Running && (_water != null || Attacking && (!PitRequested || ManagingHeat)))
        {
            float available = GripWithDamage(Speed) * grip * reserve;
            if (Attacking)
            {
                float drive = Math.Min(_car.DriveForce, _car.Power / Math.Max(Speed, 1)) / (_car.Mass + _car.FuelMass * Fuel);
                throttle = Math.Min(throttle, available * (.87f - .12f * _heatRelief) / drive);
            }
            brake = Math.Min(brake, available * (.93f - .13f * _heatRelief) / (_car.GripAt(Speed) * 1.04f));
        }
        if (_state == State.Running)
        {
            float lift = .08f * _heatRelief + .40f * Math.Max(0, _heatRelief - 1);
            // Conserve should stop working the rear tyres at full throttle
            // on every straight even when the predicted corner speed is low.
            if (Order == PaceOrder.Conserve)
            {
                // High downforce keeps the Formula on power through long
                // bends. Lift earlier as the tyres approach the top of the window.
                float reduction = _class == CarClass.Formula ? .42f : .18f;
                float range = _class == CarClass.Formula ? 10 : 18;
                lift = Math.Max(lift, reduction * Math.Clamp((WindowTemp - 80) / range, 0, 1));
            }
            // Softer initial traction and a slower pedal ramp after release.
            float coaching = CornerRelief(_road.Distance);
            lift = Math.Max(lift, .12f * coaching);
            // Coast into the next braking zone when the truck's discs are
            // hot. Never reduce required brake pressure or delay a pit stop.
            if(BrakeHot && Speed>20 && SpeedAt(_road.Distance+1.15f*Speed)<Speed-1)
                lift=1;
            throttle *= 1 - Math.Max(lift, .18f * _lineRelief);
            if (coaching > 0) throttle = Math.Min(throttle, Throttle + dt * (5 - 3.5f * coaching));
        }
        return (steer, throttle, brake);
    }
}

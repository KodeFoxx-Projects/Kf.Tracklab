using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class CornerPractice
{
    // Signed metres before/after the fillet midpoint. The path's closest
    // approach to the inside need not coincide with that timing gate.
    internal readonly record struct Point(float Metres,float Offset);
    internal struct Markers
    {
        internal float? Brake, Lift, Turn;
        internal Point? Inside, Out;
        float turnSeconds, firstTurn;

        internal void Turning(bool turning,float metres,float dt)
        {
            if(Turn!=null) return;
            if(!turning) {turnSeconds=0; return;}
            if(turnSeconds==0) firstTurn=metres;
            turnSeconds+=dt;
            if(turnSeconds>=.1f) Turn=firstTurn;
        }

        internal void Position(float metres,float insideOffset,float reach)
        {
            if(Math.Abs(metres)<=reach && (Inside==null || insideOffset>Inside.Value.Offset))
            {
                Inside=new(metres,insideOffset);
                Out=null;
            }
            if(metres>0 && Inside is {} peak && metres>peak.Metres &&
                insideOffset<peak.Offset && (Out==null || insideOffset<Out.Value.Offset))
                Out=new(metres,insideOffset);
        }
    }

    int _middle, _side;
    float _insideReach, _entryLimit, _outLimit, _halfCar, _topSpeed;
    internal Markers Planned { get; private set; }
    Markers _driven;
    internal Markers Driven => _driven;
    internal bool MissedInside => Valid && Finished && Planned.Inside is {} target &&
        target.Offset>0 && (_driven.Inside==null || target.Offset-_driven.Inside.Value.Offset>_halfCar);

    // Stop comparing at the midpoint to a neighbouring turn. A chicane's
    // second apex must not be mistaken for the first turn's track-out.
    void PrepareMarkers(int apex,Vehicle car)
    {
        _middle=apex;
        _halfCar=car.HalfWidth;
        _topSpeed=car.TopSpeed;
        var road=_layout.Road;
        int n=road.Length-1;
        _side=Math.Sign(V.Dot(road[(apex+1)%n].Tangent-road[(apex+n-1)%n].Tangent,
            SurfaceMap.Right(road[apex].Tangent)));
        _entryLimit=_apex-_entry;
        _outLimit=_exit-_apex;
        for(int i=0;i<n;++i)
        {
            if(i!=0 && road[i-1].Segment==road[i].Segment) continue;
            if(road[i].Segment==Knot || _layout.TurnNumber(road[i].Segment)==0) continue;
            float d=MathF.IEEERemainder(road[i].Distance-road[apex].Distance,_layout.Length);
            if(d<0) _entryLimit=Math.Min(_entryLimit,-d*.5f);
            if(d>0) _outLimit=Math.Min(_outLimit,d*.5f);
        }
        _insideReach=Math.Min(LineCoach.Reach(_layout,Knot),Math.Min(_entryLimit,_outLimit));
        // Even a 180° hairpin has at most a quarter-circle on either
        // side of its midpoint. Exclude the following straight.
        _insideReach=Math.Min(_insideReach,MathF.PI*.5f*_layout.Radii[Knot]);
    }

    void ClearMarkers() => _driven=default;

    void PlanMarkers()
    {
        ClearMarkers();
        var road=_layout.Road;
        var path=_trial.Line;
        int n=road.Length-1;
        float centre=road[_middle].Distance;
        var plan=new Markers();
        int brake=BrakeModel.BrakePoint(_layout,_trial.Speeds,_middle);
        if(brake>=0) plan.Brake=MathF.IEEERemainder(road[brake].Distance-centre,_layout.Length);
        int start=SurfaceMap.Interval(road,(centre-_entryLimit+_layout.Length)%_layout.Length);
        float? easing=null;
        float initialSpeed=0;
        for(int k=0;k<n;k++)
        {
            int i=(start+k)%n;
            float metres=MathF.IEEERemainder(road[i].Distance-centre,_layout.Length);
            if(metres< -_entryLimit) continue;
            if(metres>_outLimit) break;
            var incoming=path[i]-path[(i+n-1)%n];
            var outgoing=path[i+1]-path[i];
            float turn=V.Dot(SurfaceMap.Right(incoming),outgoing)*_side;
            float length=outgoing.Length();
            float speed=Math.Min(_topSpeed,_trial.Speeds[i]);
            // A small reduction in the speed envelope without a braking
            // zone suggests a lift. Ignore jitter and unreachable speeds.
            if(plan.Brake==null && metres<=0 && speed>_trial.Speeds[i+1])
            {
                if(easing==null) {easing=metres;initialSpeed=speed;}
                if(initialSpeed-_trial.Speeds[i+1]>=.5f) plan.Lift??=easing;
            }
            else easing=null;
            plan.Turning(turn>.001f*incoming.Length()*length*length,metres,length/Math.Max(1,speed));
            if((incoming+outgoing).LengthSquared()<.0001f ||
               !Race.LegalLinePoint(path[i],V.Normalize(incoming+outgoing),i)) continue;
            float offset=V.Dot(path[i]-road[i].Position,SurfaceMap.Right(road[i].Tangent));
            plan.Position(metres,offset*_side,_insideReach);
        }
        Planned=plan;
    }

    void RecordMarkers(float metres,float dt)
    {
        if(metres>_outLimit) return;
        if(Race.Brake>=.1f) _driven.Brake??=metres;
        if(metres<=0 && Race.Throttle<.5f && Race.Brake<.02f && _driven.Brake==null)
            _driven.Lift??=metres;
        if(metres< -_entryLimit) return;
        _driven.Turning(Race.Steering*_side>.025f,metres,dt);
        _driven.Position(metres,Race.CornerOffset*_side,_insideReach);
    }

    internal string MarkerReport()
    {
        static string Number(float? value) => value?.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)??"none";
        static string Position(Point? p) => p==null?"none":Number(p.Value.Metres)+"/"+Number(p.Value.Offset);
        static string Describe(Markers m) => $"brake={Number(m.Brake)} lift={Number(m.Lift)} turn={Number(m.Turn)} "+
            $"inside={Position(m.Inside)} out={Position(m.Out)}";
        return $"T{_layout.TurnNumber(Knot)} {Choice} {(Manual?"Manual":"AI")} m from midpoint/inward offset · "+
            $"plan {Describe(Planned)} · driven {Describe(Driven)} missed={MissedInside} release={Number(BrakeRelease)} "+
            $"minimum={Number(MinimumAt)} minimumKmh={Number(MinSpeed*3.6f)} pickup={Number(ThrottlePickup)}";
    }
}

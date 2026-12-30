using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

namespace TrackLab;

public readonly record struct BarrierImpact(V Point,V Normal,BarrierMaterial Material,V Incoming,V Outgoing,
    float ClosingSpeed,float Compression,int Corner,float Yaw)
{
    // Wheel release uses pre-contact angular velocity. Yaw is the rebound.
    public float IncomingYaw { get; init; }
    internal V PointVelocity(V offset)=>Incoming+IncomingYaw*SurfaceMap.Right(offset);
}

internal readonly record struct BarrierContact(float Time,V Point,V Normal,float Depth,BarrierMaterial Material)
{
    // Components of the edge normal opposing travel and lifting the tyre.
    internal V Edge { get; init; }
    internal float EdgeSpeed { get; init; }
    internal float RiseLimit { get; init; }
    internal bool IsJumpBar=>Edge!=default;
}

// Sweep each disc against finite faces and round ends, including contacts from
// behind a wall after crossing an opening. Normals point back at the vehicle.
internal sealed partial class BarrierGrid
{
    readonly record struct Entry(BarrierFace Face,V Axis,float Length,V Normal,float TopA,float TopB)
    {
        internal bool Clears(V? flight,float time,float distance) => flight is V path &&
            float.IsFinite(TopA) && float.Lerp(path.X,path.Y,time)>float.Lerp(TopA,TopB,Math.Clamp(distance/Length,0,1));
    }
    const int Tile=16;
    readonly Dictionary<(int,int),List<Entry>> cells=new();
    static int Cell(float value)=>(int)MathF.Floor(value/Tile);

    // Closed structures and the pit lane remain solid at all heights.
    internal void Add(BarrierFace face,float topA=float.PositiveInfinity,float topB=float.PositiveInfinity)
    {
        if(face.Material==BarrierMaterial.Open) return;
        V delta=face.B-face.A;
        float len2=delta.LengthSquared();
        if(len2<1e-8f) return;
        float length=MathF.Sqrt(len2);
        V axis=delta/length;
        var entry=new Entry(face,axis,length,SurfaceMap.Right(axis),topA,topB);
        V min=V.Min(face.A,face.B)-new V(face.Radius), max=V.Max(face.A,face.B)+new V(face.Radius);
        for(int y=Cell(min.Y);y<=Cell(max.Y);y++)
        for(int x=Cell(min.X);x<=Cell(max.X);x++)
        {
            if(!cells.TryGetValue((x,y),out var list)) cells[(x,y)]=list=new();
            list.Add(entry);
        }
    }

    internal bool HasNear(V from,V to,float radius)
    {
        V min=V.Min(from,to)-new V(radius), max=V.Max(from,to)+new V(radius);
        for(int y=Cell(min.Y);y<=Cell(max.Y);y++)
        for(int x=Cell(min.X);x<=Cell(max.X);x++)
            if(cells.ContainsKey((x,y))) return true;
        return false;
    }

    // The swept discs cover the rounded ends of the car against a wall
    // face. A wall tip can also pass between them and enter a straight
    // flank. Test the reverse motion of each tip in the vehicle frame.
    internal void SweepFlanks(V from,V to,V before,V after,float halfLength,float width,ref BarrierContact hit,int deck=0,V? flight=null)
    {
        float reach=MathF.Sqrt(halfLength*halfLength+width*width);
        V min=V.Min(from,to)-new V(reach), max=V.Max(from,to)+new V(reach);
        var right=SurfaceMap.Right(before);
        var next=SurfaceMap.Right(after);
        for(int y=Cell(min.Y);y<=Cell(max.Y);y++)
        for(int x=Cell(min.X);x<=Cell(max.X);x++)
        {
            if(!cells.TryGetValue((x,y),out var list)) continue;
            foreach(var entry in list)
            {
                var face=entry.Face;
                if(deck!=0 && face.Deck==-deck) continue;
                for(int end=0;end<2;end++)
                {
                    V p=end==0?face.A:face.B, a=from-p, b=to-p;
                    float initial=V.Dot(a,right), side=initial<0?-1:1;
                    float start=Math.Abs(initial), finish=V.Dot(b,next)*side;
                    float distance=width+face.Radius;
                    if(finish>distance || finish>=start-1e-6f) continue;
                    float t=Math.Max(0,(start-distance)/(start-finish));
                    // With yaw, the separating axis moves during the tick.
                    if(t>0 && before!=after)
                    {
                        float lo=0, hi=1;
                        for(int i=0;i<14;i++)
                        {
                            t=(lo+hi)*.5f;
                            V n=V.Normalize(V.Lerp(right,next,t));
                            if(V.Dot(V.Lerp(a,b,t),n)*side>distance) lo=t;
                            else hi=t;
                        }
                    }
                    if(t+.0001f>=hit.Time || entry.Clears(flight,t,end*entry.Length)) continue;
                    var forward=V.Normalize(V.Lerp(before,after,t));
                    var normal=SurfaceMap.Right(forward)*side;
                    if(Math.Abs(V.Dot(V.Lerp(a,b,t),forward))>halfLength ||
                        V.Dot(normal,entry.Axis)*(end==0?1:-1)>.0001f) continue;
                    hit=new(t,p+normal*face.Radius,normal,distance-finish,face.Material);
                }
            }
        }
    }

    internal bool Sweep(V from,V to,float radius,out BarrierContact hit,int deck=0,V? flight=null)
    {
        hit=new(float.PositiveInfinity,default,default,0,BarrierMaterial.Open);
        V delta=to-from, min=V.Min(from,to)-new V(radius), max=V.Max(from,to)+new V(radius);
        float speed2=delta.LengthSquared();
        if(speed2<1e-12f) return false;
        for(int y=Cell(min.Y);y<=Cell(max.Y);y++)
        for(int x=Cell(min.X);x<=Cell(max.X);x++)
        {
            if(!cells.TryGetValue((x,y),out var list)) continue;
            foreach(var entry in list)
            {
                var face=entry.Face;
                if(deck!=0 && face.Deck==-deck) continue;
                V axis=entry.Axis;
                float length=entry.Length;
                V normal=entry.Normal;
                float height=V.Dot(from-face.A,normal);
                if(height<0) normal=-normal;
                float along=V.Dot(delta,normal);
                float reach=radius+face.Radius;
                if(along< -1e-6f)
                {
                    float time=Math.Max(0,(reach-Math.Abs(height))/along);
                    if(time<=1 && time<hit.Time)
                    {
                        float offset=V.Dot(from+time*delta-face.A,axis);
                        // The face and its end cap project the same vertex
                        // from different origins. Allow 1 mm of overlap at
                        // kilometre-scale coordinates and keep the hit on it.
                        if(offset>=-.001f && offset<=length+.001f && !entry.Clears(flight,time,offset))
                            hit=new(time,face.A+axis*Math.Clamp(offset,0,length)+normal*face.Radius,normal,
                                reach-V.Dot(to-face.A,normal),face.Material);
                    }
                }
                // Quadratic line vs end cap. Ignore the interior half of the
                // cap so a parallel slide cannot snag on a segment seam.
                for(int end=0;end<2;end++)
                {
                    var p=end==0?face.A:face.B;
                    V initial=from-p;
                    float b=V.Dot(initial,delta);
                    if(b>=0) continue;
                    float disc=b*b-speed2*(initial.LengthSquared()-reach*reach);
                    if(disc<=0) continue;
                    float t=Math.Max(0,(-b-MathF.Sqrt(disc))/speed2);
                    if(t>1 || t>=hit.Time || entry.Clears(flight,t,end*length)) continue;
                    V arm=initial+t*delta;
                    if(V.Dot(arm,axis)*(end==0?1:-1)>0 || arm.LengthSquared()<1e-10f) continue;
                    V n=V.Normalize(arm);
                    hit=new(t,p+n*face.Radius,n,reach-V.Dot(to-p,n),face.Material);
                }
            }
        }
        return hit.Material!=BarrierMaterial.Open;
    }
}

public sealed partial class HotLap
{
    public BarrierImpact LastBarrierHit { get; private set; }

    internal bool DebrisContact(V previous,V next,float radius,out V normal,out V corrected)
    {
        bool struck=_map.Barriers.Sweep(previous,next,radius,out var hit,_layout.Road[_road.Index].Deck);
        normal=hit.Normal;
        corrected=next+normal*(hit.Depth+.005f);
        return struck;
    }

    private V _beforeHeading;
    private (float lift,float pitch,float roll) _beforeFlight;
    float _barStep,_barStall,_barGap;

    void BeforeJumpStep(float dt)
    {
        _beforeFlight=(Lift,FlightPitch,FlightRoll);
        _barStep=dt;
        // A small rebound between successive contacts is still one stall.
        // Approach time, driving away and manual manoeuvres never count.
        if(!AutoDrive || Speed>1 || Math.Abs(SideSpeed)>1 || _barGap>.25f) _barGap=_barStall=0;
        if(_barStall>0) { _barStall+=dt; _barGap+=dt; }
    }

    float RollingRadius(int i)=>Vehicle.TyreRadius(_class)*(Wheel(i) switch
    {
        WheelDamage.Punctured=>.89f,
        WheelDamage.Torn or WheelDamage.Cracked=>.713f,
        _=>1f
    });

    // Centreline capsules cover the body, while smaller patches at the four
    // wheel corners catch a glancing strike that misses the centreline.
    private bool BodyContact(V previous,out BarrierContact contact)
    {
        float axle=_car.Wheelbase*.5f, width=_car.HalfWidth;
        var best=new BarrierContact(float.PositiveInfinity,default,default,0,BarrierMaterial.Open);
        foreach(var bar in _layout.JumpBars)
        {
            V extent=new(bar.HalfWidth+axle+width+1);
            if(V.Clamp(bar.Center,V.Min(previous,Position)-extent,V.Max(previous,Position)+extent)==bar.Center)
                SweepJumpBar(previous,bar,ref best);
        }
        if(!_map.Barriers.HasNear(previous,Position,axle+width+.5f))
        {
            contact=best;
            return best.Material!=BarrierMaterial.Open;
        }
        int deck=_layout.Road[_road.Index].Deck;
        // The lowest hanging tyre is the conservative clearance plane. Compare
        // its interpolated world height at each sweep hit, including end caps.
        V? flight=null;
        if(_car.TyreWidth>0 && Lift>0)
        {
            float reach=Suspension.Droop+axle*Math.Abs(MathF.Sin(FlightPitch))+
                _car.HalfTrack*Math.Abs(MathF.Sin(FlightRoll));
            flight=_flightHeight-new V(reach);
        }
        void Check(float x,float y,float radius)
        {
            V from=previous+_beforeHeading*x+SurfaceMap.Right(_beforeHeading)*y;
            V to=Position+Forward*x+SurfaceMap.Right(Forward)*y;
            if(_map.Barriers.Sweep(from,to,radius,out var hit,deck,flight) && hit.Time<best.Time)
                best=hit;
        }
        Check(0,0,width);
        float shell=_car.TyreWidth>0?Vehicle.HalfLengthFor(_class)-width:axle-.25f;
        float shoulder=_car.TyreWidth>0?.5f*_car.TyreWidth:.27f;
        for(int end=-1;end<=1;end+=2)
        {
            Check(end*shell,0,width);
            Check(end*axle,width-shoulder,shoulder);
            Check(end*axle,shoulder-width,shoulder);
        }
        _map.Barriers.SweepFlanks(previous,Position,_beforeHeading,Forward,shell,width,ref best,deck,flight);
        contact=best;
        return best.Material!=BarrierMaterial.Open;
    }

    // Match the supported axle pose used by PlaceDriverCar. Suspension travel
    // moves the chassis relative to the hubs, not the tyres below the road.
    void JumpHubs(Span<V3> hubs,V p,V forward,(float lift,float pitch,float roll) flight)
    {
        var (lift,pitch,roll)=flight;
        V right=SurfaceMap.Right(forward);
        float Height(V point)=>FloorHeight(SurfaceMap.Project(_layout.Road,point,_road.Index));
        float centre=Height(p)+lift;
        bool truck=_car.TyreWidth>0;
        float axle=.5f*_car.Wheelbase, track=_car.HalfTrack;
        float free=truck?Math.Clamp(lift/.35f,0,1):lift>0?1:0;
        if(free<1)
        {
            free=free*free*(3-2*free);
            float length=truck?axle:1.6f, width=truck?track:1;
            float front=Height(p+forward*length), rear=Height(p-forward*length);
            float bank=Height(p+right*width)-Height(p-right*width);
            pitch=float.Lerp(MathF.Atan2(front-rear,2*length),pitch,free);
            roll=float.Lerp(MathF.Atan2(bank,2*width),roll,free);
            if(truck) centre+=Math.Max(0,(front+rear)*.5f-(centre-lift))*(1-free);
        }
        var (sp,cp)=MathF.SinCos(pitch);
        var (sr,cr)=MathF.SinCos(roll);
        for(int i=0;i<4;i++)
        {
            float radius=RollingRadius(i);
            float x=i%2==0?-track:track, z=i<2?axle:-axle;
            float up=x*sr+radius*cr;
            hubs[i]=new(p+forward*(z*cp-up*sp)+right*(x*cr-radius*sr),centre+up*cp+z*sp);
        }
    }

    void SweepJumpBar(V previous,JumpBar bar,ref BarrierContact best)
    {
        Span<V3> from=stackalloc V3[4], to=stackalloc V3[4];
        JumpHubs(from,previous,_beforeHeading,_beforeFlight);
        JumpHubs(to,Position,Forward,(Lift,FlightPitch,FlightRoll));
        V side=SurfaceMap.Right(bar.Forward);
        V slope=new(1,bar.Grade);
        V tangent=V.Normalize(slope);
        float width=bar.HalfWidth+(_car.HalfWidth-_car.HalfTrack);
        float top=bar.BaseHeight+bar.Height;
        int first=-1;
        for(int i=0;i<4;i++)
        {
            if(Wheel(i) is WheelDamage.Detached or WheelDamage.Hanging) continue;
            float radius=RollingRadius(i);
            V a=new V(from[i].X,from[i].Y)-bar.Center,b=new V(to[i].X,to[i].Y)-bar.Center;
            float across=V.Dot(a,side), end=V.Dot(b,side);
            if(Math.Min(across,end)>width || Math.Max(across,end)<-width) continue;
            float start=0, finish=1;
            if(across!=end)
            {
                float t0=(-width-across)/(end-across), t1=(width-across)/(end-across);
                start=Math.Max(0,Math.Min(t0,t1));
                finish=Math.Min(1,Math.Max(t0,t1));
            }
            V initial=new(V.Dot(a,bar.Forward),from[i].Z-top);
            V delta=new V(V.Dot(b,bar.Forward),to[i].Z-top)-initial;
            float time=BarContactTime(initial,delta,bar.Grade,radius,start,finish);
            // A sideways slide can enter through the end while already
            // overlapping the longitudinal section of the bar.
            float Along(V p)=>Math.Clamp(V.Dot(p,slope)/slope.LengthSquared(),-JumpBar.HalfDepth,JumpBar.HalfDepth);
            V entry=initial+delta*start;
            bool endHit=Math.Abs(across)>=width && across*(end-across)<0 &&
                V.DistanceSquared(entry,slope*Along(entry))<radius*radius;
            if(endHit) time=start;
            if(!float.IsFinite(time)) continue;
            V centre=initial+delta*time;
            float x=Along(centre);
            float y=Math.Clamp(float.Lerp(across,end,time),-bar.HalfWidth,bar.HalfWidth);
            V point=bar.Center+bar.Forward*x+side*y;
            V normal=endHit?Math.Sign(across)*side:delta.X>0?-bar.Forward:bar.Forward;
            V arm=centre-slope*x;
            V outward=arm.LengthSquared()>1e-10f?V.Normalize(arm):V.UnitY;
            float approach=endHit?Math.Abs(end-across):-V.Dot(delta,outward);
            if(approach<=0) continue;
            // A loaded wheel is held by the road. In flight, project the
            // correction and impulse onto the round edge, allowing a skim.
            V edge=V.UnitX;
            float depth=(endHit?approach:Math.Abs(delta.X))*(1-time);
            // Below the takeoff speed let gravity settle a stalled car.
            // Repeated lift corrections can otherwise hold it over the bar.
            if(!endHit && Speed>=4 && (Lift>0 || _beforeFlight.lift>0))
            {
                edge=new(Math.Max(0,-Math.Sign(delta.X)*V.Dot(outward,tangent)),
                    Math.Max(0,V.Dot(outward,new V(-tangent.Y,tangent.X))));
                depth=approach*(1-time)+Math.Max(0,radius-arm.Length());
            }
            // Share a simultaneous axle strike across both contact points.
            // Allow one millimetre for float precision on large layouts.
            if(first==(i^1) && V.Dot(normal,best.Normal)>.999f &&
                Math.Abs(time-best.Time)*delta.Length()<.001f)
                point=.5f*(best.Point+point);
            else if(time>=best.Time) continue;
            first=i;
            float rate=_barStep>0?1/_barStep:0;
            best=new(time,point,normal,depth,BarrierMaterial.Modular)
            {
                Edge=edge,EdgeSpeed=approach*rate,
                // Cap the kick relative to the grade below the tyre.
                RiseLimit=bar.Grade*delta.X*rate+MathF.Sqrt(2*Gravity*bar.Height)
            };
        }
    }

    // In a vertical section the sloping top is a finite segment. Sweep the
    // round tyre against its face and both edges, including a touchdown in
    // the middle of the tick when both sampled positions can be clear.
    static float BarContactTime(V p,V delta,float grade,float radius,float start,float finish)
    {
        V edge=new(JumpBar.HalfDepth,JumpBar.HalfDepth*grade);
        V up=V.Normalize(new V(-grade,1));
        float best=float.PositiveInfinity, rate=V.Dot(delta,up);
        if(rate<0)
        {
            float time=Math.Max(start,(radius-V.Dot(p,up))/rate);
            if(time<=finish && Math.Abs(V.Dot(p+time*delta,edge))<=edge.LengthSquared()) best=time;
        }
        float speed2=delta.LengthSquared();
        if(speed2<1e-12f) return best;
        for(int sign=-1;sign<=1;sign+=2)
        {
            V arm=p-edge*sign;
            float b=V.Dot(arm,delta);
            if(b+start*speed2>=0) continue;
            float disc=b*b-speed2*(arm.LengthSquared()-radius*radius);
            if(disc<0) continue;
            float time=Math.Max(start,(-b-MathF.Sqrt(disc))/speed2);
            if(time<=finish && time<best) best=time;
        }
        return best;
    }
}

using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public readonly record struct BarrierImpact(V Point,V Normal,BarrierMaterial Material,V Incoming,V Outgoing,
    float ClosingSpeed,float Compression,int Corner,float Yaw)
{
    // Wheel release uses pre-contact angular velocity. Yaw is the rebound.
    public float IncomingYaw { get; init; }
    internal V PointVelocity(V offset)=>Incoming+IncomingYaw*SurfaceMap.Right(offset);
}

internal readonly record struct BarrierContact(float Time,V Point,V Normal,float Depth,BarrierMaterial Material);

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

    // Centreline capsules cover the body, while smaller patches at the four
    // wheel corners catch a glancing strike that misses the centreline.
    private V _beforeHeading;
    private bool BodyContact(V previous,out BarrierContact contact)
    {
        float axle=_car.Wheelbase*.5f, width=_car.HalfWidth;
        if(!_map.Barriers.HasNear(previous,Position,axle+width+.5f))
        {
            contact=new(float.PositiveInfinity,default,default,0,BarrierMaterial.Open);
            return false;
        }
        var best=new BarrierContact(float.PositiveInfinity,default,default,0,BarrierMaterial.Open);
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
}

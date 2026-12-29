using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class CircuitWorld
{
    // Use the CPU geometry uploaded for this layout. No rendering readback,
    // extra scene nodes or per-frame allocations. Retain horizontal surfaces
    // above terrain, including the underside of an unbanked bridge.
    const int SightTile=32;
    readonly Dictionary<(int,int),int> sightTiles=new();
    readonly List<(int Quad,int Next)> sightFaces=new();
    Batch? sightBatch;
    int sightRevision;
    internal ulong SightBuildTime {get; private set;}
    static int SightCell(float n)=>(int)MathF.Floor(n/SightTile);
    internal void PrepareSight()
    {
        if(sightBatch==_batch && sightRevision==_batch.Revision) return;
        ulong start=Time.GetTicksUsec();
        sightBatch=_batch;
        sightRevision=_batch.Revision;
        sightTiles.Clear();
        sightFaces.Clear();
        var points=_batch.SightGeometry;
        for(int i=0;i<points.Length;i+=4)
        {
            var a=points[i];var b=points[i+1];var c=points[i+2];var d=points[i+3];
            var lo=a.Min(b).Min(c).Min(d);
            var hi=a.Max(b).Max(c).Max(d);
            if(hi.X-lo.X+hi.Z-lo.Z<.55f) continue;
            if(hi.Y-lo.Y<.55f)
            {
                var middle=(lo+hi)*.5f;
                if(middle.Y<_terrain.Ground(new(middle.X,middle.Z),out _)+.45f) continue;
            }
            for(int z=SightCell(lo.Z);z<=SightCell(hi.Z);z++)
            for(int x=SightCell(lo.X);x<=SightCell(hi.X);x++)
            {
                sightTiles.TryGetValue((x,z),out int prev);
                sightFaces.Add((i,prev));
                sightTiles[(x,z)]=sightFaces.Count;
            }
        }
        SightBuildTime=Time.GetTicksUsec()-start;
    }

    // Test the near plane as well as the centre ray. A camera inside a
    // girder can otherwise see out through the wrong face of the deck.
    internal bool ClearLens(Vector3 eye,float clearance=.4f)
    {
        var vertical=Vector3.Up*clearance;
        return eye.Y>=HeightAt(new(eye.X,eye.Z))+clearance && InSight(eye-vertical,eye+vertical);
    }

    static bool Intercepts(Vector3 origin,Vector3 path,Vector3 a,Vector3 b,Vector3 c)
    {
        Vector3 u=b-a,v=c-a;
        Vector3 p=path.Cross(v);
        float det=u.Dot(p);
        if(Math.Abs(det)<.00001f) return false;
        Vector3 d=origin-a;
        float x=d.Dot(p)/det;
        if(x<0 || x>1) return false;
        Vector3 q=d.Cross(u);
        float y=path.Dot(q)/det;
        if(y<0 || x+y>1) return false;
        float t=v.Dot(q)/det;
        return t>.001f && t<.999f;
    }

    internal bool InSight(Vector3 from,Vector3 to)
    {
        PrepareSight();
        Vector3 path=to-from;
        var points=_batch.SightGeometry;
        int x=SightCell(from.X),z=SightCell(from.Z),xe=SightCell(to.X),ze=SightCell(to.Z);
        int sx=Math.Sign(path.X),sz=Math.Sign(path.Z);
        float rx=sx==0?float.PositiveInfinity:Math.Abs(SightTile/path.X);
        float rz=sz==0?float.PositiveInfinity:Math.Abs(SightTile/path.Z);
        float tx=sx==0?float.PositiveInfinity:((sx>0?x+1:x)*SightTile-from.X)/path.X;
        float tz=sz==0?float.PositiveInfinity:((sz>0?z+1:z)*SightTile-from.Z)/path.Z;
        // Step across tile boundaries in ray order so a narrow wall at
        // a tile corner cannot fall between two fixed-distance samples.
        for(;;)
        {
            sightTiles.TryGetValue((x,z),out int entry);
            while(entry!=0)
            {
                var (i,next)=sightFaces[entry-1]; entry=next;
                if(Intercepts(from,path,points[i],points[i+1],points[i+2]) ||
                    Intercepts(from,path,points[i],points[i+2],points[i+3])) return false;
            }
            if(x==xe && z==ze) break;
            if(z==ze || x!=xe && tx<tz) {x+=sx;tx+=rx;} else {z+=sz;tz+=rz;}
        }
        if(_convention is { Visible:true } hall)
        {
            var local=hall.Transform.AffineInverse();
            if(new Aabb(-114,0,-10,228,14,20).IntersectsSegment(local*from,local*to)) return false;
        }
        // The compound's offset tower is taller than the trackside wall.
        foreach(var local in BayInverses)
            if(new Aabb(-3.4f,0,-1.3f,7,4.35f,2.5f).IntersectsSegment(local*from,local*to)) return false;
        // Parked aircraft use instanced meshes outside the batch. Test a
        // conservative fuselage and wing volume in each aircraft's local axes.
        foreach(var plane in _aircraftSpots)
            if(PlaneBetween(from,to,plane,1)) return false;
        foreach(var plane in _regionalSpots)
            if(PlaneBetween(from,to,plane,.52f)) return false;
        return true;
    }

    static bool PlaneBetween(Vector3 a,Vector3 b,Transform3D plane,float scale)
    {
        if((plane.Origin-a).LengthSquared()>b.DistanceSquaredTo(a)*2+3200) return false;
        var local=plane.AffineInverse();
        a=(local*a)/scale;
        b=(local*b)/scale;
        return new Aabb(-4,0,-33,8,11,66).IntersectsSegment(a,b)
            || new Aabb(-30,2,-6,60,6,12).IntersectsSegment(a,b);
    }
}

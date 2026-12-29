using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Nearby road and pit samples, indexed to keep scenery off the pavement when bends are close.</summary>
public sealed partial class ClearanceMap
{
    private const float Tile = 32;
    private readonly Dictionary<(int,int),int> _tiles = new();
    private record struct Probe(V Position, float Radius, int Next, bool Elevated);
    private Probe[] _probes = [];
    private int _count;
    private float _maxRadius;
    public bool Street {get; private set;}
    public float WallGap => Street ? 6f : 8;
    private float _halfWidth;
    private float HalfWidth(int index)=>alignment[index].Width>0 ? alignment[index].Width*.5f : _halfWidth;
    internal readonly List<(V Centre,V Span,V Depth)> Grandstands=[];

    public void Build(Layout layout, float halfWidth, bool forest = false, bool street = false)
    {
        Street=street || layout.VenueId==Antwerp.Id;
        _tiles.Clear();
        Grandstands.Clear();
        _count = 0;
        int n = layout.Road.Length + layout.Pit.Length;
        if (_probes.Length < n) _probes = new Probe[n + n/4];
        // Samples are at most two metres apart. The margin covers the gaps and a shoulder.
        _maxRadius = Math.Max(halfWidth,4)+2;
        Add(layout.Road,halfWidth+2);
        Add(layout.Pit,6);
        _halfWidth = halfWidth;
        PlanProtection(layout,forest);
    }

    private static V Tangent(Sample[] road, float d, bool closed)
    {
        if (closed && d < 0) d += road[^1].Distance;
        if (closed && d > road[^1].Distance) d -= road[^1].Distance;
        int lo = 0, hi = road.Length - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (road[mid].Distance <= d) lo = mid;
            else hi = mid;
        }
        float t = Math.Clamp((d-road[lo].Distance)/Math.Max(.001f,road[hi].Distance-road[lo].Distance),0,1);
        return V.Lerp(road[lo].Tangent,road[hi].Tangent,t);
    }

    public (float start, float stop) Gravel(int index, int side)
        => GravelProfile(Edge(index,side).Strength,HalfWidth(index));

    private static (float start,float stop) GravelProfile(float strength,float halfWidth)
    {
        if (strength <= .001f) return (0,0);
        float start = halfWidth+4.5f;
        return (start+3*strength,start+21*strength);
    }

    private void Add(Sample[] samples, float radius)
    {
        for (int i = 0; i < samples.Length; ++i)
        {
            V p = samples[i].Position;
            var key = (Cell(p.X),Cell(p.Y));
            _tiles.TryGetValue(key,out int head);
            float local=samples[i].Width>0 ? samples[i].Width*.5f+2 : radius;
            _maxRadius=Math.Max(_maxRadius,local);
            _probes[_count] = new Probe(p,local,head,samples[i].OnBridge);
            _tiles[key] = ++_count;
        }
    }

    private static int Cell(float p) => (int)MathF.Floor(p/Tile);

    /// <summary>Distance to a second stretch of pavement along the outward normal.</summary>
    private float Limit(Sample sample, int side, float halfWidth, float reach,bool below=false)
    {
        var normal = new V(-sample.Tangent.Y,sample.Tangent.X)*side;
        V a = sample.Position + normal*halfWidth;
        V b = sample.Position + normal*(reach*2);
        V min = V.Min(a,b) - new V(_maxRadius);
        V max = V.Max(a,b) + new V(_maxRadius);
        int right = Cell(max.X), bottom = Cell(max.Y);
        for (int y = Cell(min.Y); y <= bottom; ++y)
        for (int x = Cell(min.X); x <= right; ++x)
        {
            _tiles.TryGetValue((x,y),out int id);
            while (id != 0)
            {
                var probe = _probes[id-1];
                id = probe.Next;
                if(below && probe.Elevated) continue;
                V delta = probe.Position - sample.Position;
                float along = V.Dot(delta,normal);
                if (along <= halfWidth || along > reach*2+1) continue;
                float cross = V.Dot(delta,sample.Tangent);
                float disc = probe.Radius*probe.Radius - cross*cross;
                // Neighbouring runoff can reach the ray on an oblique bend
                // even if the neighbouring road itself does not intersect it.
                float bisector = (along*along + cross*cross)/(2*along) - .75f;
                reach = Math.Min(reach,bisector);
                if(disc>0) reach=Math.Min(reach,along-MathF.Sqrt(disc));
                if (reach <= halfWidth) return halfWidth;
            }
        }
        return reach;
    }

    /// <summary>Test the footprint of an oriented building against nearby pavement discs.</summary>
    public bool Fits(V p, V axis, float length, float width)
    {
        V normal = new(-axis.Y,axis.X);
        V extent = V.Abs(axis)*(length/2) + V.Abs(normal)*(width/2) + new V(_maxRadius);
        int right = Cell(p.X+extent.X), bottom = Cell(p.Y+extent.Y);
        for (int y = Cell(p.Y-extent.Y); y <= bottom; ++y)
        for (int x = Cell(p.X-extent.X); x <= right; ++x)
        {
            _tiles.TryGetValue((x,y),out int id);
            while (id != 0)
            {
                var probe = _probes[id-1];
                id = probe.Next;
                V delta = probe.Position - p;
                float dx = Math.Max(0,MathF.Abs(V.Dot(delta,axis))-length/2);
                float dy = Math.Max(0,MathF.Abs(V.Dot(delta,normal))-width/2);
                if (dx*dx + dy*dy < probe.Radius*probe.Radius) return false;
            }
        }
        return true;
    }
}

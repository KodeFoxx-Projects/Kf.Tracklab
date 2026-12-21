using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Nearby road and pit samples, indexed to keep scenery off the pavement when bends are close.</summary>
public sealed class ClearanceMap
{
    private const float Tile = 32;
    private readonly Dictionary<(int,int),int> _tiles = new();
    private record struct Probe(V Position, float Radius, int Next);
    private Probe[] _probes = [];
    private int _count;
    private float _maxRadius;
    private float[] _strength = [];
    private byte[] _rails = [];
    private bool _forest;
    public bool Street {get; private set;}
    public float WallGap => Street ? 6f : 8;
    private float _halfWidth;

    public void Build(Layout layout, float halfWidth, bool forest = false, bool street = false)
    {
        Street=street;
        _forest = forest || street;
        _tiles.Clear();
        _count = 0;
        int n = layout.Road.Length + layout.Pit.Length;
        if (_probes.Length < n) _probes = new Probe[n + n/4];
        // Samples are at most two metres apart. The margin covers the gaps and a shoulder.
        _maxRadius = Math.Max(halfWidth,4)+2;
        Add(layout.Road,halfWidth+2);
        Add(layout.Pit,6);
        _halfWidth = halfWidth;
        var road = layout.Road;
        if (road.Length < 2) return;
        if (_strength.Length < road.Length) _strength = new float[road.Length+road.Length/4];
        bool closed = road[0].Position == road[^1].Position;
        float reach = Math.Min(34,layout.Length*.16f);
        for (int i = 0; i < road.Length; ++i)
        {
            if(Street) { _strength[i]=0; continue; }
            float d = road[i].Distance;
            V a = Tangent(road,d-reach,closed), b = Tangent(road,d+reach,closed);
            float delta = MathF.Atan2(a.Y*b.X-a.X*b.Y,V.Dot(a,b))*1.12f;
            int side = Math.Sign(delta);
            float strength = Math.Min(MathF.Abs(delta),1);
            if (strength > .001f)
            {
                // Leave three extra metres for the tyre wall at the outside of the gravel.
                float clearance = Limit(road[i],side,halfWidth,halfWidth+7.5f+21*strength);
                strength = Math.Clamp((clearance-halfWidth-7.5f)/21,0,strength);
            }
            _strength[i] = side * strength;
        }
        if (_forest) BuildRails(layout);
    }

    private void BuildRails(Layout layout)
    {
        var pit = layout.Pit;
        var road = layout.Road;
        if (_rails.Length < road.Length) _rails = new byte[road.Length+road.Length/4];
        for (int i=0; i<road.Length; ++i)
        {
            var sample = road[i];
            _rails[i] = 0;
            bool inPit=false;
            if (pit.Length > 1)
            {
                V fromStart = sample.Position-pit[0].Position;
                V dir = pit[0].Tangent;
                float d = V.Dot(fromStart,dir);
                if (d >= -20 && d <= pit[^1].Distance+20 && Math.Abs(fromStart.X*dir.Y-fromStart.Y*dir.X)<40)
                    inPit=true;
            }
            V right = new(-sample.Tangent.Y,sample.Tangent.X);
            for (int side=-1; side<=1; side+=2)
            {
                if (inPit && (!Street || side==layout.PitSide)) continue;
                if (_strength[i]*side > .001f) continue;
                V p = sample.Position + right*side*(_halfWidth+WallGap);
                if (Fits(p,sample.Tangent,2,Street?3.5f:11)) _rails[i] |= (byte)(side > 0 ? 1 : 2);
            }
        }
    }

    public bool Guardrail(int index, int side) => _forest
        && (_rails[index] & _rails[index+1] & (side > 0 ? 1 : 2)) != 0;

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
    {
        float strength = _strength[index]*side;
        if (strength <= .001f) return (0,0);
        float start = _halfWidth+4.5f;
        return (start+3*strength,start+21*strength);
    }

    private void Add(Sample[] samples, float radius)
    {
        for (int i = 0; i < samples.Length; ++i)
        {
            V p = samples[i].Position;
            var key = (Cell(p.X),Cell(p.Y));
            _tiles.TryGetValue(key,out int head);
            _probes[_count] = new Probe(p,radius,head);
            _tiles[key] = ++_count;
        }
    }

    private static int Cell(float p) => (int)MathF.Floor(p/Tile);

    /// <summary>Distance to a second stretch of pavement along the outward normal.</summary>
    private float Limit(Sample sample, int side, float halfWidth, float reach)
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
                V delta = probe.Position - sample.Position;
                float along = V.Dot(delta,normal);
                if (along <= halfWidth || along > reach*2+1) continue;
                float cross = V.Dot(delta,sample.Tangent);
                float disc = probe.Radius*probe.Radius - cross*cross;
                if (disc <= 0) continue;
                // Split space between opposing beds at the bisector of their centrelines.
                float bisector = (along*along + cross*cross)/(2*along) - .55f;
                reach = Math.Min(reach,Math.Min(bisector,along-MathF.Sqrt(disc)));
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

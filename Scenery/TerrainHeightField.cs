using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>
/// A coarse inverse-distance landscape is constrained by a finer projection of the two
/// road profiles. The same triangulation grounds vegetation and supplies off-track heights.
/// Heights are relative to the project datum before applying surface thickness.
/// </summary>
internal sealed class TerrainHeightField
{
    private const int BaseStride = 10;
    private Mesh? _lawnShape;
    private readonly MeshInstance3D _lawn = new() { Name = "Grass" };
    private V _origin;
    private float _step, _datum, _half;
    private int _cols, _rows;
    private bool _flat;
    private Layout _layout = null!;
    private float[] _base = [], _dist = [], _near = [], _sum = [], _weight = [];
    private float[] _bankBlend = [];
    private int[] _nearest = [], _indices = [];
    private Vector3[] _points = [];
    private Vector2[] _types = [];
    private Color[] _colors = [];
    private static readonly Color Green = new("658e61");

    public void Attach(Node parent, Material material)
    {
        _lawn.MaterialOverride = material;
        _lawn.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(_lawn);
    }

    public void Build(Circuit c, Layout l, bool fast, ClearanceMap clearance)
    {
        _shoulders.Clear();
        _links.Clear();
        _layout = l;
        _half = c.Width*.5f;
        V lo = default, hi = default;
        float min = 0, max = 0;
        if (l.Road.Length > 0)
        {
            lo = hi = l.Road[0].Position;
            min = max = l.Road[0].Height;
            foreach (var sample in l.Road)
            {
                lo = V.Min(lo,sample.Position);
                hi = V.Max(hi,sample.Position);
                _half=Math.Max(_half,sample.Width*.5f);
                float rise=Math.Abs(CircuitWorld.BankGrade(sample))*sample.Width*.5f;
                min = Math.Min(min,sample.Height-rise);
                max = Math.Max(max,sample.Height+rise);
            }
        }
        else if (c.Points.Count > 0) min = max = c.Points[0].Elevation;

        bool authored=c.Land!=null || c.Sculpt is {Count:>0} || c.Points.Exists(k=>k.WaterBridge);
        if(authored)
        {
            lo=V.Min(lo,new(-600)); hi=V.Max(hi,new(600));
            if(DecorationField.Bounds(c) is {} bounds)
            {
                lo=V.Min(lo,bounds.Low); hi=V.Max(hi,bounds.High);
            }
            if(c.Props!=null) foreach(var prop in c.Props)
            {
                if(!prop.Valid() || !PropPlacement.IsWater(prop.Kind)) continue;
                var (w,d)=PropPlacement.Size(prop);
                float r=.5f*MathF.Sqrt(w*w+d*d)+96;
                V centre=new(prop.X,prop.Y);
                lo=V.Min(lo,centre-new V(r)); hi=V.Max(hi,centre+new V(r));
            }
            if(c.Sculpt!=null) foreach(var edit in c.Sculpt)
            {
                V centre=new(edit.X,edit.Y);
                lo=V.Min(lo,centre-new V(edit.Radius)); hi=V.Max(hi,centre+new V(edit.Radius));
            }
        }
        float datum = c.Land!=null?0:(min+max)*.5f;
        if (!authored && _flat && min==max && datum==_datum) return;
        _datum = datum;
        _flat = !authored && min == max;
        if (_flat)
        {
            Allocate(2,2);
            for (int i=0;i<4;i++)
            {
                _points[i]=new Vector3((i%2*2-1)*32000,_datum-.5f,(i/2*2-1)*32000);
                _colors[i]=Green;
            }
        }
        else
        {
            V size = hi-lo;
            float radius = Math.Max(size.X,size.Y);
            _step = Math.Max(fast ? 10f : 5f, MathF.Ceiling(radius/(fast ? 192 : 400)));
            // Quantise grid sizes to reuse buffers across adjacent pointer positions.
            int pad = fast ? 16 : 38;
            _origin = lo - new V(pad*_step);
            if(authored) _origin=new(MathF.Floor(_origin.X/_step)*_step,MathF.Floor(_origin.Y/_step)*_step);
            int Count(float extent) => ((int)MathF.Ceiling(extent/_step) + pad*2 + 15)/16*16 + 1;
            Allocate(Count(size.X),Count(size.Y));
            if (_first.Length < _points.Length) _first = new int[_points.Length];
            else Array.Clear(_first,0,_points.Length);
            if(c.Land==null) ShapeLandscape(l.Road);
            if(authored) ShapeLand(c);
            Array.Fill(_dist,float.MaxValue);
            Array.Clear(_sum);
            Array.Clear(_weight);
            Project(l.Road,false,fast);
            Project(l.Pit,true,fast);
            Conform(pad,clearance,authored,authored && c.Props!=null && c.Props.Exists(p=>p.Valid() && PropPlacement.IsWater(p.Kind)));
            CutPavement(l.Road,false,clearance);
            CutPavement(l.Pit,true,clearance);
        }
        Upload();
    }

    private void Allocate(int columns, int rows)
    {
        if (_cols == columns && _rows == rows) return;
        _cols = columns;
        _rows = rows;
        int n = columns*rows;
        _points = new Vector3[n];
        _types = new Vector2[n];
        Array.Fill(_types,new Vector2(2,0));
        _colors = new Color[n];
        _dist = new float[n];
        _near = new float[n];
        _sum = new float[n];
        _weight = new float[n];
        _nearest = new int[n];
        _base = new float[(columns/BaseStride+2)*(rows/BaseStride+2)];
        _indices = new int[(columns-1)*(rows-1)*6];
        int offset=0;
        for (int y=0;y<rows-1;y++)
        for (int x=0;x<columns-1;x++)
        {
            int k = y*columns+x;
            _indices[offset++] = k;
            _indices[offset++] = k+columns;
            _indices[offset++] = k+1;
            _indices[offset++] = k+1;
            _indices[offset++] = k+columns;
            _indices[offset++] = k+columns+1;
        }
    }

    // Sample the seed at fixed world positions even before a road exists.
    // Stamp only the grid cells touched by each brush, in authoring order.
    private void ShapeLand(Circuit c)
    {
        for(int i=0;i<_points.Length;i++)
        {
            int x=i%_cols,y=i/_cols;
            V p=_origin+new V(x,y)*_step;
            _points[i]=new Vector3(p.X,c.Land?.Height(p)??RoadLandscape(x,y),p.Y);
        }
        if(c.Sculpt!=null) foreach(var edit in c.Sculpt)
        {
            int x0=Math.Max(0,(int)((edit.X-edit.Radius-_origin.X)/_step));
            int x1=Math.Min(_cols-1,(int)((edit.X+edit.Radius-_origin.X)/_step));
            int y0=Math.Max(0,(int)((edit.Y-edit.Radius-_origin.Y)/_step));
            int y1=Math.Min(_rows-1,(int)((edit.Y+edit.Radius-_origin.Y)/_step));
            for(int y=y0;y<=y1;y++)
            for(int x=x0;x<=x1;x++)
            {
                ref var v=ref _points[y*_cols+x];
                v.Y=edit.Apply(new(v.X,v.Z),v.Y);
            }
        }
        if(c.Props==null) return;
        bool hasWater=c.Props.Exists(p=>p.Valid() && PropPlacement.IsWater(p.Kind));
        if(!hasWater) return;
        if(_bankBlend.Length<_points.Length) _bankBlend=new float[_points.Length];
        Array.Fill(_bankBlend,1f,0,_points.Length);
        var lakeBasins=new List<(LandRecipe.Basin Basin,TrackProp Prop,float Radius)>();
        foreach(var prop in c.Props)
        {
            if(!prop.Valid() || !PropPlacement.IsWater(prop.Kind)) continue;
            var (width,length)=PropPlacement.Size(prop);
            lakeBasins.Add((new LandRecipe.Basin(c,prop),prop,.5f*MathF.Sqrt(width*width+length*length)+100));
        }
        foreach(var (lake,prop,radius) in lakeBasins)
        {
            int x0=Math.Max(0,(int)((prop.X-radius-_origin.X)/_step));
            int x1=Math.Min(_cols-1,(int)((prop.X+radius-_origin.X)/_step));
            int y0=Math.Max(0,(int)((prop.Y-radius-_origin.Y)/_step));
            int y1=Math.Min(_rows-1,(int)((prop.Y+radius-_origin.Y)/_step));
            for(int y=y0;y<=y1;y++)
            for(int x=x0;x<=x1;x++)
            {
                int i=y*_cols+x;
                ref var v=ref _points[i];
                V p=new(v.X,v.Z);
                float ratio=lake.ShoreRatio(p);
                float shaped=lake.Shape(p,v.Y);
                // Keep carved basins intact when another lake's outer skirt overlaps.
                if(ratio<=1f)
                {
                    v.Y=_bankBlend[i]==0f?Math.Min(v.Y,shaped):shaped;
                    _bankBlend[i]=0f;
                }
                else
                {
                    if(_bankBlend[i]>0f) v.Y=shaped;
                    // Never let nearby road projection tilt a lake bed or waterline.
                    if(ratio<1.18f)
                        _bankBlend[i]=Math.Min(_bankBlend[i],Mathf.SmoothStep(1.03f,1.18f,ratio));
                }
            }
        }
    }

    private void ShapeLandscape(Sample[] road)
    {
        int columns = _cols/BaseStride+2;
        int stride = Math.Max(20,road.Length/220);
        for (int i=0; i<_base.Length; ++i)
        {
            var p = _origin + new V(i%columns,i/columns)*(_step*BaseStride);
            float weights = 0, total = 0;
            for (int k=0; k<road.Length; k+=stride)
            {
                if(road[k].OnBridge) continue;
                float w = 1000/(V.DistanceSquared(p,road[k].Position)+1200);
                weights += w*w;
                total += road[k].Height*w*w;
            }
            _base[i] = weights > 0 ? total/weights : _datum;
        }
    }

    private void Project(Sample[] path, bool pit, bool fast)
    {
        if (path.Length < 2) return;
        float radius = _half+62;
        int r = (int)MathF.Ceiling(radius/_step);
        int stride = fast ? 5 : 3;
        V axis = path[0].Tangent;
        for (int k=0;; k=Math.Min(k+stride,path.Length-1))
        {
            var s=path[k];
            // Only the lower road shapes the earth. The upper one is
            // supported by the deck, even in a coarse editor preview.
            if(s.OnBridge)
            {
                if(k==path.Length-1) break;
                continue;
            }
            V rel=s.Position-_origin;
            int column=(int)MathF.Round(rel.X/_step), row=(int)MathF.Round(rel.Y/_step);
            V slope = pit && !_layout.PitEntryDistance.HasValue ? axis*(s.Grade/Math.Max(.1f,V.Dot(axis,s.Tangent))) : s.Tangent*s.Grade+SurfaceMap.Right(s.Tangent)*CircuitWorld.BankGrade(s);
            int x0=Math.Max(0,column-r), x1=Math.Min(_cols-1,column+r);
            int y0=Math.Max(0,row-r), y1=Math.Min(_rows-1,row+r);
            for (int y=y0; y<=y1; ++y)
            {
                float dz=y*_step-rel.Y;
                int id = y*_cols+x0;
                for (int x=x0; x<=x1; ++x,++id)
                {
                    float dx=x*_step-rel.X;
                    float dist=dx*dx+dz*dz;
                    if (dist >= radius*radius) continue;
                    float h = s.Height + dx*slope.X + dz*slope.Y;
                    if (dist < _dist[id])
                    {
                        _dist[id]=dist;
                        _near[id]=h;
                        _nearest[id]=pit ? ~k : k;
                    }
                    float w=(radius*radius-dist)/(dist+120);
                    _sum[id] += s.Height*w*w;
                    _weight[id] += w*w;
                }
            }
            if (k==path.Length-1) break;
        }
    }

    // At sharp crests, linear interpolation of a coarse terrain triangle can cross
    // the much denser road. Lower only those triangles that penetrate the driveable
    // corridor, preserving the original hillside wherever there is already clearance.
    private void CutPavement(Sample[] path,bool pit,ClearanceMap clearance)
    {
        if (path.Length < 2) return;
        float spacing=Math.Min(_step*.55f,4);
        V axis=path[0].Tangent;
        for (int i=0; i<path.Length; ++i)
        {
            var sample=path[i];
            if(sample.OnBridge) continue;
            var normal=new V(-sample.Tangent.Y,sample.Tangent.X);
            float apron=sample.Width*.5f+4.5f;
            float left=pit ? 5 : Math.Max(apron,clearance.Gravel(i,-1).stop+2);
            float right=pit ? 5 : Math.Max(apron,clearance.Gravel(i,1).stop+2);
            bool leftBed=left>apron, rightBed=right>apron;
            // Keep the banks behind the lower guardrails, including at the
            // deck ends where the upper road pulls the hillside sharply up.
            if(sample.UnderBridge)
            {
                left=Math.Max(left,clearance.Edge(i,-1).Offset+1);
                right=Math.Max(right,clearance.Edge(i,1).Offset+1);
            }
            float grade=pit && !_layout.PitEntryDistance.HasValue ? sample.Grade*V.Dot(normal,axis)/Math.Max(.1f,V.Dot(sample.Tangent,axis)) : CircuitWorld.BankGrade(sample);
            bool steep=!pit && (leftBed || rightBed) && (Math.Abs(grade)>.04f || Math.Abs(sample.Grade)>.04f);
            int count=(int)MathF.Ceiling((left+right)/spacing);
            for (int k=0;k<=count;++k)
            {
                float d=(left+right)*k/count-left;
                V q=(sample.Position+normal*d-_origin)/_step;
                int x=(int)q.X, y=(int)q.Y, a=y*_cols+x;
                if (x<1 || y<1 || x>=_cols-2 || y>=_rows-2) continue;
                float u=q.X-x, v=q.Y-y;
                int b=a+1, c=a+_cols;
                if (u+v>1)
                {
                    a+=_cols+1;
                    (u,v)=(1-v,1-u);
                }
                // A coarse corner can pierce steep gravel between two cut
                // samples. Limit all three vertices over the bed, stopping
                // the crossfall just behind the protective wall.
                if(steep && (leftBed && d<=-apron || rightBed && d>=apron))
                {
                    void Trim(int j)
                    {
                        ref var p=ref _points[j];
                        var delta=new V(p.X,p.Z)-sample.Position;
                        float lateral=Math.Clamp(V.Dot(delta,normal),-left-2,right+2);
                        float ground=sample.Height+V.Dot(delta,sample.Tangent)*sample.Grade+lateral*grade;
                        p.Y=Math.Min(p.Y,ground-.43f);
                    }
                    Trim(a); Trim(b); Trim(c);
                }
                float height=_points[a].Y*(1-u-v)+_points[b].Y*u+_points[c].Y*v;
                float intrusion=height-(sample.Height+d*grade-.43f);
                if (intrusion<=0) continue;
                _points[a].Y-=intrusion;
                _points[b].Y-=intrusion;
                _points[c].Y-=intrusion;
            }
        }
    }

    private float RoadLandscape(int x,int y)
    {
        int columns = _cols/BaseStride+2;
        int k=(y/BaseStride)*columns + x/BaseStride;
        float u=(float)(x%BaseStride)/BaseStride, v=(float)(y%BaseStride)/BaseStride;
        float high=Mathf.Lerp(_base[k],_base[k+1],u);
        float low=Mathf.Lerp(_base[k+columns],_base[k+columns+1],u);
        return Mathf.Lerp(high,low,v);
    }

    private void Conform(int pad,ClearanceMap clearance,bool authored,bool waterDeck)
    {
        for (int y=0; y<_rows; ++y)
        for (int x=0; x<_cols; ++x)
        {
            int i=y*_cols+x;
            float h=authored?_points[i].Y:RoadLandscape(x,y);
            _types[i].Y=72;
            if (_weight[i]>0)
            {
                float d=MathF.Sqrt(_dist[i])-(_nearest[i]<0 ? _half : _layout.Road[_nearest[i]].Width*.5f);
                _types[i].Y=Math.Max(0,d);
                float blended=Mathf.Lerp(_sum[i]/_weight[i],h,Mathf.SmoothStep(30,60,d));
                h=Mathf.Lerp(_near[i],blended,Mathf.SmoothStep(13,44,d));
                // Keep terrain clear of the pavement and the near edge of gravel traps.
                if (d < Math.Max(26,_step*1.5f)) h=Math.Min(h,_near[i]);
                // The downhill apron follows the crossfall. Beyond it, ease the
                // slope into the surrounding field instead of extending a bank
                // all the way to the gravel clearance limit.
                int k=_nearest[i];
                if(k>=0 && d>8 && Math.Abs(_layout.Road[k].Banking)>2)
                {
                    var s=_layout.Road[k];
                    int side=Math.Sign(s.Banking);
                    float across=side*V.Dot(_origin+new V(x*_step,y*_step)-s.Position,SurfaceMap.Right(s.Tangent));
                    var face=clearance.Edge(k,side);
                    // Protect one full grid diagonal and the guardrail verge.
                    float beyond=across-s.Width*.5f-Math.Max(8,_step*1.42f);
                    if(beyond>0 && face.Strength<.35f)
                    {
                        // Ease the grade to zero. A wide downhill gravel bed
                        // still needs its original supporting plane.
                        float rise=Math.Abs(CircuitWorld.BankGrade(s))*beyond*beyond/(beyond+3);
                        float shelf=Mathf.Lerp(_near[i]+rise,blended,Mathf.SmoothStep(13,44,d));
                        float ease=Mathf.SmoothStep(2,8,Math.Abs(s.Banking));
                        h=Mathf.Lerp(h,shelf,ease*(1-Mathf.SmoothStep(0,.35f,face.Strength)));
                    }
                }
                if(waterDeck && _bankBlend[i]<1)
                    h=Mathf.Lerp(h,_points[i].Y,1-_bankBlend[i]);
            }
            int border=Math.Min(Math.Min(x,_cols-1-x),Math.Min(y,_rows-1-y));
            h=Mathf.Lerp(_datum,h,Mathf.SmoothStep(1,pad-4,border));
            float px=_origin.X+x*_step, pz=_origin.Y+y*_step;
            if (x==0) px-=32000;
            if (x==_cols-1) px+=32000;
            if (y==0) pz-=32000;
            if (y==_rows-1) pz+=32000;
            _points[i]=new Vector3(px,h-.5f,pz);
            float dx=x==0 ? 0 : h-.5f-_points[i-1].Y;
            float dz=y==0 ? 0 : h-.5f-_points[i-_cols].Y;
            float shade=Math.Clamp(1+(.54f*dx+.39f*dz)/_step,.68f,1.26f);
            _colors[i]=new Color(Green.R*shade, Green.G*shade, Green.B*shade);
        }
    }

    private void Upload()
    {
        var mesh = CircuitWorld.UploadMesh(_points,_colors,_types,_indices);
        var old = _lawnShape;
        _lawn.Mesh = _lawnShape = mesh;
        old?.Dispose();
    }

    public float Ground(V p, out V slope)
    {
        slope=default;
        if (_flat || _cols<3) return _datum;
        V q=(p-_origin)/_step;
        if (q.X<1 || q.Y<1 || q.X>=_cols-2 || q.Y>=_rows-2) return _datum;
        int x=(int)q.X, y=(int)q.Y, i=y*_cols+x;
        float u=q.X-x, v=q.Y-y;
        float a=_points[i].Y, b=_points[i+1].Y, c=_points[i+_cols].Y, d=_points[i+_cols+1].Y;
        if (u+v<=1)
        {
            slope=new V(b-a,c-a)/_step;
            return a+(b-a)*u+(c-a)*v+.5f;
        }
        slope=new V(d-c,d-b)/_step;
        return d+(c-d)*(1-u)+(b-d)*(1-v)+.5f;
    }

    // The low-resolution grass mesh can dip well below runoff when two
    // adjacent bends sit at different elevations. Index the two triangles
    // of each protected verge so wheels, camera and the belt agree there.
    private readonly List<(Vector3 A,Vector3 B,Vector3 C,Vector3 D)> _shoulders=new();
    private readonly List<(int Face,int Next)> _links=new();
    private int[] _first=[];

    public bool Shoulder(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        if(_flat || _cols<3) return false;
        int id=_shoulders.Count;
        _shoulders.Add((a,b,c,d));
        Vector3 min=a.Min(b).Min(c).Min(d), max=a.Max(b).Max(c).Max(d);
        V lo=(new V(min.X,min.Z)-_origin)/_step;
        V hi=(new V(max.X,max.Z)-_origin)/_step;
        for(int y=Math.Max(0,(int)lo.Y);y<=Math.Min(_rows-1,(int)hi.Y);y++)
        for(int x=Math.Max(0,(int)lo.X);x<=Math.Min(_cols-1,(int)hi.X);x++)
        {
            int bin=y*_cols+x;
            _links.Add((id,_first[bin]));
            _first[bin]=_links.Count;
        }
        return true;
    }

    private static bool OnTriangle(Vector3 a,Vector3 b,Vector3 c,V p,out float h)
    {
        var x=b-a;
        var y=c-a;
        p-=new V(a.X,a.Z);
        float det=x.X*y.Z-x.Z*y.X;
        h=0;
        if(Math.Abs(det)<1e-6f) return false;
        float u=(p.X*y.Z-p.Y*y.X)/det;
        float v=(p.Y*x.X-p.X*x.Z)/det;
        if(u<-.0002f || v<-.0002f || u+v>1.0002f) return false;
        h=a.Y+u*x.Y+v*y.Y;
        return true;
    }

    public float HeightAt(V p)
    {
        float h=Ground(p,out _);
        if (_flat || _cols<3) return h;
        V grid=(p-_origin)/_step;
        int x=(int)MathF.Round(grid.X), y=(int)MathF.Round(grid.Y);
        if (x<=0 || x>=_cols-1 || y<=0 || y>=_rows-1) return h;
        for(int link=_first[(int)grid.Y*_cols+(int)grid.X];link>0;)
        {
            var (id,next)=_links[link-1];
            var (a,b,c,d)=_shoulders[id];
            if(OnTriangle(a,b,c,p,out float height) || OnTriangle(a,c,d,p,out height)) return height;
            link=next;
        }
        int cell=y*_cols+x;
        if (_weight[cell]<=0) return h;
        int index=_nearest[cell];
        bool pit=index<0;
        if (pit) index=~index;
        var path=pit ? _layout.Pit : _layout.Road;
        float nearest=float.MaxValue, exact=h;
        bool closed=path[0].Position==path[^1].Position;
        int intervals=path.Length-1;
        int range=Math.Min(12,intervals);
        for (int k=index-range; k<=index+range; ++k)
        {
            int i=k;
            if (i<0 || i>=intervals)
            {
                if (!closed) continue;
                i=(i+intervals)%intervals;
            }
            var a=path[i];
            var b=path[i+1];
            if(a.OnBridge || b.OnBridge) continue;
            V axis=b.Position-a.Position, delta=p-a.Position;
            float t=Math.Clamp(V.Dot(axis,delta)/Math.Max(.000001f,axis.LengthSquared()),0,1);
            float distance=(delta-axis*t).LengthSquared();
            if (distance>=nearest) continue;
            nearest=distance;
            exact=Mathf.Lerp(a.Height,b.Height,t);
            bool ramp=pit && !_layout.PitEntryDistance.HasValue;
            if(!ramp && (a.Banking!=0 || b.Banking!=0))
                exact+=V.Dot(delta-axis*t,SurfaceMap.Right(V.Lerp(a.Tangent,b.Tangent,t)))*
                    Mathf.Lerp(CircuitWorld.BankGrade(a),CircuitWorld.BankGrade(b),t);
            if (ramp)
            {
                V f=path[0].Tangent;
                exact+=V.Dot(delta-axis*t,f)*Mathf.Lerp(a.Grade,b.Grade,t)/Math.Max(.1f,V.Dot(a.Tangent,f));
            }
        }
        float edge=pit ? 10 : path[index].Width*.5f+3;
        return Mathf.Lerp(exact,h,Mathf.SmoothStep(edge,edge+8,MathF.Sqrt(nearest)));
    }
}

using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // One instanced draw per species. Only the transforms change between edits.
    private readonly List<Grove> _trees = new();
    private readonly Shafts _shafts = new();
    private bool[] _cleared = [];
    private bool[] _nearTrack = [];
    private V? _viewCentre;
    private bool _distant;
    private int _left, _top, _columns, _rows, _stride;
    private const float Cell = 9;
    private record struct Seed(float X, float Z, float Size, float Height, int Index);
    private sealed class Grove(MultiMesh mesh, MultiMesh casters, Mesh detailed, Mesh distant)
    {
        public readonly List<Seed> Seeds = new();
        private float[] _buffer = [];
        private float[] _shadows = [];
        private bool _lowDetail;
        public void Update(bool[] cleared, V? viewCentre, bool lowDetail,TerrainHeightField terrain, Shafts? shafts)
        {
            if (_lowDetail != lowDetail)
            {
                mesh.Mesh = lowDetail ? distant : detailed;
                _lowDetail = lowDetail;
            }
            if (mesh.InstanceCount != Seeds.Count)
            {
                mesh.VisibleInstanceCount = -1;
                mesh.InstanceCount = Seeds.Count;
                _buffer = new float[Seeds.Count*12];
            }
            int n = 0;
            int nearby = 0;
            bool changed = false;
            foreach (var t in Seeds)
            {
                if (cleared[t.Index]) continue;
                float dist2 = viewCentre is V eye ? V.DistanceSquared(eye,new V(t.X,t.Z)) : 0;
                if (dist2 > 850*850) continue;
                // Shear the contact shadow along the terrain while keeping the trunk upright.
                float y=terrain.Ground(new V(t.X,t.Z),out var slope)+.45f*(t.Height-1);
                float dx=t.Size*Math.Clamp(slope.X,-.28f,.28f);
                float dz=t.Size*Math.Clamp(slope.Y,-.28f,.28f);
                if (_buffer[n+3] != t.X || _buffer[n+11] != t.Z || _buffer[n] != t.Size ||
                    _buffer[n+7] != y || _buffer[n+4] != dx || _buffer[n+6] != dz)
                {
                    _buffer[n] = _buffer[n+10] = t.Size;
                    _buffer[n+3] = t.X;
                    _buffer[n+5] = t.Height;
                    _buffer[n+4] = dx;
                    _buffer[n+6] = dz;
                    _buffer[n+7] = y;
                    _buffer[n+11] = t.Z;
                    changed = true;
                }
                // Only trees within reach of the two shadow cascades are rendered
                // into the maps. Leave a margin for the crown height and camera motion.
                if (shafts != null && dist2 < 312*312)
                {
                    if (nearby == _shadows.Length)
                        Array.Resize(ref _shadows, Math.Max(12*64, nearby*2));
                    Array.Copy(_buffer,n,_shadows,nearby,12);
                    nearby += 12;
                    if (dist2 < 260*260 && t.Index%7 == 0) shafts.Add(t,y);
                }
                n += 12;
            }
            if (changed) mesh.Buffer = _buffer;
            mesh.VisibleInstanceCount = n/12;
            if (nearby != 0)
            {
                if (casters.InstanceCount != _shadows.Length/12)
                    casters.InstanceCount = _shadows.Length/12;
                casters.Buffer = _shadows;
            }
            casters.VisibleInstanceCount = nearby/12;
        }
    }

    // Depth-tested translucent ribbons alongside selected crowns approximate
    // scattered light without a full-resolution volumetric pass. They share
    // one draw and fade out before the camera reaches the instance cutoff.
    private sealed class Shafts
    {
        private readonly MultiMesh _mesh = new() { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D };
        private float[] _buffer = new float[96*12];
        private int _count;

        public void Attach(Node parent)
        {
            _mesh.Mesh = new QuadMesh();
            var material = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, world_vertex_coords, blend_add, depth_draw_never, fog_disabled;
                varying float scatter;

                void vertex() {
                    vec3 origin = MODEL_MATRIX[3].xyz;
                    vec3 beam = normalize(vec3(.62,-.31,.78));
                    vec3 eye = normalize(CAMERA_POSITION_WORLD-origin);
                    vec3 span = normalize(cross(eye,beam)+vec3(.00001));
                    float width = length(MODEL_MATRIX[0].xyz);
                    float reach = length(MODEL_MATRIX[1].xyz);
                    VERTEX = origin + beam*(UV.y*reach) + span*((UV.x-.5)*width*(1.+.45*UV.y));
                    scatter = .18+.82*smoothstep(-.26,.94,dot(eye,beam));
                }
                void fragment() {
                    float d = length(VERTEX);
                    float range_fade = smoothstep(7.,23.,d)*(1.-smoothstep(80.,128.,d));
                    float width_fade = 1.-smoothstep(.015,.42,abs(UV.x-.48));
                    float strand = 1.-smoothstep(.007,.08,abs(UV.x-.81));
                    float falloff = smoothstep(0.,.26,UV.y)*(1.-smoothstep(.43,1.,UV.y));
                    ALBEDO = vec3(1.,.80,.51);
                    ALPHA = .12*scatter*range_fade*falloff*(width_fade+.48*strand);
                }
                """ }};
            parent.AddChild(new MultiMeshInstance3D
            {
                Name="CanopyLight", Multimesh=_mesh, MaterialOverride=material,
                ExtraCullMargin=90, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        public void Add(Seed tree,float ground)
        {
            if (_count==_buffer.Length) Array.Resize(ref _buffer,_count*2);
            float side = (tree.Index%2==0?1:-1)*Math.Min(8,tree.Size*4.8f);
            _buffer[_count]=_buffer[_count+10]=Math.Min(9,tree.Size*5);
            _buffer[_count+3]=tree.X+.78f*side;
            _buffer[_count+5]=tree.Height*39;
            _buffer[_count+7]=ground+tree.Height*11;
            _buffer[_count+11]=tree.Z-.62f*side;
            _count+=12;
        }

        public void Flush()
        {
            if (_count>0)
            {
                if (_mesh.InstanceCount!=_buffer.Length/12) _mesh.InstanceCount=_buffer.Length/12;
                _mesh.Buffer=_buffer;
            }
            _mesh.VisibleInstanceCount=_count/12;
            _count=0;
        }
    }
    private static readonly uint[] Leaves =
    {
        0x386c42,0x52863f,0x578033,0x728c42,  // broadleaf
        0x195343,0x2c5e40,0x396b4c,0x235444,  // conifers
        0x749441,0x839839,0x508044,             // poplars
        0xa9993d,0xc17a36                       // early autumn
    };

    private void CreateTrees()
    {
        _shafts.Attach(this);
        for (int i = 0; i < Leaves.Length; i++)
        {
            bool pine = i is >= 4 and < 8, poplar = i is >= 8 and < 11;
            float radius = pine ? 4.2f : poplar ? 3.35f : 5.6f;
            float height = pine ? 18 : poplar ? 20 : 13;
            // Orthographic plan view uses inexpensive contact patches.
            Crown(new V(3.9f,4.7f),-.45f,-.45f,0,radius*1.35f,0x385d47,0,1,true);
            Crown(new V(.9f,1.3f),-.435f,-.435f,0,radius*.98f,0x2c4f3d,0,1,true);
            Crown(default,-.5f,height*.6f,.63f,.41f,0x795b43,0,.7f);
            float rotation = i * .76f;
            if (pine)
            {
                Crown(default,1.4f,11,radius,.65f,Leaves[i],rotation,.81f);
                Crown(default,5.5f,14,radius*.88f,.55f,Leaves[i],rotation+.3f,1);
                Crown(default,9,height,radius*.69f,0,Leaves[i],rotation+.8f,1.15f);
            }
            else if (poplar)
            {
                Crown(default,2.4f,7,1.1f,radius,Leaves[i],rotation,.68f);
                Crown(default,7,15,radius,radius*.81f,Leaves[i],rotation,.95f);
                Crown(default,15,height,radius*.81f,0,Leaves[i],rotation,1.12f);
            }
            else
            {
                Crown(default,2.4f,6,1.2f,radius,Leaves[i],rotation,.65f);
                Crown(default,6,10,radius,radius*.76f,Leaves[i],rotation,.92f);
                Crown(default,10,height,radius*.76f,0,Leaves[i],rotation,1.16f);
            }
            var detailed = _batch.Flush()!;
            Crown(default,1,height,1.18f*radius,0,Leaves[i],rotation,.9f,distant:true);
            var distant = _batch.Flush()!;
            var multi = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = detailed
            };
            var casters = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=detailed };
            _trees.Add(new Grove(multi,casters,detailed,distant));
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = multi, Name = $"Grove{i}", MaterialOverride = _finish,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = casters, Name = $"TreeShadows{i}",
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            });
        }
    }

    private void Crown(V center, float bottom, float top, float r0, float r1,
        uint tint, float rotation, float shade, bool shadow = false, bool distant = false)
    {
        const int facets = 7;
        for (int i = 0; i < facets; ++i)
        {
            float angle = rotation + MathF.Tau*i/facets;
            float next = rotation + MathF.Tau*(i+1)/facets;
            V a = new(MathF.Cos(angle), MathF.Sin(angle)), b = new(MathF.Cos(next), MathF.Sin(next));
            float sun = shadow ? 1 : .9f - .1f*(a.X+a.Y+b.X+b.Y);
            _batch.Quad(At(center+a*r0,bottom), At(center+b*r0,bottom),
                At(center+b*r1,top),At(center+a*r1,top),tint,shadow ? -1 : distant ? 7 : 0,shade*sun);
        }
    }

    private void Reserve(bool[] cells, V pos, float radius)
    {
        int x = (int)MathF.Floor((pos.X/Cell-_left)/_stride);
        int y = (int)MathF.Floor((pos.Y/Cell-_top)/_stride);
        int r = (int)MathF.Ceiling(radius/(Cell*_stride));
        for (int dy = -r; dy <= r; ++dy)
        {
            if (y+dy < 0 || y+dy >= _rows) continue;
            for (int dx = -r; dx <= r; ++dx)
                if (x+dx >= 0 && x+dx < _columns && dx*dx + dy*dy <= r*r)
                    cells[(y+dy)*_columns + x+dx] = true;
        }
    }

    // Recheck the exclusion zone during a drag, without regenerating the forest.
    private void CullTrees(Circuit c, Layout layout)
    {
        if (_stride == 0) SeedTrees(c,layout);
        Array.Clear(_cleared);
        for (int i=0; i < layout.Road.Length; i += 4)
            Reserve(_cleared,layout.Road[i].Position,c.Width/2+38);
        for (int i=0; i < layout.Pit.Length; i += 4)
            Reserve(_cleared,layout.Pit[i].Position,53);
        RefreshTrees(true);
    }

    public override void _Process(double delta) => RefreshTrees(false);

    // Clip distant forest beyond the atmospheric haze. Avoid a buffer upload on every frame.
    private void RefreshTrees(bool force)
    {
        var camera = GetViewport().GetCamera3D();
        bool perspective = camera?.Projection == Camera3D.ProjectionType.Perspective;
        if (perspective != _perspective) force = true;
        Sunlight(perspective);
        bool aerial = camera != null && camera.Size < 410 && camera.GlobalBasis.Z.Y > .999f;
        V? eye = perspective || aerial ? new V(camera!.GlobalPosition.X,camera.GlobalPosition.Z) : null;
        bool distant = !perspective && camera?.Size > 1800;
        if (!force && distant == _distant && _viewCentre.HasValue == eye.HasValue
            && (eye == null || V.DistanceSquared(eye.Value,_viewCentre!.Value) < 60*60)) return;
        _viewCentre = eye;
        _distant = distant;
        foreach (var grove in _trees) grove.Update(_cleared,eye,distant,_terrain,perspective ? _shafts : null);
        _shafts.Flush();
    }

    private void SeedTrees(Circuit c, Layout layout)
    {
        V min = new(-440,-280), max = new(440,280);
        if (c.Points.Count >= 3)
        {
            min = max = c.Points[0].Position;
            foreach (var k in c.Points)
            {
                min = V.Min(min,k.Position);
                max = V.Max(max,k.Position);
            }
        }
        foreach (var grove in _trees) grove.Seeds.Clear();

        // Bound total draw cost even when an imported circuit spans kilometres.
        int margin = Math.Clamp((int)(V.Distance(min,max)*.16f/Cell),48,160);
        _left = (int)MathF.Floor(min.X/Cell) - margin;
        _top = (int)MathF.Floor(min.Y/Cell) - margin;
        int right = (int)MathF.Ceiling(max.X/Cell) + margin;
        int bottom = (int)MathF.Ceiling(max.Y/Cell) + margin;
        _stride = Math.Max(1, (int)MathF.Sqrt((float)(right-_left)*(bottom-_top) / 250000f));
        _columns = 1 + (right-_left-1)/_stride;
        _rows = 1 + (bottom-_top-1)/_stride;
        int area = _columns*_rows;
        if (_cleared.Length < area) _cleared = new bool[area];
        bool extensive = area > 78000;
        if (extensive)
        {
            // Only grow individual trees near the road. Distant canopies stand in for whole groves.
            if (_nearTrack.Length < area) _nearTrack = new bool[area];
            else Array.Clear(_nearTrack);
            for (int i=0; i<layout.Road.Length; i+=10)
                Reserve(_nearTrack,layout.Road[i].Position,142);
        }
        for (int row = 0; row < _rows; row++)
        {
            int y = _top + row*_stride;
            for (int col = 0; col < _columns; col++)
            {
                int x = _left + col*_stride;
                int index = row*_columns+col;
                bool canopy = extensive && !_nearTrack[index];
                if (canopy && (row%3 != 0 || col%3 != 0)) continue;
                float patch = .36f*MathF.Sin(x*.37f + y*.16f) + .27f*MathF.Cos(y*.49f - x*.1f)
                    + .28f*MathF.Sin(x*.18f-y*.21f) + .18f*MathF.Cos(y*.13f + x*.09f);
                // A fixed spatial seed keeps trees still when the circuit bounds change.
                uint state = unchecked((uint)(x*73856093 ^ y*19349663 ^ 776923));
                float Jitter()
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                    return (state & 0x00ffffff) / 16777216f;
                }
                var point = new V(x*Cell,y*Cell);
                float outside = V.Distance(point,V.Clamp(point,min,max))/(Cell*margin);
                bool outfield = outside > 0;
                float density = c.Forest ? (outfield ? .73f : extensive ? .63f : .38f)
                    : outfield ? .28f : -.03f;
                density -= 2.1f * Mathf.SmoothStep(.35f,1, outside);
                if (Jitter() > patch+density) continue;
                float size = (.59f + Jitter()*.85f)*(c.Forest ? 1.26f : 1);
                float spread = canopy ? 2.78f : 1;
                float px = (x+.08f+.84f*spread*Jitter())*Cell, pz = (y+.08f+.84f*spread*Jitter())*Cell;
                float height = size * (.81f + Jitter()*.4f);
                float type = Jitter();
                int species = type < .43f ? (int)(Jitter()*4)
                    : type < .815f ? 4 + (int)(Jitter()*4)
                    : type < .972f ? 8 + (int)(Jitter()*3)
                    : 11 + (int)(Jitter()*2);
                _trees[species].Seeds.Add(new Seed(px,pz,size*spread,height,index));
            }
        }
    }
}

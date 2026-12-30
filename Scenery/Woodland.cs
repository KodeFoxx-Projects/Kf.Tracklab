using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Keep a single draw per species. Ground each tile once per terrain build
    // and repack visible transforms only when the camera crosses a tile edge.
    private readonly List<Grove> _trees = new();
    private readonly Shafts _shafts = new();
    private bool[] _cleared = [];
    private bool[] _nearTrack = [];
    private V? _viewCentre;
    private bool _distant;
    private Vector3 _eye3D, _direction;
    private float _halfAngle;
    private int _left, _top, _columns, _rows, _stride;
    private LandRecipe? _treeLand;
    private const float Cell = 9;
    private const float TileWidth = 144;
    // Keep the same minimum coverage after moving 90m. The full view,
    // sun shadow and light shaft buffers use separate distance limits.
    private const float MoveThreshold = 90, ConeGuard = .55f;
    private const float ViewReach = 790 + MoveThreshold;
    private const float EconomyReach = 510 + MoveThreshold;
    private bool _economy;

    // The next camera update trims the visible woods, shafts and close
    // spectators. Static roof ribs change with the next circuit build.
    public void SetEconomyScenery(bool enabled)
    {
        if (_economy==enabled) return;
        _economy=enabled;
        _finish.SetShaderParameter("surface_detail",!enabled);
        _lawnPaint.SetShaderParameter("surface_detail",!enabled);
        _seatsChanged=true;
        _nearCentre=null;
    }
    private const float ShadowReach = 252 + MoveThreshold;
    private const float ShaftReach = 200 + MoveThreshold;
    private V? _nearCentre;
    private record struct Seed(float X, float Z, float Size, float Height, int Index);

    public long TreeUploads { get; private set; }
    public long TreeUploadBytes { get; private set; }
    public long TreeGroundings { get; private set; }
    public int TreeInstances { get; private set; }

    private void UploadTrees(MultiMesh mesh, float[] buffer)
    {
        mesh.Buffer=buffer;
        TreeUploads++;
        TreeUploadBytes+=buffer.Length*sizeof(float);
    }

    private sealed class Tile
    {
        public readonly List<Seed> Seeds = new();
        public float[] Transforms = [];
        public int Count;
        public bool Ready;
        private V _corner;
        private Vector3 _centre;
        private float _radius;

        public void Reset(V corner)
        {
            _corner=corner;
            Seeds.Clear();
            Ready=false;
            Count=0;
        }

        public float DistanceSquared(V? eye) => eye is V p ?
            V.DistanceSquared(p,V.Clamp(p,_corner,_corner+new V(TileWidth))) : 0;

        public void Ground(CircuitWorld world)
        {
            if (Ready) return;
            Ready=true;
            Count=0;
            if (Transforms.Length<Seeds.Count*12) Transforms=new float[Seeds.Count*12];
            Vector3 min=new(float.MaxValue,float.MaxValue,float.MaxValue), max=-min;
            foreach (var t in Seeds)
            {
                if (world._cleared[t.Index]) continue;
                float y=world._terrain.Ground(new V(t.X,t.Z),out var slope)+.45f*(t.Height-1);
                int n=Count*12;
                // Use the existing scatter's fractional metres to vary the silhouette
                // without moving roots or rotating the plan view's baked sun shadows.
                float oval=.36f*(t.X+t.Z-MathF.Round(t.X+t.Z));
                float width=t.Size*(1+oval), depth=t.Size*(1-oval);
                Transforms[n]=width;
                Transforms[n+1]=t.Height*.15f*(t.X-MathF.Round(t.X));
                Transforms[n+9]=t.Height*.15f*(t.Z-MathF.Round(t.Z));
                Transforms[n+10]=depth;
                Transforms[n+3]=t.X;
                Transforms[n+5]=t.Height;
                // The sheared contact patch follows the ground in the plan view.
                Transforms[n+4]=width*Math.Clamp(slope.X,-.28f,.28f);
                Transforms[n+6]=depth*Math.Clamp(slope.Y,-.28f,.28f);
                Transforms[n+7]=y;
                Transforms[n+11]=t.Z;
                var origin=new Vector3(t.X,y,t.Z);
                min=min.Min(origin);
                max=max.Max(origin);
                Count++;
            }
            if(Count==0) return;
            world.TreeGroundings+=Count;
            _centre=(max+min)*.5f;
            // Crown reach includes the tallest poplar, slope and large outfield canopies.
            _radius=(max-min).Length()*.5f+62+MoveThreshold;
        }

        public bool InView(Vector3 eye, Vector3 forward, float cosine)
        {
            // A sphere that misses the expanded viewing cone cannot enter the
            // picture before the next refresh. Shadows use their own range.
            var delta=_centre-eye;
            float axial=forward.Dot(delta);
            return axial+_radius>=cosine*delta.Length() || delta.LengthSquared()<=_radius*_radius;
        }
    }

    private sealed class TreeBuffer(MultiMesh mesh)
    {
        private float[] _data=[];
        private int _used;
        private bool _changed;

        public void Append(ReadOnlySpan<float> transforms)
        {
            if(_used+transforms.Length>_data.Length)
            {
                int count=Math.Max(_used+transforms.Length,Math.Max(12*64,_data.Length*2));
                Array.Resize(ref _data,count);
                _changed=true;
            }
            var part=_data.AsSpan(_used,transforms.Length);
            if(!transforms.SequenceEqual(part))
            {
                transforms.CopyTo(part);
                _changed=true;
            }
            _used+=transforms.Length;
        }

        public int Flush(CircuitWorld world, bool trim)
        {
            int count=_used/12;
            if(count==0)
            {
                if(trim && _data.Length>12*128)
                {
                    _data=[];
                    mesh.VisibleInstanceCount=0;
                    mesh.InstanceCount=0;
                }
                else if(mesh.VisibleInstanceCount!=0) mesh.VisibleInstanceCount=0;
                _changed=false;
                _used=0;
                return 0;
            }
            // Do not keep uploading a full plan's capacity on narrow TV cuts or sparse tiles.
            if((trim || _changed) && _data.Length>Math.Max(12*128,_used*3))
            {
                Array.Resize(ref _data,Math.Max(12*64,_used*2));
                _changed=true;
            }
            if(_changed)
            {
                if(mesh.InstanceCount!=_data.Length/12)
                {
                    mesh.VisibleInstanceCount=-1;
                    mesh.InstanceCount=_data.Length/12;
                }
                world.UploadTrees(mesh,_data);
            }
            if(mesh.VisibleInstanceCount!=count) mesh.VisibleInstanceCount=count;
            _changed=false;
            _used=0;
            return count;
        }
    }

    private sealed class Grove(MultiMesh mesh, MultiMesh casters, Mesh detailed, Mesh plan, Mesh distant)
    {
        // Reuse seed lists and grounded transforms in planting order. Key
        // lookups start fresh so moving a track cannot accumulate old tiles.
        private readonly Dictionary<(int,int),int> _slots = new();
        private readonly List<Tile> _tiles = new();
        private readonly TreeBuffer _visible=new(mesh), _shadows=new(casters);
        private Mesh? _current;

        public void Clear() => _slots.Clear();
        public void Plant(Seed t)
        {
            int x=(int)MathF.Floor(t.X/TileWidth), z=(int)MathF.Floor(t.Z/TileWidth);
            if(!_slots.TryGetValue((x,z),out int slot))
            {
                slot=_slots.Count;
                _slots.Add((x,z),slot);
                if(slot==_tiles.Count) _tiles.Add(new Tile());
                _tiles[slot].Reset(new V(x*TileWidth,z*TileWidth));
            }
            _tiles[slot].Seeds.Add(t);
        }

        public void Update(CircuitWorld world,bool rebuild,bool trim,float cosine,bool nearby)
        {
            Mesh next=world._perspective ? detailed : world._distant ? distant : plan;
            float reach=world._economy && world._perspective ? EconomyReach : ViewReach;
            if (_current!=next) mesh.Mesh=_current=next;
            if(_tiles.Count>_slots.Count) _tiles.RemoveRange(_slots.Count,_tiles.Count-_slots.Count);
            foreach(var tile in _tiles)
            {
                if(rebuild) tile.Ready=false;
                float nearest=tile.DistanceSquared(world._viewCentre);
                if(nearest>reach*reach) continue;
                tile.Ground(world);
                if(tile.Count==0) continue;
                if(!world._perspective || tile.InView(world._eye3D,world._direction,cosine))
                    _visible.Append(tile.Transforms.AsSpan(0,tile.Count*12));
                if(!nearby || !world._perspective || nearest>=ShadowReach*ShadowReach) continue;
                int n=0;
                foreach(var seed in tile.Seeds)
                {
                    if(world._cleared[seed.Index]) continue;
                    float dist2=V.DistanceSquared(world._viewCentre!.Value,new V(seed.X,seed.Z));
                    if(world._shadows && dist2<ShadowReach*ShadowReach)
                        _shadows.Append(tile.Transforms.AsSpan(n,12));
                    if(!world._economy && dist2<ShaftReach*ShaftReach && seed.Index%7==0)
                        world._shafts.Add(seed,tile.Transforms[n+7]);
                    n+=12;
                }
            }
            world.TreeInstances+=_visible.Flush(world,trim);
            if(nearby) _shadows.Flush(world,false);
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

        public void Attach(CircuitWorld parent)
        {
            _mesh.Mesh = new QuadMesh();
            var material = parent._canopyPaint = new ShaderMaterial { Shader = parent.Imports.ShaftShader ??= new Shader { Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, world_vertex_coords, blend_add, depth_draw_never, fog_disabled;
                uniform vec4 light_direction=vec4(-.62,.221,-.78,1.);
                varying float scatter;

                void vertex() {
                    vec3 origin = MODEL_MATRIX[3].xyz;
                    vec3 beam = normalize(-light_direction.xyz);
                    vec3 eye = normalize(CAMERA_POSITION_WORLD-origin);
                    vec3 span = normalize(cross(eye,beam)+vec3(.00001));
                    float width = length(MODEL_MATRIX[0].xyz);
                    float reach = length(MODEL_MATRIX[1].xyz);
                    VERTEX = origin + beam*(UV.y*reach) + span*((UV.x-.5)*width*(1.+.45*UV.y));
                    scatter = light_direction.w*(.18+.82*smoothstep(-.26,.94,dot(eye,beam)));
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
            parent.AddChild(parent._canopyLight=new MultiMeshInstance3D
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

        public void Flush(CircuitWorld world)
        {
            if (_count>0)
            {
                if (_mesh.InstanceCount!=_buffer.Length/12) _mesh.InstanceCount=_buffer.Length/12;
                world.UploadTrees(_mesh,_buffer);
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

    static uint GroveSeed(Circuit c,int x,int y)=>
        unchecked((uint)(x*73856093 ^ y*19349663 ^ 776923 ^ (c.Land?.Seed??0)));

    static uint Scatter(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }

    // Positions, not insertion order, select the unpinned tree. Adjacent
    // 12 m planting cells alternate between two pairs of silhouettes.
    internal static int PlantedTree(Circuit c,TrackProp prop,TreeStyle style=TreeStyle.Auto)
    {
        if(style==TreeStyle.Auto && prop.TreeVariant is byte pinned) return pinned;
        int x=(int)MathF.Floor(prop.X/12),y=(int)MathF.Floor(prop.Y/12);
        uint state=GroveSeed(c,x,y);
        int seed=unchecked((int)(Scatter(ref state)*0x9e3779b9u>>9));
        if(style==TreeStyle.Auto)
        {
            bool alternate=((x^y)&1)!=0;
            style=c.VenueId switch {
                Daytona.Id=>alternate ? TreeStyle.Palm:TreeStyle.Broadleaf,
                Kyalami.Id=>TreeStyle.Broadleaf,
                Indianapolis.Id=>alternate ? TreeStyle.Poplar:TreeStyle.Broadleaf,
                _=>(TreeStyle)(1+((x^y)&1)+((seed>>9)&2))
            };
        }
        return TreeSpecies(style,seed>>4);
    }

    internal static TreeStyle TreeFamily(int species)=>species switch {
        <4=>TreeStyle.Broadleaf, <8=>TreeStyle.Pine, <11=>TreeStyle.Poplar,
        <13=>TreeStyle.Autumn, _=>TreeStyle.Palm
    };

    static int TreeSpecies(TreeStyle style,int tint)=>style switch {
        TreeStyle.Broadleaf=>tint%4, TreeStyle.Pine=>4+tint%4,
        TreeStyle.Poplar=>8+tint%3, TreeStyle.Autumn=>11+tint%2,
        TreeStyle.Palm=>Leaves.Length, _=>throw new ArgumentOutOfRangeException(nameof(style))
    };

    static (float radius,float height) TreeSize(int species)=>TreeFamily(species) switch {
        TreeStyle.Pine=>(4.2f,18), TreeStyle.Poplar=>(3.35f,20), _=>(5.6f,13)
    };

    private void CreateTrees()
    {
        _shafts.Attach(this);
        for (int i = 0; i <= Leaves.Length; i++)
        {
            bool palm=i==Leaves.Length;
            var (radius,height)=TreeSize(i);
            float rotation = i * .76f;
            Mesh BuildTree(bool contact)
            {
                // In perspective the flat plan patches were discarded per pixel.
                // Exclude them from the mesh and the solar shadow pass entirely.
                if (contact)
                {
                    Crown(new V(3.9f,4.7f),-.45f,-.45f,0,radius*1.35f,0x385d47,0,1,true);
                    Crown(new V(.9f,1.3f),-.435f,-.435f,0,radius*.98f,0x2c4f3d,0,1,true);
                }
                TreeShape(i,default,0,0);
                return _batch.Flush()!;
            }
            var plan=BuildTree(true);
            var detailed=BuildTree(false);
            if(palm) Crown(default,7,13,4,0,0x618346,rotation,.9f,distant:true);
            else Crown(default,1,height,1.18f*radius,0,Leaves[i],rotation,.9f,distant:true);
            var distant = _batch.Flush()!;
            var multi = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = plan
            };
            var casters = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=detailed };
            _trees.Add(new Grove(multi,casters,detailed,plan,distant));
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = multi, Name = $"Grove{i}", MaterialOverride = _woodlandPaint,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = casters, Name = $"TreeShadows{i}",
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            });
        }
    }

    // Sink the lowest ring into the grass. Short trees would otherwise
    // float above the contact shadow and banks can expose one side.
    const float RootBase=-1.25f;

    // Share the grove silhouette with individually planted trees.
    void TreeShape(int i,V p,float ground,float yaw,float radiusLimit=float.MaxValue)
    {
        if(i==Leaves.Length) { FanPalm(p,ground,yaw); return; }
        var (radius,height)=TreeSize(i);
        radius=Math.Min(radius,radiusLimit);
        void Ring(float bottom,float top,float r0,float r1,float shade,float turn=0) =>
            Crown(p,bottom,top,r0,r1,Leaves[i],i*.76f+yaw+turn,shade,baseHeight:ground);
        Crown(p,RootBase,height*.6f,.63f,.41f,0x795b43,yaw,.7f,baseHeight:ground);
        if(TreeFamily(i)==TreeStyle.Pine)
        {
            Ring(1.4f,11,radius,.65f,.81f);
            bool slender=(i&1)!=0;
            Ring(5.5f,slender?12.5f:14,radius*(slender?.72f:.88f),.55f,1,.3f);
            Ring(9,height,radius*.69f,0,1.15f,.8f);
        }
        else if(TreeFamily(i)==TreeStyle.Poplar)
        {
            float shoulder=14+1.5f*(i-8), taper=radius*(.80f-.10f*(i-8));
            Ring(2.4f,7,1.1f,radius,.68f);
            Ring(7,shoulder,radius,taper,.95f);
            Ring(shoulder,height,taper,0,1.12f);
        }
        else
        {
            float shoulder=i%2==0?11.5f:9.5f;
            Ring(2.4f,6,1.2f,radius,.65f);
            Ring(6,shoulder,radius,radius*.76f,.92f);
            Ring(shoulder,height,radius*.76f,0,1.16f);
        }
    }

    // Two folded panels per frond. The same instanced mesh is used for
    // sunlight and shadow, with variation from the planted tree transforms.
    private void FanPalm(V p,float ground,float yaw)
    {
        Crown(p,RootBase,9.8f,.42f,.26f,0x856445,yaw,.88f,baseHeight:ground);
        Crown(p,9.25f,10.48f,.36f,.69f,0x65513a,yaw,.79f,baseHeight:ground);
        for(int i=0;i<15;i++)
        {
            float angle=i*2.4f+yaw;
            V axis=new(MathF.Cos(angle),MathF.Sin(angle));
            V edge=Right(axis);
            float tier=i%3, reach=4.2f-.72f*tier;
            var root=At(p,ground+10.36f);
            var spine=At(p+axis*(reach*.63f),ground+11.53f+tier*.77f);
            var tip=At(p+axis*reach,ground+9.6f+tier*1.72f);
            uint leaf=tier==0 ? 0x426b39u : tier==1 ? 0x668d38u : 0x91aa43u;
            for(int side=-1;side<=1;side+=2)
            {
                var blade=At(p+axis*(reach*.68f)+edge*(side*.79f),spine.Y-.48f);
                _batch.Quad(root,spine,tip,blade,leaf,shade:side<0?.85f:1);
            }
        }
    }

    private void Crown(V center, float bottom, float top, float r0, float r1,
        uint tint, float rotation, float shade, bool shadow = false, bool distant = false, float baseHeight = 0)
    {
        const int facets = 7;
        // Shape the existing rings once per species. The same edge at the
        // same height always lands at the same point on adjoining tiers.
        bool leaves = !shadow && !distant && r0>1;
        Vector3 Rim(V axis,float radius,float height)
        {
            if (!leaves) return At(center+axis*radius,height+baseHeight);
            float lobe = MathF.Sin(axis.X*3.4f+axis.Y*2.7f+rotation+height*.31f);
            float spread = radius*(.94f+lobe*.15f);
            V tilt = new V(MathF.Sin(rotation*2),MathF.Cos(rotation*3))*((height-2f)*.066f);
            return At(center+tilt+axis*spread,height+radius*lobe*.22f+baseHeight);
        }
        for (int i = 0; i < facets; ++i)
        {
            float angle = rotation + MathF.Tau*i/facets;
            float next = rotation + MathF.Tau*(i+1)/facets;
            V a = new(MathF.Cos(angle), MathF.Sin(angle)), b = new(MathF.Cos(next), MathF.Sin(next));
            float sun = shadow ? 1 : .9f - .1f*(a.X+a.Y+b.X+b.Y);
            _batch.Quad(Rim(a,r0,bottom), Rim(b,r0,bottom),
                Rim(b,r1,top),Rim(a,r1,top),tint,shadow ? -1 : distant ? 7 : 0,shade*sun);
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
        if (_stride == 0 || _treeLand!=c.Land) SeedTrees(c,layout);
        Array.Clear(_cleared);
        for (int i=0; i < layout.Road.Length; i += 4)
            Reserve(_cleared,layout.Road[i].Position,layout.Road[i].Width/2+38);
        for (int i=0; i < layout.Pit.Length; i += 4)
            Reserve(_cleared,layout.Pit[i].Position,53);
        foreach (var prop in _placed)
        {
            var (width,depth) = PropPlacement.Size(prop);
            Reserve(_cleared,new V(prop.X,prop.Y),.5f*MathF.Sqrt(width*width+depth*depth)+18);
        }
        foreach(var river in c.Rivers??[])
        foreach(var p in Watercourse.Sample(river,8))
            Reserve(_cleared,p.Position,p.Width*.5f+10);
        ReserveLandmark();
        if(c.VenueId==BrandsHatch.Id)
        {
            Reserve(_cleared,new(296,185),54);
            Reserve(_cleared,new(117,155),130);
        }
        if(c.VenueId==Donington.Id)
        {
            // From Wheatcroft Straight the sightline across the grass
            // extends to Coppice, with woodland around the valley.
            for(int i=0;i<8;i++) Reserve(_cleared,new(-260+i*149,-147+i*24),135);
            Reserve(_cleared,new(385,-238),36);
            Reserve(_cleared,new(-192,47),40);
        }
        // Two narrow sightlines from the GP and Club descents to the same lake.
        if(c.VenueId==Kestrel.Id)
            for(int j=0;j<6;j++)
            {
                Reserve(_cleared,new(796-j*32,-188+j*50),59);
                Reserve(_cleared,new(470+j*7,-100+j*32),48);
            }
        if(c.VenueId==Fiorano.Id) Reserve(_cleared,FioranoPad,72);
        if(c.VenueId==Monza.Id) ClearMonzaTrees();
        if(c.VenueId==Suzuka.Id)
            foreach(var p in MainStands) Reserve(_cleared,p,32);
        if(c.VenueId is Indianapolis.Id or Daytona.Id or BrandsHatch.Id or Donington.Id)
        {
            foreach(var p in _closedLanes) Reserve(_cleared,p,18);
            foreach(var site in _clearance.Grandstands)
                Reserve(_cleared,site.Centre,MathF.Sqrt(site.Span.LengthSquared()+site.Depth.LengthSquared())+10);
        }
        ReserveSpaTrees();
        if(Geometry.IsZolder(c)) ClearZolderTrees();
        RefreshTrees(true);
    }

    public override void _Process(double delta)
    {
        AdvanceCloudWind();
        RefreshTrees(false);
        UpdateMirror();
        SyncMirror();
        SyncFloodlights();
    }

    // Clip distant forest beyond the atmospheric haze. Avoid a buffer upload on every frame.
    private bool _castingTrees;
    private void RefreshTrees(bool rebuild)
    {
        var camera=GetViewport().GetCamera3D();
        bool perspective=camera?.Projection==Camera3D.ProjectionType.Perspective;
        bool modeChanged=perspective!=_perspective;
        Sunlight(perspective);
        bool aerial=camera!=null && camera.Size<410 && camera.GlobalBasis.Z.Y>.999f;
        Vector3 position=camera?.GlobalPosition ?? default;
        V? eye=perspective || aerial ? new V(position.X,position.Z) : null;
        bool distant=!perspective && camera?.Size>1800;
        bool shadows=perspective && _shadows;
        Vector3 direction=default;
        float halfAngle=0;
        if(perspective)
        {
            direction=-camera!.GlobalBasis.Z;
            var projection=camera.GetCameraProjection();
            float x=1/projection.X.X, y=1/projection.Y.Y;
            halfAngle=MathF.Atan(MathF.Sqrt(x*x+y*y));
        }
        UpdateSeats(position,perspective,rebuild || modeChanged);
        bool trim=eye.HasValue && !_viewCentre.HasValue;
        bool reset=rebuild || modeChanged || shadows!=_castingTrees || distant!=_distant ||
            eye.HasValue!=_viewCentre.HasValue;
        // Shadow casters and shafts are radial sets. A lens change or pan
        // does not move them. Keep their last upload centre independent.
        bool nearby=reset || perspective && (!_nearCentre.HasValue ||
            V.DistanceSquared(_nearCentre.Value,eye!.Value)>=MoveThreshold*MoveThreshold);
        // Keep the old cone whenever the new frustum fits its safety margin.
        // Narrowing the field of view can only increase the allowed pan.
        float margin=Math.Min(MathF.PI/2,_halfAngle+ConeGuard)-halfAngle;
        if(!nearby && (!eye.HasValue || position.DistanceSquaredTo(_eye3D)<MoveThreshold*MoveThreshold) &&
            (!perspective || margin>0 && direction.Dot(_direction)>MathF.Cos(margin))) return;
        if(nearby)
        {
            _nearCentre=eye;
            _tyreCaps.Draw(this,position);
            _moduleCaps.Draw(this,position);
        }
        _eye3D=position;
        _viewCentre=eye;
        _direction=direction;
        _halfAngle=halfAngle;
        _distant=distant;
        _castingTrees=shadows;
        TreeInstances=0;
        float cosine=MathF.Cos(Math.Min(MathF.PI/2,halfAngle+ConeGuard));
        foreach (var grove in _trees) grove.Update(this,rebuild,trim,cosine,nearby);
        if(nearby) _shafts.Flush(this);
    }

    private void SeedTrees(Circuit c, Layout layout)
    {
        _treeLand=c.Land;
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
        if(c.Land!=null)
        {
            min=V.Min(min,new(-600));
            max=V.Max(max,new(600));
        }
        foreach (var grove in _trees) grove.Clear();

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
        bool city = c.VenueId == Antwerp.Id;
        bool airfield = c.VenueId == Heathrow.Id;
        bool snetterton = c.VenueId == Snetterton.Id;
        bool highveld = c.VenueId == Kyalami.Id;
        bool indy = c.VenueId == Indianapolis.Id;
        bool daytona = c.VenueId == Daytona.Id;
        V nw = snetterton ? Snetterton.Point(50,350) : default;
        V se = snetterton ? Snetterton.Point(973,740) : default;
        if (_cleared.Length < area) _cleared = new bool[area];
        if(c.Land?.Trees==0) return;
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
                // Keep the entire airfield clear, including the inactive
                // runway and taxiways on the smaller club circuit.
                if (city && (x+.31f*y)*Cell > -555 && x*Cell < 1320) continue;
                if (airfield && Math.Abs(x*Cell)<1620 && Math.Abs(y*Cell)<750) continue;
                if (snetterton && x*Cell>nw.X && y*Cell>nw.Y && x*Cell<se.X && y*Cell<se.Y) continue;
                int index = row*_columns+col;
                bool canopy = extensive && !_nearTrack[index];
                if (canopy && (row%3 != 0 || col%3 != 0)) continue;
                float patch = .36f*MathF.Sin(x*.37f + y*.16f) + .27f*MathF.Cos(y*.49f - x*.1f)
                    + .28f*MathF.Sin(x*.18f-y*.21f) + .18f*MathF.Cos(y*.13f + x*.09f);
                // A fixed spatial seed keeps trees still when the circuit bounds change.
                uint state=GroveSeed(c,x,y);
                float Jitter() => (Scatter(ref state) & 0x00ffffff) / 16777216f;
                var point = new V(x*Cell,y*Cell);
                // Keep the grassland in front of the Leeukop overlook open.
                if(highveld && point.X< -220 && point.Y>95 && point.Y<460) continue;
                float outside = V.Distance(point,V.Clamp(point,min,max))/(Cell*margin);
                bool outfield = outside > 0;
                float density = c.Forest ? (outfield ? .73f : extensive ? .63f : .38f)
                    : outfield ? .28f : -.03f;
                if(c.Land is {} land)
                    density=land.Trees switch {1=>-.33f,2=>-.03f,_=>.45f};
                if(highveld) density-=.44f;
                if(c.Land==null && !outfield)
                {
                    if(indy) density-=.17f;
                    if(daytona) density-=.36f;
                }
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
                if(highveld) species=species%4;
                if(indy)
                {
                    // Broad infield shade trees and occasional taller perimeter rows.
                    species=outfield && type>.82f ? 8+species%3 : species%4;
                    size*=1.24f;
                    height*=.86f;
                }
                if(daytona)
                {
                    // Individual palms by the lake, low broadleaf scrub beyond.
                    species=!canopy && type<.66f ? Leaves.Length : species%4;
                    if(species!=Leaves.Length) height*=.6f;
                }
                if(c.WoodlandStyle!=TreeStyle.Auto)
                    species=TreeSpecies(c.WoodlandStyle,(int)(state&0xffff));
                else
                {
                    // Preserve the local species mix and root positions. Adjacent
                    // cells get different crowns even after a road clears a row.
                    int diagonal=(int)MathF.Floor((float)x/_stride)+(int)MathF.Floor((float)y/_stride);
                    int alternate=diagonal&1;
                    if(species<8) species=(species&~1)|alternate;
                    else if(species<11) species=8+Mathf.PosMod(diagonal,3);
                    else if(species<Leaves.Length) species=11+alternate;
                    else height*=alternate==0?.90f:1.10f;
                }
                _trees[species].Plant(new Seed(px,pz,size*spread,height,index));
            }
        }
    }
}

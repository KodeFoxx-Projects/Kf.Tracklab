using Godot;
using System;
using System.Collections.Generic;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // One descriptor per terrace. The inherited axes include the grade of
    // the footings and any width/depth change made in the scenery editor.
    internal enum StandType { Main, Placed, Raidillon, Quayside, Outer }
    internal sealed class Seating(StandType type,Transform3D frame,bool covered,int seed)
    {
        internal readonly StandType Type=type;
        internal readonly Transform3D Frame=frame;
        internal readonly bool Covered=covered;
        internal readonly int Seed=seed;
        internal bool Near;
        internal int Audience;
        internal int Capacity;
        internal bool Spa=>Type==StandType.Raidillon;
        internal bool Kit=>Type==StandType.Outer;
    }
    readonly List<Seating> _seats=[];
    internal IReadOnlyList<Seating> SeatingPlan=>_seats;
    int _builtStands;
    bool _seatsChanged;
    Vector3 _seatEye;
    int _lastLevel=-1;
    internal float Attendance=>_crowdLevel switch {0=>.08f,1=>.35f,2=>.72f,_=>.94f};
    internal int CloseGroups { get; private set; }
    internal int FarGroups { get; private set; }
    internal int StandTriangles { get; private set; }
    internal int StandInstances { get; private set; }

    void RegisterSeats(V p,V axis,V front,StandType kind,bool covered,float width=1,float depth=1)
    {
        var centre=_batch.Aligned(p,0);
        var basis=new Basis((_batch.Aligned(p+axis,0)-centre)*width,Vector3.Up,
            (_batch.Aligned(p+front,0)-centre)*depth);
        _seats.Add(new(kind,new Transform3D(basis,centre),covered,_seats.Count));
    }

    internal void BeginOuterStands()
    {
        if(_builtStands<_seats.Count) _seats.RemoveRange(_builtStands,_seats.Count-_builtStands);
        _seatsChanged=true;
    }
    internal void AddOuterStand(V p,V front,bool covered)
    {
        var frame=new Transform3D(new Basis(At(-Right(front),0),Vector3.Up,At(front,0)),At(p,HeightAt(p)));
        _seats.Add(new(StandType.Outer,frame,covered,_seats.Count));
    }

    // One GPU buffer for each mesh, reused after attendance and camera
    // changes. Godot stores the transform by rows, then four custom values.
    sealed class SeatBatch(MultiMesh mesh)
    {
        readonly int _triangles=mesh.Mesh.GetFaces().Length/3;
        float[] _data=[];
        int _used;
        internal void Place(Transform3D t,float seed=0,float cover=0)
        {
            if(_used+16>_data.Length) Array.Resize(ref _data,Math.Max(16*32,_data.Length*2));
            Span<float> dst=_data.AsSpan(_used,16);
            var b=t.Basis;
            dst[0]=b.X.X; dst[1]=b.Y.X; dst[2]=b.Z.X; dst[3]=t.Origin.X;
            dst[4]=b.X.Y; dst[5]=b.Y.Y; dst[6]=b.Z.Y; dst[7]=t.Origin.Y;
            dst[8]=b.X.Z; dst[9]=b.Y.Z; dst[10]=b.Z.Z; dst[11]=t.Origin.Z;
            dst[12]=seed; dst[13]=cover;
            _used+=16;
        }
        internal void Upload(CircuitWorld world)
        {
            int n=_used/16;
            if(n>0)
            {
                if(mesh.InstanceCount!=_data.Length/16) mesh.InstanceCount=_data.Length/16;
                mesh.Buffer=_data;
            }
            mesh.VisibleInstanceCount=n;
            world.StandTriangles+=n*_triangles;
            world.StandInstances+=n;
            _used=0;
        }
    }

    // Split solid opaque terraces/3D crowds from distant cutout billboards so
    // stands and near spectators keep hardware Early-Z/Hi-Z (zero discard).
    const string SeatOpaqueShader="""
        shader_type spatial;
        render_mode cull_disabled, ambient_light_disabled;
        uniform int kind;
        uniform float cloud;
        uniform float darkness;
        varying flat vec3 group_info;
        float random_colour(float seed) {
            return fract(sin(seed*127.1+10.31)*14376.75);
        }
        vec3 shirt(float index) {
            float t=random_colour(index);
            return t<.24?vec3(.77,.15,.19):t<.46?vec3(.16,.33,.62):
                t<.62?vec3(.94,.91,.84):t<.82?vec3(.22,.27,.32):
                t<.91?vec3(.08,.51,.51):vec3(.96,.61,.12);
        }
        void vertex() {
            float seat_index=floor((VERTEX.x+1.5)/.75);
            group_info=vec3(INSTANCE_CUSTOM.xy,seat_index);
            if(kind==1) {
                // A unique phase per person. Keep hips, feet and chairs fixed.
                float seed=group_info.x*167.+seat_index;
                float phase=seed+TIME*(1.+fract(seed*7.31)*1.6);
                float lift=smoothstep(.64,1.39,VERTEX.y);
                VERTEX.x+=.037*lift*sin(phase);
                VERTEX.z+=.029*lift*sin(phase*1.41);
                VERTEX.y+=.023*lift*sin(phase*.6);
            }
        }
        void fragment() {
            float a=floor(UV.x*1024.+.5);
            float b=floor(UV.y*512.+.5);
            vec3 tint=vec3(floor(a/16.)/63.,mod(a,16.)/15.,mod(b,256.)/255.);
            if(kind==1 && b>=256.) {
                // The shirt selector is independent of skin and hair colour.
                float seed=floor(group_info.x*1023.+.5);
                tint=shirt(seed+group_info.z);
            }
            float occlusion=1.-.24*group_info.y;
            tint*=mix(vec3(1.),vec3(.31,.41,.58),darkness);
            ALBEDO=(OUTPUT_IS_SRGB?tint:pow(tint,vec3(2.2)))*occlusion;
        }
        void light() {
            if(LIGHT_IS_DIRECTIONAL) {
                float key=max(0.,dot(NORMAL,LIGHT))*ATTENUATION;
                vec3 rgb=mix(vec3(.58,.61,.67)+vec3(.44,.40,.32)*key,vec3(.67,.73,.81),cloud);
                DIFFUSE_LIGHT+=OUTPUT_IS_SRGB?rgb:pow(rgb,vec3(2.2));
            }
        }
        """;

    const string SeatBillboardShader="""
        shader_type spatial;
        render_mode cull_disabled, ambient_light_disabled;
        uniform float cloud;
        uniform float darkness;
        varying flat vec2 group_info;
        float random_colour(float seed) {
            return fract(sin(seed*127.1+10.31)*14376.75);
        }
        vec3 shirt(float index) {
            float t=random_colour(index);
            return t<.24?vec3(.77,.15,.19):t<.46?vec3(.16,.33,.62):
                t<.62?vec3(.94,.91,.84):t<.82?vec3(.22,.27,.32):
                t<.91?vec3(.08,.51,.51):vec3(.96,.61,.12);
        }
        void vertex() {
            float seat_index=floor((VERTEX.x+1.5)/.75);
            group_info=INSTANCE_CUSTOM.xy;
            if(PROJECTION_MATRIX[3][3]<.5) {
                // Keep each silhouette at its own seat, including along
                // the row when a trackside TV lens sees the stand end-on.
                vec3 eye=CAMERA_POSITION_WORLD-MODEL_MATRIX[3].xyz;
                vec2 facing=vec2(dot(eye,normalize(MODEL_MATRIX[2].xyz)),
                                -dot(eye,normalize(MODEL_MATRIX[0].xyz)));
                float centre=(seat_index-1.5)*.75;
                if(dot(facing,facing)>.001)
                    VERTEX.xz=vec2(centre,0.)+normalize(facing)*(VERTEX.x-centre);
            }
        }
        void fragment() {
            float seed=floor(group_info.x*1023.+.5);
            // Four silhouettes in the same instanced draw. No alpha sorting.
            float index=seed+floor(UV.x*4.);
            float y=(1.-UV.y)*(1.08+random_colour(index+3.)*.21);
            float lean=random_colour(index+9.)-.5;
            float px=fract(UV.x*4.)-.5+.13*y*lean;
            float x=abs(px);
            bool head=length(vec2(x,(y-.87)*1.88))<.153;
            bool torso=y>.31 && y<.78 && x<.279-max(0.,y-.692)*1.35;
            bool leg=y<.36 && abs(x-.15)<.094;
            bool arm=y>.42 && y<(lean>.22?.94:.69) && abs(x-.288)<.059;
            if(!head && !torso && !leg && !arm) discard;
            vec3 tint=leg?vec3(.16,.19,.23):shirt(index);
            if(head || (arm && (y<.56 || y>.75)))
                tint=y>.92?vec3(.24,.17,.13):vec3(.81,.57,.42);
            float occlusion=1.-.24*group_info.y;
            tint*=mix(vec3(1.),vec3(.31,.41,.58),darkness);
            ALBEDO=(OUTPUT_IS_SRGB?tint:pow(tint,vec3(2.2)))*occlusion;
        }
        void light() {
            if(LIGHT_IS_DIRECTIONAL) {
                float key=max(0.,dot(NORMAL,LIGHT))*ATTENUATION;
                vec3 rgb=mix(vec3(.58,.61,.67)+vec3(.44,.40,.32)*key,vec3(.67,.73,.81),cloud);
                DIFFUSE_LIGHT+=OUTPUT_IS_SRGB?rgb:pow(rgb,vec3(2.2));
            }
        }
        """;

    static Mesh DistantSeats()
    {
        // Separate the four pivots. A small gap keeps each vertex strictly
        // inside its seat index after the GPU converts the coordinates.
        var mesh=new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for(int i=0;i<4;i++)
        {
            void Corner(float u,float v)
            {
                mesh.SurfaceSetNormal(Vector3.Back);
                mesh.SurfaceSetUV(new((i+u)*.25f,v));
                mesh.SurfaceAddVertex(new((i+u)*.75f-1.5f,(1-v)*1.56f,0));
            }
            Corner(.01f,0); Corner(.99f,0); Corner(.99f,1);
            Corner(.01f,0); Corner(.99f,1); Corner(.01f,1);
        }
        mesh.SurfaceEnd();
        return mesh;
    }

    SeatBatch[]? _seatMeshes;
    const int Outer=0,CanopyMesh=1,Bench=2,Steps=3,Small=4,People=5;
    readonly List<ShaderMaterial> _seatPaint=[];
    void LoadSeats()
    {
        Imports.Seats??=GD.Load<PackedScene>("res://Assets/Grandstand/Terrace.glb");
        var root=Imports.Seats.Instantiate<Node3D>();
        try
        {
            var opaque=Imports.SeatProgram??=new Shader { Code=SeatOpaqueShader };
            var billboard=RaceCar.SharedShader(this,"_tracklab_seat_billboard",SeatBillboardShader);
            ShaderMaterial Paint(Shader shader,int? kind=null)
            {
                var m=new ShaderMaterial { Shader=shader };
                if(kind is int k) m.SetShaderParameter("kind",k);
                m.SetShaderParameter(DarknessParam,Darkness);
                _seatPaint.Add(m);
                return m;
            }
            var seats=Paint(opaque,0);
            var crowd=Paint(opaque,1);
            var distant=Paint(billboard);
            SeatBatch Batch(string name,ShaderMaterial material,Mesh? card=null)
            {
                var shape=card ?? ((MeshInstance3D)root.FindChild(name,true,false)).Mesh;
                var mesh=new MultiMesh {
                    TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseCustomData=true,Mesh=shape
                };
                AddChild(new MultiMeshInstance3D { Name="Seats"+name,Multimesh=mesh,MaterialOverride=material,
                    CastShadow=name=="Canopy"?GeometryInstance3D.ShadowCastingSetting.On:GeometryInstance3D.ShadowCastingSetting.Off });
                return new SeatBatch(mesh);
            }
            _seatMeshes=[
                Batch("Terrace",seats),Batch("Canopy",seats),Batch("Bench",seats),Batch("Stair",seats),
                Batch("Distant",distant,DistantSeats()),
                Batch("Group0",crowd),Batch("Group1",crowd),Batch("Group2",crowd)
            ];
            SeatWeather();
        }
        finally {root.Free();}
    }

    internal float StandCloud=>Math.Max(_overcast,_rain);

    void SeatWeather()
    {
        foreach(var m in _seatPaint) m.SetShaderParameter("cloud",StandCloud);
    }

    void UpdateSeats(Vector3 eye,bool perspective,bool rebuild=false)
    {
        bool update=_seatsChanged || rebuild || _lastLevel!=_crowdLevel;
        if(!update && eye.DistanceSquaredTo(_seatEye)<16) return;
        _seatEye=eye;
        _lastLevel=_crowdLevel;
        _seatsChanged=false;
        foreach(var bank in _seats)
        {
            float limit=bank.Near?104:88;
            bool close=perspective && !_economy && !_coarse &&
                eye.DistanceSquaredTo(bank.Frame.Origin)<limit*limit;
            update|=bank.Near!=close;
            bank.Near=close;
        }
        if(!update || _seatMeshes==null && _seats.Count==0) return;
        if(_seatMeshes==null) LoadSeats();
        CloseGroups=FarGroups=StandTriangles=StandInstances=0;
        foreach(var bank in _seats) FillStand(bank);
        foreach(var batch in _seatMeshes!) batch.Upload(this);
    }

    void FillStand(Seating site)
    {
        var meshes=_seatMeshes!;
        var frame=site.Frame;
        var basis=frame.Basis;
        float width=basis.X.Length();
        float depth=basis.Z.Length();
        // Keep people close to human scale on a resized stand. Add or
        // remove whole four-seat groups, never fill a staircase.
        int blocks=site.Spa?7:site.Kit?2:5;
        int rows=site.Spa?10:site.Kit?8:9;
        float step=site.Spa?13:9.4f;
        // A 2 m miniature cannot fit even one complete bench. On a
        // stretched shell leave space between groups instead of stretching
        // people or multiplying the high-detail budget without limit.
        float span=(step-1)*width;
        if(span<2.7f || depth<.8f) return;
        int groups=Math.Min(8,Math.Min((int)(span/2.7f),(int)MathF.Round(span/3)));
        float pitch=span/groups;
        float rise=site.Spa?.74f:.86f;
        float floor=site.Spa?6.55f:site.Kit?1.01f:1.14f;
        float front=site.Spa?8.1f:site.Kit?5.6f:7;
        float shade=site.Covered?1:0;
        var seatBasis=basis.ScaledLocal(new(Math.Min(pitch/3,1)/width,1,1/depth));
        var stairBasis=basis.ScaledLocal(new(Math.Min(1,1/width),rise/.86f,1));
        if(site.Kit)
        {
            meshes[Outer].Place(frame);
            if(site.Covered) meshes[CanopyMesh].Place(frame);
        }
        site.Capacity=blocks*rows*groups*4;
        site.Audience=0;
        for(int row=0;row<rows;row++)
        for(int col=0;col<blocks;col++)
        {
            float centre=(col-(blocks-1)*.5f)*step;
            Vector3 local=new(centre,floor+row*rise,front-1.6f*row);
            if(site.Near && col+1<blocks && row+1<rows)
            {
                // A flight spans the entire current tread from its front
                // edge to the next riser. Seat pads sit above the concrete.
                float deck=site.Spa?6.49f:1;
                Vector3 footing=new(centre+step*.5f,deck+row*rise,local.Z);
                meshes[Steps].Place(new(stairBasis,frame*footing));
            }
            for(int j=0;j<groups;j++)
            {
                Vector3 p=frame*local+basis.X*((j-(groups-1)*.5f)*pitch/width);
                var t=new Transform3D(seatBasis,p);
                if(site.Near) meshes[Bench].Place(t,0,shade);
                uint h=unchecked((uint)(site.Seed*73856093+row*19349663+col*83492791+j*98573+197));
                h^=h>>16; h*=0x7feb352d; h^=h>>15; h*=0x846ca68b; h^=h>>16;
                if((h&65535)>=Attendance*65536) continue;
                float seed=(h>>16)/65536f;
                int variant=row==rows-1 && seed>.55f?2:seed<.52f?0:1;
                meshes[site.Near?People+variant:Small].Place(t,seed,shade);
                site.Audience+=4;
                if(site.Near) CloseGroups++; else FarGroups++;
            }
        }
    }
}

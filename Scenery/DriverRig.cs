using Godot;
using System.Collections.Generic;
using System;

namespace TrackLab;

public partial class RaceCar
{
    private bool _female;
    // A replacement pilot can be fitted before its predecessor leaves
    // the tree. Each pilot retains its own mesh wrappers until deletion.
    private sealed partial class DriverRoot : Node3D
    {
        public readonly List<Mesh> Surfaces = new(10);
        public Material? Visor;
    }
    private DriverRoot? _pilot;
    private Node3D _head=null!, _suit=null!, _steering=null!;
    private readonly Node3D[] _arms = new Node3D[4];
    private float _rim, _shoulder, _sideLoad, _surge, _turn;
    private uint HelmetBase => _female ? 0x11eed1u : 0xffc526u;
    private uint Flash => _female ? 0xff3976u : 0xff5726u;
    private const uint Navy = 0x192552;

    /// <summary>Centre of the helmet in the car's local coordinate system.</summary>
    public Vector3 DriverHead => _pilot==null ? Vector3.Zero : _pilot.Transform*_head.Position;

    internal DriverLook? CurrentDriver { get; private set; }

    public void SetDriver(DriverLook look)
    {
        if(CurrentDriver==look && _female==look.Female) return;
        CurrentDriver=look;
        RefitDriver(look.Female);
    }

    public void SetDriver(bool female)
    {
        if(_female==female) return;
        CurrentDriver=null;
        RefitDriver(female);
    }

    void RefitDriver(bool female)
    {
        _female=female;
        if(_pilot==null) return;
        bool isolated=_hiddenForHelmet.Count!=0;
        if(isolated) ShowHelmetOnly(false);
        RemoveChild(_pilot);
        _pilot.QueueFree();
        BuildDriver();
        if(isolated) ShowHelmetOnly(true);
    }

    float DriverBuild=1;
    float DriverHeight=1;
    // Keep literal suit colours separate from the car's paint-channel codes.
    uint SuitInk(string slot,uint fallback)=>CurrentDriver==null?fallback:
        0x01000000u|(DriverPortrait.Tint(slot,CurrentDriver).ToRgba32()>>8);

    private void Cabin(Coachwork m)
    {
        // Dark trim below the belt line keeps the outer livery out of the cockpit.
        if(_model==CarClass.Formula) return;
        bool truck=_model==CarClass.Truck;
        bool prototype=_model==CarClass.GT && _variant==2;
        (float floor,float roof,float width,float front,float rear,float hoop)=(_model,_variant) switch
        {
            (CarClass.Truck,0)=>(1.427f,2.312f,2.021f,-2.632f,-.89f,-1.192f),
            (CarClass.Truck,1)=>(1.722f,2.298f,1.774f,-.981f,.641f,.32f),
            (CarClass.MonsterTruck,_)=>(2.48f,3.065f,1.54f,-.94f,.57f,.44f),
            (CarClass.StadiumTruck,_)=>(1.47f,1.99f,1.46f,-.84f,.55f,.42f),
            (CarClass.Truck,_)=>(1.567f,2.594f,1.959f,-2.162f,-.12f,-.294f),
            (CarClass.GT,0)=>(.835f,1.189f,1.362f,-.919f,1.44f,.53f),
            (CarClass.GT,1)=>(.888f,1.244f,1.328f,-.689f,1.474f,.541f),
            (CarClass.ClioCup,_)=>(.873f,1.359f,1.399f,-.738f,1.697f,.524f),
            (CarClass.M2CS,_)=>(.866f,1.28f,1.417f,-.595f,1.306f,.574f),
            (CarClass.FunCup,_)=>(.851f,1.299f,1.216f,-.681f,1.039f,.417f),
            _=>(.596f,.946f,.944f,-.853f,.46f,.379f)
        };
        m.Box(0,floor-.032f,(front+rear)/2,width,.071f,rear-front,Ink);
        if(truck) m.Box(0,(floor+roof)/2,rear,width*.952f,roof-floor,.048f,Carbon);
        float dash=front+(truck?.204f:.104f);
        float high=floor+(_variant==1?.024f:truck?.162f:.048f);
        m.Loft(0,Carbon,new(front+.022f,width*.907f,floor-.041f,floor+.011f),
            new(dash,width*.934f,floor-.041f,high),new(dash+.123f,width*.865f,floor-.035f,high+.011f));
        float r=width*.426f;
        if(prototype) return;
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*r,floor,hoop),new(s*r*.91f,roof,hoop),.026f,Black);
            m.Beam(new(s*r*.9f,floor,hoop+.08f),new(-s*r*.88f,roof-.044f,hoop+.08f),.021f,0x405365);
            for(int i=0;i<5;i++)
                m.Box(s*(.19f+.022f*i),high+.007f,dash+.069f,.011f,.018f,.068f,Black);
        }
        m.Beam(new(-r*.91f,roof,hoop),new(r*.91f,roof,hoop),.029f,Black);
    }

    private void BuildDriver()
    {
        // Helmet centre at neutral load. Each shell has a different roofline
        // and seating position. Single-seaters use a lower, reclined posture.
        Vector3 seat=(_model,_variant) switch
        {
            (CarClass.Formula,0)=>new(0,.889f,.092f),
            (CarClass.Formula,1)=>new(0,.933f,.082f),
            (CarClass.Formula,_)=>new(0,.76f,.093f),
            (CarClass.GT,0)=>new(-.317f,1.044f,.19f),
            (CarClass.GT,1)=>new(-.323f,1.089f,.173f),
            (CarClass.GT,_)=>new(-.169f,.851f,.094f),
            (CarClass.ClioCup,_)=>new(-.341f,1.136f,.147f),
            (CarClass.M2CS,_)=>new(-.362f,1.081f,.221f),
            (CarClass.FunCup,_)=>new(0,1.101f,.135f),
            (CarClass.Truck,0)=>new(-.487f,2.035f,-1.706f),
            (CarClass.Truck,1)=>new(-.453f,2.091f,-.076f),
            (CarClass.MonsterTruck,_)=>new(0,2.866f,.108f),
            (CarClass.StadiumTruck,_)=>new(-.325f,1.79f,.108f),
            _=>new(-.496f,2.175f,-.698f)
        };
        bool formula=_model==CarClass.Formula, truck=_model==CarClass.Truck;
        bool low=formula || _model==CarClass.GT && _variant==2;
        float scale=low && _variant==2 ? .905f : 1;
        _rim=truck?.189f:formula?.129f:.146f;
        DriverBuild=1+.088f*((CurrentDriver?.Build??1)-1);
        DriverHeight=1+.055f*((CurrentDriver?.Height??1)-1);
        _shoulder=(_female?.168f:.187f)*DriverBuild;
        if(formula) _shoulder=Math.Min(_shoulder,.189f);
        // The seat limits vertical travel under a canopy. In the open
        // single-seater align the driver's eyes with the gap under the halo.
        if(CurrentDriver!=null)
        {
            if(formula && _variant==0) seat.Y+=.004f+.003f*CurrentDriver.Height;
            else seat.Y-=(formula?.002f:.012f)*(2-CurrentDriver.Height);
        }
        _pilot=new DriverRoot { Name="Driver", Position=seat, Scale=Vector3.One*scale };
        AddChild(_pilot);
        _sideLoad=_surge=_turn=0;
        SetRevLights(0);
        var bucket=new Coachwork();
        bucket.Loft(0,Ink,new(.114f,.341f,-.58f,.065f),new(.189f,.379f,-.586f,.083f),
            new(.237f,.341f,-.548f,.036f));
        for(int s=-1;s<=1;s+=2)
        {
            bucket.Loft(s*.183f,Carbon,new(-.027f,.051f,-.173f,-.061f),
                new(.098f,.088f,-.414f,.026f),new(.221f,.081f,-.527f,.041f));
            bucket.Beam(new(s*.183f,-.048f,-.015f),new(s*.176f,.024f,.119f),.014f,Detail);
        }
        // Steering shaft runs down to the dash. The wheel rotates on that axis.
        var centre=truck ? new Vector3(0,-.238f,-.455f) :
            formula && _variant==0 ? new Vector3(0,.761f-seat.Y,-.319f) :
            low ? new Vector3(0,-.124f,-.366f) : new Vector3(0,-.149f,-.411f);
        var shaft=formula?new Vector3(0,(_variant switch {0=>.64f,1=>.685f,_=>.563f})-seat.Y,
            (_variant==1?-.578f:-.438f)-seat.Z)/scale:new Vector3(0,centre.Y-.059f,centre.Z-.134f);
        bucket.Beam(centre,shaft,.032f,Carbon);
        Install(_pilot,"Bucket",bucket);
        var lens=CurrentDriver!=null?new Coachwork():null;
        _head=Install(_pilot,"Helmet",Helmet(lens));
        if(lens!=null) FitVisor(lens);
        _suit=Install(_pilot,"Suit",Suit());
        _steering=Install(_pilot,"Wheel",SteeringWheel());
        _steering.Position=centre;
        for(int i=0;i<4;i++)
        {
            var sleeve=new Coachwork();
            bool forearm=i%2==1;
            float radius=(_female?.054f:.062f)*(forearm?.85f:1f)*DriverBuild;
            sleeve.Beam(new(0,0,-.024f),new(0,0,1.047f),radius,SuitInk("Primary",forearm?Navy:HelmetBase));
            sleeve.Beam(new(0,0,.261f),new(0,0,.432f),radius+.001f,SuitInk("Accent",forearm?Flash:Navy));
            sleeve.Beam(new(0,0,.471f),new(0,0,.521f),radius+.001f,SuitInk("Secondary",White));
            if(forearm) sleeve.Beam(new(0,0,.748f),new(0,0,.94f),radius+.003f,SuitInk("Glove",HelmetBase));
            _arms[i]=Install(_pilot,"Sleeve"+i,sleeve);
        }
        PoseDriver(0,0,0,0);
    }

    // The full-size portrait and the seated rig share the same Blender
    // geometry and colour slots. Keep only the upper jacket and eyeport
    // vertices, and merge their surfaces into the driver's existing meshes.
    internal sealed partial class Coachwork
    {
        sealed record Piece(string Slot,Vector3[] Points,Vector3[] Normals,int[] Order,Vector3[]? Slim,Vector3[]? Roomy);
        static Dictionary<string,List<Piece>>? seated;

        static Dictionary<string,List<Piece>> ReadDriver()
        {
            var result=new Dictionary<string,List<Piece>>();
            var figure=GD.Load<PackedScene>("res://Assets/Driver/Portrait.glb").Instantiate<Node3D>();
            try
            {
                foreach(MeshInstance3D node in figure.FindChildren("*","MeshInstance3D",true,false))
                {
                    string name=node.Name;
                    bool jacket=name.EndsWith("Jacket",StringComparison.Ordinal);
                    if(!jacket && !name.EndsWith("Face",StringComparison.Ordinal) && !name.Contains("Hair")) continue;
                    var mesh=node.Mesh;
                    var list=result[name]=new();
                    for(int i=0;i<mesh.GetSurfaceCount();i++)
                    {
                        using var data=mesh.SurfaceGetArrays(i);
                        using var positions=data[(int)Godot.Mesh.ArrayType.Vertex];
                        using var normals=data[(int)Godot.Mesh.ArrayType.Normal];
                        using var indices=data[(int)Godot.Mesh.ArrayType.Index];
                        var vertices=positions.AsVector3Array();
                        var ids=indices.AsInt32Array();
                        var order=new List<int>();
                        bool Inside(Vector3 v)=>jacket?v.Y>.96f:
                            v.Y is >1.558f and <1.719f && v.Z<.01f;
                        for(int k=0;k<ids.Length;k+=3)
                        {
                            if(!Inside(vertices[ids[k]]) || !Inside(vertices[ids[k+1]]) || !Inside(vertices[ids[k+2]])) continue;
                            order.Add(ids[k]);order.Add(ids[k+1]);order.Add(ids[k+2]);
                        }
                        if(order.Count==0) continue;
                        Vector3[]? Shape(string key)
                        {
                            if(!jacket && !name.EndsWith("Face",StringComparison.Ordinal)) return null;
                            int index=node.FindBlendShapeByName(key);
                            if(index<0) return null;
                            var shapes=mesh.SurfaceGetBlendShapeArrays(i);
                            using var shape=shapes[index];
                            using var value=shape[(int)Godot.Mesh.ArrayType.Vertex];
                            var points=value.AsVector3Array();
                            if(mesh is ArrayMesh { BlendShapeMode:Godot.Mesh.BlendShapeMode.Relative })
                                for(int j=0;j<points.Length;j++) points[j]+=vertices[j];
                            return points;
                        }
                        list.Add(new(mesh.SurfaceGetMaterial(i).ResourceName,vertices,normals.AsVector3Array(),
                            order.ToArray(),Shape(jacket?"Tapered":"Round"),Shape(jacket?"Roomy":"Defined")));
                    }
                }
            }
            finally { figure.Free(); }
            return result;
        }

        // Sample the fitted jacket once, when rebuilding the appearance.
        // Left and right straps follow both the chest and the waist, and
        // travel rigidly with the suit under braking and lateral load.
        public void AddHarness(float build,float height,uint accent)
        {
            int jacketEnd=_xyz.Count;
            float Surface(float x,float y)
            {
                float front=0;
                for(int i=0;i<jacketEnd;i+=3)
                {
                    var a=_xyz[i]; var b=_xyz[i+1]; var c=_xyz[i+2];
                    if((a.Y>y && b.Y>y && c.Y>y) || (a.Y<y && b.Y<y && c.Y<y)) continue;
                    if((a.X>x && b.X>x && c.X>x) || (a.X<x && b.X<x && c.X<x)) continue;
                    b-=a; c-=a;
                    float det=b.X*c.Y-b.Y*c.X;
                    if(Math.Abs(det)<1e-10f) continue;
                    float u=((x-a.X)*c.Y-(y-a.Y)*c.X)/det;
                    float v=((y-a.Y)*b.X-(x-a.X)*b.Y)/det;
                    if(u>=0 && v>=0 && u+v<=1) front=Math.Min(front,a.Z+u*b.Z+v*c.Z);
                }
                return front;
            }

            const float half=.025f;
            for(int side=-1;side<=1;side+=2)
            {
                var old=new Vector3(side*.116f,-.132f*height,.095f);
                var edge=Vector3.Right*half;
                for(int step=0;step<=12;step++)
                {
                    float t=step/12f;
                    float x=side*(.094f-.051f*t)*build,y=(-.17f-.264f*t)*height;
                    float left=Surface(x-half,y),right=Surface(x+half,y);
                    var centre=new Vector3(x,y,Surface(x,y)-.006f);
                    var next=new Vector3(half,0,(right-left)*.5f);
                    Quad(old-edge,old+edge,centre+next,centre-next,Black);
                    if(step is >0 and <=7)
                    {
                        var lip=Vector3.Forward*.001f;
                        Quad(old-edge*.28f+lip,old+edge*.28f+lip,centre+next*.28f+lip,centre-next*.28f+lip,accent);
                    }
                    if(step==3) Box(x,y,centre.Z-.006f,.049f,.026f,.018f,Alloy);
                    old=centre; edge=next;
                }
            }
            float lap=-.421f*height;
            float buckle=Surface(0,lap)-.011f;
            Box(0,lap,buckle,.104f,.062f,.027f,Alloy);
            Box(0,lap,buckle-.016f,.069f,.036f,.009f,accent);
        }

        public void AppendDriver(DriverLook look,string part,float build=1,float height=1)
        {
            var atlas=seated??=ReadDriver();
            string name=(look.Female?"F":"M")+part;
            bool torso=part=="Jacket";
            foreach(var piece in atlas[name])
            {
                var shade=DriverPortrait.Tint(piece.Slot,look);
                var shape=torso?look.Chest:look.Face switch { 1=>0,2=>2,_=>1 };
                var points=(shape==0?piece.Slim:shape==2?piece.Roomy:null)??piece.Points;
                foreach(int i in piece.Order)
                {
                    var p=points[i];
                    p.Y-=1.6326f;
                    if(torso)
                    {
                        p.X*=build;
                        p.Y*=height;
                        // The bucket limits rear clearance. The front follows
                        // the selected jacket's chest blend under the belts.
                        p.Z*=p.Z>0?.76f:build*.89f;
                    }
                    else
                    {
                        p.Z-=.041f;
                        p.Y+=.006f;
                    }
                    _xyz.Add(p);
                    _normal.Add(piece.Normals[i]);
                    _color.Add(shade);
                    _style.Add(new Vector2(2,0));
                }
            }
        }
    }

    void FitVisor(Coachwork lens)
    {
        var face=new Coachwork();
        face.AppendDriver(CurrentDriver!,"Face");
        if(CurrentDriver!.Hair!=3) face.AppendDriver(CurrentDriver,"Hair"+CurrentDriver.Hair);
        var eyes=Install(_head,"Face",face);
        eyes.VisibilityRangeEnd=7;
        eyes.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        var glass=Install(_head,"Visor",lens,new StandardMaterial3D
        {
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled,
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor=new Color(.18f,.47f,.71f,.18f)
        });
        glass.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private Coachwork Suit()
    {
        var m=new Coachwork();
        float width=2*_shoulder+.044f;
        if(CurrentDriver!=null)
        {
            m.AppendDriver(CurrentDriver,"Jacket",DriverBuild,DriverHeight);
            m.AddHarness(DriverBuild,DriverHeight,SuitInk("Accent",Flash));
            m.Beam(new(0,-.217f,0),new(0,-.088f,.011f),.094f,Ink,12);
            return m;
        }
        m.Loft(0,Navy,new(-.148f,width*.76f,-.55f,-.242f),new(-.069f,width,-.603f,-.167f),
            new(.043f,width,-.618f,-.141f),new(.151f,width*.86f,-.574f,-.183f));
        m.Beam(new(0,-.217f,0),new(0,-.088f,.011f),.094f,Ink,12);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*.15f,-.176f,.039f),new(s*.117f,-.182f,-.086f),.073f,HelmetBase);
            m.Beam(new(s*.116f,-.156f,.095f),new(s*.085f,-.174f,-.115f),.071f,.023f,Black);
            m.Beam(new(s*.085f,-.174f,-.115f),new(s*.058f,-.467f,-.154f),.052f,.042f,Black);
            m.Beam(new(s*.087f,-.18f,-.132f),new(s*.071f,-.314f,-.166f),.022f,.018f,SuitInk("Accent",Flash));
            m.Box(s*.078f,-.238f,-.159f,.049f,.035f,.022f,Alloy);
        }
        m.Box(0,-.421f,-.17f,.104f,.069f,.043f,Alloy);
        m.Box(0,-.422f,-.193f,.069f,.036f,.012f,SuitInk("Accent",Flash));
        return m;
    }

    // The last five paint styles before the marking atlas are instrument lamps.
    const uint ShiftLamp=0xfff0f8;
    internal byte RevLights { get; private set; }
    internal static byte LightCount(float rpm)=>rpm switch
    {
        >=.95f=>5, >=.85f=>4, >=.75f=>3, >=.65f=>2, >=.55f=>1, _=>0
    };
    internal void SetRevLights(byte lights)
    {
        if(lights==RevLights) return;
        RevLights=lights;
        _paint.SetShaderParameter("rev_lights",(float)lights);
    }

    private Coachwork SteeringWheel()
    {
        var m=new Coachwork();
        bool formula=_model==CarClass.Formula && _variant!=1;
        Vector3 Rim(int i)
        {
            var (sin,cos)=MathF.SinCos(i*MathF.Tau/32);
            return new(sin*_rim,(formula?Math.Clamp(cos,-.64f,.51f):cos)*_rim,0);
        }
        for(int i=0;i<32;++i) m.Beam(Rim(i),Rim(i+1),.015f,i is 0 or 31 ? HelmetBase : Black,6);
        m.Box(0,0,0,_rim*1.78f,.041f,.021f,Carbon);
        m.Box(0,0,.006f,.117f,.084f,.036f,Ink);
        m.Box(0,.012f,.026f,.077f,.036f,.007f,0x296d72);
        for(uint i=0;i<5;i++) m.Box((i-2f)*.014f,.02f,.031f,.011f,.011f,.006f,ShiftLamp+i);
        for(int s=-1;s<=1;s+=2)
        {
            float x=_rim*s;
            m.Beam(new(s*.041f,0,0),new(s*.013f,formula?-.073f:-_rim,0),.013f,Carbon);
            // Palm, wrapped fingers, thumb and the contrast seam on each glove.
            m.Loft(x,SuitInk("Glove",HelmetBase),new(-.042f,.052f,-.033f,.037f),
                new(-.012f,.077f,-.051f,.054f),new(.043f,.068f,-.046f,.044f));
            for(int j=0;j<4;j++)
                m.Beam(new(x+s*.018f,.033f-.022f*j,-.036f),
                    new(x-s*.02f,.033f-.022f*j,-.036f),.011f,SuitInk(j==0?"Secondary":"Primary",j==0?White:HelmetBase),6);
            m.Beam(new(x,.005f,.023f),new(x-s*.031f,.037f,.005f),.016f,Navy);
            m.Box(x,-.018f,.043f,.042f,.018f,.009f,White);
            m.Box(x-s*.049f,.009f,.026f,.014f,.014f,.019f,Flash);
        }
        return m;
    }

    /// <summary>Steer is normalized. Right turns have positive lateral G, braking has negative longitudinal G.</summary>
    public void PoseDriver(float steer,float lateralG,float longitudinalG,float delta)
    {
        if(_pilot==null) return;
        float dt=Math.Max(0,delta);
        float response=1-MathF.Exp(-14*dt);
        _sideLoad=Mathf.Lerp(_sideLoad,Math.Clamp(lateralG/2.5f,-1,1),response);
        _surge=Mathf.Lerp(_surge,Math.Clamp(longitudinalG/2f,-1,1),response);
        _turn=Mathf.Lerp(_turn,Math.Clamp(steer,-1,1),1-MathF.Exp(-26*dt));
        _suit.Position=new Vector3(-.017f*_sideLoad,0,.012f*_surge);
        _suit.Rotation=new Vector3(.048f*_surge,-.035f*_turn,.058f*_sideLoad);
        _head.Position=new Vector3(-.037f*_sideLoad,-.009f*Math.Abs(_surge),.038f*_surge);
        _head.Rotation=new Vector3(.143f*_surge,-.47f*_turn-.124f*_sideLoad,.173f*_sideLoad);
        _steering.Basis=new Basis(Vector3.Right,_model==CarClass.Truck?-.51f:-.25f)
            * new Basis(Vector3.Back,-1.13f*_turn);
        for(int i=0;i<2;++i)
        {
            int side=i*2-1;
            var shoulder=_suit.Transform*new Vector3(side*_shoulder,-.199f*DriverHeight,-.016f);
            var grip=_steering.Transform*new Vector3(side*_rim,-.009f,.023f);
            var axis=(grip-shoulder).Normalized();
            var pole=_model==CarClass.Formula?new Vector3(.08f*side,-1,.18f):new Vector3(.48f*side,-1,0);
            var bend=(pole-axis*axis.Dot(pole)).Normalized();
            // The elbow follows the grip while both arm segments retain their length.
            float length=(_female?.267f:.284f)*DriverHeight;
            float reach=(grip-shoulder).LengthSquared()*.25f;
            var elbow=(shoulder+grip)*.5f+bend*MathF.Sqrt(Math.Max(0,length*length-reach));
            Sleeve(_arms[i*2],shoulder,elbow);
            Sleeve(_arms[i*2+1],elbow,grip);
        }
    }

    private static void Sleeve(Node3D node,Vector3 start,Vector3 end)
    {
        Vector3 forward=end-start;
        var right=Vector3.Up.Cross(forward).Normalized();
        var up=forward.Cross(right).Normalized();
        node.Transform=new Transform3D(new Basis(right,up,forward),start);
    }
}

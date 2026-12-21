using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    private bool _female;
    private Node3D? _pilot;
    private Node3D _head=null!, _suit=null!, _steering=null!;
    private readonly Node3D[] _arms = new Node3D[4];
    private float _rim, _shoulder, _sideLoad, _surge, _turn;
    private uint HelmetBase => _female ? 0x11eed1u : 0xffc526u;
    private uint Flash => _female ? 0xff3976u : 0xff5726u;
    private const uint Navy = 0x192552;

    /// <summary>Centre of the helmet in the car's local coordinate system.</summary>
    public Vector3 DriverHead => _pilot==null ? Vector3.Zero : _pilot.Transform*_head.Position;

    public void SetDriver(bool female)
    {
        if(_female==female) return;
        _female=female;
        if(_pilot==null) return;
        RemoveChild(_pilot);
        _pilot.QueueFree();
        BuildDriver();
    }

    private void Cabin(Coachwork m)
    {
        // Dark trim below the belt line keeps the outer livery out of the cockpit.
        if(_model==CarClass.Formula)
        {
            if(_variant==2)
                m.Loft(0,Black,new(-.61f,.338f,.483f,.579f),new(-.28f,.51f,.545f,.623f),
                    new(.318f,.531f,.529f,.628f));
            return;
        }
        bool truck=_model==CarClass.Truck;
        bool prototype=!truck && _variant==2;
        (float floor,float roof,float width,float front,float rear,float hoop)=(_model,_variant) switch
        {
            (CarClass.Truck,0)=>(1.427f,2.312f,2.021f,-2.632f,-.89f,-1.192f),
            (CarClass.Truck,1)=>(1.722f,2.298f,1.774f,-.981f,.641f,.32f),
            (CarClass.Truck,_)=>(1.567f,2.594f,1.959f,-2.162f,-.12f,-.294f),
            (CarClass.GT,0)=>(.835f,1.189f,1.362f,-.919f,1.44f,.53f),
            (CarClass.GT,1)=>(.888f,1.244f,1.328f,-.689f,1.474f,.541f),
            (CarClass.ClioCup,_)=>(.873f,1.359f,1.399f,-.738f,1.697f,.524f),
            (CarClass.M2CS,_)=>(.866f,1.28f,1.417f,-.595f,1.306f,.574f),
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
            (CarClass.Truck,0)=>new(-.487f,2.035f,-1.706f),
            (CarClass.Truck,1)=>new(-.453f,2.091f,-.076f),
            _=>new(-.496f,2.175f,-.698f)
        };
        bool formula=_model==CarClass.Formula, truck=_model==CarClass.Truck;
        bool low=formula || _model==CarClass.GT && _variant==2;
        float scale=low && _variant==2 ? .905f : 1;
        _rim=truck?.189f:formula?.129f:.146f;
        _shoulder=_female?.168f:.187f;
        _pilot=new Node3D { Name="Driver", Position=seat, Scale=Vector3.One*scale };
        AddChild(_pilot);
        _sideLoad=_surge=_turn=0;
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
            low ? new Vector3(0,-.124f,-.366f) : new Vector3(0,-.149f,-.411f);
        bucket.Beam(centre,new(0,centre.Y-.059f,centre.Z-.134f),.032f,Carbon);
        Install(_pilot,"Bucket",bucket);
        _head=Install(_pilot,"Helmet",Helmet());
        _suit=Install(_pilot,"Suit",Suit());
        _steering=Install(_pilot,"Wheel",SteeringWheel());
        _steering.Position=centre;
        for(int i=0;i<4;i++)
        {
            var sleeve=new Coachwork();
            bool forearm=i%2==1;
            float radius=(_female?.054f:.062f)*(forearm?.85f:1f);
            sleeve.Beam(new(0,0,-.024f),new(0,0,1.047f),radius,forearm?Navy:HelmetBase);
            sleeve.Beam(new(0,0,.261f),new(0,0,.432f),radius+.001f,forearm?Flash:Navy);
            sleeve.Beam(new(0,0,.471f),new(0,0,.521f),radius+.001f,White);
            if(forearm) sleeve.Beam(new(0,0,.748f),new(0,0,.94f),radius+.003f,HelmetBase);
            _arms[i]=Install(_pilot,"Sleeve"+i,sleeve);
        }
        PoseDriver(0,0,0,0);
    }

    private Coachwork Suit()
    {
        var m=new Coachwork();
        float width=2*_shoulder+.044f;
        m.Loft(0,Navy,new(-.148f,width*.76f,-.55f,-.242f),new(-.069f,width,-.603f,-.167f),
            new(.043f,width,-.618f,-.141f),new(.151f,width*.86f,-.574f,-.183f));
        m.Beam(new(0,-.217f,0),new(0,-.088f,.011f),.094f,Ink,12);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*.15f,-.176f,.039f),new(s*.117f,-.182f,-.086f),.073f,HelmetBase);
            m.Beam(new(s*.116f,-.156f,.095f),new(s*.085f,-.174f,-.115f),.071f,.023f,Black);
            m.Beam(new(s*.085f,-.174f,-.115f),new(s*.058f,-.467f,-.154f),.052f,.042f,Black);
            m.Beam(new(s*.087f,-.18f,-.132f),new(s*.071f,-.314f,-.166f),.022f,.018f,Flash);
            m.Box(s*.078f,-.238f,-.159f,.049f,.035f,.022f,Alloy);
        }
        m.Box(0,-.421f,-.17f,.104f,.069f,.043f,Alloy);
        m.Box(0,-.422f,-.193f,.069f,.036f,.012f,Flash);
        return m;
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
        for(int i=-2;i<=2;++i) m.Box(i*.013f,.02f,.031f,.008f,.009f,.006f,i<1 ? 0x78edc4u : Flash);
        for(int s=-1;s<=1;s+=2)
        {
            float x=_rim*s;
            m.Beam(new(s*.041f,0,0),new(s*.013f,formula?-.073f:-_rim,0),.013f,Carbon);
            // Palm, wrapped fingers, thumb and the contrast seam on each glove.
            m.Loft(x,HelmetBase,new(-.042f,.052f,-.033f,.037f),
                new(-.012f,.077f,-.051f,.054f),new(.043f,.068f,-.046f,.044f));
            for(int j=0;j<4;j++)
                m.Beam(new(x+s*.018f,.033f-.022f*j,-.036f),
                    new(x-s*.02f,.033f-.022f*j,-.036f),.011f,j==0?White:HelmetBase,6);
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
            var shoulder=_suit.Transform*new Vector3(side*_shoulder,-.199f,-.016f);
            var grip=_steering.Transform*new Vector3(side*_rim,-.009f,.023f);
            var axis=(grip-shoulder).Normalized();
            var pole=new Vector3(.48f*side,-1,0);
            var bend=(pole-axis*axis.Dot(pole)).Normalized();
            // The elbow follows the grip while both arm segments retain their length.
            float length=_female?.267f:.284f;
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

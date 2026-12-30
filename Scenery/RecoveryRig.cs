using Godot;
using System;
using System.Collections.Generic;
using Coachwork = TrackLab.RaceCar.Coachwork;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Three-axle recovery lorry. The deck centre is (0, 1.22, 1.25) and forward is -Z.</summary>
public partial class RecoveryRig : Node3D
{
    public const float Deck=1.22f, SlingDrop=2.4f;
    // Keep the spreader below the hook clear of the tallest roof attachments.
    internal static float HookHeight(CarClass car)=>car switch {
        CarClass.MonsterTruck=>4.20f, CarClass.Truck=>3.89f, _=>SlingDrop+.31f
    };
    private const float Radius=.527f;
    private const float Front=-4.012f, Rear1=2.351f, Rear2=3.862f, HalfTrack=1.153f;
    private const float Wheelbase=(Rear1+Rear2)*.5f-Front;
    public int Fleet { get; init; }
    public const int FleetCount=5;
    private uint Paint=>Fleet switch { 1=>0xe84226u, 2=>0x0d73b6u, 3=>0xf0f6efu, 4=>0x13346cu, _=>0xffb511u };
    private uint Stripe=>Fleet switch { 1=>0xffdb29u, 2=>0xa7fb38u, 3=>0x07ad93u, 4=>0xffcf33u, _=>0xf03c26u };
    private const uint Amber=0xff7319, Cream=0xfffae7;
    private const uint Ink=0x17202b, Iron=0x343e48, Silver=0xc4cfd3, Glass=0x15344a;
    private const uint Light=0xe9fcff, Tail=0xff2816, Black=0x0b121d;
    private readonly List<Node3D> wheels=new(6);
    internal IReadOnlyList<Node3D> Wheels=>wheels;
    private readonly List<Node3D> rotors=new(2);
    private readonly float[] beaconPower=new float[2];
    private static readonly Color BeaconColour=new("ff790b");
    private readonly List<ShaderMaterial> flashes=new(2);
    private readonly MeshInstance3D[] slings=new MeshInstance3D[4], ends=new MeshInstance3D[4];
    private readonly MeshInstance3D[] spreader=new MeshInstance3D[4];
    private MeshInstance3D jib=null!, inner=null!, outer=null!, piston=null!, cylinder=null!;
    private MeshInstance3D hinge=null!, sheave=null!, cable=null!, pulley=null!;
    private MeshInstance3D bed=null!;
    private readonly MeshInstance3D[] ties=new MeshInstance3D[4];
    internal Transform3D BedPose=>bed.Transform;
    internal bool Secured=>ties[0].Visible;
    internal Vector3 HookPosition=>pulley.Position;
    internal bool SlingsAttached=>slings[0].Visible;
    private float spin, time;
    private readonly float[] roll=new float[6];
    private readonly Vector3[] lastContact=new Vector3[6];
    private V lastPoint, lastHeading;
    private bool inPit;
    private float steering, pitch, speed;
    private readonly ShaderMaterial finish=new();
    // Keep the original wrappers through native child teardown, including
    // the short-lived truck shown under the covered opening frames.
    private readonly List<Resource> resources=new(64);

    public override void _Ready()
    {
        finish.Shader=RaceCar.SharedShader(this,"_tracklab_carrier_paint","""
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            void fragment() {
                vec3 n=normalize(mat3(INV_VIEW_MATRIX)*NORMAL);
                vec3 v=normalize(mat3(INV_VIEW_MATRIX)*VIEW);
                if(dot(n,v)<0.) n=-n;
                vec3 sun=normalize(vec3(-.6,.9,-.35));
                vec3 reflected=reflect(-v,n);
                float diff=max(0.,dot(n,sun));
                float sky=smoothstep(-.05,.17,reflected.y);
                vec3 rgb=COLOR.rgb*(.64+.26*diff+.13*n.y);
                rgb+=vec3(.87,.94,1.)*(pow(max(0.,dot(reflected,sun)),32.)*.48+.038*sky);
                if(UV.x>.5 && UV.x<1.5) rgb+=vec3(.66,.83,.97)*(.23*sky+.21*pow(1.-abs(dot(n,v)),2.));
                if(UV.x>3.5) rgb=vec3(1.,.98,.85);
                ALBEDO=OUTPUT_IS_SRGB?rgb:pow(rgb,vec3(2.2));
            }
            """);
        var body=new Coachwork();
        Cab(body);
        Flatbed(body);
        FleetEquipment(body);
        AddMesh(body,"Recovery");
        var tire=RaceCar.Tire(Radius,.384f);
        resources.Add(tire);
        foreach(float z in new[] {Front,Rear1,Rear2})
        for(int s=-1;s<=1;s+=2)
        {
            var wheel=new MeshInstance3D
            {
                Mesh=tire,MaterialOverride=finish,Position=new Vector3(s*HalfTrack,Radius,z)
            };
            wheels.Add(wheel);
            AddChild(wheel);
        }
        BuildCrane();
        Lights();
        Animate(0,0,Vector3.Zero,1,2);
    }

    private MeshInstance3D AddMesh(Coachwork data,string name)
    {
        var shape=data.Mesh();
        resources.Add(shape);
        var node=new MeshInstance3D { Name=name,Mesh=shape,MaterialOverride=finish };
        AddChild(node);
        return node;
    }

    private void Cab(Coachwork m)
    {
        m.Box(0,.622f,-.15f,1.67f,.519f,10.297f,Ink);
        m.Loft(0,Paint,new(-5.548f,2.424f,.266f,1.46f,.91f),new(-5.31f,2.676f,.241f,1.588f,.932f),
            new(-4.578f,2.649f,.308f,1.615f,.918f));
        m.Box(0,.912f,-3.351f,2.586f,1.178f,.203f,Paint);
        m.Loft(0,Paint,new(-5.388f,2.603f,1.16f,1.721f,.939f),new(-4.46f,2.671f,1.103f,1.818f,.921f),
            new(-3.177f,2.529f,1.097f,1.836f,.93f));
        m.Loft(0,Glass,new(-5.37f,2.432f,1.659f,1.745f),new(-5.066f,2.534f,1.67f,3.049f,.921f),
            new(-3.559f,2.531f,1.709f,3.08f,.925f),new(-3.29f,2.327f,1.711f,2.933f));
        m.Loft(0,Cream,new(-5.233f,2.412f,2.964f,3.173f,.932f),new(-4.873f,2.548f,3.013f,3.346f,.942f),
            new(-3.342f,2.531f,3.028f,3.367f,.943f),new(-3.159f,2.449f,2.842f,3.221f,.951f));
        m.Box(0,2.401f,-3.257f,2.364f,1.467f,.196f,Paint);
        m.Box(0,2.375f,-3.149f,1.358f,.656f,.058f,Glass);
        m.Box(0,3.067f,-5.226f,2.448f,.221f,.104f,Ink);
        m.Box(0,3.393f,-4.491f,2.291f,.11f,.368f,Ink);
        m.Box(0,3.486f,-4.491f,1.318f,.127f,.322f,Silver);
        m.Box(0,3.501f,-4.491f,.411f,.139f,.341f,Ink);
        m.Box(0,.335f,-5.546f,2.658f,.251f,.186f,Iron);
        m.Box(0,1.044f,-5.549f,1.713f,.878f,.09f,Black);
        for(int i=0;i<6;i++) m.Box(0,.699f+i*.133f,-5.609f,1.623f,.046f,.06f,Iron);
        m.Box(0,1.045f,-5.651f,.462f,.2f,.032f,Silver);
        m.Box(0,.355f,-5.646f,.588f,.136f,.031f,Cream);
        m.Beam(new(0,1.703f,-5.382f),new(0,3.059f,-5.097f),.032f,Ink);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*1.202f,1.674f,-5.34f),new(s*1.172f,3.086f,-5.057f),.085f,Paint);
            m.Beam(new(s*1.24f,1.682f,-3.813f),new(s*1.146f,3.103f,-3.788f),.105f,Paint);
            m.Beam(new(s*.176f,1.743f,-5.384f),new(s*.921f,1.913f,-5.346f),.023f,Black);
            m.Beam(new(s*.811f,1.689f,-5.377f),new(s*.57f,1.827f,-5.371f),.018f,Iron);
            m.Beam(new(s*1.189f,1.768f,-4.97f),new(s*1.483f,1.947f,-4.952f),.044f,Iron);
            m.Beam(new(s*1.18f,2.763f,-4.978f),new(s*1.478f,2.651f,-4.965f),.039f,Iron);
            m.Box(s*1.488f,2.284f,-4.95f,.216f,.824f,.224f,Black);
            m.Box(s*1.488f,2.341f,-4.823f,.174f,.59f,.043f,Glass);
            m.Box(s*1.489f,1.992f,-4.828f,.177f,.099f,.043f,Silver);
            m.Box(s*1.052f,.875f,-5.55f,.378f,.424f,.101f,Ink);
            m.Box(s*1.052f,.939f,-5.619f,.307f,.163f,.048f,Light);
            m.Box(s*1.052f,.755f,-5.613f,.306f,.069f,.046f,Amber);
            m.Box(s*1.316f,1.58f,-4.274f,.043f,.117f,1.598f,Cream);
            m.Box(s*1.327f,1.451f,-4.291f,.044f,.095f,1.585f,Stripe);
            m.Box(s*1.339f,1.725f,-3.878f,.031f,.048f,.255f,Black);
            for(int j=0;j<3;j++)
            {
                m.Box(s*1.303f,.388f+j*.225f,-4.858f,.169f,.058f,.473f,Silver);
                m.Box(s*(.611f+.228f*j),3.051f,-5.288f,.159f,.067f,.021f,Light);
            }
            for(int j=0;j<16;j++)
            {
                Vector3 Arch(float a)=>new(s*1.332f,Radius+.621f*MathF.Sin(a),Front+.621f*MathF.Cos(a));
                m.Beam(Arch(j*MathF.PI/16),Arch((j+1)*MathF.PI/16),.072f,Iron,6);
            }
        }
    }

    private void FleetEquipment(Coachwork m)
    {
        if(Fleet==3)
        {
            // Circuit service cab with a swept roof fairing and deep skirts.
            m.Loft(0,Paint,new(-4.29f,2.29f,3.14f,3.34f),new(-3.85f,2.43f,3.17f,3.73f),
                new(-3.28f,2.46f,3.14f,3.91f));
            for(int s=-1;s<=1;s+=2)
            {
                m.Box(s*1.398f,.67f,-.79f,.081f,.77f,3.58f,Paint);
                m.Box(s*1.442f,.51f,-.78f,.029f,.19f,3.54f,Stripe);
                for(int i=0;i<5;i++)
                    m.Box(s*1.453f,.78f,-.2f+i*.119f,.035f,.19f,.048f,Iron);
                m.Box(s*1.35f,1.42f,-4.26f,.041f,.15f,1.88f,Stripe);
            }
        }
        else if(Fleet==4)
        {
            // Night recovery truck with a raised light bar and a front winch.
            m.Box(0,3.62f,-3.84f,2.47f,.27f,.32f,Iron);
            for(int j=-3;j<=3;j++)
                m.Box(j*.325f,3.62f,-4.018f,.28f,.18f,.049f,j%2==0?Light:Amber);
            m.Box(0,.62f,-5.78f,1.07f,.56f,.44f,Iron);
            m.Beam(new(-.39f,.64f,-6f),new(.39f,.64f,-6f),.117f,Silver,12);
            for(int s=-1;s<=1;s+=2)
            {
                m.Beam(new(s*1.1f,3.2f,-3.84f),new(s*1.1f,3.73f,-3.84f),.056f,Iron);
                m.Beam(new(s*1.26f,.42f,-5.64f),new(s*.55f,.42f,-5.95f),.085f,Stripe);
                m.Beam(new(s*1.33f,.98f,-2.93f),new(s*1.33f,3.72f,-2.93f),.102f,Iron);
            }
        }
        else if(Fleet==1)
        {
            // Heavy rescue. Raised air intake, paired exhaust stacks, grille
            // protection and four inset work lamps across the cab brow.
            m.Loft(0,Paint,new(-5.04f,2.1f,3.21f,3.34f),new(-4.76f,2.29f,3.26f,3.49f),
                new(-3.39f,2.36f,3.27f,3.84f));
            m.Box(0,3.53f,-3.39f,2.35f,.48f,.05f,Ink);
            for(int j=0;j<4;j++) m.Box(0,3.37f+.106f*j,-3.35f,2.22f,.041f,.06f,Iron);
            for(int s=-1;s<=1;s+=2)
            {
                m.Beam(new(s*1.23f,1.14f,-3.08f),new(s*1.23f,3.91f,-3.08f),.104f,Silver,12);
                m.Beam(new(s*1.23f,3.91f,-3.08f),new(s*1.29f,4.02f,-3.08f),.109f,Ink,12);
                m.Beam(new(s*.75f,.29f,-5.75f),new(s*.75f,1.57f,-5.75f),.064f,Silver);
                m.Beam(new(s*.75f,.4f,-5.76f),new(s*1.31f,.4f,-5.54f),.06f,Silver);
                for(int j=0;j<2;j++)
                {
                    m.Box(s*(.29f+j*.52f),3.14f,-5.31f,.39f,.21f,.16f,Ink);
                    m.Box(s*(.29f+j*.52f),3.14f,-5.405f,.32f,.14f,.041f,Light);
                }
            }
            for(int j=0;j<3;j++)
                m.Beam(new(-.75f,.52f+j*.48f,-5.75f),new(.75f,.52f+j*.48f,-5.75f),.047f,Silver);
        }
        else if(Fleet==2)
        {
            // Rapid response carrier with a roof rack, recovery cases,
            // illuminated visor, side lockers and a front winch fairlead.
            m.Box(0,3.144f,-5.268f,2.65f,.124f,.49f,Paint);
            m.Box(0,3.17f,-5.524f,2.43f,.045f,.035f,Stripe);
            m.Box(0,.39f,-5.71f,1.21f,.34f,.33f,Ink);
            m.Box(0,.42f,-5.89f,.52f,.18f,.068f,Silver);
            m.Box(0,.42f,-5.93f,.39f,.075f,.038f,Black);
            for(int j=0;j<3;j++) m.Box(0,3.39f,-3.38f-j*.34f,2.34f,.069f,.075f,Iron);
            for(int s=-1;s<=1;s+=2)
            {
                m.Box(s*1.13f,3.48f,-3.71f,.074f,.2f,.96f,Ink);
                m.Box(s*.548f,3.588f,-3.719f,1.02f,.344f,.735f,Paint);
                m.Box(s*.548f,3.765f,-3.719f,1.038f,.065f,.748f,Ink);
                for(int j=0;j<2;j++) m.Box(s*(.25f+j*.59f),3.61f,-3.719f,.07f,.4f,.77f,Stripe);
                m.Box(s*1.403f,.45f,-.48f,.038f,.165f,2.98f,Paint);
                m.Box(s*1.423f,.48f,-.48f,.022f,.049f,2.98f,Stripe);
            }
        }
    }

    private void Flatbed(Coachwork m)
    {
        var top=new Coachwork();
        top.Box(0,1.102f,1.25f,2.868f,.194f,7.83f,Iron);
        top.Box(0,1.206f,1.25f,2.826f,.024f,7.789f,Ink);
        m.Box(0,.722f,5.021f,2.596f,.635f,.319f,Paint);
        m.Box(0,.406f,5.213f,2.719f,.182f,.134f,Silver);
        m.Box(0,.694f,5.194f,.613f,.172f,.036f,Cream);
        for(int i=-5;i<=5;i++)
            top.Box(i*.241f,1.215f,1.257f,.025f,.012f,7.61f,Iron);
        for(int s=-1;s<=1;s+=2)
        {
            top.Box(s*1.409f,1.171f,1.243f,.083f,.129f,7.817f,Paint);
            top.Box(s*1.438f,1.043f,1.234f,.027f,.134f,7.816f,Cream);
            for(int j=0;j<18;j++)
            {
                float x=s*1.455f, z=-2.64f+j*.431f;
                top.Quad(new(x,.977f,z),new(x,.977f,z+.213f),new(x,1.111f,z+.35f),new(x,1.111f,z+.139f),Stripe);
                if((j%3)==0) top.Box(s*1.461f,1.164f,z+.141f,.032f,.046f,.154f,Amber);
            }
            m.Box(s*1.079f,.66f,-.48f,.563f,.665f,3.057f,Iron);
            for(int j=0;j<3;j++)
            {
                float z=-1.482f+j*1.005f;
                m.Box(s*1.352f,.661f,z,.078f,.595f,.956f,Silver);
                m.Box(s*1.396f,.79f,z,.038f,.103f,.209f,Black);
                m.Box(s*1.417f,.793f,z,.022f,.046f,.135f,Silver);
            }
            m.Box(s*1.13f,.64f,-2.323f,.508f,.828f,.422f,Paint);
            m.Box(s*1.137f,.24f,-2.329f,.561f,.141f,.505f,Ink);
            for(int j=0;j<4;j++) m.Box(s*1.391f,.41f+.16f*j,-2.321f,.029f,.074f,.373f,Ink);
            m.Box(s*1.178f,.565f,4.545f,.447f,.843f,.067f,Black);
            m.Box(s*1.153f,.908f,5.184f,.607f,.17f,.083f,Ink);
            m.Box(s*1.069f,.914f,5.239f,.306f,.119f,.035f,Tail);
            m.Box(s*1.327f,.912f,5.241f,.141f,.116f,.032f,Amber);
            m.Box(s*1.384f,1.003f,3.088f,.101f,.169f,2.869f,Iron);
            for(int j=0;j<4;j++)
            {
                float x=s*(.038f+j*.302f);
                m.Quad(new(x,.513f,5.192f),new(x+s*.156f,.513f,5.192f),
                    new(x+s*.326f,.807f,5.192f),new(x+s*.17f,.807f,5.192f),Stripe);
            }
        }
        bed=AddMesh(top,"SlidingBed");
        for(int i=0;i<ties.Length;i++)
        {
            ties[i]=Bar("RatchetStrap"+i,.058f,.024f,Amber);
            ties[i].Hide();
        }
    }

    // Pivot about the rear roller, then slide the bed within the checked
    // 5.5 m tail envelope. Clamps are only fitted after the crane unloads.
    internal void SetBed(float amount,bool secure,float width,float length)
    {
        var axis=new Vector3(0,Deck,5.17f);
        var tilt=new Basis(Vector3.Right,amount*(.038f+.003f*Fleet));
        bed.Transform=new Transform3D(tilt,axis-tilt*axis+Vector3.Back*(.22f*amount));
        for(int i=0;i<4;i++)
        {
            if(!secure) { ties[i].Hide(); continue; }
            int side=i%2==0?-1:1, end=i<2?-1:1;
            var rail=new Vector3(side*1.38f,Deck,RecoveryPath.DeckOffset+end*(length+.24f));
            var eye=new Vector3(side*width*.91f,Deck+.32f,RecoveryPath.DeckOffset+end*length*.68f);
            Stretch(ties[i],rail,eye);
        }
    }

    private MeshInstance3D Bar(string name,float width,float height,uint color)
    {
        var m=new Coachwork();
        if(height>0) m.Box(0,0,.5f,width,height,1,color);
        else m.Beam(Vector3.Zero,Vector3.Back,width,color);
        return AddMesh(m,name);
    }

    private static void Stretch(Node3D bar,Vector3 a,Vector3 b)
    {
        var axis=b-a;
        bar.Visible=axis.LengthSquared()>.00001f;
        if(!bar.Visible) return;
        var right=(Math.Abs(axis.Normalized().Y)>.995f?Vector3.Forward:Vector3.Up).Cross(axis).Normalized();
        bar.Transform=new Transform3D(new Basis(right,axis.Cross(right).Normalized(),axis),a);
    }

    private static readonly Vector3 Mast=new(0,2.284f,-2.678f);

    private void BuildCrane()
    {
        var baseFrame=new Coachwork();
        baseFrame.Box(0,1.237f,-2.683f,2.448f,.306f,.79f,Iron);
        baseFrame.Beam(new(0,1.384f,-2.683f),new(0,1.617f,-2.683f),.421f,Ink,18);
        baseFrame.Beam(new(0,1.614f,-2.683f),Mast,.308f,Paint,14);
        baseFrame.Beam(Mast-Vector3.Right*.408f,Mast+Vector3.Right*.408f,.226f,Iron,12);
        for(int s=-1;s<=1;s+=2)
        {
            baseFrame.Box(s*.903f,1.718f,-2.72f,.433f,.667f,.569f,Paint);
            baseFrame.Box(s*.909f,1.84f,-2.417f,.325f,.221f,.038f,Black);
            for(int j=0;j<3;j++)
                baseFrame.Box(s*(.818f+j*.094f),1.839f,-2.383f,.051f,.063f,.032f,j==0?Tail:Cream);
        }
        AddMesh(baseFrame,"Turntable");
        jib=Bar("Boom",.394f,.443f,Paint);
        inner=Bar("BoomSleeve",.325f,.36f,Paint);
        outer=Bar("Extension",.238f,.256f,Iron);
        cylinder=Bar("Cylinder",.096f,0,Iron);
        piston=Bar("Piston",.058f,0,Silver);
        cable=Bar("Hoist",.026f,0,Black);
        MeshInstance3D Joint(string name,float radius)
        {
            var m=new Coachwork();
            m.Beam(new(-radius,0,0),new(radius,0,0),radius,Ink,12);
            m.Beam(new(-radius-.033f,0,0),new(radius+.033f,0,0),radius*.64f,Silver,12);
            return AddMesh(m,name);
        }
        hinge=Joint("Hinge",.264f);
        sheave=Joint("Tip",.181f);
        var hook=new Coachwork();
        hook.Box(0,.077f,0,.303f,.293f,.223f,Paint);
        hook.Box(0,.127f,0,.313f,.084f,.236f,Black);
        hook.Beam(new(0,-.106f,0),new(0,-.259f,0),.059f,Iron);
        pulley=AddMesh(hook,"Hook");
        for(int i=0;i<4;i++)
        {
            slings[i]=Bar("Sling"+i,.051f,.029f,Amber);
            spreader[i]=Bar("Spreader"+i,.071f,.082f,Paint);
            ends[i]=Bar("Clamp"+i,.128f,.113f,Iron);
        }
    }

    // Soft translucent volumes keep the beams visible on the GL renderer.
    // The road and car shaders only consume directional light. Draw the
    // visible beams, pools and halos here without forcing new spot and omni
    // light shader variants on the entire circuit when the truck appears.
    private void Lights()
    {
        var shader=RaceCar.SharedShader(this,"_tracklab_carrier_lighting","""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
            uniform vec3 tint;
            uniform float power=1.;
            uniform int mode=0;
            void fragment(){
                float coverage;
                if(mode==0){
                    float distance_to_center=length(UV*2.-1.);
                    coverage=1.-smoothstep(.15,1.,distance_to_center);
                } else if(mode==1){
                    coverage=pow(abs(dot(normalize(NORMAL),normalize(VIEW))),2.)*pow(1.-UV.y,1.6);
                } else {
                    coverage=pow(abs(dot(normalize(NORMAL),normalize(VIEW))),4.);
                }
                ALBEDO=OUTPUT_IS_SRGB?tint:pow(tint,vec3(2.2));
                ALPHA=clamp(power*coverage,0.,1.);
            }
            """);
        ShaderMaterial Glow(Vector3 colour,float strength,int mode)
        {
            var mat=new ShaderMaterial { Shader=shader };
            mat.SetShaderParameter("tint",colour);
            mat.SetShaderParameter("power",strength);
            mat.SetShaderParameter("mode",mode);
            return mat;
        }
        void Sprite(Node3D parent,Mesh mesh,Vector3 point,ShaderMaterial material,float tilt=0)
        {
            resources.Add(mesh);
            resources.Add(material);
            parent.AddChild(new MeshInstance3D
            {
                Mesh=mesh,Position=point,MaterialOverride=material,
                Rotation=new Vector3(tilt,0,0),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        void Beam(Node3D parent,Vector3 point,float length,float width,float down,ShaderMaterial glow)
        {
            var angle=MathF.PI*.5f-down;
            var cone=new CylinderMesh { TopRadius=.077f,BottomRadius=width,Height=length,
                RadialSegments=18,CapBottom=false,CapTop=false,Rings=1 };
            Sprite(parent,cone,point+new Basis(Vector3.Right,angle)*Vector3.Down*(length*.5f),glow,angle);
        }
        Sprite(this,new PlaneMesh { Size=new Vector2(4.79f,15.3f) },new(0,.048f,0),
            Glow(new(.028f,.033f,.042f),.94f,0));
        var amber=new Vector3(1,.486f,.039f);
        var white=new Vector3(1,.962f,.762f);
        for(int s=-1;s<=1;s+=2)
        {
            var light=new Vector3(s*1.056f,.94f,-5.684f);
            Beam(this,light,7.63f,1.337f,.149f,Glow(white,.207f,1));
            Sprite(this,new PlaneMesh { Size=new Vector2(3.43f,9.52f) },new(s*1.076f,.059f,-10.137f),
                Glow(white,.33f,0));
            Sprite(this,new SphereMesh {Radius=.32f, Height=.64f},light,Glow(white,.34f,2));
            var post=new Vector3(s*.911f,3.588f,-4.491f);
            var rotor=new Node3D {Position=post};
            AddChild(rotor);rotors.Add(rotor);
            var lens=new Coachwork();
            lens.Beam(post-Vector3.Up*.124f,post+Vector3.Up*.148f,.153f,Amber,16);
            lens.Beam(post+Vector3.Up*.143f,post+Vector3.Up*.166f,.139f,Amber,16);
            AddMesh(lens,"Beacon"+(s+1));
            var halo=Glow(amber,.71f,2);
            flashes.Add(halo);
            Sprite(rotor,new SphereMesh { Radius=.483f,Height=.966f },Vector3.Zero,halo);
            Beam(rotor,Vector3.Zero,4.225f,.721f,.12f,Glow(amber,.19f,1));
            Sprite(rotor,new PlaneMesh { Size=new Vector2(3.74f,5.58f) },new(0,-3.521f,-4.02f),
                Glow(amber,.221f,0));
        }
    }

    /// <summary>The two cab lamps, deck tails and alternating amber beacons.</summary>
    public void CollectLensLights(Action<Vector3,Vector3,Color,float,float> emit)
    {
        if(!IsVisibleInTree()) return;
        var pose=GlobalTransform;
        var forward=-pose.Basis.Z.Normalized();
        for(int i=0;i<rotors.Count;i++)
        {
            int s=i==0?-1:1;
            // Front and rear lens boxes in Cab and Flatbed, just outside the glass.
            emit(pose*new Vector3(s*1.052f,.939f,-5.647f),forward,new(1,.98f,.85f),1,.126f);
            emit(pose*new Vector3(s*1.069f,.914f,5.2605f),-forward,new(1,.157f,.086f),.32f,.108f);
            emit(rotors[i].GlobalPosition,Vector3.Zero,BeaconColour,beaconPower[i],.153f);
        }
    }

    // Called after placing the live carrier, before attaching its load.
    // Never integrate distance across the cut from the circuit to the pits.
    internal float Drive(float dt,V heading,CircuitWorld terrain,bool pit,Func<V,float>? deckHeight=null)
    {
        var point=new V(Position.X,Position.Z);
        bool cut=lastHeading==default || inPit!=pit || dt<=0;
        float distance=cut?0:V.Distance(point,lastPoint);
        float velocity=distance>0?distance/dt:0;
        float turn=MathF.Atan2(V.Dot(heading,SurfaceMap.Right(lastHeading)),V.Dot(heading,lastHeading));
        float curvature=distance>.001f?turn/distance:0;
        // The narrowest approach allows a 1.6 m half-width including the mirrors.
        // Limit the inside front tyre to this envelope at full lock.
        steering=cut?0:float.Lerp(steering,Math.Clamp(curvature,-.065f,.065f),1-MathF.Exp(-14*dt));
        float acceleration=cut || speed==0?0:(velocity-speed)/dt;
        pitch=cut?0:float.Lerp(pitch,Math.Clamp(acceleration*.001f,-.008f,.008f),1-MathF.Exp(-9*dt));
        // A bridge shares its plan coordinates with the lake or lower road.
        // Keep suspension and roll on the same deck as the carrier body.
        float Floor(V spot)=>deckHeight?.Invoke(spot)??terrain.HeightAt(spot);
        var lateral=SurfaceMap.Right(heading)*HalfTrack;
        float bank=Floor(point+lateral)-Floor(point-lateral);
        Rotation=new(Rotation.X+pitch,Rotation.Y,MathF.Atan2(bank,2*HalfTrack));
        var pose=Transform;
        Span<float> travel=stackalloc float[6];
        float lift=0;
        for(int i=0;i<wheels.Count;i++)
        {
            var axle=wheels[i].Position;
            var ground=pose*new Vector3(axle.X,0,axle.Z);
            float height=Floor(new V(ground.X,ground.Z))-(pit?.1f:0);
            travel[i]=(height-ground.Y)/pose.Basis.Y.Y;
            lift=Math.Max(lift,travel[i]-.05f);
            // Measure each wheel's own path, including the slope. Suspension
            // travel and steering at a standstill must not spin the wheels.
            ground.Y=height;
            if(distance>0)
                roll[i]=(roll[i]-ground.DistanceTo(lastContact[i])/Radius)%MathF.Tau;
            lastContact[i]=ground;
        }
        // After 5 cm of bump travel raise the chassis over the crest rather
        // than letting the tyre pass through the arch.
        lift=Math.Min(lift,.1f);
        Position+=Vector3.Up*(lift*pose.Basis.Y.Y);
        for(int i=0;i<wheels.Count;i++)
        {
            var wheel=wheels[i];
            var axle=wheel.Position;
            wheel.Position=new(axle.X,Radius+Math.Clamp(travel[i]-lift,-.16f,.05f),axle.Z);
            // Ackermann steering about the middle of the tandem rear axles.
            float angle=axle.Z==Front?MathF.Atan2(Wheelbase*steering,1-axle.X*steering):0;
            wheel.Basis=new Basis(Vector3.Up,-angle)*new Basis(Vector3.Right,roll[i]);
        }
        lastPoint=point;
        lastHeading=heading;
        inPit=pit;
        speed=velocity;
        return velocity;
    }

    public void Animate(float dt,float metres,Vector3 hookLocal,float halfWidth,float halfLength,RaceCar? load=null,float extension=1)
    {
        if(jib==null) return;
        if(lastHeading==default)
        {
            spin=(spin-metres/Radius)%MathF.Tau;
            foreach(var wheel in wheels) wheel.Rotation=new(spin,0,0);
        }
        time=(time+dt)%20;
        for(int i=0;i<rotors.Count;i++)
        {
            float phase=time*MathF.Tau*(1.95f+.22f*(Fleet%3))+i*MathF.PI;
            rotors[i].Rotation=new(0,phase,0);
            float flash=MathF.Pow(Math.Max(0,MathF.Cos(phase)),5);
            beaconPower[i]=(.46f+flash*6.4f)/6.86f;
            flashes[i].SetShaderParameter("power",.17f+flash*.77f);
        }
        bool active=hookLocal!=Vector3.Zero && load!=null;
        var hook=active?hookLocal:new Vector3(1.05f,2.41f,-2.68f);
        var tip=active?hook+Vector3.Up*Math.Max(.79f,4.45f-hook.Y):new Vector3(1.054f,3.162f,-2.681f);
        var reach=tip-Mast;
        var elbow=active?new Vector3(Mast.X+reach.X*.26f,tip.Y+.631f,Mast.Z+reach.Z*.26f):
            new Vector3(-.861f,3.748f,-2.681f);
        // Swing clear of the cab before lowering the pulley onto the load.
        // Retract on the same arc after securing it. No straps in free air.
        if(active && extension<1)
        {
            hook=new Vector3(1.05f,2.41f,-2.68f).Lerp(hook,extension);
            tip=new Vector3(1.054f,3.162f,-2.681f).Lerp(tip,extension);
            elbow=new Vector3(-.861f,3.748f,-2.681f).Lerp(elbow,extension);
            var arc=Vector3.Up*(3.6f*extension*(1-extension));
            hook+=arc;
            tip+=arc;
            elbow+=arc;
            reach=tip-Mast;
            active=false;
        }
        float yaw=MathF.Atan2(reach.X,reach.Z);
        var direction=new Vector3(MathF.Sin(yaw),0,MathF.Cos(yaw));
        hinge.Position=elbow;sheave.Position=tip;
        hinge.Rotation=sheave.Rotation=new(0,yaw,0);
        Stretch(jib,Mast,elbow);
        Stretch(inner,elbow,elbow.Lerp(tip,.603f));
        Stretch(outer,elbow.Lerp(tip,.563f),tip);
        var pin=Mast+direction*.362f-Vector3.Up*.443f;
        var rodEnd=Mast.Lerp(elbow,.683f)+direction*.168f;
        Stretch(cylinder,pin,pin.Lerp(rodEnd,.612f));
        Stretch(piston,pin.Lerp(rodEnd,.596f),rodEnd);
        Stretch(cable,tip,hook+Vector3.Up*.126f);
        pulley.Position=hook;
        Span<Vector3> eyes=stackalloc Vector3[4];
        var pose=Transform3D.Identity;
        if(active)
        {
            load!.LiftEyes(eyes);
            pose=Transform.AffineInverse()*load.Transform;
        }
        for(int i=0;i<4;i++)
        {
            if(!active)
            {
                slings[i].Hide();spreader[i].Hide();ends[i].Hide();
                continue;
            }
            float side=(i%2==0?-1:1), end=(i<2?-1:1);
            // The damaged chassis can be almost perpendicular to the deck.
            // Keep each clamp fixed to its sill while the crane turns it.
            var eye=eyes[i];
            var corner=pose*new Vector3(side*Math.Max(halfWidth,side*eye.X+.12f),eye.Y,eye.Z);
            var mount=hook+pose.Basis*new Vector3(side*halfWidth,-.219f,end*halfLength*.54f);
            Stretch(spreader[i],hook-Vector3.Up*.186f,mount);
            Stretch(slings[i],mount,corner);
            Stretch(ends[i],corner,pose*(eye-Vector3.Right*side*.035f));
        }
    }
}

using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // Squared-off fastback, side pipes, inset round lamps and a short kick-up at the tail.
    private static void Fastback(Coachwork m)
    {
        m.Loft(0,Red,new(-2.307f,1.681f,.176f,.706f,.938f),new(-2.092f,1.813f,.113f,.789f,.91f),
            new(-1.782f,1.843f,.121f,.817f,.929f));
        m.Loft(0,Red,new(-1.801f,1.361f,.194f,.816f,.984f),new(-.474f,1.412f,.131f,.862f,.977f),
            new(1.002f,1.364f,.127f,.889f,.97f),new(1.79f,1.366f,.158f,.883f,.97f));
        m.Box(0,.499f,-.015f,1.806f,.686f,2.029f,Red);
        m.Loft(0,Red,new(1.743f,1.863f,.138f,.881f,.921f),new(2.01f,1.85f,.123f,.874f,.91f),
            new(2.245f,1.732f,.212f,.844f,.929f));
        m.Windows.Loft(0,Glass,new(-.773f,1.498f,.812f,.846f),new(-.23f,1.461f,.808f,1.278f,.843f),
            new(.557f,1.48f,.814f,1.281f,.84f),new(1.805f,1.523f,.832f,.855f,.91f));
        m.Loft(0,Red,new(-.284f,1.241f,1.224f,1.28f,.934f),new(-.136f,1.253f,1.251f,1.329f,.895f),
            new(.613f,1.256f,1.241f,1.321f,.923f),new(.841f,1.299f,1.158f,1.242f,.945f));
        m.Box(0,1.334f,.213f,.689f,.015f,.511f,White);
        Number(m,new(0,1.345f,.212f),Vector3.Right,Vector3.Back,.407f);
        m.Front.Box(0,.112f,-2.163f,1.833f,.063f,.382f,Carbon);
        m.Front.Box(0,.539f,-2.307f,1.629f,.271f,.052f,Alloy);
        m.Front.Box(0,.543f,-2.337f,1.59f,.249f,.028f,Ink);
        m.Front.Box(0,.355f,-2.33f,1.745f,.068f,.052f,Detail);
        m.Front.Box(0,.235f,-2.308f,.866f,.108f,.041f,Black);
        for(int i=0;i<4;i++) m.Front.Box(0,.452f+.058f*i,-2.357f,.947f,.012f,.02f,Carbon);
        m.Loft(0,Wine,new(-1.619f,.699f,.793f,.933f),new(-.773f,.583f,.832f,.861f));
        m.Box(0,.885f,-1.621f,.528f,.076f,.027f,Black);
        m.Rear.Beam(new(0,.83f,2.093f),new(0,.953f,2.326f),1.781f,.092f,Red);
        m.Rear.Box(0,.973f,2.319f,1.807f,.048f,.052f,Detail);
        m.Box(0,.61f,2.264f,1.621f,.266f,.062f,Ink);
        m.Box(0,.519f,2.302f,.431f,.116f,.031f,Alloy);
        m.Box(0,.351f,2.268f,1.768f,.082f,.083f,Carbon);
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.41f,.98f,.335f,.767f,.139f);
            Arch(m,s,1.38f,.98f,.335f,.785f,.139f);
            m.Loft(s*.797f,Red,new(-1.936f,.253f,.721f,.801f),new(-1.768f,.371f,.742f,.859f),
                new(-1.061f,.374f,.737f,.874f),new(-.77f,.242f,.73f,.859f));
            m.Loft(s*.789f,Red,new(.786f,.24f,.694f,.875f),new(1.037f,.389f,.756f,.914f),
                new(1.748f,.394f,.743f,.921f),new(2.05f,.24f,.729f,.862f));
            m.Beam(new(s*.766f,.821f,-.767f),new(s*.598f,1.246f,-.257f),.048f,Red);
            m.Beam(new(s*.753f,.822f,.419f),new(s*.617f,1.267f,.433f),.041f,Black);
            m.Beam(new(s*.61f,1.259f,.659f),new(s*.736f,.851f,1.776f),.108f,.178f,Red);
            m.Quad(new(s*.654f,1.255f,.609f),new(s*.738f,.831f,.699f),
                new(s*.788f,.84f,1.743f),new(s*.719f,1.077f,1.17f),Red);
            m.Mirror(s).Beam(new(s*.76f,.856f,-.515f),new(s*.956f,.892f,-.72f),.025f,Alloy);
            m.Mirror(s).Beam(new(s*.95f,.967f,-.762f),new(s*.95f,.967f,-.671f),.087f,Detail,12);
            m.Mirror(s).Beam(new(s*.95f,.967f,-.674f),new(s*.95f,.967f,-.663f),.067f,Glass,12);
            m.Box(s*.901f,.291f,-.017f,.028f,.068f,2.04f,Detail);
            m.Box(s*.911f,.72f,.454f,.034f,.036f,.217f,Alloy);
            for (int j=0;j<3;j++)
            {
                m.Box(s*.911f,.584f,-.818f+j*.094f,.027f,.197f,.049f,Black);
                m.Box(s*(.446f+j*.117f),.62f,2.302f,.069f,.175f,.052f,Brake);
            }
            m.Beam(new(s*.912f,.123f,-.91f),new(s*.912f,.123f,.726f),.056f,Alloy,12);
            m.Beam(new(s*.855f,.135f,.641f),new(s*.998f,.148f,.823f),.06f,Alloy,12);
            m.Beam(new(s*.99f,.148f,.819f),new(s*1.013f,.148f,.841f),.051f,Black,12);
            m.Front.Beam(new(s*.619f,.544f,-2.327f),new(s*.619f,.544f,-2.363f),.121f,Alloy,16);
            m.Front.Beam(new(s*.619f,.544f,-2.356f),new(s*.619f,.544f,-2.37f),.093f,Light,16);
            m.Front.Box(s*.62f,.238f,-2.306f,.173f,.065f,.042f,Gold);
        }
        for(int i=0;i<5;i++)
            m.Box(0,1.195f-i*.058f,.868f+i*.166f,1.18f+i*.025f,.034f,.071f,Black);
    }

    // Low enclosed endurance prototype. Each raised fender surrounds a separate wheel well.
    private static void Prototype(Coachwork m)
    {
        m.Front.Loft(0,Carbon,new(-2.366f,1.882f,.047f,.118f),new(-1.79f,1.929f,.054f,.123f));
        m.Loft(0,Carbon,new(-1.79f,1.929f,.054f,.123f),
            new(-1.72f,1.304f,.054f,.123f),new(1.703f,1.302f,.058f,.142f),new(2.305f,1.86f,.167f,.254f));
        m.Loft(0,Red,new(-2.362f,.741f,.112f,.234f),new(-2.071f,.899f,.116f,.393f),
            new(-1.342f,1.101f,.116f,.504f),new(-.273f,1.234f,.084f,.577f),
            new(.743f,1.314f,.084f,.562f),new(1.419f,1.409f,.153f,.557f),new(2.234f,1.634f,.209f,.485f));
        m.Windows.Loft(0,Glass,new(-1.179f,.662f,.483f,.515f),new(-.551f,1.005f,.475f,.891f,.705f),
            new(-.139f,1.125f,.487f,1.066f,.711f),new(.374f,1.116f,.491f,1.036f,.715f),
            new(.848f,.91f,.467f,.695f,.677f));
        m.Loft(0,Red,new(-.226f,.784f,1.014f,1.054f),new(-.091f,.832f,1.033f,1.104f),
            new(.423f,.823f,.965f,1.09f),new(.804f,.867f,.534f,.919f),new(1.544f,.7f,.427f,.662f),
            new(2.2f,.619f,.379f,.501f));
        m.Loft(0,Secondary,new(.36f,.063f,.945f,1.079f),new(.574f,.054f,.786f,1.18f),
            new(1.912f,.039f,.486f,1.063f),new(2.132f,.03f,.468f,.659f));
        m.Box(0,1.108f,.126f,.312f,.072f,.349f,Wine);
        m.Box(0,1.107f,-.056f,.259f,.045f,.017f,Black);
        m.Box(0,.346f,2.235f,1.452f,.24f,.097f,Carbon);
        m.Box(0,.331f,2.293f,.098f,.117f,.031f,Brake);
        bool shaped=m.ImportMiragePods();
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.41f,.977f,.335f,shaped?null:.748f,.081f);
            Arch(m,s,1.38f,.978f,.335f,shaped?null:.754f,.116f);
            if(!shaped) PrototypePod(m,s);
            m.Beam(new(s*.417f,.497f,-1.053f),new(s*.39f,1.025f,-.134f),.028f,Red);
            m.Beam(new(s*.392f,1.001f,.409f),new(s*.55f,.542f,.616f),.048f,Red);
            m.Mirror(s).Beam(new(s*.732f,.558f,-.729f),new(s*.948f,.819f,-.963f),.024f,Ink);
            m.Mirror(s).Box(s*.951f,.841f,-.939f,.159f,.079f,.178f,Detail);
            m.Mirror(s).Box(s*.951f,.844f,-.847f,.125f,.063f,.019f,Glass);
            m.Box(s*.955f,.081f,-.019f,.088f,.061f,2.048f,Black);
            m.Quad(new(s*.957f,.139f,-.633f),new(s*.977f,.121f,.722f),
                new(s*.978f,.612f,.71f),new(s*.963f,.303f,.293f),Ink);
            m.Front.Beam(new(s*.749f,.299f,-2.301f),new(s*.748f,.59f,-2.122f),.296f,.088f,Black);
            for(int j=-1;j<=1;j++)
                m.Front.Beam(new(s*(.746f+j*.081f),.334f,-2.346f),new(s*(.746f+j*.081f),.575f,-2.182f),.029f,.024f,Light);
            m.Front.Beam(new(s*.399f,.198f,-2.336f),new(s*.966f,.185f,-2.257f),.085f,.039f,Detail);
            for(int j=0;j<4;j++)
                m.Box(s*.753f,.823f-.012f*j,-1.337f+.078f*j,.285f,.028f,.036f,Carbon);
            m.Box(s*.684f,.452f,2.252f,.512f,.079f,.05f,Ink);
            m.Box(s*.725f,.47f,2.283f,.419f,.041f,.029f,Brake);
            m.Beam(new(s*.283f,.358f,2.116f),new(s*.283f,.367f,2.331f),.079f,Alloy,12);
            m.Beam(new(s*.283f,.367f,2.328f),new(s*.283f,.368f,2.343f),.061f,Ink,12);
            m.Rear.Beam(new(s*.367f,.439f,2.058f),new(s*.367f,.98f,1.959f),.077f,.171f,Black);
            m.Rear.Box(s*.953f,1.022f,2.077f,.045f,.341f,.537f,Red);
        }
        m.Rear.Box(0,1.043f,2.061f,1.91f,.062f,.406f,Red);
        m.Rear.Box(0,1.118f,2.263f,1.911f,.063f,.116f,Detail);
        for(int i=-4;i<=4;i++) m.Box(i*.164f,.158f,2.082f,.027f,.174f,.5f,Black);
    }

    private static void PrototypePod(Coachwork m,int s)
    {
        // Inner faces of the pods keep the ducts separate from the wheel wells.
        m.Loft(s*.575f,Red,new(-2.234f,.196f,.103f,.434f),new(-1.791f,.211f,.104f,.751f),
            new(-1.348f,.214f,.115f,.795f),new(-.986f,.19f,.113f,.723f),new(-.675f,.164f,.122f,.497f));
        m.Loft(s*.564f,Red,new(.842f,.16f,.127f,.683f),new(1.348f,.207f,.166f,.801f),
            new(1.729f,.219f,.202f,.735f),new(2.108f,.223f,.221f,.509f));
        m.Loft(s*.742f,Red,new(-2.306f,.369f,.112f,.449f),new(-2.048f,.452f,.117f,.617f),
            new(-1.781f,.472f,.114f,.772f));
        m.Loft(s*.749f,Red,new(-1.79f,.462f,.714f,.773f),new(-1.368f,.471f,.736f,.825f),
            new(-1.007f,.476f,.703f,.768f));
        m.Loft(s*.723f,Red,new(-1.03f,.511f,.101f,.769f),new(-.611f,.464f,.079f,.523f),
            new(.295f,.419f,.084f,.432f),new(.601f,.492f,.081f,.604f),new(1.006f,.512f,.107f,.794f));
        m.Loft(s*.731f,Red,new(.992f,.494f,.718f,.796f),new(1.422f,.505f,.735f,.844f),
            new(1.76f,.492f,.712f,.773f));
        m.Loft(s*.725f,Red,new(1.756f,.504f,.114f,.779f),new(2.249f,.469f,.228f,.535f));
    }
}

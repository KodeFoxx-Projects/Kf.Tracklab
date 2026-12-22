using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // Conventional long bonnet with a narrow cab, plated radiator, stacks and exposed rails.
    private static void Conventional(Coachwork m)
    {
        m.Box(0,.571f,-.062f,1.278f,.501f,5.544f,Carbon);
        m.Front.Box(0,.318f,-2.841f,2.369f,.318f,.229f,Alloy);
        m.Front.Box(0,.187f,-2.831f,2.421f,.097f,.251f,Black);
        m.Front.Box(0,.351f,-2.963f,1.084f,.144f,.029f,Ink);
        bool shaped=m.ImportIronvale();
        if(!shaped) m.Loft(0,Red,new(-2.872f,1.228f,.431f,1.556f,.845f),new(-2.651f,1.302f,.489f,1.606f,.878f),
            new(-1.082f,1.546f,.72f,1.692f,.88f),new(-.873f,1.594f,.832f,1.7f,.866f));
        m.Box(0,1.001f,-2.887f,1.061f,1.074f,.067f,Alloy);
        m.Box(0,1.012f,-2.926f,.946f,.944f,.034f,Black);
        for(int i=-5;i<=5;i++)
            m.Box(i*.081f,1.01f,-2.949f,.028f,.919f,.026f,Alloy);
        m.Box(0,1.348f,-2.972f,.208f,.125f,.033f,Wine);
        m.Loft(0,Red,new(-1.106f,1.992f,.534f,1.703f,.882f),
            new(.612f,2.024f,.593f,1.716f,.922f),new(.759f,1.944f,.673f,1.67f,.946f));
        m.Windows.Loft(0,Glass,new(-1.085f,1.893f,1.644f,1.725f),new(-.808f,1.894f,1.648f,2.337f,.93f),
            new(.553f,1.924f,1.669f,2.359f,.924f),new(.666f,1.916f,1.648f,2.289f,.944f));
        if(!shaped) m.Loft(0,Red,new(-.964f,1.827f,2.314f,2.414f,.929f),new(-.768f,1.952f,2.338f,2.512f,.894f),
            new(.577f,1.978f,2.342f,2.524f,.906f),new(.757f,1.94f,2.207f,2.437f,.912f));
        m.Beam(new(0,1.701f,-1.082f),new(0,2.392f,-.823f),.048f,.059f,Alloy);
        m.Box(0,1.903f,.714f,1.932f,.872f,.118f,Red);
        m.Box(0,1.993f,.791f,1.147f,.425f,.074f,Glass);
        m.Box(0,2.54f,-.051f,.85f,.038f,.619f,White);
        Number(m,new(0,2.563f,-.056f),Vector3.Right,Vector3.Back,.494f);
        for(int i=-2;i<=2;i++)
            m.Box(i*.352f,2.479f,-.86f,.134f,.064f,.113f,Gold);
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.76f,1.184f,.5f,1.102f,.255f);
            Arch(m,s,1.82f,1.189f,.5f,1.106f,.244f);
            if(!shaped) m.Loft(s*.903f,Red,new(-2.738f,.518f,.454f,.931f),new(-2.305f,.562f,.463f,1.134f));
            if(!shaped) m.Loft(s*.895f,Red,new(-2.317f,.576f,1.06f,1.132f),new(-1.761f,.596f,1.058f,1.247f),
                new(-1.188f,.589f,1.047f,1.149f));
            m.Box(s*.902f,.755f,-1.094f,.555f,.788f,.251f,Red);
            m.Box(s*.875f,.72f,-2.748f,.432f,.279f,.083f,Ink);
            for (int j=-1;j<=1;j+=2)
            {
                var x=s*(.867f+.113f*j);
                m.Beam(new(x,.719f,-2.764f),new(x,.719f,-2.807f),.108f,Alloy,16);
                m.Beam(new(x,.719f,-2.805f),new(x,.719f,-2.818f),.081f,Light,16);
            }
            m.Beam(new(s*.941f,1.674f,-1.061f),new(s*.878f,2.389f,-.81f),.063f,Red);
            m.Beam(new(s*.964f,1.656f,.365f),new(s*.883f,2.414f,.381f),.091f,Red);
            m.Mirror(s).Beam(new(s*.9f,1.72f,-.718f),new(s*1.181f,1.801f,-1.092f),.035f,Alloy);
            m.Mirror(s).Box(s*1.201f,2.003f,-1.11f,.183f,.401f,.115f,Alloy);
            m.Mirror(s).Box(s*1.2f,2.003f,-1.04f,.141f,.356f,.035f,Glass);
            m.Box(s*1.019f,1.45f,.281f,.033f,.06f,.251f,Alloy);
            m.Beam(new(s*.901f,1.119f,-1.24f),new(s*.901f,1.833f,-1.24f),.143f,Alloy,12);
            m.Beam(new(s*.901f,1.77f,-1.24f),new(s*.901f,1.88f,-1.24f),.162f,Carbon,12);
            m.Box(s*.984f,.463f,-.631f,.37f,.472f,.692f,Black);
            for(int i=0;i<3;i++)
                m.Box(s*(1.105f-i*.058f),.257f+i*.184f,-.642f,.173f,.065f,.717f,Alloy);
            m.Beam(new(s*.913f,.541f,-.228f),new(s*.913f,.541f,1.197f),.269f,Alloy,16);
            for(int i=0;i<2;i++)
                m.Beam(new(s*.913f,.541f,-.107f+i*1.09f),new(s*.913f,.541f,-.024f+i*1.09f),.279f,Detail,16);
            m.Beam(new(s*.938f,.729f,.979f),new(s*.938f,1.727f,.979f),.141f,Carbon,12);
            m.Beam(new(s*.938f,1.718f,.979f),new(s*.938f,2.618f,.979f),.108f,Alloy,14);
            m.Beam(new(s*.938f,2.586f,.979f),new(s*.938f,2.744f,1.128f),.113f,Alloy,14);
            m.Beam(new(s*.938f,2.74f,1.124f),new(s*.938f,2.755f,1.139f),.091f,Black,14);
            m.Box(s*.527f,.854f,1.87f,.154f,.171f,1.936f,Ink);
            m.Box(s*.932f,1.115f,1.822f,.518f,.128f,1.146f,Red);
            m.Box(s*.976f,.51f,2.451f,.422f,.816f,.166f,Rubber);
            m.Rear.Box(s*.873f,.57f,2.824f,.373f,.168f,.093f,Brake);
        }
        m.Rear.Box(0,.525f,2.738f,2.326f,.403f,.186f,Red);
        m.Rear.Box(0,.322f,2.81f,2.33f,.081f,.123f,Alloy);
        m.Beam(new(0,.815f,1.974f),new(0,1.019f,1.974f),.472f,Black,16);
        m.Beam(new(0,1.017f,1.974f),new(0,1.049f,1.974f),.313f,Alloy,16);
        m.Box(0,.936f,2.248f,.227f,.274f,.487f,Black);
    }

    // High-roof cab with a ram-air intake, integral tail fairing and a full-span spoiler.
    private static void Streamliner(Coachwork m)
    {
        m.Box(0,.636f,-.074f,1.469f,.806f,5.571f,Carbon);
        bool shaped=m.ImportBoreal();
        if(!shaped) m.Loft(0,Red,new(-2.931f,2.251f,.14f,.953f),new(-2.637f,2.341f,.127f,1.153f,.909f),
            new(-2.304f,2.347f,.163f,1.294f,.923f));
        m.Loft(0,Red,new(-2.547f,2.239f,1.111f,1.2f),new(-1.788f,2.364f,1.065f,1.476f,.897f),
            new(-.518f,2.338f,1.049f,1.545f,.887f),new(.755f,2.322f,1.049f,1.52f,.87f),
            new(1.835f,2.354f,1.066f,1.343f,.899f),new(2.694f,2.261f,.975f,1.164f,.91f));
        m.Loft(0,Red,new(-1.211f,2.34f,.153f,1.141f,.919f),new(.387f,2.247f,.159f,1.133f,.942f),
            new(1.275f,2.346f,.176f,1.144f,.921f));
        m.Loft(0,Red,new(2.363f,2.349f,.155f,1.176f,.939f),new(2.839f,2.227f,.23f,1.067f,.951f));
        m.Windows.Loft(0,Glass,new(-2.557f,2.017f,1.14f,1.205f),new(-1.354f,2.12f,1.174f,2.56f,.898f),
            new(-.721f,2.166f,1.339f,2.673f,.883f),new(.078f,2.17f,1.392f,2.595f,.881f));
        if(!shaped) m.Loft(0,Red,new(-1.457f,1.911f,2.415f,2.498f,.907f),new(-.913f,2.009f,2.582f,2.761f,.89f),
            new(-.117f,2.185f,2.548f,2.815f,.894f),new(.106f,2.294f,1.38f,2.806f,.817f),
            new(.821f,2.198f,1.374f,2.452f,.79f),new(1.753f,1.858f,1.17f,1.629f,.726f),
            new(2.458f,1.221f,1.017f,1.24f,.667f));
        m.Loft(0,Secondary,new(-.871f,.863f,2.737f,2.917f),new(.063f,.781f,2.693f,2.907f),
            new(.961f,.619f,2.102f,2.386f));
        m.Box(0,2.826f,-.874f,.674f,.118f,.032f,Black);
        m.Front.Box(0,.137f,-2.82f,2.385f,.109f,.324f,Carbon);
        m.Front.Box(0,.532f,-2.916f,1.546f,.54f,.089f,Black);
        m.Front.Box(0,.86f,-2.944f,1.811f,.054f,.055f,Detail);
        for(int i=-6;i<=6;++i) m.Front.Box(i*.114f,.514f,-2.967f,.035f,.461f,.023f,Carbon);
        for(int i=0;i<5;i++)
            m.Box(0,2.415f-.124f*i,.901f+.139f*i,1.235f-.058f*i,.068f,.191f,Black);
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.76f,1.177f,.5f,1.145f,.163f);
            Arch(m,s,1.82f,1.175f,.5f,1.119f,.167f);
            m.Front.Box(s*.956f,.572f,-2.926f,.296f,.404f,.069f,Black);
            m.Front.Beam(new(s*.836f,.733f,-2.966f),new(s*1.062f,.65f,-2.966f),.049f,.052f,Light);
            m.Front.Box(s*1.061f,.537f,-2.971f,.049f,.247f,.037f,Light);
            m.Beam(new(s*1.028f,1.218f,-2.527f),new(s*.921f,2.527f,-1.379f),.069f,Red);
            m.Beam(new(s*1.088f,1.476f,-.185f),new(s*.946f,2.632f,-.129f),.079f,Red);
            m.Mirror(s).Beam(new(s*1.037f,1.514f,-1.727f),new(s*1.263f,1.84f,-1.764f),.034f,Carbon);
            m.Mirror(s).Box(s*1.264f,1.923f,-1.731f,.177f,.252f,.208f,Detail);
            m.Mirror(s).Box(s*1.264f,1.923f,-1.619f,.151f,.207f,.036f,Glass);
            m.Box(s*1.166f,.194f,.015f,.103f,.113f,2.43f,Carbon);
            m.Quad(new(s*1.191f,.326f,-.879f),new(s*1.182f,.341f,1.131f),
                new(s*1.182f,1.091f,1.131f),new(s*1.181f,.804f,.61f),Black);
            m.Beam(new(s*1.164f,.312f,-.883f),new(s*1.178f,.816f,.643f),.069f,.074f,Detail);
            for(int i=0;i<3;i++)
                m.Beam(new(s*1.183f,.351f,.566f+i*.173f),new(s*1.185f,.739f,.755f+i*.173f),.033f,Alloy);
            m.Beam(new(s*.832f,2.453f,.718f),new(s*1.035f,1.146f,2.278f),.076f,.141f,Wine);
            m.Rear.Beam(new(s*.654f,1.127f,2.298f),new(s*.681f,1.761f,2.577f),.127f,.154f,Carbon);
            m.Rear.Box(s*1.093f,1.723f,2.527f,.073f,.47f,.587f,Red);
            m.Box(s*.904f,.804f,2.869f,.274f,.224f,.066f,Brake);
            m.Beam(new(s*.729f,.443f,2.75f),new(s*.729f,.467f,2.929f),.136f,Alloy,12);
            m.Beam(new(s*.729f,.467f,2.926f),new(s*.729f,.469f,2.942f),.105f,Black,12);
        }
        m.Box(0,.862f,2.858f,1.933f,.075f,.079f,Brake);
        m.Box(0,.589f,2.842f,1.012f,.312f,.075f,Black);
        m.Rear.Box(0,1.779f,2.533f,2.194f,.082f,.483f,Red);
        m.Rear.Box(0,1.834f,2.766f,2.209f,.091f,.091f,Detail);
        for(int i=-4;i<=4;i++) m.Box(i*.211f,.205f,2.647f,.061f,.212f,.493f,Carbon);
    }
}

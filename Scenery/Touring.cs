using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // A flared body panel over a genuine circular opening for the rotating tire.
    private static void Arch(Coachwork m,int side,float z,float x,float r,float? top,float bottom)
    {
        float a = side*x;
        Vector3 Edge(float t) => new(a,r+(r+.045f)*MathF.Sin(t),z+(r+.045f)*MathF.Cos(t));
        for (int i=0; i<16; ++i)
        {
            var p=Edge(MathF.PI*i/16);
            var q=Edge(MathF.PI*(i+1)/16);
            // Blender wheel pods already include the wall above the opening.
            if(top is float h) m.Quad(p,q,new(a,h,q.Z),new(a,h,p.Z),Red);
            var dp = p with { X=a-side*.22f };
            var dq = q with { X=a-side*.22f };
            m.Quad(p,dp,dq,q,Black);
            m.Beam(p,q,.017f,Carbon,5);
        }
        for (int k=-1; k<=1; k+=2)
            m.Box(a-side*.033f,(r+bottom)*.5f,z+k*(r+.062f),.061f,r-bottom,.037f,Carbon);
    }

    private static void GrandTourer(Coachwork m)
    {
        m.Loft(0,Red,new(-2.31f,1.63f,.125f,.484f),new(-2.068f,1.803f,.12f,.644f),
            new(-1.805f,1.86f,.112f,.736f));
        m.Loft(0,Red,new(-1.84f,1.36f,.425f,.74f),new(-.78f,1.43f,.44f,.815f),
            new(.84f,1.44f,.39f,.806f),new(1.805f,1.41f,.39f,.805f));
        m.Loft(0,Red,new(-1.025f,1.917f,.113f,.809f),new(.6f,1.854f,.115f,.807f),new(1.006f,1.928f,.115f,.818f));
        m.Loft(0,Red,new(1.753f,1.92f,.12f,.821f),new(2.04f,1.899f,.132f,.839f),new(2.286f,1.809f,.189f,.789f));
        // Wraparound glass, curved roof and roof number.
        m.Windows.Loft(0,Glass,new(-1.055f,1.525f,.736f,.793f),new(-.314f,1.44f,.755f,1.205f,.83f),
            new(.102f,1.493f,.751f,1.25f,.826f),new(.659f,1.509f,.748f,1.232f,.813f),new(1.694f,1.622f,.75f,.805f));
        m.Loft(0,Red,new(-.354f,1.272f,1.181f,1.223f),new(.104f,1.333f,1.216f,1.274f),
            new(.634f,1.312f,1.2f,1.256f),new(.795f,1.267f,1.151f,1.202f));
        m.Box(0,1.298f,.166f,.806f,.021f,.559f,White);
        Number(m,new(0,1.311f,.166f),Vector3.Right,Vector3.Back,.477f);
        m.Front.Box(0,.081f,-2.091f,1.925f,.061f,.508f,Carbon);
        m.Front.Box(0,.293f,-2.307f,.974f,.299f,.055f,Ink);
        m.Front.Box(0,.467f,-2.319f,.574f,.027f,.032f,Alloy);
        m.Box(0,.169f,2.156f,1.789f,.149f,.339f,Carbon);
        m.Box(0,.557f,2.285f,1.531f,.227f,.048f,Black);
        m.Box(0,.593f,2.317f,1.518f,.042f,.025f,Brake);
        m.Beam(new(0,.435f,2.307f),new(0,.433f,2.311f),.5f,.109f,White);
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.41f,.958f,.335f,.743f,.128f);
            Arch(m,s,1.38f,.958f,.335f,.743f,.128f);
            m.Loft(s*.793f,Red,new(-1.858f,.271f,.704f,.764f),new(-1.491f,.337f,.739f,.826f),new(-.953f,.302f,.715f,.812f));
            m.Loft(s*.79f,Red,new(.954f,.285f,.692f,.826f),new(1.3f,.344f,.735f,.87f),new(1.852f,.301f,.708f,.832f));
            m.Box(s*.915f,.094f,-.023f,.115f,.088f,1.976f,Carbon);
            m.Beam(new(s*.8f,.78f,-1.065f),new(s*.611f,1.204f,-.326f),.039f,Red);
            m.Beam(new(s*.75f,.76f,.553f),new(s*.61f,1.22f,.514f),.036f,Ink);
            m.Beam(new(s*.623f,1.2f,.728f),new(s*.799f,.803f,1.624f),.068f,Red);
            m.Mirror(s).Beam(new(s*.726f,.866f,-.677f),new(s*.968f,.903f,-.717f),.027f,Carbon);
            m.Mirror(s).Box(s*.991f,.916f,-.72f,.175f,.089f,.131f,Detail);
            m.Mirror(s).Box(s*.991f,.915f,-.646f,.148f,.061f,.019f,Glass);
            m.Quad(new(s*.964f,.254f,-.979f),new(s*.936f,.548f,.485f),new(s*.936f,.68f,.592f),new(s*.965f,.409f,-.979f),Detail);
            m.Quad(new(s*.948f,.231f,.328f),new(s*.948f,.196f,.902f),new(s*.948f,.665f,.902f),new(s*.948f,.599f,.654f),Black);
            m.Front.Box(s*.662f,.331f,-2.301f,.247f,.181f,.062f,Ink);
            m.Front.Beam(new(s*.398f,.493f,-2.306f),new(s*.836f,.602f,-2.173f),.121f,.088f,Black);
            m.Front.Beam(new(s*.414f,.514f,-2.368f),new(s*.85f,.613f,-2.23f),.032f,.037f,Light);
            m.Box(s*.274f,.815f,-1.171f,.198f,.023f,.225f,Ink);
            m.Box(s*.616f,.634f,2.316f,.39f,.102f,.032f,Brake);
            m.Beam(new(s*.395f,.307f,2.221f),new(s*.395f,.31f,2.342f),.105f,Alloy,12);
            m.Beam(new(s*.395f,.307f,2.337f),new(s*.395f,.31f,2.353f),.081f,Black,12);
            m.Rear.Beam(new(s*.493f,.779f,1.978f),new(s*.493f,1.203f,2.14f),.067f,.048f,Carbon);
            m.Rear.Box(s*.905f,1.205f,2.136f,.031f,.217f,.39f,Red);
        }
        for (int i=-4; i<=4; ++i) m.Box(i*.188f,.153f,2.217f,.029f,.177f,.276f,Black);
        m.Rear.Box(0,1.211f,2.133f,1.83f,.058f,.281f,Black);
        m.Rear.Box(0,1.248f,2.268f,1.83f,.061f,.047f,Detail);
    }

    private static void Truck(Coachwork m)
    {
        m.Box(0,.593f,-.1f,1.387f,.461f,5.48f,Black);
        bool shaped=m.ImportKessel();
        if(!shaped) m.Loft(0,Red,new(-2.913f,2.17f,.144f,1.18f),new(-2.702f,2.325f,.139f,1.32f),new(-2.31f,2.339f,.162f,1.31f));
        m.Box(0,.703f,-.994f,2.334f,1.032f,.389f,Red);
        m.Loft(0,Red,new(-2.749f,2.329f,1.112f,1.393f),new(-1.489f,2.349f,1.092f,1.407f),
            new(-.703f,2.24f,1.099f,1.405f));
        m.Windows.Loft(0,Glass,new(-2.753f,2.177f,1.37f,1.433f),new(-2.437f,2.227f,1.372f,2.341f,.9f),
            new(-1.097f,2.203f,1.391f,2.352f,.908f),new(-.817f,2.13f,1.395f,2.311f,.951f));
        if(!shaped) m.Loft(0,Red,new(-2.563f,2.097f,2.303f,2.414f),new(-2.367f,2.251f,2.312f,2.528f,.927f),
            new(-.881f,2.23f,2.308f,2.544f,.922f),new(-.682f,2.127f,2.193f,2.385f));
        m.Box(0,1.791f,-.759f,2.083f,.955f,.189f,Red);
        m.Box(0,1.93f,-.651f,1.36f,.443f,.059f,Glass);
        m.Front.Box(0,.702f,-2.93f,1.377f,.796f,.064f,Black);
        m.Front.Box(0,.152f,-2.872f,2.373f,.114f,.216f,Carbon);
        m.Box(0,2.298f,-2.519f,2.174f,.122f,.118f,Secondary);
        m.Box(0,2.545f,-1.637f,.905f,.041f,1.485f,White);
        Number(m,new(0,2.57f,-1.646f),Vector3.Right,Vector3.Back,.537f);
        for(int i=0;i<5;++i) m.Front.Box(0,.421f+i*.133f,-2.966f,1.277f,.039f,.037f,Alloy);
        m.Front.Box(0,.676f,-2.991f,.26f,.164f,.027f,Wine);
        for(int s=-1;s<=1;s+=2)
        {
            Arch(m,s,-1.76f,1.166f,.5f,1.138f,.197f);
            Arch(m,s,1.82f,1.167f,.5f,1.154f,.177f);
            m.Box(s*.991f,1.158f,1.82f,.39f,.096f,1.121f,Wine);
            m.Front.Box(s*.918f,.604f,-2.903f,.347f,.282f,.102f,Ink);
            m.Front.Box(s*.918f,.634f,-2.966f,.27f,.143f,.026f,Light);
            m.Front.Box(s*.918f,.491f,-2.971f,.261f,.049f,.018f,Gold);
            m.Beam(new(s*1.082f,1.391f,-2.703f),new(s*1.004f,2.372f,-2.443f),.077f,Red);
            m.Beam(new(s*1.092f,1.344f,-1.314f),new(s*1.014f,2.345f,-1.312f),.074f,Red);
            m.Mirror(s).Beam(new(s*1.106f,1.54f,-2.329f),new(s*1.258f,1.582f,-2.694f),.036f,Carbon);
            m.Mirror(s).Box(s*1.276f,1.763f,-2.694f,.165f,.388f,.143f,Black);
            m.Mirror(s).Box(s*1.278f,1.762f,-2.61f,.13f,.365f,.032f,Glass);
            m.Box(s*1.129f,.639f,.167f,.137f,.882f,2.207f,Red);
            m.Quad(new(s*1.201f,.912f,-.893f),new(s*1.201f,.499f,1.223f),
                new(s*1.201f,.325f,1.223f),new(s*1.201f,.732f,-.893f),Detail);
            m.Box(s*.973f,.663f,.355f,.265f,.72f,1.787f,Alloy);
            m.Beam(new(s*.88f,.735f,-.401f),new(s*.88f,2.134f,-.401f),.124f,Alloy,14);
            m.Beam(new(s*.88f,2.129f,-.401f),new(s*.88f,2.14f,-.401f),.103f,Black,14);
            m.Beam(new(s*.716f,.649f,1.014f),new(s*.716f,2.289f,-.474f),.067f,Red);
            m.Box(s*.591f,.841f,1.162f,.143f,.178f,3.239f,Carbon);
            m.Box(s*.977f,.437f,2.418f,.397f,.659f,.189f,Black);
            m.Box(s*.774f,.661f,2.737f,.387f,.145f,.111f,Brake);
            m.Rear.Box(s*.915f,1.197f,2.55f,.071f,.44f,.392f,Red);
        }
        m.Box(0,2.222f,-.426f,1.461f,.149f,.138f,Wine);
        m.Box(0,.941f,.021f,1.373f,.214f,.664f,Carbon);
        m.Beam(new(0,.848f,1.835f),new(0,1.011f,1.835f),.489f,Black,16);
        m.Beam(new(0,1.014f,1.835f),new(0,1.033f,1.835f),.274f,Alloy,16);
        m.Box(0,.479f,2.768f,2.16f,.199f,.187f,Red);
        m.Rear.Box(0,1.337f,2.558f,1.896f,.097f,.378f,Carbon);
        m.Rear.Box(0,1.392f,2.714f,1.916f,.069f,.069f,Detail);
    }
}

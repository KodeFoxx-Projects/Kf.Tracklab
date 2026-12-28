using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // A front radiator and exposed induction stacks distinguish the compact vintage chassis.
    private static void Roadster(Coachwork m)
    {
        Tub(m,3,new(-2.41f,.319f,.238f,.492f,.58f),new(-2.29f,.502f,.177f,.578f,.63f),
            new(-1.85f,.599f,.119f,.633f,.68f),new(-.56f,.778f,.098f,.737f,.66f),
            new(.355f,.791f,.104f,.683f,.68f),new(.691f,.533f,.137f,.594f,.69f));
        m.Loft(0,Carbon,new(-2.18f,.42f,.093f,.184f),new(-.55f,.729f,.072f,.165f),
            new(.452f,.784f,.082f,.186f),new(1.58f,.581f,.125f,.204f));
        m.Front.Loft(0,Alloy,new(-2.453f,.32f,.227f,.497f,.73f),new(-2.39f,.35f,.219f,.519f,.72f));
        m.Front.Loft(0,Black,new(-2.461f,.282f,.252f,.476f),new(-2.452f,.288f,.249f,.479f));
        m.Beam(new(0,.655f,-1.712f),new(0,.697f,-1.182f),.399f,.02f,White);
        Number(m,new(0,.689f,-1.455f),Vector3.Right,new(0,.08f,1),.247f);
        m.Box(0,.71f,-.488f,.51f,.043f,.139f,Black);
        m.Windows.Loft(0,Glass,new(-.529f,.299f,.728f,.749f),new(-.347f,.495f,.694f,.875f,.69f),
            new(-.289f,.515f,.701f,.878f,.77f));
        m.Beam(new(-.101f,1.049f,.419f),new(.101f,1.049f,.419f),.026f,Alloy);
        m.Box(0,.428f,1.088f,.474f,.558f,1.123f,Carbon);
        m.Loft(0,Red,new(1.442f,.473f,.202f,.569f),new(1.893f,.44f,.241f,.533f),
            new(2.314f,.273f,.27f,.41f));
        m.Box(0,.351f,2.32f,.133f,.073f,.048f,Brake);
        for (int s=-1;s<=1;s+=2)
        {
            Wishbones(m,s);
            m.Beam(new(s*.254f,.61f,.345f),new(s*.101f,1.049f,.419f),.027f,Alloy);
            m.Beam(new(s*.101f,1.04f,.421f),new(s*.199f,.619f,.811f),.018f,Alloy);
            m.Mirror(s).Beam(new(s*.305f,.562f,-.572f),new(s*.544f,.763f,-.562f),.017f,Alloy);
            m.Mirror(s).Beam(new(s*.54f,.764f,-.625f),new(s*.54f,.764f,-.537f),.07f,Detail,12);
            m.Mirror(s).Beam(new(s*.54f,.764f,-.541f),new(s*.54f,.764f,-.529f),.058f,Glass,12);
            m.Beam(new(s*.31f,.216f,-1.049f),new(s*.348f,.204f,.458f),.062f,Secondary);
            m.Box(s*.236f,.55f,1.061f,.186f,.113f,.821f,Alloy);
            m.Box(s*.217f,.648f,1.075f,.125f,.095f,.825f,Wine);
            for (int i=0;i<5;i++)
            {
                float z=.759f+i*.16f;
                m.Beam(new(s*.158f,.599f,z),new(s*.23f,.809f,z),.045f,Alloy);
                m.Beam(new(s*.223f,.789f,z),new(s*.24f,.835f,z),.062f,Alloy);
                m.Beam(new(s*.24f,.835f,z),new(s*.242f,.841f,z),.049f,Black);
                m.Beam(new(s*.254f,.508f,z),new(s*.39f,.433f,z+.038f),.037f,Alloy);
                m.Beam(new(s*.39f,.433f,z+.038f),new(s*.34f,.403f,1.588f),.036f,Alloy);
            }
            m.Beam(new(s*.34f,.405f,1.519f),new(s*.294f,.568f,2.404f),.073f,Alloy,12);
            m.Beam(new(s*.294f,.568f,2.401f),new(s*.294f,.57f,2.418f),.058f,Black,12);
            m.Rear.Beam(new(s*.164f,.352f,1.876f),new(s*.395f,.807f,2.038f),.024f,Carbon);
        }
        m.Rear.Beam(new(0,.756f,1.896f),new(0,.85f,2.176f),1.079f,.053f,Red);
        m.Rear.Box(0,.863f,2.193f,1.077f,.03f,.043f,Detail);
    }

    // Long delta nose, swept wing tips, bubble cockpit and a twin-pylon tail.
    private static void Delta(Coachwork m)
    {
        Tub(m,3,new(-2.635f,.113f,.094f,.222f),new(-2.211f,.258f,.181f,.376f),
            new(-1.012f,.63f,.158f,.507f),new(-.422f,.791f,.08f,.601f),
            new(.556f,.843f,.067f,.607f),new(1.598f,.534f,.139f,.415f),new(2.363f,.46f,.189f,.318f));
        m.Loft(0,Carbon,new(-1.158f,.636f,.065f,.171f),new(-.613f,1.482f,.061f,.108f),
            new(1.155f,1.839f,.07f,.168f),new(1.793f,1.069f,.1f,.211f),new(2.464f,1.096f,.197f,.263f));
        m.Windows.Loft(0,Glass,new(-1.098f,.41f,.463f,.48f),new(-.419f,.593f,.465f,.82f,.7f),
            new(.026f,.62f,.473f,.945f,.68f),new(.337f,.588f,.483f,.93f,.64f),new(.795f,.556f,.456f,.796f));
        m.Loft(0,Red,new(.365f,.638f,.452f,.945f,.649f),new(.848f,.468f,.368f,.812f),
            new(1.464f,.373f,.277f,.597f),new(2.297f,.228f,.248f,.402f));
        m.Loft(0,Secondary,new(.308f,.033f,.828f,.954f),new(.992f,.055f,.589f,.922f),
            new(1.853f,.041f,.392f,.679f),new(2.141f,.032f,.281f,.45f));
        m.Box(0,.339f,2.328f,.4f,.056f,.083f,Brake);
        m.Beam(new(0,.394f,1.873f),new(0,.468f,2.394f),.074f,Alloy,12);
        m.Beam(new(0,.468f,2.391f),new(0,.47f,2.404f),.058f,Black,12);
        for(int s=-1;s<=1;s+=2)
        {
            Wishbones(m,s);
            m.Mirror(s).Beam(new(s*.206f,.52f,-.861f),new(s*.503f,.62f,-.711f),.029f,Carbon);
            m.Mirror(s).Box(s*.499f,.626f,-.714f,.143f,.09f,.168f,Detail);
            m.Mirror(s).Box(s*.499f,.617f,-.625f,.121f,.058f,.024f,Glass);
            m.Loft(s*.568f,Red,new(-.825f,.254f,.146f,.422f),new(-.132f,.53f,.101f,.61f),
                new(.723f,.532f,.109f,.47f),new(1.222f,.68f,.125f,.274f),new(1.355f,.49f,.13f,.181f));
            m.Loft(s*.537f,Black,new(-.84f,.217f,.186f,.39f),new(-.81f,.24f,.176f,.407f));
            m.Beam(new(s*.622f,.372f,-.734f),new(s*.85f,.429f,.761f),.069f,.077f,Secondary);
            m.Beam(new(s*.843f,.419f,.735f),new(s*.88f,.258f,1.252f),.06f,.085f,Detail);
            for(int j=0;j<4;++j)
                m.Box(s*.525f,.57f-j*.0195f,.152f+j*.124f,.309f,.034f,.064f,Black);
            m.Front.Beam(new(s*.042f,.093f,-2.496f),new(s*.947f,.127f,-2.156f),.38f,.06f,Carbon);
            m.Front.Beam(new(s*.063f,.213f,-2.512f),new(s*.945f,.231f,-2.156f),.248f,.068f,Red);
            m.Front.Beam(new(s*.08f,.278f,-2.347f),new(s*.947f,.334f,-2.072f),.129f,.05f,Detail);
            m.Front.Loft(s*.957f,Red,new(-2.372f,.078f,.087f,.182f),new(-2.098f,.073f,.11f,.428f),
                new(-1.985f,.06f,.123f,.532f));
            m.Rear.Beam(new(s*.182f,.352f,1.644f),new(s*.424f,.893f,2.326f),.061f,.154f,Wine);
            m.Rear.Beam(new(s*.042f,.711f,2.169f),new(s*.788f,.973f,2.458f),.293f,.081f,Red);
            m.Rear.Beam(new(s*.04f,.798f,2.347f),new(s*.793f,1.061f,2.554f),.138f,.054f,Detail);
            m.Rear.Loft(s*.781f,Carbon,new(2.219f,.045f,.838f,.908f),new(2.512f,.041f,.689f,1.085f),
                new(2.638f,.047f,.885f,1.175f));
            m.Rear.Box(s*.78f,.944f,2.636f,.046f,.107f,.029f,Brake);
        }
        m.Rear.Box(0,.726f,2.201f,.137f,.127f,.337f,Carbon);
        for (int i=-3;i<=3;i++) m.Box(i*.159f,.143f,2.157f,.018f,.161f,.62f,Carbon);
    }
}

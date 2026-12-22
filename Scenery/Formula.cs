using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // Single digits occupy the centre of the plate. The small shear follows the
    // slant of the racing stencil at the nose and on the roof.
    private static void Number(Coachwork m,Vector3 p,Vector3 right,Vector3 down,float scale,bool window=false)
    {
        var shear=down-right*.112f;
        m.Badge(6,p-right*(.355f*scale),right,shear,.71f*scale,scale,window);
        m.Badge(7,p+right*(.355f*scale),right,shear,.71f*scale,scale,window);
        m.Badge(8,p,right,shear,.71f*scale,scale,window);
    }

    private static void Wishbones(Coachwork body,int s)
    {
        // Double wishbone links and pushrods.
        foreach (float z in new [] { -1.59f, 1.77f })
        {
            var m=body.Linkage((z<0?0:2)+(s<0?0:1));
            for (int j=-1; j<=1; j+=2)
            {
                m.Beam(new(s*.14f,.44f,z+j*.32f),new(s*.783f,.413f,z),.023f,Black);
                m.Beam(new(s*.14f,.27f,z+j*.31f),new(s*.787f,.24f,z),.026f,Carbon);
            }
            m.Beam(new(s*.18f,.509f,z),new(s*.72f,.232f,z),.028f,Alloy);
        }
    }

    // Hold the survival cell open between the dashboard and the seat.
    // The usual closed loft would put a horizontal face through both arms.
    static void Tub(Coachwork m,int dash,params Section[] pieces)
    {
        pieces[dash]=pieces[dash] with {Taper=1};
        pieces[dash+1]=pieces[dash+1] with {Taper=1};
        m.Loft(0,Red,pieces[..(dash+1)]);
        m.Loft(0,Red,pieces[(dash+1)..]);
        var a=pieces[dash];var b=pieces[dash+1];
        m.Loft(0,Carbon,a with {Top=.142f},b with {Top=.142f});
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 Outer(Section p,float y)=>new(side*p.Width*.5f,y,p.Z);
            Vector3 Edge(Section p,float y)=>new(side*.29f,y,p.Z);
            m.Quad(Outer(a,.142f),Outer(b,.142f),Outer(b,b.Top),Outer(a,a.Top),Red);
            m.Quad(Edge(a,.12f),Edge(b,.12f),Edge(b,b.Top),Edge(a,a.Top),Ink);
            m.Quad(Edge(a,a.Top),Edge(b,b.Top),Outer(b,b.Top),Outer(a,a.Top),Red);
            m.Beam(Edge(a,a.Top),Edge(b,b.Top),.01f,Black);
        }
    }

    private static void Formula(Coachwork m)
    {
        // Nose and survival cell, then the narrow sculpted engine cover.
        Tub(m,4,new(-2.61f,.22f,.13f,.26f),new(-2.31f,.29f,.19f,.35f),
            new(-1.63f,.41f,.25f,.53f),new(-.78f,.51f,.12f,.66f),new(-.42f,.69f,.07f,.66f),
            new(.54f,.66f,.075f,.67f),new(1.69f,.37f,.14f,.48f),new(2.2f,.34f,.15f,.41f));
        m.Loft(0,Carbon,new(-.87f,1.04f,.05f,.093f),new(-.4f,1.69f,.05f,.12f),
            new(1.25f,1.6f,.054f,.11f),new(1.73f,1.05f,.12f,.17f),new(2.31f,1.12f,.18f,.24f));
        m.Loft(0,Red,new(.41f,.46f,.48f,1.01f),new(.56f,.48f,.46f,1.1f),
            new(1.17f,.36f,.42f,.88f),new(2.1f,.25f,.25f,.49f));
        m.Loft(0,Detail,new(.49f,.046f,.76f,1.09f),new(1.18f,.036f,.64f,.96f),new(1.93f,.025f,.45f,.68f));
        m.Box(0,.944f,.402f,.258f,.122f,.026f,Black);
        m.Beam(new(0,.564f,-1.463f),new(0,.622f,-1.081f),.307f,.012f,White);
        Number(m,new(0,.603f,-1.267f),Vector3.Right,new(0,.153f,1),.18f);

        // Cockpit, driver, visor and protective halo.
        m.Box(0,.66f,-.46f,.5f,.039f,.08f,Black);
        m.Beam(new(0,.665f,-.49f),new(0,.948f,-.28f),.024f,Carbon);
        for (int i=0; i<12; ++i)
        {
            Vector3 Arc(float t) => new(.29f*MathF.Cos(t),.947f,-.02f-.27f*MathF.Sin(t));
            m.Beam(Arc(i*MathF.PI/12),Arc((i+1)*MathF.PI/12),.026f,Carbon);
        }

        // Front and rear wing planes.
        m.Front.Box(0,.089f,-2.477f,1.955f,.054f,.392f,Carbon);
        m.Rear.Box(0,.925f,2.284f,1.067f,.065f,.306f,Carbon);
        m.Rear.Box(0,1.01f,2.469f,1.075f,.101f,.154f,Red);
        m.Rear.Box(0,.946f,2.555f,1.063f,.115f,.028f,Ink);
        m.Rear.Box(0,.93f,2.58f,.67f,.037f,.021f,Detail);
        m.Box(0,.328f,2.247f,.128f,.15f,.12f,Brake);
        m.Beam(new(0,.46f,1.974f),new(0,.477f,2.332f),.085f,Alloy,12);
        m.Beam(new(0,.477f,2.328f),new(0,.477f,2.339f),.066f,Black,12);

        for (int s=-1; s<=1; s+=2)
        {
            m.Beam(new(s*.29f,.947f,-.02f),new(s*.245f,.74f,.416f),.032f,Carbon);
            m.Mirror(s).Beam(new(s*.25f,.651f,-.465f),new(s*.522f,.739f,-.485f),.024f,Carbon);
            m.Mirror(s).Box(s*.52f,.744f,-.478f,.154f,.079f,.095f,Wine);
            m.Mirror(s).Box(s*.52f,.745f,-.427f,.118f,.054f,.016f,Glass);

            m.Loft(s*.535f,Red,new(-.615f,.32f,.34f,.557f),new(-.29f,.475f,.17f,.602f),
                new(.335f,.46f,.126f,.541f),new(1.21f,.31f,.12f,.29f));
            m.Box(s*.47f,.438f,-.623f,.32f,.11f,.026f,Black);
            m.Quad(new(s*.32f,.58f,-.51f),new(s*.534f,.58f,-.51f),
                new(s*.641f,.558f,.24f),new(s*.395f,.558f,.24f),Detail);
            for (int k=0; k<6; ++k)
            {
                float z = .35f+.098f*k;
                m.Box(s*.43f,.545f-.028f*k,z,.234f,.017f,.045f,Carbon);
            }
            Wishbones(m,s);
            m.Front.Box(s*.962f,.225f,-2.401f,.048f,.292f,.561f,Red);
            m.Front.Box(s*.962f,.365f,-2.402f,.057f,.032f,.53f,Detail);
            for (int j=0; j<3; ++j)
                m.Front.Beam(new(s*.099f,.151f+j*.059f,-2.48f+j*.07f),
                    new(s*.942f,.142f+j*.095f,-2.422f+j*.105f),.148f,.038f,j==1 ? Secondary : Wine);
            m.Rear.Beam(new(s*.107f,.339f,2.084f),new(s*.134f,.924f,2.286f),.042f,Black);
            m.Rear.Loft(s*.535f,Red,new(2.058f,.047f,.72f,.948f),new(2.272f,.049f,.559f,1.103f),new(2.59f,.049f,.645f,1.11f));
            m.Rear.Box(s*.537f,.872f,2.322f,.058f,.094f,.39f,Detail);
        }
        for (int k=-3; k<=3; ++k) m.Box(k*.163f,.157f,2.104f,.021f,.194f,.536f,Black);
    }
}

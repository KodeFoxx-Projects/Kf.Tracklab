using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    internal sealed partial class Coachwork
    {
        // The GLB carries one indexed surface. Integer U islands from
        // fun_cup.py split it into the same mutable parts as the other cars.
        internal bool ImportFunCup()
        {
            var skin=_funCupSkin??=ReadSkin("res://Assets/CupCars/FunCup.glb");
            if(skin?.Panel==null) return false;
            foreach(int i in skin.Indices)
            {
                int id=Mathf.RoundToInt(skin.Panel[i]);
                // Endplates and splitter edging share the accent colour but
                // must leave with the correct assembly during an impact.
                var part=id switch {5=>Windows,8 when skin.Positions[i].Z<0=>Front,
                    7 or 8=>Rear,9 or 10=>Front,_=>this};
                uint tint=id switch {1=>Black,2 or 10=>Carbon,3=>Secondary,4 or 8=>Detail,
                    5=>Glass,6=>Alloy,_=>Red};
                var uv=tint switch { Red=>Vector2.Down,Detail=>new Vector2(0,2),
                    Secondary=>new Vector2(0,3),Glass=>Vector2.Right,_=>Vector2.Zero };
                part.ImpactVertex(skin.Positions[i],skin.Normals[i],new Color((tint<<8)|255u),uv);
            }
            return true;
        }
    }

    static void FunCup(Coachwork m)
    {
        if(!m.ImportFunCup())
        {
            // The editor can open before its first Blender asset import.
            m.Loft(0,Red,new(-1.81f,.72f,.13f,.365f),new(-1.24f,.965f,.12f,.81f),
                new(-.681f,1.33f,.12f,.851f),new(.67f,1.33f,.12f,.851f),
                new(1.256f,.975f,.12f,.822f),new(1.695f,.85f,.12f,.36f));
            m.Windows.Loft(0,Glass,new(-.70f,1.27f,.836f,.885f),new(-.33f,1.28f,.83f,1.34f,.85f),
                new(.55f,1.28f,.83f,1.34f,.85f),new(1.36f,1.125f,.81f,.851f));
            m.Box(0,1.346f,.104f,1.085f,.046f,.92f,Red);
            m.Rear.Box(0,1.254f,1.807f,1.543f,.043f,.237f,Red);
            for(int s=-1;s<=1;s+=2)
            for(int axle=-1;axle<=1;axle+=2)
            {
                Vector3 Arch(float a)=>new(s*.69f,.288f+.399f*MathF.Sin(a),1.205f*axle+.439f*MathF.Cos(a));
                for(int i=0;i<16;i++)
                    m.Beam(Arch(i*MathF.PI/16),Arch((i+1)*MathF.PI/16),.091f,.345f,Red);
            }
        }
        m.Box(0,.098f,0,1.008f,.054f,3.226f,Ink);
        m.Front.Box(0,.224f,-1.815f,.511f,.121f,.04f,Black);
        for(int i=-7;i<=7;i++)
            m.Front.Box(i*.032f,.218f,-1.838f,.006f,.078f,.007f,Carbon);
        // Mid-engine bay exhaust, tail grille and diffuser.
        m.Rear.Box(0,.238f,1.695f,.758f,.234f,.052f,Ink);
        m.Rear.Box(0,.11f,1.558f,1.19f,.048f,.328f,Carbon);
        m.Beam(new(0,.204f,1.602f),new(0,.204f,1.791f),.064f,Alloy,16);
        m.Beam(new(0,.204f,1.791f),new(0,.204f,1.796f),.052f,Black,16);
        for(int i=0;i<6;i++)
        {
            float z=1.690f-i*.020f;
            m.Box(0,.409f+i*.039f,z,.461f,.026f,.046f,Ink);
            m.Box(0,.416f+i*.039f,z+.023f,.443f,.006f,.01f,Carbon);
        }
        for(int s=-1;s<=1;s+=2)
        {
            Vector3 P(float x,float y,float z)=>new(s*x,y,z);
            var lamp=P(.603f,.498f,-1.719f);
            var axis=new Vector3(.054f*s,.453f,-.89f);
            m.Front.Beam(lamp-axis*.079f,lamp+axis*.027f,.139f,Ink,20);
            m.Front.Beam(lamp+axis*.026f,lamp+axis*.038f,.129f,Alloy,20);
            m.Front.Beam(lamp+axis*.037f,lamp+axis*.046f,.109f,Light,20);
            m.Front.Beam(P(.411f,.315f,-1.737f),P(.411f,.315f,-1.816f),.044f,Black,12);
            // Front cooling ports and the oval brake inlet in each rear arch.
            var duct=P(.109f,.445f,-1.778f);
            m.Front.Beam(duct-axis*.043f,duct+axis*.014f,.064f,Carbon,12);
            m.Front.Beam(duct+axis*.014f,duct+axis*.019f,.051f,Black,12);
            Vector3 Vent(int j,float scale,float bias)
            {
                var (sin,cos)=MathF.SinCos(j*MathF.Tau/16);
                float x=.794f+.045f*sin*scale,z=1.162f+.127f*cos*scale;
                float y=.762f-.25f*(x-.794f)-.86f*(z-1.205f)*(z-1.205f);
                return P(x,y+bias,z);
            }
            for(int j=0;j<16;j++)
            {
                var a=Vent(j,.85f,0); var b=Vent(j+1,.85f,0);
                m.Quad(Vent(j,1,.002f),a,b,Vent(j+1,1,.002f),Detail);
                var centreVent=Vent(0,0,.002f);
                m.Quad(centreVent,a,b,centreVent,Ink);
            }
            var tail=P(.631f,.474f,1.662f);
            var rear=new Vector3(.1f*s,.375f,.92f);
            m.Rear.Beam(tail-rear*.072f,tail+rear*.014f,.093f,Black,16);
            m.Rear.Beam(tail+rear*.012f,tail+rear*.026f,.078f,Brake,16);
            m.Rear.Beam(tail+rear*.024f,tail+rear*.029f,.044f,0xa51716,12);
            m.Rear.Box(.264f*s,.122f,1.638f,.021f,.118f,.216f,Black);
            // Riveted triangular wing stays run down to the engine cover.
            var foot=P(.357f,.717f,1.492f);
            var lead=P(.324f,1.247f,1.729f);
            var aft=P(.324f,1.258f,1.895f);
            m.Rear.Beam(foot,lead,.026f,.044f,Carbon);
            m.Rear.Beam(foot,aft,.026f,.044f,Carbon);
            m.Rear.Beam(foot.Lerp(lead,.54f),foot.Lerp(aft,.78f),.012f,Alloy,5);
            m.Rear.Beam(P(.378f,.742f,1.427f),P(.302f,.742f,1.427f),.03f,Alloy,8);
            // Door shuts, sill line and recessed pull. Crossed rear stays
            // meet the main roll hoop installed by Cabin().
            m.Beam(P(.663f,.809f,.181f),P(.653f,.229f,.181f),.006f,Ink,5);
            m.Beam(P(.662f,.809f,-.682f),P(.649f,.233f,-.682f),.006f,Ink,5);
            m.Beam(P(.669f,.742f,.048f),P(.669f,.742f,.131f),.011f,Carbon,6);
            m.Beam(P(.664f,.797f,-.666f),P(.664f,.797f,.58f),.004f,Detail,5);
            m.Beam(P(.46f,1.277f,.431f),P(-.452f,.85f,1.159f),.017f,Alloy,6);
            m.Beam(P(.46f,1.277f,.431f),P(.459f,1.26f,-.313f),.019f,Ink,6);
            m.Beam(P(.459f,1.26f,-.313f),P(.536f,.844f,-.64f),.017f,Carbon,6);
            var mirror=m.Mirror(s);
            var stalk=P(.624f,.901f,-.652f);
            var centre=P(.764f,.93f,-.819f);
            mirror.Beam(stalk,centre,.023f,Alloy,7);
            mirror.Beam(stalk,stalk.Lerp(centre,.35f),.029f,Carbon,7);
            mirror.Beam(centre-Vector3.Back*.045f,centre,.044f,Detail,10);
            mirror.Beam(centre,centre+Vector3.Back*.023f,.058f,Carbon,12);
            mirror.Beam(centre+Vector3.Back*.022f,centre+Vector3.Back*.026f,.052f,Glass,12);
        }
    }
}

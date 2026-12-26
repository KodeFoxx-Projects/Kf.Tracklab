using System;
using System.Numerics;

namespace TrackLab;

public enum CircuitFlag
{
    None, Vertical, Horizontal, Slashes, Diamond, Chevron, Cross, Chequer,
    Belgium, Netherlands, France, Germany, Italy, Austria, Ireland, Japan,
    Sweden, Finland, Denmark, Switzerland, UK,
    Apex, Wings, Split, Bullseye, Chicane, Podium, Launch, Compass,
    Spain, Monaco, Poland, Ukraine, Norway, Iceland, England, Scotland, Hungary,
    Romania, Estonia, Latvia, Lithuania, Bulgaria, Luxembourg, Czechia, Thailand,
    UAE, Peru, Colombia, Bahrain, Qatar, Nigeria, Bangladesh, Argentina, Bolivia, Mali, SouthAfrica
}

// Normalised shapes shared by the designer badge and the gantry. National
// colourways use fixed colours, club designs inherit the circuit's paint.
public static class CircuitFlags
{
    public static void Paint(CircuitFlag flag,uint? stripe,uint? band,uint? accent,
        Action<Vector2,Vector2,Vector2,Vector2,uint> quad, Action<int>? layer = null)
    {
        const uint white=0xffffff,red=0xe32332;
        uint a=stripe??Circuit.DefaultStripe,b=band??Circuit.DefaultBand,c=accent??Circuit.DefaultAccent;
        void Block(float x,float y,float right,float bottom,uint ink)=>
            quad(new(x,y),new(right,y),new(right,bottom),new(x,bottom),ink);
        void Ground(uint ink)
        {
            Block(0,0,1,1,ink);
            layer?.Invoke(1);
        }
        void Halves(uint top,uint bottom)
        {
            Block(0,0,1,.5f,top);
            Block(0,.5f,1,1,bottom);
        }
        void Disc(float x,float r,uint ink,int sides=16)
        {
            Vector2 Edge(int i)=>new(x+r*MathF.Cos(i*MathF.Tau/sides),.5f+1.5f*r*MathF.Sin(i*MathF.Tau/sides));
            for(int i=0;i<sides;i+=2) quad(Edge(i),Edge(i+1),Edge(i+2),new(x,.5f),ink);
        }
        void Serrated(float edge,int teeth,uint ink)
        {
            Ground(ink);
            Block(0,0,edge,1,white);
            for(int i=0;i<teeth;i++)
                quad(new(edge,i/(float)teeth),new(edge+.1f,(i+.5f)/teeth),
                    new(edge,(i+1f)/teeth),new(edge,(i+.5f)/teeth),white);
        }
        void Stripes(bool vertical,uint first,uint second,uint last)
        {
            for(int i=0;i<3;i++)
            {
                float start=i/3f,end=(i+1)/3f;
                uint ink=i==0?first:i==1?second:last;
                if(vertical) Block(start,0,end,1,ink);
                else Block(0,start,1,end,ink);
            }
        }
        void Cross(uint ground,uint ink,float x=.34f,uint? centre=null)
        {
            Ground(ground);
            Block(x-.07f,0,x+.07f,1,ink);
            Block(0,.395f,1,.605f,ink);
            if(centre is not uint core) return;
            layer?.Invoke(2);
            Block(x-.038f,0,x+.038f,1,core);
            Block(0,.443f,1,.557f,core);
        }
        switch(flag)
        {
            case CircuitFlag.Vertical: Stripes(true,a,b,c); break;
            case CircuitFlag.Horizontal: Stripes(false,a,b,c); break;
            case CircuitFlag.Slashes:
                Ground(b);
                for(int i=0;i<2;i++)
                {
                    float x=.12f+i*.32f;
                    quad(new(x+.23f,.16f),new(x+.43f,.16f),new(x+.20f,.84f),new(x,.84f),i==0?a:c);
                }
                break;
            case CircuitFlag.Diamond:
                Ground(a);
                void Diamond(float r,uint ink)=>quad(new(.5f,.5f-r),new(.5f+r,.5f),new(.5f,.5f+r),new(.5f-r,.5f),ink);
                Diamond(.44f,b);
                layer?.Invoke(2);
                Diamond(.23f,c);
                break;
            case CircuitFlag.Chevron:
                Ground(a);
                for(int i=0;i<2;i++)
                {
                    float x=.16f+i*.31f;
                    uint ink=i==0?b:c;
                    quad(new(x,.13f),new(x+.15f,.13f),new(x+.37f,.5f),new(x+.22f,.5f),ink);
                    quad(new(x+.22f,.5f),new(x+.37f,.5f),new(x+.15f,.87f),new(x,.87f),ink);
                }
                break;
            case CircuitFlag.Cross: Cross(a,b,.5f); break;
            case CircuitFlag.Chequer:
                for(int i=0;i<6;i++) for(int j=0;j<4;j++)
                    Block(i/6f,j/4f,(i+1)/6f,(j+1)/4f,(i+j)%2==0?a:b);
                break;
            case CircuitFlag.Apex:
                Ground(a);
                quad(new(.07f,.84f),new(.42f,.16f),new(.58f,.16f),new(.23f,.84f),b);
                quad(new(.58f,.16f),new(.93f,.84f),new(.67f,.84f),new(.45f,.41f),c);
                break;
            case CircuitFlag.Wings:
                Ground(a);
                for(int i=0;i<3;i++)
                {
                    float y=.17f+i*.21f,margin=.07f+i*.1f;
                    Block(margin,y,.46f,y+.13f,b);
                    Block(.54f,y,1-margin,y+.13f,c);
                }
                break;
            case CircuitFlag.Split:
                quad(new(0,0),new(.67f,0),new(.23f,1),new(0,1),a);
                quad(new(.67f,0),new(.77f,0),new(.33f,1),new(.23f,1),b);
                quad(new(.77f,0),new(1,0),new(1,1),new(.33f,1),c);
                break;
            case CircuitFlag.Bullseye:
                Ground(a);
                Disc(.5f,.28f,b);
                layer?.Invoke(2);
                Disc(.5f,.14f,c);
                break;
            case CircuitFlag.Chicane:
                Ground(b);
                Block(0,.63f,.38f,.84f,a);
                quad(new(.38f,.63f),new(.62f,.16f),new(.62f,.37f),new(.38f,.84f),c);
                Block(.62f,.16f,1,.37f,a);
                break;
            case CircuitFlag.Podium:
                Ground(a);
                Block(.1f,.45f,.34f,.85f,b);
                Block(.38f,.15f,.62f,.85f,c);
                Block(.66f,.6f,.90f,.85f,b);
                break;
            case CircuitFlag.Launch:
                Ground(b);
                for(int i=0;i<3;i++) Block(.1f+i*.08f,.2f+i*.22f,.48f,.36f+i*.22f,a);
                quad(new(.52f,.06f),new(.93f,.5f),new(.52f,.94f),new(.52f,.5f),c);
                break;
            case CircuitFlag.Compass:
                Ground(a);
                quad(new(.73f,.05f),new(.62f,.64f),new(.5f,.5f),new(.38f,.36f),b);
                quad(new(.27f,.95f),new(.38f,.36f),new(.5f,.5f),new(.62f,.64f),c);
                break;
            case CircuitFlag.Belgium: Stripes(true,0x101010,0xfdda24,0xef3340); break;
            case CircuitFlag.Netherlands: Stripes(false,0xae1c28,white,0x21468b); break;
            case CircuitFlag.France: Stripes(true,0x002654,white,0xed2939); break;
            case CircuitFlag.Germany: Stripes(false,0x101010,0xdd0000,0xffce00); break;
            case CircuitFlag.Italy: Stripes(true,0x009246,white,0xce2b37); break;
            case CircuitFlag.Austria: Stripes(false,red,white,red); break;
            case CircuitFlag.Ireland: Stripes(true,0x169b62,white,0xff883e); break;
            case CircuitFlag.Sweden: Cross(0x006aa7,0xfecc02); break;
            case CircuitFlag.Finland: Cross(white,0x003580); break;
            case CircuitFlag.Denmark: Cross(0xc8102e,white); break;
            case CircuitFlag.UK:
                // White fimbriation remains visible between the coloured tiles.
                // Rotate opposite corners to preserve the offset red saltire.
                const uint navy=0x012169, scarlet=0xc8102e;
                Ground(white);
                for(int i=0;i<4;i++)
                {
                    bool right=i%2==1, bottom=i>=2;
                    Vector2 At(float x,float y)=>new(right?1-x:x,bottom?1-y:y);
                    void Tile(Vector2 p,Vector2 q,Vector2 r,Vector2 s,uint ink)
                    {
                        if(right==bottom) quad(p,q,r,s,ink);
                        else quad(p,s,r,q,ink);
                    }
                    // Bisect each blue triangle for the two-triangle quad renderer.
                    Tile(At(.39f,0),At(.39f,.245f),At(.2675f,.1225f),At(.145f,0),navy);
                    Tile(At(0,.34f),At(0,.145f),At(.0975f,.2425f),At(.195f,.34f),navy);
                    if(right==bottom) Tile(At(0,0),At(.34f,.34f),At(.26f,.34f),At(0,.08f),scarlet);
                    else Tile(At(0,0),At(.08f,0),At(.39f,.31f),At(.34f,.34f),scarlet);
                }
                Block(.43f,0,.57f,1,scarlet);
                Block(0,.4f,.43f,.6f,scarlet);
                Block(.57f,.4f,1,.6f,scarlet);
                break;
            case CircuitFlag.Switzerland:
                Ground(red);
                Block(.43f,.15f,.57f,.85f,white);
                Block(.265f,.395f,.735f,.605f,white);
                break;
            case CircuitFlag.Japan:
                Ground(white);
                Disc(.5f,.2f,0xbc002d,24);
                break;
            case CircuitFlag.Norway: Cross(0xba0c2f,white,.34f,0x00205b); break;
            case CircuitFlag.Iceland: Cross(0x02529c,white,.34f,0xdc1e35); break;
            case CircuitFlag.England: Cross(white,0xce1124,.5f); break;
            case CircuitFlag.Scotland:
                Ground(0x005eb8);
                quad(new(0,0),new(.12f,0),new(1,.88f),new(1,1),white);
                quad(new(0,0),new(1,1),new(.88f,1),new(0,.12f),white);
                quad(new(1,0),new(1,.12f),new(.12f,1),new(0,1),white);
                quad(new(1,0),new(0,1),new(0,.88f),new(.88f,0),white);
                break;
            case CircuitFlag.Spain: Ground(0xaa151b); Block(0,.25f,1,.75f,0xf1bf00); break;
            case CircuitFlag.Monaco: Halves(0xce1126,white); break;
            case CircuitFlag.Poland: Halves(white,0xdc143c); break;
            case CircuitFlag.Ukraine: Halves(0x0057b7,0xffd700); break;
            case CircuitFlag.Hungary: Stripes(false,0xce2939,white,0x477050); break;
            case CircuitFlag.Romania: Stripes(true,0x002b7f,0xfcd116,0xce1126); break;
            case CircuitFlag.Estonia: Stripes(false,0x0072ce,0x101010,white); break;
            case CircuitFlag.Latvia: Ground(0x9e3039); Block(0,.4f,1,.6f,white); break;
            case CircuitFlag.Lithuania: Stripes(false,0xfdb913,0x006a44,0xc1272d); break;
            case CircuitFlag.Bulgaria: Stripes(false,white,0x00966e,0xd62612); break;
            case CircuitFlag.Luxembourg: Stripes(false,0xed2939,white,0x00a1de); break;
            case CircuitFlag.Czechia:
                Halves(white,0xd7141a);
                layer?.Invoke(1);
                quad(new(0,0),new(.5f,.5f),new(0,1),new(0,.5f),0x11457e);
                break;
            case CircuitFlag.Thailand:
                Ground(0xa51931);
                Block(0,1f/6f,1,5f/6f,white);
                layer?.Invoke(2);
                Block(0,1f/3f,1,2f/3f,0x2d2a4a);
                break;
            case CircuitFlag.UAE:
                Stripes(false,0x00732f,white,0x101010);
                layer?.Invoke(1);
                Block(0,0,.25f,1,0xff0000);
                break;
            case CircuitFlag.Peru: Stripes(true,0xd91023,white,0xd91023); break;
            case CircuitFlag.Colombia:
                Block(0,0,1,.5f,0xfcd116);
                Block(0,.5f,1,.75f,0x003893);
                Block(0,.75f,1,1,0xce1126);
                break;
            case CircuitFlag.Bahrain: Serrated(.25f,5,0xce1126); break;
            case CircuitFlag.Qatar: Serrated(.29f,9,0x8a1538); break;
            case CircuitFlag.Nigeria: Stripes(true,0x008751,white,0x008751); break;
            case CircuitFlag.Bangladesh: Ground(0x006a4e); Disc(.45f,.22f,0xf42a41); break;
            case CircuitFlag.Argentina: Stripes(false,0x6cace4,white,0x6cace4); break;
            case CircuitFlag.Bolivia: Stripes(false,0xd52b1e,0xf9e300,0x007934); break;
            case CircuitFlag.Mali: Stripes(true,0x14b53a,0xfcd116,0xce1126); break;
            case CircuitFlag.SouthAfrica:
                Ground(0x007749);
                void Fields(float x,float y,float inset,uint top,uint bottom,uint hoist)
                {
                    quad(new(x,0),new(1,0),new(1,y),new(x+y,y),top);
                    quad(new(x,1),new(x+y,1-y),new(1,1-y),new(1,1),bottom);
                    quad(new(0,inset),new(.5f-inset,.5f),new(0,1-inset),new(0,.5f),hoist);
                }
                Fields(.12f,.4f,.12f,white,white,0xffb81c);
                layer?.Invoke(2);
                Fields(.2f,1f/3,.2f,0xde3831,0x001489,0x101010);
                break;
        }
    }
}

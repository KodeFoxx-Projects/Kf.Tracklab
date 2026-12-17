using System;
using System.Numerics;

namespace TrackLab;

public enum CircuitFlag
{
    None, Vertical, Horizontal, Slashes, Diamond, Chevron, Cross, Chequer,
    Belgium, Netherlands, France, Germany, Italy, Austria, Ireland, Japan,
    Sweden, Finland, Denmark, Switzerland
}

// Normalised shapes shared by the designer badge and the gantry. National
// colourways use fixed colours, club designs inherit the circuit's paint.
public static class CircuitFlags
{
    public static void Paint(CircuitFlag flag,uint? stripe,uint? band,uint? accent,
        Action<Vector2,Vector2,Vector2,Vector2,uint> quad)
    {
        const uint white=0xffffff,red=0xe32332;
        uint a=stripe??Circuit.DefaultStripe,b=band??Circuit.DefaultBand,c=accent??Circuit.DefaultAccent;
        void Block(float x,float y,float right,float bottom,uint ink)=>
            quad(new(x,y),new(right,y),new(right,bottom),new(x,bottom),ink);
        void Ground(uint ink)=>Block(0,0,1,1,ink);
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
        void Cross(uint ground,uint ink,float x=.34f)
        {
            Ground(ground);
            Block(x-.07f,0,x+.07f,1,ink);
            Block(0,.395f,1,.605f,ink);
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
            case CircuitFlag.Switzerland:
                Ground(red);
                Block(.43f,.15f,.57f,.85f,white);
                Block(.265f,.395f,.735f,.605f,white);
                break;
            case CircuitFlag.Japan:
                Ground(white);
                Vector2 Ring(int i)=>new(.5f+.2f*MathF.Cos(i*MathF.PI/12),.5f+.3f*MathF.Sin(i*MathF.PI/12));
                for(int i=0;i<24;i+=2) quad(Ring(i),Ring(i+1),Ring(i+2),new(.5f,.5f),0xbc002d);
                break;
        }
    }
}

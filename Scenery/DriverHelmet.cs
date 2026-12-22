using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    // Section through a full-face helmet, from the neck seal to the crown.
    // The chin bar extends forward, with the eyeport inset into the shell.
    private readonly record struct Hoop(float Y,float Width,float Depth,float Z);

    private Coachwork Helmet(Coachwork? lens)
    {
        Hoop[] profile = [
            new(-.155f,.104f,.132f,-.006f),new(-.144f,.118f,.154f,-.016f),
            new(-.121f,.128f,.178f,-.021f),new(-.082f,.137f,.173f,-.017f),
            new(-.047f,.144f,.163f,-.011f),new(-.034f,.147f,.157f,-.006f),
            new(-.025f,.148f,.159f,-.006f),new(.007f,.149f,.161f,-.003f),
            new(.038f,.147f,.159f,-.001f),new(.051f,.146f,.158f,0),
            new(.062f,.146f,.158f,.001f),new(.081f,.141f,.152f,.003f),
            new(.109f,.121f,.138f,.008f),new(.134f,.091f,.107f,.01f),
            new(.151f,.051f,.067f,.01f),new(.158f,.002f,.003f,.011f)
        ];
        var m=new Coachwork();
        const int half=16;
        Vector3 Point(int i,int j)
        {
            var h=profile[j];
            var (sin,cos)=MathF.SinCos(i*MathF.PI/half);
            float jaw=Math.Max(0,cos)*Math.Clamp(-h.Y*8,0,1);
            return new(sin*h.Width,h.Y+.012f*jaw,h.Z-cos*h.Depth);
        }
        for(int i=-half;i<half;i++)
        {
            int sector=i<0?-1-i:i;
            for(int j=0;j<profile.Length-1;j++)
            {
                uint tint=HelmetCoat;
                if(j==0 || j==1 && sector>5) tint=Ink;
                else if(j==2 || j==4) tint=HelmetBand;
                else if(j==3) tint=HelmetTrim;
                else if(sector<7 && j<=9)
                {
                    tint=j switch
                    {
                        5 or 9=>Black, 6=>0x06102au, 7=>_female?0x221b61u:0x06255au,
                        _=>_female?0x8c40d0u:0x1471a5u
                    };
                }
                else if(j==10) tint=White;
                else if(j==11 && sector>=5) tint=HelmetTrim;
                else if(j is 7 or 8) tint=j==7?White:HelmetBand;
                else if(j>=12)
                {
                    int stripe=Math.Min(sector,15-sector);
                    if(_female)
                    {
                        if(stripe==(j-12)*2+1 || stripe==(j-12)*2+2) tint=HelmetBand;
                        else if(stripe==(j-12)*2) tint=White;
                        else if(stripe==7 && j<14) tint=HelmetTrim;
                    }
                    else if(stripe<3) tint=stripe==0?HelmetBand:stripe==1?White:HelmetTrim;
                }
                if(lens!=null && sector<5 && j is >=6 and <=8)
                {
                    var a=Point(i,j);
                    var b=Point(i+1,j);
                    var c=Point(i+1,j+1);
                    var d=Point(i,j+1);
                    var pad=Vector3.Back*.12f;
                    lens.Quad(a,b,c,d,Glass);
                    m.Quad(a+pad,b+pad,c+pad,d+pad,Ink);
                    if(sector==4)
                    {
                        Vector3 lower=i<0?a:b,upper=i<0?d:c;
                        m.Quad(lower,upper,upper+pad,lower+pad,Black);
                    }
                    if(j==6) m.Quad(a,b,b+pad,a+pad,Ink);
                    if(j==8) m.Quad(c,d,d+pad,c+pad,Black);
                }
                else m.Quad(Point(i,j),Point(i+1,j),Point(i+1,j+1),Point(i,j+1),tint);
            }
            if(sector<6)
            {
                var outwards=new Vector3(MathF.Sin((i+.5f)*MathF.PI/half),0,
                    -MathF.Cos((i+.5f)*MathF.PI/half))*.003f;
                // Reflected strip of sky and a soft rubber lip above the visor.
                m.Beam(Point(i,8)+outwards,Point(i+1,8)+outwards,.0022f,
                    _female?0xffabefu:0x92eaffu,5);
                m.Beam(Point(i,10)+outwards,Point(i+1,10)+outwards,.004f,Navy,5);
            }
        }
        // Each transfer follows the faceted shell, including the changing
        // radius at the crown. Descending hoop angle reads left to right.
        void Transfer(int slot,int start,int width,int top,int bottom)
        {
            Vector3 Face(int i,int j)
            {
                var point=Point(i,j);
                return point+point.Normalized()*.0016f;
            }
            float V(int j)=>(profile[top].Y-profile[j].Y)/(profile[top].Y-profile[bottom].Y);
            for(int k=0;k<width;k++)
                for(int j=top;j>bottom;j--)
                {
                    int i=start-k;
                    m.Mark(slot,Face(i,j),Face(i-1,j),Face(i-1,j-1),Face(i,j-1),
                        (float)k/width,V(j),(float)(k+1)/width,V(j-1));
                }
        }
        Transfer(3,3,6,12,10); // brow above the visor
        Transfer(4,21,10,11,7); // back
        Transfer(5,11,4,11,8); // temples, clear of the visor pivots
        Transfer(5,-7,4,11,8);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*.139f,.008f,-.022f),new(s*.155f,.008f,-.022f),.027f,Black,12);
            m.Beam(new(s*.153f,.008f,-.022f),new(s*.158f,.008f,-.022f),.017f,Alloy,12);
            m.Beam(new(s*.158f,.008f,-.022f),new(s*.16f,.008f,-.022f),.008f,Ink,6);
            m.Beam(new(s*.082f,.108f,-.086f),new(s*.062f,.134f,-.04f),.013f,.009f,Navy);
            for(int j=0;j<3;j++)
            {
                float x=.013f+.009f*j;
                m.Beam(new(s*x,-.103f,-.202f+.003f*j),new(s*(x+.004f),-.086f,-.197f+.003f*j),.003f,Black,5);
            }
        }
        m.Box(0,-.02f,.156f,.094f,.027f,.009f,Navy);
        m.Box(0,-.019f,.162f,.068f,.006f,.005f,White);
        return m;
    }
}

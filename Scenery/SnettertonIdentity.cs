using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    void SnettertonFlag(V pole,float height,float width)=>
        AddFlag(pole,height,width,new FlagArt(CircuitFlag.None,Local:Emblem.Snetterton));

    // Original slanted chequer and lettering for the Norfolk circuit. Use
    // the same artwork on moving cloth and flat panels in the scenery batch.
    static void SnettertonArt(System.Action<float,float,float,float> block)
    {
        for(int y=0;y<4;y++)
            for(int x=0;x<5;x++)
                if(((x+y)&1)==0) block(x*.25f,y*.25f,.25f,.25f);
        const string name="SNETTERTON";
        const float u=.16f;
        for(int i=0;i<name.Length;i++)
        {
            float start=1.44f+4*u*i;
            if(name[i]=='N')
            {
                block(start,.1f,.10f,.8f);
                block(start+3*u-.10f,.1f,.10f,.8f);
                for(int k=0;k<8;k++) block(start+.035f*k,.8f-.10f*k,.145f,.10f);
                continue;
            }
            int dots=TrackStencil.Glyph(name[i]);
            for(int y=0;y<5;y++)
                for(int x=0;x<3;x++)
                    if((dots&(1<<(14-y*3-x)))!=0)
                        block(start+x*u,.1f+(4-y)*u,u,u);
        }
    }

    void SnettertonSign(V centre,V front,float bottom,float height)
    {
        var right=Right(front)*height;
        Vector3 Point(float x,float y)=>_batch.Aligned(centre+right*(x+.16f*y-3.92f),bottom+height*y);
        SnettertonArt((x,y,w,h)=>_batch.Quad(Point(x,y+h),Point(x+w,y+h),Point(x+w,y),Point(x,y),0xfff9ee));
    }

    static void PaintSnettertonFlag(byte[] pixels,int offset)
    {
        for(int i=offset;i<offset+FlagWidth*FlagHeight*3;i+=3)
        {
            pixels[i]=189; pixels[i+1]=15; pixels[i+2]=36;
        }
        SnettertonArt((x,y,w,h)=>{
            const float scale=14;
            for(int j=0;j<14;j++)
            {
                float v=(j+.5f)/scale;
                if(v<y || v>=y+h) continue;
                int left=4+(int)System.MathF.Round((x+.16f*v)*scale);
                int end=4+(int)System.MathF.Round((x+w+.16f*v)*scale);
                int first=offset+((FlagHeight/2+6-j)*FlagWidth+left)*3;
                System.Array.Fill(pixels,(byte)255,first,3*(end-left));
            }
        });
    }
}

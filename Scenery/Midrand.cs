using System;
using Godot;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    MeshInstance3D? _midrand;
    ShaderMaterial? _midrandPaint;

    // At chase distance one pixel can cover several office windows. Filter
    // the glass area and its illuminated fraction together across mip levels.
    static ImageTexture OfficeWindows()
    {
        const int size=256;
        var pixels=new byte[size*size*2];
        var lights=new Random(1532);
        for(int y=0;y<size;y+=4)
        for(int x=0;x<size;x+=4)
        {
            byte lit=lights.NextSingle()<.31f?(byte)255:(byte)0;
            for(int j=1;j<=2;j++)
            for(int i=1;i<=2;i++)
            {
                int p=2*((y+j)*size+x+i);
                pixels[p]=255;
                pixels[p+1]=lit;
            }
        }
        using var image=Image.CreateFromData(size,size,false,Image.Format.Rg8,pixels);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // Three world-space ridges give the descent out of Leeukop parallax.
    // Fit them inside the onboard camera's 3 km far plane, even at T2.
    // The frontage, heights and roadside lights are an impression of Midrand.
    MeshInstance3D MidrandHorizon()
    {
        var land=new Batch();
        land.Reserve(3000);
        const int steps=256;
        const float turn=Mathf.Tau/steps;
        var random=new Random(1532);
        V Ray(float a)=>new(MathF.Cos(a),MathF.Sin(a));
        float Height(float a,int layer)=>42+layer*21+12*MathF.Sin(5*a+layer)
            +7*MathF.Cos(13*a-layer*3)+4*MathF.Sin(30*a+layer)+2*MathF.Sin(67*a);
        for(int layer=0;layer<3;layer++)
        {
            float radius=1190+425*layer;
            uint colour=layer switch { 0=>0x637b70,1=>0x71898a,_=>0x8498a9 };
            for(int i=0;i<steps;i++)
            {
                float a=i*turn,b=(i+1)*turn;
                var p=Ray(a)*radius;
                var q=Ray(b)*radius;
                float h=Height(a,layer),k=Height(b,layer);
                land.Quad(At(p,0),At(p,h),At(q,k),At(q,0),colour);
                if(layer==1 && MathF.Cos(a*3)>.02f)
                {
                    // Opposing headlamps and tail lamps share a ribbon below the crest.
                    var left=Ray(a)*(radius-10);
                    var right=Ray(b)*(radius-10);
                    land.Quad(At(left,h-13),At(left,h-7),At(right,k-7),At(right,k-13),
                        0x7d817c,2,from:a*radius,to:b*radius);
                }
                if(layer==0) continue;
                // Taller office clusters to the east and south. Leave open
                // ground between the low roofs and the neighbouring ridges.
                float envelope=Math.Max(MathF.Cos(a+.37f),MathF.Cos(a-1.42f));
                if(envelope<.52f && random.NextSingle()>.18f) continue;
                float tall=Mathf.SmoothStep(.95f,1,envelope);
                int count=layer==1?1:2;
                for(int j=0;j<count;j++)
                {
                    float angle=a+(j+random.NextSingle())*turn/count;
                    V axis=Ray(angle);
                    V centre=axis*(radius+random.Next(18,70));
                    float width=random.Next(9,24),depth=random.Next(8,19);
                    float top=h+random.Next(4,17)+tall*random.Next(3,layer==2?76:36);
                    V u=Right(axis)*width,v=axis*depth;
                    uint face=random.Next(3) switch {0=>0x8097aa,1=>0xa2a3a2,_=>0x88969d};
                    void Wall(V l,V r,float shade)=>land.Quad(At(l,h-9),At(l,top),At(r,top),At(r,h-9),
                        face,1,shade,from:i*48,to:i*48+V.Distance(l,r));
                    Wall(centre-u-v,centre+u-v,1);
                    Wall(centre-u-v,centre-u+v,.82f);
                    Wall(centre+u-v,centre+u+v,.89f);
                    land.Quad(At(centre-u-v,top),At(centre+u-v,top),At(centre+u+v,top),At(centre-u+v,top),0xb3b6b9);
                }
            }
        }
        return CityMesh("Midrand",land);
    }

    MeshInstance3D CityMesh(string name,Batch land)
    {
        var horizon=new MeshInstance3D { Name=name,Mesh=land.Flush(),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride=_midrandPaint??=new ShaderMaterial { Shader=Imports.CityShader??=new Shader { Code="""
                shader_type spatial;
                render_mode unshaded, cull_disabled, fog_disabled;
                uniform float darkness;
                uniform float rain;
                uniform sampler2D offices : repeat_enable, filter_linear_mipmap;
                varying float height;
                void vertex() {
                    height=VERTEX.y;
                }
                void fragment() {
                    if(PROJECTION_MATRIX[3][3]>.5) discard;
                    vec3 rgb=COLOR.rgb*mix(vec3(1.),vec3(.105,.142,.239),darkness);
                    float glow=smoothstep(.12,.75,darkness);
                    if(UV.x>1.5) {
                        float white=abs(mod(UV.y-TIME*23.,102.)-51.);
                        float red=abs(mod(UV.y+TIME*18.,74.)-37.);
                        float blur=.5*fwidth(UV.y);
                        float head=max(4.3,blur);
                        float tail=max(3.8,blur);
                        rgb+=glow*(vec3(1.,.89,.63)*(4.3/head)*(1.-smoothstep(.2,head,white))
                            +vec3(.94,.22,.07)*(3.8/tail)*(1.-smoothstep(.2,tail,red)));
                    } else if(UV.x>.5) {
                        vec2 pane=texture(offices,vec2(UV.y/5.,height/4.)/64.).rg;
                        rgb+=vec3(-.052)*pane.r+vec3(.96,.72,.44)*glow*pane.g;
                    }
                    rgb=mix(rgb,mix(vec3(.58,.65,.71),vec3(.09,.13,.21),darkness),.72*rain);
                    ALBEDO=OUTPUT_IS_SRGB?rgb:pow(max(rgb,vec3(0.)),vec3(2.2));
                }
                """ } } };
        _midrandPaint.SetShaderParameter("offices",Imports.Windows??=OfficeWindows());
        AddChild(horizon);
        return horizon;
    }
}

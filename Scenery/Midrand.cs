using System;
using Godot;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    MeshInstance3D? _midrand;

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
        var horizon=new MeshInstance3D { Name="Midrand",Mesh=land.Flush(),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride=new ShaderMaterial { Shader=new Shader { Code="""
                shader_type spatial;
                render_mode unshaded, cull_disabled, fog_disabled;
                uniform float darkness;
                uniform float rain;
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
                        rgb+=glow*(vec3(1.,.89,.63)*(1.-smoothstep(.2,4.3,white))
                            +vec3(.94,.22,.07)*(1.-smoothstep(.2,3.8,red)));
                    } else if(UV.x>.5) {
                        vec2 pane=vec2(UV.y/5.,height/4.);
                        vec2 mask=abs(fract(pane)-.5);
                        vec2 aa=clamp(fwidth(pane)*.4,vec2(.02),vec2(.27));
                        vec2 glass=1.-smoothstep(vec2(.29)-aa,vec2(.29)+aa,mask);
                        vec3 seed=fract(floor(pane).xyx*vec3(.1031,.103,.0973));
                        seed+=dot(seed,seed.yzx+33.33);
                        float light=fract((seed.x+seed.y)*seed.z);
                        rgb+=glass.x*glass.y*mix(vec3(-.052),vec3(.91,.67,.39),glow*step(.69,light));
                    }
                    rgb=mix(rgb,mix(vec3(.58,.65,.71),vec3(.09,.13,.21),darkness),.72*rain);
                    ALBEDO=OUTPUT_IS_SRGB?rgb:pow(max(rgb,vec3(0.)),vec3(2.2));
                }
                """ } } };
        AddChild(horizon);
        return horizon;
    }
}

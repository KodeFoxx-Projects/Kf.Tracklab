using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    // Keep poles in the solid geometry used by broadcast sight tests.
    // Wire is one depth-tested transparent batch across the entire route.
    readonly Batch webbing=new();
    MeshInstance3D? meshFence;
    Mesh? fenceShape;

    void CatchNet(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float start,float end)
    {
        _batch.Quad(a,b,c,d,0x46525b,-6,1,start,end);
        webbing.Quad(a,b,c,d,0x46525b,from:start,to:end);
    }

    void FinishFence()
    {
        if(meshFence==null)
        {
            if(webbing.Count==0) return;
            meshFence=new MeshInstance3D
            {
                Name="SafetyMesh",
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride=new ShaderMaterial { Shader=Imports.FenceShader??=new Shader {Code="""
                    shader_type spatial;
                    render_mode unshaded, cull_disabled, depth_draw_never;
                    varying vec2 cell;
                    void vertex() {
                        cell=vec2(UV.y,VERTEX.y)*3.;
                    }
                    void fragment() {
                        if(PROJECTION_MATRIX[3][3]>.5) discard;
                        vec2 width=max(fwidth(cell),vec2(.0001));
                        vec2 line=abs(fract(cell)-.5);
                        // Pixel coverage of each axis, fading a strand as its
                        // pitch becomes too fine. No binary distance switch.
                        vec2 aa=clamp(.042+.5*width-line,vec2(0.),width)/width;
                        aa=min(aa,.084/width)*(1.-smoothstep(vec2(.20),vec2(.55),width));
                        ALPHA=(aa.x+aa.y-aa.x*aa.y)*.87;
                        ALBEDO=OUTPUT_IS_SRGB?COLOR.rgb:pow(COLOR.rgb,vec3(2.2));
                    }
                    """ } }
            };
            AddChild(meshFence);
        }
        var previous=fenceShape;
        meshFence.Mesh=fenceShape=webbing.Flush();
        previous?.Dispose();
    }
}

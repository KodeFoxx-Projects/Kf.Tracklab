using Godot;

namespace TrackLab;

public partial class Studio
{
    readonly MeshInstance3D focusScreen=new();
    readonly ShaderMaterial focusGlass=new(),focusTracks=new();
    static readonly StringName FocusParam="focus";
    Vector3 focusSettings;
    bool focusReference = false; // Compare the original lens at the same render scale.
    int currentFocusTaps;
    bool markShaderReady;
    int FocusTaps => filmLook || quality >= 2 || focusReference ? 18 : 8;
    Shader? fullLens, compactLens;

    void InitBokeh()
    {
        // Compatibility copies the opaque image before transparency. Process
        // it first so glass, smoke, shadows and the lens glints still draw.
        focusTracks.Shader=new Shader { Code=MarkShader };
        focusGlass.RenderPriority=-120;
        focusScreen.Name="CinematicFocus";
        focusScreen.Position=Vector3.Forward*5;
        focusScreen.Mesh=new QuadMesh { Size=new Vector2(2,2) };
        focusScreen.MaterialOverride=focusGlass;
        focusScreen.IgnoreOcclusionCulling=true;
        focusScreen.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        focusScreen.Hide();
        camera.AddChild(focusScreen);
    }

    void SetCinematicFocus(float metres,float band,float aperture,int? warmupTaps=null)
    {
        if(metres<=0)
        {
            if(focusSettings.X>0)
            {
                focusScreen.Hide();
                rubber.MaterialOverride=null;
            }
            focusSettings=default;
            return;
        }
        if(focusSettings.X<=0)
        {
            focusScreen.Show();
            rubber.MaterialOverride=focusTracks;
            if(!markShaderReady)
            {
                MaterialWarmup.Submit(this,rubber.Multimesh,focusTracks);
                markShaderReady=true;
            }
        }
        int taps=warmupTaps??FocusTaps;
        if(currentFocusTaps!=taps)
        {
            currentFocusTaps=taps;
            // A uniform loop count prevents some GL drivers from unrolling
            // the aperture spiral. Compile each constant variant only once.
            if(currentFocusTaps==18)
                focusGlass.Shader=fullLens ??= new Shader { Code=BokehShader };
            else
                focusGlass.Shader=compactLens ??= new Shader {
                    Code=BokehShader.Replace("tap_count = 18","tap_count = 8")
                };
            focusSettings=default;
        }
        var settings=new Vector3(metres,band,aperture);
        if(settings==focusSettings) return;
        focusSettings=settings;
        focusGlass.SetShaderParameter(FocusParam,focusSettings);
        focusTracks.SetShaderParameter(FocusParam,focusSettings);
    }

    // Transparent tyre marks draw after the opaque image. Spread and feather
    // them sideways according to depth so they stay attached to the asphalt.
    const string MarkShader="""
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never;
        uniform vec3 focus;
        varying float defocus;
        void vertex() {
            float depth=max(.01,-(MODELVIEW_MATRIX*vec4(VERTEX,1.)).z);
            float gap=abs(depth-focus.x)-focus.y;
            float zoom=clamp(.94+.16*abs(PROJECTION_MATRIX[1][1]),1.2,3.8);
            defocus=clamp(zoom*gap/depth*focus.z,0.,1.);
            VERTEX.x*=1.+defocus*1.65;
        }
        void fragment() {
            float soft=1.-smoothstep(.98-.9*defocus,1.,abs(UV.x*2.-1.));
            ALBEDO=COLOR.rgb;
            ALPHA=COLOR.a*soft/(1.+defocus*1.8);
        }
        """;

    const string BokehShader="""
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;
        uniform sampler2D frame : hint_screen_texture, filter_linear_mipmap, repeat_disable;
        uniform sampler2D scene_depth : hint_depth_texture, filter_nearest, repeat_disable;
        uniform vec3 focus;
        const int tap_count = 18;

        void vertex() {
            POSITION=vec4(VERTEX.xy,1.,1.);
        }

        // Perspective depth only. Compare signed distances on the optical
        // axis so the whole focal plane, including the corners, stays crisp.
        float view_distance(vec2 uv, mat4 inv) {
            float z=textureLod(scene_depth,uv,0.).r;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
                z=z*2.-1.;
            #endif
            return -(inv[2].z*z+inv[3].z)/(inv[2].w*z+inv[3].w);
        }

        void fragment() {
            vec2 uv=SCREEN_UV;
            float depth=view_distance(uv,INV_PROJECTION_MATRIX);
            float gap=abs(depth-focus.x)-focus.y;
            float magnification=clamp(.94+.16*abs(PROJECTION_MATRIX[1][1]),1.2,3.8);
            float coc=clamp(magnification*gap/depth,0.,1.);
            float radius=min(20.,VIEWPORT_SIZE.y*.016*focus.z)*coc;
            if(radius<.5) discard;

            // Interleave the aperture samples across adjacent pixels. A fixed
            // phase at each pixel avoids trailing copies of rails and fences.
            // Sample the whole aperture at either quality. The slightly
            // broader mip footprint softens gaps in the eight-point spiral.
            float lod=max(0.,log2(radius*(tap_count==18 ? .36 : .41)));
            vec2 scale=radius/VIEWPORT_SIZE;
            float phase=6.2831853*fract(52.982*fract(dot(FRAGCOORD.xy,vec2(.06711056,.00583715))));
            vec2 arm=vec2(cos(phase),sin(phase));
            mat2 turn=mat2(vec2(-.737369,.675490),vec2(-.675490,-.737369));
            vec3 centre=textureLod(frame,uv,0.).rgb;
            vec3 sum=centre*.35;
            float weight=.35;
            float layer=sign(depth-focus.x);
            float blend=max(.08,min(gap,.12*focus.x));
            float area=1./float(tap_count);
            for(int i=0;i<tap_count;i++) {
                vec2 tap=uv+scale*arm*sqrt((float(i)+.5)*area);
                arm=turn*arm;
                float sample_z=view_distance(tap,INV_PROJECTION_MATRIX);
                // Reject the car silhouette when gathering the background.
                // Keep the near verge separate from the far scenery, too.
                float separation=(sample_z-focus.x)*layer-focus.y;
                float side=smoothstep(-.02,blend,separation);
                vec3 rgb=textureLod(frame,tap,lod).rgb;
                float bright=smoothstep(.70,1.,dot(rgb,vec3(.27,.60,.13)));
                float w=side*(1.+bright*2.);
                sum+=rgb*w;
                weight+=w;
            }
            ALBEDO=mix(centre,sum/weight,smoothstep(.5,2.,radius));
            ALPHA=1.;
        }
        """;
}

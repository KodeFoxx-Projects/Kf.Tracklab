using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Batch all visible emitters into a single instanced draw call.
    // Allocate once. A cut replaces the entire set before the next draw.
    const int LensLimit=12;
    MultiMesh lensMulti=null!;
    MultiMeshInstance3D lensNode=null!;
    ShaderMaterial lensMaterial=null!;
    readonly record struct Glint(Vector4 Position,Vector4 Light);
    readonly Glint[] glints=new Glint[LensLimit];
    Action<Vector3,Vector3,Color,float,float> emitLight=null!;
    Transform3D lensView;
    Projection lensProjection;
    Vector3 lastLensFocus=new(float.NaN,0,0);
    int submitted,shown;
    float lensNear;

    void InitLensFlares()
    {
        emitLight=SubmitLight;
        var shader=new Shader { Code=FlareShader };
        // Z selects the optical element. Clip-space quads keep the reflections
        // small even when a long lens projects the source near a screen edge.
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for(int i=0;i<4;i++)
        {
            surface.AddVertex(new(-1,-1,i)); surface.AddVertex(new(-1,1,i)); surface.AddVertex(new(1,1,i));
            surface.AddVertex(new(-1,-1,i)); surface.AddVertex(new(1,1,i)); surface.AddVertex(new(1,-1,i));
        }
        var mesh=surface.Commit();
        lensMulti=new MultiMesh {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
            UseColors=true, UseCustomData=true, Mesh=mesh,
            InstanceCount=LensLimit, VisibleInstanceCount=0
        };
        for(int i=0;i<LensLimit;i++) lensMulti.SetInstanceTransform(i,Transform3D.Identity);
        lensMaterial=new ShaderMaterial { Shader=shader, RenderPriority=120 };
        lensNode=new MultiMeshInstance3D {
            Name="LensFlares", Multimesh=lensMulti, MaterialOverride=lensMaterial,
            Visible=false, Position=Vector3.Forward*5, ExtraCullMargin=100,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling=true
        };
        camera.AddChild(lensNode);
    }

    void UpdateLensFlares()
    {
        if(showingLineup) return;
        // Full film focus is temporary. Outside the film a capped profile
        // only needs its selected shader and Low power can skip the pass.
        if(primingGraphics && warmupFrames==11 && useFocus) SetCinematicFocus(10,2,1,quality>=2?18:8);
        else if(primingGraphics && (warmupFrames>=5 || !filmLook && renderLimit>0 && !useFocus)) SetCinematicFocus(0,0,0);
        else if(primingGraphics) SetCinematicFocus(10,2,1,renderLimit>0 ? FocusTaps : warmupFrames==4 ? 8 : 18);
        else if(!filmLook && !useFocus) SetCinematicFocus(0,0,0);
        else if(home && warmupFrames>1) SetCinematicFocus(10,2,1);
        else if(TryCinematicFocus(out var distance,out var band,out var aperture))
            SetCinematicFocus(distance,band,aperture);
        else SetCinematicFocus(0,0,0);
        bool cinematic=circuitFlyover || home || (view==View.Lap && dialog==Dialog.None) ||
            (view==View.Race && !backInPit && (inRecovery || angle==Chase.Director));
        if(!filmLook && !useFlares || !cinematic || camera.Projection!=Camera3D.ProjectionType.Perspective)
        {
            submitted=0;
            EndLensFrame();
            return;
        }
        BeginLensFrame();
        if(home && warmupFrames>1)
        {
            DrawDarkFlare();
            return;
        }
        // Negative radius identifies the solar disc. Its depth is the sky
        // plane, independent of how far the current shot can see.
        var skyWorld=activeFilmVenue?.World ?? world;
        if(filmLook && opening>=StormStart && opening<RainPeak)
        {
            float glare=1-Mathf.SmoothStep(StormStart,StormPass,opening);
            if(glare>0) SubmitLight(camera.GlobalPosition+world.FilmSun*1000,Vector3.Zero,new(1,.79f,.51f),glare,-11.8f);
        }
        else if(skyWorld.SolarGlare>0 && rainLevel<.12f && (!changingWeather || race.Sunlight>.7f))
            SubmitLight(camera.GlobalPosition+skyWorld.RaceSun*1000,Vector3.Zero,new(1,.79f,.51f),skyWorld.SolarGlare,-11.8f);
        if(activeFilmVenue==null) details.CollectLensLights(emitLight);
        if(home)
        {
            if(film!=null && filmIndex>=0)
                foreach(var car in filmCars[filmIndex]) car.CollectLensLights(emitLight);
            else displayCar?.CollectLensLights(emitLight);
            if(FilmLiftVisible) filmCarrier!.CollectLensLights(emitLight);
        }
        else if(view==View.Race)
        {
            model.CollectLensLights(emitLight);
            doubleCar?.CollectLensLights(emitLight);
            rig?.CollectLensLights(emitLight);
        }
        EndLensFrame();
    }

    // Exercise the same depth-reading pass with zero gain under the logo
    // or on the setup draw of a direct TV launch that skips the logo.
    void DrawDarkFlare()
    {
        submitted=1;
        glints[0]=new(new(0,0,-8,.1f),Vector4.Zero);
        EndLensFrame();
    }

    void BeginLensFrame()
    {
        submitted=0;
        lensView=camera.GlobalTransform.AffineInverse();
        lensProjection=camera.GetCameraProjection();
        lensNear=camera.Near;
    }

    void SubmitLight(Vector3 worldPosition,Vector3 direction,Color colour,float power,float radius)
    {
        var p=lensView*worldPosition;
        if(p.Z>=-lensNear) return;
        var clip=lensProjection*new Vector4(p.X,p.Y,p.Z,1);
        float edge=1-Math.Max(Math.Abs(clip.X),Math.Abs(clip.Y))/clip.W;
        if(edge<=0) return;
        power*=Mathf.SmoothStep(0,.085f,edge);
        if(radius>0)
        {
            if(direction!=Vector3.Zero)
                power*=Mathf.SmoothStep(.08f,.91f,(lensView.Basis*direction).Dot(-p.Normalized()));
            // The same lamp reads brighter through a telephoto lens. Let
            // subpixel points and distant marshals dissolve into the haze.
            float size=radius*lensProjection.Y.Y/-p.Z;
            power*=Mathf.SmoothStep(.00065f,.012f,size)*(1-Mathf.SmoothStep(85,310,-p.Z));
        }
        if(!(power>.015f)) return;
        int slot=submitted;
        if(slot<LensLimit) submitted++;
        else
        {
            slot=0;
            for(int i=1;i<LensLimit;i++) if(glints[i].Light.W<glints[slot].Light.W) slot=i;
            if(glints[slot].Light.W>=power) return;
        }
        glints[slot]=new(new(p.X,p.Y,p.Z,radius),new(colour.R,colour.G,colour.B,power));
    }

    void EndLensFrame()
    {
        if(submitted==0)
        {
            if(shown>0)
            {
                lensMulti.VisibleInstanceCount=0;
                lensNode.Hide();
                shown=0;
            }
            return;
        }
        if(focusSettings!=lastLensFocus)
        {
            lastLensFocus=focusSettings;
            lensMaterial.SetShaderParameter(FocusParam,focusSettings);
        }
        for(int i=0;i<submitted;i++)
        {
            var l=glints[i].Light;
            var p=glints[i].Position;
            lensMulti.SetInstanceColor(i,new Color(l.X,l.Y,l.Z,l.W));
            lensMulti.SetInstanceCustomData(i,new Color(p.X,p.Y,p.Z,p.W));
        }
        lensMulti.VisibleInstanceCount=submitted;
        if(shown==0) lensNode.Show();
        shown=submitted;
    }

    const string FlareShader="""
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, depth_test_disabled, cull_disabled, fog_disabled, shadows_disabled;
        uniform sampler2D scene_depth : hint_depth_texture, filter_nearest, repeat_disable;
        uniform vec3 focus;
        varying flat float source_radius;
        varying flat vec4 light_rgba;
        varying flat float blur;
        varying vec2 local;
        varying flat float element;
        varying flat vec2 light_uv;
        varying flat vec2 sample_step;
        varying flat float depth_limit;
        varying flat float axis;

        void vertex() {
            vec4 src=INSTANCE_CUSTOM;
            vec4 col=COLOR;
            source_radius=src.w;
            light_rgba=col;
            vec4 clip=PROJECTION_MATRIX*vec4(src.xyz,1.);
            vec2 ndc=clip.xy/clip.w;
            vec2 aspect=vec2(VIEWPORT_SIZE.y/VIEWPORT_SIZE.x,1.);
            light_uv=ndc*.5+.5;
            bool sun=src.w<0.;
            float r=abs(src.w*PROJECTION_MATRIX[1][1])/clip.w;
            sample_step=aspect*max(.35/VIEWPORT_SIZE.y,.225*r);
            // Compare against the near surface of the lens in reversed Z.
            vec4 face=PROJECTION_MATRIX*vec4(0.,0.,min(-.001,src.z+max(.028,src.w*1.14)),1.);
            depth_limit=face.z/face.w;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
                depth_limit=depth_limit*.5+.5;
            #endif
            if(sun) depth_limit=0.;
            axis=smoothstep(.04,.65,length(ndc));
            float gap=abs(clip.w-focus.x)-focus.y;
            blur=(sun || focus.x<=0.)?0.:smoothstep(.0,.6,gap/clip.w)*focus.z;
            element=VERTEX.z;
            local=VERTEX.xy;
            float size=sun?.60:clamp(.105+4.4*r,.11,.31);
            vec2 offset=vec2(size*1.97,size)*aspect;
            float origin=1.;
            if(element>.5) {
                origin=element<1.5?.52:(element<2.5?-.37:-.81);
                float iris=element<1.5?.042:(element<2.5?.126:.067);
                offset=aspect*iris*(sun?1.:size*2.35);
                if(axis==0. || (!sun && col.w<.25)) offset=vec2(0.);
            }
            POSITION=vec4(ndc*origin+local*offset,1.,1.);
        }

        void fragment() {
            // Compute the cheap analytic mask first so transparent quad corners
            // skip all 9 scene_depth fetches.
            bool sun=source_radius<0.;
            vec3 tint=light_rgba.rgb;
            vec3 rgb;
            if(element<.5) {
                vec2 p=local*vec2(1.97,1.);
                float r=length(p);
                float falloff=1.-smoothstep(.51,1.,r);
                float streak=exp(-abs(p.y)*65.-abs(p.x)*1.95)*(1.-smoothstep(1.,1.95,abs(p.x)));
                if(falloff<=.0001 && streak<=.0005) discard;
                float halo=exp(-4.3*r)*.32+exp(-11.*r)*.96;
                vec2 rays=abs(vec2(p.x+p.y,p.x-p.y));
                float star=exp(-min(rays.x,rays.y)*54.-r*4.6);
                vec3 glass=mix(tint,vec3(.50,.73,1.),sun?.20:.12);
                rgb=tint*halo*falloff+glass*(.62*streak+.39*star*falloff);
                // Out-of-focus LEDs resolve into coloured aperture discs.
                float iris=max(abs(p.y),dot(abs(p),vec2(.866025,.5)));
                float bokeh=1.-smoothstep(.18,.22,iris);
                rgb+=vec3(.62)*exp(-r*36.);
                rgb=mix(rgb,tint*(.51*bokeh+.25*halo*falloff),clamp(blur,0.,1.));
            } else {
                // A faint hexagonal iris, with a warmer outer reflection.
                vec2 a=abs(local);
                float r=max(a.y,dot(a,vec2(.866025,.5)));
                if(r>.98) discard;
                float rim=exp(-abs(r-.76)*16.);
                float core=1.-smoothstep(.46,.93,r);
                vec3 coat=element<1.5?vec3(.53,1.,.85):(element<2.5?vec3(.41,.70,1.):vec3(1.,.55,.29));
                rgb=coat*(.076*core+.094*rim)*axis*(sun?1.12:.64*smoothstep(.25,.86,light_rgba.w));
            }
            if(dot(rgb,rgb)<1e-7) discard;
            // All elements sample the same disc, even the ghosts on the
            // far side of the picture. No previous-frame visibility lag.
            float visible=0.;
            for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++) {
                vec2 tap=light_uv+vec2(float(x),float(y))*sample_step;
                float z=textureLod(scene_depth,tap,0.).r;
                visible+=step(z,depth_limit+.0000001);
            }
            if(visible<.5) discard;
            ALBEDO=rgb*light_rgba.w*(visible/9.);
            ALPHA=1.;
        }
        """;
}

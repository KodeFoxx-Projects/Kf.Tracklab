using Godot;
using System;
using System.Collections.Generic;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // One mirrored, unlit view of the static circuit at most, shared by
    // coplanar water. Different levels use the sky until they are closest.
    readonly List<(Vector3 Centre,float Radius)> _waterSites=[];
    internal int WaterBodyCount => _waterSites.Count;
    private void RegisterWater(V centre,float worldY,float radius) =>
        _waterSites.Add((At(centre,worldY),radius));
    SubViewport? _mirror;
    Camera3D? _mirrorCamera;
    MeshInstance3D? _mirrorMesh;
    ShaderMaterial? _mirrorPaint;
    float? _mirrorLevel;
    bool? _headless;
    Transform3D _mirrorLastPose;
    float _mirrorLastFov,_mirrorLastNear,_mirrorLastFar;
    Camera3D.KeepAspectEnum _mirrorLastAspect;
    bool _mirrorDirty;
    internal bool ReflectingWater => _mirrorLevel.HasValue;

    void CreateMirror()
    {
        _mirror=new SubViewport {
            Name="WaterReflection", OwnWorld3D=true, TransparentBg=true, Disable3D=false,
            HandleInputLocally=false, GuiDisableInput=true,
            RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled
        };
        AddChild(_mirror);
        _mirrorCamera=new Camera3D();
        _mirror.AddChild(_mirrorCamera);
        _mirrorPaint=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, fog_disabled;
            """ + "\n" + DecorationShader + "\n" + """
            uniform float level;
            varying vec2 xz;
            varying float h;
            void vertex(){ h=VERTEX.y; xz=VERTEX.xz; }
            void fragment(){
                if(scenery_grid.z>0. && abs(COLOR.a-.25)<.01 && scenery(xz).r>.25) discard;
                if(h<level+.012 || (UV.x< -1.5 && UV.x> -3.5)) discard;
                ALBEDO=OUTPUT_IS_SRGB?COLOR.rgb:pow(COLOR.rgb,vec3(2.2));
            }
            """ } };
        ApplyDecorations(_mirrorPaint);
        _mirrorMesh=new MeshInstance3D {
            Mesh=_surfaceShape, MaterialOverride=_mirrorPaint,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        _mirror.AddChild(_mirrorMesh);
        _finish.SetShaderParameter("water_view",_mirror.GetTexture());
    }

    void StopMirror()
    {
        if(!_mirrorLevel.HasValue) return;
        _mirrorLevel=null;
        _mirror!.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        _finish.SetShaderParameter("water_reflect",false);
    }

    void UpdateMirror()
    {
        if(_waterSites.Count==0 || !_detailedLight || _economy || !_perspective || !IsVisibleInTree())
        { StopMirror(); return; }
        var viewport=GetViewport();
        var cam=viewport.GetCamera3D();
        if(cam==null || cam.Projection!=Camera3D.ProjectionType.Perspective ||
            (_headless??=DisplayServer.GetName()=="headless"))
        { StopMirror(); return; }
        var pose=cam.GlobalTransform;
        var origin=pose.Origin;
        var size=viewport.GetVisibleRect().Size;
        if(size.X<1 || size.Y<1) { StopMirror(); return; }
        float aspect=size.X/size.Y;
        float tangent=Mathf.Tan(Mathf.DegToRad(cam.Fov)*.5f);
        float tx=cam.KeepAspect==Camera3D.KeepAspectEnum.Width?tangent:tangent*aspect;
        float ty=tx/aspect;
        float sx=Mathf.Sqrt(1+tx*tx),sy=Mathf.Sqrt(1+ty*ty);
        var inverse=pose.Basis.Transposed();
        float nearest=580, y=float.NaN;
        foreach(var site in _waterSites)
        {
            var diff=site.Centre-origin;
            if(diff.Y>=0) continue;
            // Test the bounding sphere against the view planes before
            // choosing a level. Avoid allocating a frustum array per frame.
            Vector3 local=inverse*diff;
            if(-local.Z+site.Radius<cam.Near || -local.Z-site.Radius>cam.Far ||
                Math.Abs(local.X)+local.Z*tx>site.Radius*sx ||
                Math.Abs(local.Y)+local.Z*ty>site.Radius*sy) continue;
            float distance=diff.Length()-site.Radius;
            if(distance>=nearest) continue;
            nearest=distance;
            y=site.Centre.Y;
        }
        if(!float.IsFinite(y)) { StopMirror(); return; }
        if(_mirror==null) CreateMirror();
        float scale=Math.Min(480/size.X,640/size.Y);
        var small=new Vector2I(Math.Max(1,Mathf.RoundToInt(size.X*scale)),Math.Max(1,Mathf.RoundToInt(size.Y*scale)));
        if(_mirror!.Size!=small) { _mirror.Size=small; _mirrorDirty=true; }
        if(_mirrorLevel!=y)
        {
            _mirrorPaint!.SetShaderParameter("level",y);
            _finish.SetShaderParameter("water_level",y);
            _finish.SetShaderParameter("water_reflect",true);
            _mirrorLevel=y;
            _mirrorDirty=true;
        }
        static Vector3 Flip(Vector3 v)=>new(v.X,-v.Y,v.Z);
        // Keep a right-handed camera basis and undo the vertical flip in UV space.
        var b=pose.Basis;
        var mirrorPose=new Transform3D(new Basis(Flip(b.X),-Flip(b.Y),Flip(b.Z)),Flip(origin)+Vector3.Up*(2*y));
        if(!_mirrorDirty && _mirrorLastPose==mirrorPose && _mirrorLastFov==cam.Fov &&
            _mirrorLastNear==cam.Near && _mirrorLastFar==cam.Far && _mirrorLastAspect==cam.KeepAspect)
            return;
        _mirrorDirty=false;
        _mirrorLastPose=mirrorPose;
        _mirrorLastFov=cam.Fov;
        _mirrorLastNear=cam.Near;
        _mirrorLastFar=cam.Far;
        _mirrorLastAspect=cam.KeepAspect;
        var lens=_mirrorCamera!;
        lens.KeepAspect=cam.KeepAspect;
        lens.SetPerspective(cam.Fov,cam.Near,cam.Far);
        lens.Transform=mirrorPose;
        _mirror.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    // UV.y is exposed fetch, from sheltered ponds to broad rivers. Wind
    // direction and phase are shared with the flags, clouds and wet tarmac.
    const string WaterShader="""
        global uniform vec2 tracklab_wind;
        uniform sampler2D water_view : filter_linear, repeat_disable;
        uniform bool water_reflect;
        uniform float water_level;

        vec2 impact(vec2 p,float time,float rain) {
            vec2 tile=floor(p);
            float seed=rand2(tile);
            float age=fract(time+seed);
            vec2 v=fract(p)-.5-(vec2(rand2(tile+9.),rand2(tile-6.))-.5)*.33;
            float d=length(v);
            float delta=d-.31*age;
            float envelope=(1.-age)*smoothstep(0.,.07,age)*(1.-smoothstep(.0,.075,abs(delta)));
            return (v/max(.001,d))*sin(delta*95.)*envelope*step(seed,rain);
        }
        vec3 water_colour(vec3 tint,vec2 p,float h,float fetch,float px,vec3 eye,vec2 screen) {
            float power=clamp(length(tracklab_wind),0.,2.);
            vec2 axis=power>.001?tracklab_wind/power:vec2(.31,-.95);
            vec2 crosswind=vec2(-axis.y,axis.x);
            vec2 q=p-tracklab_cloud_drift*(12.+fetch*15.);
            if(fetch>.95) q+=TIME*vec2(-.045,.14);
            vec2 s=vec2(dot(q,axis),dot(q,crosswind));
            float chop=(.013+.069*power)*(.36+.83*fetch);
            float fine=1.-smoothstep(.08,.72,px);
            vec2 phase=s*vec2(1.05,.48)/(.55+fetch);
            float roll=sin(phase.x+1.9*noise(s*.054))*.46+sin(phase.x*.7+phase.y*.79)*.24;
            vec2 slope=axis*roll+crosswind*(noise(s*.37)*.87);
            slope+=axis*noise(s*vec2(1.85,.56))*1.38;
            if(fine>0.) {
                vec2 secondary=p-tracklab_cloud_drift*8.;
                slope+=fine*vec2(noise(secondary*vec2(2.2,5.1)),noise(secondary*vec2(5.6,1.3)));
            }
            slope*=chop*(1.-smoothstep(.5,5.,px));
            if(wetness>.001 && px<.15) {
                vec2 drops=impact(p*1.35,TIME*1.73,wetness);
                if(detailed_light) drops+=impact(p*1.81+1.92,TIME*2.08,wetness);
                slope+=.19*drops*(1.-smoothstep(.025,.15,px));
            }
            vec3 normal=normalize(vec3(slope.x,1.,slope.y));
            vec3 ray=reflect(-eye,normal);
            float fresnel=pow(1.-clamp(dot(eye,normal),0.,1.),4.);
            float cloud=noise(ray.xz/(max(ray.y,.06)+.09)-tracklab_cloud_drift);
            vec3 sun=normalize(vec3(-.62,.221,-.78));
            float glint=max(0.,dot(ray,sun));
            vec3 dusk=mix(vec3(.24,.57,.82),vec3(1.,.61,.34),pow(glint,24.));
            vec3 sky=mix(dusk,vec3(.24,.43,.66),smoothstep(.0,.68,ray.y));
            sky=mix(sky,vec3(.50,.58,.64),overcast)+cloud*(.13-.064*overcast);
            vec3 shine=vec3(1.,.88,.62)*(.24*pow(glint,40.)+1.08*pow(glint,560.))*(1.-overcast);
            if(water_reflect && abs(water_level-h)<.04) {
                vec2 uv=vec2(screen.x,1.-screen.y)+slope*vec2(.114,.27);
                vec4 bank=texture(water_view,uv);
                vec2 edge=min(uv,1.-uv);
                float mask=bank.a*smoothstep(0.,.035,min(edge.x,edge.y));
                sky=mix(sky,bank.rgb*.85,mask);
                shine*=1.-mask;
            }
            vec3 deep=tint*(.73+.16*noise(p*.051)+.12*roll);
            float shallow=1.-smoothstep(.08,.36,fetch);
            float reflect_mix=(.24-.09*shallow)+(.63-.22*shallow)*fresnel;
            return mix(deep,sky,reflect_mix)+shine*(1.-.35*shallow);
        }
        """;
}

using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    const int SprayPairs=18;
    float rainLevel,rainTime,sprayClock;
    MultiMeshInstance3D? drops;
    MultiMeshInstance3D spray=null!;
    ShaderMaterial rainPaint=null!;
    readonly float[] sprayBuffer=new float[SprayPairs*2*12];
    readonly (Vector3 centre,Vector3 side,float strength)[] sprayTrail=new (Vector3,Vector3,float)[SprayPairs];
    int sprayIndex;

    void SetWeather(float amount)
    {
        float rain=float.IsFinite(amount)?Math.Clamp(amount,0,1):0;
        if(rain==0 && rainLevel==0) return;
        rainLevel=rain;
        world.WetSurface(rain);
        Array.Clear(sprayTrail);
        sprayClock=rainTime=sprayIndex=0;
        if(rain>0 && drops==null) PrepareRain();
        if(drops==null) return;
        drops.Hide();
        spray.Hide();
        rainPaint.SetShaderParameter("density",rain);
        drops.Multimesh.VisibleInstanceCount=(int)(drops.Multimesh.InstanceCount*rain);
    }

    void UpdateWeather(float delta)
    {
        if(rainLevel<=0 || drops==null) return;
        bool perspective=camera.Projection==Camera3D.ProjectionType.Perspective;
        drops.Visible=perspective;
        if(!perspective || racePaused)
        {
            if(!perspective) spray.Hide();
            return;
        }
        float dt=Math.Clamp(delta,0,.1f);
        rainTime+=dt;
        rainPaint.SetShaderParameter("clock",rainTime);
        float rush=angle==Chase.Chase && !inRecovery ? Mathf.SmoothStep(4,74,race.Speed):0;
        rainPaint.SetShaderParameter("rush",rush);
        rainPaint.SetShaderParameter("aspect",Size.Y/Math.Max(1f,Size.X));
        if(inRecovery || race.Surface is Surface.Gravel or Surface.Grass)
        {
            if(spray.Visible) Array.Clear(sprayTrail);
            spray.Hide();
            return;
        }
        // Leave the spray at the tyre contacts as the car turns away. The
        // two short trails share one upload at 30 Hz, regardless of FPS.
        sprayClock+=dt;
        if(sprayClock<1f/30) return;
        sprayClock%=1f/30;
        float strength=Mathf.SmoothStep(3,56,race.Speed)*rainLevel;
        var transform=model.GlobalTransform;
        bool truck=carClass==CarClass.Truck;
        float axle=carClass==CarClass.GT?1.38f:1.8f;
        sprayIndex=(sprayIndex+1)%SprayPairs;
        sprayTrail[sprayIndex]=(transform*new Vector3(0,.15f,axle+.28f),transform.Basis.X,strength);
        int n=0;
        for(int i=0;i<SprayPairs;i++)
        {
            var (point,side,power)=sprayTrail[(sprayIndex+SprayPairs-i)%SprayPairs];
            if(power<=.001f || point.DistanceSquaredTo(transform.Origin)>50*50) continue;
            float age=(float)i/SprayPairs;
            float spread=.45f+age*(1.5f+2.6f*power);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var p=point+side*(sign*((truck?1.02f:.84f)+age*1.1f));
                p.Y+=age*(.72f+1.23f*power);
                sprayBuffer[n]=spread;
                sprayBuffer[n+3]=p.X;
                sprayBuffer[n+5]=spread*.78f;
                sprayBuffer[n+7]=p.Y;
                sprayBuffer[n+10]=power*(1-age);
                sprayBuffer[n+11]=p.Z;
                n+=12;
            }
        }
        spray.Visible=n>0;
        if(n==0) return;
        spray.Multimesh.Buffer=sprayBuffer;
        spray.Multimesh.VisibleInstanceCount=n/12;
    }

    void PrepareRain()
    {
        MultiMeshInstance3D Batch(string name,int count,ShaderMaterial material)
        {
            var instances=new MultiMesh
            {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=new QuadMesh(), InstanceCount=count, VisibleInstanceCount=0,
                CustomAabb=new Aabb(Vector3.One*-10000,Vector3.One*20000)
            };
            for(int i=0;i<count;i++) instances.SetInstanceTransform(i,Transform3D.Identity);
            var node=new MultiMeshInstance3D
            {
                Name=name,Visible=false,Multimesh=instances,MaterialOverride=material,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(node);
            return node;
        }

        // Tiny instanced streaks before the broadcast grade and behind the HUD.
        // No screen read, extra viewport or fullscreen alpha pass.
        rainPaint=new ShaderMaterial { RenderPriority=108, Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
            uniform float density;
            uniform float clock;
            uniform float aspect;
            uniform float rush;
            varying float strength;
            float random_at(float id) { return fract(sin(id*1.237)*435.754); }
            void vertex() {
                float index=float(INSTANCE_ID)+1.;
                float phase=clock*(1.33+random_at(index)*2.1)+random_at(index+11.);
                float proximity=random_at(index+142.);
                float side=random_at(index+floor(phase)*29.)*2.15-1.075;
                vec2 anchor=vec2(side,1.05-2.1*fract(phase));
                float size=.009+.018*proximity;
                vec2 fall=vec2(-.18+anchor.x*rush*2.5,-1.+min(0.,anchor.y)*rush);
                anchor.x-=.12*fract(phase)*aspect;
                vec2 edge=normalize(vec2(-fall.y,fall.x));
                vec2 offset=fall*size*(UV.y-.5)+edge*(UV.x-.5)*(.0014+.0016*proximity);
                POSITION=vec4(anchor+offset*vec2(aspect,1.),0.,1.);
                strength=(.09+.19*proximity)*(.56+.44*density);
            }
            void fragment() {
                ALBEDO=vec3(.8,.88,.94);
                ALPHA=strength*(1.-smoothstep(.05,.5,abs(UV.y-.5)));
            }
            """ } };
        drops=Batch("Rain",850,rainPaint);
        spray=Batch("TyreSpray",SprayPairs*2,new ShaderMaterial {Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
            varying float mist;
            void vertex() {
                vec3 centre=MODELVIEW_MATRIX[3].xyz;
                mist=length(MODEL_MATRIX[2].xyz)*smoothstep(1.6,4.,-centre.z);
                VERTEX=centre+vec3(VERTEX.x*length(MODEL_MATRIX[0].xyz),VERTEX.y*length(MODEL_MATRIX[1].xyz),0.);
            }
            void fragment() {
                vec2 p=UV*2.-1.;
                float plume=max(0.,1.-dot(p,p));
                ALBEDO=vec3(.74,.82,.87);
                ALPHA=.35*mist*plume*plume;
            }
            """ } });
    }
}

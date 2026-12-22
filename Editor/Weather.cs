using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    const int SprayPairs=18;
    float rainLevel,rainTime,sprayClock;
    bool weatherActive;
    MultiMeshInstance3D? drops;
    MultiMeshInstance3D spray=null!;
    ShaderMaterial rainPaint=null!;
    readonly StringName rainDensityParam=new("density"),rainClockParam=new("clock"),
        rainRushParam=new("rush"),rainAspectParam=new("aspect");
    readonly float[] sprayBuffer=new float[SprayPairs*2*12];
    readonly (Vector3 centre,Vector3 side,Vector2 strength)[] sprayTrail=new (Vector3,Vector3,Vector2)[SprayPairs];
    int sprayIndex;
    bool cabinRain;

    void CabinRain(bool inside)
    {
        if(drops==null || cabinRain==inside) return;
        cabinRain=inside;
        rainPaint.SetShaderParameter("cabin",inside);
    }

    void SetWeather(float amount)
    {
        SetRainIntensity(amount);
        CabinRain(false);
        weatherActive=rainLevel>0;
        world.WetSurface(rainLevel);
        Array.Clear(sprayTrail);
        sprayClock=rainTime=lensClock=sprayIndex=0;
        lensWater=rainLevel;
        spray?.Hide();
        lensRain?.Hide();
    }

    // Air and asphalt dry at different rates. A change in rainfall alone
    // must not erase the existing tyre plumes or rewind the animation.
    void SetRainIntensity(float amount)
    {
        float rain=float.IsFinite(amount)?Math.Clamp(amount,0,1):0;
        if(rain==rainLevel) return;
        rainLevel=rain;
        if(rain>0) weatherActive=true;
        if(rain>0 && drops==null) PrepareRain();
        if(drops==null) return;
        drops.Visible=rain>0 && camera.Projection==Camera3D.ProjectionType.Perspective;
        rainPaint.SetShaderParameter(rainDensityParam,rain);
        drops.Multimesh.VisibleInstanceCount=(int)(drops.Multimesh.InstanceCount*rain);
    }

    void UpdateWeather(float delta)
    {
        if(!weatherActive || drops==null) return;
        bool perspective=camera.Projection==Camera3D.ProjectionType.Perspective;
        float dt=racePaused ? 0 : Math.Clamp(delta,0,.1f);
        bool mounted=angle==Chase.Onboard && !inRecovery;
        float rush=(angle==Chase.Chase || mounted) && !inRecovery ? Mathf.SmoothStep(4,74,race.Speed):0;
        CabinRain(mounted && model.InCabin);
        UpdateLensRain(dt,rush,perspective && !cabinRain);
        drops.Visible=perspective && rainLevel>0;
        if(!perspective)
        {
            if(spray.Visible) Array.Clear(sprayTrail);
            spray.Hide();
            return;
        }
        rainTime+=dt;
        if(rainLevel>0)
        {
            rainPaint.SetShaderParameter(rainClockParam,rainTime);
            rainPaint.SetShaderParameter(rainRushParam,rush);
            rainPaint.SetShaderParameter(rainAspectParam,Math.Max(1f,Size.Y)/Math.Max(1f,Size.X));
        }
        if(racePaused) return;
        float water=race.Wetness>0 || changingWeather?race.LocalWetness:rainLevel;
        if(water<=0 || inRecovery)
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
        float Strength(int corner)
        {
            var patch=race.Patch(corner);
            if(!patch.Rubber || patch.Load<=0 || patch.Surface is Surface.Gravel or Surface.Grass ||
                race.Wheel(corner) is WheelDamage.Detached or WheelDamage.Hanging) return 0;
            return Mathf.SmoothStep(3,56,race.Speed)*(race.Wetness>0 || changingWeather?patch.Water:water);
        }
        var strength=new Vector2(Strength(2),Strength(3));
        var transform=model.GlobalTransform;
        bool truck=carClass==CarClass.Truck;
        float axle=carClass switch {CarClass.GT=>1.38f,CarClass.ClioCup=>1.29f,CarClass.M2CS=>1.35f,_=>1.8f};
        sprayIndex=(sprayIndex+1)%SprayPairs;
        sprayTrail[sprayIndex]=(transform*new Vector3(0,.15f,axle+.28f),transform.Basis.X,strength);
        int n=0;
        for(int i=0;i<SprayPairs;i++)
        {
            var (point,side,powers)=sprayTrail[(sprayIndex+SprayPairs-i)%SprayPairs];
            if(point.DistanceSquaredTo(transform.Origin)>50*50) continue;
            float age=(float)i/SprayPairs;
            for(int sign=-1;sign<=1;sign+=2)
            {
                float power=sign<0?powers.X:powers.Y;
                if(power<=.001f) continue;
                float spread=.45f+age*(1.5f+2.6f*power);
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
        ulong started=Time.GetTicksUsec();
        MultiMeshInstance3D Batch(string name,int count,ShaderMaterial material)
        {
            var instances=new MultiMesh
            {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=new QuadMesh(), InstanceCount=count, VisibleInstanceCount=0,
                CustomAabb=new Aabb(Vector3.One*-10000,Vector3.One*20000)
            };
            // Three packed 3x4 rows per transform. One upload avoids a
            // managed/native call for every drop on the first wet frame.
            var transforms=new float[count*12];
            for(int i=0;i<transforms.Length;i+=12)
                transforms[i]=transforms[i+5]=transforms[i+10]=1;
            instances.Buffer=transforms;
            var node=new MultiMeshInstance3D
            {
                Name=name,Visible=false,Multimesh=instances,MaterialOverride=material,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(node);
            return node;
        }

        // Distant rain falls almost vertically. The nearest drops travel
        // faster and fan out from the vanishing point in the chase camera.
        rainPaint=new ShaderMaterial { RenderPriority=108, Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
            uniform bool cabin=false;
            uniform float density;
            uniform float clock;
            uniform float aspect;
            uniform float rush;
            varying float strength;
            float random_at(float id) {
                id=fract(id*.1031);
                id*=id+33.33;
                return fract(id*(id+id));
            }
            void vertex() {
                float index=float(INSTANCE_ID)+1.;
                float depth=random_at(index+142.);
                float phase=clock*(.81+1.68*depth+.58*random_at(index))+random_at(index+11.);
                float seed=index+mod(floor(phase),127.)*29.31;
                float near_drop=depth*depth;
                float side=random_at(seed)*2.5-1.25;
                float wind=-.13+.075*sin(clock*1.46)+.08*(random_at(seed+17.)-.5);
                float f=fract(phase)-.5;
                float flow=rush*(.32+near_drop*1.1);
                float drift=side*flow+wind*aspect*2.2;
                vec2 anchor=vec2(side+f*drift,-2.2*f);
                vec2 fall=vec2(drift/aspect,-2.2)/2.2;
                float size=(.011+.055*near_drop)*(.55+.84*random_at(seed+91.));
                vec2 edge=normalize(vec2(-fall.y,fall.x));
                vec2 offset=fall*size*(UV.y-.5)+edge*(UV.x-.5)*(.0026+.0029*near_drop);
                // Use the active projection for the closed-car rain plane.
                // The roof, dash and driver hide the streaks behind them.
                vec4 glass=PROJECTION_MATRIX*vec4(0.,0.,-2.4,1.);
                POSITION=vec4(anchor+offset*vec2(aspect,1.),cabin?glass.z/glass.w:1.,1.);
                strength=(.14+.26*near_drop)*(.58+.42*density)*(.52+.70*random_at(seed+61.));
            }
            void fragment() {
                ALBEDO=vec3(.8,.88,.94);
                ALPHA=strength*(1.-smoothstep(.04,.5,abs(UV.y-.5)))*(1.-smoothstep(.0,.5,abs(UV.x-.5)));
            }
            """ } };
        drops=Batch("Rain",850,rainPaint);
        ulong rainReady=Time.GetTicksUsec();
        spray=Batch("TyreSpray",SprayPairs*2,new ShaderMaterial {Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
            varying float mist;
            void vertex() {
                vec3 centre=MODELVIEW_MATRIX[3].xyz;
                // Spray quads always face the lens. The unused signed depth
                // scale carries opacity, negative for the close-up kerb spray.
                mist=MODEL_MATRIX[2].z*smoothstep(1.6,4.,-centre.z);
                VERTEX=centre+vec3(VERTEX.x*length(MODEL_MATRIX[0].xyz),VERTEX.y*length(MODEL_MATRIX[1].xyz),0.);
            }
            void fragment() {
                vec2 p=UV*2.-1.;
                float plume=max(0.,1.-dot(p,p));
                ALBEDO=vec3(.74,.82,.87);
                ALPHA=.35*mist*plume*plume;
                if (mist<0.) {
                    // Irregular bright drops travel with each arc of water.
                    // Keep the edge broken up over the darker bodywork.
                    vec2 grid=UV*vec2(14.,11.);
                    vec2 cell=floor(grid);
                    vec3 seed=fract(vec3(cell.xyx)*vec3(.1031,.1030,.0973));
                    seed+=dot(seed,seed.yzx+33.33);
                    vec3 r=fract((seed.xxy+seed.yzz)*seed.zyx);
                    vec2 delta=fract(grid)-(.18+.64*r.xy);
                    float drop=1.-smoothstep(.04,.11+.16*r.z,length(delta*vec2(1.,.72)));
                    ALBEDO=vec3(.82,.93,1.)+.38*drop;
                    ALPHA=min(.94,-mist*plume*(.21*plume+.76*drop));
                }
            }
            """ } });
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"rain setupMs={(rainReady-started)*.001:F2} spraySetupMs={(Time.GetTicksUsec()-rainReady)*.001:F2}"));
    }
}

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
    readonly (Vector3 centre,Vector3 side,Vector2 strength,float time)[] sprayTrail=
        new (Vector3,Vector3,Vector2,float)[SprayPairs];
    int sprayIndex;
    bool cabinRain;

    // Prime the Compatibility pipelines during wet setup. No synthetic rain,
    // water samples or tyre contacts enter the simulation or replay.
    bool primedSpray;
    void PrepareWetDraw()
    {
        if(DisplayServer.GetName()=="headless" ||
            RenderingServer.GetCurrentRenderingMethod()!="gl_compatibility") return;
        if(drops==null)
        {
            PrepareRain();
            // Screen-space rain bypasses the normal camera clip planes.
            MaterialWarmup.Submit(this,drops!.Multimesh,rainPaint);
        }
        if(!primedSpray)
        {
            MaterialWarmup.Submit(this,spray.Multimesh,spray.MaterialOverride);
            primedSpray=true;
        }
        if(lensRain==null && useLensDrops && quality>0)
        {
            // A transparent first draw avoids the screen-copy pipeline
            // compiling at the first visible bead. Leave the live lens hidden.
            var lens=CreateRainLens();
            var dry=new ShaderMaterial { Shader=lensPaint.Shader };
            dry.SetShaderParameter(lensSizeParam,Size);
            dry.SetShaderParameter(lensGlassParam,Vector4.Zero);
            var proxy=new MultiMeshInstance2D { Multimesh=lens.Multimesh,Material=dry };
            AddChild(proxy);
            RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
                new Callable(proxy,Node.MethodName.QueueFree),(uint)GodotObject.ConnectFlags.OneShot);
        }
    }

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
        world.RoadLights(null);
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

    // Both live and recorded cameras project streaks over the perspective
    // view. The circuit map and orthographic aerial camera stay unobscured.
    void ShowRain(float clock,float rush)
    {
        if(drops==null) return;
        drops.Visible=rainLevel>0 && camera.Projection==Camera3D.ProjectionType.Perspective;
        if(!drops.Visible) return;
        rainPaint.SetShaderParameter(rainClockParam,clock);
        rainPaint.SetShaderParameter(rainRushParam,rush);
        rainPaint.SetShaderParameter(rainAspectParam,Math.Max(1f,Size.Y)/Math.Max(1f,Size.X));
    }

    void UpdateWeather(float delta)
    {
        if(!weatherActive || drops==null) return;
        world.RoadLights(race.TrackWetness>0 && !inRecovery?model:null);
        bool perspective=camera.Projection==Camera3D.ProjectionType.Perspective;
        float dt=racePaused ? 0 : Math.Clamp(delta,0,.1f);
        bool mounted=angle==Chase.Onboard && !inRecovery;
        float rush=(angle==Chase.Chase || mounted) && !inRecovery ? Mathf.SmoothStep(4,74,race.Speed):0;
        CabinRain(mounted && model.InCabin);
        UpdateLensRain(dt,rush,perspective && !cabinRain);
        if(perspective) rainTime+=dt;
        ShowRain(rainTime,rush);
        if(!perspective)
        {
            if(spray.Visible) Array.Clear(sprayTrail);
            spray.Hide();
            return;
        }
        if(racePaused) return;
        float water=race.Wetness>0 || changingWeather?race.LocalWetness:rainLevel;
        if(inRecovery)
        {
            if(spray.Visible) Array.Clear(sprayTrail);
            spray.Hide();
            return;
        }
        // Crossing a dry groove stops emission. The airborne wake still
        // belongs to the wet contacts behind the car.
        if(water<=0 && !spray.Visible) return;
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
        var strength=water>0?new Vector2(Strength(2),Strength(3)):Vector2.Zero;
        int count=BuildSpray(model.GlobalTransform,strength,rainTime,carClass);
        spray.Visible=count>0;
        if(count==0) return;
        spray.Multimesh.Buffer=sprayBuffer;
        spray.Multimesh.VisibleInstanceCount=count;
    }

    int BuildSpray(Transform3D transform,Vector2 strength,float time,CarClass vehicle)
    {
        bool truck=vehicle==CarClass.Truck;
        float axle=vehicle switch {CarClass.GT=>1.38f,CarClass.ClioCup=>1.29f,CarClass.M2CS=>1.35f,CarClass.FunCup=>1.205f,_=>1.8f};
        sprayIndex=(sprayIndex+1)%SprayPairs;
        sprayTrail[sprayIndex]=(transform*new Vector3(0,.15f,axle+.28f),transform.Basis.X,strength,time);
        int n=0;
        for(int i=0;i<SprayPairs;i++)
        {
            ref var sample=ref sprayTrail[(sprayIndex+SprayPairs-i)%SprayPairs];
            var (point,side,powers,born)=sample;
            if(powers==Vector2.Zero) continue;
            if(point.DistanceSquaredTo(transform.Origin)>50*50)
            {
                sample=default;
                continue;
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                float power=sign<0?powers.X:powers.Y;
                if(power<=.001f) continue;
                // Power already includes tyre speed and local depth. Use
                // elapsed seconds so missed draws never stretch the plume.
                float age=(time-born)/(.18f+.42f*power);
                if(age<0 || age>=1) continue;
                float spread=.45f+age*(1.5f+2.6f*power);
                var p=point+side*(sign*((truck?1.02f:.84f)+age*1.1f));
                p.Y+=age*(.72f+1.23f*power);
                // Connect neighbouring wet contacts, never a dry patch or a
                // teleport. Pack the horizontal step in the unused depth axis.
                var prior=sprayTrail[(sprayIndex+SprayPairs-i-1)%SprayPairs];
                Vector3 step=prior.centre-point;
                if(i==SprayPairs-1 || born<=prior.time || born-prior.time>.09f ||
                    (sign<0?prior.strength.X:prior.strength.Y)<=.001f || step.LengthSquared()>36)
                    step=Vector3.Zero;
                sprayBuffer[n+2]=step.X;
                sprayBuffer[n+6]=step.Z;
                sprayBuffer[n]=spread;
                sprayBuffer[n+3]=p.X;
                sprayBuffer[n+5]=spread*.78f;
                sprayBuffer[n+7]=p.Y;
                sprayBuffer[n+10]=SprayTag+power*(1-age);
                sprayBuffer[n+11]=p.Z;
                n+=12;
            }
        }
        return n/12;
    }

    // Reserve negative strength for the film and values above one for
    // detailed live droplets. Keep the 12-float instance layout.
    float SprayTag=>quality>0 && !economyScenery ? 2f : 0f;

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
                // POSITION bypasses the camera transform. Apply its vertical
                // orientation so wind and gravity follow the rendered view.
                vec2 clip=anchor+offset*vec2(aspect,1.);
                clip.y*=sign(PROJECTION_MATRIX[1][1]);
                POSITION=vec4(density>0. ? clip : vec2(2.),cabin?glass.z/glass.w:1.,1.);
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
            varying float detail;
            void vertex() {
                vec3 centre=MODELVIEW_MATRIX[3].xyz;
                // Spray quads always face the lens. The unused signed depth
                // scale carries opacity, negative for the close-up kerb spray.
                float strength=MODEL_MATRIX[2].z;
                bool live=strength>=2.;
                mist=(live?strength-2.:strength)*smoothstep(1.6,4.,-centre.z);
                detail=live ? 1.-smoothstep(8.,22.,-centre.z) : 0.;
                vec2 scale=vec2(MODEL_MATRIX[0].x,MODEL_MATRIX[1].y);
                vec2 billboard=VERTEX.xy*scale;
                if (live) {
                    vec2 step_xz=MODEL_MATRIX[2].xy;
                    vec3 travel=mat3(VIEW_MATRIX)*vec3(step_xz.x,0.,step_xz.y);
                    // Project the tyre path into the lens plane, including
                    // perspective when following the car from behind.
                    vec2 axis=travel.xy-centre.xy*travel.z/min(-1.,centre.z);
                    float span=length(axis);
                    if (span>.001) {
                        axis/=span;
                        // Move depth with the quad. Projecting the entire
                        // streak at one depth cuts its tail into the road.
                        centre+=travel*(.5+1.55*VERTEX.y);
                        billboard=vec2(axis.y,-axis.x)*billboard.x+axis*billboard.y;
                    }
                }
                VERTEX=centre+vec3(billboard,0.);
            }
            void fragment() {
                vec2 p=UV*2.-1.;
                float plume=max(0.,1.-dot(p,p));
                ALBEDO=vec3(.74,.82,.87);
                ALPHA=.35*mist*plume*plume;
                if (mist<0. || detail>0.) {
                    // Irregular bright drops travel with each arc of water.
                    // Keep the edge broken up over the darker bodywork.
                    vec2 grid=UV*vec2(14.,11.);
                    if (mist>=0.) grid+=vec2(.55*sin(6.*UV.y),.37*sin(9.*UV.x));
                    vec2 cell=floor(grid);
                    vec3 seed=fract(vec3(cell.xyx)*vec3(.1031,.1030,.0973));
                    seed+=dot(seed,seed.yzx+33.33);
                    vec3 r=fract((seed.xxy+seed.yzz)*seed.zyx);
                    vec2 delta=fract(grid)-(.18+.64*r.xy);
                    float drop=1.-smoothstep(.04,.11+.16*r.z,length(delta*vec2(1.,.72)));
                    if (mist>=0.) drop*=.35*smoothstep(.28,.92,r.y);
                    float blend=mist<0. ? 1. : detail*smoothstep(.15,.75,mist);
                    ALBEDO=mix(vec3(.74,.82,.87),vec3(.82,.93,1.)+.38*drop,blend);
                    ALPHA=mix(.35*mist*plume*plume,min(.94,abs(mist)*plume*(.21*plume+.76*drop)),blend);
                }
            }
            """ } });
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"rain setupMs={(rainReady-started)*.001:F2} spraySetupMs={(Time.GetTicksUsec()-rainReady)*.001:F2}"));
    }
}

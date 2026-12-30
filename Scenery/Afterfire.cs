using Godot;
using System.Collections.Generic;

namespace TrackLab;

public partial class CircuitWorld
{
    internal void ExhaustLight(Vector4 a,Vector4 b)=>RaceCar.ExhaustLight(_finish,a,b);
}

public partial class RaceCar
{
    static readonly StringName Pulse=new("pulse"),FlareA=new("exhaust_a"),FlareB=new("exhaust_b");
    static readonly float[] FlashLength=[.072f,.061f,.092f,.128f,.103f,.097f];
    List<(MeshInstance3D pipe,ShaderMaterial gas)>? _pipes;
    Node3D? _outlets;
    ShaderMaterial? _flame;
    CircuitWorld? _litRoad;
    int _burst,_leadPipe;
    float _flashAge,_strength;

    internal static void ExhaustLight(ShaderMaterial material,Vector4 a,Vector4 b)
    {
        material.SetShaderParameter(FlareA,a);
        material.SetShaderParameter(FlareB,b);
    }

    internal void StopExhaust()
    {
        if(_strength<=0) return;
        _strength=0;
        _outlets!.Hide();
        if(_litRoad==null) return;
        _litRoad.ExhaustLight(default,default);
        ExhaustLight(_paint,default,default);
        _litRoad=null;
    }

    void ResetExhaust()
    {
        StopExhaust();
        _outlets=null;
        _pipes=null;
        _flame=null;
    }

    // Only the live car follows the gearbox. Initialise its hidden meshes
    // when the pose is set, before the first eligible shift.
    internal void PrepareExhaust()
    {
        StopExhaust();
        if(_outlets!=null) return;
        if(_model==CarClass.Truck) FitDiesel();
        else FitOutlets();
        // All outlets share a shader. Submit one clipped copy on the setup
        // draw so the first loaded shift doesn't compile it while racing.
        MaterialWarmup.SubmitMesh(this,_outlets!.GetChild<MeshInstance3D>(0));
    }

    internal void FollowExhaust(HotLap car,float dt,CircuitWorld road,float pulse,int variant)
    {
        if(dt<=0 || car.EngineCut || car.NeedsRecovery)
        {
            StopExhaust();
            return;
        }
        bool diesel=_model==CarClass.Truck;
        if(pulse>0)
        {
            if(_outlets==null) PrepareExhaust();
            _flashAge=0;
            _strength=pulse;
            _burst=variant;
            if(!diesel) _leadPipe=((int)(car.SceneStation/29)+car.Gear+car.Lap)%_pipes!.Count;
            _outlets!.Show();
        }
        else if(_strength<=0) return;
        else _flashAge+=dt;
        float phase=_flashAge/(diesel?.18f+.12f*_strength:FlashLength[_burst]);
        if(phase>=1) StopExhaust();
        else if(diesel) _flame!.SetShaderParameter(Pulse,new Vector2(phase,_strength));
        else Burn(road,phase);
    }

    // Film playback may skip over the first frame of the burst. Sample the
    // same physical outlet and light envelope at the absolute shot time.
    internal void FilmExhaust(CircuitWorld road,float age,int variant,int pipe)
    {
        if(age<0 || age>=FlashLength[variant]) { StopExhaust(); return; }
        _strength=1;
        _burst=variant;
        _leadPipe=pipe;
        _outlets!.Show();
        Burn(road,age/FlashLength[variant]);
    }

    void Burn(CircuitWorld road,float phase)
    {
        // The lead pipe changes with each event. A short bang can come
        // from one bank alone. A full fan lights all four at staggered times.
        int voices=_burst switch { 0 or 4=>1, 2 or 5=>4, _=>2 };
        Vector4 a=default,b=default;
        for(int i=0;i<_pipes!.Count;i++)
        {
            var (pipe,gas)=_pipes[i];
            int order=(i+_pipes.Count-_leadPipe)%_pipes.Count;
            float t=phase-order*.06f;
            pipe.Visible=order<voices && t>=0;
            if(!pipe.Visible) continue;
            float power=1-Mathf.SmoothStep(.12f,1,t);
            if(_burst==3) // The second crack follows the first by 76 ms.
                power=1-Mathf.SmoothStep(.04f,.36f,t)+.8f*Mathf.SmoothStep(.33f,.59f,t)*(1-Mathf.SmoothStep(.59f,1,t));
            power*=_strength*(1-.16f*order);
            gas.SetShaderParameter(Pulse,new Vector4(t,power,_burst,pipe.Position.X<0?-1:1));

            // Combine adjacent tips into at most one short-range light per bank.
            // Use the physical outlet transform, including pitch and banking.
            var p=pipe.GlobalTransform*new Vector3(0,0,.24f);
            var spark=new Vector4(p.X,p.Y,p.Z,power*(.54f+.56f*Mathf.Sqrt(road.Darkness)));
            if(pipe.Position.X<0) { if(spark.W>a.W) a=spark; }
            else if(spark.W>b.W) b=spark;
        }
        ExhaustLight(_paint,a,b);
        road.ExhaustLight(a,b);
        _litRoad=road;
    }

    void FitOutlets()
    {
        _outlets=new Node3D { Name="Exhaust", Visible=false };
        if(_model is CarClass.MonsterTruck or CarClass.StadiumTruck) _chassis.AddChild(_outlets);
        else AddChild(_outlets);
        _pipes=new(4);
        // Integrate light through a small depth-tested volume. The pipe
        // seen end-on still has a hot core and a fading outer edge.
        var shader=SharedShader("_tracklab_afterfire","""
            shader_type spatial;
            render_mode unshaded, blend_add, depth_draw_never, fog_disabled;
            uniform vec4 pulse;
            varying vec3 shell;
            varying vec3 eye;
            varying float jitter;
            void vertex() {
                shell=VERTEX;
                eye=inverse(MODELVIEW_MATRIX)[3].xyz;
                eye.z=2.*eye.z-1.;
                jitter=dot(MODEL_MATRIX[3].xz,vec2(4.,2.));
                VERTEX.z=.5+.5*VERTEX.z;
            }
            void fragment() {
                vec3 ray=normalize(shell-eye);
                float step_size=max(0.,-dot(shell,ray))/3.;
                float pressure=pulse.y;
                int shape=int(pulse.z);
                float reach=.52+.45*pressure;
                if(shape==0) reach=1.;
                if(shape==1) reach*=.54;
                if(shape==3) reach*=.75+.24*sin(pulse.x*10.);
                vec3 glow=vec3(0.);
                for(int i=0;i<6;i++) {
                    vec3 p=shell+ray*((float(i)+.5)*step_size);
                    float z=(.5+.5*p.z)/reach;
                    float ripple=sin(15.*z+jitter+4.*p.x-7.*pulse.x);
                    p.y-=z*(.12+.09*ripple);
                    float width=.65+.23*pressure-.53*z+.07*ripple;
                    if(shape==0) width*=.73; // narrow jet
                    if(shape==1) width=.8-.3*z*z; // round bloom
                    if(shape==2) { // forked tongues
                        p.x=abs(p.x)-.55*z;
                        width*=.63;
                    }
                    if(shape==4) { // rising, curling blade
                        p.y-=.68*z*z;
                        p.x-=pulse.w*.27*z;
                        width*=.81;
                    }
                    if(shape==5) { // ragged fan
                        p.x/=1.+1.8*z;
                        p.y*=1.5;
                        width+=.18*sin(18.*p.x+z*6.+jitter);
                    }
                    float core=1.-smoothstep(.0,max(.01,width),length(p.xy));
                    vec3 gas=mix(vec3(.2,.35,1.),vec3(1.,.19,.015),smoothstep(.05,.35,z));
                    glow+=mix(gas,vec3(1.,.82,.38),core)*core*(1.-smoothstep(.52,1.,z));
                }
                ALBEDO=glow*step_size*(2.+1.8*pressure);
                ALPHA=smoothstep(.0,.42,pressure);
            }
            """);
        var bulb=new SphereMesh {Radius=1, Height=2, RadialSegments=12, Rings=6};
        void Mouth(Vector3 tip,Vector3 direction,float radius,float length)
        {
            var axis=Basis.LookingAt(-direction,Vector3.Up).ScaledLocal(new(radius,radius,length));
            var gas=new ShaderMaterial { Shader=shader };
            var pipe=new MeshInstance3D {
                Mesh=bulb,MaterialOverride=gas,Transform=new Transform3D(axis,tip),
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            _outlets.AddChild(pipe);
            _pipes.Add((pipe,gas));
        }
        if(_model==CarClass.ClioCup)
            Mouth(new(-.465f,.158f,2.057f),Vector3.Back,.068f,.27f);
        else if(_model==CarClass.FunCup)
            Mouth(new(0,.204f,1.796f),Vector3.Back,.06f,.29f);
        else if(_model==CarClass.Formula && _variant!=1)
            Mouth(_variant==2?new(0,.47f,2.404f):new(0,.477f,2.339f),new(0,.09f,1),.093f,.43f);
        else for(int side=-1;side<=1;side+=2)
        {
            if(_model is CarClass.MonsterTruck or CarClass.StadiumTruck)
                Mouth(new(side*.394f,_model==CarClass.MonsterTruck?1.74f:.8f,
                    _model==CarClass.MonsterTruck?2.82f:2.34f),Vector3.Back,.103f,.47f);
            else if(_model==CarClass.M2CS)
            {
                Mouth(new(side*.373f,.196f,2.269f),Vector3.Back,.063f,.34f);
                Mouth(new(side*.507f,.196f,2.269f),Vector3.Back,.061f,.27f);
            }
            else if(_model==CarClass.Formula)
                Mouth(new(side*.294f,.57f,2.418f),new(-side*.05f,.18f,1),.081f,.38f);
            else if(_variant==1)
                Mouth(new(side*1.013f,.148f,.841f),new(side*.82f,.06f,1),.077f,.4f);
            else if(_variant==2)
                Mouth(new(side*.283f,.368f,2.343f),new(0,.04f,1),.094f,.41f);
            else Mouth(new(side*.395f,.31f,2.353f),Vector3.Back,.114f,.49f);
        }
    }
}

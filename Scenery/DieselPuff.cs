using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // A loaded diesel can give a brief haze as boost recovers after
    // the upshift. No petrol flame or ignition-cut crack.
    internal static float DieselPuff(int previousGear,HotLap car)
    {
        if(previousGear<1 || car.Gear!=previousGear+1 || car.EngineCut || car.NeedsRecovery ||
           car.Surface==Surface.Pit || car.Speed<11 || car.Rpm<.61f || car.Throttle<.79f || car.Brake>.1f) return 0;
        int roll=((int)(car.SceneStation/19)*43+car.Lap*47+previousGear*31)%89;
        return roll<37 ? (.49f+.51f*roll/36)*car.Throttle : 0;
    }

    void FitDiesel()
    {
        _outlets=new Node3D { Name="Diesel exhaust", Visible=false };
        AddChild(_outlets);
        _flame=new ShaderMaterial { Shader=SharedShader("_tracklab_diesel_puff","""
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never;
            uniform vec2 pulse;
            uniform vec3 jet;
            varying vec3 shell;
            varying vec3 eye;
            void vertex() {
                // Follow the tip first, then let the slipstream carry
                // the expanding cloud aft and slightly upward.
                float t=pulse.x;
                vec3 drift=jet*(.08+.39*t)+vec3(0.,.21*t,.15*t+1.24*t*t);
                vec3 axis=normalize(jet+vec3(0.,.05,2.*t));
                mat3 frame=mat3(vec3(1.,0.,0.),vec3(0.,axis.z,-axis.y),axis);
                float radius=(.10+.47*t)*(.81+.19*pulse.y);
                vec3 scale=vec3(radius,radius,.16+.70*t);
                eye=transpose(frame)*(inverse(MODELVIEW_MATRIX)[3].xyz-drift)/scale;
                shell=VERTEX;
                VERTEX=drift+frame*(scale*shell);
            }
            void fragment() {
                vec3 ray=normalize(shell-eye);
                float stride=max(0.,-dot(ray,shell))/3.;
                float density=0.;
                for(int i=0;i<6;i++) {
                    vec3 p=shell+ray*((float(i)+.5)*stride);
                    vec3 swirl=sin(7.*p.yzx+3.*p.zxy+vec3(-6.,3.,5.)*pulse.x);
                    vec3 q=p+.135*swirl;
                    density+=max(0.,.91-dot(q,q))*(.68+.26*swirl.x);
                }
                float haze=1.-exp(-1.32*stride*density);
                ALBEDO=mix(vec3(.11,.105,.10),vec3(.025,.026,.027),haze);
                ALPHA=haze*(.49+.30*pulse.y)*(1.-smoothstep(.15,1.,pulse.x));
            }
            """) };
        // The cab-over has vertical stacks, the bonnet truck has swept
        // tips and the high-roof truck vents below its rear wing.
        var (tip,jet)=_variant switch
        {
            1=>(new Vector3(.938f,2.755f,1.139f),new Vector3(0,.71f,.70f)),
            2=>(new Vector3(.729f,.469f,2.942f),new Vector3(0,.124f,.992f)),
            _=>(new Vector3(.88f,2.14f,-.401f),Vector3.Up)
        };
        _flame.SetShaderParameter("jet",jet);
        var cloud=new SphereMesh { Radius=1, Height=2, RadialSegments=12, Rings=6, Material=_flame };
        foreach(int side in new[]{-1,1})
            _outlets.AddChild(new MeshInstance3D {
                Mesh=cloud,Position=new(side*tip.X,tip.Y,tip.Z),ExtraCullMargin=2,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
    }
}

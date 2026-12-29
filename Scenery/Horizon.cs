using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    public static readonly Vector3 SunDirection=new Vector3(-.62f,.221f,-.78f).Normalized();
    // World X/Z travel per second, in cloud-layer heights. Cloth and windsocks
    // use the same direction. Camera cuts and changing weather keep the phase.
    public static readonly Vector2 DefaultCloudWind=new(.025f,.011f);
    public static Vector2 CloudWind { get; private set; }=DefaultCloudWind;
    public static float WindStrength=>CloudWind.Length()/DefaultCloudWind.Length();
    static readonly StringName TrackWind=new("tracklab_wind");
    static readonly StringName CloudDrift=new("tracklab_cloud_drift");
    static readonly StringName ClockSun=new("tracklab_clock_sun");
    static bool cloudDriftRegistered;
    static Vector2 windOrigin;
    static ulong windStart;

    internal static Vector2 CloudOffset(ulong now) =>
        windOrigin+CloudWind*(float)((now-windStart)*.000001);

    public static void SetCloudWind(Vector2 velocity)
    {
        if(velocity==CloudWind) return;
        // Anchor at the current cloud position before changing direction or
        // stopping. Returning from calm never fast-forwards the sky.
        ulong now=Time.GetTicksUsec();
        windOrigin=CloudOffset(now);
        windStart=now;
        CloudWind=velocity;
        if(!cloudDriftRegistered) return;
        RenderingServer.GlobalShaderParameterSet(CloudDrift,windOrigin);
        RenderingServer.GlobalShaderParameterSet(TrackWind,velocity/DefaultCloudWind.Length());
    }

    // A shared shader global moves the visible sky and wet asphalt together.
    // TIME or a changing sky material uniform would dirty the radiance cubemap
    // on every frame. Keep that lighting reference fixed between weather changes.
    static void AdvanceCloudWind()
    {
        if(CloudWind!=Vector2.Zero)
            RenderingServer.GlobalShaderParameterSet(CloudDrift,CloudOffset(Time.GetTicksUsec()));
    }

    // Distant ridges are drawn into the sky, independent of track location or viewing angle.
    private Sky? _sky;
    private ShaderMaterial? _skyMaterial;
    private void SetVenueSky(string? venue,bool flat)
    {
        SetFlatHorizon(flat || venue is Indianapolis.Id or Daytona.Id);
        // Reset on every rebuild, including editor copies and unbranded tracks.
        _skyMaterial?.SetShaderParameter("speedway",venue switch {
            Indianapolis.Id=>1, Daytona.Id=>2, _=>0 });
    }

    private Sky CreateSky()
    {
        if(!cloudDriftRegistered)
        {
            RenderingServer.GlobalShaderParameterAdd(CloudDrift,
                RenderingServer.GlobalShaderParameterType.Vec2,windOrigin);
            RenderingServer.GlobalShaderParameterAdd(TrackWind,
                RenderingServer.GlobalShaderParameterType.Vec2,CloudWind/DefaultCloudWind.Length());
            RenderingServer.GlobalShaderParameterAdd(ClockSun,
                RenderingServer.GlobalShaderParameterType.Vec4,Vector4.Zero);
            cloudDriftRegistered=true;
        }
        AdvanceCloudWind();
        var sky = _skyMaterial = new ShaderMaterial
        {
            Shader = Imports.SkyShader ??= new Shader
            {
                Code = """
                    shader_type sky;
                    uniform vec3 sun_direction;
                    uniform float overcast;
                    uniform float sunshine;
                    uniform float darkness;
                    uniform bool detailed_light;
                    uniform bool airfield;
                    uniform int speedway;
                    uniform bool live_clock;
                    global uniform vec4 tracklab_clock_sun;
                    global uniform vec2 tracklab_cloud_drift;

                    float hash(vec2 p) {
                        vec3 a = fract(p.xyx * vec3(0.1031, 0.1030, 0.0973));
                        a += dot(a, a.yzx + 33.33);
                        return fract((a.x + a.y) * a.z);
                    }
                    float noise(vec2 p) {
                        vec2 i = floor(p);
                        vec2 f = fract(p);
                        f = f*f*(3.0-2.0*f);
                        return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),
                                   mix(hash(i+vec2(0,1)),hash(i+vec2(1)),f.x), f.y);
                    }
                    float ridge(vec2 p) {
                        return .61*noise(p) + .25*noise(p*2.7) + .1*noise(p*6.2) + .04*noise(p*23.);
                    }
                    void sky() {
                        // Keep the radiance cubemap stable as the visible sun moves.
                        bool live=live_clock && !AT_CUBEMAP_PASS;
                        vec3 sun=live ? tracklab_clock_sun.xyz : sun_direction;
                        float dark=live ? tracklab_clock_sun.w : darkness;
                        vec2 side = EYEDIR.xz / max(.0001,length(EYEDIR.xz));
                        float y = EYEDIR.y;
                        float glow = clamp(dot(EYEDIR,sun),0.,1.);
                        float west = pow(glow,6.);
                        vec3 horizon = mix(vec3(.84,.79,.80),vec3(1.,.61,.34),west);
                        horizon+=sunshine*vec3(.055,.016,-.024);
                        vec3 rgb = mix(horizon,vec3(.24,.43,.66), smoothstep(.005,.55,y));
                        // Broad Midwestern haze and a cooler, higher coastal cloud
                        // base. Keep weather, moving sun and night in control.
                        if(speedway==1) rgb+=vec3(.075,.054,.008)*(1.-smoothstep(.0,.45,y));
                        if(speedway==2) rgb+=vec3(-.052,.065,.094)*smoothstep(.0,.43,y);
                        vec2 clouds = EYEDIR.xz / (max(y,.05) + .025);
                        if(!AT_CUBEMAP_PASS) clouds-=tracklab_cloud_drift;
                        float field = ridge(clouds*1.4);
                        // Broken cloud at sunset on every venue. A scheduled
                        // sunny spell opens the sky, independent of track grip.
                        float cover=.081*(1.-sunshine)*(1.-overcast);
                        float cloud = smoothstep(.51-cover,.79-cover,field);
                        vec3 lit = mix(vec3(.82,.80,.85),vec3(1.,.68,.46),west);
                        lit+=sunshine*vec3(.042,.012,-.025);
                        float relief=0.;
                        if(detailed_light) {
                            // Sample towards the sun for a bright edge and a
                            // cooler underside. Move the relief with the bank.
                            vec2 p=clouds*1.4;
                            float edge=noise(p*11.)-.5;
                            field+=.072*edge;
                            relief=clamp((field-ridge(p+sun.xz*.19))*3.,-.35,.42);
                            cloud=smoothstep(.48-cover,.73-cover,field);
                            lit+=relief*vec3(.39,.34,.30)-vec3(.10,.09,.07)*cloud;
                            rgb=mix(rgb,vec3(.16,.36,.63),.65*smoothstep(.16,.88,y));
                        }
                        float rim=4.*cloud*(1.-cloud);
                        lit+=vec3(.23,.115,.048)*rim*(.44+west);
                        rgb = mix(rgb,lit,cloud*.84*smoothstep(.03,speedway==2?.25:.16,y));
                        float halo=detailed_light ? .62+.38*(1.-cloud) : 1.;
                        halo+=sunshine*.18;
                        rgb += halo*(vec3(.23,.086,.02)*west + vec3(.38,.23,.09)*pow(glow,90.));
                        rgb += vec3(.39,.27,.15)*pow(glow,900.);
                        rgb = mix(rgb,vec3(1.,1.,.96),smoothstep(.99991,.99995,glow));
                        float high = .063 + .132*ridge(side*7.);
                        float low = .025 + .11*ridge(side*11.+7.);
                        if (airfield) { high *= .19; low *= .16; }
                        rgb = mix(vec3(.55,.65,.74)+west*vec3(.26,.14,.04),rgb,smoothstep(high-.001,high+.001,y));
                        rgb = mix(vec3(.38,.53,.59)+west*vec3(.2,.08,.04),rgb,smoothstep(low-.001,low+.001,y));
                        float mist=speedway==1?.2:(speedway==2?.105:.13);
                        rgb = mix(vec3(.72,.72,.78)+west*vec3(.26,.004,-.18),rgb,smoothstep(.0,mist,y));
                        vec3 storm=mix(vec3(.61,.67,.73),vec3(.26,.32,.4),smoothstep(.0,.48,y));
                        storm+=(vec3(.115,.12,.125)+relief*.29)*cloud*smoothstep(.04,.21,y);
                        if(detailed_light && overcast>0.) {
                            // Diffuse silver light through a low broken ceiling.
                            float ceiling=ridge(clouds*.61+vec2(4.,13.));
                            storm+=vec3(.18,.19,.20)*west*(1.-.6*cloud);
                            storm-=vec3(.17,.16,.15)*smoothstep(.48,.79,ceiling)*smoothstep(.07,.37,y);
                        }
                        storm*=.75+.25*smoothstep(low-.002,low+.002,y);
                        rgb=mix(rgb,storm,overcast);
                        if(dark>0.) {
                            float dusk=1.-abs(2.*dark-1.);
                            vec3 amber=vec3(.86,.32,.11)*west*(1.-smoothstep(.0,.32,y))*(1.-.85*overcast);
                            rgb=mix(rgb,rgb*vec3(.84,.59,.65)+amber,dusk);
                            vec3 night=mix(vec3(.073,.104,.186),vec3(.011,.026,.067),smoothstep(.01,.53,y));
                            night+=cloud*smoothstep(.04,.18,y)*vec3(.057,.066,.094)+overcast*vec3(.037,.045,.072);
                            rgb=mix(rgb,night,smoothstep(.5,1.,dark));
                            // Match the painted low-light palette to the circuit shader.
                            #if CURRENT_RENDERER != RENDERER_COMPATIBILITY
                                rgb=mix(rgb,pow(max(rgb,vec3(0.)),vec3(2.2)),smoothstep(.0,.22,dark));
                            #endif
                        }
                        COLOR = rgb;
                    }
                    """
            }
        };
        sky.SetShaderParameter("sun_direction",SunDirection);
        return _sky = new Sky { SkyMaterial=sky };
    }
}

using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    public static readonly Vector3 SunDirection=new Vector3(-.62f,.31f,-.78f).Normalized();

    // Distant ridges are drawn into the sky, independent of track location or viewing angle.
    private static Sky CreateSky()
    {
        var sky = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type sky;
                    uniform vec3 sun_direction;
                    uniform float overcast;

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
                        vec2 side = normalize(EYEDIR.xz);
                        float y = EYEDIR.y;
                        float glow = clamp(dot(EYEDIR,sun_direction),0.,1.);
                        float west = pow(glow,6.);
                        vec3 horizon = mix(vec3(.84,.9,.93),vec3(1.,.79,.53),west);
                        vec3 rgb = mix(horizon,vec3(.26,.53,.76), smoothstep(.005,.55,y));
                        vec2 clouds = EYEDIR.xz / (max(y,.05) + .025);
                        float cloud = smoothstep(.53,.82,ridge(clouds*1.4));
                        vec3 lit = mix(vec3(.97,.97,.99),vec3(1.,.79,.6),west);
                        rgb = mix(rgb, lit, cloud*.75*smoothstep(.04,.21,y));
                        rgb += vec3(.26,.14,.045)*west + vec3(.38,.23,.09)*pow(glow,90.);
                        rgb += vec3(.39,.27,.15)*pow(glow,900.);
                        rgb = mix(rgb,vec3(1.,1.,.96),smoothstep(.99991,.99995,glow));
                        float high = .075 + .16*ridge(side*7.);
                        float low = .025 + .11*ridge(side*11.+7.);
                        rgb = mix(vec3(.55,.65,.74)+west*vec3(.26,.14,.04),rgb,smoothstep(high-.001,high+.001,y));
                        rgb = mix(vec3(.38,.53,.59)+west*vec3(.2,.08,.04),rgb,smoothstep(low-.001,low+.001,y));
                        rgb = mix(vec3(.67,.76,.83)+west*vec3(.22,.1,.02),rgb,smoothstep(.0,.13,y));
                        vec3 storm=mix(vec3(.61,.67,.73),vec3(.26,.32,.4),smoothstep(.0,.48,y));
                        storm+=vec3(.115,.12,.125)*cloud*smoothstep(.04,.21,y);
                        storm*=.75+.25*smoothstep(low-.002,low+.002,y);
                        COLOR = mix(rgb,storm,overcast);
                    }
                    """
            }
        };
        sky.SetShaderParameter("sun_direction",SunDirection);
        return new Sky { SkyMaterial=sky };
    }
}

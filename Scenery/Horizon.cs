using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    // Distant ridges are drawn into the sky, independent of track location or viewing angle.
    private static Sky CreateSky() => new()
    {
        SkyMaterial = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type sky;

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
                        float glow = max(dot(EYEDIR,normalize(vec3(-.6,.5,-.7))),0.);
                        vec3 horizon = vec3(.99,.97,.86);
                        vec3 rgb = mix(horizon,vec3(.30,.64,.85), smoothstep(.005,.4,y));
                        vec2 clouds = EYEDIR.xz / (max(y,.05) + .025);
                        float cloud = smoothstep(.53,.82,ridge(clouds*1.4));
                        rgb = mix(rgb, vec3(1.,.98,.93), cloud*.75*smoothstep(.04,.21,y));
                        rgb += vec3(.42,.33,.2)*pow(glow,9.);
                        float high = .075 + .16*ridge(side*7.);
                        float low = .025 + .11*ridge(side*11.+7.);
                        rgb = mix(vec3(.64,.76,.81),rgb,smoothstep(high-.001,high+.001,y));
                        rgb = mix(vec3(.47,.65,.69),rgb,smoothstep(low-.001,low+.001,y));
                        rgb = mix(vec3(.78,.86,.89),rgb,smoothstep(.0,.13,y));
                        COLOR = rgb;
                    }
                    """
            }
        }
    };
}

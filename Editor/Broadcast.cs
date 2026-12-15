using Godot;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] BroadcastNames = ["Clean", "80s TV", "90s TV", "2000s TV"];
    int broadcast = 2;
    ColorRect broadcastScreen = null!;
    ShaderMaterial broadcastMaterial = null!;

    void InitBroadcast()
    {
        broadcastMaterial = new ShaderMaterial { Shader = new Shader { Code = BroadcastShader } };
        // Composite only the 3D scene. The timing overlays and menus stay sharp.
        broadcastScreen = new ColorRect
        {
            Visible = false, Material = broadcastMaterial,
            ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(broadcastScreen);
        broadcastScreen.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    void SetBroadcast(int index)
    {
        broadcast = index >= 0 && index < BroadcastNames.Length ? index : 0;
        if (broadcast == 0 || view != View.Race)
        {
            StopBroadcast();
            return;
        }
        broadcastMaterial.SetShaderParameter("era", broadcast);
        broadcastScreen.Show();
    }

    // Hide the entire screen reader so Clean and the editor pay no capture cost.
    void StopBroadcast() => broadcastScreen.Hide();

    const string BroadcastShader = """
        shader_type canvas_item;
        render_mode unshaded, blend_disabled;
        uniform sampler2D capture : hint_screen_texture, filter_linear, repeat_disable;
        uniform int era;

        float noise_at(vec2 p) {
            return fract(52.982 * fract(dot(p, vec2(.06711056, .00583715)))) - .5;
        }

        void fragment() {
            vec2 uv = SCREEN_UV;
            // Three symmetric taps soften colour horizontally without shifting the
            // red or blue edges. Keep most of the centre luma for brake markers.
            vec2 dx = vec2(max(SCREEN_PIXEL_SIZE.x, SCREEN_PIXEL_SIZE.x / SCREEN_PIXEL_SIZE.y / 720.), 0.);
            dx *= era == 1 ? 1.34 : (era == 2 ? .98 : .72);
            vec3 centre = texture(capture, uv).rgb;
            vec3 sides = .5 * (texture(capture, uv - dx).rgb + texture(capture, uv + dx).rgb);
            vec3 weights = vec3(.299, .587, .114);
            float base = dot(centre, weights);
            float near_y = dot(sides, weights);
            vec3 chroma = mix(centre - base, sides - near_y, era == 1 ? .57 : (era == 2 ? .40 : .17));
            float y = clamp(mix(base, near_y, era == 1 ? .19 : (era == 2 ? .08 : -.12)), 0., 1.);

            // A gentle S curve with independently tuned black level and shoulder.
            float mid = y * (1. - y);
            float curve = mid * (2. * y - 1.);
            float shadows = (1. - y) * (1. - y);
            float lights = y * y;
            vec3 rgb;
            float falloff;
            float grain;
            if (era == 1) {
                // Warm tape, faded blacks and a slight bleed around bright paint.
                float signal = y + .08 * curve + .16 * mid + .052 * shadows - .035 * lights;
                signal += .06 * max(near_y - .66, 0.) * (1. - y);
                rgb = vec3(signal) + .91 * chroma;
                rgb += vec3(.024, -.004, .008) * shadows + vec3(.15, .026, -.13) * mid;
                rgb += vec3(.035, .006, -.063) * lights;
                // Static, low-contrast lines. Cap frequency on smaller displays.
                float rows = min(288., .31 / SCREEN_PIXEL_SIZE.y);
                rgb *= 1. + .015 * cos(uv.y * rows * 6.2831853);
                falloff = .17;
                grain = .033;
            } else if (era == 2) {
                // Rich midtones, blue-black tarmac and warm rolled-off highlights.
                float signal = y + .32 * curve - .095 * mid + .025 * shadows - .072 * lights;
                rgb = vec3(signal) + 1.14 * chroma;
                rgb += vec3(-.013, .006, .038) * shadows + vec3(-.034, .012, .027) * mid;
                rgb += vec3(.046, .013, -.020) * lights;
                falloff = .26;
                grain = .022;
            } else {
                // Early digital broadcast, cool white balance and mild luma sharpening.
                float signal = y + .22 * curve + .074 * mid + .009 * shadows - .038 * lights;
                rgb = vec3(signal) + 1.055 * chroma;
                rgb += vec3(-.018, .013, .028) * shadows + vec3(-.106, .052, .133) * mid;
                rgb += vec3(-.046, .007, .030) * lights;
                falloff = .115;
                grain = .009;
            }

            vec2 v = uv - .5;
            rgb *= 1. - falloff * smoothstep(.032, .51, dot(v,v));
            // Crossfade grain fields so noise never flashes at the refresh rate.
            float tick = TIME * 12.;
            vec2 pixel = floor(FRAGCOORD.xy);
            vec2 seeds = mod(floor(tick) + vec2(0., 1.), 128.);
            float fleck = mix(noise_at(pixel + seeds.x * vec2(19., 7.)),
                              noise_at(pixel + seeds.y * vec2(19., 7.)), smoothstep(0., 1., fract(tick)));
            rgb += fleck * grain * (.62 + 1.52 * mid);
            COLOR = vec4(clamp(rgb, 0., 1.), 1.);
        }
        """;
}

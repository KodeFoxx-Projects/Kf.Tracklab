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
            vec2 v = uv - .5;
            float edge = smoothstep(.335, .498, max(abs(v.x), abs(v.y)));
            float pitch = max(SCREEN_PIXEL_SIZE.x, SCREEN_PIXEL_SIZE.x / SCREEN_PIXEL_SIZE.y / 720.);

            // A pair of PAL lines per cycle. The two fields overlap, with a slow
            // phase drift instead of flashing alternate lines on and off.
            float rows = min(288., .34 / SCREEN_PIXEL_SIZE.y);
            float sweep = sin(uv.y * 6.2831853 - TIME * 1.57);
            float raster = cos(6.2831853 * (uv.y * rows - .078 * TIME) + .32 * sweep);
            vec2 sample_uv = uv;
            float tracking = 0.;
            float line_noise = 0.;
            if (era == 1) {
                // A faint head-switch line at the foot of the picture. A short
                // tracking error passes through the overscan every few seconds.
                float phase = fract(.12 * TIME + .39);
                float burst = smoothstep(.78, .87, phase) * (1. - smoothstep(.88, 1., phase));
                float band = abs(uv.y - .963 + (phase - .88) * .31);
                float seam = abs(uv.y - .989 - .0017 * sweep);
                tracking = .30 * (1. - smoothstep(.0008, .004, seam))
                         + burst * (1. - smoothstep(.002, .018, band));
                float row = floor(uv.y * rows * 2.);
                float line_tick = TIME * 8.;
                vec2 fields = mod(floor(line_tick) + vec2(0., 1.), 64.);
                line_noise = mix(noise_at(vec2(row, fields.x * 47.)),
                                 noise_at(vec2(row, fields.y * 47.)), smoothstep(0., 1., fract(line_tick)));
                float weave = .27 * sin(uv.y * 29. + TIME * 1.35) + .43 * line_noise;
                // Keep all geometric movement away from the driving area.
                sample_uv.x += pitch * edge * (weave + tracking * (1.4 + 3. * line_noise));
            }

            // Preserve a sharp luma channel. The colour difference signal arrives
            // slightly later on tape, so saturated details trail to the right.
            vec2 dx = vec2(pitch * (era == 1 ? 1.42 : (era == 2 ? 1.03 : .72)), 0.);
            vec3 centre = texture(capture, sample_uv).rgb;
            vec3 earlier = texture(capture, sample_uv - dx).rgb;
            vec3 later = texture(capture, sample_uv + dx).rgb;
            vec3 weights = vec3(.299, .587, .114);
            float base = dot(centre, weights);
            float near_y = dot(.5 * (earlier + later), weights);
            vec3 colour = mix(earlier, later, era == 1 ? .26 : (era == 2 ? .38 : .5));
            vec3 chroma = mix(centre - base, colour - dot(colour, weights),
                              era == 1 ? .55 + edge * .12 : (era == 2 ? .4 : .20));
            float y = mix(base, near_y, era == 1 ? .17 : (era == 2 ? .075 : -.12));
            if (era == 1) {
                vec3 echo = texture(capture, sample_uv - 2.65 * dx).rgb;
                float echo_y = dot(echo, weights);
                chroma = mix(chroma, echo - echo_y, .07 + edge * .095 + .12 * tracking);
                y += (.018 + .042 * edge) * (echo_y - y);
            }
            y = clamp(y, 0., 1.);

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
                rgb *= 1. + raster * (.031 + .015 * edge + .004 * sweep);
                rgb += line_noise * (.008 + edge * .013) + tracking * (.019 + .068 * line_noise);
                falloff = .17;
                // Short washes of tape noise drift through one part of the
                // picture. Keep the centre readable and never flash the luma.
                float cycle = TIME / 6.7;
                float seed = noise_at(vec2(floor(cycle),17.));
                float age = fract(cycle) - .46 - seed*.43;
                float wash = 1. - smoothstep(.015,.065,abs(age));
                float stripe = 1. - smoothstep(.012,.115,abs(uv.y-(.56+.73*seed+age*2.7)));
                grain = .047 + .128 * tracking + wash * (.026 + stripe*.122) * (.60+.40*edge);
                rgb += line_noise * stripe * wash * .028;
            } else if (era == 2) {
                // Rich midtones, blue-black tarmac and warm rolled-off highlights.
                float signal = y + .32 * curve - .095 * mid + .025 * shadows - .072 * lights;
                rgb = vec3(signal) + 1.14 * chroma;
                rgb += vec3(-.013, .006, .038) * shadows + vec3(-.034, .012, .027) * mid;
                rgb += vec3(.046, .013, -.020) * lights;
                // Brighter phosphors broaden the beam, filling the scanline gaps.
                rgb *= 1. + raster * (.021 - .011 * y + .004 * edge);
                rgb += .028 * max(near_y - .70, 0.) * (1. - y);
                falloff = .26;
                grain = .022;
            } else {
                // Early digital broadcast, cool white balance and mild luma sharpening.
                float signal = y + .22 * curve + .074 * mid + .009 * shadows - .038 * lights;
                rgb = vec3(signal) + 1.055 * chroma;
                rgb += vec3(-.018, .013, .028) * shadows + vec3(-.106, .052, .133) * mid;
                rgb += vec3(-.046, .007, .030) * lights;
                // A restrained field comb on sharp transitions in the digital feed.
                rgb += raster * clamp((base - near_y) * .065, -.011, .011);
                falloff = .115;
                grain = .009;
            }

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

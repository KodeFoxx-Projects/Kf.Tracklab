using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>One batch for the circuit, one per species for the nearby woodland.</summary>
public partial class CircuitWorld : Node3D
{
    // Retain the original managed mesh across rebuilds. Reading it back from
    // the native node can race finalization during a scene change (#115).
    private Mesh? _surfaceShape;
    private readonly MeshInstance3D _surface = new() { Name = "Track" };
    private readonly Batch _full = new(), _overview = new();
    private bool _coarse;
    private bool _daytona;
    private Batch _batch => _coarse ? _overview : _full;
    private readonly ShaderMaterial _finish = new();
    private readonly ShaderMaterial _lawnPaint = new();
    private readonly ShaderMaterial _woodlandPaint = new();
    private ImageTexture? _syncedFloodMap;
    private bool _syncedPreviewLamps = true;
    private float? _lawnMirrorLevel;
    private bool _lawnMirrorBound;

    private void SyncFloodlights()
    {
        bool active = _previewLamps && _floodMap != null;
        if (_syncedFloodMap == _floodMap && _syncedPreviewLamps == _previewLamps) return;
        _syncedFloodMap = _floodMap;
        _syncedPreviewLamps = _previewLamps;
        Variant map = active ? Variant.From(_floodMap!) : default;
        _lawnPaint.SetShaderParameter("flood_map", map);
        _woodlandPaint.SetShaderParameter("flood_map", map);
        if (active)
        {
            using var bounds = _finish.GetShaderParameter("flood_bounds");
            _lawnPaint.SetShaderParameter("flood_bounds", bounds);
            _woodlandPaint.SetShaderParameter("flood_bounds", bounds);
        }
    }

    private void SyncMirror()
    {
        if (!_lawnMirrorBound && _mirror != null)
        {
            _lawnMirrorBound = true;
            _lawnPaint.SetShaderParameter("water_view", _mirror.GetTexture());
        }
        if (_lawnMirrorLevel == _mirrorLevel) return;
        _lawnMirrorLevel = _mirrorLevel;
        if (_mirrorLevel is float y)
        {
            _lawnPaint.SetShaderParameter("water_level", y);
            _lawnPaint.SetShaderParameter("water_reflect", true);
        }
        else _lawnPaint.SetShaderParameter("water_reflect", false);
    }
    private int _crowdLevel=2;
    private readonly StringName _forestParam = new("forest");
    private readonly TerrainHeightField _terrain = new();
    private readonly Godot.Environment _air = new();
    internal Godot.Environment FilmEnvironment => _air;
    private DirectionalLight3D? _sun;
    private bool _perspective;
    private float _rain;
    private V _pitAxis;

    /// <summary>Track datum at a world X,Z position. Add the material's own surface offset.</summary>
    public float HeightAt(V point) => _terrain.HeightAt(point);
    internal (string Name, Vector3 Target, float Height)? FlyoverSite { get; private set; }
    void SetFlyoverSite(string title,V p,float roofHeight) =>
        FlyoverSite=(title,At(p,HeightAt(p)+roofHeight*.54f),roofHeight);

    // Test week, Promotion, Weekend, Race. Keep the same groups as seats
    // fill, and allow changes during a run without rebuilding the scene.
    internal void SetCrowdLevel(int level)
    {
        int next=Math.Clamp(level,0,3);
        if (_crowdLevel==next) return;
        _crowdLevel=next;
        if (IsNodeReady()) _finish.SetShaderParameter("crowd_level",_crowdLevel);
    }

    public void WetSurface(float rain)=>UpdateAtmosphere(rain,Mathf.SmoothStep(0,.42f,rain));
    internal Vector3 FilmSun { get; private set; }=SunDirection;
    internal void FilmWeather(float wetness,float cloud)
    {
        UpdateAtmosphere(wetness,cloud,1-cloud);
        if(_sun==null) return;
        // The airborne moisture and the asphalt dry independently in races.
        // This time-lapse moves only the film light. Keep the sky disc,
        // flare and the direction of the long moving shadows in agreement.
        var tilt=new Vector3(-8.8f-cloud*3.71f,-147.1f+cloud*5.58f,0);
        if(_sun.RotationDegrees.IsEqualApprox(tilt)) return;
        _sun.RotationDegrees=tilt;
        FilmSun=_sun.Basis.Z;
        _skyMaterial?.SetShaderParameter("sun_direction",FilmSun);
    }

    internal void EndFilmWeather()
    {
        if(FilmSun==SunDirection) return;
        FilmSun=SunDirection;
        if(_sun!=null && _perspective) _sun.RotationDegrees=new(-12.51f,-141.52f,0);
        _skyMaterial?.SetShaderParameter("sun_direction",SunDirection);
        WetSurface(0);
    }

    public void SetTrackSun(DirectionalLight3D sun)
    {
        _sun = sun;
        SetShadowRange();
        UpdateDaylight();
        _air.FogMode = Godot.Environment.FogModeEnum.Depth;
        _air.FogDepthBegin = 22;
        _air.FogDepthEnd = 820;
        _air.FogDepthCurve = .86f;
        _air.FogDensity = .94f;
        _air.FogLightColor = new Color("abc2d3");
        _air.FogSkyAffect = .045f;
    }

    private bool _shadows=true;
    internal bool ShareFilmSky { get; init; }
    internal void SetFlatHorizon(bool enabled)
    {
        _skyMaterial?.SetShaderParameter("airfield",enabled);
    }
    (float Begin,float End)? roadFog;
    internal void AerialHaze(float height)
    {
        // Raise the road-level fog band with the flyover. Preserve the
        // active venue settings across a camera cut or a player skip.
        if(height>0)
        {
            roadFog??=(_air.FogDepthBegin,_air.FogDepthEnd);
            _air.FogDepthEnd=roadFog.Value.End+1.75f*height;
            _air.FogDepthBegin=roadFog.Value.Begin+.9f*height;
            _finish.SetShaderParameter("flight_height",height);
            _lawnPaint.SetShaderParameter("flight_height",height);
            _woodlandPaint.SetShaderParameter("flight_height",height);
        }
        else if(roadFog is {} fog)
        {
            _air.FogDepthBegin=fog.Begin;
            _air.FogDepthEnd=fog.End;
            _finish.SetShaderParameter("flight_height",0f);
            _lawnPaint.SetShaderParameter("flight_height",0f);
            _woodlandPaint.SetShaderParameter("flight_height",0f);
            roadFog=null;
        }
    }
    public void Shadows(bool enabled)
    {
        _shadows=enabled;
        if(_sun!=null) _sun.ShadowEnabled=_perspective && enabled && _sun.ShadowOpacity>.01f;
    }

    private void Sunlight(bool perspective)
    {
        if (_sun == null || _perspective == perspective) return;
        _perspective = perspective;
        UpdateFloodlights();
        SyncFloodlights();
        _sun.ShadowEnabled = perspective && _shadows;
        _air.FogEnabled = perspective;
        // The visible disk and woodland shafts share this direction.
        _sun.RotationDegrees = perspective ? _raceTilt : new Vector3(-52,-38,0);
        UpdateDaylight();
    }

    // These guest worlds never return to the tree. Drop the managed material
    // references on the main thread while the native nodes still own them.
    internal void RetireFilmVenue()
    {
        QueueFree();
        _skyMaterial?.Dispose();
        _aircraftPaint?.Dispose();
        _midrandPaint?.Dispose();
        _clothMaterial?.Dispose();
        foreach(var material in _seatPaint) material.Dispose();
        _lawnPaint.Dispose();
        _woodlandPaint.Dispose();
        _finish.Dispose();
    }

    public override void _Ready()
    {
        _air.BackgroundMode = Godot.Environment.BGMode.Sky;
        _air.Sky = CreateSky();
        if(!ShareFilmSky) AddChild(new WorldEnvironment { Environment = _air });
        _finish.Shader = Imports.RoadShader ??= new Shader { Code = """
            shader_type spatial;
            render_mode ambient_light_disabled, cull_disabled, fog_disabled;
            varying vec2 xz;
            varying float elevation;
            varying float road_distance;
            varying float paving;
            uniform bool dirt_course = false;
            uniform vec3 pavement; // half width, concrete panel length, repair seed
            // Linear samples here are used as masks and luminance detail.
            uniform sampler2D aggregate_map : filter_linear_mipmap, repeat_enable;
            uniform sampler2D slab_map : filter_linear_mipmap, repeat_enable;
            uniform sampler2D fracture_map : filter_linear_mipmap, repeat_enable;
            uniform sampler2D verge_map : filter_linear_mipmap, repeat_enable;
            uniform sampler2D surface_atlas : filter_linear_mipmap, repeat_disable;
            uniform bool surface_detail = true;
            uniform float dressing;
            uniform sampler2D rubber_grid : filter_linear, repeat_enable;
            uniform vec3 rubber_coords;
            uniform sampler2D verge_grid : filter_linear, repeat_disable;
            uniform vec4 verge_coords;
            uniform bool forest;
            uniform float flight_height = 0.;
            uniform int crowd_level=2;
            uniform bool airfield;
            uniform bool city;
            uniform bool highveld;
            uniform float darkness;
            uniform sampler2D flood_map : hint_default_black, filter_linear, repeat_disable;
            uniform vec4 flood_bounds;
            uniform vec3 light_direction = vec3(-.62,.221,-.78);
            uniform vec3 kerb_stripe = vec3(.94,.19,.16);
            uniform vec3 kerb_band = vec3(.99,.97,.92);
            uniform vec3 kerb_accent = vec3(1.,.847,.2);
            uniform int kerb_pattern = 0;
            uniform bool kerb_emblem = false;
            uniform bool daytona_kerbs = false;
            uniform int kerb_mark = 0;
            uniform bool detailed_light;
            uniform float wetness;
            uniform float overcast;
            global uniform vec2 tracklab_cloud_drift;
            uniform sampler2D water_grid : filter_linear, repeat_enable;
            uniform vec4 water_coords;
            uniform vec4 wet_lamp_a;
            uniform vec4 wet_lamp_b;
            uniform vec4 wet_lamp_c;
            uniform vec4 wet_lamp_d;
            uniform vec2 wet_lamp_back;
            uniform vec4 exhaust_a;
            uniform vec4 exhaust_b;

            // Tight diffuse pool on dry tarmac and a longer reflection
            // along the sightline where the actual road cell is wet.
            float exhaust_pool(vec4 jet,vec3 point,vec3 ray,float gloss) {
                vec3 delta=jet.xyz-point;
                float rr=dot(delta,delta);
                if(jet.w==0. || rr>4.) return 0.;
                vec3 miss=delta-max(0.,dot(delta,ray))*ray;
                float streak=gloss*(1.-smoothstep(.5,4.,rr))/(1.+32.*dot(miss,miss));
                return jet.w*(.28*(1.-smoothstep(.03,1.,rr))+.62*streak);
            }

            // Intersect the reflected viewing ray with the area of each
            // lamp. A rough road broadens the highlight along the sightline.
            vec3 road_lamp(vec4 lamp,vec3 point,vec3 ray) {
                if(lamp.w==0.) return vec3(0.);
                vec3 delta=lamp.xyz-point;
                float rr=dot(delta,delta);
                if(rr>100.) return vec3(0.);
                float facing=sign(lamp.w)*dot(wet_lamp_back,delta.xz);
                float forward=dot(delta,ray);
                if(facing<=0. || forward<=0.) return vec3(0.);
                vec3 miss=delta-forward*ray;
                float spread=.024+.009*rr;
                float shine=spread/(spread+dot(miss,miss));
                vec3 hue=lamp.w<0.?vec3(1.,.12,.035):vec3(.76,.90,1.);
                return hue*abs(lamp.w)*shine*shine*smoothstep(0.,.42,facing)
                    *(1.-smoothstep(20.,100.,rr));
            }

            float rand2(vec2 p) {
                vec3 a = fract(p.xyx * vec3(0.1031, 0.1030, 0.0973));
                a += dot(a, a.yzx + 33.33);
                return fract((a.x + a.y) * a.z);
            }
            float noise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                f = f*f*(3.0-2.0*f);
                return mix(mix(rand2(i),rand2(i+vec2(1,0)),f.x),
                           mix(rand2(i+vec2(0,1)),rand2(i+vec2(1)),f.x), f.y) - 0.5;
            }
            // 8 columns, 5 families. Wrap the inner 224 pixels and clamp the
            // last mip to the 16-pixel gutter before fading to the base pass.
            vec3 swatch(float family,float style,vec2 metres,float size,float px) {
                vec2 cell=vec2(mod(style,8.),family);
                vec2 uv=(cell+(.0625+.875*fract(metres/size)))/vec2(8.,5.);
                float mip=clamp(log2(max(1.,px*224./size)),0.,4.);
                return textureLod(surface_atlas,uv,mip).rgb;
            }
            // Delimit broad work areas, with a quiet edge on either side of
            // the cut. The material underneath remains continuous.
            float work_area(float key) {
                return smoothstep(.0,.13,.5-abs(fract(key)-.5));
            }
            """ + "\n" + DecorationShader + "\n" + WaterShader + "\n" + BarrierShader + "\n" + """
            void vertex() {
                xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
                elevation = COLOR.a*1.23-.4;
                road_distance=UV.x-8.;
                paving=0.;
                if(road_distance>=0.) {
                    UV.x=4.;
                    // Recover the original lateral coordinate before interpolation.
                    paving=floor(UV.y*.25+.5);
                    UV.y-=4.*paving;
                }
                if(UV.x< -15.5) {
                    UV.x=-16.-UV.x;
                    if(wall_point.w>0. && wall_strike.w>0.) VERTEX.xz+=wall_crease(xz);
                } else if(wall_point.w>0. && wall_strike.w>0. && abs(COLOR.a-.5)<.01) {
                    // Crown instances have their own banked local axes.
                    vec2 offset=wall_crease(xz);
                    VERTEX+=inverse(mat3(MODEL_MATRIX))*vec3(offset.x,0.,offset.y);
                }
            }
            void fragment() {
                if(scenery_grid.z>0. && abs(COLOR.a-.25)<.01 && scenery(xz).r>.25) discard;
                vec3 rgb = COLOR.rgb;
                float px = length(fwidth(xz));
                bool plan = PROJECTION_MATRIX[3][3] > .5;
                // The old town shares one mesh. Wall UVs are in metres, so
                // courses meet at the corners and never swim as the camera moves.
                float facade_y=(INV_VIEW_MATRIX*vec4(VERTEX,1.)).y;
                if(road_distance< -23.5 && wall_strike.w>0.) rgb=wall_scuff(rgb,xz,facade_y);
                if (UV.x < -6.5 || (UV.x > -4.5 && UV.x < -3.5)) {
                    bool stone=UV.x < -7.5;
                    vec2 local=vec2(UV.y,facade_y);
                    vec2 bond=local*(stone?vec2(1.02,2.1):vec2(2.85,7.65));
                    vec2 density=fwidth(bond);
                    float fade=1.-smoothstep(.24,1.3,max(density.x,density.y));
                    if (fade>0.) {
                        bond.x+=.5*mod(floor(bond.y),2.);
                        vec2 joint=abs(fract(bond)-.5);
                        float mortar=smoothstep(.43,.5,max(joint.x,joint.y));
                        rgb*=1.+fade*(.22*(rand2(floor(bond))-.5)-.125*mortar);
                        rgb+=fade*mortar*.10;
                    }
                    rgb*=.76+.24*smoothstep(-.6,2.15,facade_y);
                    if (UV.x > -4.5) {
                        vec2 pane = local/vec2(3.35,3.55);
                        vec2 gap = abs(fract(pane)-.5);
                        vec2 screen_step=fwidth(pane);
                        float strength=1.-smoothstep(.15,.80,max(screen_step.x,screen_step.y));
                        float light = rand2(floor(pane)+floor(xz*.015));
                        bool storefront=facade_y<3.36;
                        vec2 size=storefront?vec2(.395,.38):vec2(.238,.324);
                        vec2 rim=gap-size;
                        // Integrate the Antwerp window trim and thin mullions
                        // over a pixel, including oblique views down the quay.
                        vec2 pixel=max(screen_step,vec2(.0001));
                        vec2 outer=clamp(.5+(.034-rim)/pixel,0.,1.);
                        if(outer.x*outer.y>0.) {
                            vec3 glass=light>.91?vec3(.94,.77,.48):
                                mix(vec3(.085,.135,.17),vec3(.37,.51,.59),.34*light+.44*fract(pane.y));
                            vec2 bar=abs(fract(pane)-vec2(.5,.63));
                            vec2 width=vec2(.012,.014);
                            vec2 bars=clamp(.5+(width-bar)/pixel,vec2(0.),min(vec2(1.),2.*width/pixel));
                            glass*=1.-.65*max(bars.x,bars.y);
                            vec2 frame=clamp(.5-rim/pixel,0.,1.);
                            vec2 inner=clamp(.5-(rim+.02)/pixel,0.,1.);
                            vec3 trim=vec3(.83,.78,.70);
                            float sill=fract(pane.y)<.5 ? outer.x*(outer.y-frame.y) : 0.;
                            vec3 colour=(outer.x*outer.y-frame.x*frame.y)*trim+
                                sill*(vec3(.44,.39,.33)-trim)+
                                (frame.x*frame.y-inner.x*inner.y)*vec3(.17,.18,.18)+inner.x*inner.y*glass;
                            rgb+=strength*(colour-rgb*outer.x*outer.y);
                        }
                        if(facade_y>3.32 && facade_y<3.58) rgb*=.52;
                    }
                } else if (UV.x < -5.5) {
                    if (plan) discard;
                    if(abs(fract(UV.y*.25)-.5)>.017) discard;
                } else if (UV.x < -4.5) {
                    bool top_plan = plan && abs(INV_VIEW_MATRIX[2].y) > .98;
                    if(!top_plan) {
                        vec3 view_dir = plan ? normalize(INV_VIEW_MATRIX[2].xyz) : normalize(mat3(INV_VIEW_MATRIX)*VIEW);
                        rgb=water_colour(rgb,xz,facade_y,UV.y,px,view_dir,SCREEN_UV);
                    }
                } else if (UV.x < -1.5) {
                    if (plan) discard;
                    // Families reserve adjacent seats. Stable seeds preserve
                    // seating across cuts, restarts and changing attendance.
                    float seed = floor(UV.y);
                    float group_id = floor(seed/3.);
                    bool family = rand2(vec2(group_id,7.37))<.31;
                    float occupied = rand2(vec2(family ? group_id : seed,2.77));
                    float turnout = crowd_level==0 ? .08 : crowd_level==1 ? .35 : crowd_level==2 ? .72 : .94;
                    float far = smoothstep(.17,.55,fwidth(UV.y));
                    float y = UV.x+3.;
                    if (far>.65) {
                        // Keep the density change visible after individuals
                        // fall below pixel size. Suppress distant motion.
                        if (y>.54*turnout) discard;
                        rgb *= .74;
                    } else {
                        if (occupied>turnout) discard;
                        bool child = family && mod(seed,3.)==1.;
                        float build = rand2(vec2(seed,.17));
                        float style = rand2(vec2(seed,.62));
                        float hair = rand2(vec2(seed,1.81));
                        float action = rand2(vec2(seed,2.22));
                        float rhythm = TIME*(1.15+1.6*build)+seed*4.3;
                        float sway = sin(rhythm)*(1.-far);
                        float cheer = action>.9-.14*turnout ? .5+.5*sin(rhythm*1.7) : 0.;
                        float height = y*(child ? 1.48 : 1.02+.21*build)-.045*cheer;
                        float offset = fract(UV.y)-.5+height*((style-.5)*.16+.037*sway);
                        float x = abs(offset)*(child ? 1.25 : .91+.16*build);
                        bool head = length(vec2(x,(height-.795)*1.35))<.163;
                        bool cap = hair>.66 && height>.83 && height<.871 && x<.19;
                        bool locks = hair<.28 && x<.177 && x>.113 && height>.57 && height<.84;
                        bool neck = height<.75 && height>.565 && x<.096;
                        bool shirt = height<.64 && x<.317-max(0.,height-.53)*1.28;
                        bool lift = action>.9-.14*turnout && (offset<0. || child);
                        bool arm = lift && height>.38 && height<.79+.18*cheer &&
                            abs(x-.253-max(0.,height-.5)*(.24+.09*sway))<.056;
                        if (!head && !neck && !shirt && !arm && !cap && !locks) discard;
                        vec3 kit = style>.85 ? vec3(.94,.69,.19) : style>.67 ? vec3(.79,.83,.8) :
                            style>.53 ? vec3(.10,.19,.26) : style>.42 ? vec3(.14,.46,.54) : rgb;
                        if (style<.32 && abs(height-.45)<.041) kit=vec3(.92,.9,.79);
                        float tone=rand2(vec2(family?group_id:seed,3.54));
                        vec3 skin=mix(vec3(.38,.21,.15),vec3(.96,.73,.56),tone);
                        vec3 top=hair>.66 ? kit : hair>.52 ? vec3(.78,.54,.28) :
                            hair>.36 ? vec3(.34,.17,.1) : vec3(.11,.086,.07);
                        vec3 fan=kit*(.97-.48*x);
                        if (head || neck || arm || (x>.221 && height<.381 && !lift)) fan=skin;
                        if ((head && height>.825+offset*.18) || cap || locks) fan=top;
                        if (head && build>.62 && abs(height-.781)<.025 && x<.128)
                            fan=vec3(.09,.125,.16);
                        if (head && !child && hair<.18 && height<.729) fan=top;
                        if (height<.16) fan=vec3(.15,.19,.22);
                        rgb=mix(fan,rgb*.77,far);
                    }
                } else if (!plan && UV.x < -.5) discard;
                if (city && xz.x+.31*xz.y > -525. && UV.x > 1.5 && UV.x < 2.5) {
                    rgb = vec3(.55,.54,.51) + noise(xz*.4)*.06;
                    if (px < .5) {
                        vec2 block = fract(xz*vec2(.52,1.04));
                        float seam = min(abs(block.x-.5),abs(block.y-.5));
                        rgb -= .08*(1.-smoothstep(.0,.026,seam))*(1.-smoothstep(.05,.5,px));
                    }
                } else if (UV.x > 1.5 && UV.x < 2.5) {
                    // Repeating mower passes under a broader, irregular sweep of colour.
                    float meadow = noise(xz * 0.007) + 0.6 * noise(xz * 0.021);
                    rgb += meadow * vec3(0.119,0.093,0.038);
                    if (px < 16.) {
                        float swath = dot(xz, vec2(0.139, -0.066));
                        float stripe = smoothstep(-0.15,0.15,sin(swath)) - 0.5;
                        rgb += (stripe * 0.030 + noise(xz * .19) * 0.032) * (1.-smoothstep(3.,16.,px));
                    }
                    float dry = smoothstep(.18,.48,noise(xz*.012 + 13.));
                    rgb += dry*vec3(.09,.043,-.004);
                    if(!plan) {
                        vec3 stubble=texture(verge_map,xz*.27).rgb;
                        vec3 thatch=texture(verge_map,vec2(xz.y,-xz.x)*.084).rgb;
                        float tuft=mix(stubble.g,thatch.g,.5+.42*meadow);
                        rgb+=clamp(tuft-.21,-.18,.27)*vec3(.44,.69,.32);
                        rgb+=clamp(stubble.g-stubble.r,-.14,.20)*vec3(-.25,.25,-.1);
                        if(surface_detail && px<.85) {
                            float region=4.*meadow+2.*dry+.41*noise(xz*.046);
                            float style=dressing+floor(region)*3.;
                            vec2 farm=vec2(.8*xz.x+.6*xz.y,-.6*xz.x+.8*xz.y);
                            vec3 turf=swatch(3.,style,xz,6.,px);
                            vec3 field=swatch(4.,style+1.,farm,12.,px);
                            float far_bank=UV.y>0.?smoothstep(12.,42.,UV.y+meadow*8.):smoothstep(.17,.55,abs(meadow));
                            vec3 cover=mix(turf,field,far_bank);
                            rgb=mix(rgb,cover,.29*work_area(region)*(1.-smoothstep(.24,.85,px)));
                        }
                        if(verge_coords.z>0.) {
                            float wear=texture(verge_grid,(xz-verge_coords.xy)*verge_coords.zw).r;
                            if(wear>.04) {
                                float cut=smoothstep(.055,.92,wear*(.90+.42*noise(xz*2.7)));
                                vec3 straw=vec3(.37,.33,.18)+stubble*.27;
                                vec3 soil=vec3(.27,.224,.15)+thatch*.29;
                                rgb=mix(rgb,mix(straw,soil,cut),cut*.78);
                            }
                        }
                    }
                    if(highveld) rgb+=mix(vec3(.155,.012,-.093),vec3(-.072,-.025,-.054),wetness);
                    if (forest) {
                        float shadow = smoothstep(-.4,.29,noise(xz*.005 + 31.)+.5*meadow);
                        rgb *= 1.-shadow*.29;
                    }
                } else if (UV.x > 6.5) {
                    rgb = mix(rgb, vec3(.33,.48,.29),.40);
                } else if (UV.x > 5.5) {
                    if (elevation < .10 && fract(UV.y*.25)>.052) discard;
                    float fold = cos(elevation*25.) * (1.-smoothstep(.01,.22,fwidth(elevation)));
                    rgb = elevation<.10 ? vec3(.32,.33,.32) : rgb+fold*.13;
                } else if (UV.x > 4.5) {
                    float bed = noise(xz*.035)*.12 + noise(xz*.12)*.048;
                    float pebble = px<.55 ? noise(xz*4.8)*.21*(1.-smoothstep(.1,.55,px)) : 0.;
                    rgb += vec3(bed*.7,bed,bed*.9) + pebble;
                    if(surface_detail && !plan && px<.56)
                        rgb+=.14*(swatch(2.,7.,xz,6.,px)-.5)*(1.-smoothstep(.18,.56,px));
                } else if (UV.x > 3.5) {
                    // One road mesh even when a strip has been repaved. The
                    // simulation uses the same thirds and repair cells in RoadPaving.
                    float code=floor(paving+.5);
                    float base_kind=mod(code,6.);
                    float override_kind=mod(floor(code/6.),6.);
                    float strip=floor(code/36.);
                    float lane=UV.y < -1./3. ? 1. : (UV.y > 1./3. ? 3. : 2.);
                    bool paint=override_kind>0. && (strip==0. || lane==strip);
                    float finish=paint?override_kind:base_kind;
                    float detail=1.-smoothstep(.15,.92,px);
                    vec2 local=vec2(road_distance,UV.y*pavement.x);
                    float grains=texture(aggregate_map,xz*.34).g-.19;
                    float fleck=noise(xz*1.25);
                    float mottling=noise(xz*.073);
                    float repair=0.;
                    if(finish==5.) {
                        vec3 asphalt=rgb+grains*.51+.023*mottling;
                        // Three unequal pours follow the arc. Sealed joints wander
                        // a little and fade where the surface has been dressed.
                        float roll=noise(vec2(local.x*.009,5.));
                        float left=(-.46+.24*roll)*pavement.x;
                        float right=(.22-.21*roll)*pavement.x;
                        float lane_id=step(left,local.y)+step(right,local.y);
                        float side_joint=min(abs(local.y-left),abs(local.y-right));
                        float panel=road_distance/pavement.y;
                        float transverse=abs(fract(panel+.5)-.5)*pavement.y;
                        float tone=rand2(vec2(floor(panel),lane_id))-.5;
                        float chipped=smoothstep(.12,.57,fleck+.38*noise(xz*5.));
                        float seam=min(side_joint+.021*fleck,transverse+.019*noise(xz*2.1));
                        float edge=1.-smoothstep(.002,.016+.039*chipped+px*.31,seam);
                        float seal=.5+.5*noise(xz*.41)+.55*mottling;
                        vec3 stone=texture(slab_map,xz*.119+vec2(.17,.43)).rgb;
                        vec2 rotated=vec2(.8*xz.x-.6*xz.y,.6*xz.x+.8*xz.y);
                        stone=mix(stone,texture(slab_map,rotated*.077).rgb,smoothstep(-.4,.4,mottling));
                        vec2 fracture_uv=vec2(-xz.y,xz.x)*.109+.033*vec2(mottling,fleck);
                        float fracture=texture(fracture_map,fracture_uv).g;
                        float cracks=smoothstep(.15,.83,.33-tone+mottling)*max(0.,.41-fracture);
                        float brush=px<.24?noise(local*vec2(4.5,.38))*(1.-smoothstep(.03,.24,px)):0.;
                        float shoulder=smoothstep(.74,.99,abs(UV.y)+.08*mottling);
                        rgb=rgb*vec3(2.39,2.34,2.30)+tone*.036;
                        rgb+=(stone-.52)*vec3(.30,.34,.36)+grains*.23+.065*mottling+.029*brush;
                        rgb-=cracks*.76+shoulder*(.072+.08*fleck);
                        rgb-=detail*seal*(.118*edge+.045*(1.-smoothstep(.01,.12,seam)));
                        rgb+=detail*.025*chipped*(1.-smoothstep(.01,.05,abs(seam-.046)));
                        // Vertex alpha reserves .60–1 for the asphalt apron blend.
                        if(!paint && COLOR.a<.999) {
                            float blend=smoothstep(.61,.96,COLOR.a+.042*mottling+.017*fleck+.021*UV.y);
                            rgb=mix(asphalt,rgb,blend);
                        }
                    } else if(finish==2.) {
                        rgb*=vec3(.81,.83,.85);
                    } else if(finish>=3.) {
                        rgb*=vec3(1.38,1.30,1.22);
                        rgb+=.025*noise(xz*.34);
                        if(finish==4.) {
                            float cell=floor(road_distance/36.);
                            float key=mod(cell,251.)*37.+pavement.z*17.;
                            float kind=mod(floor(key/11.),7.);
                            // RoadPaving.RepairShift. The product is at most 21,952.
                            int n=int(key);
                            float jitter=float((n%197)*(n%113)%251%12);
                            float along=(mod(road_distance,36.)-12.-jitter)/(3.+mod(key,5.));
                            bool narrow=paint && strip>0.;
                            float across=narrow?3.*UV.y-2.*(strip-2.):UV.y;
                            float off=(across-(mod(key,11.)-5.)*.11)/(.18+.04*mod(key,6.))-along*(mod(key,7.)-3.)*.1;
                            float ax=abs(along), ay=abs(off);
                            float outline;
                            if(kind==0.) outline=max(ax*.63,ay*2.7);
                            else if(kind==1.) outline=max(ax,abs(off+(along<.14?.51:-.36))*.87);
                            else if(kind==2.) outline=along*along*2.4+off*off*1.6;
                            else if(kind==3.) outline=min(max(ax*1.24,ay),max(abs(along-.68)*2.,abs(off-.55)*1.75));
                            else if(kind==4.) outline=max(ax*.74,abs(across-(mod(key,3.)-1.)*.52)*1.67);
                            else if(kind==5.) outline=max(ax*.9,abs(ay-.86)*2.65);
                            else outline=max(abs(along+.13*off),ay+ax*ax*(.25+.09*mod(key,6.)));
                            float border=outline-1.+.135*fleck+.06*noise(xz*4.);
                            float cut=1.-smoothstep(-.04-px*.5,.035+px*.5,border);
                            repair=cut;
                            float age=rand2(vec2(cell,pavement.z));
                            rgb*=1.-cut*(vec3(.42,.39,.33)-.17*age);
                            rgb-=.046*detail*(1.-smoothstep(.015,.083,abs(border)));
                            rgb-=.21*smoothstep(.15,.65,mottling)*max(0.,.45-texture(fracture_map,xz*.19).g);
                        }
                    }
                    if(finish<5.) rgb+=grains*.51+.023*mottling;
                    if(surface_detail && !plan && px<.6) {
                        float section=road_distance/109.;
                        float roll=dressing+3.*floor(section);
                        float family=finish==5.?2.:0.;
                        float style=family==2.?mod(roll,5.):roll;
                        vec3 chip=swatch(family,style,local,family==2.?6.:4.,px);
                        if(repair>0.) {
                            float cell=floor(road_distance/36.);
                            vec3 fill=swatch(1.,dressing+5.*cell,local,8.,px);
                            chip=mix(chip,fill,repair);
                        }
                        // Offset aggregate and directional marks remain visible
                        // under rubber and rain without moving a contact edge.
                        rgb+=clamp(chip.g-.37,-.29,.29)*.16*work_area(section)*(1.-smoothstep(.18,.6,px));
                    }
                    if(dirt_course) {
                        float line = smoothstep(.08,.19,abs(abs(UV.y)-.23+.05*mottling));
                        rgb = vec3(.34,.18,.085) * (.79+.33*line+.19*mottling+.28*grains+.12*fleck);
                        if(surface_detail && !plan && px<.56)
                            rgb+=.13*(swatch(2.,7.,local,5.,px)-.5)*(1.-smoothstep(.18,.56,px));
                    }
                    float side = abs(UV.y);
                    rgb += 0.029 * smoothstep(.57,.86,side);
                    if(rubber_coords.x>0.) {
                        vec2 patch_uv=vec2(road_distance*rubber_coords.x+rubber_coords.y,.5+UV.y*rubber_coords.z);
                        float rubber=texture(rubber_grid,patch_uv).r;
                        rgb*=1.-rubber*(.42+.04*fleck+.025*sin(local.y*23.));
                    }
                    rgb += 0.009 * noise(xz * 0.13);
                    if (airfield && px < 1.9) {
                        // Old centre dashes and paired aiming blocks survive the
                        // conversion to a circuit. Keep the timing grid legible.
                        float y = abs(abs(xz.y)-430.);
                        float x = abs(xz.x);
                        float fade = 1.-smoothstep(.15,1.9,px);
                        float dash = max(y-.36,abs(mod(x,48.)-24.)-12.);
                        float blocks = max(abs(y-5.)-1.12,abs(x-954.)-18.);
                        float ink = (1.-smoothstep(-.02,.16,min(dash,blocks)))*fade;
                        if (x < 1210. && side < .88)
                            rgb = mix(rgb, vec3(.83,.82,.73),ink*.44);
                    }
                } else if (UV.x > 2.5) {
                    // Paint in metres along the ribbon. Blend fine detail into
                    // its average colour in the distance to avoid flashing.
                    float width = max(fwidth(UV.y),0.02);
                    float rib = sin(UV.y*16.) * (1.-smoothstep(.02,.24,width));
                    float m = mod(UV.y,12.);
                    float aa = min(.4,width*.5);
                    float emblem = mod(UV.y,8.)-2.;
                    if (kerb_pattern == 1) {
                        vec3 block = m<4. ? kerb_stripe : (m<8. ? kerb_band : kerb_accent);
                        vec3 next = m<4. ? kerb_band : (m<8. ? kerb_accent : kerb_stripe);
                        rgb = mix(block,next,smoothstep(4.-aa*2.,4.,mod(m,4.)));
                        rgb = mix(rgb,(kerb_stripe+kerb_band+kerb_accent)/3.,smoothstep(1.,5.,width));
                        emblem = m-10.;
                    } else if (kerb_pattern == 2) {
                        float tick = abs(mod(m+.325,1.5)-.75);
                        float bars = (1.-smoothstep(.425-aa,.425+aa,tick))*step(m,6.);
                        float panel = 1.-smoothstep(1.5-aa,1.5+aa,abs(m-8.5));
                        rgb = mix(mix(kerb_band,kerb_stripe,bars),kerb_accent,panel);
                        rgb = mix(rgb,(kerb_stripe*3.4+kerb_band*5.6+kerb_accent*3.)/12.,smoothstep(.32,1.8,width));
                        emblem = m-8.5;
                    } else {
                        float light = smoothstep(-width*.45,width*.45,sin(UV.y*.785398));
                        rgb = daytona_kerbs ? mix(rgb,vec3(1.,.808,.133),light) : mix(kerb_stripe,kerb_band,light);
                    }
                    if (kerb_emblem && px < .38) {
                        float across = (UV.x-3.)*4.5;
                        vec2 uv = vec2(emblem,across);
                        float mark = max(abs(abs(emblem+across*.42)-.31)-.18,abs(across)-.70);
                        if (kerb_mark == 1) mark = max(abs(emblem+abs(across)-.35)-.18,abs(across)-.70);
                        if (kerb_mark == 2) mark = abs(abs(emblem)+abs(across)-.55)-.16;
                        if (kerb_mark == 3) mark = max(abs(emblem+across*.75-sign(across)*.18)-.21,abs(across)-.70);
                        if (kerb_mark == 4) {
                            vec2 square = abs(uv-sign(uv.x+uv.y)*.31)-.30;
                            mark = max(square.x,square.y);
                        }
                        if (kerb_mark == 5) mark = abs(length(uv)-.51)-.15;
                        float edge = max(.01,px*.4);
                        vec3 ink = dot(rgb,vec3(.21,.72,.07))>.55 ? vec3(.06,.08,.12) : vec3(.98);
                        rgb = mix(rgb,ink,(1.-smoothstep(-edge,edge,mark))*(1.-smoothstep(.11,.38,px)));
                    }
                    if (airfield && px < .2) {
                        // Bolted temporary modules follow the artist's paint
                        // and the same 2.25 m contact ribbon as a permanent kerb.
                        float joint = abs(mod(UV.y+.75,1.5)-.75);
                        float bolt = length(vec2(abs(UV.x-3.)*4.5-.91,joint-.16));
                        float detail = 1.-smoothstep(.04,.2,px);
                        rgb *= 1.-.52*detail*(1.-smoothstep(.012,.036,joint));
                        rgb = mix(rgb, vec3(.17,.19,.22),detail*(1.-smoothstep(.045,.07,bolt)));
                        rgb += detail*.48*(1.-smoothstep(.021,.036,bolt));
                    }
                    // Rubber and chipped paint follow distance and offset on
                    // each fitted kerb, including hand-edited grades and radii.
                    float acrossEdge=(UV.x-2.75)*4.5;
                    if(surface_detail && !plan && px < .46) {
                        float chips=swatch(2.,6.,vec2(UV.y,acrossEdge),6.,px).g;
                        rgb*=1.-.27*(1.-smoothstep(.11,.29,chips))*(1.-smoothstep(.14,.46,px));
                    }
                    if(px < .32) {
                        float line=.39+.13*sin(UV.y*.31);
                        float worn=1.-smoothstep(.043,.235,abs(acrossEdge-line));
                        if(worn > 0.) {
                            float patch=noise(vec2(acrossEdge*6.,UV.y*.49));
                            rgb*=1.-(.17+.22*patch)*worn*(1.-smoothstep(.06,.32,px));
                        }
                    }
                    rgb += rib*.042;
                } else if(UV.x>.5 && surface_detail && !plan && px < .53) {
                    rgb+=.12*(swatch(2.,5.,xz,6.,px).g-.45)*(1.-smoothstep(.11,.53,px));
                }
                if (UV.x > 0.5 && px < 4.) {
                    float grain = noise(xz*.68) * .028;
                    if (px < .22) grain += noise(xz*9.) * .074 * (1.-smoothstep(.045,.22,px));
                    if (px < .05) grain += noise(xz*37.) * .077 * (1.-smoothstep(.006,.05,px));
                    rgb += grain * (1.-smoothstep(1.,4.,px));
                }
                if(scenery_grid.z>0. && UV.x>1.5 && UV.x<2.5) {
                    vec2 paint=scenery(xz);
                    if(paint.y>.0 && paint.x<.25) {
                        float shore=paint.y+.065*noise(xz*.68);
                        vec3 bank=mix(vec3(.39,.47,.30),vec3(.57,.50,.37),smoothstep(.10,.48,shore));
                        rgb=mix(rgb,bank,smoothstep(.02,.25,shore));
                        vec3 pool=vec3(.17,.36,.39);
                        if(!plan && shore>.45) pool=water_colour(pool,xz,facade_y,.69,px,
                            normalize(mat3(INV_VIEW_MATRIX)*VIEW),SCREEN_UV);
                        rgb=mix(rgb,pool,smoothstep(.45,.69,shore));
                    }
                }
                if (!plan) {
                    vec3 eye = normalize(mat3(INV_VIEW_MATRIX) * VIEW);
                    vec3 sun = normalize(light_direction);
                    // The diffuse edge of the pool crosses white paint,
                    // kerbs and aprons. Only the road has a water grid.
                    vec3 exhaust_ray=vec3(0.);
                    float exhaust_gloss=0.;
                    if (UV.x > 3.5 && UV.x < 4.5) {
                        vec3 up = normalize(mat3(INV_VIEW_MATRIX) * cross(dFdx(VERTEX),dFdy(VERTEX)));
                        vec3 ray = reflect(-eye,up);
                        float glow = clamp(dot(ray,sun),0.,1.);
                        // The atmosphere follows the rain. The road can stay
                        // wet in sunshine, with drier grooves under the tyres.
                        float water=water_coords.x<0.?water_coords.w:wetness;
                        if(water_coords.x>0.) {
                            vec2 cell=vec2(road_distance*water_coords.x+water_coords.y,
                                           .5+clamp(UV.y,-1.,1.)*water_coords.z);
                            water=texture(water_grid,cell).r;
                        }
                        float pool=0.;
                        float film=0.;
                        float gloss=0.;
                        float swell=0.;
                        if(water>0.) {
                            // Resolve the physics map's shallow depressions.
                            // Break up only the pool edges at sub-cell scales.
                            float bulk=water_coords.x>0.?water_coords.w:water;
                            float relative=water/max(.08,bulk);
                            float edge=px<.80?noise(xz*.72)*(1.-smoothstep(.15,.80,px)):0.;
                            pool=smoothstep(.90,1.04,relative+.16*edge);
                            // The same wheel groove can stay damp after a downpour.
                            // Keep its texture as the bulk reservoir drains away.
                            float cleared=(1.-smoothstep(.62,.95,relative))*(1.-smoothstep(.28,.80,water));
                            gloss=smoothstep(.06,.78,water)*(.52+.48*pool)*(1.-.82*cleared);
                            film=smoothstep(.01,.72,water)*(.60+.40*pool)*(1.-.63*cleared);
                            rgb*=1.-film*(.33+.21*pool);
                            // Low cloud still reflects in patches under full cover.
                            swell=px<1.8?noise(xz*.22)*(1.-smoothstep(.50,1.8,px)):0.;
                        }
                        if(detailed_light) {
                            // Catch the low sun along polished rubber. A broad dry
                            // shoulder gives way to narrow highlights in drizzle.
                            float polish=1.-smoothstep(.05,.24,abs(abs(UV.y)-.21));
                            float direct=.11*pow(glow,12.)+(.08+.06*polish)*pow(glow,95.);
                            if(film>0.) {
                                // Reflect the sky gradient in the banked surface.
                                // Water gathers off the wheel paths. Fade the
                                // short ripples before they can shimmer at speed.
                                float ripple=px<.24?noise(xz*2.7)*(1.-smoothstep(.03,.24,px))*(.18+.82*wetness)*gloss:0.;
                                vec3 normal=normalize(up+vec3(ripple,0.,swell*gloss)*.043);
                                ray=reflect(-eye,normal);
                                float angle=clamp(1.-abs(dot(eye,normal)),0.,1.);
                                // Keep sky colour in nearby water as well as the
                                // distant sheen. Rough asphalt broadens the lobe.
                                float sheen=.12+.18*gloss+(.78-.10*gloss)*pow(angle,mix(3.6,2.,gloss));
                                float west=pow(glow,6.);
                                vec3 horizon=mix(vec3(.84,.79,.80),vec3(1.,.61,.34),west);
                                vec3 sky=mix(horizon,vec3(.24,.43,.66),smoothstep(.005,.55,ray.y));
                                vec3 storm=mix(vec3(.64,.70,.76),vec3(.36,.43,.52),smoothstep(0.,.48,ray.y));
                                // A softened reflection of the same low cloud
                                // bank used in Horizon, projected off the camber.
                                vec2 p=(ray.xz/(max(ray.y,.05)+.025)-tracklab_cloud_drift)*1.4;
                                float cloud=smoothstep(-.04,.21,.65*noise(p)+.35*noise(p*2.7));
                                sky=mix(sky,vec3(.97,.97,.99),cloud*.62*smoothstep(.04,.21,ray.y));
                                storm+=vec3(.12)*cloud+vec3(.32)*swell*angle;
                                rgb=mix(rgb,mix(sky,storm,overcast),gloss*sheen);
                                direct+=gloss*(.8+.42*ripple)*pow(clamp(dot(ray,sun),0.,1.),mix(84.,270.,gloss));
                            }
                            rgb+=vec3(1.,.72,.44)*direct*(1.-overcast);
                        } else {
                            rgb += vec3(.11,.077,.045)*pow(glow,12.)*(1.-wetness);
                            if(film>0.) {
                                float fresnel=pow(clamp(1.-abs(dot(eye,up)),0.,1.),4.);
                                rgb+=vec3(.39,.46,.54)*gloss*(.15+(.85+.54*swell)*fresnel);
                            }
                        }
                        exhaust_ray=ray;
                        exhaust_gloss=gloss;
                        if(gloss>0. && wet_lamp_a.w!=0.) {
                            vec3 point=(INV_VIEW_MATRIX*vec4(VERTEX,1.)).xyz;
                            vec3 lamps=road_lamp(wet_lamp_a,point,ray)+road_lamp(wet_lamp_b,point,ray)
                                +road_lamp(wet_lamp_c,point,ray)+road_lamp(wet_lamp_d,point,ray);
                            rgb+=lamps*gloss*(.88+.34*swell);
                        }
                    }
                    // Mix haze once here. Otherwise Compatibility applies fog to
                    // a separate lighting pass and bleaches distant tree crowns.
                    float distance_m = max(0.,length(VERTEX)-12.-.89*flight_height);
                    float mist = 1.-exp(-distance_m*(highveld ? .00135 : city ? .00155 : forest ? .0034 : .0026));
                    float forward = pow(max(0.,dot(-eye,sun)),7.);
                    vec3 veil = vec3(.697,.704,.772)+vec3(.29,.052,-.128)*forward;
                    if(wetness>0.) {
                        veil=mix(veil,vec3(.56,.64,.71),min(1.,wetness*2.));
                        mist=1.-(1.-mist)*exp(-distance_m*wetness*.003);
                    }
                    if(highveld) veil=mix(veil,vec3(.46,.59,.70),.55);
                    if(darkness>0.) {
                        veil+=vec3(.33,.05,-.13)*forward*(1.-abs(2.*darkness-1.));
                        vec3 surface=rgb;
                        rgb*=mix(vec3(1.),vec3(.26,.35,.53),darkness);
                        // Keep the road, white lines and striped kerbs legible in a night shower.
                        if(UV.x>2.5 && UV.x<4.5) rgb+=vec3(.094,.10,.12)*darkness;
                        if(darkness>.32) {
                            float pool=texture(flood_map,(xz-flood_bounds.xy)*flood_bounds.zw).r;
                            pool*=smoothstep(.32,.5,darkness);
                            // Lift diffuse detail without amplifying the wet road's reflected sky.
                            vec3 diffuse=min(surface,vec3(.52))*(1.-.32*wetness);
                            rgb+=pool*darkness*vec3(.93,.97,1.)*(.08+diffuse*.92);
                        }
                        veil*=mix(vec3(1.),vec3(.14,.20,.31),darkness);
                    }
                    if(exhaust_a.w+exhaust_b.w>0. && UV.x>=0. && UV.x<4.5) {
                        vec3 point=(INV_VIEW_MATRIX*vec4(VERTEX,1.)).xyz;
                        float spill=exhaust_pool(exhaust_a,point,exhaust_ray,exhaust_gloss)
                            +exhaust_pool(exhaust_b,point,exhaust_ray,exhaust_gloss);
                        rgb+=vec3(1.,.39,.09)*spill;
                    }
                    rgb = mix(rgb,veil,mist);
                }
                vec3 tint = OUTPUT_IS_SRGB ? rgb : pow(max(rgb, vec3(0.0)), vec3(2.2));
                ALBEDO = plan ? vec3(0.) : tint;
                EMISSION = plan ? tint : vec3(0.);
            }
            void light() {
                if (LIGHT_IS_DIRECTIONAL) {
                    // Cool open-sky fill between warm pools of direct sunlight.
                    vec3 light=mix(vec3(.39,.48,.62),vec3(1.16,1.035,.85),ATTENUATION);
                    if(detailed_light) {
                        vec3 fill=vec3(.51,.61,.77);
                        vec3 sunlight=vec3(1.15,1.035,.88);
                        light=mix(fill,sunlight,ATTENUATION);
                    }
                    DIFFUSE_LIGHT += mix(light,vec3(.73,.83,.94),wetness*.88);
                }
            }
            """ };
        // Dedicated opaque shaders for the terrain heightfield and woodland
        // groves. Removing every discard restores hardware Early-Z/Hi-Z.
        _lawnPaint.Shader = RaceCar.SharedShader(this, "_tracklab_lawn", """
            shader_type spatial;
            render_mode ambient_light_disabled, cull_disabled, fog_disabled;
            varying vec2 xz;
            uniform sampler2D verge_map : filter_linear_mipmap, repeat_enable;
            uniform sampler2D surface_atlas : filter_linear_mipmap, repeat_disable;
            uniform bool surface_detail = true;
            uniform float dressing;
            uniform sampler2D verge_grid : filter_linear, repeat_disable;
            uniform vec4 verge_coords;
            uniform bool forest;
            uniform float flight_height = 0.;
            uniform bool city;
            uniform bool highveld;
            uniform float darkness;
            uniform sampler2D flood_map : hint_default_black, filter_linear, repeat_disable;
            uniform vec4 flood_bounds;
            uniform vec3 light_direction = vec3(-.62,.221,-.78);
            uniform bool detailed_light;
            uniform float wetness;
            uniform float overcast;
            global uniform vec2 tracklab_cloud_drift;

            float rand2(vec2 p) {
                vec3 a = fract(p.xyx * vec3(0.1031, 0.1030, 0.0973));
                a += dot(a, a.yzx + 33.33);
                return fract((a.x + a.y) * a.z);
            }
            float noise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                f = f*f*(3.0-2.0*f);
                return mix(mix(rand2(i),rand2(i+vec2(1,0)),f.x),
                           mix(rand2(i+vec2(0,1)),rand2(i+vec2(1)),f.x), f.y) - 0.5;
            }
            vec3 swatch(float family,float style,vec2 metres,float size,float px) {
                vec2 cell=vec2(mod(style,8.),family);
                vec2 uv=(cell+(.0625+.875*fract(metres/size)))/vec2(8.,5.);
                float mip=clamp(log2(max(1.,px*224./size)),0.,4.);
                return textureLod(surface_atlas,uv,mip).rgb;
            }
            float work_area(float key) {
                return smoothstep(.0,.13,.5-abs(fract(key)-.5));
            }
            """ + "\n" + DecorationShader + "\n" + WaterShader + "\n" + """
            void vertex() {
                xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
            }
            void fragment() {
                vec3 rgb = COLOR.rgb;
                float px = length(fwidth(xz));
                bool plan = PROJECTION_MATRIX[3][3] > .5;
                if (city && xz.x+.31*xz.y > -525.) {
                    rgb = vec3(.55,.54,.51) + noise(xz*.4)*.06;
                    if (px < .5) {
                        vec2 block = fract(xz*vec2(.52,1.04));
                        float seam = min(abs(block.x-.5),abs(block.y-.5));
                        rgb -= .08*(1.-smoothstep(.0,.026,seam))*(1.-smoothstep(.05,.5,px));
                    }
                } else {
                    float meadow = noise(xz * 0.007) + 0.6 * noise(xz * 0.021);
                    rgb += meadow * vec3(0.119,0.093,0.038);
                    if (px < 16.) {
                        float swath = dot(xz, vec2(0.139, -0.066));
                        float stripe = smoothstep(-0.15,0.15,sin(swath)) - 0.5;
                        rgb += (stripe * 0.030 + noise(xz * .19) * 0.032) * (1.-smoothstep(3.,16.,px));
                    }
                    float dry = smoothstep(.18,.48,noise(xz*.012 + 13.));
                    rgb += dry*vec3(.09,.043,-.004);
                    if(!plan) {
                        vec3 stubble=texture(verge_map,xz*.27).rgb;
                        vec3 thatch=texture(verge_map,vec2(xz.y,-xz.x)*.084).rgb;
                        float tuft=mix(stubble.g,thatch.g,.5+.42*meadow);
                        rgb+=clamp(tuft-.21,-.18,.27)*vec3(.44,.69,.32);
                        rgb+=clamp(stubble.g-stubble.r,-.14,.20)*vec3(-.25,.25,-.1);
                        if(surface_detail && px<.85) {
                            float region=4.*meadow+2.*dry+.41*noise(xz*.046);
                            float style=dressing+floor(region)*3.;
                            vec2 farm=vec2(.8*xz.x+.6*xz.y,-.6*xz.x+.8*xz.y);
                            vec3 turf=swatch(3.,style,xz,6.,px);
                            vec3 field=swatch(4.,style+1.,farm,12.,px);
                            float far_bank=UV.y>0.?smoothstep(12.,42.,UV.y+meadow*8.):smoothstep(.17,.55,abs(meadow));
                            vec3 cover=mix(turf,field,far_bank);
                            rgb=mix(rgb,cover,.29*work_area(region)*(1.-smoothstep(.24,.85,px)));
                        }
                        if(verge_coords.z>0.) {
                            float wear=texture(verge_grid,(xz-verge_coords.xy)*verge_coords.zw).r;
                            if(wear>.04) {
                                float cut=smoothstep(.055,.92,wear*(.90+.42*noise(xz*2.7)));
                                vec3 straw=vec3(.37,.33,.18)+stubble*.27;
                                vec3 soil=vec3(.27,.224,.15)+thatch*.29;
                                rgb=mix(rgb,mix(straw,soil,cut),cut*.78);
                            }
                        }
                    }
                    if(highveld) rgb+=mix(vec3(.155,.012,-.093),vec3(-.072,-.025,-.054),wetness);
                    if (forest) {
                        float shadow = smoothstep(-.4,.29,noise(xz*.005 + 31.)+.5*meadow);
                        rgb *= 1.-shadow*.29;
                    }
                }
                if (px < 4.) {
                    float grain = noise(xz*.68) * .028;
                    if (px < .22) grain += noise(xz*9.) * .074 * (1.-smoothstep(.045,.22,px));
                    if (px < .05) grain += noise(xz*37.) * .077 * (1.-smoothstep(.006,.05,px));
                    rgb += grain * (1.-smoothstep(1.,4.,px));
                }
                if(scenery_grid.z>0.) {
                    vec2 paint=scenery(xz);
                    if(paint.y>.0 && paint.x<.25) {
                        float shore=paint.y+.065*noise(xz*.68);
                        vec3 bank=mix(vec3(.39,.47,.30),vec3(.57,.50,.37),smoothstep(.10,.48,shore));
                        rgb=mix(rgb,bank,smoothstep(.02,.25,shore));
                        vec3 pool=vec3(.17,.36,.39);
                        if(!plan && shore>.45) {
                            float facade_y=(INV_VIEW_MATRIX*vec4(VERTEX,1.)).y;
                            pool=water_colour(pool,xz,facade_y,.69,px,
                                normalize(mat3(INV_VIEW_MATRIX)*VIEW),SCREEN_UV);
                        }
                        rgb=mix(rgb,pool,smoothstep(.45,.69,shore));
                    }
                }
                if (!plan) {
                    vec3 eye = normalize(mat3(INV_VIEW_MATRIX) * VIEW);
                    vec3 sun = normalize(light_direction);
                    float distance_m = max(0.,length(VERTEX)-12.-.89*flight_height);
                    float mist = 1.-exp(-distance_m*(highveld ? .00135 : city ? .00155 : forest ? .0034 : .0026));
                    float forward = pow(max(0.,dot(-eye,sun)),7.);
                    vec3 veil = vec3(.697,.704,.772)+vec3(.29,.052,-.128)*forward;
                    if(wetness>0.) {
                        veil=mix(veil,vec3(.56,.64,.71),min(1.,wetness*2.));
                        mist=1.-(1.-mist)*exp(-distance_m*wetness*.003);
                    }
                    if(highveld) veil=mix(veil,vec3(.46,.59,.70),.55);
                    if(darkness>0.) {
                        veil+=vec3(.33,.05,-.13)*forward*(1.-abs(2.*darkness-1.));
                        vec3 surface=rgb;
                        rgb*=mix(vec3(1.),vec3(.26,.35,.53),darkness);
                        if(darkness>.32) {
                            float pool=texture(flood_map,(xz-flood_bounds.xy)*flood_bounds.zw).r;
                            pool*=smoothstep(.32,.5,darkness);
                            vec3 diffuse=min(surface,vec3(.52))*(1.-.32*wetness);
                            rgb+=pool*darkness*vec3(.93,.97,1.)*(.08+diffuse*.92);
                        }
                        veil*=mix(vec3(1.),vec3(.14,.20,.31),darkness);
                    }
                    rgb = mix(rgb,veil,mist);
                }
                vec3 tint = OUTPUT_IS_SRGB ? rgb : pow(max(rgb, vec3(0.0)), vec3(2.2));
                ALBEDO = plan ? vec3(0.) : tint;
                EMISSION = plan ? tint : vec3(0.);
            }
            void light() {
                if (LIGHT_IS_DIRECTIONAL) {
                    vec3 light=mix(vec3(.39,.48,.62),vec3(1.16,1.035,.85),ATTENUATION);
                    if(detailed_light) {
                        vec3 fill=vec3(.51,.61,.77);
                        vec3 sunlight=vec3(1.15,1.035,.88);
                        light=mix(fill,sunlight,ATTENUATION);
                    }
                    DIFFUSE_LIGHT += mix(light,vec3(.73,.83,.94),wetness*.88);
                }
            }
            """);
        _woodlandPaint.Shader = RaceCar.SharedShader(this, "_tracklab_woodland", """
            shader_type spatial;
            render_mode ambient_light_disabled, cull_disabled, fog_disabled;
            varying vec2 xz;
            uniform bool forest;
            uniform bool city;
            uniform bool highveld;
            uniform float flight_height = 0.;
            uniform float darkness;
            uniform sampler2D flood_map : hint_default_black, filter_linear, repeat_disable;
            uniform vec4 flood_bounds;
            uniform vec3 light_direction = vec3(-.62,.221,-.78);
            uniform bool detailed_light;
            uniform float wetness;

            void vertex() {
                xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
            }
            void fragment() {
                vec3 rgb = COLOR.rgb;
                bool plan = PROJECTION_MATRIX[3][3] > .5;
                if (UV.x > 6.5) {
                    rgb = mix(rgb, vec3(.33,.48,.29),.40);
                }
                if (!plan) {
                    vec3 eye = normalize(mat3(INV_VIEW_MATRIX) * VIEW);
                    vec3 sun = normalize(light_direction);
                    float distance_m = max(0.,length(VERTEX)-12.-.89*flight_height);
                    float mist = 1.-exp(-distance_m*(highveld ? .00135 : city ? .00155 : forest ? .0034 : .0026));
                    float forward = pow(max(0.,dot(-eye,sun)),7.);
                    vec3 veil = vec3(.697,.704,.772)+vec3(.29,.052,-.128)*forward;
                    if(wetness>0.) {
                        veil=mix(veil,vec3(.56,.64,.71),min(1.,wetness*2.));
                        mist=1.-(1.-mist)*exp(-distance_m*wetness*.003);
                    }
                    if(highveld) veil=mix(veil,vec3(.46,.59,.70),.55);
                    if(darkness>0.) {
                        veil+=vec3(.33,.05,-.13)*forward*(1.-abs(2.*darkness-1.));
                        vec3 surface=rgb;
                        rgb*=mix(vec3(1.),vec3(.26,.35,.53),darkness);
                        if(darkness>.32) {
                            float pool=texture(flood_map,(xz-flood_bounds.xy)*flood_bounds.zw).r;
                            pool*=smoothstep(.32,.5,darkness);
                            vec3 diffuse=min(surface,vec3(.52))*(1.-.32*wetness);
                            rgb+=pool*darkness*vec3(.93,.97,1.)*(.08+diffuse*.92);
                        }
                        veil*=mix(vec3(1.),vec3(.14,.20,.31),darkness);
                    }
                    rgb = mix(rgb,veil,mist);
                }
                vec3 tint = OUTPUT_IS_SRGB ? rgb : pow(max(rgb, vec3(0.0)), vec3(2.2));
                ALBEDO = plan ? vec3(0.) : tint;
                EMISSION = plan ? tint : vec3(0.);
            }
            void light() {
                if (LIGHT_IS_DIRECTIONAL) {
                    vec3 light=mix(vec3(.39,.48,.62),vec3(1.16,1.035,.85),ATTENUATION);
                    if(detailed_light) {
                        vec3 fill=vec3(.51,.61,.77);
                        vec3 sunlight=vec3(1.15,1.035,.88);
                        light=mix(fill,sunlight,ATTENUATION);
                    }
                    DIFFUSE_LIGHT += mix(light,vec3(.73,.83,.94),wetness*.88);
                }
            }
            """);
        _terrain.Attach(this,_lawnPaint);
        var grassTex = Imports.Grass ??= GD.Load<Texture2D>("res://Assets/Paving/sparse_grass.jpg");
        var surfaceAtlas = Imports.Surfaces ??= GD.Load<Texture2D>("res://Assets/Paving/surface_atlas.jpg");
        _finish.SetShaderParameter("aggregate_map",Imports.Aggregate??=GD.Load<Texture2D>("res://Assets/Paving/worn_asphalt.jpg"));
        _finish.SetShaderParameter("slab_map",Imports.Slabs??=GD.Load<Texture2D>("res://Assets/Paving/dirty_concrete.jpg"));
        _finish.SetShaderParameter("fracture_map",Imports.Cracks??=GD.Load<Texture2D>("res://Assets/Paving/cracked_concrete.jpg"));
        _finish.SetShaderParameter("verge_map",grassTex);
        _finish.SetShaderParameter("surface_atlas",surfaceAtlas);
        _finish.SetShaderParameter("surface_detail",!_economy);
        _lawnPaint.SetShaderParameter("verge_map",grassTex);
        _lawnPaint.SetShaderParameter("surface_atlas",surfaceAtlas);
        _lawnPaint.SetShaderParameter("surface_detail",!_economy);
        _surface.MaterialOverride = _finish;
        _finish.SetShaderParameter("crowd_level",_crowdLevel);
        _surface.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddChild(_surface);
        CreateTrees();
    }

    public void Rebuild(Circuit c, Layout layout, bool fast = false)
    {
        foreach(var _ in RebuildPhases(c,layout,fast,false)) {}
    }

    // Interactive edits still run to completion. The isolated library camera
    // can spread the same work across frames without exposing partial meshes.
    internal System.Collections.Generic.IEnumerable<byte> RebuildPhases(Circuit c, Layout layout, bool fast, bool postcard)
    {
        if(postcard) AerialHaze(0);
        // The pad's virtual loop locates the car but has no painted road,
        // lane-based wear or lighting towers.
        bool testGround=Lommel.IsTestGround(c);
        _roadLength=testGround?0:layout.Length;
        _wearRoad=layout.Road;
        _finish.SetShaderParameter("dirt_course",c.DirtCourse);
        _finish.SetShaderParameter("pavement",new Vector3(c.Width*.5f,RoadPaving.SlabLength,RoadPaving.Pattern(c)));
        float dressing = (float)RoadPaving.Dressing(c);
        _finish.SetShaderParameter("dressing",dressing);
        _lawnPaint.SetShaderParameter("dressing",dressing);
        _finish.SetShaderParameter(_forestParam,c.Forest);
        _lawnPaint.SetShaderParameter(_forestParam,c.Forest);
        _woodlandPaint.SetShaderParameter(_forestParam,c.Forest);
        bool airfield = c.VenueId == Heathrow.Id;
        bool city = c.VenueId == Antwerp.Id;
        _finish.SetShaderParameter("city",city);
        _lawnPaint.SetShaderParameter("city",city);
        _woodlandPaint.SetShaderParameter("city",city);
        _venue=Architecture(c);
        _daytona=c.VenueId==Daytona.Id;
        _finish.SetShaderParameter("airfield",airfield);
        SetVenueSky(c.VenueId,airfield || city || Geometry.IsZolder(c) ||
            c.VenueId is Snetterton.Id or BrandsHatch.Id or Donington.Id or Kyalami.Id or Fiorano.Id or Monza.Id or Lommel.Id);
        SetTimeOfDay(TrackTime.Day);
        ResetFloodlights(postcard || testGround?null:layout,c.Width*.5f);
        SyncFloodlights();
        bool highveld = c.VenueId == Kyalami.Id;
        PrepareHighveld(highveld);
        _lawnPaint.SetShaderParameter("highveld",highveld);
        _woodlandPaint.SetShaderParameter("highveld",highveld);
        SetKerbPaint(c.KerbStripe,c.KerbBand,c.KerbAccent,c.Pattern,c.KerbEmblem,c.KerbMark);
        _air.FogDepthEnd = _highveld ? 1500 : c.Forest ? 680 : 820;
        _coarse = fast && layout.Road.Length > 3000;
        _clearance.Build(layout,c.Width*.5f,c.Forest,city);
        if(postcard) yield return 1;
        _terrain.Build(c,layout,fast,_clearance);
        if(postcard) yield return 2;
        int quads = _coarse ? 2 : c.Forest ? 9 : 7;
        _batch.Reserve(layout.Road.Length * quads + layout.Pit.Length * 5 + (city?27000:256));
        _batch.Align(default);
        StopMirror();
        SyncMirror();
        _waterSites.Clear();
        ClearFabric();
        BayInverses.Clear();
        if(!testGround) DrawRoad(c, layout);
        ClosedRoadSpans=ClosureMarks=0;
        if(c.VenueId==Snetterton.Id) DrawClosedRoads();
        if(postcard) yield return 3;
        BuildDecorations(c,layout,fast && !postcard);
        ApplyDecorations(_lawnPaint);
        MainStands.Clear();
        _seats.Clear();
        DrawProps(c,layout);
        FlyoverSite=null;
        DrawFacilities(c, layout);
        _closedLanes.Clear();
        if(c.VenueId is Indianapolis.Id or Daytona.Id or BrandsHatch.Id or Donington.Id && layout.Road.Length>1)
            DrawInactiveLinks(c);
        if(c.VenueId==Kyalami.Id) DrawHighveld(layout,fast && !postcard);
        DrawVenueBanners(c,layout);
        // The landmark fills the library shot. Keep its full detail even
        // when distant terrain and road geometry use the interactive LOD.
        bool lowDetail=!postcard && (fast || _economy);
        DrawSpaLandmarks(layout,lowDetail);
        if (c.VenueId==Snetterton.Id) DrawSnetterton(c,lowDetail);
        if (c.VenueId is BrandsHatch.Id or Donington.Id && layout.Road.Length>2)
            DrawBritishCircuit(c,lowDetail);
        DrawZolderLandmarks(c,layout,lowDetail);
        DrawFictionalLandmarks(lowDetail);
        DrawLakeTown(c);
        DrawSuzuka(c,layout,lowDetail);
        if(c.VenueId==Fiorano.Id && layout.Road.Length>2) BuildFiorano();
        if(c.VenueId==Lommel.Id && layout.Road.Length>2) BuildLommel(c,layout,lowDetail);
        if(c.VenueId==Monza.Id && layout.Road.Length>2) BuildMonza(c,layout,lowDetail);
        if(postcard) yield return 4;
        if (airfield) DrawAirfield(fast && !postcard);
        if (city) DrawAntwerp(layout,lowDetail,c.Name=="Antwerp Docks");
        else
        {
            HideAntwerpClock();
            if(_cranes!=null) _cranes.VisibleInstanceCount=0;
        }
        if(FlyoverSite==null)
        {
            foreach(var item in _placed)
            {
                if(item.Kind==PropKind.Tree) continue;
                float height=item.Kind switch {
                    PropKind.Tower=>86,PropKind.Hangar=>28,
                    PropKind.Pond or PropKind.Lake=>2,_=>14
                };
                SetFlyoverSite(item.Kind.ToString(),new(item.X,item.Y),height);
                break;
            }
        }
        if(postcard) yield return 5;
        _builtStands=_seats.Count;
        UploadFabric();
        ParkAircraft();
        if(postcard) yield return 6;
        var old = _surfaceShape;
        _surface.Mesh = _surfaceShape = _batch.Flush();
        FinishFence();
        if(_mirrorMesh!=null) _mirrorMesh.Mesh=_waterSites.Count==0?null:_surfaceShape;
        old?.Dispose();
        if(postcard) yield return 7;
        if (!fast || postcard) SeedTrees(c,layout);
        if(postcard) yield return 8;
        CullTrees(c,layout);
    }

    private static Vector3 At(V p, float y) => new(p.X, y, p.Y);
    private static V Right(V tangent) => new(-tangent.Y, tangent.X);

    private const uint Edge = 0xfaf8eb, Red = 0xf44438, Teal = 0x218b83;

    private void DrawRoad(Circuit c, Layout layout)
    {
        var road = layout.Road;
        if (road.Length < 2) return;
        // Identify the event by its front link, independent of title or knot numbering.
        bool stockCar=c.Speedway==SpeedwayRoute.DaytonaNascar2021;
        // Regional aggregate tones. An explicit overall finish uses a neutral base.
        uint roadTint=c.Paving!=RoadFinish.Auto ? 0x32383du : c.VenueId switch
        {
            Monza.Id => 0x353838u, Lommel.Id => 0x353b3fu, Heathrow.Id => 0x363938u,
            Kyalami.Id => 0x403d3bu, Fiorano.Id => 0x393c40u, Snetterton.Id => 0x393b3cu,
            Indianapolis.Id => 0x383c41u, Daytona.Id => 0x46484bu,
            Kestrel.Id => 0x333632u, Antwerp.Id => 0x373a3cu, Suzuka.Id => 0x343a42u,
            _ => (c.VenueName??c.Name) switch
            {
                "Circuit Zolder" => 0x333635u, "Briarfall Park" => 0x323735u, "Eifel GP" => 0x303536u,
                "Silver Basin" => 0x414347u, "Highbank Oval" => 0x3c4041u, "Meadow Club" => 0x393933u,
                "Porto Mare" => 0x403f3bu, _ => 0x32383du
            }
        };
        float half = c.Width * .5f;
        var pit = layout.Pit;
        bool hasPit = pit.Length > 1;
        V pitOrigin = hasPit ? pit[0].Position : default;
        V axis = hasPit ? V.Normalize(pit[^1].Position - pitOrigin) : V.UnitX;
        bool custom=layout.PitEntryDistance.HasValue;
        _pitAxis = custom ? default : axis;
        V offset = Right(axis) * layout.PitSide;
        float openAt = float.PositiveInfinity, closeAt = float.NegativeInfinity;
        float mergeAt = 0, returnAt = 0;
        for (int i = 0; i + 1 < pit.Length; ++i)
        {
            var a = pit[i];
            var b = pit[i + 1];
            float away = V.Dot(a.Position - pitOrigin, offset);
            float along = V.Dot(a.Position - pitOrigin, axis);
            if (away >= half - 5)
            {
                openAt = Math.Min(openAt, along);
                closeAt = Math.Max(closeAt, along);
            }
            if (away <= half + 4)
            {
                if (i < pit.Length / 2) mergeAt = along;
                else if (returnAt == 0) returnAt = along;
            }
            Ribbon(a,b,-5,5,-.17f,0x787c77,1,true);
            Ribbon(a,b,-4,4,-.14f,0x4c5156,1,true);
            for (int side = -1; side <= 1; side += 2)
                Ribbon(a,b,side*3.55f,side*3.92f,-.1f,Edge,pit:true);
            if ((custom ? Math.Min(a.Distance,pit[^1].Distance-a.Distance)>Math.Min(95,pit[^1].Distance*.3f) : away > half + 4) && (int)(a.Distance / 5) % 2 == 0)
                Ribbon(a,b,-.14f,.14f,-.1f,0xe3cd73,pit:true);
        }
        if (hasPit)
        {
            var bay=PitBay.For(layout);
            var centre=SampleAt(pit,bay.Distance);
            _batch.Align(centre,pit);
            // Custom pits without room for a building still need an apron.
            if(bay.Offset>0)
                _batch.Flat(centre.Position+Right(bay.Forward)*layout.PitSide*(bay.Offset*.5f+2.9f),bay.Forward,
                    Math.Max(16,bay.Reach*1.52f),bay.Offset+.6f,-.175f,0x939b95,1);
            DrawPitBox(centre with {Position=bay.Position,Tangent=bay.Forward});
        }

        for (int i = 0; i + 1 < road.Length;)
        {
            var a = road[i];
            half=a.Width*.5f;
            float? pitOffset=custom && hasPit ? Geometry.PitOffset(layout,a.Distance) : null;
            float along = V.Dot(a.Position - pitOrigin, axis);
            bool nearMerge = custom ? pitOffset.HasValue : hasPit && Math.Abs(V.Dot(a.Position-pitOrigin,offset)) < 1f
                && along >= openAt-25 && along <= closeAt+25
                && (along < mergeAt+25 || along > returnAt-25);
            int j = i+1;
            // A straight only needs a single strip. In a long-circuit drag preview, also
            // combine shallow arcs while preserving exact starts and ends of kerbs.
            if (!nearMerge)
                while (j+1 < road.Length && j-i < 12 && road[j].Segment == a.Segment
                    && road[j].Width==a.Width && road[j+1].Width==a.Width
                    && road[j].Banking==a.Banking && road[j+1].Banking==a.Banking
                    && road[j].EdgeInset==a.EdgeInset && road[j+1].EdgeInset==a.EdgeInset
                    && RoadPaving.Base(c,road[j])==RoadPaving.Base(c,a)
                    && !a.OnBridge && !road[j].OnBridge && !road[j+1].OnBridge
                    && Math.Abs(road[j+1].Grade-a.Grade)<(_coarse ? .035f : .005f)
                    && road[j].LeftKerb == a.LeftKerb && road[j].RightKerb == a.RightKerb
                    && V.DistanceSquared(road[j+1].Tangent,a.Tangent) < (_coarse ? .007f : 1e-10f))
                    ++j;
            var b = road[j];
            if(a.OnBridge || b.OnBridge) DrawBridgeSpan(a,b,half);
            var knot=(uint)a.Segment<c.Points.Count ? c.Points[a.Segment] : default;
            int finish=(int)RoadPaving.Base(c,a)+6*((int)knot.Paving+6*(int)knot.Strip);
            bool apron=c.VenueId==Monza.Id && c.Paving==RoadFinish.Auto &&
                (a.Banking>2 || b.Banking>2) && (a.Banking<5 || b.Banking<5);
            if(apron) finish=finish-finish%6+(int)RoadFinish.Concrete;
            Ribbon(a,b,-half,half,0,roadTint,4,paving:finish,apron:apron);
            for (int side = -1; side <= 1; side += 2)
            {
                bool nearPit = hasPit && side == layout.PitSide && Math.Abs(V.Dot(a.Position-pitOrigin,offset)) < 1f
                    && along >= openAt && along <= closeAt;
                bool merge = custom ? side==layout.PitSide && pitOffset is {} lane && Math.Abs(lane)<=half+5
                    : nearPit && (along < mergeAt || along > returnAt);
                bool kerb = side == -1 ? a.LeftKerb : a.RightKerb;
                if (!merge || (i % 3 == 0))
                {
                    if(_daytona && side<0 && DaytonaOval(a,b))
                    {
                        // Keep both yellow stripes inside the same painted contact band.
                        Ribbon(a,b,-half+SurfaceMap.WhiteLineInner,-half+.46f,.045f,Daytona.Yellow,inset:side);
                        Ribbon(a,b,-half+.30f,-half+SurfaceMap.WhiteLineOuter,.045f,Daytona.Yellow,inset:side);
                    }
                    else Ribbon(a,b,side*(half-SurfaceMap.WhiteLineInner),side*(half-SurfaceMap.WhiteLineOuter),.045f,Edge,inset:side);
                }
                if (merge) continue;
                Ribbon(a,b,side*half,side*(half+1.5f),-.04f,0x93988a,1);
                if (kerb)
                {
                    if(_daytona && !a.OnBridge && !b.OnBridge)
                    {
                        DaytonaKerb(a,b,side,half,stockCar);
                        continue;
                    }
                    Ribbon(a,b,side*half,side*(half+2.25f),.085f,Edge,3,inset:side);
                    // The Norfolk combination kerbs at Nelson and Murrays
                    // have a paved apron. Keep its limits identical to the
                    // contact map, including the final white edge paint.
                    if(c.VenueId==Kyalami.Id)
                        KyalamiApron(a,b,i,j,side,half);
                    else if(_venue.Sign=="SPA" && RaidillonApron(a,b,side,half))
                        continue;
                    else if(c.VenueId==Snetterton.Id)
                    {
                        bool paved=V.DistanceSquared(a.Position,Snetterton.Point(777,419))<85*85 ||
                            V.DistanceSquared(a.Position,Snetterton.Point(711,604))<85*85;
                        Ribbon(a,b,side*(half+2.25f),side*(half+4.27f),-.035f,paved?0x595c5eu:0x28845eu,1);
                        Ribbon(a,b,side*(half+4.27f),side*(half+4.4f),-.035f,Edge,1);
                    }
                    else Ribbon(a,b,side*(half+2.25f),side*(half+
                        (a.OnBridge || b.OnBridge?Geometry.BridgeShoulder:4.4f)),-.035f,Teal,1,inset:side);
                    if(!nearMerge && !_clearance.Street && !a.OnBridge && !b.OnBridge &&
                        a.EdgeInset==0 && b.EdgeInset==0 && !(side<0?b.LeftKerb:b.RightKerb))
                        KerbOutlet(a,b,side);
                }
            }
            i = j;
        }
        if (!c.Closed) return;
        DrawGrid(layout,c.VenueId==Indianapolis.Id);
    }

    // Fit a short repair and drain to the end of the actual kerb, including
    // on a hand-drawn taper. Keep the grate entirely on the paved apron.
    void KerbOutlet(Sample a,Sample b,int side)
    {
        float length=b.Distance-a.Distance;
        if(length<.7f) return;
        Vector3 EdgePoint(Sample s,float across,float height)
        {
            float d=side*(s.Width*.5f+across);
            return At(s.Position+Right(s.Tangent)*d,EdgeHeight(s,d)+height);
        }
        Vector3 P(float back,float across,float height)=>
            EdgePoint(b,across,height).Lerp(EdgePoint(a,across,height),back/length);
        void Patch(float back,float front,float left,float right,float height,uint tint)=>
            _batch.Quad(P(back,left,height),P(back,right,height),P(front,right,height),P(front,left,height),tint,1);
        float reach=Math.Min(1.35f,length);
        Patch(reach,0,3.10f,4.14f,-.012f,0x444540);
        Patch(reach*.92f,.05f,3.17f,4.07f,.002f,0x948f82);
        if(ReducedTrackside) return;
        for(int i=1;i<=4;i++)
            Patch(reach*(.2f*i+.05f),reach*(.2f*i-.05f),3.29f,3.95f,.016f,0x323837);
        _batch.Quad(P(reach*.81f,2.13f,.10f),P(reach*.63f,2.25f,.10f),
            P(0,2.25f,.10f),P(0,1.98f,.10f),0xb5ab96,1);
    }

    // The oval apron has a double yellow boundary. Keep the white edge through
    // the infield and both diversions, including their flat entry transitions.
    static bool DaytonaOval(Sample a,Sample b)
    {
        if(a.LeftKerb || a.RightKerb) return false;
        var p=(a.Position+b.Position)*.5f;
        return a.Banking<0 || b.Banking<0 || Math.Abs(p.X)>735 || p.Y< -397 ||
            p.Y>437-.404f*Math.Abs(p.X) || p.X>620 && p.Y>0;
    }

    void DaytonaKerb(Sample a,Sample b,int side,float half,bool stockCar)
    {
        // The blue/yellow Le Mans paint and pale paving belong to the modern
        // backstretch only. The 2021 event used yellow strips in both chicanes.
        var p=(a.Position+b.Position)*.5f;
        bool back=p.Y< -320 && p.X is >-405 and <-80;
        bool modern=back && !stockCar;
        Ribbon(a,b,side*half,side*(half+2.25f),.085f,modern?Daytona.Blue:Daytona.Yellow,3,inset:side);
        if(!modern)
        {
            bool strip=stockCar && (back && p.X< -220 || p.X is >-540 and <-330 && p.Y>200);
            Ribbon(a,b,side*(half+2.25f),side*(half+4.4f),-.035f,strip?0x434547u:0x888781u,1,inset:side);
            return;
        }

        // Yellow triangular apron markings stop at the existing paved shoulder.
        // Follow both road widths so the inner seam never shifts on approach.
        float Offset(Sample s,float d)=>side*(s.Width*.5f-s.EdgeInset+d);
        float Tip(Sample s)=>4.4f-1.96f*Math.Max(0,1-Math.Abs(MathF.IEEERemainder(s.Distance,10))/3);
        float ta=Tip(a),tb=Tip(b);
        Strip(a,b,Offset(a,2.25f),Offset(b,2.25f),Offset(a,ta),Offset(b,tb),-.035f,0xeee8d8,1);
        if(ta<4.4f || tb<4.4f)
            Strip(a,b,Offset(a,ta),Offset(b,tb),Offset(a,4.4f),Offset(b,4.4f),-.035f,Daytona.Yellow,1);
    }

    // Sample both edges of the deck so a banked crossover has no gaps
    // between the road, its shoulders and the steel parapets. Keep the
    // opening column-free, including for oblique player-built spans.
    void DrawBridgeSpan(Sample a,Sample b,float half)
    {
        float reach=half+Geometry.BridgeShoulder+.24f;
        float delta=(b.Width-a.Width)*.5f;
        const float slab=.56f;
        static Vector3 Point(Sample s,float d,float depth)=>
            At(s.Position+Right(s.Tangent)*d,EdgeHeight(s,d)-depth);
        Ribbon(a,b,-reach,reach,-.09f,0x63696c,1);
        Ribbon(a,b,reach,-reach,-slab,0x42494e);
        foreach(int sign in new[]{-1,1})
        {
            float edge=sign*reach;
            void Web(float d,float from,float to,uint colour,float fraction=1)
            {
                float e=d+sign*delta*fraction;
                _batch.Quad(Point(a,d,from),Point(a,d,to),Point(b,e,to),Point(b,e,from),colour);
            }
            bool crossing=_venue.Sign=="SUZUKA";
            Web(edge,.09f,.32f,crossing?WheelWhite:0xc3c7c7u);
            Web(edge,.32f,slab,crossing?WheelRed:0x678083u);
            Web(edge+.01f*sign,.47f,slab,0x99a9aa);
            // Carry the park colours into the figure-eight crossing. Mount
            // the service duct under the outside girder, above its flange.
            if(crossing && !ReducedTrackside)
            {
                float duct=edge*.96f;
                Web(duct,slab,.86f,0x404b57,.96f);
                Web(duct-.18f*sign,slab,.86f,0x7d878e,.96f);
                Ribbon(a,b,duct,duct-.18f*sign,-.86f,0xa6afa8,edgeWeight:.96f);
            }
            // Continuous steel girders follow the crown and banking of the
            // deck. Keep the space underneath free of freestanding columns.
            void Girder(float fraction)
            {
                float centre=edge*fraction;
                Web(centre+.08f,slab,1.12f,0x344953,fraction);
                Web(centre-.08f,slab,1.12f,0x405b63,fraction);
                Ribbon(a,b,centre+.30f,centre-.30f,-1.16f,0x738a8d,edgeWeight:fraction);
                Web(centre+.30f,1.07f,1.16f,0x96a6a4,fraction);
                Web(centre-.30f,1.07f,1.16f,0x96a6a4,fraction);
            }
            Girder(.88f);
            Girder(.20f);
            if(!_coarse && !_economy) Girder(.54f);
        }
        bool support=a.OnBridge!=b.OnBridge;
        if(support || (int)(a.Distance/5)!=(int)(b.Distance/5))
        {
            var centre=support && a.OnBridge?b:a;
            Vector3 axis=At(centre.Tangent,centre.Grade);
            float span=(centre.Width*.5f+Geometry.BridgeShoulder+.24f)*.96f,thick=support?.57f:.13f,depth=support?1.32f:1.04f;
            var l=Point(centre,-span,depth);
            var r=Point(centre,span,depth);
            var lift=Vector3.Up*(depth-slab);
            var arm=axis*thick;
            uint paint=support?0xa9a89fu:0x516a70u;
            _batch.Quad(l-arm,l-arm+lift,r-arm+lift,r-arm,paint);
            _batch.Quad(r+arm,r+arm+lift,l+arm+lift,l+arm,paint);
            _batch.Quad(l-arm,r-arm,r+arm,l+arm,0x344750);
            if(!_economy)
            {
                // High-contrast bearing blocks and fascia stiffeners.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var q=Point(centre,sign*(centre.Width*.5f+Geometry.BridgeShoulder+.26f),slab);
                    var h=Vector3.Up*(slab-.1f);
                    _batch.Quad(q-arm,q+arm,q+arm+h,q-arm+h,support?0xe1b855u:0xbfc6bf);
                }
            }
        }
        if(a.OnBridge==b.OnBridge) return;
        var end=a.OnBridge?b:a;
        reach=end.Width*.5f+Geometry.BridgeShoulder+.24f;
        var left=Point(end,-reach,slab);
        var right=Point(end,reach,slab);
        var baseLeft=left with {Y=Math.Min(left.Y,_terrain.HeightAt(end.Position-Right(end.Tangent)*reach)-1)};
        var baseRight=right with {Y=Math.Min(right.Y,_terrain.HeightAt(end.Position+Right(end.Tangent)*reach)-1)};
        _batch.Quad(left,right,baseRight,baseLeft,0x747979);
    }

    private void DrawPitBox(Sample center)
    {
        _batch.Align(center);
        var p = center.Position;
        var f = center.Tangent;
        var r = Right(f);
        const uint yellow = 0xffdb4d;
        _batch.Flat(p,f,14,5.2f,-.095f,0x23665f,1);
        for (int side=-1; side<=1; side+=2)
        {
            _batch.Flat(p+r*side*2.52f,f,14,.18f,-.075f,yellow);
            _batch.Flat(p+f*side*6.92f,f,.18f,5.2f,-.075f,yellow);
            _batch.Flat(p+r*side*1.94f,f,.26f,1.08f,-.055f,Edge);
            for (int i=0; i<2; ++i)
            {
                var arrow = V.Normalize(f+r*side);
                _batch.Flat(p-f*(8.4f+2*i)-arrow*1.05f,arrow,2.1f,.32f,-.08f,yellow);
            }
        }
        _batch.Flat(p+f*3.35f,f,.26f,4.4f,-.055f,Edge);
        _batch.Flat(p+f*2.7f,f,1.3f,.26f,-.055f,Edge);
    }

    internal static float BankGrade(Sample sample)=>sample.Banking==0?0:-MathF.Tan(Mathf.DegToRad(sample.Banking));
    static float EdgeHeight(Sample sample,float offset)=>sample.Height+BankGrade(sample)*offset;

    private void Ribbon(Sample a, Sample b, float from, float to, float y, uint color, float texture = 0, bool pit=false,
        int paving=0,int inset=0,bool apron=false,float edgeWeight=1)
    {
        V r = Right(a.Tangent), s = Right(b.Tangent);
        float ay=a.Height+y, by=b.Height+y;
        // The ramps turn across the grade of the main straight. Retain its longitudinal
        // slope at both edges so the pit surface joins the road without a step.
        float da=pit && _pitAxis!=default ? a.Grade*V.Dot(r,_pitAxis)/Math.Max(.1f,V.Dot(a.Tangent,_pitAxis)) : BankGrade(a);
        float db=pit && _pitAxis!=default ? b.Grade*V.Dot(s,_pitAxis)/Math.Max(.1f,V.Dot(b.Tangent,_pitAxis)) : BankGrade(b);
        float shade=Math.Clamp(1+a.Grade*(a.Tangent.X*.51f+a.Tangent.Y*.42f),.7f,1.3f);
        float af=from-inset*a.EdgeInset,at=to-inset*a.EdgeInset;
        float taper=pit?0:(b.Width-a.Width)*.5f*edgeWeight;
        float bf=from-inset*b.EdgeInset+Math.Sign(from)*taper,bt=to-inset*b.EdgeInset+Math.Sign(to)*taper;
        static float Blend(Sample point)=>.6f+.4f*Math.Clamp((point.Banking-2)/3,0,1);
        // One diagonal across a changing bank lifts the centre away from the contact
        // surface. Limit twist per half-strip to 4 cm, keeping the centre on a seam.
        int strips=1;
        if(texture==4 && da!=db)
            strips=2*Math.Clamp((int)MathF.Ceiling(Math.Abs(da-db)*Math.Max(a.Width,b.Width)/.08f),1,6);
        float left=af,farLeft=bf,u=-1;
        for(int i=1;i<=strips;i++)
        {
            float t=(float)i/strips;
            float right=i==strips?at:af+(at-af)*t;
            float farRight=i==strips?bt:bf+(bt-bf)*t;
            float v=2*t-1;
            _batch.Quad(At(a.Position+r*left,ay+left*da),At(a.Position+r*right,ay+right*da),
                At(b.Position+s*farRight,by+farRight*db),At(b.Position+s*farLeft,by+farLeft*db),color,texture,shade,
                from:a.Distance,to:b.Distance,paving:paving,startMix:apron?Blend(a):1,endMix:apron?Blend(b):1,
                leftU:u,rightU:v);
            left=right;
            farLeft=farRight;
            u=v;
        }
    }

    private static Sample SampleAt(Sample[] road, float distance)
    {
        int lo = 0, hi = road.Length - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (road[mid].Distance <= distance) lo = mid;
            else hi = mid;
        }
        var a = road[lo];
        var b = road[hi];
        float t = Mathf.Clamp((distance - a.Distance) / Math.Max(.001f, b.Distance - a.Distance),0,1);
        return a with { Position = V.Lerp(a.Position,b.Position,t), Tangent = V.Lerp(a.Tangent,b.Tangent,t),
            Height=Mathf.Lerp(a.Height,b.Height,t), Grade=Mathf.Lerp(a.Grade,b.Grade,t), Banking=Mathf.Lerp(a.Banking,b.Banking,t), Width=Mathf.Lerp(a.Width,b.Width,t), Distance=distance };
    }

    private void DrawGrid(Layout layout,bool bricks)
    {
        var start = SampleAt(layout.Road,layout.StartDistance);
        _batch.Align(start);
        var right = Right(start.Tangent);
        if(bricks)
        {
            // One yard across the timing line, with staggered joints. Use the existing
            // static paint batch so the stripe inherits the actual grade and crossfall.
            const float yard=.9144f, rowDepth=yard/9;
            ReadOnlySpan<uint> clay=[0x9a513c,0x854431,0xb36a4c,0x954a34,0xa65f48,0xb26a52];
            float half=start.Width*.5f;
            _batch.Flat(start.Position,start.Tangent,yard,start.Width,.073f,0x604e47,1);
            for(int row=0;row<9;row++)
            for(int col=0;;col++)
            {
                float x=(col-(row%2)*.5f)*.21f-half;
                if(x>=half) break;
                float lo=Math.Max(-half,x),hi=Math.Min(half,x+.21f);
                if(hi-lo<.012f) continue;
                var p=start.Position+start.Tangent*((row-4)*rowDepth)+right*((lo+hi)*.5f);
                // A mottled bed of clay. Two tyre paths in the racing lane and
                // a softer second pair through the centre dull the exposed faces.
                float centre=(lo+hi)*.5f;
                float pass=Math.Abs(Math.Abs(centre+half*.27f)-.86f);
                float mid=Math.Abs(Math.Abs(centre)-.86f);
                float wear=.39f*Math.Max(0,1-pass/.66f)+.20f*Math.Max(0,1-mid/.53f);
                int seed=(row*37+col*13+col/7)%clay.Length;
                Color raw=new Color((clay[seed]<<8)|255);
                float weather=.09f+.015f*((row*13+col*17+row*col)%11);
                uint tint=raw.Lerp(new Color(0x584e45ffu),weather+wear).ToRgba32()>>8;
                _batch.Flat(p,start.Tangent,rowDepth-.007f,hi-lo-.008f,.08f,tint,1);
            }
        }
        else
        {
            int cols = Math.Max(6,(int)start.Width);
            float tile = start.Width / cols;
            for (int row = 0; row < 3; ++row)
                for (int col = 0; col < cols; ++col)
                    _batch.Flat(start.Position + start.Tangent*tile*(row-1) + right*((col+.5f)*tile - start.Width/2),
                        start.Tangent,tile,tile,.08f,(row + col) % 2 == 0 ? Edge : 0x1d2123);
        }
        for (int i = 0; i < 20; ++i)
        {
            float distance = layout.StartDistance - 10 - 8*i;
            if (distance < 0) distance += layout.Length;
            if (distance < 0 || 12 + 8*i > layout.Length * .4f) break;
            var frame = SampleAt(layout.Road, distance);
            _batch.Align(frame);
            if (V.Dot(frame.Tangent, start.Tangent) < .99f) break;
            var normal = Right(frame.Tangent);
            var p = frame.Position + normal * ((i % 2 == 0 ? 1 : -1) * frame.Width * .21f);
            _batch.Flat(p,frame.Tangent,.38f,3.2f,.07f,Edge);
            for (int side = -1; side <= 1; side += 2)
                _batch.Flat(p - frame.Tangent + normal*side*1.41f,frame.Tangent,2,.38f,.07f,Edge);
        }
    }

    // The array holds its own native references. Release the temporary packed
    // variants after the upload, otherwise each drag step can retain several
    // megabytes of road and terrain data until the next managed collection.
    internal static ArrayMesh UploadMesh(Vector3[] points, Color[] colors, Vector2[] types, int[] indices)
    {
        using Variant vertices = points;
        using Variant tints = colors;
        using Variant uv = types;
        using Variant faces = indices;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Color] = tints;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = faces;
        return TriangleMesh(arrays);
    }

    internal static ArrayMesh TriangleMesh(Godot.Collections.Array arrays)
    {
        // Godot 4.8 creates temporary containers for omitted arguments. Keep
        // their backing stores alive until the native upload returns (#194).
        using var shapes = new Godot.Collections.Array();
        using var lods = new Godot.Collections.Dictionary();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays,new(shapes),lods);
        return mesh;
    }

    /// <summary>Reuse upload buffers while dragging. Index patterns only change on resize.</summary>
    private sealed class Batch
    {
        private Vector3[] _points = [];
        private Color[] _colors = [];
        private Vector2[] _types = [];
        private int[] _indices = [];
        private int _count;
        private Sample _anchor;
        private Sample[]? _profile;

        public void Align(Sample anchor, Sample[]? profile = null)
        {
            _anchor=anchor;
            _profile=profile;
        }

        public Vector3 Aligned(V p,float y)
        {
            float d=V.Dot(p-_anchor.Position,_anchor.Tangent);
            float ground=_profile == null ? _anchor.Height+d*_anchor.Grade
                : SampleAt(_profile,_anchor.Distance+d).Height;
            return At(p,ground+y+BankGrade(_anchor)*V.Dot(p-_anchor.Position,Right(_anchor.Tangent)));
        }

        public int Count => _count;
        int sightVertices;
        public int Revision { get; private set; }
        public ReadOnlySpan<Vector3> SightGeometry => _points.AsSpan(0,sightVertices);

        public void FitProp(int start,TrackProp prop)
        {
            V p=new(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle),r=Right(f);
            var (width,length)=PropPlacement.Size(prop.Kind);
            var (w,l)=PropPlacement.Size(prop);
            for(int i=start;i<_count;i++)
            {
                V offset=new V(_points[i].X,_points[i].Z)-p;
                V transformed=p+r*(V.Dot(offset,r)*w/width)+f*(V.Dot(offset,f)*l/length);
                _points[i]=At(transformed,_points[i].Y);
                _colors[i].A=.25f;
            }
        }

        public void Reserve(int quads)
        {
            if (quads*4 > _points.Length || quads*8 < _points.Length)
                Resize(quads + quads/12);
        }

        private void Resize(int quads)
        {
            int previous = _indices.Length;
            Array.Resize(ref _points,quads*4);
            Array.Resize(ref _types,quads*4);
            Array.Resize(ref _colors,quads*4);
            Array.Resize(ref _indices,quads*6);
            for (int i = previous; i < _indices.Length; i+=6)
            {
                int n = i/6 * 4;
                _indices[i] = n; _indices[i+1] = n+1; _indices[i+2] = n+2;
                _indices[i+3] = n; _indices[i+4] = n+2; _indices[i+5] = n+3;
            }
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint tint,
            float texture = 0, float shade = 1, float from = 0, float to = 0, int paving=0,
            float startMix=1,float endMix=1,float leftU=-1,float rightU=1)
        {
            int n = _count;
            if (n == _points.Length) Resize(n/4 + Math.Max(16,n/32));
            _points[n] = a; _points[n+1] = b; _points[n+2] = c; _points[n+3] = d;
            Color color = new Color((tint << 8) | 255u) * shade;
            color.A = 1;
            _colors[n] = _colors[n+1] = _colors[n+2] = _colors[n+3] = color;
            if (texture == 6 || texture == WallRail) _colors[n].A = _colors[n+3].A = 0;
            if (texture == -2)
            {
                _types[n] = new Vector2(-3,from);
                _types[n+1] = new Vector2(-2,from);
                _types[n+2] = new Vector2(-2,to);
                _types[n+3] = new Vector2(-3,to);
            }
            else if (texture == 4)
            {
                _colors[n].A=_colors[n+1].A=startMix;
                _colors[n+2].A=_colors[n+3].A=endMix;
                // Material IDs end at 7. Pack road distance above that
                // range instead of adding UV2 to every scenery vertex.
                _types[n] = new Vector2(8+from,4*paving+leftU);
                _types[n+1] = new Vector2(8+from,4*paving+rightU);
                _types[n+2] = new Vector2(8+to,4*paving+rightU);
                _types[n+3] = new Vector2(8+to,4*paving+leftU);
            }
            else if(texture==3)
            {
                // Keep the material ID in (2.5, 3.5) and encode the
                // transverse coordinate without another vertex buffer.
                _types[n] = new Vector2(2.75f,from);
                _types[n+1] = new Vector2(3.25f,from);
                _types[n+2] = new Vector2(3.25f,to);
                _types[n+3] = new Vector2(2.75f,to);
            }
            else
            {
                _types[n] = _types[n+1] = new Vector2(texture,from);
                _types[n+2] = _types[n+3] = new Vector2(texture,to);
            }
            _count += 4;
        }

        public void WaterQuad(Vector3 innerA, Vector3 outerA, Vector3 outerB, Vector3 innerB,
            uint innerTint, uint outerTint, float innerFetch, float outerFetch)
        {
            int n = _count;
            if (n == _points.Length) Resize(n/4 + Math.Max(16,n/32));
            _points[n] = innerA; _points[n+1] = outerA; _points[n+2] = outerB; _points[n+3] = innerB;
            Color inner = new((innerTint << 8) | 255u);
            Color outer = new((outerTint << 8) | 255u);
            _colors[n] = _colors[n+3] = inner;
            _colors[n+1] = _colors[n+2] = outer;
            _types[n] = _types[n+3] = new Vector2(-5, innerFetch);
            _types[n+1] = _types[n+2] = new Vector2(-5, outerFetch);
            _count += 4;
        }

        public void Flat(V p, V tangent, float length, float width, float y, uint tint, float texture = 0,float exposure=0)
        {
            if (_profile != null && length>12)
            {
                int count=(int)MathF.Ceiling(length/12);
                float step=length/count;
                for(int i=0;i<count;++i)
                    Flat(p+tangent*((i+.5f)*step-length/2),tangent,step,width,y,tint,texture,exposure);
                return;
            }
            var f = tangent * length * .5f;
            var r = Right(tangent) * width * .5f;
            Quad(Aligned(p-f-r,y),Aligned(p-f+r,y),Aligned(p+f+r,y),Aligned(p+f-r,y),tint,texture,from:exposure,to:exposure);
        }

        public ArrayMesh? Flush()
        {
            Revision++;
            sightVertices=_count;
            if (_count == 0) return null;
            if (_count < 512 && _count*2 < _points.Length) Resize(_count/4);
            // Pad unused capacity with zero-area faces, avoiding large arrays per input event.
            Array.Fill(_points,_points[0],_count,_points.Length-_count);
            var mesh = UploadMesh(_points,_colors,_types,_indices);
            _count = 0;
            return mesh;
        }
    }
}

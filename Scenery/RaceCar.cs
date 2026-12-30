using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace TrackLab;

/// <summary>Original race vehicles in metres. The contact plane is y=0, forward is -Z.</summary>
public partial class RaceCar : Node3D
{
    private const uint Red = 0xff3226, Wine = 0xb3161d, White = 0xfff8ec, Black = 0x141921;
    private const uint Carbon = 0x2c303a, Alloy = 0xbac8cb, Gold = 0xffbc2c, Ink = 0x18202b;
    internal Aabb LeftReflector { get; private set; }
    private const uint Glass = 0x183a50, Rubber = 0x17181c, Brake = 0xc6110c, Light = 0xe9fcff;
    private const uint HelmetCoat=0xfff0f5, HelmetBand=0xfff0f6, HelmetTrim=0xfff0f7;
    private const uint Secondary = 0xfff0f1, Detail = 0xfff0f2;
    private const uint TyreInk = 0xfff0f3, Tread = 0xfff0f4;
    private readonly List<MeshInstance3D> _wheels = new();
    private readonly ShaderMaterial _paint = new();
    private float _radius, _spin;
    internal float RecordedRoll=>_spin;
    internal void ReplayRoll(float radians,float steering,float speed,bool braking)
    {
        _spin=radians;
        if(speed<0) Animate(0,steering*.39f,braking); // Legacy clips used a fixed front rack.
        else DriveWheels(0,steering,speed,braking);
    }
    private ArrayMesh? _rotor;
    private bool _braking;
    private Color _primary = new("ff3226"), _secondary = new("fff9e8"), _detail = new("ffbf16");
    private int _pattern;
    private CarClass _model;
    private int _variant = -1;

    // Intersect the retained shell between the axles, never a detachable panel
    // or wheel. Crush and repair replace this mesh; stance can change every frame.
    private ulong _liftMesh;
    private Vector3[]? _liftEyes;
    internal void LiftEyes(Span<Vector3> eyes)
    {
        ulong id=_currentBody.GetInstanceId();
        if(_liftEyes==null || id!=_liftMesh)
        {
            _liftMesh=id;
            _liftEyes??=new Vector3[4];
            var faces=_currentBody.GetFaces();
            float height=_model switch {
                // Aim 5 mm above the tubular rails' longitudinal mesh seam.
                CarClass.MonsterTruck=>1.06f, CarClass.StadiumTruck=>.545f,
                CarClass.Truck=>.49f, _=>.34f
            };
            float width=Vehicle.For(_model).HalfWidth;
            for(int i=0;i<4;i++)
            {
                float side=i%2==0?-1:1;
                var target=new Vector3(side*width,height,i<2?-.68f:.68f);
                float edge=0;
                for(int j=0;j<faces.Length;j+=3)
                {
                    var a=faces[j]; var b=faces[j+1]; var c=faces[j+2];
                    var ab=b-a; var ac=c-a;
                    var normal=ab.Cross(ac);
                    if(Math.Abs(normal.X)<1e-8f) continue;
                    var p=target-a;
                    float u=(p.Y*ac.Z-p.Z*ac.Y)/normal.X, v=(ab.Y*p.Z-ab.Z*p.Y)/normal.X;
                    if(u<0 || v<0 || u+v>1) continue;
                    var hit=a+ab*u+ac*v;
                    if(side*hit.X<=edge) continue;
                    edge=side*hit.X;
                    _liftEyes[i]=hit;
                }
                // A hole can leave just the rim of the torn mesh. Seat the
                // clamp inside a surviving face rather than on a single tip.
                if(edge>0) continue;
                float nearest=float.MaxValue;
                for(int j=0;j<faces.Length;j+=3)
                {
                    var a=faces[j]; var b=faces[j+1]; var c=faces[j+2];
                    if(Math.Abs((b-a).Cross(c-a).X)<1e-8f) continue;
                    var center=(a+b+c)/3;
                    foreach(var vertex in faces.AsSpan(j,3))
                    {
                        var seat=vertex.Lerp(center,.1f);
                        float distance=seat.DistanceSquaredTo(target);
                        if(distance>=nearest) continue;
                        nearest=distance;
                        _liftEyes[i]=seat;
                    }
                }
            }
        }
        var stance=_chassis.Transform;
        for(int i=0;i<4;i++) eyes[i]=stance*_liftEyes[i];
    }

    // Keep compiled programs alive between the film, garage and race, even
    // when no cars are present. The scene tree releases the resource refs
    // on shutdown. Each car keeps its own materials and uniform values.
    private Shader SharedShader(StringName key, string code) => SharedShader(this,key,code);
    internal static Shader SharedShader(Node owner,StringName key,string code)
    {
        var tree = owner.IsInsideTree() ? owner.GetTree() : null;
        if (tree != null && tree.HasMeta(key))
        {
            using var cached = tree.GetMeta(key);
            if (cached.AsGodotObject() is Shader existing) return existing;
        }
        var shader = new Shader { Code = code };
        tree?.SetMeta(key,shader);
        return shader;
    }

    /// <summary>Recolour the painted panels without rebuilding geometry or tinting the trim.</summary>
    public void SetLivery(Color color) => SetLivery(_pattern,color,_secondary,_detail);

    public TyreCompound Compound { get; private set; }

    public void SetCompound(TyreCompound compound)
    {
        Compound=compound;
        PaintTyre(_paint,compound);
    }

    internal static Color SidewallInk(TyreCompound compound)=>new(compound switch
        {
            TyreCompound.Soft=>"ff2636", TyreCompound.Medium=>"ffdf20", TyreCompound.Hard=>"fffef5",
            TyreCompound.Intermediate=>"36ef65", TyreCompound.Wet=>"278bff", _=>"c7c7bb"
        });
    static void PaintTyre(ShaderMaterial material, TyreCompound compound)
    {
        var ink=SidewallInk(compound);
        material.SetShaderParameter("sidewall",new Vector3(ink.R,ink.G,ink.B));
        material.SetShaderParameter("rain_tread",compound switch
        {
            TyreCompound.Wet=>1f, TyreCompound.Intermediate=>.72f, TyreCompound.Standard=>.52f, _=>0f
        });
    }

    public void SetLivery(int pattern, Color primary, Color secondary, Color detail)
    {
        _pattern=Math.Clamp(pattern,0,18);
        _primary=primary;
        _secondary=secondary;
        _detail=detail;
        if(_service?.Root.Visible==true) _service.Repaint();
        if (_paint.Shader == null) return;
        _paint.SetShaderParameter("scheme",_pattern);
        _paint.SetShaderParameter("primary",new Vector3(primary.R,primary.G,primary.B));
        _paint.SetShaderParameter("secondary",new Vector3(secondary.R,secondary.G,secondary.B));
        _paint.SetShaderParameter("detail",new Vector3(detail.R,detail.G,detail.B));
    }

    public void Setup(CarClass car, int variant=0) => Setup(car,variant,_female);

    public void Setup(CarClass car, int variant, bool femaleDriver)
    {
        variant=car switch {
            CarClass.MonsterTruck=>Math.Clamp(variant,0,9),
            CarClass.ClioCup or CarClass.M2CS or CarClass.StadiumTruck or CarClass.FunCup=>0,
            _=>Math.Clamp(variant,0,2)
        };
        if (_variant==variant && _model==car)
        {
            SetDriver(femaleDriver);
            return;
        }
        // Build the selected driver once, directly in the new cockpit.
        _female=femaleDriver;
        _variant=variant;
        _model=car;
        ResetExhaust();
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _wheels.Clear();
        _service=null;
        _wheelStates.Clear();
        _parts.Clear();
        _pilot=null;
        _spin = 0;
        Airborne=false;
        _braking = false;
        _paint.Shader ??= SharedShader("_tracklab_car_paint", """
            shader_type spatial;
            render_mode ambient_light_disabled, cull_disabled;
            uniform bool showroom = false;
            uniform bool cabin = false;
            uniform bool braking = false;
            uniform float rev_lights = 0.;
            uniform vec4 exhaust_a;
            uniform vec4 exhaust_b;
            uniform vec3 primary;
            uniform vec3 secondary;
            uniform vec3 detail;
            uniform vec3 helmet_main=vec3(1.,.79,.15);
            uniform vec3 helmet_band=vec3(.09,.15,.32);
            uniform vec3 helmet_trim=vec3(1.,.32,.14);
            uniform int helmet_scheme=0;
            uniform vec3 sidewall;
            uniform float rain_tread;
            uniform vec3 dimensions;
            uniform int scheme;
            """ + MarkingShader + """

            varying vec3 panel;
            varying vec2 decal_uv;

            void vertex() {
                panel = VERTEX/dimensions;
                if (UV.x>9.5) {
                    vec3 tile=mark_tile(UV);
                    decal_uv=tile.xy;
                    if(tile.z<0.) VERTEX=vec3(0.);
                }
            }

            float band(float distance_to_line, float width) {
                float aa = clamp(fwidth(distance_to_line)*.65,.002,.07);
                return 1.-smoothstep(width-aa,width+aa,abs(distance_to_line));
            }
            vec3 paint(vec3 p,int shape,vec3 coat,vec3 stripe,vec3 edge) {
                // Project the same artwork across neighbouring pieces of bodywork.
                float wrap = abs(p.x)+(.76-p.y)*smoothstep(.25,.78,abs(p.x))*.68;
                if (shape==0) {
                    float lane = abs(p.x)-.17;
                    float side = p.y-.37-.14*p.z;
                    float mask = smoothstep(.49,.65,abs(p.x));
                    vec3 c = mix(coat,stripe,max(band(lane,.105),mask*band(side,.082)));
                    return mix(c,edge,max(band(lane-.145,.018),mask*band(side+.13,.023)));
                }
                if (shape==1) {
                    float v = mod(p.z-.43*wrap+.27,.68)-.34;
                    vec3 c = mix(coat,stripe,band(v,.097));
                    return mix(c,edge,band(v+.157,.029));
                }
                if (shape==2) {
                    float line=p.z+.45*p.x-.36*p.y+.24;
                    vec3 c=mix(coat,stripe,smoothstep(.02,.04,line));
                    return mix(c,edge,max(band(line+.071,.059),band(line+.195,.017)));
                }
                if (shape==3) {
                    float t = p.z + .2*wrap;
                    vec3 c=mix(coat,stripe,smoothstep(-.71,.79,t));
                    vec2 grid=vec2(6.*(p.x-.49*p.y),14.*t);
                    float grid_fw=fwidth(grid.y);
                    float dots=0.;
                    if (grid_fw<.8) {
                        grid.x += .5*mod(floor(grid.y),2.);
                        float d = length(fract(grid)-.5);
                        float dot_size=.32*(1.-smoothstep(.07,.61,abs(t-.28)));
                        dots=(1.-smoothstep(dot_size,dot_size+.075,d))*(1.-smoothstep(.34,.8,grid_fw));
                    }
                    return mix(c,edge,max(dots,band(t+.69,.022)));
                }
                if (shape==4) {
                    float cut=p.z+.26*wrap;
                    vec2 cell=vec2((p.x-.72*p.y)*4.5,p.z*10.);
                    float tile=mod(floor(cell.x)+floor(cell.y),2.);
                    vec3 c=mix(coat,stripe,tile*smoothstep(-.29,-.275,cut));
                    return mix(c,edge,max(band(cut+.32,.049),band(cut+.443,.018)));
                }
                if (shape==6) {
                    // A broad offset racing stripe with contrasting pin lines.
                    float lane=p.x+.22+.12*p.z;
                    vec3 c=mix(coat,stripe,band(lane,.21));
                    return mix(c,edge,max(band(abs(lane)-.27,.022),band(p.z-.47,.04)));
                }
                if (shape==7) {
                    // Two curved scallops sweep back from the nose.
                    float arc=wrap-.32-.45*sin(1.95*p.z+.35);
                    vec3 c=mix(stripe,coat,smoothstep(-.02,.02,arc));
                    return mix(c,edge,max(band(arc,.045),band(arc-.13,.015)));
                }
                if (shape==8) {
                    // A fan of contrasting bars tapering along both flanks.
                    float bar=mod(p.z-.24*wrap,.29)-.145;
                    float taper=smoothstep(.04,.84,wrap);
                    vec3 c=mix(coat,stripe,band(bar,.021+.068*taper)*taper);
                    return mix(c,edge,max(band(wrap-.17,.04),band(p.z+.7,.035)));
                }
                if (shape==9) {
                    // Comet. Twin trails on the bonnet wrap into a rising fan
                    // on each door. The bright centre stays legible in spray.
                    float side=smoothstep(.48,.91,abs(p.x));
                    float lane=mix(abs(p.x)-.36,p.y-.41,side);
                    float arc=lane-.13*p.z-.065*p.z*p.z;
                    float head=length(vec2((p.z+.28)*1.8,arc));
                    float fan=max(p.z+.28-2.65*abs(arc),p.z-.52+.7*lane);
                    float tail=smoothstep(-.31,-.1,p.z);
                    float mask=max(smoothstep(-.018,.018,fan),1.-smoothstep(.17,.19,head));
                    vec3 c=mix(coat,stripe,mask);
                    float streak=max(band(arc,.04),band(abs(arc)-.13-.11*p.z,.018));
                    c=mix(c,edge,max(tail*streak,band(head-.112,.028)));
                    return mix(c,coat,1.-smoothstep(.061,.08,head));
                }
                // Archive-inspired compositions. Continuous object-space
                // seams cross the sidepods, roof and rear deck.
                if(shape==10) {
                    float seam=p.z+.27*cos(3.2*p.x)-.42*wrap;
                    vec3 c=mix(coat,stripe,smoothstep(-.05,-.03,seam));
                    return mix(c,edge,max(band(seam+.34,.15),band(seam-.08,.018)));
                }
                if(shape==11) {
                    float peak=wrap+.69*p.z-.25;
                    vec3 c=mix(coat,stripe,smoothstep(.04,.06,peak));
                    return mix(c,edge,max(band(peak,.04),band(wrap-.94,.051)));
                }
                if(shape==12) {
                    float bow=wrap-.34+.26*sin(2.6*p.z);
                    vec3 c=mix(coat,stripe,band(bow,.27));
                    return mix(c,edge,max(band(abs(bow)-.34,.018),band(bow,.021)));
                }
                if(shape==13) {
                    float waist=p.y-.54+.18*p.z;
                    vec3 c=mix(coat,stripe,smoothstep(-.02,.02,waist));
                    return mix(c,edge,max(band(waist-.08,.031),band(abs(p.x)-.13,.038)));
                }
                if(shape==14) {
                    float slash=p.z-.82*p.x+.38*p.y;
                    vec3 c=mix(coat,stripe,band(slash-.28,.49));
                    return mix(c,edge,max(band(slash+.31,.051),band(slash-.88,.03)));
                }
                if(shape==15) {
                    float line=p.z-.37*wrap+.42;
                    float teeth=abs(fract(line*3.)-.5);
                    float gate=smoothstep(.14,.19,wrap)*(1.-smoothstep(.72,.81,line));
                    vec3 c=mix(coat,stripe,gate*band(teeth,.21));
                    return mix(c,edge,max(band(line-.83,.075),band(wrap-.1,.029)));
                }
                if(shape==16) {
                    float window=length(vec2(p.z+.23,.93*wrap-.74))-.46;
                    vec3 c=mix(stripe,coat,smoothstep(-.01,.01,window));
                    return mix(c,edge,max(band(window,.037),band(window-.086,.018)));
                }
                if(shape==17) {
                    float tail=wrap-.18-.27*(1.+p.z);
                    vec3 c=mix(coat,stripe,smoothstep(.01,.04,tail));
                    return mix(c,edge,max(band(tail-.18,.06),band(p.z+.75,.046)));
                }
                if(shape==18) {
                    float tile=abs(fract((p.z+.28*wrap)*3.)-.5);
                    float cell=abs(fract((p.x-.46*p.y)*2.)-.5);
                    float active_area=smoothstep(-.58,.72,p.z);
                    vec3 c=mix(coat,stripe,smoothstep(.43,.48,cell+tile)*active_area);
                    return mix(c,edge,max(band(p.z+.56,.09),band(wrap-.68,.025)));
                }
                float z=p.z+.13;
                float bolt=.4+.2*z+(.36*fract(z*1.72)-.18);
                float track=wrap-bolt;
                vec3 c=mix(coat,stripe,smoothstep(-.01,.01,track));
                return mix(c,edge,max(band(track,.072),band(track+.184,.022)));
            }
            vec3 helmet_backing(vec3 p,vec3 shell) {
                // DriverHelmet.Transfer crosses hoops 7 to 12. The two ivory
                // strips and band are solid even on a patterned shell. Heights
                // include the 1.6 mm normal offset of the curved transfer.
                float h=p.y*dimensions.y;
                if(h<.0384 || (h>=.0626 && h<.0818)) return vec3(1.,.973,.925);
                return h<.0515?helmet_band:shell;
            }
            float exhaust_spill(vec4 jet,vec3 point,vec3 normal) {
                if(jet.w==0.) return 0.;
                vec3 delta=jet.xyz-point;
                float rr=dot(delta,delta);
                if(rr>=.32) return 0.;
                float facing=clamp(dot(delta,normal)*inversesqrt(max(rr,.001)),0.,1.);
                return jet.w*(1.-smoothstep(.0,.32,rr))*(.36+.64*facing);
            }
            void fragment() {
                vec3 n = normalize(mat3(INV_VIEW_MATRIX) * NORMAL);
                vec3 eye = normalize(mat3(INV_VIEW_MATRIX) * VIEW);
                if (dot(n,eye) < 0.) n = -n;
                vec3 sun = normalize(vec3(-.62,.221,-.78));
                vec3 r = reflect(-eye,n);
                float diff = max(0.,dot(n,sun));
                float rim = pow(1.-max(0.,dot(n,eye)),3.);
                float shine = pow(max(0.,dot(r,sun)),30.);
                float sky = smoothstep(-.05,.16,r.y);
                vec3 base=COLOR.rgb;
                bool transfer=UV.x>9.5;
                bool body=false;
                bool helmet=false;
                float shade=1.;
                if (transfer) {
                    body=UV.x<12.5;
                    helmet=!body && UV.x<15.5;
                }
                else if (UV.y>8.5) {
                    // A continuous scuttle seam on the subdivided body,
                    // independent of how Blender tessellates the bonnet.
                    bool hatch=UV.y<9.5;
                    vec3 p=panel*dimensions;
                    bool deck=p.y<1.09 && abs(p.x)<.738 &&
                        p.z>(hatch?-.764:-.659) && p.z<(hatch?1.911:1.535);
                    if (deck) base=vec3(.088,.109,.15);
                    else body=true;
                }
                else if (UV.y > 7.5) base=helmet_trim;
                else if (UV.y > 6.5) base=helmet_band;
                else if (UV.y > 5.5) helmet=true;
                else if (UV.y > 4.5) {
                    if (rain_tread>0.) {
                        vec3 local=panel*dimensions;
                        float tread_fw=fwidth(local.x);
                        if (tread_fw<.016) {
                            float arc=atan(local.z,local.y);
                            float belt=abs(local.x);
                            float groove=abs(fract(belt*19.)-.5);
                            float notch=abs(fract(arc*6.3662+belt*4.)-.5);
                            float cut=max(1.-smoothstep(.055,.105,groove),1.-smoothstep(.06,.13,notch));
                            base*=1.-rain_tread*cut*.8*(1.-smoothstep(.003,.016,tread_fw));
                        }
                    }
                }
                else if (UV.y > 3.5) base=sidewall;
                else if (UV.y > 2.5) base=secondary;
                else if (UV.y > 1.5) base=detail;
                else if (UV.y > .1) {body=true; shade=UV.y;}
                // One call before decal discard keeps all 19 schemes from
                // being inlined at five different branch sites.
                if (body || helmet) {
                    vec3 at=panel;
                    if (helmet) {
                        at=panel*dimensions/vec3(.15,.31,.17);
                        at.y+=.5;
                    }
                    base=paint(at,helmet?helmet_scheme:scheme,helmet?helmet_main:primary,
                        helmet?helmet_band:secondary,helmet?helmet_trim:detail)*shade;
                }
                if (transfer) {
                    // Cut out the decal geometry, revealing the real panel
                    // underneath. Keep glass, shadows and depth in the opaque pass.
                    vec4 ink=texture(marking_atlas,decal_uv);
                    if (UV.x<15.5) {
                        // Sample the stripe under this letter, before alpha discard
                        // so paint's edge derivatives have the full pixel quad.
                        vec3 backing=helmet?helmet_backing(panel,base):base;
                        // Reverse low-contrast neutrals and muted dark inks such
                        // as Nord navy. Keep saturated partner colours intact.
                        float hi=max(ink.r,max(ink.g,ink.b));
                        float lo=min(ink.r,min(ink.g,ink.b));
                        vec3 lum=vec3(.2126,.7152,.0722);
                        float tone=dot(backing,lum);
                        if((hi-lo<.11 || (lo>.08 && hi<.34)) && abs(dot(ink.rgb,lum)-tone)<.31)
                            ink.rgb=tone>.5?vec3(.055,.067,.088):vec3(.97);
                    }
                    if (ink.a<.36) discard;
                    base=ink.rgb;
                    if (UV.y>1.5) base=FRONT_FACING?
                        mix(vec3(1.,.98,.08),vec3(.055,.078,.109),base.r):vec3(.055,.078,.109);
                }
                vec3 rgb = base * (.62 + .25*diff + .18*n.y);
                if (UV.x < .5 || UV.x > 9.5) {
                    rgb += vec3(.91,.97,1.)*(shine*.63+rim*.18+sky*.043);
                } else if (UV.x < 1.5) {
                    if (UV.y<-.5) {
                        // Convex silver glass. Vary the reflected sky band
                        // with pitch and viewing angle in the existing pass.
                        float v = -UV.y-1.;
                        float horizon = smoothstep(.34,.61,v+.29*r.y);
                        rgb = mix(vec3(.20,.25,.30),vec3(.62,.77,.85),horizon)
                            + .10*v + .23*shine + .08*rim;
                    } else rgb += vec3(.62,.85,1.)*(.25*sky + rim*.39 + .55*shine);
                } else if (UV.x < 2.5) {
                    rgb += vec3(.028*diff + .07*shine);
                } else if (UV.x < 3.5) {
                    rgb = braking ? vec3(1.,.26,.084) : vec3(.66,.043,.039);
                } else if (UV.x < 4.5) {
                    rgb = vec3(.85,.96,1.);
                } else {
                    // Styles 5–9 are the five shift lights, left to right.
                    rgb = UV.x < 4.5+rev_lights ? COLOR.rgb : vec3(.055,.105,.115);
                }
                // Crushed panels have exposed metal and folds. All intact
                // vertices have full alpha, including lights and mirrors.
                rgb = mix(vec3(.10,.12,.14) + vec3(.42)*shine, rgb, COLOR.a);
                // Lift shadow detail in the local cockpit without brightening
                // the road, mirrors' highlights or other vehicles.
                if (cabin) rgb += .12*max(vec3(.32)-rgb,vec3(0.));
                if(exhaust_a.w+exhaust_b.w>0.) {
                    vec3 point=(INV_VIEW_MATRIX*vec4(VERTEX,1.)).xyz;
                    float heat=exhaust_spill(exhaust_a,point,n)+exhaust_spill(exhaust_b,point,n);
                    rgb+=vec3(.58,.235,.05)*heat;
                }
                vec3 colour = OUTPUT_IS_SRGB ? rgb : pow(max(rgb,vec3(0.)),vec3(2.2));
                bool display_only = showroom || PROJECTION_MATRIX[3][3]>.5 || (UV.x>4.5 && UV.x<9.5);
                ALBEDO=display_only?vec3(0.):colour;
                EMISSION=display_only?colour:vec3(0.);
            }
            void light() {
                if (LIGHT_IS_DIRECTIONAL) DIFFUSE_LIGHT += mix(vec3(.48,.55,.69),vec3(1.11,1.02,.92),ATTENUATION);
            }
            """);
        _paint.SetShaderParameter("showroom",IsInsideTree() && GetViewport() is SubViewport);
        _paint.SetShaderParameter("braking",false);
        SetCompound(TyreOptions.Default(car));
        SetLivery(_pattern,_primary,_secondary,_detail);
        _paint.SetShaderParameter("dimensions",car switch {
            CarClass.Formula => new Vector3(.69f,1.04f,2.65f),
            CarClass.Truck => new Vector3(1.2f,2.55f,2.95f),
            CarClass.MonsterTruck => new Vector3(1.15f,3.36f,2.85f),
            CarClass.StadiumTruck => new Vector3(1.1f,2.12f,2.35f),
            CarClass.ClioCup => new Vector3(.9f,1.435f,2.025f),
            CarClass.M2CS => new Vector3(.927f,1.36f,2.23f),
            CarClass.FunCup => new Vector3(.87f,1.41f,1.925f),
            _ => new Vector3(.975f,1.28f,2.35f)
        });
        var body = new Coachwork();
        float tyreRadius=Vehicle.TyreRadius(car);
        switch (car)
        {
            case CarClass.Formula:
                if (variant == 1) Roadster(body);
                else if (variant == 2) Delta(body);
                else Formula(body);
                Wheels(tyreRadius,-1.59f,1.77f,variant == 1 ? .235f : .34f,.4f,2);
                Shadow(2,5.3f);
                break;
            case CarClass.GT:
                if (variant == 1) Fastback(body);
                else if (variant == 2) Prototype(body);
                else GrandTourer(body);
                Wheels(tyreRadius,-1.41f,1.38f,.285f,.305f,1.95f);
                Shadow(1.95f,4.7f);
                break;
            case CarClass.Truck:
                if (variant == 1) Conventional(body);
                else if (variant == 2) Streamliner(body);
                else Truck(body);
                Wheels(tyreRadius,-1.76f,1.82f,.36f,.42f,2.4f);
                Shadow(2.4f,5.9f);
                break;
            case CarClass.MonsterTruck:
            case CarClass.StadiumTruck:
                bool stadium=car==CarClass.StadiumTruck;
                if(stadium) Wheels(tyreRadius,-1.47f,1.47f,.318f,.318f,2.25f);
                else Wheels(tyreRadius,-1.90f,1.90f,1.09f,1.09f,3.8f);
                OffRoadTruck(body,stadium?10:variant);
                if(stadium) Shadow(2.25f,4.7f);
                else Shadow(3.8f,5.7f);
                break;
            case CarClass.ClioCup:
                CupHatch(body);
                Wheels(tyreRadius,-1.195f,1.384f,.205f,.205f,1.755f,1.695f);
                Shadow(1.8f,4.05f);
                break;
            case CarClass.M2CS:
                CupCoupe(body);
                Wheels(tyreRadius,-1.385f,1.308f,.27f,.27f,1.83f);
                Shadow(1.854f,4.461f);
                break;
            case CarClass.FunCup:
                FunCup(body);
                Wheels(tyreRadius,-1.205f,1.205f,.195f,.195f,1.655f);
                Shadow(1.74f,3.72f);
                break;
        }
        InstallMarkings(body);
        Cabin(body);
        FitPanels(body);
        FitLamps(body);
        BuildDriver();
        InitDamage();
        ResetBrakes();
    }

    internal void DriveWheels(float travelMetres,float steering,float speed,bool braking)
    {
        var (front,rear)=Vehicle.For(_model).SteerAngles(steering,speed);
        Animate(travelMetres,front,braking,rear);
    }

    public void Animate(float travelMetres, float steerRadians, bool braking, float rearRadians=0)
    {
        if (_wheels.Count == 0) return;
        _spin = (_spin - travelMetres/_radius) % MathF.Tau;
        var spin = new Basis(Vector3.Right,_spin);
        var front = new Basis(Vector3.Up,-steerRadians);
        var rear = rearRadians==0 ? Basis.Identity : new Basis(Vector3.Up,-rearRadians);
        for (int i=0; i<_wheels.Count; ++i)
        {
            var state=_wheelStates[i];
            if(state.Detached) continue;
            var yaw=i<2 ? front : rear;
            if(state.Torn)
            {
                state.Phase=(state.Phase-travelMetres/(_radius*.713f))%MathF.Tau;
                var rim=new Basis(Vector3.Right,state.Phase);
                _wheels[i].Basis=yaw*new Basis(Vector3.Back,.042f*MathF.Sin(state.Phase))*rim;
            }
            else _wheels[i].Basis = yaw * spin;
            if(state.Stage==WheelDamage.Punctured) _wheels[i].Basis*=Basis.FromScale(new Vector3(1,.89f,.89f));
            if(state.Camber!=0) _wheels[i].Basis=new Basis(Vector3.Back,state.Camber)*_wheels[i].Basis;
        }
        if (_braking == braking) return;
        _braking = braking;
        _paint.SetShaderParameter("braking",braking);
    }

    // A lens references a face in the original triangle stream. Crush keeps
    // those indices intact, so the lamp follows the folded metal on a hit.
    private sealed class Lamp(int vertex,bool disc,bool brake,float radius)
    {
        public readonly bool BrakeLight=brake;
        public readonly float Radius=radius;
        public Vector3 Centre, Direction;
        public float Power;
        private Vector3 intactCentre,intactDirection;

        public void Restore() => (Centre,Direction,Power)=(intactCentre,intactDirection,1);

        public void Locate(IReadOnlyList<Vector3> vertices,Color[]? damage=null)
        {
            var a=vertices[vertex];
            var b=vertices[vertex+1];
            var c=vertices[vertex+2];
            Centre=disc?a:(a+c)*.5f;
            Direction=(b-a).Cross(c-a).Normalized();
            if((Direction.Z>0)!=BrakeLight) Direction=-Direction;
            if(damage==null) (intactCentre,intactDirection)=(Centre,Direction);
            Power=damage==null?1:(damage[vertex].A+damage[vertex+2].A)*.5f;
        }
    }

    private readonly List<(Lamp Lens,Panel? Mount)> _lamps=new(8);
    private void FitLamps(Coachwork body)
    {
        _lamps.Clear();
        body.FitLamps(this);
        body.Front.FitLamps(this,rearPanel:false);
        body.Rear.FitLamps(this,rearPanel:true);
    }

    /// <summary>World lens position, optical axis, colour, power and aperture radius in metres.</summary>
    public void CollectLensLights(Action<Vector3,Vector3,Color,float,float> emit)
    {
        if(_lamps.Count==0 || !IsVisibleInTree()) return;
        foreach(var (lens,mount) in _lamps)
        {
            if(lens.BrakeLight && !_braking || mount is { Detached:true } || lens.Power<.2f) continue;
            var owner=mount?.Mesh??_chassis;
            if(!owner.Visible) continue;
            var pose=owner.GlobalTransform;
            var direction=(pose.Basis*lens.Direction).Normalized();
            if(direction.IsZeroApprox()) continue;
            Color colour=lens.BrakeLight?new(1,.26f,.084f):new(.85f,.96f,1);
            emit(pose*lens.Centre+direction*.004f,direction,colour,
                (lens.BrakeLight?.4f:1)*lens.Power,lens.Radius);
        }
    }

    // Both overlays blend over the road without writing depth. Select the
    // effect per material so the racing line reuses the car's first draw.
    internal static Shader GroundOverlayShader(Node owner) => SharedShader(owner,"_tracklab_ground_overlay", """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
        uniform bool racing_line = false;
        void fragment() {
            if (racing_line) {
                ALBEDO=OUTPUT_IS_SRGB?COLOR.rgb:pow(COLOR.rgb,vec3(2.2));
                // Leave plan and sector bars solid. In chase view let the
                // asphalt show through under the car and outline the path
                // ahead. Keep brake and coast cues stronger than green.
                float opacity=1.;
                if(PROJECTION_MATRIX[3][3]<.5 && UV.y<1.5) {
                    float metres=length(VERTEX);
                    float near_fade=smoothstep(2.8,11.,metres);
                    float far_fill=smoothstep(12.,36.,metres);
                    float edge=abs(UV.x);
                    float rail=smoothstep(.48,.71,edge)*(1.-smoothstep(.76,1.,edge));
                    float fill=.26+.19*UV.y+.32*rail;
                    opacity=near_fade*mix(fill,.76+.14*UV.y,far_fill);
                }
                ALPHA=opacity;
            } else {
                vec2 p = abs(UV*2.-1.);
                float footprint = pow(pow(p.x,4.)+pow(p.y,6.),.25);
                ALBEDO = vec3(.018,.021,.028);
                ALPHA = .8*(1.-smoothstep(.42,.93,footprint));
            }
        }
        """);

    private PlaneMesh? _footprint;
    private ShaderMaterial? _shade;
    private MeshInstance3D _contactShadow = null!;
    internal bool Airborne { get; private set; }

    internal void ShowFlight(bool airborne)
    {
        if(Airborne==airborne) return;
        Airborne=airborne;
        _contactShadow.Visible=!airborne;
    }

    private void Shadow(float width, float length)
    {
        var material = _shade = new ShaderMaterial { Shader = GroundOverlayShader(this) };
        AddChild(_contactShadow = new MeshInstance3D
        {
            Name = "Contact",
            Mesh = _footprint = new PlaneMesh { Size = new Vector2(width*1.72f,length*1.44f) },
            Position = new Vector3(.06f,.057f,.08f),
            MaterialOverride = material
        });
    }

    private void Wheels(float radius,float front,float rear,float frontWidth,float rearWidth,
        float width,float? rearSpan=null)
    {
        _radius = radius;
        var rotor = _rotor = RotorMesh(radius);
        foreach (bool isFront in new [] { true, false })
        {
            float w = isFront ? frontWidth : rearWidth;
            var tire = Tire(radius,w,branded:true,model:_model);
            for (int side=-1; side<=1; side+=2)
            {
                var wheel = new MeshInstance3D
                {
                    Name = (isFront ? "Front" : "Rear") + (side<0 ? "LeftWheel" : "RightWheel"),
                    Position = new Vector3(side*((isFront?width:rearSpan??width)-w)*.5f,radius,isFront ? front : rear),
                    Mesh = tire, MaterialOverride = _paint
                };
                _wheels.Add(wheel);
                _wheelStates.Add(new WheelState(wheel.Position,w,tire));
                AddChild(wheel);
                FitDisc(wheel,rotor,_wheels.Count-1,side,w);
            }
        }
    }

    internal static ArrayMesh Tire(float r,float w,bool torn=false,bool branded=false,CarClass? model=null)
    {
        var m = new Coachwork();
        const int steps = 32;
        float edge = w*.5f;
        float crown=model is CarClass.MonsterTruck or CarClass.StadiumTruck?r*.945f:r;
        Vector3 At(float x,float radius,float t) => new(x,radius*MathF.Cos(t),radius*MathF.Sin(t));
        for (int i=0; i<steps; ++i)
        {
            float t = MathF.Tau*i/steps, u = MathF.Tau*(i+1)/steps;
            void Ring(float x1,float r1,float x2,float r2,uint tint)
            {
                m.Quad(At(x1,r1,t),At(x1,r1,u),At(x2,r2,u),At(x2,r2,t),tint);
            }
            if(torn)
            {
                // The original rim and spokes remain in place. Expose the
                // barrel and leave torn strips on the two bead seats.
                Ring(-edge,r*.681f,edge,r*.681f,Alloy);
                Ring(-edge*.68f,r*.686f,edge*.68f,r*.686f,Carbon);
            }
            else Ring(-edge+.024f,crown,edge-.024f,crown,branded?Tread:Rubber);
            foreach (int side in new [] { -1,1 })
            {
                float x = side*edge;
                if(torn)
                {
                    float bead=x-side*.011f;
                    Ring(x,r*.691f,bead,r*.72f,Rubber);
                    if(i%5!=1 && i%8!=3)
                    {
                        float radius=r*(.735f+.088f*MathF.Abs(MathF.Sin(i*2.031f)));
                        float length=i%7==0?.161f:.042f;
                        var a=At(bead,r*.707f,t);
                        var b=At(bead,r*.707f,u);
                        var c=At(bead+side*.021f,radius,u+.026f);
                        var d=At(bead-side*.048f,radius,t+.017f);
                        m.Quad(a,b,c,d,Rubber);
                        m.Quad(c,d,At(bead-side*.061f,radius,t+length),
                            At(bead+side*.02f,radius+r*.038f,u+length),i%7==0?Carbon:Rubber);
                    }
                }
                else
                {
                    Ring(x-side*.024f,crown,x,r*.935f,Rubber);
                    Ring(x,r*.935f,x,r*.916f,Rubber);
                    Ring(x,r*.916f,x,r*.888f,branded?TyreInk:Rubber);
                    Ring(x,r*.888f,x,r*.69f,Rubber);
                }
                Ring(x,r*.69f,x,r*.635f,Carbon);
                Ring(x,r*.635f,x-side*.05f,r*.61f,Alloy);
                Ring(x-side*.05f,r*.61f,x-side*.05f,0,Black);
                Ring(x-side*.04f,r*.48f,x-side*.04f,r*.26f,Carbon);
                Ring(x,r*.21f,x,0,Detail);
            }
        }
        if(branded) StampSidewalls(m,r,edge);
        if(model is CarClass.MonsterTruck or CarClass.StadiumTruck)
        {
            OffRoadTread(m,r,edge,torn,model==CarClass.StadiumTruck);
            return m.Mesh(indexed:true);
        }
        if(model is CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup)
        {
            CupSpokes(m,r,edge,model==CarClass.ClioCup);
            return m.Mesh(indexed:true);
        }
        for (int side=-1; side<=1; side+=2)
        for (int spoke=0; spoke<9; ++spoke)
        {
            float a = spoke*MathF.Tau/9;
            m.Beam(At(side*(edge-.012f),0,a),At(side*(edge-.012f),r*.64f,a+.15f),r*.054f,Alloy,5);
        }
        return m.Mesh(indexed:true);
    }

    // Original VEXOR stencil on both faces. Keep the letters in the wheel
    // mesh so they rotate with the tread and leave with a detached tyre.
    static void StampSidewalls(Coachwork m,float radius,float edge)
    {
        foreach(int side in new[]{-1,1})
        foreach(float phase in new[]{0f,MathF.PI})
        {
            Vector3 Arc(float x,float y)
            {
                float t=phase-side*x*.151f,h=radius*(.732f+y*.128f);
                return new Vector3(side*(edge+.0012f),h*MathF.Cos(t),h*MathF.Sin(t));
            }
            void Stroke(float x,float y,float end,float top,float weight=.105f)
            {
                var axis=new Vector2(top-y,x-end).Normalized()*weight;
                m.Quad(Arc(x+axis.X,y+axis.Y),Arc(end+axis.X,top+axis.Y),
                    Arc(end-axis.X,top-axis.Y),Arc(x-axis.X,y-axis.Y),TyreInk);
            }
            Stroke(-2.74f,1,-2.36f,0); Stroke(-2.36f,0,-1.96f,1);
            Stroke(-1.69f,0,-1.69f,1); Stroke(-1.77f,1,-1.01f,1);
            Stroke(-1.69f,.5f,-1.1f,.5f); Stroke(-1.77f,0,-1.01f,0);
            Stroke(-.68f,1,.05f,0); Stroke(-.68f,0,.05f,1);
            Stroke(.36f,.1f,.36f,.9f); Stroke(.41f,1,1.04f,1);
            Stroke(1.09f,.9f,1.09f,.1f); Stroke(.41f,0,1.04f,0);
            Stroke(1.48f,0,1.48f,1); Stroke(1.39f,1,2.1f,1);
            Stroke(2.16f,.91f,2.16f,.54f); Stroke(2.1f,.46f,1.5f,.46f);
            Stroke(1.87f,.46f,2.24f,0);
            for(int i=0;i<3;i++) Stroke(2.68f+i*.29f,.08f,2.88f+i*.29f,.97f,.11f-i*.018f);
        }
    }

    /// <summary>Flat-shaded 3D sections, tubes and panels. One mesh for all fixed parts.</summary>
    internal sealed partial class Coachwork
    {
        private Coachwork? _front, _rear, _left, _right, _windows;
        private Coachwork?[]? _links;
        public Coachwork Linkage(int index) => (_links ??= new Coachwork?[4])[index] ??= new();
        public Coachwork Front => _front ??= new();
        public Coachwork Rear => _rear ??= new();
        public Coachwork Mirror(int side) => side < 0 ? _left ??= new() : _right ??= new();
        // Preserve the mirror glass bounds before upload, including the
        // rounded versions. Use negative UV.y only for these reflectors.
        public Aabb PrepareReflector()
        {
            Aabb bounds=default;
            bool found=false;
            for(int i=0;i<_style.Count;i++)
            {
                if(_style[i].X!=1) continue;
                bounds=found?bounds.Expand(_xyz[i]):new Aabb(_xyz[i],Vector3.Zero);
                found=true;
            }
            if(bounds.Size.Y>0)
                for(int i=0;i<_style.Count;i++)
                    if(_style[i].X==1)
                        _style[i]=new(1,-1-(_xyz[i].Y-bounds.Position.Y)/bounds.Size.Y);
            return bounds;
        }
        public Coachwork Windows => _windows ??= new();
        public bool Empty => _xyz.Count == 0;

        private readonly List<Vector3> _xyz = new();
        private readonly List<Vector3> _normal = new();
        private readonly List<Color> _color = new();
        private readonly List<Vector2> _style = new();
        private List<Lamp>? _lenses;

        private void Lens(int vertex,bool brake,float radius=0)
        {
            bool disc=radius>0;
            if(!disc)
            {
                var a=_xyz[vertex]; var b=_xyz[vertex+1]; var c=_xyz[vertex+2];
                radius=MathF.Sqrt((b-a).Cross(c-b).Length()/MathF.PI);
            }
            var lamp=new Lamp(vertex,disc,brake,radius);
            lamp.Locate(_xyz);
            (_lenses??=new()).Add(lamp);
        }

        public void FitLamps(RaceCar car,bool? rearPanel=null)
        {
            if(_lenses==null) return;
            var panel=rearPanel==null?null:car._parts.Find(p=>p.Side==0 && p.Rear==rearPanel);
            // A strip or bank of LEDs acts as one source per housing. Keep
            // the anchor on a real piece of glass nearest the group centre.
            foreach(var bank in _lenses.GroupBy(lamp=>(lamp.BrakeLight,Math.Sign(lamp.Centre.X))))
            {
                var centre=bank.Aggregate(Vector3.Zero,(sum,lamp)=>sum+lamp.Centre)/bank.Count();
                car._lamps.Add((bank.MinBy(lamp=>lamp.Centre.DistanceSquaredTo(centre))!,panel));
            }
        }

        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint tint)
        {
            var n = (c-a).Cross(d-b).Normalized();
            uint rgb=tint switch { Tread=>Rubber, ShiftLamp or ShiftLamp+1=>0x46fba8,
                ShiftLamp+2 or ShiftLamp+3=>0xffb91e, ShiftLamp+4=>0xff3529, _=>tint };
            var color = new Color((rgb<<8)|255u);
            var style = new Vector2(tint switch { Glass=>1, Rubber or TyreInk or Tread=>2, Brake=>3, Light=>4,
                >=ShiftLamp and <ShiftLamp+5=>5+(tint-ShiftLamp), _=>0 },
                tint switch { Red=>1, Wine=>.68f, Detail=>2, Secondary=>3, TyreInk=>4, Tread=>5, HelmetCoat=>6, HelmetBand=>7, HelmetTrim=>8, _=>0 });
            void Point(Vector3 p)
            {
                _xyz.Add(p); _normal.Add(n); _color.Add(color); _style.Add(style);
            }
            Point(a); Point(b); Point(c); Point(a); Point(c); Point(d);
        }

        public void Box(float x,float y,float z,float w,float h,float l,uint tint)
            => Beam(new(x,y,z-l/2),new(x,y,z+l/2),w,h,tint);

        // A rectangular beam with an optional bevelled/sloping centreline.
        public void Beam(Vector3 a, Vector3 b,float w,float h,uint tint)
        {
            var f = (b-a).Normalized();
            var r = (Math.Abs(f.Y)>.95f ? Vector3.Forward : Vector3.Up).Cross(f).Normalized();
            var u = f.Cross(r)*h*.5f;
            r *= w*.5f;
            Quad(a-u-r,a-u+r,a+u+r,a+u-r,tint);
            Quad(b-u-r,b-u+r,b+u+r,b+u-r,tint);
            Quad(a-u-r,a-u+r,b-u+r,b-u-r,tint);
            Quad(a+u-r,a+u+r,b+u+r,b+u-r,tint);
            Quad(a-u-r,a+u-r,b+u-r,b-u-r,tint);
            Quad(a-u+r,a+u+r,b+u+r,b-u+r,tint);
            if(tint is Light or Brake)
            {
                // Quad pairs are the end caps, lower/upper, and side faces.
                // Select the outward face even when the strip is inclined.
                int start=_xyz.Count-36, face=start;
                for(int i=start+12;i<_xyz.Count;i+=12)
                    if(Math.Abs(_normal[i].Z)>Math.Abs(_normal[face].Z)) face=i;
                if((_xyz[face+6].Z>_xyz[face].Z)==(tint==Brake)) face+=6;
                Lens(face,tint==Brake);
            }
        }

        public void Beam(Vector3 a, Vector3 b, float radius,uint tint,int sides=8)
        {
            var f = (b-a).Normalized();
            var r = (Math.Abs(f.Y)>.95f ? Vector3.Forward : Vector3.Up).Cross(f).Normalized()*radius;
            var u = f.Cross(r);
            Vector3 At(float t) => r*MathF.Cos(t)+u*MathF.Sin(t);
            for (int i=0; i<sides; ++i)
            {
                var p = At(MathF.Tau*i/sides);
                var q = At(MathF.Tau*(i+1)/sides);
                Quad(a+p,a+q,b+q,b+p,tint);
                Quad(a,a+p,a+q,a,tint);
                Quad(b,b+p,b+q,b,tint);
            }
            if(tint is Light or Brake)
                Lens(_xyz.Count-sides*18+((b.Z>a.Z)==(tint==Brake)?12:6),tint==Brake,radius);
        }

        public void Loft(float x,uint tint,params Section[] slices)
        {
            var ends = new Vector3[8];
            var prior = new Vector3[8];
            for (int i=0; i<slices.Length; ++i)
            {
                var s = slices[i];
                float w = s.Width*.5f, h=s.Top-s.Base;
                for (int j=0; j<4; ++j)
                {
                    float y = s.Base + h*(j switch { 0=>0, 1=>.15f, 2=>.72f, _=>1f });
                    float dx = w*(j switch {0=>.85f, 3=>s.Taper, _=>1f});
                    ends[j] = new(x-dx,y,s.Z);
                    ends[7-j] = new(x+dx,y,s.Z);
                }
                if (i>0)
                    for (int j=0; j<8; ++j)
                        Quad(prior[j],prior[(j+1)%8],ends[(j+1)%8],ends[j],tint);
                if (i==0 || i==slices.Length-1)
                    for (int j=0; j<3; ++j) Quad(ends[j],ends[j+1],ends[6-j],ends[7-j],tint);
                (prior,ends) = (ends,prior);
            }
        }

        public ArrayMesh Mesh(bool indexed=false)
        {
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            if(!indexed || _xyz.Count<6)
            {
                // The Godot array takes its own references to these packed buffers.
                using Variant vertices = _xyz.ToArray();
                using Variant normals = _normal.ToArray();
                using Variant colors = _color.ToArray();
                using Variant uv = _style.ToArray();
                arrays[(int)Godot.Mesh.ArrayType.Vertex] = vertices;
                arrays[(int)Godot.Mesh.ArrayType.Normal] = normals;
                arrays[(int)Godot.Mesh.ArrayType.Color] = colors;
                arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv;
                return CircuitWorld.TriangleMesh(arrays);
            }
            // Collapse 6-vertex quads into 4 indexed vertices for non-deformed
            // meshes (such as tyres), cutting vertex transforms by ~33%.
            int n=_xyz.Count;
            var pts=new List<Vector3>(n*2/3+4);
            var nrm=new List<Vector3>(n*2/3+4);
            var col=new List<Color>(n*2/3+4);
            var st=new List<Vector2>(n*2/3+4);
            var idx=new int[n];
            int o=0;
            for(int i=0;i<n;)
            {
                if(i+5<n &&
                    _xyz[i]==_xyz[i+3] && _xyz[i+2]==_xyz[i+4] &&
                    _normal[i]==_normal[i+3] && _normal[i+2]==_normal[i+4] &&
                    _color[i]==_color[i+3] && _color[i+2]==_color[i+4] &&
                    _style[i]==_style[i+3] && _style[i+2]==_style[i+4])
                {
                    int b=pts.Count;
                    pts.Add(_xyz[i]); pts.Add(_xyz[i+1]); pts.Add(_xyz[i+2]); pts.Add(_xyz[i+5]);
                    nrm.Add(_normal[i]); nrm.Add(_normal[i+1]); nrm.Add(_normal[i+2]); nrm.Add(_normal[i+5]);
                    col.Add(_color[i]); col.Add(_color[i+1]); col.Add(_color[i+2]); col.Add(_color[i+5]);
                    st.Add(_style[i]); st.Add(_style[i+1]); st.Add(_style[i+2]); st.Add(_style[i+5]);
                    idx[o++]=b; idx[o++]=b+1; idx[o++]=b+2;
                    idx[o++]=b; idx[o++]=b+2; idx[o++]=b+3;
                    i+=6;
                }
                else
                {
                    int b=pts.Count;
                    for(int k=0;k<3 && i<n;k++,i++)
                    {
                        pts.Add(_xyz[i]); nrm.Add(_normal[i]); col.Add(_color[i]); st.Add(_style[i]);
                        idx[o++]=b+k;
                    }
                }
            }
            using Variant v = pts.ToArray();
            using Variant nm = nrm.ToArray();
            using Variant c = col.ToArray();
            using Variant u = st.ToArray();
            using Variant f = idx;
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = v;
            arrays[(int)Godot.Mesh.ArrayType.Normal] = nm;
            arrays[(int)Godot.Mesh.ArrayType.Color] = c;
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = u;
            arrays[(int)Godot.Mesh.ArrayType.Index] = f;
            return CircuitWorld.TriangleMesh(arrays);
        }
    }

    internal readonly record struct Section(float Z,float Width,float Base,float Top,float Taper=.78f);
}

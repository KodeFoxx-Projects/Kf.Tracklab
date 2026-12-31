"""Generate TrackLab's optional effects and tread materials through Unreal Python.

Run this file with the same isolated -run=pythonscript profile as driving_range.py.
Every graph is local to /Game/Inspection/Effects and uses no imported textures.
"""
import unreal as u

TARGET = '/Game/Inspection/Effects'
edit = u.MaterialEditingLibrary
assets = u.EditorAssetLibrary
props = u.MaterialProperty


def build(name, intensity, mode):
    key = TARGET+'/'+name
    material = assets.load_asset(key) if assets.does_asset_exist(key) else (
        u.AssetToolsHelpers.get_asset_tools().create_asset(name,TARGET,u.Material,u.MaterialFactoryNew()))
    if not isinstance(material,u.Material) or material.get_path_name()!=key+'.'+name:
        raise RuntimeError(f'Unexpected effects material {key}')
    edit.delete_all_material_expressions(material)
    tread = name=='Tread'
    skid = name=='Skid'
    material.set_editor_property('two_sided',not tread)
    material.set_editor_property('blend_mode',mode)
    material.set_editor_property('shading_model',u.MaterialShadingModel.MSM_DEFAULT_LIT
                                 if tread or skid or name=='Transfer' else u.MaterialShadingModel.MSM_UNLIT)

    def node(kind,x,y,**parameters):
        result = edit.create_material_expression(material,kind,x,y)
        for field,value in parameters.items():
            result.set_editor_property(field,value)
        return result

    def link(source,target,slot='',port=''):
        if not edit.connect_material_expressions(source,port,target,slot):
            raise RuntimeError(f'{name} cannot wire {source.get_name()} {port} to {target.get_name()} {slot}')

    def output(expr,prop):
        if not edit.connect_material_property(expr,'',prop):
            raise RuntimeError(f'{name} cannot connect {prop}')

    vertex = node(u.MaterialExpressionVertexColor,-910,-330)
    if name=='Transfer':
        material.set_editor_property('translucency_lighting_mode', u.TranslucencyLightingMode.TLM_SURFACE)
        pins = []
        for field in ('PaintUV','Wear'):
            pin = u.CustomInput()
            pin.set_editor_property('input_name', field)
            pins.append(pin)
        # One UV island per scrape, lengthwise along the contact tangent.
        # Vertex R varies the streaks, G carries damage and A accumulates work.
        patina = node(u.MaterialExpressionCustom,-650,75,inputs=pins,
                      output_type=u.CustomMaterialOutputType.CMOT_FLOAT4,code="""
float t = PaintUV.x, y = PaintUV.y*2.-1., seed = Wear.r*61.;
float2 q = float2(29.*t, 33.*y) + seed;
float3 h = frac(float3(floor(q).xyx) * float3(.1031,.1030,.0973));
h += dot(h,h.yzx + 33.33);
float grit = frac((h.x+h.y)*h.z);
float drift = .06*sin(t*5.+seed) + .13*(t-.5)*cos(seed);
y += drift;
float stroke = 0., rub = 0.;
float aa = clamp(fwidth(y),.009,.095);
[unroll] for (int i=0;i<8;i++) {
    float3 r = frac(sin(float3(37.1,29.3,17.1)*(i+1.)+seed)*283.51);
    float v = y-(r.x-.5)*1.48 - (r.z-.5)*.24*t;
    float d = abs(v+.015*sin(14.*t+19.*r.x)+.019*(grit-.5));
    float tail = smoothstep(.25*r.y,.075+.31*r.y,t)
               * (1.-smoothstep(.41+.35*r.z,.72+.26*r.z,t));
    float fleck = saturate(.59+.44*sin(11.*t+79.*r.z)+.48*grit);
    float width = .009+.043*r.y*r.y;
    stroke = max(stroke,tail*fleck*(1.-smoothstep(width-aa,width+aa,d)));
    rub = max(rub,tail*(1.-smoothstep(.01,.12+.16*r.z,d)));
}
float wear = saturate(Wear.g);
float3 rubber = float3(.008,.006,.005);
float3 primer = float3(.41,.39,.33)*(.47+.53*grit);
float scuff = smoothstep(.28,.92,stroke);
float3 albedo = lerp(rubber,primer,scuff*(.58+.42*wear));
return float4(albedo,saturate(rub*(.46+.47*grit)+stroke));
""")
        link(node(u.MaterialExpressionTextureCoordinate,-890,140),patina,'PaintUV')
        link(vertex,patina,'Wear')
        rgb = node(u.MaterialExpressionComponentMask,-350,-150,r=True,g=True,b=True,a=False)
        link(patina,rgb)
        output(rgb,props.MP_BASE_COLOR)
        output(node(u.MaterialExpressionConstant,-320,-95,r=.84),props.MP_ROUGHNESS)
        coverage = node(u.MaterialExpressionComponentMask,-355,210,r=False,g=False,b=False,a=True)
        link(patina,coverage)
        alpha = node(u.MaterialExpressionMultiply,-145,95)
        link(coverage,alpha,'B')
        link(vertex,alpha,'A','A')
        output(alpha,props.MP_OPACITY)
    elif skid:
        material.set_editor_property('translucency_lighting_mode', u.TranslucencyLightingMode.TLM_SURFACE)
        output(vertex,props.MP_BASE_COLOR)
        output(node(u.MaterialExpressionConstant,-320,-95,r=.78),props.MP_ROUGHNESS)
        pin = u.CustomInput()
        pin.set_editor_property('input_name','Coordinates')
        # Integer longitudinal frequencies keep the 4 m repeat continuous.
        profile = node(u.MaterialExpressionCustom,-630,120,inputs=[pin],
                       output_type=u.CustomMaterialOutputType.CMOT_FLOAT1,code="""
float x = Coordinates.x, t = Coordinates.y * 6.2831853;
// Separate scraped aggregate from rubber in the same mesh batch.
if (x > 1.5) {
    x -= 2.;
    float grain = .63 + .16*sin(47.*t+65.*x) + .21*sin(85.*x+sin(7.*t));
    float cut = 1.-smoothstep(.032,.16,abs(x-.39-.055*sin(3.*t)));
    float edge = 1.-smoothstep(.016,.09,abs(x-.75-.029*sin(5.*t)));
    return saturate((cut+.69*edge)*grain);
}
float residue = .82 + .09*sin(102.*x + sin(3.*t)) + .065*sin(264.*x + 2.*t);
float shoulder = smoothstep(0., .057, min(x,1.-x));
float channels = smoothstep(.005, .029, abs(abs(x-.5)-.22));
float scrub = .86 + .07*sin(t*13.+x*8.) + .07*sin(t*37.+x*3.);
return saturate(residue * shoulder * lerp(.67,1.,channels) * scrub);
""")
        link(node(u.MaterialExpressionTextureCoordinate,-890,140),profile,'Coordinates')
        alpha = node(u.MaterialExpressionMultiply,-285,125)
        link(vertex,alpha,'A','A')
        link(profile,alpha,'B')
        output(alpha,props.MP_OPACITY)
    elif tread:
        output(vertex,props.MP_BASE_COLOR)
        output(node(u.MaterialExpressionConstant,-320,40,r=.82),props.MP_ROUGHNESS)
    else:
        tint = node(u.MaterialExpressionMultiply,-290,-330,const_b=intensity)
        link(vertex,tint,'A')
        output(tint,props.MP_EMISSIVE_COLOR)
    if not skid and name!='Transfer' and mode!=u.BlendMode.BLEND_OPAQUE:
        # Procedural soft particles. Radius and opacity are controlled separately
        # so a hot short spark can share the same quad topology as a rain streak.
        uv = node(u.MaterialExpressionTextureCoordinate,-1630,70)
        delta = node(u.MaterialExpressionSubtract,-1440,70,const_b=.5)
        link(uv,delta,'A')
        radius = node(u.MaterialExpressionDotProduct,-1250,70)
        link(delta,radius,'A')
        link(delta,radius,'B')
        scale = node(u.MaterialExpressionMultiply,-1070,70,const_b=4.)
        link(radius,scale,'A')
        invert = node(u.MaterialExpressionOneMinus,-890,70)
        link(scale,invert)
        profile = node(u.MaterialExpressionSaturate,-735,70)
        link(invert,profile)
        if name=='Mist':
            # Rotating billboards carry a broken, soft perimeter. Attenuate
            # fine structure as the pixel footprint grows in distant views.
            pin = u.CustomInput()
            pin.set_editor_property('input_name','MistUV')
            turbulence = node(u.MaterialExpressionCustom,-650,240,inputs=[pin],
                              output_type=u.CustomMaterialOutputType.CMOT_FLOAT1,code="""
float2 p = MistUV - .5;
float2 q = p.yx*float2(12.,17.) + sin(p*float2(9.,11.));
float wave = sin(q.x+p.x*4.)*sin(q.y-p.y*6.);
float grain = sin(33.*p.x+q.y)*sin(27.*p.y+q.x);
float detail = saturate(1.-12.*max(fwidth(p.x),fwidth(p.y)));
return saturate(.68 + .26*wave + .19*detail*grain);
""")
            link(uv,turbulence,'MistUV')
            density = node(u.MaterialExpressionMultiply,-530,180)
            link(profile,density,'A')
            link(turbulence,density,'B')
            profile = density
        alpha = node(u.MaterialExpressionMultiply,-390,40)
        link(profile,alpha,'B')
        link(vertex,alpha,'A','A')
        if name=='Mist':
            fade = node(u.MaterialExpressionDepthFade,-185,60,fade_distance_default=18.)
            link(alpha,fade,'Opacity')
            alpha = fade
        output(alpha,props.MP_OPACITY)
    edit.recompile_material(material)
    if not assets.save_loaded_asset(material,False):
        raise RuntimeError(f'Could not save {key}')
    print('TrackLabEffects material',material.get_path_name(),flush=True)


build('Rain',1.72,u.BlendMode.BLEND_ADDITIVE)
build('Spark',28.,u.BlendMode.BLEND_ADDITIVE)
build('Mist',1.28,u.BlendMode.BLEND_TRANSLUCENT)
build('Chip',.66,u.BlendMode.BLEND_OPAQUE)
build('Tread',1.,u.BlendMode.BLEND_OPAQUE)
build('Skid',1.,u.BlendMode.BLEND_TRANSLUCENT)
build('Transfer',1.,u.BlendMode.BLEND_TRANSLUCENT)

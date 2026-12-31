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
                                 if tread or skid else u.MaterialShadingModel.MSM_UNLIT)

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
    if skid:
        material.set_editor_property('translucency_lighting_mode', u.TranslucencyLightingMode.TLM_SURFACE)
        output(node(u.MaterialExpressionConstant3Vector,-300,-200,
                    constant=u.LinearColor(.014,.012,.011,1.)),props.MP_BASE_COLOR)
        output(node(u.MaterialExpressionConstant,-320,-95,r=.78),props.MP_ROUGHNESS)
        pin = u.CustomInput()
        pin.set_editor_property('input_name','Coordinates')
        # Integer longitudinal frequencies keep the 4 m repeat continuous.
        profile = node(u.MaterialExpressionCustom,-630,120,inputs=[pin],
                       output_type=u.CustomMaterialOutputType.CMOT_FLOAT1,code="""
float x = Coordinates.x, t = Coordinates.y * 6.2831853;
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
    if not skid and mode!=u.BlendMode.BLEND_OPAQUE:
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
            density = node(u.MaterialExpressionMultiply,-550,185)
            link(profile,density,'A')
            link(profile,density,'B')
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

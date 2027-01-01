"""Generate only the optional camera-glass material. Run via UE Python commandlet."""
import unreal as u

# One view-colour tap per covered fragment. UV0 gives bead-relative position,
# UV1 the XY radius in view fractions, vertex RGB the ageing, tail and shape.
# Colourless water deflects the image and concentrates light on one edge.
BEND = """
// Reserved negative radius identifies the swept blade. Coordinates run
// from the spindle out along the shoe, in units of glass height.
if (RadiusUV.x < 0.)
{
    float along = BeadXY.x;
    float crosswise = BeadXY.y;
    float aa = max(.0012,fwidth(crosswise)*.7);
    float arch = .012*sin(3.14159*saturate((along-.17)/.93));
    float rubber = max(max(.17-along,along-1.10),abs(crosswise)-.006);
    float steel = max(max(.21-along,along-1.07),abs(crosswise-arch)-.005);
    float arm = max(along-.64,abs(crosswise-.027+.023*along)-.009);
    float joint = length(float2((along-.62)*.56,crosswise-.010))-.015;
    float d = min(min(rubber,steel),min(arm,joint));
    float edge = smoothstep(-aa*1.7,-aa*.4,d);
    float gloss = smoothstep(-.003,.003,crosswise-arch);
    float value = .002+.008*gloss+.022*edge;
    return float4(0.,0.,-1.-value,1.-smoothstep(-aa,aa,d));
}
float2 p = BeadXY;
float tail = max(0.,-p.y);
float trail = Frame.g*8.;
p.x += .080*sin(3.2*p.y+Frame.b*6.283)*min(1.,tail);
p.y *= .90+.08*Frame.b;
float r = length(p);
float feather = clamp(fwidth(r),.10,.42);
float dome = 1.-smoothstep(1.-feather,1.+feather*.25,r);
float film = (1.-smoothstep(.04,.40,abs(p.x)))*smoothstep(.4,.9,tail)
             *(1.-smoothstep(trail*.3,trail+1.,tail))*saturate(trail);
float2 slope = lerp(float2(p.x*3.,.08),p,dome);
float2 displacement = -slope*RadiusUV*(1.1+min(r,1.)*.95);
float rim = smoothstep(.52,.98,r);
float glint = 1.-smoothstep(.02,.29,length((p+float2(.34,.52))*float2(.78,1.35)));
float lower = rim*saturate(p.y*.84+p.x*.15);
float response = lerp(.03-.10*abs(p.x),glint*.56+lower*.38+.03-.24*rim,dome);
return float4(displacement,response,Frame.r*max(dome*.80,film*.45));
"""

SHADE = """
if (Optics.z < -1.) return float3(.82,.92,1.)*(-1.-Optics.z);
float gain = max(0.,Optics.z);
float loss = min(0.,Optics.z);
float3 reflected = float3(.84,.93,1.) * gain;
return max(0.,Behind.rgb * (1.+loss) + reflected);
"""


def build():
    root = '/Game/Inspection/Effects'
    key = root + '/LensRain'
    edit = u.MaterialEditingLibrary
    assets = u.EditorAssetLibrary
    material = assets.load_asset(key) if assets.does_asset_exist(key) else (
        u.AssetToolsHelpers.get_asset_tools().create_asset('LensRain',root,u.Material,u.MaterialFactoryNew()))
    if not isinstance(material,u.Material) or material.get_path_name()!=key+'.LensRain':
        raise RuntimeError('Unexpected LensRain asset')
    edit.delete_all_material_expressions(material)
    material.set_editor_property('two_sided',True)
    material.set_editor_property('blend_mode',u.BlendMode.BLEND_TRANSLUCENT)
    material.set_editor_property('shading_model',u.MaterialShadingModel.MSM_UNLIT)
    material.set_editor_property('disable_depth_test',True)
    material.set_editor_property('translucency_pass',u.MaterialTranslucencyPass.MTP_AFTER_MOTION_BLUR)

    def node(kind,x,y,**parameters):
        result = edit.create_material_expression(material,kind,x,y)
        for field,value in parameters.items():
            result.set_editor_property(field,value)
        return result

    def link(source,target,slot=''):
        if not edit.connect_material_expressions(source,'',target,slot):
            raise RuntimeError(f'Cannot connect {source.get_name()} to {target.get_name()} {slot}')

    def custom(x,y,code,output,**inputs):
        pins = []
        for field in inputs:
            pin = u.CustomInput()
            pin.set_editor_property('input_name',field)
            pins.append(pin)
        expr = node(u.MaterialExpressionCustom,x,y,code=code,output_type=output,inputs=pins)
        for name,source in inputs.items():
            link(source,expr,name)
        return expr

    shape = custom(-1090,-80,BEND,u.CustomMaterialOutputType.CMOT_FLOAT4,
                   BeadXY=node(u.MaterialExpressionTextureCoordinate,-1510,-295),
                   RadiusUV=node(u.MaterialExpressionTextureCoordinate,-1510,-65,coordinate_index=1),
                   Frame=node(u.MaterialExpressionVertexColor,-1510,160))
    offset = node(u.MaterialExpressionComponentMask,-860,-245,r=True,g=True,b=False,a=False)
    opacity = node(u.MaterialExpressionComponentMask,-440,170,r=False,g=False,b=False,a=True)
    link(shape,offset)
    link(shape,opacity)
    scene = node(u.MaterialExpressionSceneColor,-670,-245,
                 input_mode=u.MaterialSceneAttributeInputMode.OFFSET_FRACTION)
    link(offset,scene)
    rgb = custom(-390,-180,SHADE,u.CustomMaterialOutputType.CMOT_FLOAT3,Behind=scene,Optics=shape)
    if not (edit.connect_material_property(rgb,'',u.MaterialProperty.MP_EMISSIVE_COLOR) and
            edit.connect_material_property(opacity,'',u.MaterialProperty.MP_OPACITY)):
        raise RuntimeError('Cannot connect LensRain outputs')
    edit.recompile_material(material)
    if not assets.save_loaded_asset(material,False):
        raise RuntimeError('Cannot save LensRain')
    print('TrackLabEffects material',material.get_path_name(),flush=True)


build()

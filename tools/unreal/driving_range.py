"""Generate TrackLab's first driving range with the installed Unreal editor.

This commandlet owns only the generated /Game/Inspection/Range assets.
"""
from pathlib import Path
import math
import unreal as u

ROOT = Path(u.Paths.convert_relative_path_to_full(u.Paths.project_dir())).parent
TARGET = '/Game/Inspection/Range'
V = u.Vector
edit = u.MaterialEditingLibrary
assets = u.EditorAssetLibrary
tools = u.AssetToolsHelpers.get_asset_tools()
levels = u.get_editor_subsystem(u.LevelEditorSubsystem)
actors = u.get_editor_subsystem(u.EditorActorSubsystem)
MP = u.MaterialProperty
cube = assets.load_asset('/Engine/BasicShapes/Cube')

# Pitch and yaw in degrees. The earlier sun put the whole apron in the shadow
# of the two-storey garages. Keep its angles for matched lighting comparisons.
GARAGE_SHADE_SUN = (-32., -117.)
PIT_STRAIGHT_SUN = (-36., -38.)
SUN = PIT_STRAIGHT_SUN


def load_texture(source, kind):
    path = TARGET + '/' + source.stem
    if not assets.does_asset_exist(path):
        task = u.AssetImportTask()
        task.filename = str(source)
        task.destination_path = TARGET
        task.automated = True
        task.replace_existing = False
        task.save = True
        tools.import_asset_tasks([task])
    tex = assets.load_asset(path)
    if not tex:
        raise RuntimeError(f'Missing texture {source.name}')
    if kind == 'cube' and not isinstance(tex, u.TextureCube):
        raise RuntimeError(f'Expected a TextureCube at {path}. Reimport {source.name} as a cubemap.')
    if kind == 'normal':
        tex.set_editor_property('srgb', False)
        tex.set_editor_property('compression_settings', u.TextureCompressionSettings.TC_NORMALMAP)
    if kind == 'masks':
        tex.set_editor_property('srgb', False)
        tex.set_editor_property('compression_settings', u.TextureCompressionSettings.TC_MASKS)
    assets.save_loaded_asset(tex, False)
    return tex


def material(name):
    key = TARGET + '/' + name
    m = assets.load_asset(key) if assets.does_asset_exist(key) else tools.create_asset(
        name, TARGET, u.Material, u.MaterialFactoryNew())
    edit.delete_all_material_expressions(m)
    return m


def node(m, kind, x, y, **properties):
    n = edit.create_material_expression(m, kind, x, y)
    for k, v in properties.items():
        n.set_editor_property(k, v)
    return n


def wire(a, b, slot, port=''):
    if not edit.connect_material_expressions(a, port, b, slot):
        raise RuntimeError(f'Cannot connect {port} to {slot}')


def output(n, prop, port=''):
    if not edit.connect_material_property(n, port, prop):
        raise RuntimeError(f'Cannot connect {port} to {prop}')


def save(m):
    edit.recompile_material(m)
    if not assets.save_loaded_asset(m, False):
        raise RuntimeError(m.get_name())
    return m


def finish(name, rgb, rough, metallic=0):
    m = material(name)
    output(node(m, u.MaterialExpressionConstant3Vector, -320, -200,
                constant=u.LinearColor(*rgb, 1)), MP.MP_BASE_COLOR)
    output(node(m, u.MaterialExpressionConstant, -320, 0, r=rough), MP.MP_ROUGHNESS)
    if metallic:
        output(node(m, u.MaterialExpressionConstant, -320, 160, r=metallic), MP.MP_METALLIC)
    return save(m)


APRON = """
// Local metres around each garage centre. Keep the aggregate, stains and
// slab variation anchored in world space so consecutive bays differ.
float x = TrackUV.x;
float y = frac(TrackUV.y * .125 + .5)*8.-4.;
float2 footprint = max(fwidth(TrackUV.xy),float2(.001,.001));
float aa = max(footprint.x,footprint.y);
float closeUp = 1.-smoothstep(.015,.09,aa);
float bay = Garages.r;
float grit = clamp((grain-.081)*15.,-1.,1.);
float mottled = saturate(.47+.25*grit+.18*drift.x+.16*drift.y);
float jointX = abs(frac((x+1.6)/3.2)-.5)*3.2;
float jointY = abs(frac((y+2.)*.25)-.5)*4.;
float d = min(jointX,jointY);
float seam = (1.-smoothstep(.003,.009+.6*aa,d))*saturate(.009/aa);
float grime = (1.-smoothstep(.01,.17,d))*(.13+.28*mottled);
float3 base = float3(.15,.146,.132)*(.63+.27*broad+.14*grit+.25*Rough.r);
base *= 1.-.65*seam-grime;

// Two wheel paths sweeping into the service box, with irregular edge pickup.
float entry = .44*(1.-smoothstep(.7,3.8,abs(y)));
float path = abs(x+.44-entry+.043*drift.y)-.805;
float distanceToTyre = abs(path)+.03*grit;
float rubbed = (1.-smoothstep(.05,.23,distanceToTyre))*(.33+.36*mottled);
float tread = (1.-smoothstep(.002,.009+aa,abs(frac(path*20.)-.5)*.05))*closeUp;
float lane = abs(abs(x+2.55+.05*drift.x)-.82);
float rubber = saturate(rubbed*(1.-.22*tread)+.28*(1.-smoothstep(.06,.32,lane)));
float2 stain = float2(x+.19*drift.x, y-1.08+.14*drift.y);
float oil = (1.-smoothstep(.11,.38,length(stain*float2(1.,.72))+.085*grit))*mottled*bay;
float drip = length(float2(x-.44+.06*drift.x,y-.55+.08*drift.y));
oil = saturate(oil+.8*bay*(1.-smoothstep(.025,.056+aa,drip+.012*grit))*closeUp);
base = lerp(base,float3(.019,.018,.016),rubber);
base = lerp(base,float3(.031,.022,.013),oil);
float gloss = clamp(Rough.g+.055*grit-.23*rubber-.45*oil,.17,.94);

// Scuffed corner brackets and a broken amber alignment stripe.
float2 mark = abs(float2(x,y));
float edge = min(max(abs(mark.x-1.62)-.052,abs(mark.y-2.27)-.51),
                 max(abs(mark.y-2.73)-.052,abs(mark.x-1.14)-.53));
float guide = max(abs(x+1.92)-.046,abs(frac(y*.5)-.5)*2.-.63);
float worn = bay*saturate(.78+.46*grit-.22*seam);
float paint = worn*(1.-smoothstep(-.5*aa,.5*aa,min(edge,guide)))*saturate(.14/aa);
base = lerp(base,guide<edge ? float3(.71,.34,.026) : float3(.61,.60,.52),paint);
gloss = lerp(gloss,.59,paint);

// Cast channel beside the shutters. Fade narrow grate slots into their
// average coverage before they become subpixel in a driving camera.
float drain = abs(x-4.25);
float iron = bay*(1.-smoothstep(.114,.122+aa,drain));
float socket = 1.-smoothstep(.083,.088+aa,drain);
float grate = abs(frac(y*16.)-.5)*.0625;
float slot = lerp(.46,1.-smoothstep(.012,.017+.35*aa,grate),closeUp)*socket;
float frame = 1.-smoothstep(.002,.005+aa,abs(drain-.104));
base *= 1.-.35*bay*(1.-smoothstep(.09,.31,drain))*(.5+mottled);
base = lerp(base,float3(.061,.067,.068)*(.72+.38*mottled+.8*frame-.69*slot),iron);
return float4(base,lerp(gloss,.47+.35*slot,iron));
"""


# The auxiliary mesh channels exist only on the editable road, not the shared
# venue road. Keep strip boundaries and repair silhouettes with WorkshopPaving.h.
WORKSHOP_LAYER = """
int3 packedRoad = (int3)round(255.*FinishCodes.rgb);
int whole = packedRoad.r%8, overrideCode = packedRoad.r/8;
int stripCode = packedRoad.g%4, venueCode = packedRoad.g/4;
float u = SectionUV.y;
int band = u< -1./3. ? 1 : u>1./3. ? 3 : 2;
bool painted = overrideCode!=0 && (stripCode==0 || stripCode==band);
int finish = painted ? overrideCode : whole;
float station = SectionUV.x;
int cellIndex = ((int)round(RepairUV.x)+(int)floor(station/36.))%251;
float phase = frac(station/36.)*36.;
float dressing = RepairUV.y;
float mineral = .5+.5*sin(p.x*1.52+p.y*1.91+dressing+drift.x*.54);
float shade = 1.+.055*(mineral-.5)+.07*sin(dressing*.63);
float3 asphalt = tint*shade*AsphaltScale;
tint = asphalt;
float edgeDist = 0.;
[branch] if (finish==4)
{
    int key = cellIndex*37+(packedRoad.b+venueCode*256)*17;
    float across = painted && stripCode!=0 ? 3.*u-2.*(band-2) : u;
    float along = (phase-(12+(key%197)*(key%113)%251%12))/(3+key%5);
    float side = (across-(key%11-5)*.11)/(.18+.04*(key%6))-along*(key%7-3)*.10;
    float x=abs(along), y=abs(side);
    switch (key/11%7)
    {
        case 0: edgeDist=max(x*.63,y*2.7); break;
        case 1: edgeDist=max(x,abs(side+(along<.14 ? .51 : -.36))*.87); break;
        case 2: edgeDist=along*along*2.4+side*side*1.6; break;
        case 3: edgeDist=min(max(x*1.24,y),max(abs(along-.68)*2.,abs(side-.55)*1.75)); break;
        case 4: edgeDist=max(x*.74,abs(across-(key%3-1)*.52)*1.67); break;
        case 5: edgeDist=max(x*.9,abs(y-.86)*2.65); break;
        default: edgeDist=max(abs(along+.13*side),y+x*x*(.25+.09*(key%6))); break;
    }
    finish = edgeDist<1. ? 4 : 3;
}
if (finish==2) { tint*=float3(.51,.56,.63); gloss-=.075*(1.-puddle); }
if (finish==3) { tint=tint*float3(1.47,1.39,1.33)+.026*(1.-.6*puddle); gloss+=.045*(1.-puddle); }
if (finish==4) { tint*=float3(.44,.45,.48); gloss-=.09*(1.-puddle); }
float seal = 1.-smoothstep(.012,.065+footprint,abs(edgeDist-1.));
tint*=1.-.42*seal*saturate(.07/max(.001,footprint));
if (finish==5)
{
    float joint = min(abs(TrackUV.x),abs(station-6.*round(station/6.)));
    float seam = (1.-smoothstep(.012,.032+footprint,joint))*saturate(.064/max(.001,footprint));
    float aggregate = .164+.115*broad+.065*min(grain,1.)-.18*rubber;
    tint = float3(1.02,1.,.945)*aggregate*shade*(1.-.64*seam)*(1.-.51*puddle)+dry*.35;
    gloss = lerp(.77-.08*rubber,.14,puddle);
}
return float4(tint,saturate(gloss));
"""


def surface_layer(m, colour, rough, xy, road, apron, workshop=False):
    # World metres give continuous aggregate at junctions. UV0 gives signed
    # distance across the pavement and a four-metre longitudinal repeat.
    code = """
float2 p = GroundXY.xy * 0.01;
float grain = dot(Albedo.rgb, float3(0.23,0.64,0.13));
float2 drift = float2(sin(p.y*0.117)+sin(p.x*0.34),cos(p.x*0.19)+sin(p.y*0.47));
float broad = 0.5+0.25*sin(p.x*0.73+p.y*0.56+drift.x)+0.25*sin(p.y*0.32-p.x*0.29+drift.y);
"""
    if apron:
        code += APRON
    elif road:
        code += """
float offset = TrackUV.x;
float bend = 1.65*sin(p.x*0.053+p.y*0.041)+0.85*sin(p.x*0.023-p.y*0.081);
float lane = abs(offset-bend);
float contactDistance = abs(lane-0.84+0.025*drift.x);
float rubber = 0.21*(1-smoothstep(0.02,0.49,contactDistance))+0.19*(1-smoothstep(0.95,2.1,lane));
float join = abs(abs(offset)-3.05+0.015*drift.y);
float groove = (1-smoothstep(0.0,0.025+fwidth(join),join))*saturate(0.09/max(fwidth(join),0.001));
float edge = smoothstep(4.0,6.0,abs(offset));
float scatter = smoothstep(0.35,0.66,broad+0.8*grain);
// Warped 3.4 m and 1.3 m basins. The lane-width sine bands in the dry
// colour layer would otherwise become stripes when remapped to gloss.
// Anchor in world metres so the two layouts agree through the junctions.
float puddle = 0.;
float footprint = max(length(ddx(p)),length(ddy(p)));
[branch] if (Water > 0.)
{
    float2 at = p + .82*drift;
    float basins = .5;
    [unroll] for (int layer=0; layer<2; ++layer)
    {
        float2 q = layer==0 ? .259*at+.141*float2(at.y,-at.x) :
                              .517*at+.559*float2(-at.y,at.x)+float2(72.3,-31.7);
        // Interpolate four deterministic cell heights without a noise texture.
        int2 cell = int2(floor(q));
        uint4 h = asuint(cell.x)+65537u*asuint(cell.y)+uint4(0u,1u,65537u,65538u);
        h = (h ^ (h >> 16u))*0x7feb352du;
        h = (h ^ (h >> 15u))*0x846ca68bu;
        float4 v = float4(h >> 8u)*(1./16777216.);
        float2 t = frac(q);
        t = t*t*(3.-2.*t);
        float2 row = lerp(v.xz,v.yw,t.x);
        float width = layer==0 ? 3.4 : 1.3;
        float weight = (layer==0 ? .62 : .38)*(1.-smoothstep(.25*width,width,footprint));
        basins += weight*(lerp(row.x,row.y,t.y)-.5);
    }
    float pools = smoothstep(.35,.76,basins+.6*grain);
    puddle = saturate(Water*(.62+.30*pools+.10*edge-.24*rubber));
    broad = lerp(broad,basins,Water);
    scatter = lerp(scatter,pools,Water);
}
float3 dry = Albedo.rgb*float3(0.61,0.66,0.71)*(0.55+0.19*broad-0.33*rubber-0.23*groove);
dry += float3(0.018,0.013,0.007)*edge*scatter;
float3 tint = dry*(1-0.54*puddle);
float gloss = lerp(clamp(Rough.g-0.14*rubber,0.52,0.96),0.115,puddle);
return float4(tint,gloss);
"""
    else:
        code += """
float2 bend = float2(sin(p.x*.008+p.y*.016),sin(p.y*.039-p.x*.012));
float field = 0.5 + .21*sin(p.x*.034+2.7*bend.y) + .17*cos(p.y*.055+1.3*bend.x)
                  + .12*sin(p.x*.08-p.y*.09+1.9*bend.x+.68*drift.x);
float mottling = lerp(broad,field,smoothstep(.04,.44,length(fwidth(p))));
float strip = 0.5 + 0.5 * tanh(3.0*sin(p.x*.31+p.y*.057+.38*bend.x));
float3 tint = lerp(float3(.105,.32,.147),float3(.40,.81,.39),field);
return float4(Albedo.rgb*tint*(.62+.13*mottling+.048*strip),clamp(Rough.g,0.65,0.98));
"""
    pairs = [('Albedo',colour),('Rough',rough),('GroundXY',xy)]
    if road or apron:
        pairs.append(('TrackUV',node(m,u.MaterialExpressionTextureCoordinate,-490,620)))
    if apron:
        pairs.append(('Garages',node(m,u.MaterialExpressionVertexColor,-490,820)))
    elif road:
        pairs.append(('Water',node(m,u.MaterialExpressionScalarParameter,-490,820,
                                   parameter_name='Wetness',default_value=0.)))
    if workshop:
        code = code.replace('return float4(tint,gloss);', WORKSHOP_LAYER)
        pairs.extend([
            ('SectionUV',node(m,u.MaterialExpressionTextureCoordinate,-490,1000,coordinate_index=1)),
            ('RepairUV',node(m,u.MaterialExpressionTextureCoordinate,-490,1180,coordinate_index=2)),
            ('FinishCodes',node(m,u.MaterialExpressionVertexColor,-490,1360)),
            ('AsphaltScale',node(m,u.MaterialExpressionScalarParameter,-490,1540,
                                 parameter_name='AsphaltScale',default_value=.225)),
        ])
    inputs = []
    for key,_ in pairs:
        pin = u.CustomInput()
        pin.set_editor_property('input_name',key)
        inputs.append(pin)
    layer = node(m,u.MaterialExpressionCustom,-190,-200,code=code,inputs=inputs,
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT4)
    for key,value in pairs:
        wire(value,layer,key)
    for rgb,prop in ((True,MP.MP_BASE_COLOR),(False,MP.MP_ROUGHNESS)):
        mask = node(m,u.MaterialExpressionComponentMask,45,-240 if rgb else -60,
                    r=rgb,g=rgb,b=rgb,a=not rgb)
        wire(layer,mask,'')
        if rgb and not (road or apron):
            shaded = node(m,u.MaterialExpressionMultiply,315,-210)
            wire(mask,shaded,'A')
            wire(node(m,u.MaterialExpressionVertexColor,30,-460),shaded,'B')
            output(shaded,prop)
        else:
            output(mask,prop)


def ground(name, source, width_cm):
    # World coordinates keep adjoining sections and differently scaled pieces aligned.
    m = material(name)
    workshop = name=='WorkshopRoad'
    apron = name == 'PitApron'
    pos = node(m, u.MaterialExpressionWorldPosition, -1280, -180)
    mask = node(m, u.MaterialExpressionComponentMask, -1030, -180, r=True, g=True, b=False, a=False)
    wire(pos, mask, '')
    uv = node(m, u.MaterialExpressionMultiply, -800, -180, const_b=1.0/width_cm)
    wire(mask, uv, 'A')
    for idx, (suffix, kind, sampler, channel, dest) in enumerate((
        ('diff', 'color', 'SAMPLERTYPE_COLOR', '', MP.MP_BASE_COLOR),
        ('arm', 'masks', 'SAMPLERTYPE_MASKS', 'G', MP.MP_ROUGHNESS),
        ('nor_dx', 'normal', 'SAMPLERTYPE_NORMAL', '', MP.MP_NORMAL),
    )):
        if workshop:
            tex = assets.load_asset(f'{TARGET}/{source}_{suffix}_2k')
            if not tex:
                raise RuntimeError('Prepare the shared range textures before the workshop material.')
        else:
            tex = load_texture(ROOT/'.tools/polyhaven-review'/f'{source}_{suffix}_2k.jpg', kind)
        sample = node(m, u.MaterialExpressionTextureSample, -480, idx*300-300,
                      texture=tex, sampler_type=getattr(u.MaterialSamplerType, sampler))
        wire(uv, sample, 'UVs')
        if kind == 'color':
            albedo = sample
        elif kind == 'masks':
            surface_layer(m,albedo,sample,mask,name=='TrackSurface' or workshop,apron,workshop)
        elif apron:
            # Compressed DX normals are already signed. Soften their relief
            # for a broom-finished slab without changing texture import flags.
            softened = node(m,u.MaterialExpressionMultiply,-195,340)
            wire(sample,softened,'A')
            wire(node(m,u.MaterialExpressionConstant3Vector,-470,460,
                      constant=u.LinearColor(.34,.34,1.,1.)),softened,'B')
            unit = node(m,u.MaterialExpressionNormalize,80,330)
            wire(softened,unit,'')
            output(unit,MP.MP_NORMAL)
        else:
            output(sample, dest, channel)
    return save(m)


def contact_material():
    # A local, soft reduction of ambient bounce underneath the chassis and
    # loaded contact patches. Directional shadows still come from the sun.
    m = material('Underside')
    m.set_editor_property('material_domain',u.MaterialDomain.MD_DEFERRED_DECAL)
    m.set_editor_property('blend_mode',u.BlendMode.BLEND_TRANSLUCENT)
    output(node(m,u.MaterialExpressionConstant3Vector,-300,-160,
                constant=u.LinearColor(.001,.001,.002,1.)),MP.MP_BASE_COLOR)
    pin = u.CustomInput()
    pin.set_editor_property('input_name','Coordinates')
    core = u.CustomInput()
    core.set_editor_property('input_name','Core')
    shape = node(m,u.MaterialExpressionCustom,-300,70,inputs=[pin,core],
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT1,
                 code="""
float2 q = abs(Coordinates.xy*2.-1.);
float2 sq = q*q;
return .83*(1.-smoothstep(Core,.97,sqrt(dot(sq,sq))));
""")
    wire(node(m,u.MaterialExpressionTextureCoordinate,-590,70),shape,'Coordinates')
    wire(node(m,u.MaterialExpressionScalarParameter,-590,220,
              parameter_name='ContactCore',default_value=.06),shape,'Core')
    output(shape,MP.MP_OPACITY)
    return save(m)


def workshop_caps():
    """TrackLab's original MIT barrier crowns from tools/blender/Barriers/caps.py."""
    folder = TARGET + '/Caps/StaticMeshes/'
    if not all(assets.does_asset_exist(folder + part) for part in ('Tyre', 'Module')):
        task = u.AssetImportTask()
        task.filename = str(ROOT / 'Assets/Barriers/Caps.glb')
        task.destination_path = TARGET
        task.automated = True
        task.replace_existing = False
        task.save = True
        tools.import_asset_tasks([task])
    for part in ('Tyre', 'Module'):
        mesh = assets.load_asset(folder + part)
        if not isinstance(mesh, u.StaticMesh):
            raise RuntimeError(f'Missing barrier crown {part}')
        box = mesh.get_bounding_box()
        if not (95 < box.max.x - box.min.x < 101 and 95 < box.max.y - box.min.y < 101 and
                9 < box.max.z < 12 and -5 < box.min.z < -3):
            raise RuntimeError(f'Unexpected scale or orientation on {part}')
        print('TrackLabCap', part, mesh.get_path_name(), flush=True)
    # COLOR_0 contains the graded rim, inner rubber and moulded recess.
    usage = u.MaterialUsage.MATUSAGE_INSTANCED_STATIC_MESHES
    for name, tint, roughness in (
            ('WorkshopRubber', (.105, .112, .124), .80),
            ('WorkshopModuleRed', (.590, .042, .032), .54),
            ('WorkshopModuleWhite', (.866, .866, .726), .57)):
        m = material(name)
        edit.set_base_material_usage(m, usage, True)
        paint = node(m, u.MaterialExpressionMultiply, -260, -220)
        wire(node(m, u.MaterialExpressionVertexColor, -610, -300), paint, 'A')
        wire(node(m, u.MaterialExpressionConstant3Vector, -610, -100,
                  constant=u.LinearColor(*tint, 1)), paint, 'B')
        output(paint, MP.MP_BASE_COLOR)
        output(node(m, u.MaterialExpressionConstant, -260, 100, r=roughness), MP.MP_ROUGHNESS)
        save(m)
        if not edit.has_material_usage(m, usage):
            raise RuntimeError(f'Missing instancing on {name}')



def workshop_kerbs():
    """Metre-based paint for the Workshop. Section 3 keeps its collision mesh."""
    m = material('WorkshopKerbs')
    sources = {
        'Ribbon': node(m, u.MaterialExpressionTextureCoordinate, -940, -650),
        'VenueTint': node(m, u.MaterialExpressionVertexColor, -940, -490),
    }
    for i, (name, rgb) in enumerate((('Stripe', (.87, .03, .02)), ('Band', (.97, .93, .83)),
                                     ('Accent', (1., .69, .03)))):
        sources[name] = node(m, u.MaterialExpressionVectorParameter, -940, -300+200*i,
                             parameter_name=name, default_value=u.LinearColor(*rgb, 1))
    for i, name in enumerate(('KerbPattern', 'Emblem', 'Airfield', 'Wetness')):
        sources[name] = node(m, u.MaterialExpressionScalarParameter, -940, 300+150*i,
                             parameter_name=name, default_value=-1. if name == 'Emblem' else 0.)
    pins = []
    for key in sources:
        arg = u.CustomInput()
        arg.set_editor_property('input_name', key)
        pins.append(arg)
    paint = node(m, u.MaterialExpressionCustom, -440, 0, inputs=pins,
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT4, code="""
// Editor/KerbPaint.cs and Scenery/CircuitWorld.cs. Eight and twelve metre
// repeats, always phased from the first apex. Fade fine detail by footprint.
float s = Ribbon.y, x = Ribbon.x;
float px = max(.01, max(length(ddx(Ribbon)), length(ddy(Ribbon))));
float aa = min(.40, px*.5);
float station = frac(s/12.)*12.;
float badge = frac(s/8.)*8.-2.;
float3 rgb = VenueTint.rgb;
if (KerbPattern < .5)
{
    float d = abs(badge)-2.;
    rgb = lerp(Band.rgb, Stripe.rgb, smoothstep(-aa,aa,d));
    rgb = lerp(rgb, .5*(Stripe.rgb+Band.rgb), smoothstep(1.,5.,px));
}
else if (KerbPattern < 1.5)
{
    float3 block = station<4. ? Stripe.rgb : (station<8. ? Band.rgb : Accent.rgb);
    float3 next = station<4. ? Band.rgb : (station<8. ? Accent.rgb : Stripe.rgb);
    rgb = lerp(block,next,smoothstep(4.-aa*2.,4.,frac(station*.25)*4.));
    rgb = lerp(rgb,(Stripe.rgb+Band.rgb+Accent.rgb)/3.,smoothstep(1.,5.,px));
    badge=station-10.;
}
else if (KerbPattern < 2.5)
{
    float tick = abs(frac((station+.325)/1.5)*1.5-.75);
    float bars = (1.-smoothstep(.425-aa,.425+aa,tick))*step(station,6.);
    badge=station-8.5;
    float panel = 1.-smoothstep(1.5-aa,1.5+aa,abs(badge));
    rgb = lerp(lerp(Band.rgb,Stripe.rgb,bars),Accent.rgb,panel);
    rgb = lerp(rgb,(Stripe.rgb*3.4+Band.rgb*5.6+Accent.rgb*3.)/12.,smoothstep(.32,1.8,px));
}
[branch] if (Emblem>=0. && px<.38)
{
    float2 uv = float2(badge,x);
    float mark = max(abs(abs(badge+x*.42)-.31)-.18,abs(x)-.70);
    if (Emblem==1.) mark = max(abs(badge+abs(x)-.35)-.18,abs(x)-.70);
    if (Emblem==2.) mark = abs(abs(badge)+abs(x)-.55)-.16;
    if (Emblem==3.) mark = max(abs(badge+x*.75-sign(x)*.18)-.21,abs(x)-.70);
    if (Emblem==4.) { float2 pair = abs(uv-sign(badge+x)*.31)-.30; mark = max(pair.x,pair.y); }
    if (Emblem==5.) mark = abs(length(uv)-.51)-.15;
    float edge=max(.01,px*.4);
    float3 ink=dot(rgb,float3(.21,.72,.07))>.55 ? float3(.005,.007,.013) : float3(.96,.96,.96);
    rgb=lerp(rgb,ink,(1.-smoothstep(-edge,edge,mark))*(1.-smoothstep(.11,.38,px)));
}
[branch] if (Airfield>.5 && px<.2)
{
    float joint = abs(frac((s+.75)/1.5)*1.5-.75);
    float bolt = length(float2(abs(x)-.91,joint-.16));
    float detail = 1.-smoothstep(.04,.2,px);
    rgb *= 1.-.52*detail*(1.-smoothstep(.012,.036,joint));
    rgb = lerp(rgb,float3(.024,.027,.039),detail*(1.-smoothstep(.045,.07,bolt)));
    rgb += detail*.48*(1.-smoothstep(.021,.036,bolt));
}
float rib = sin(s*16.)*(1.-smoothstep(.02,.24,px));
return float4(saturate(rgb*(1.+.045*rib)*(1.-.18*Wetness)),.79-.38*Wetness-.04*rib);
""")
    for name, source in sources.items():
        wire(source, paint, name)
    for prop, channels in ((MP.MP_BASE_COLOR, 'rgb'), (MP.MP_ROUGHNESS, 'a')):
        part = node(m, u.MaterialExpressionComponentMask, -120, -150 if channels=='rgb' else 0,
                    **{k: k in channels for k in 'rgba'})
        wire(paint, part, '')
        output(part, prop)
    return save(m)


def workshop_gravel():
    """Generated aggregate. The coloured vertex fallback uses the same base tones."""
    m = material('WorkshopGravel')
    pins = []
    for key in ('GroundCM', 'TrackUV', 'Wetness'):
        arg = u.CustomInput()
        arg.set_editor_property('input_name', key)
        pins.append(arg)
    field = node(m, u.MaterialExpressionCustom, -440, 0, inputs=pins,
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT4, code="""
// Fade pebble relief first, then rake lines. No moving noise at long range.
float2 p = GroundCM.xy * .01;
float px = max(length(ddx(p)),length(ddy(p)));
float spread = .047*sin(dot(p,float2(.78,.32)))+.032*cos(dot(p,float2(-1.61,1.08)));
float groove = (TrackUV.x + .028*sin(dot(p,float2(1.13,.97)))) * 32.;
float furrow = .072*cos(groove)*(1.-smoothstep(.02,.11,px));
float grain = 1.+spread+furrow;
float2 slope = float2(0.,-.63*furrow);
float nearRock = 1.-smoothstep(.006,.045,px);
[branch] if (nearRock>.001)
{
    float2 q = p*float2(28.,33.);
    float2 cell = floor(q), f = frac(q);
    float best = 8., shade = 0.;
    float2 delta = float2(0.,0.);
    [unroll] for (int j=-1;j<=1;++j)
    [unroll] for (int i=-1;i<=1;++i)
    {
        float2 id = cell+float2(i,j);
        float3 h = frac(id.xyx*float3(.1031,.1030,.0973));
        h += dot(h,h.yzx+33.33);
        h = frac((h.xxy+h.yzz)*h.zyx);
        float2 a = f-float2(i,j)-(.16+.68*h.xy);
        float d = dot(a,a);
        if (d<best) { best=d; delta=a; shade=h.z; }
    }
    float core = 1.-smoothstep(.055,.31,best);
    grain *= lerp(1.,.51+core*(.35+.60*shade),nearRock);
    slope += .93*nearRock*core*delta;
}
float wet = saturate(Wetness);
return float4(grain*(1.-.41*wet),slope,clamp(.85+.07*spread-.28*wet,.48,.96));
""")
    wire(node(m, u.MaterialExpressionWorldPosition, -830, -200), field, 'GroundCM')
    wire(node(m, u.MaterialExpressionTextureCoordinate, -830, 0), field, 'TrackUV')
    wire(node(m, u.MaterialExpressionScalarParameter, -830, 200,
              parameter_name='Wetness', default_value=0.), field, 'Wetness')

    def mask(y, **channels):
        part = node(m, u.MaterialExpressionComponentMask, -120, y,
                    **{k: channels.get(k, False) for k in 'rgba'})
        wire(field, part, '')
        return part

    base = node(m, u.MaterialExpressionMultiply, 240, -240)
    wire(node(m, u.MaterialExpressionVertexColor, -120, -440), base, 'A')
    wire(mask(-220, r=True), base, 'B')
    output(base, MP.MP_BASE_COLOR)
    normal = node(m, u.MaterialExpressionAppendVector, 230, 0)
    wire(mask(0, g=True, b=True), normal, 'A')
    wire(node(m, u.MaterialExpressionConstant, -120, 110, r=1.), normal, 'B')
    unit = node(m, u.MaterialExpressionNormalize, 470, 0)
    wire(normal, unit, '')
    output(unit, MP.MP_NORMAL)
    output(mask(250, a=True), MP.MP_ROUGHNESS)
    return save(m)


def workshop_water():
    """Lit, depth-tinted water. Use metre UVs so adjacent triangles share waves."""
    m = material('WorkshopWater')
    tint = node(m,u.MaterialExpressionVertexColor,-810,-290)
    output(tint,MP.MP_BASE_COLOR)
    inputs = []
    for key in ('Metres','Seconds','Shelter','Rain'):
        pin = u.CustomInput()
        pin.set_editor_property('input_name',key)
        inputs.append(pin)
    field = node(m,u.MaterialExpressionCustom,-290,50,inputs=inputs,
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT4,code="""
float2 p = Metres.xy;
float pixel = max(length(ddx(p)),length(ddy(p)));
float chop = saturate(Shelter);
float t = Seconds;
float2 d = float2(.91,.4146), crossWind = float2(.34,-.9404);
float nearWave = 1.-smoothstep(.20,.75,pixel);
float fineWave = 1.-smoothstep(.035,.17,pixel);
float2 slope = .069*d*cos(dot(p,d)*2.65-t*2.7)*nearWave;
slope += .038*crossWind*cos(dot(p,crossWind)*10.8-t*5.7)*fineWave;
slope += .017*d*sin(dot(p,d)*21.6-t*9.1)*fineWave;
// The bank shelters wind chop. Raindrops still reach sheltered water.
slope *= chop;
float rings = Rain*(1.-smoothstep(.025,.15,pixel));
if (rings > .001)
{
    // Jitter one impact per cell. Keep its radius within the cell so
    // neighbouring ripples have no cut edges or cross-tile discontinuities.
    float2 q = p*1.35;
    float2 cell = floor(q);
    float3 h = frac(cell.xyx*float3(.1031,.1030,.0973));
    h += dot(h,h.yzx+33.33);
    h = frac((h.xxy+h.yzz)*h.zyx);
    float2 delta = frac(q)-(.34+.32*h.xy);
    float r = length(delta);
    float age = frac(t*1.73+h.z);
    float band = r-.30*age;
    // Broaden the crest at grazing angles before the wave becomes subpixel.
    float frequency = clamp(2.25/max(.001,1.35*pixel),22.,95.);
    float spread = max(128.,.073*frequency*frequency);
    slope += rings*.18*delta/max(.004,r)*sin(frequency*band)
           * exp2(-spread*band*band)*age*(1.-age)*4.*(1.-smoothstep(.28,.335,r));
}
float3 n = normalize(float3(slope,1.));
return float4(n,.12+.12*chop+.015*Rain+.09*(1.-nearWave));
""")
    wire(node(m,u.MaterialExpressionTextureCoordinate,-790,-80),field,'Metres')
    wire(node(m,u.MaterialExpressionTime,-790,80),field,'Seconds')
    wire(tint,field,'Shelter','A')
    wire(node(m,u.MaterialExpressionScalarParameter,-790,250,
              parameter_name='Rain',default_value=0.),field,'Rain')
    for normal,prop in ((True,MP.MP_NORMAL),(False,MP.MP_ROUGHNESS)):
        mask = node(m,u.MaterialExpressionComponentMask,10,20 if normal else 190,
                    r=normal,g=normal,b=normal,a=not normal)
        wire(field,mask,'')
        output(mask,prop)
    return save(m)


def circuit_sky():
    """Blend the visible hemisphere with the same CC0 HDRI used by the skylight."""
    sky = assets.load_asset(TARGET+'/farmland_overcast_2k')
    afternoon = assets.load_asset(TARGET+'/zwartkops_curve_afternoon_2k')
    if not sky or not afternoon:
        raise RuntimeError('Prepare the shared overcast and afternoon light probes first.')
    m = material('WeatherSky')
    m.set_editor_property('shading_model', u.MaterialShadingModel.MSM_UNLIT)
    m.set_editor_property('two_sided', True)
    m.set_editor_property('is_sky', True)
    # Sample above the photographed hedgerow. The venue supplies the skyline.
    pin = u.CustomInput()
    pin.set_editor_property('input_name', 'ToEye')
    direction = node(m,u.MaterialExpressionCustom,-840,120,inputs=[pin],
        output_type=u.CustomMaterialOutputType.CMOT_FLOAT3,
        code='float3 d=-ToEye; d.z=max(.13,d.z+.13); return normalize(d);')
    wire(node(m,u.MaterialExpressionCameraVectorWS,-1080,120),direction,'ToEye')
    sample = node(m,u.MaterialExpressionTextureSample,-610,120,texture=sky,
                  sampler_type=u.MaterialSamplerType.SAMPLERTYPE_LINEAR_COLOR)
    wire(direction,sample,'UVs')
    radiance = node(m,u.MaterialExpressionMultiply,-390,110,const_b=.48)
    wire(sample,radiance,'A')
    # The Range has no SkyAtmosphere. Use its photographed backdrop as
    # the clear endpoint only while the borrowed dome is transitioning.
    cover = node(m,u.MaterialExpressionScalarParameter,-970,380,
                 parameter_name='CloudCover',default_value=0.)
    pins = []
    for key in ('ToEye','SkyLightValue','Afternoon','RangeView','Cover'):
        pin = u.CustomInput()
        pin.set_editor_property('input_name',key)
        pins.append(pin)
    clear = node(m,u.MaterialExpressionCustom,-440,-220,inputs=pins,
        output_type=u.CustomMaterialOutputType.CMOT_FLOAT3,code="""
float3 d = -ToEye;
float3 dx = ddx(d), dy = ddy(d);
[branch] if (RangeView > .5 && Cover < 1.)
    return TextureCubeSampleGrad(Afternoon,AfternoonSampler,d,dx,dy).rgb;
return SkyLightValue;
""")
    wire(node(m,u.MaterialExpressionCameraVectorWS,-1080,-650),clear,'ToEye')
    wire(node(m,u.MaterialExpressionSkyAtmosphereViewLuminance,-1080,-510),clear,'SkyLightValue')
    wire(node(m,u.MaterialExpressionTextureObject,-1080,-390,texture=afternoon,
              sampler_type=u.MaterialSamplerType.SAMPLERTYPE_LINEAR_COLOR),clear,'Afternoon')
    wire(node(m,u.MaterialExpressionScalarParameter,-1080,-215,
              parameter_name='RangeView',default_value=0.),clear,'RangeView')
    wire(cover,clear,'Cover')
    mix = node(m,u.MaterialExpressionLinearInterpolate,-180,0)
    wire(clear,mix,'A')
    wire(radiance,mix,'B')
    wire(cover,mix,'Alpha')
    output(mix,MP.MP_EMISSIVE_COLOR)
    return save(m)


def sky_material(hdr):
    m = material('AfternoonSky')
    m.set_editor_property('shading_model', u.MaterialShadingModel.MSM_UNLIT)
    m.set_editor_property('two_sided', True)
    m.set_editor_property('is_sky', True)
    direction = node(m, u.MaterialExpressionCameraVectorWS, -1120, 0)
    reverse = node(m, u.MaterialExpressionMultiply, -860, 0, const_b=-1.0)
    wire(direction, reverse, 'A')
    sample = node(m, u.MaterialExpressionTextureSample, -550, 0, texture=hdr,
                  sampler_type=u.MaterialSamplerType.SAMPLERTYPE_LINEAR_COLOR)
    wire(reverse, sample, 'UVs')
    output(sample, MP.MP_EMISSIVE_COLOR)
    return save(m)


def spawn(kind, xyz, rotation=None):
    a = actors.spawn_actor_from_class(kind, V(*xyz), rotation or u.Rotator())
    if not a:
        raise RuntimeError(f'Failed to spawn {kind}')
    a.set_editor_property('tags',['RangeGenerated'])
    return a


def box(xyz, size, mat, label, collision=False, shape=cube, yaw=0.):
    actor = spawn(u.StaticMeshActor, xyz, u.Rotator(yaw=yaw))
    mesh = actor.static_mesh_component
    mesh.set_static_mesh(shape)
    actor.set_actor_label(label)
    actor.set_actor_scale3d(V(*(v/100 for v in size)))
    mesh.set_material(0, mat)
    if not collision:
        actor.set_actor_enable_collision(False)
        mesh.set_collision_profile_name('NoCollision')
        mesh.set_collision_enabled(u.CollisionEnabled.NO_COLLISION)
    return mesh


def build():
    path = TARGET+'/DrivingRange'
    if assets.does_asset_exist(path):
        if not levels.load_level(path):
            raise RuntimeError('Cannot reopen generated level')
        for obj in actors.get_all_level_actors():
            if obj.actor_has_tag('RangeGenerated'):
                actors.destroy_actor(obj)
    elif not levels.new_level(path):
        raise RuntimeError('Could not create the range')
    road = ground('TrackSurface', 'asphalt_01', 210)
    ground('WorkshopRoad', 'asphalt_01', 210)
    workshop_water()
    workshop_kerbs()
    workshop_gravel()
    workshop_caps()
    ground('PitApron', 'asphalt_01', 137)
    contact_material()
    turf = ground('TrackVerge', 'grass_ground', 320)
    chalk = finish('WarmWhite', (.78,.755,.7), .68)
    dark = finish('Graphite', (.028,.034,.045), .62)
    red = finish('SignalRed', (.68,.033,.011), .49)
    mint = finish('TrackMint', (.048,.48,.384), .44)
    concrete = finish('Concrete', (.37,.35,.31), .82)
    steel = finish('Steel', (.42,.415,.391), .40, .72)
    hdr = load_texture(ROOT/'.tools/asset-intake/environment/zwartkops_curve_afternoon/zwartkops_curve_afternoon_2k.hdr', 'cube')
    load_texture(ROOT/'.tools/asset-intake/environment/farmland_overcast/farmland_overcast_2k.hdr', 'cube')
    circuit_sky()
    sky = box((0,0,0), (1800000,)*3, sky_material(hdr), 'Afternoon', shape=assets.load_asset('/Engine/BasicShapes/Sphere'))
    sky.set_cast_shadow(False)
    light = spawn(u.SkyLight, (0,0,700))
    lc = light.get_component_by_class(u.SkyLightComponent)
    lc.set_mobility(u.ComponentMobility.MOVABLE)
    lc.set_editor_property('source_type', u.SkyLightSourceType.SLS_SPECIFIED_CUBEMAP)
    lc.set_editor_property('cubemap', hdr)
    lc.set_editor_property('intensity', .72)
    lc.set_editor_property('lower_hemisphere_is_black', False)
    sun = spawn(u.DirectionalLight, (0,0,950), u.Rotator(pitch=SUN[0], yaw=SUN[1]))
    sc = sun.get_component_by_class(u.DirectionalLightComponent)
    sc.set_mobility(u.ComponentMobility.MOVABLE)
    sc.set_editor_property('intensity', 10.0)
    sc.set_editor_property('cast_shadows', True)
    sc.set_editor_property('cast_dynamic_shadows', True)
    sc.set_editor_property('dynamic_shadow_distance_movable_light', 26000.)
    sc.set_editor_property('dynamic_shadow_cascades', 4)
    sc.set_editor_property('contact_shadow_length', .015)
    print('TrackLabRange sun', sun.get_actor_rotation(), sc.get_editor_property('intensity'))
    sc.set_editor_property('light_color', u.Color(255,235,207,255))
    sc.set_editor_property('light_source_angle', 1.55)
    spawn(u.PlayerStart, (-3500,0,140))
    box((0,0,-12), (36000,1800,24), road, 'Test straight', True)
    box((0,0,-39), (78000,67000,74), turf, 'Infield', True)
    for side in (-1,1):
        box((0,side*825,.055),(36000,13,.1),chalk,'Edge line')
        box((0,side*865,.065),(36000,52,.1),mint,'Apron')
        box((0,side*3000,38),(35500,36,82),concrete,'Pit wall',True)
        box((0,side*3000,85),(35500,38,12),dark,'Cap')
        for i in range(-17,18):
            x = i*1000
            box((x,side*760,.16),(10,95,.1),chalk,'Range tick')
            box((x,side*3000,205),(7,7,246),steel,'Fence post')
            if i%5==0:
                box((x,side*2973,132),(60,5,80),red,'Marker')
        for z in [111,191,316]:
            box((0,side*3000,z),(35500,3,3),steel,'Fence cable')
        for i in range(-22,22):
            box((i*160,side*939,1.3),(160,78,6),red if i%2 else chalk,'Kerb')
    for x in range(-16000,16000,900):
        box((x,475,.095),(350,12,.1),chalk,'Lane mark')
    for i in range(10):
        x = i*790-4000
        box((x,4080,218),(788,1120,440),concrete,'Service bay')
        box((x,3510,180),(687,32,356),dark,'Shutter')
        box((x,3494,348),(684,14,24),red if i%3==0 else mint,'Bay colour')
        box((x,3960,475),(792,1520,70),dark,'Canopy')
    if not levels.save_current_level():
        raise RuntimeError('Cannot save range')
    print('TrackLabRange ready')


options = u.SystemLibrary.get_command_line().lower().split()
if '-tracklabskyonly' in options:
    circuit_sky()
    print('TrackLabWeatherSky ready')
elif '-tracklabcapsonly' in options:
    workshop_caps()
    print('TrackLabWorkshopCaps ready')
elif '-tracklabkerbsonly' in options:
    workshop_kerbs()
    print('TrackLabWorkshopKerbs ready')
elif '-tracklabgravelonly' in options:
    workshop_gravel()
    print('TrackLabWorkshopGravel ready')
elif '-tracklabworkshopwateronly' in options:
    workshop_water()
    print('TrackLabWorkshopWater ready')
elif '-tracklabworkshoproadonly' in options:
    ground('WorkshopRoad', 'asphalt_01', 210)
    print('TrackLabWorkshopRoad ready')
else:
    build()

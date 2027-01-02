"""Generate TrackLab's optional effects and tread materials through Unreal Python.

Run this file with the same isolated -run=pythonscript profile as driving_range.py.
Every graph is local to /Game/Inspection/Effects and uses no imported textures.
"""
from pathlib import Path
import runpy

import unreal as u

TARGET = '/Game/Inspection/Effects'
edit = u.MaterialEditingLibrary
assets = u.EditorAssetLibrary
props = u.MaterialProperty


# Match gt_livery.py's numbered catalogue in body-local centimetres. All
# twelve quarter poses share an origin, including the damaged alternatives.
LIVERY = """
float x = Local.y * Scale.y;
float y = Local.z * Scale.z;
float z = -Local.x * Scale.x;
float a = abs(x);
float w = a+(.76-y)*smoothstep(.25,.78,a)*.68;
float aa = clamp(max(length(ddx(Local*Scale)),length(ddy(Local*Scale))),.003,.045);
float2 masks = 0.;
int id = (int)Scheme;
#define TL_BAND(v,r) (1.-smoothstep((r)-aa,(r)+aa,abs(v)))
[branch] if(id==0) {
    float r = y-.37-.14*z, side = smoothstep(.49,.65,a);
    masks = float2(max(TL_BAND(a-.17,.105),side*TL_BAND(r,.082)),max(TL_BAND(a-.315,.018),side*TL_BAND(r+.13,.023)));
} else if(id==1) {
    float v = frac((z-.43*w+.27)/.68)*.68-.34;
    masks = float2(TL_BAND(v,.097),TL_BAND(v+.157,.029));
} else if(id==2) {
    float r = z+.45*x-.36*y+.24;
    masks = float2(smoothstep(.02,.04,r),max(TL_BAND(r+.071,.059),TL_BAND(r+.195,.017)));
} else if(id==3) {
    float t = z+.2*w;
    float d = length(frac(float2(6.*(x-.49*y)+.5*floor(14.*t),14.*t))-.5);
    float dotMask = 1.-smoothstep(0.,.075,d-.32*(1.-smoothstep(.07,.61,abs(t-.28))));
    masks = float2(smoothstep(-.71,.79,t),max(dotMask,TL_BAND(t+.69,.022)));
} else if(id==4) {
    float r = z+.26*w;
    float tile = frac(.5*(floor((x-.72*y)*4.5)+floor(z*10.)))*2.;
    masks = float2(tile*smoothstep(-.29,-.275,r),max(TL_BAND(r+.32,.049),TL_BAND(r+.443,.018)));
} else if(id==5) {
    float s = z+.13, t = w-(.22+.2*s+.36*frac(s*1.72));
    masks = float2(smoothstep(-.01,.01,t),max(TL_BAND(t,.072),TL_BAND(t+.184,.022)));
} else if(id==6) {
    float r = x+.22+.12*z;
    masks = float2(TL_BAND(r,.21),max(TL_BAND(abs(r)-.27,.022),TL_BAND(z-.47,.04)));
} else if(id==7) {
    float r = w-.32-.45*sin(1.95*z+.35);
    masks = float2(1.-smoothstep(-.02,.02,r),max(TL_BAND(r,.045),TL_BAND(r-.13,.015)));
} else if(id==8) {
    float b = frac((z-.24*w)/.29)*.29-.145, t = smoothstep(.04,.84,w);
    masks = float2(TL_BAND(b,.021+.068*t)*t,max(TL_BAND(w-.17,.04),TL_BAND(z+.7,.035)));
} else if(id==9) {
    float lane = lerp(a-.36,y-.41,smoothstep(.48,.91,a));
    float r = lane-.13*z-.065*z*z, head = length(float2((z+.28)*1.8,r));
    float fan = max(z+.28-2.65*abs(r),z-.52+.7*lane);
    float streak = max(TL_BAND(r,.04),TL_BAND(abs(r)-.13-.11*z,.018));
    masks = float2(max(smoothstep(-.018,.018,fan),1.-smoothstep(.17,.19,head)),
                   max(smoothstep(-.31,-.1,z)*streak,TL_BAND(head-.112,.028)))*smoothstep(.061,.08,head);
} else if(id==10) {
    float r = z+.27*cos(3.2*x)-.42*w;
    masks = float2(smoothstep(-.05,-.03,r),max(TL_BAND(r+.34,.15),TL_BAND(r-.08,.018)));
} else if(id==11) {
    float r = w+.69*z-.25;
    masks = float2(smoothstep(.04,.06,r),max(TL_BAND(r,.04),TL_BAND(w-.94,.051)));
} else if(id==12) {
    float r = w-.34+.26*sin(2.6*z);
    masks = float2(TL_BAND(r,.27),max(TL_BAND(abs(r)-.34,.018),TL_BAND(r,.021)));
} else if(id==13) {
    float r = y-.54+.18*z;
    masks = float2(smoothstep(-.02,.02,r),max(TL_BAND(r-.08,.031),TL_BAND(a-.13,.038)));
} else if(id==14) {
    float r = z-.82*x+.38*y;
    masks = float2(TL_BAND(r-.28,.49),max(TL_BAND(r+.31,.051),TL_BAND(r-.88,.03)));
} else if(id==15) {
    float r = z-.37*w+.42;
    float gate = smoothstep(.14,.19,w)*(1.-smoothstep(.72,.81,r));
    masks = float2(gate*TL_BAND(frac(r*3.)-.5,.21),max(TL_BAND(r-.83,.075),TL_BAND(w-.1,.029)));
} else if(id==16) {
    float r = length(float2(z+.23,.93*w-.74))-.46;
    masks = float2(1.-smoothstep(-.01,.01,r),max(TL_BAND(r,.037),TL_BAND(r-.086,.018)));
} else if(id==17) {
    float r = w-.18-.27*(1.+z);
    masks = float2(smoothstep(.01,.04,r),max(TL_BAND(r-.18,.06),TL_BAND(z+.75,.046)));
} else if(id==18) {
    float2 tile = abs(frac(float2((z+.28*w)*3.,(x-.46*y)*2.))-.5);
    masks = float2(smoothstep(.43,.48,tile.x+tile.y)*smoothstep(-.58,.72,z),max(TL_BAND(z+.56,.09),TL_BAND(w-.68,.025)));
}
#undef TL_BAND
return lerp(lerp(Coat,Stripe,masks.x),Accent,masks.y);
"""


# Local centimetres keep the small pinned beads and moving runoff on the panel.
# Evaluate only one jittered 3D cell. Maximum radius + jitter < .5, so no tile clips.
# Compute derivatives before the branch. Suppress distant and unresolved highlights.
BEADS = """
float3 p = Panel * float3(.72,.72,.56);
float3 dx = ddx(p), dy = ddy(p);
float3 du = ddx(Panel), dv = ddy(Panel);
[branch] if (RainBeads <= 0. || DepthCM >= 1800.) return float4(0.,0.,0.,0.);
// Tilt the cells so a flat roof or door never rides a dry grid boundary.
const float3 axis = float3(.76321770,-.32289437,.55967667);
const float3x3 tilt = float3x3(axis,axis.zxy,axis.yzx);
p = mul(tilt,p);
float3 cell = floor(p);
float3 h = frac(cell*float3(.1031,.1030,.0973));
h += dot(h,h.yzx+33.33);
h = frac((h.xxy+h.yzz)*h.zyx);
float size = frac(dot(h,float3(9.17,5.87,3.71)));
float radius = .112+.182*size*size;
float amount = saturate(RainBeads);
float density = smoothstep(0.,.20,amount-saturate(.90-size)*.80);
// The external bonnet camera sits centimetres above the paint. Keep the
// cockpit cutoff for glass and for every other view, including replays.
float nearMask = Flow.w>.5 ? smoothstep(15.,32.,DepthCM) : smoothstep(110.,132.,DepthCM);
// A second, sparser layer collects into runnels. Project gravity down doors
// and fascia, and air shear along the hood and roof. Use the geometric
// normal here, since this node itself supplies the shading normal.
float3 n = cross(du,dv);
n *= rsqrt(max(dot(n,n),1.e-12));
float3 face = abs(n);
float coverage = smoothstep(.015,.62,amount) * nearMask
               * (1.-smoothstep(950.,1800.,DepthCM));
float drive = sqrt(saturate(abs(Flow.z)));
float shear = drive*(1.-face.x*face.x);
float3 trail = 0.;
float gloss = 0.;
[unroll] for (int passID=0; passID<2; ++passID)
{
    bool air = passID==1;
    // Signed displacement comes from integrated velocity, so the water
    // cannot jump when the driver brakes. Reverse changes travel direction.
    float flowWeight = air ? shear :
                       (1.-face.z*face.z)*(1.-.72*drive*(1.-face.x));
    float along = air ? -Panel.x : -Panel.z;
    // Stable car-space lanes. A varying basis would reset the stream
    // whenever a panel changes normal, even on a lightly crowned bonnet.
    float3 side = air ? (face.z>=face.y ? float3(0.,1.,0.) : float3(0.,0.,1.))
                      : (face.x>=face.y ? float3(0.,1.,0.) : float3(1.,0.,0.));
    float lane = dot(Panel,side);
    float laneID = floor(lane/4.7);
    float3 seed = frac(laneID*float3(.1723,.2187,.0431)+float3(.31,.77,.13));
    seed += dot(seed,seed.zxy+13.41);
    seed = frac((seed.yzz+seed.xxy)*seed.zyx);
    float phase = air ? Flow.y : Flow.x;
    float repeatCM = air ? 34. : 23.;
    float drift = along-phase*(.66+.63*seed.x);
    float signFlow = air && Flow.z<0. ? -1. : 1.;
    float t = frac(signFlow*(drift/repeatCM+seed.y));
    float x = lane - 4.7*(laneID+.28+.44*seed.z)
            + .19*sin(.58*along+11.*seed.x)+.13*sin(1.37*along+16.*seed.y);
    float y = (t-.72)*repeatCM;
    // Bulbous head and a narrowing broken tail with pixel coverage at range.
    float len = air ? 4.+12.*drive : 5.+6.*seed.z;
    float tail = smoothstep(-len,0.,y);
    float merged = smoothstep(.60,.95,seed.x);
    float radiusCM = (.23+.12*seed.x+.27*merged)*(.42+.58*tail*tail);
    float footprint = max(.035,.39*(abs(dot(du,side))+abs(dot(dv,side))));
    float scale = radiusCM+footprint;
    float streak = 1.-smoothstep(.24,1.,abs(x)/scale);
    float head = 1.-smoothstep(0.,.61+footprint+(air ? 1.52*drive : 0.),y);
    float strength = coverage*flowWeight*head*streak*tail*radiusCM/scale;
    strength *= smoothstep(.04,.44,seed.y)*(1.-smoothstep(.7,1.8,footprint));
    float3 down = air ? float3(-1.,0.,0.) : float3(0.,0.,-1.);
    trail += strength*(side*(x/scale)*2.35+down*(1.-head)*signFlow);
    gloss = max(gloss,strength*(1.+merged*.38));
}
float3 offset = p-cell-.5-(h-.5)*.394;
// Paint collection
float3 q = offset/radius;
float r2 = dot(q,q);
float width = sqrt(min(dot(dx,dx),dot(dy,dy))) / radius;
float weight = density * nearMask
             * (1.-smoothstep(700.,1350.,DepthCM)) * (1.-smoothstep(.70,1.96,width));
float fringe = clamp(width*.45,.09,.65);
float wet = weight * (1.-smoothstep(1.-fringe,1.,r2));
float3 slope = mul(q,tilt)*float3(.67,.67,.52)*wet;
return float4(slope + trail, saturate(wet+gloss));
"""


# Only paint and livery use this response. The swept glass retains its own film.
COLLECTION = """
// Flow.x advances with wet time, never in reverse. Each site gathers slowly
// and sheds faster. Small beads stay pinned until a rivulet collects them.
float age = frac(h.y + Flow.x*(.024+.036*h.z));
float peel = saturate((age-.70)/.30);
float loss = smoothstep(0.,1.,max(1.-age/.70,peel));
float mobile = shear*drive*saturate((size-.34)/.54);
float shed = saturate(mobile*loss + shear*1.65*gloss);
// Move only the releasing head downstream. The centre moves less than
// the lost radius, so the complete bead remains inside its original cell.
offset += axis.xzy*((Flow.z<0. ? -1.2 : 1.2)*radius*mobile*loss*peel*(1.-peel));
radius *= 1.-.72*shed;
"""


def car_finish(name,node,link,output,local,colour):
    # Project the local water slope into the existing mesh tangents. Outside
    # a bead the normal remains (0,0,1), preserving smooth authored surfaces.
    pins = []
    for key in ('Panel','RainBeads','DepthCM','Flow'):
        pin = u.CustomInput()
        pin.set_editor_property('input_name',key)
        pins.append(pin)
    code = BEADS if name=='WetGlass' else BEADS.replace('// Paint collection',COLLECTION)
    field = node(u.MaterialExpressionCustom,-370,940,inputs=pins,code=code,
                 output_type=u.CustomMaterialOutputType.CMOT_FLOAT4)
    link(local,field,'Panel')
    link(node(u.MaterialExpressionScalarParameter,-805,940,
              parameter_name='RainBeads',default_value=0.),field,'RainBeads')
    link(node(u.MaterialExpressionPixelDepth,-820,1120),field,'DepthCM')
    link(node(u.MaterialExpressionVectorParameter,-820,1260,
              parameter_name='Runoff',default_value=u.LinearColor(0.,0.,0.,0.)),field,'Flow','RGBA')
    slope = node(u.MaterialExpressionComponentMask,-80,930,r=True,g=True,b=True,a=False)
    wet = node(u.MaterialExpressionComponentMask,200,730,r=False,g=False,b=False,a=True)
    link(field,slope)
    link(field,wet)
    tangent = node(u.MaterialExpressionTransform,150,920,
                   transform_source_type=u.MaterialVectorCoordTransformSource.TRANSFORMSOURCE_LOCAL,
                   transform_type=u.MaterialVectorCoordTransform.TRANSFORM_TANGENT)
    link(slope,tangent)
    xy = node(u.MaterialExpressionComponentMask,400,940,r=True,g=True,b=False,a=False)
    link(tangent,xy)
    vector = node(u.MaterialExpressionAppendVector,590,950)
    link(xy,vector,'A')
    link(node(u.MaterialExpressionConstant,400,1120,r=1.),vector,'B')
    normal = node(u.MaterialExpressionNormalize,800,950)
    link(vector,normal)
    output(normal,props.MP_NORMAL)
    glass = name=='WetGlass'
    if not glass:
        # A local darkening beneath moving highlights keeps them readable
        # under overcast skies. The dry paint remains exactly as authored.
        filter_weight = node(u.MaterialExpressionLinearInterpolate,470,-320,const_b=.63,const_a=1.)
        link(wet,filter_weight,'Alpha')
        pigment = node(u.MaterialExpressionMultiply,710,-300)
        link(colour,pigment,'A')
        link(filter_weight,pigment,'B')
        output(pigment,props.MP_BASE_COLOR)
    else:
        output(colour,props.MP_BASE_COLOR)
    if glass:
        # Keep the cabin legible. The pane retains its authored alpha, with
        # only a small increase at droplets and no extra scene colour lookup.
        alpha = node(u.MaterialExpressionLinearInterpolate,490,-90,const_b=.54)
        link(colour,alpha,'A','A')
        link(wet,alpha,'Alpha')
        output(alpha,props.MP_OPACITY)
    factors = [('MetallicFactor',.11 if glass else .55,props.MP_METALLIC),
               ('RoughnessFactor',.064 if glass else .235,props.MP_ROUGHNESS)]
    if not glass:
        factors.extend([('ClearCoatFactor',.89,props.MP_CUSTOM_DATA0),
                        ('ClearCoatRoughnessFactor',.105,props.MP_CUSTOM_DATA1)])
    for i,(parameter,default,output_pin) in enumerate(factors):
        value = node(u.MaterialExpressionScalarParameter,-320,60+150*i,
                     parameter_name=parameter,default_value=default)
        if parameter in ('RoughnessFactor','ClearCoatRoughnessFactor'):
            gloss = node(u.MaterialExpressionLinearInterpolate,490,60+150*i,const_b=.042)
            link(value,gloss,'A')
            link(wet,gloss,'Alpha')
            value = gloss
        output(value,output_pin)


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
    shading = u.MaterialShadingModel.MSM_UNLIT
    if name in ('Livery','WetPaint'):
        shading = u.MaterialShadingModel.MSM_CLEAR_COAT
    elif name=='WetGlass':
        shading = u.MaterialShadingModel.MSM_DEFAULT_LIT
        material.set_editor_property('translucency_lighting_mode',u.TranslucencyLightingMode.TLM_SURFACE)
    elif tread or skid or name in ('Transfer','RacePlate'):
        shading = u.MaterialShadingModel.MSM_DEFAULT_LIT
    material.set_editor_property('shading_model',shading)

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

    vertex = None if name in ('Livery','WetGlass','WetPaint','RacePlate') else node(u.MaterialExpressionVertexColor,-910,-330)
    if name=='Livery':
        pins = []
        for field in ('Local','Scale','Coat','Stripe','Accent','Scheme'):
            pin = u.CustomInput()
            pin.set_editor_property('input_name',field)
            pins.append(pin)
        paint = node(u.MaterialExpressionCustom,-380,-220,inputs=pins,
                     output_type=u.CustomMaterialOutputType.CMOT_FLOAT3,code=LIVERY)
        local = node(u.MaterialExpressionLocalPosition,-840,-480)
        link(local,paint,'Local')
        for i,field in enumerate(('Scale','Coat','Stripe','Accent')):
            value = .01 if i==0 else .3
            link(node(u.MaterialExpressionVectorParameter,-840,-290+185*i,
                      parameter_name=field,default_value=u.LinearColor(value,value,value,1.)),paint,field)
        link(node(u.MaterialExpressionScalarParameter,-840,450,
                  parameter_name='Scheme',default_value=0.),paint,'Scheme')
        car_finish(name,node,link,output,local,paint)
    elif name in ('WetPaint','WetGlass'):
        tint = u.LinearColor(.025,.056,.075,.44) if name=='WetGlass' else u.LinearColor(.3,.3,.3,1.)
        colour = node(u.MaterialExpressionVectorParameter,-320,-260,
                      parameter_name='BaseColorFactor',default_value=tint)
        car_finish(name,node,link,output,node(u.MaterialExpressionLocalPosition,-820,760),colour)
    elif name=='RacePlate':
        material.set_editor_property('material_domain',u.MaterialDomain.MD_DEFERRED_DECAL)
        ink = node(u.MaterialExpressionTextureSampleParameter2D,-620,-250,
                   parameter_name='RaceInk',texture=assets.load_asset('/Engine/EngineResources/DefaultTexture'))
        output(ink,props.MP_BASE_COLOR)
        if not edit.connect_material_property(ink,'A',props.MP_OPACITY):
            raise RuntimeError('Cannot connect race plate alpha')
        output(node(u.MaterialExpressionConstant,-300,70,r=.39),props.MP_ROUGHNESS)
    elif name=='Transfer':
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
    if not skid and name not in ('Transfer','RacePlate','WetGlass') and mode!=u.BlendMode.BLEND_OPAQUE:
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


# Add -TrackLabWetPaintOnly to regenerate just the car finishes after an edit.
build('Livery',1.,u.BlendMode.BLEND_OPAQUE)
build('WetPaint',1.,u.BlendMode.BLEND_OPAQUE)
build('WetGlass',1.,u.BlendMode.BLEND_TRANSLUCENT)
if '-TrackLabWetPaintOnly' not in u.SystemLibrary.get_command_line().split():
    build('Rain',1.72,u.BlendMode.BLEND_ADDITIVE)
    build('Spark',28.,u.BlendMode.BLEND_ADDITIVE)
    build('Mist',1.28,u.BlendMode.BLEND_TRANSLUCENT)
    build('Chip',.66,u.BlendMode.BLEND_OPAQUE)
    build('Tread',1.,u.BlendMode.BLEND_OPAQUE)
    build('Skid',1.,u.BlendMode.BLEND_TRANSLUCENT)
    build('Transfer',1.,u.BlendMode.BLEND_TRANSLUCENT)
    build('RacePlate',1.,u.BlendMode.BLEND_TRANSLUCENT)
    runpy.run_path(str(Path(__file__).with_name('lens_material.py')))

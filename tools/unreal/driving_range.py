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


def ground(name, source, width_cm):
    # World coordinates keep adjoining sections and differently scaled pieces aligned.
    m = material(name)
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
        tex = load_texture(ROOT/'.tools/polyhaven-review'/f'{source}_{suffix}_2k.jpg', kind)
        sample = node(m, u.MaterialExpressionTextureSample, -480, idx*300-300,
                      texture=tex, sampler_type=getattr(u.MaterialSamplerType, sampler))
        wire(uv, sample, 'UVs')
        if kind == 'color' and source == 'asphalt_01':
            # Keep the weathered aggregate visible in direct afternoon sun.
            value = node(m, u.MaterialExpressionMultiply, -180, -300, const_b=.46)
            wire(sample, value, 'A')
            output(value, dest)
        else:
            output(sample, dest, channel)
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
    turf = ground('TrackVerge', 'grass_ground', 320)
    chalk = finish('WarmWhite', (.78,.755,.7), .68)
    dark = finish('Graphite', (.028,.034,.045), .62)
    red = finish('SignalRed', (.68,.033,.011), .49)
    mint = finish('TrackMint', (.048,.48,.384), .44)
    concrete = finish('Concrete', (.37,.35,.31), .82)
    steel = finish('Steel', (.42,.415,.391), .40, .72)
    hdr = load_texture(ROOT/'.tools/asset-intake/environment/zwartkops_curve_afternoon/zwartkops_curve_afternoon_2k.hdr', 'cube')
    sky = box((0,0,0), (1800000,)*3, sky_material(hdr), 'Afternoon', shape=assets.load_asset('/Engine/BasicShapes/Sphere'))
    sky.set_cast_shadow(False)
    light = spawn(u.SkyLight, (0,0,700))
    lc = light.get_component_by_class(u.SkyLightComponent)
    lc.set_mobility(u.ComponentMobility.MOVABLE)
    lc.set_editor_property('source_type', u.SkyLightSourceType.SLS_SPECIFIED_CUBEMAP)
    lc.set_editor_property('cubemap', hdr)
    lc.set_editor_property('intensity', .72)
    lc.set_editor_property('lower_hemisphere_is_black', False)
    sun = spawn(u.DirectionalLight, (0,0,950), u.Rotator(pitch=-40, yaw=-42))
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


build()

"""Build the uncooked studio in a disposable content folder via Unreal Python."""
from pathlib import Path

import unreal as u

project = Path(u.Paths.convert_relative_path_to_full(u.Paths.project_dir()))
sources = project.parent / 'tools/blender/preview'
folder = '/Game/Inspection/Tyre'
for name in ['TrackLabGTWheel', 'TrackLabPickup']:
    task = u.AssetImportTask()
    task.filename = str(sources / (name + '.glb'))
    task.destination_path = folder
    task.automated = True
    task.save = True
    task.replace_existing = False
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    count = sum(isinstance(item, u.StaticMesh) for item in task.get_objects())
    if count != (8 if name == 'TrackLabGTWheel' else 16):
        raise RuntimeError(f'{name} has {count} meshes')
    print('TrackLab imported', name, count)

V=u.Vector
ed=u.get_editor_subsystem(u.LevelEditorSubsystem)
actors=u.get_editor_subsystem(u.EditorActorSubsystem)
content=u.EditorAssetLibrary
level=folder+'/TyreInspection'
if not ed.new_level(level):
    raise RuntimeError('Could not create level')
def spawn(kind,loc,at=None):
    rot=u.MathLibrary.find_look_at_rotation(loc,at) if at else u.Rotator()
    return actors.spawn_actor_from_class(kind,loc,rot)
def mesh(name,loc,scale):
    asset=content.load_asset(name)
    if not asset: raise RuntimeError(name)
    actor=spawn(u.StaticMeshActor,loc)
    mc=actor.static_mesh_component
    mc.set_static_mesh(asset)
    mc.set_collision_enabled(u.CollisionEnabled.NO_COLLISION)
    actor.set_actor_scale3d(scale)
    actor.set_actor_label(asset.get_name())
    return mc
centre=V(0,0,34)
for part in ['Tyre','Caliper','CaliperMark','Rim','Spokes','SidewallInk','Rotor','CentreLock']:
    c=mesh(folder+'/TrackLabGTWheel/StaticMeshes/'+part,centre,V(1,1,1))

for kind in ['Grass', 'Dirt']:
    for batch in range(1,9):
        name = f'{kind}Pickup{batch}'
        c = mesh(folder+'/TrackLabPickup/StaticMeshes/'+name,centre,V(1,1,1))
        actor = c.get_owner()
        actor.set_editor_property('tags',[kind,str(batch)])
        actor.set_actor_hidden_in_game(True)

def flat_material(name,rgb,rough):
    path=folder+'/'+name
    m=content.load_asset(path) if content.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(name,folder,u.Material,u.MaterialFactoryNew())
    edit=u.MaterialEditingLibrary
    edit.delete_all_material_expressions(m)
    base=edit.create_material_expression(m,u.MaterialExpressionConstant3Vector,-300,-160)
    base.set_editor_property('constant',u.LinearColor(*rgb,1))
    edit.connect_material_property(base,'',u.MaterialProperty.MP_BASE_COLOR)
    r=edit.create_material_expression(m,u.MaterialExpressionConstant,-320,40)
    r.set_editor_property('r',rough)
    edit.connect_material_property(r,'',u.MaterialProperty.MP_ROUGHNESS)
    content.save_loaded_asset(m,False)
    return m
mat=flat_material('StudioSlate',(0.065,0.081,0.103),0.52)
for loc,scale in [(V(0,0,-5),V(16,16,.1)),(V(0,350,240),V(16,.1,5)),(V(360,0,240),V(.1,16,5)),(V(-420,0,240),V(.1,16,5))]:
    mesh('/Engine/BasicShapes/Cube',loc,scale).set_material(0,mat)
for pos,width,height,power,color in [(V(-120,-105,190),160,80,1070,(255,245,226)),(V(115,-85,110),85,130,720,(214,231,255)),(V(-15,100,170),160,35,800,(210,225,255))]:
    light=spawn(u.RectLight,pos,centre)
    lc=light.get_component_by_class(u.RectLightComponent)
    lc.set_mobility(u.ComponentMobility.MOVABLE)
    lc.set_editor_property('source_width',width)
    lc.set_editor_property('source_height',height)
    lc.set_editor_property('intensity',power)
    lc.set_editor_property('light_color',u.Color(*color,255))
camera=spawn(u.CameraActor,V(-144,-157,91),V(19,-17,34))
camera.set_editor_property('auto_activate_for_player',u.AutoReceiveInput.PLAYER0)
cam=camera.camera_component
cam.set_field_of_view(42)
cam.set_editor_property('constrain_aspect_ratio',False)
post=cam.get_editor_property('post_process_settings')
post.set_editor_property('override_auto_exposure_bias',True)
post.set_editor_property('auto_exposure_bias',-4.0)
cam.set_editor_property('post_process_settings',post)
spawn(u.PlayerStart,V(0,-450,150))
if not ed.save_current_level():
    raise RuntimeError('Could not save wheel inspection level')

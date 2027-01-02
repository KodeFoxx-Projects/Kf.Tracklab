"""Build the uncooked race assembly with Blender in a dedicated background process.

blender --background --factory-startup --disable-autoexec --python-exit-code 1 \
    --python tools/blender/race_export.py -- GT

One glTF node per rigid part, metres and local pivots. A small glTF writer
retains evaluated split normals, material groups and measured pivots without
any scene hierarchy, photographic set or cross-pose Blender data dependencies.
"""
import argparse
from collections import defaultdict
import hashlib
import json
import os
from pathlib import Path
import re
from runpy import run_path
import struct
import sys
import tempfile

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree


HERE = Path(__file__).resolve().parent
STAGE = HERE.parents[1] / '.tools' / 'racers'
MONSTERS = ('Nightjar','Breakwater','Firewatch','Copperhead','Icebreaker','Sandcat',
            'Thunderhead','Sawtooth','WildComet')
MODELS = ('GT','Ironvale','FunCup','Vela','Ridgeback','Clio','M2','Apex','Kessel','Boreal',
          'Montier','Aster','Volante','Mirage',*MONSTERS,'Brands','Pits','Wildlife','Crew','Flatbed')
OFFROAD = ('Ridgeback',*MONSTERS)
TRUCKS = ('Ironvale','Kessel','Boreal')
BASE = ('Body','LampL','LampR','CornerL','CornerR','Lip','WheelFL','WheelFR','WheelRL','WheelRR')
GLAZING = {'GT | Tinted polycarbonate','GT | Laminated windscreen','Solar glazing',
           'GT | Frosted edge','GT | Edge reflection','GT | Chip shadow'}
POSES = ((0,'',BASE),(.15,'Hurt',('Body','LampL','CornerL','Lip')),(.30,'Wreck',('Body',)))


def script(name, **options):
    return run_path(str(HERE/(name+'.py')),init_globals=options)


def gt_setup(crush,quadrants=None,right=False):
    args = ['--impact',str(crush)] if crush else []
    if crush == .30:
        args += ['--separated','--screen','laminated']
    study = script('gt_study',pose_options=args,quadrants=quadrants,right_impact=right)
    scene = study['scene']
    groups = study.get('damage_groups') or script('vehicle_damage')['gt_groups'](scene)
    for key,corner in [('LampL','FL'),('LampR','FR')]:
        for name in groups[corner]['emitters']+groups[corner]['housings']:
            scene.objects[name]['race_part'] = key
    for key,corner in [('CornerL','FL'),('CornerR','FR')]:
        for name in groups[corner]['panels']:
            scene.objects[name]['race_part'] = key
    scene.objects['Front splitter']['race_part'] = 'Lip'
    # Pivot points match the existing released-part study. Keep the same
    # origin in the attached and damaged states so a swap never jumps.
    pivots = dict(Body=(0,0,0),Lip=(2.1,0,.08),CornerL=(2.24,-.78,.22),CornerR=(2.24,.78,.22),
                  LampL=(2.145754,-.69155,.494504),LampR=(2.145754,.69155,.494504))
    for corner in ('FL','FR','RL','RR'):
        hub = scene.objects[corner+'_GT_WheelCarrier']
        key = 'Wheel'+corner
        pivots[key] = tuple(hub.matrix_world.translation)
        # The study turns the whole wheel 180 degrees to expose its outer
        # rim on the left. Keep both fixed calipers on the trailing edge.
        if corner.endswith('R'):
            brake = scene.objects[corner+'_BrakeFixed']
            brake.rotation_mode = 'XYZ'
            brake.rotation_euler.y = np.pi
        for obj in hub.children_recursive:
            obj['race_part'] = 'Brake'+corner if obj.name.startswith(corner+'_Caliper') else key
            if obj.name==corner+'_SidewallInk':
                obj.scale.x *= -1  # Readable from outside after handedness conversion.
    if quadrants:
        # Keep the original three tubes in one rigid unit. The first and
        # opposite vertices of the arm's octagon straddle the spindle.
        arm = scene.objects['GT | Wiper arm']
        ring = arm.data.vertices
        pivots['Wiper'] = tuple(arm.matrix_world @ ((ring[0].co+ring[4].co)*.5))
        for obj in (arm,scene.objects['GT | Wiper edge'],scene.objects['GT | Wiper bow']):
            obj['race_part'] = 'Wiper'
    for obj in scene.objects:
        if obj.name.startswith('Chipped laminate'):
            obj.hide_render = True  # ground debris must not travel with the car
    return pivots


def components(model,crush,quadrants=None,right=False,blade_rows=None):
    if model=='GT':
        return gt_setup(crush,quadrants,right)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene['race_ue_text'] = True
    scene['race_split_wipers'] = bool(quadrants)
    scene['race_seated'] = bool(quadrants)
    scene['race_moving_hands'] = bool(quadrants) and model in (*TRUCKS,*OFFROAD)
    if model in MONSTERS:
        result = script('race_monster')['build'](scene,model)
    else:
        result = script('race_'+model.lower())['build'](scene)
    bpy.context.view_layer.update()
    if quadrants and not crush and model not in ('Vela','Montier'):
        result['pivots'].update(script('race_wipers')['build'](scene,model,blade_rows))
    if quadrants and not crush and model in ('FunCup','Vela','Montier',*TRUCKS,*OFFROAD):
        script('race_driver')['build']('Ridgeback' if model in OFFROAD else model,articulated=True)
    if right:
        quadrants['reverse_jig'](scene)
    if crush and quadrants:
        quadrants['apply_front'](scene,result,crush)
    elif crush and 'deform' in result:
        result['deform'](scene,crush,crush==.30)
    elif crush:
        # Keep the lamp socket and adjacent fascia together while shortening
        # only the forward left quarter. Wheels and detached parts stay rigid.
        nose = result['pivots']['LampL'][0]
        for obj in scene.objects:
            if obj.type!='MESH' or obj.get('race_part','Body') not in ('Body','LampL','CornerL'):
                continue
            if obj.data.users>1:
                obj.data = obj.data.copy()
            world = obj.matrix_world
            inv = world.inverted()
            for v in obj.data.vertices:
                p = world @ v.co
                t = max(0,min(1,(p.x-nose+.72)/.83))*max(0,min(1,(.22-p.y)/.72))
                p.x -= crush*t*t
                p.y -= .23*crush*t
                p.z += .14*crush*t
                v.co = inv @ p
            obj.data.update()
    if crush:
        script('race_tear')['tear'](scene,model,crush/.30,crush==.30,result['pivots'],model in OFFROAD)
    return {'Body':(0,0,0),**result['pivots']}


def read(items,key,width,dtype):
    values = np.empty(len(items)*width,dtype=dtype)
    items.foreach_get(key,values)
    return values.reshape(-1,width)


def surface_frames(faces):
    """Metric box UVs on each dominant face and matching orthogonal tangents.

    Compute sign in the actual GLB basis after handedness conversion. Split
    corners on projection seams without disturbing the imported shading.
    """
    a,b,c = faces[:,:,:3].transpose(1,0,2)
    major = np.abs(np.cross(b-a,c-a)).argmax(axis=1)
    basis = np.eye(3,dtype=np.float32)
    u = basis[[2,0,0]][major,None,:]
    v = basis[[1,2,1]][major,None,:]
    p = faces[:,:,:3]
    n = faces[:,:,3:]
    tangent = u-n*(u*n).sum(axis=2,keepdims=True)
    # A heavily smoothed normal can be parallel to U on a sharp bevel.
    length = np.linalg.norm(tangent,axis=2,keepdims=True)
    fallback = np.cross(v,n)
    tangent = np.where(length<.001,fallback,tangent)
    tangent /= np.linalg.norm(tangent,axis=2,keepdims=True)
    sign = np.where((np.cross(n,tangent)*v).sum(axis=2,keepdims=True)<0,-1.,1.).astype(np.float32)
    uv = np.stack(((p*u).sum(axis=2),(p*v).sum(axis=2)),axis=2)
    return np.concatenate((faces,tangent,sign,uv),axis=2).reshape(-1,12)


def finish(mat,failed):
    """Sample constant PBR channels, including per-object lamp overrides."""
    if not mat:
        raise ValueError('Missing source material')
    bs = next((node for node in mat.node_tree.nodes if node.type=='BSDF_PRINCIPLED'),None) if mat.node_tree else None
    def prop(name,default):
        return bs.inputs[name].default_value if bs else default
    rgb = list(prop('Base Color',mat.diffuse_color))[:3]
    alpha = prop('Alpha',mat.diffuse_color[3])
    metal = prop('Metallic',mat.metallic)
    rough = prop('Roughness',mat.roughness)
    coat = prop('Coat Weight',0)
    light = prop('Emission Strength',0)
    name = re.sub('[^0-9A-Za-z]+','_',mat.name).strip('_')
    # Calibrated against the driving range's diffuse daylight. The garage
    # light cards in gt_study add stronger highlights than an outdoor sky.
    if name=='TrackLab_Midnight_indigo_pearl':
        rgb,metal,rough = [.018,.03,.085],.56,.166
    elif name=='Black_chrome_mesh':
        rgb,rough = [.063,.072,.089],.31
    elif name in ('GT_Tinted_polycarbonate','GT_Laminated_windscreen','Solar_glazing'):
        rgb,metal,rough,alpha,coat = [.025,.056,.075],.11,.064,.44,0
    # A powered-off diode can still look white if its polished collector
    # and chrome ring continue to catch the sky. Dull only the failed unit.
    if failed and name.endswith('GT_Matrix_LED'):
        name = 'Failed_GT_Matrix_LED'
        rgb,metal,rough,coat,light = [.005,.006,.007],.02,.76,0,0
    elif failed and name in ('GT_Reflector','GT_Satin_machined_edge'):
        name = 'Failed_'+name
        rgb,metal,rough,coat = [.031,.034,.036],.18,.69,0
    elif failed and light:
        name = 'Failed_'+name
        rgb,rough,light = [.019,.021,.022],.51,0
    pbr = dict(baseColorFactor=[*rgb,alpha],metallicFactor=metal,roughnessFactor=rough)
    record = dict(name=name,pbrMetallicRoughness=pbr,doubleSided=True)
    if alpha<1:
        record['alphaMode'] = 'BLEND'
    if light:
        colour = prop('Emission Color',(0,0,0))
        record['emissiveFactor'] = [float(c)*min(light,1) for c in colour[:3]]
        if light>1:
            record.setdefault('extensions',{})['KHR_materials_emissive_strength'] = dict(emissiveStrength=light)
    if coat:
        record.setdefault('extensions',{})['KHR_materials_clearcoat'] = dict(
            clearcoatFactor=coat,clearcoatRoughnessFactor=.058 if name=='TrackLab_Midnight_indigo_pearl'
            else prop('Coat Roughness',.15))
    return record


def fracture(asset,name,groups,right=False):
    """Press, split and score a damaged piece in local GLB coordinates (X, Z, Y).

    The baseline is untouched. Fracture lines are projected onto the evaluated
    geometry, including the already bent pose. Pivots remain at their mounts.
    """
    loose = name.startswith('Loose')
    formula = asset.model in ('Vela','Montier','Aster')
    lens = 'Lamp' in name and not formula
    side = -1 if name.endswith('L') or name.endswith('Lip') else 1
    rng = np.random.default_rng(907+int(loose)+len(name))
    if formula and 'Lamp' in name and asset.model!='Montier':
        view = (0.,.07,side)
    elif 'Lip' in name:
        view = (.38,1.,0.)
    elif lens:
        view = (.56,.85,.21*side) if asset.model=='GT' else (1.,.24,.15*side)
    else:
        view = (.36,.38,side)
    def unit(v):
        return v/np.linalg.norm(v)
    normal = unit(np.array(view))
    axis = unit(np.cross(normal,[0.,1.,0.]))
    up = np.cross(axis,normal)
    points = np.concatenate([a[:,:,:3].reshape(-1,3) for chunks in groups.values() for a in chunks])
    plane = np.column_stack((points@axis,points@up))
    low,high = plane.min(0),plane.max(0)
    span = high-low
    target = low+span*np.array([.78 if 'Lip' in name else .61,.52])
    # Select a real point on the visible skin even for an open radiator bezel.
    distance = np.linalg.norm((plane-target)/span,axis=1)
    outer = np.argmax(points@normal-distance*.85)
    origin = points[outer].astype(float)
    size = min(.109 if lens else .185,np.max(span)*.29)
    radius = size*(.36 if loose else .22)
    cloud = []
    for chunks in groups.values():
        for j,chunk in enumerate(chunks):
            pos = chunk[:,:,:3]
            if asset.model=='GT' and loose:
                if name=='LooseLip':
                    # The detached bib can land either side up. Turn two
                    # off-centre creases into the original carbon skin.
                    x,z,y = pos.transpose(2,0,1).copy()
                    kink = np.maximum(0.,1.-abs(y+.477-.244*x)/.216)
                    load = np.clip((x+.234)/.48,0.,1.)
                    pos[:,:,1] += load*(.087*kink-.044*np.maximum(0.,1.-abs(y-.593)/.281))
                    pos[:,:,0] -= load*.071*kink
                elif 'Corner' in name:
                    x,z,y = pos.transpose(2,0,1).copy()
                    kink = np.maximum(0.,1.-abs(x-.18*side*y+.045)/.125)
                    pos[:,:,0] -= .042*kink
                    pos[:,:,2] -= side*z*.28*kink
            local = pos-origin
            u,v,h = local@axis,local@up,local@normal
            r = np.hypot(u,v)
            stress = np.exp(-(r/size)**2)*np.clip(1.-np.abs(h)/(.12+size),0,1)
            depth = (.020 if lens else .037)*(1. if loose else .42)
            pos -= (stress*(1.+.27*np.cos(u*164.+v*80.))*depth)[:,:,None]*normal
            # Remove individual facets inside the torn aperture. Large faces are
            # kept so a low-density stamped panel cannot disappear entirely.
            edge = radius*(1.+.19*np.sin(np.arctan2(v,u)*7.))
            lost = ((r<edge)&(abs(h)<.055)).all(axis=1)
            if lost.any() and not lost.all():
                chunks[j] = chunk[~lost]
            cloud.append(chunks[j][:,:,:3].reshape(-1,3))
    cloud = np.concatenate(cloud)
    bvh = BVHTree.FromPolygons(cloud.tolist(),np.arange(len(cloud)).reshape(-1,3).tolist(),
                               all_triangles=True)
    def skin(uv,lift):
        start = origin+axis*uv[0]+up*uv[1]+normal*.16
        point = bvh.ray_cast(start,-normal,.31)[0]
        return None if point is None else np.array(point)+normal*lift
    scars, glints = [],[]
    # Staggered branching fractures in the optical cover. Metal and carbon get
    # parallel scuff tracks with a ragged exposed fibre/primer edge instead.
    # Keep the hole, fold and lens jig independent of these surface scores.
    # The right jig is still reflected here. Its name alone cannot identify it.
    keyed = not lens and asset.model in ('GT','Clio','M2','Apex')
    if keyed:
        key = (asset.model+'/'+name+('/R' if right else '/L')).encode()
        rng = np.random.default_rng(int.from_bytes(hashlib.sha256(key).digest()[:4],'little'))
    for i in range(10 if lens else 8 if keyed else 17):
        angle = rng.uniform(-np.pi,np.pi) if lens else rng.uniform(-.47,-.15)
        p = np.zeros(2) if lens else np.array([-size*.69,rng.uniform(-.45,.45)*size])
        length = size*rng.uniform(.52,1.66)
        width = rng.uniform(.00068,.00158) if lens else rng.uniform(.00084,.00366)
        if keyed:
            width *= .34
            length *= rng.uniform(.36,.86)
            p[0] += size*rng.uniform(-.11,.58)
        prior = None
        for k in range(17):
            angle += rng.uniform(-.34,.34) if lens else rng.uniform(-.067,.067)
            direction = np.array([np.cos(angle),np.sin(angle)])
            p += direction*(length/17.)
            q = skin(p,.0023)
            edge = np.cross(normal,axis*direction[0]+up*direction[1])*width*(1.-.94*k/17.)
            if q is not None and prior is not None and np.linalg.norm(q-prior)<.029:
                scars.extend([(prior-last,prior+last,q-edge),(q-edge,prior+last,q+edge)])
                if lens and k==7 and i%2==0:
                    fork = skin(p+direction*.021+np.array([-direction[1],direction[0]])*.022,.0026)
                    if fork is not None and np.linalg.norm(q-fork)<.046:
                        scars.append((q-edge,q+edge,fork))
            prior,last = q,edge
    for angle in rng.uniform(-np.pi,np.pi,24 if loose else 13):
        uv = np.array([np.cos(angle),np.sin(angle)])*radius*rng.uniform(.74,1.33)
        p = skin(uv,.0018)
        if p is None:
            continue
        along = unit(axis*uv[0]+up*uv[1])
        width = rng.uniform(.0018,.008) if lens else rng.uniform(.001,.0035)
        edge = np.cross(normal,along)*width
        tip = p-along*rng.uniform(.006,.026)+normal*rng.uniform(.003,.016)
        glints.extend([(p-edge,p+edge,tip),(p+edge,tip,p+normal*.002)])
    make = script('race_parts')['finish']
    for pieces,label,color,metal,rough in [
            (scars,'Crazed lens' if lens else 'Exposed primer',
             (.48,.61,.68) if lens else (.32,.292,.235),.16,.41),
            (glints,'Chipped optic' if lens else 'Ruptured seam',
             (.77,.83,.88) if lens else (.14,.13,.12),.52,.23)]:
        if not pieces:
            continue
        if asset.model=='GT':
            tint = .34 if not lens else (.43 if label=='Crazed lens' else .23)
            color,metal,rough = ([component*tint for component in color],.09,.63 if lens else .79)
        elif keyed:
            color,metal,rough = ([component*.5 for component in color],.035,.74)
        mat = bpy.data.materials.get(label) or make(label,color,metal,rough)
        faces = np.array(pieces,dtype=np.float32)
        a,b,c = faces.transpose(1,0,2)
        n = np.cross(b-a,c-a)
        lengths = np.linalg.norm(n,axis=1)
        valid = lengths>1.e-10
        n = n[valid]/lengths[valid,None]
        groups[asset.material(mat,False)].append(np.concatenate((faces[valid],n[:,None,:].repeat(3,1)),axis=2))


def reflect(groups):
    for chunks in groups.values():
        for j,chunk in enumerate(chunks):
            chunk[:,:,[2,5]] *= -1
            chunks[j] = chunk[:,::-1]


class Asset:
    def __init__(self,model=None):
        self.model = model
        self.binary = bytearray()
        self.parts = {}
        self.material_ids = {}
        self.borders = {}
        self.doc = dict(asset=dict(version='2.0',generator='TrackLab'),bufferViews=[],accessors=[],
                        nodes=[],meshes=[],materials=[],scene=0,scenes=[dict(nodes=[])])

    def accessor(self,values,position=False):
        vector = values.ndim==2
        data = np.ascontiguousarray(values,dtype='<f4' if vector else '<u4')
        if not np.isfinite(data).all():
            raise ValueError('Non-finite mesh data')
        index = len(self.doc['accessors'])
        self.doc['bufferViews'].append(dict(buffer=0,byteOffset=len(self.binary),byteLength=data.nbytes,
                                            target=34962 if vector else 34963))
        self.binary.extend(data.tobytes())
        spec = dict(bufferView=index,componentType=5126 if vector else 5125,
                    type='VEC'+str(data.shape[1]) if vector else 'SCALAR',count=len(data))
        if position:
            spec.update(min=data.min(axis=0).tolist(),max=data.max(axis=0).tolist())
        self.doc['accessors'].append(spec)
        return index

    def material(self,mat,failed,loose=False):
        if (failed and self.model in ('FunCup','Clio','M2','Volante','Mirage','Apex',*TRUCKS,*OFFROAD)
                and mat.name in ('Brushed alloy','Machined lip')):
            # Lose the sky-bright reflector after a lamp is struck.
            mat = bpy.data.materials['Gunmetal']
        record = finish(mat,failed)
        name = record['name']
        if loose and self.model=='GT' and name in ('Autoclave_charcoal','TrackLab_Midnight_indigo_pearl',
                                                    'GT_Smoked_headlamp_surround','GT_Flush_window_seal'):
            name = record['name'] = 'Scuffed_'+name
            record.pop('extensions',None)
            pbr = record['pbrMetallicRoughness']
            pbr.update(roughnessFactor=.73,metallicFactor=.135)
            rgb = pbr['baseColorFactor'][:3]
            pbr['baseColorFactor'] = [c*.69 for c in rgb]+[1.]
        if name not in self.material_ids:
            self.material_ids[name] = len(self.doc['materials'])
            self.doc['materials'].append(record)
        index = self.material_ids[name]
        if self.doc['materials'][index] != record:
            raise ValueError(f'Inconsistent PBR values for {name}')
        return index

    def add(self,name,objects,pivot,deps,quadrants=None,right=False):
        groups = defaultdict(list)
        for obj in objects:
            if obj.type not in ('MESH','CURVE','FONT') or obj.hide_render:
                continue
            if name.endswith('Glass') and not any(
                    slot.material and slot.material.name in GLAZING for slot in obj.material_slots):
                continue
            evaluated = obj.evaluated_get(deps)
            mesh = evaluated.to_mesh()
            try:
                tri = mesh.loop_triangles
                if not len(tri):
                    continue
                # UE Interchange in 5.9 maps the three GLB components to X,Z,Y.
                # Negating authoring Y before Blender's normal glTF transform
                # produces (X,Z,Y). Reverse triangle winding for this reflection.
                transform = np.array(evaluated.matrix_world)
                linear = transform[:3,:3]
                position = read(mesh.vertices,'co',3,np.float32) @ linear.T + transform[:3,3] - pivot
                normal = read(mesh.corner_normals,'vector',3,np.float32) @ np.linalg.inv(linear)
                if name=='Barrier':
                    position = position[:,[1,0,2]]*[-1,1,1]
                    normal = normal[:,[1,0,2]]*[-1,1,1]
                position = position[:,[0,2,1]].astype(np.float32)
                normal = normal[:,[0,2,1]]
                indices = read(tri,'vertices',3,np.int32)
                loops = read(tri,'loops',3,np.int32)
                if np.linalg.det(linear)>0:
                    indices,loops = indices[:,::-1],loops[:,::-1]
                faces = position[indices]
                a,b,c = faces.astype(np.float64).transpose(1,0,2)
                cross = np.cross(b-a,c-a)
                size = np.linalg.norm(cross,axis=1)
                valid = size>1e-12
                if not valid.any():
                    continue
                n = normal[loops]
                lengths = np.linalg.norm(n,axis=2,keepdims=True)
                n = np.where(lengths>1e-7,n/np.maximum(lengths,1e-7),
                             (cross/np.maximum(size[:,None],1e-12))[:,None,:])
                slots = read(tri,'material_index',1,np.int32).ravel()
                for slot in np.unique(slots[valid]):
                    mask = valid & (slots==slot)
                    material = evaluated.material_slots[int(slot)].material
                    # Interchange may choose Nanite on dense opaque bodywork.
                    # The transparent glazing needs a separate render section.
                    if name.endswith(('Body','Glass')):
                        window = material.name in GLAZING
                        if window != name.endswith('Glass'):
                            continue
                    key = self.material(material,name in ('HurtLampL','LooseLampL','LooseLampR'),
                                        loose=name.startswith('Loose'))
                    groups[key].append(np.concatenate((faces[mask],n[mask]),axis=2).astype(np.float32))
            finally:
                evaluated.to_mesh_clear()
        if not groups:
            raise ValueError('Missing mesh '+name)
        # Formula wing skins have a through-section failure at the stays.
        # Avoid cutting through the radiator bezel or the exposed cores a second time.
        aero = self.model in ('Vela','Montier','Aster') and name in ('HurtLampL','HurtCornerL')
        if not aero and name.startswith(('Loose','Hurt')) and name!='HurtBody':
            fracture(self,name,groups,right)

        if quadrants and name.endswith('Body'):
            cut = quadrants['divide'](groups,'LR' if name=='Body' else 'L')
            for corner,pieces in cut.items():
                # Restore seam geometry before failing optics. Otherwise the
                # shared cut can reintroduce a powered full-width lamp strip.
                suffix = corner[0]+'R' if right else corner
                if right:
                    reflect(pieces)
                quadrants['register_border'](self.borders,suffix,pieces,name!='Body')
                if name!='Body' and (corner.startswith('R') or self.model=='Ironvale'):
                    # The optical material also serves the centre rain light.
                    # Keep its central triangles powered after a local impact.
                    for slot,chunks in list(pieces.items()):
                        record = self.doc['materials'][slot]
                        # The GT's clearcoated ruby cover reads as powered in
                        # daylight even when the underlying LED dies.
                        marker = record['name']=='Marker_lamp' and self.model in ('FunCup',*TRUCKS,*OFFROAD)
                        if not marker and record['name'] not in ('Aero_running_light','Aero_ruby_lens','Tail_lens'):
                            continue
                        faces = np.concatenate(chunks)
                        # A single triangle can span from the centreline to
                        # the end of a rear light bar. Only keep whole central pods.
                        outer = np.max(np.abs(faces[:,:,2]),axis=1)>.11
                        if marker:
                            # Keep roof beacons alive after the rear cluster fails.
                            outer &= abs(faces[:,:,0].mean(axis=1))>(1.37 if self.model=='FunCup' else 2.45)
                        if not outer.any():
                            continue
                        if outer.all():
                            del pieces[slot]
                        else:
                            pieces[slot] = [faces[~outer]]
                        dark = 'Broken_marker' if marker else 'Broken_rear_optic'
                        if dark not in self.material_ids:
                            self.material_ids[dark] = len(self.doc['materials'])
                            colour = [.056,.021,.003,1.] if marker else [.043,.003,.004,1.]
                            self.doc['materials'].append(dict(name=dark,doubleSided=True,
                                pbrMetallicRoughness=dict(baseColorFactor=colour,
                                metallicFactor=.21,roughnessFactor=.48)))
                        pieces[self.material_ids[dark]].append(faces[outer])
                if self.model=='GT' and name=='WreckBody' and suffix.startswith('F'):
                    fold = script('gt_impact')['fold_plates']
                    for slot,chunks in pieces.items():
                        mat = self.doc['materials'][slot]['name']
                        if mat in ('Intake_shadow','Aero_dry_carbon'):
                            pieces[slot] = [fold(np.concatenate(chunks),mat=='Intake_shadow',
                                                 right,quadrants['halves'])]
                if self.model in (*TRUCKS,*OFFROAD) and name!='Body' and suffix.startswith('F'):
                    fold = script('race_truck_impact' if self.model in TRUCKS else 'race_monster_impact')['fold']
                    for slot,chunks in pieces.items():
                        mat = self.doc['materials'][slot]['name']
                        pieces[slot] = [fold(np.concatenate(chunks),self.model,mat,
                                             name=='WreckBody',right,quadrants['halves'])]
                if self.model in TRUCKS and name=='Body' and suffix.startswith('R'):
                    # Only the flexible splash guard uses tyre rubber in a
                    # pristine rear quarter. Pose damaged guards in the panel.
                    rubber = self.material_ids['Tyre']
                    strip = pieces.pop(rubber)
                    pos = np.concatenate(strip)[:,:,:3].reshape(-1,3)
                    lo,hi = pos.min(axis=0),pos.max(axis=0)
                    if hi[0]-lo[0]>.05 or hi[2]-lo[2]>.46 or hi[1]-lo[1]>.46:
                        raise ValueError('Unexpected rear flap dimensions')
                    centre = (lo+hi)*.5
                    hinge = (centre[0],centre[2],hi[1])
                    self.write_mesh('Flap'+suffix[1],{rubber:strip},hinge,localise=True)
                self.write_mesh(name+suffix,pieces,pivot)
        else:
            label = name
            if right:
                label = 'HurtLipR' if name=='HurtLip' else name[:-1]+'R'
            self.write_mesh(label,groups,pivot,right)

    def write_mesh(self,name,groups,pivot,right=False,localise=False):
        if not groups or name in self.parts:
            raise ValueError(f'Empty or duplicate part {name}')
        if right:
            pivot = np.array(pivot)*[1,-1,1]
            reflect(groups)
        primitives = []
        bounds = []
        total = 0
        for material,chunks in groups.items():
            vertices = surface_frames(np.concatenate(chunks))
            if localise:
                # Translate after projecting UVs to preserve the assembled finish.
                vertices[:,:3] -= np.asarray(pivot,dtype=np.float32)[[0,2,1]]
            # Index by position AND split normal. Do not weld a machined edge
            # to its adjacent face, or retain loose vertices from a torn panel.
            packed = vertices.view(np.dtype((np.void,vertices.dtype.itemsize*12))).ravel()
            _,keep,order = np.unique(packed,return_index=True,return_inverse=True)
            points = vertices[keep,:3]
            bounds.extend([points.min(axis=0),points.max(axis=0)])
            attributes = dict(POSITION=self.accessor(points,True),NORMAL=self.accessor(vertices[keep,3:6]),
                              TANGENT=self.accessor(vertices[keep,6:10]),TEXCOORD_0=self.accessor(vertices[keep,10:]))
            primitives.append(dict(attributes=attributes,indices=self.accessor(order.ravel()),material=material))
            total += len(order)//3
        i = len(self.doc['meshes'])
        self.doc['meshes'].append(dict(name=name,primitives=primitives))
        self.doc['nodes'].append(dict(name=name,mesh=i))
        self.doc['scenes'][0]['nodes'].append(i)
        corners = np.array(bounds,dtype=float)[:,[0,2,1]]*100
        self.parts[name] = dict(pivot=(np.array(pivot)*100).round(5).tolist() if name!='Barrier' else [0,0,0],
                                min=corners.min(axis=0).tolist(),max=corners.max(axis=0).tolist(),
                                triangles=total,slots=len(primitives))
        print('RACE_PART',name,total,len(primitives),flush=True)

    def save(self,model):
        self.doc['buffers'] = [dict(byteLength=len(self.binary))]
        extensions = sorted(set(self.doc.get('extensionsUsed',[])) |
                            {key for m in self.doc['materials'] for key in m.get('extensions',{})})
        if extensions:
            self.doc['extensionsUsed'] = extensions
        desc = json.dumps(self.doc,separators=(',',':'),allow_nan=False).encode()
        desc += b' '*(-len(desc)%4)
        STAGE.mkdir(exist_ok=True,parents=True)
        path = STAGE/(model+'.glb')
        with path.with_suffix('.tmp').open('wb') as out:
            out.write(struct.pack('<4sIII4s',b'glTF',2,28+len(desc)+len(self.binary),len(desc),b'JSON'))
            out.write(desc)
            out.write(struct.pack('<I4s',len(self.binary),b'BIN\0'))
            out.write(self.binary)
        path.with_suffix('.tmp').replace(path)
        path.with_suffix('.json').write_text(json.dumps(self.parts,indent=2),encoding='utf-8')
        print('RACE_EXPORT',model,len(self.parts),path.stat().st_size,flush=True)


def masked_albedo(albedo,alpha):
    """Pack Poly Haven's separate coverage channel into the glTF colour texture."""
    maps = []
    for path in (albedo,alpha):
        image = bpy.data.images.load(str(path),check_existing=False)
        image.colorspace_settings.name = 'Non-Color'
        width,height = image.size
        pixels = np.empty(width*height*4,dtype=np.float32)
        image.pixels.foreach_get(pixels)
        maps.append(pixels.reshape(-1,4))
        bpy.data.images.remove(image)
    if maps[0].shape!=maps[1].shape:
        raise ValueError(f'Coverage resolution mismatch for {albedo}')
    maps[0][:,3] = maps[1][:,0]
    packed = bpy.data.images.new('Foliage',width,height,alpha=True,is_data=True)
    packed.alpha_mode = 'CHANNEL_PACKED'
    packed.pixels.foreach_set(maps[0].ravel())
    with tempfile.TemporaryDirectory(dir=STAGE) as temp:
        path = Path(temp)/'rgba.png'
        packed.file_format = 'PNG'
        packed.save(filepath=str(path))
        data = path.read_bytes()
    bpy.data.images.remove(packed)
    if data[25]!=6:
        raise ValueError('Missing alpha in foliage texture')
    return data


def foliage_cards(points):
    """Cluster leaf centres on the source canopy. Preserve gaps and local density."""
    cells = np.floor((points+3)/.12).astype(np.int32)
    keys = cells[:,0]+128*cells[:,1]+16384*cells[:,2]
    ids,counts = np.unique(keys,return_inverse=True,return_counts=True)[1:]
    centres = np.column_stack([np.bincount(ids.ravel(),weights=p)/counts for p in points.T])
    rng = np.random.default_rng(180)
    count = len(centres)
    turn = rng.uniform(0,2*np.pi,count)
    pitch = rng.uniform(-.24,1.35,count)
    width = np.clip((counts/counts.mean())**.25,.68,1.35)*.119
    axis = np.column_stack([np.cos(turn),np.zeros(count),np.sin(turn)])
    across = axis*width[:,None]
    up = np.column_stack([-np.sin(turn)*np.sin(pitch),np.cos(pitch),
                          np.cos(turn)*np.sin(pitch)])*(width*1.39)[:,None]
    corners = np.array([[-.5,-.5],[.5,-.5],[.5,.5],[-.5,.5]])
    vertices = centres[:,None,:]+corners[:,0,None]*across[:,None,:]+corners[:,1,None]*up[:,None,:]
    # Sample the seven-leaf sprig in the original 2048px diffuse/ARM/normal atlas.
    # The soft crown normals avoid alternating dark and bright planes in sunlight.
    uv = np.tile(np.array([[1110,1255],[1753,1255],[1753,282],[1110,282]])/2048,(count,1))
    normals = centres-np.array([.04,2.44,.37])+.35*np.cross(axis,up/width[:,None])
    normals[:,1] = np.maximum(.25,normals[:,1])
    normals /= np.linalg.norm(normals,axis=1,keepdims=True)
    indices = np.arange(count)[:,None]*4+np.array([0,1,2,0,2,3])
    return vertices.reshape(-1,3),normals.repeat(4,axis=0),uv,indices.ravel()


def simplify_bark(pos,uv,indices,target,prune):
    """Weld the glTF seams for decimation, retaining the original UV per corner."""
    import bmesh
    mesh = bpy.data.meshes.new('Bark')
    mesh.from_pydata(pos.tolist(),[],indices.reshape(-1,3).tolist())
    mesh.uv_layers.new().data.foreach_set('uv',np.ascontiguousarray(uv[indices]).ravel())
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.00007)
    if prune:
        # Remove whole terminal twigs already represented by the leaf cards.
        # Decimating all 697 separate twigs leaves a high minimum face count.
        cut = []
        for root in bm.verts:
            if root.tag:
                continue
            branch = [root]
            root.tag = True
            for v in branch:
                for edge in v.link_edges:
                    other = edge.other_vert(v)
                    if not other.tag:
                        other.tag = True
                        branch.append(other)
            if sum(f.calc_area() for f in {f for v in branch for f in v.link_faces})<.0065:
                cut.extend(branch)
        bmesh.ops.delete(bm,geom=cut,context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new('Bark',mesh)
    bpy.context.scene.collection.objects.link(obj)
    modifier = obj.modifiers.new('Distance','DECIMATE')
    modifier.ratio = min(1.,target/len(mesh.polygons))
    modifier.use_collapse_triangulate = True
    bpy.context.view_layer.update()
    reduced = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    loops = read(reduced.loop_triangles,'loops',3,np.int32)
    vertices = read(reduced.loops,'vertex_index',1,np.int32).ravel()
    pos = read(reduced.vertices,'co',3,np.float32)[vertices]
    normals = read(reduced.vertices,'normal',3,np.float32)[vertices]
    mapped = read(reduced.uv_layers.active.data,'uv',2,np.float32)
    a,b,c = pos[loops].transpose(1,0,2)
    valid = np.linalg.norm(np.cross(a-b,a-c),axis=1)>1.e-10
    corners = loops[valid].ravel()
    bpy.data.objects.remove(obj,do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return pos[corners],normals[corners],mapped[corners],np.arange(len(corners))


def reduced_tree(source,binary):
    """Rebuild the verified Poly Haven mesh for mass instancing in the race scene."""
    def array(index):
        accessor = source['accessors'][index]
        view = source['bufferViews'][accessor['bufferView']]
        dim = {'SCALAR':1,'VEC2':2,'VEC3':3}[accessor['type']]
        kind = {5123:'<u2',5125:'<u4',5126:'<f4'}[accessor['componentType']]
        start = view.get('byteOffset',0)+accessor.get('byteOffset',0)
        return np.frombuffer(binary,dtype=kind,count=accessor['count']*dim,offset=start).reshape(-1,dim)
    packed = Asset()
    for primitive in source['meshes'][0]['primitives']:
        attr = primitive['attributes']
        pos = array(attr['POSITION'])
        material = source['materials'][primitive['material']]
        if material['name'].endswith('_leaves'):
            pos,normals,uv,indices = foliage_cards(pos)
        else:
            pbr = material['pbrMetallicRoughness']
            uv = array(attr['TEXCOORD_'+str(pbr['baseColorTexture'].get('texCoord',0))])
            for texture in (pbr['baseColorTexture'],pbr['metallicRoughnessTexture'],material['normalTexture']):
                texture['texCoord'] = 0
            branches = material['name'].endswith('_branches')
            pos,normals,uv,indices = simplify_bark(pos,uv,array(primitive['indices']).ravel(),
                                                    3050 if branches else 1100,branches)
        primitive['attributes'] = dict(POSITION=packed.accessor(pos,True),NORMAL=packed.accessor(normals),
                                       TEXCOORD_0=packed.accessor(uv))
        primitive['indices'] = packed.accessor(indices)
        print('RACE_CANOPY',material['name'],len(indices)//3,flush=True)
    for key in ('bufferViews','accessors'):
        source[key] = packed.doc[key]
    return packed.binary


def stage_scenery():
    """Repack local CC0 glTF geometry without changing its authored root.

    The separate CC0 mask is available from the Alpha entry on the official
    https://api.polyhaven.com/files/grass_medium_01 manifest (2k PNG).
    """
    STAGE.mkdir(exist_ok=True,parents=True)
    root = STAGE.parent/'asset-intake'
    grass_mask = root/'environment/grass_medium_01/textures/grass_medium_01_alpha_2k.png'
    manifest = json.loads((HERE.parent/'unreal/asset-intake.json').read_text(encoding='utf-8'))
    if manifest['license']!='CC0-1.0':
        raise ValueError('Unexpected scenery licence')
    checksums = {STAGE.parent/item['path']:item['sha256'] for item in manifest['files']}
    def verified(path):
        data = path.read_bytes()
        if not path.resolve().is_relative_to(root) or hashlib.sha256(data).hexdigest()!=checksums[path]:
            raise ValueError(f'Unverified scenery dependency {path.name}')
        return data
    result = Asset()
    doc = result.doc
    doc.update(images=[],textures=[],samplers=[],extensionsUsed=['KHR_texture_transform'])
    doc['asset']['copyright'] = 'Poly Haven CC0-1.0: tree_small_02, grass_medium_01, rock_moss_set_01'
    for directory,key in [('water','tree_small_02'),('environment','grass_medium_01'),
                          ('water','rock_moss_set_01')]:
        directory = root/directory/key
        source = json.loads(verified(directory/(key+'_2k.gltf')))
        offsets = {k:len(doc[k]) for k in ('images','samplers','textures','materials','bufferViews','accessors')}
        base = len(result.binary)
        geometry = verified(directory/source['buffers'][0]['uri'])
        if key=='tree_small_02':
            geometry = reduced_tree(source,geometry)
        result.binary.extend(geometry)
        result.binary.extend(b'\0'*(-len(result.binary)%4))
        for view in source['bufferViews']:
            view['byteOffset'] = base + view.get('byteOffset',0)
            doc['bufferViews'].append(view)
        for accessor in source['accessors']:
            accessor['bufferView'] += offsets['bufferViews']
            doc['accessors'].append(accessor)
        for image in source['images']:
            path = directory/image.pop('uri')
            data = verified(path)
            if '_leaves_diff_' in path.name or path.name.startswith('grass_medium_01_diff'):
                alpha = grass_mask if key.startswith('grass') else path.with_name('tree_small_02_leaves_alpha_2k.jpg')
                verified(alpha)
                data = masked_albedo(path,alpha)
                image['mimeType'] = 'image/png'
            image['bufferView'] = len(doc['bufferViews'])
            doc['bufferViews'].append(dict(buffer=0,byteOffset=len(result.binary),byteLength=len(data)))
            result.binary.extend(data)
            result.binary.extend(b'\0'*(-len(result.binary)%4))
            doc['images'].append(image)
        doc['samplers'].extend(source['samplers'])
        for texture in source['textures']:
            texture['sampler'] += offsets['samplers']
            texture['source'] += offsets['images']
            doc['textures'].append(texture)
        for material in source['materials']:
            if material.get('alphaMode')=='BLEND':
                material.update(alphaMode='MASK',alphaCutoff=.41,doubleSided=True)
            pbr = material['pbrMetallicRoughness']
            for texture in (pbr['baseColorTexture'],pbr['metallicRoughnessTexture'],material['normalTexture']):
                texture['index'] += offsets['textures']
            doc['materials'].append(material)
        for node in source['nodes']:
            mesh = source['meshes'][node['mesh']]
            if key.startswith('tree'):
                name = 'Tree'
            elif key.startswith('grass'):
                name = 'Grass'+node['name'].removeprefix(key+'_').removesuffix('_LOD0').title().replace('_','')
            else:
                name = 'Rock'+node['name'][-2:]
            # Node translations only lay the individual assets out in the
            # source catalogue. Preserve the plant roots, including buried stem.
            bounds = []
            total = 0
            for p in mesh['primitives']:
                p['attributes'] = {k:v+offsets['accessors'] for k,v in p['attributes'].items()}
                p['indices'] += offsets['accessors']
                p['material'] += offsets['materials']
                a = doc['accessors'][p['attributes']['POSITION']]
                bounds.extend([a['min'],a['max']])
                total += doc['accessors'][p['indices']]['count']//3
            corners = np.array(bounds)[:,[0,2,1]]*100
            result.parts[name] = dict(pivot=[0,0,0],min=corners.min(axis=0).tolist(),
                                      max=corners.max(axis=0).tolist(),triangles=total,slots=len(mesh['primitives']))
            index = len(doc['meshes'])
            doc['meshes'].append(dict(name=name,primitives=mesh['primitives']))
            doc['nodes'].append(dict(name=name,mesh=index))
            doc['scenes'][0]['nodes'].append(index)
    result.save('Brands')


def main():
    global STAGE
    if not bpy.app.background:
        raise RuntimeError('Run in an isolated Blender background process')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('model',choices=MODELS)
    parser.add_argument('--quarters',action='store_true',help='Stage twelve independent body quarters')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    model = args.model
    quadrants = None
    if args.quarters:
        if model in ('Brands','Pits','Wildlife','Crew','Flatbed'):
            parser.error('Only race vehicles have body quarters')
        quadrants = script('race_quarters')
        STAGE = STAGE.with_name('racers-quarters')
    print('RACE_EXPORT_PID',os.getpid(),flush=True)
    if model=='Brands':
        return stage_scenery()
    asset = Asset(model)
    if model in ('Pits','Wildlife','Crew','Flatbed'):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        scene['race_ue_text'] = True
        pieces = script('race_'+model.lower())['build'](scene)
        bpy.context.view_layer.update()
        deps = bpy.context.evaluated_depsgraph_get()
        if model=='Crew':
            grouped = defaultdict(list)
            for obj in scene.objects:
                if obj.type=='MESH':
                    grouped[obj['race_part']].append(obj)
            if set(grouped)!=set(pieces['pivots']):
                raise ValueError('Crew groups and pivots disagree')
            for name,pivot in pieces['pivots'].items():
                asset.add(name,grouped[name],pivot,deps)
        else:
            for obj in pieces:
                asset.add(obj.name,[obj],obj.get('race_pivot',(0,0,0)),deps)
        return asset.save(model)
    jobs = [(crush,prefix,parts,side) for crush,prefix,parts in POSES
            for side in ((False,True) if crush and quadrants else (False,))]
    for crush,prefix,parts,right in jobs:
        pivots = components(model,crush,quadrants,right)
        if quadrants and crush:
            quadrants['apply_rear'](bpy.context.scene,model,pivots,crush)
        if quadrants and model == 'FunCup':
            script('race_funcup')['seat_recess'](bpy.context.scene)
        bpy.context.view_layer.update()
        deps = bpy.context.evaluated_depsgraph_get()
        grouped = defaultdict(list)
        for obj in bpy.context.scene.objects:
            key = obj.get('race_part','Body')
            if quadrants and 'race_driver' in obj:
                key = obj['race_driver']
            grouped[key].append(obj)
        for part in parts:
            asset.add(prefix+part,grouped[part],pivots[part],deps,quadrants,right)
        if right:
            continue
        if (not crush and model!='Vela') or (model=='GT' and crush==.30):
            asset.add(prefix+'Glass',grouped['Body'],pivots['Body'],deps)
        if not crush:
            if quadrants and model in ('GT','FunCup','Vela','Montier',*TRUCKS,*OFFROAD):
                for name in ('Driver','DriverHead'):
                    asset.add(name,grouped[name],(0,0,0),deps)
                if model in ('Vela','Montier'):
                    hub = script('race_open')['HUB'][model]
                elif model in (*TRUCKS,*OFFROAD):
                    hub = script('race_driver')['truck_hub']('Ridgeback' if model in OFFROAD else model)
                else:
                    hub = (.115,-.343,.699) if model=='GT' else (.294,-.268,.926)
                asset.add('Steering',grouped['Steering'],hub,deps)
                for name in ('UpperL','ForeL','UpperR','ForeR'):
                    links = grouped[name]
                    asset.add(name,links,tuple(links[0]['race_pivot']),deps)
            for name in ('Wiper','WiperR'):
                if name in pivots:
                    asset.add(name,grouped[name],pivots[name],deps)
            for mount in ('LampL','LampR','CornerL','CornerR','Lip'):
                asset.add('Loose'+mount,grouped[mount],pivots[mount],deps)
            for corner in ('FL','FR','RL','RR'):
                key = 'Brake'+corner
                if key in grouped:
                    asset.add(key,grouped[key],pivots['Wheel'+corner],deps)
    if model=='GT':
        bpy.ops.wm.read_factory_settings(use_empty=True)
        wall = script('gt_barrier')['build_barrier']()
        bpy.context.view_layer.update()
        asset.add('Barrier',wall.objects,(0,2.491292,0),bpy.context.evaluated_depsgraph_get())
    if quadrants:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        if model=='GT':
            remnants = script('gt_remnants')['build'](bpy.context.scene)
        elif model in (*TRUCKS,*OFFROAD):
            build = script('race_truck_impact' if model in TRUCKS else 'race_monster_impact')['remnants']
            remnants = build(bpy.context.scene)
        else:
            hubs = {k:tuple(cm*.01 for cm in asset.parts['Wheel'+k]['pivot'])
                    for k in ('FL','FR','RL','RR')}
            remnants = script('race_upright')['build'](bpy.context.scene,model,hubs)
        bpy.context.view_layer.update()
        deps = bpy.context.evaluated_depsgraph_get()
        for corner,obj in remnants.items():
            pivot = tuple(cm*.01 for cm in asset.parts['Wheel'+corner]['pivot'])
            asset.add('Remnant'+corner,[obj],pivot,deps)
    asset.save(model)
    if quadrants:
        script('race_paint')['bake'](STAGE/(model+'.glb'))


if __name__=='__main__':
    main()

"""Original TrackLab GT assembly. Run with Blender in background mode only."""
import bpy
import math
import mathutils
import argparse
import sys
import os
from math import sin, cos, pi, sqrt
from pathlib import Path
from mathutils import Vector

if not bpy.app.background:
    raise RuntimeError("Run as a separate background job")
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--review', action='store_true')
parser.add_argument('--final', action='store_true')
parser.add_argument('--save', action='store_true')
parser.add_argument('--export', action='store_true')
parser.add_argument('--livery', type=int)
parser.add_argument('--impact', type=float, help='Front left crush distance in metres')
parser.add_argument('--separated', action='store_true')
parser.add_argument('--flight-ms',type=int,help='Sample flying debris before first ground contact (0 to 180 ms)')
parser.add_argument('--scuff', action='store_true', help='Separate glancing door contact')
parser.add_argument('--detail', action='store_true', help='Inspect the damage close up')
parser.add_argument('--barrier', action='store_true', help='Inspect the tyre wall on the garage apron')
parser.add_argument('--screen', choices=['laminated','polycarbonate'], help='Additional windscreen strike')
# The race exporter supplies a pose explicitly and builds no photographic set.
options = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
args = parser.parse_args(options if __name__ == '__main__' else globals().get('pose_options', []))
if args.separated and args.impact is None:
    parser.error("Specify the measured crush before showing a released mount")
if args.flight_ms is not None and (not args.separated or not 0 <= args.flight_ms <= 180):
    parser.error("Flight requires a released mount and a time between 0 and 180 ms")
if args.screen and (args.impact or 0) < .21:
    parser.error("Use a severe strike for the secondary glass impact")
if (args.export or args.save) and (args.impact is not None or args.livery is not None or args.scuff):
    parser.error("Only export and save the unchanged geometry")
bpy.ops.wm.read_factory_settings(use_empty=True)
here = Path(__file__).resolve().parent
repo = here.parents[1]
scene = bpy.context.scene
print("TrackLab GT", os.getpid(), flush=True)


def part(script, **inputs):
    source = here / (script + ".py")
    env = dict(bpy=bpy, math=math, mathutils=mathutils, __file__=str(source), __name__="__main__")
    env.update(inputs)
    exec(compile(source.read_text(encoding="utf-8-sig"), str(source), "exec"), env)
    return env


def finish(name, rgb, metal, rough, coat=0):
    m = bpy.data.materials.new(name)
    if not m.node_tree:
        m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF')
    for key, value in [('Base Color', (*rgb, 1)), ('Metallic', metal), ('Roughness', rough), ('Coat Weight', coat)]:
        b.inputs[key].default_value = value
    return m


def panel(name, verts, faces, mat, thickness=0, edge=0):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    mesh.materials.append(mat)
    mesh.polygons.foreach_set('use_smooth', [True]*len(faces))
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    if thickness:
        mod = obj.modifiers.new("Return", 'SOLIDIFY')
        mod.thickness = thickness
        mod.offset = 0
    if edge:
        mod = obj.modifiers.new("Edge radius", 'BEVEL')
        mod.width = edge
        mod.segments = 3
        mod.harden_normals = True
    return obj


def loft(name, mat, fn, n, k, thickness=.003, edge=.001):
    verts = [fn(i/n, j/k) for i in range(n+1) for j in range(k+1)]
    faces = [(a,a+k+1,a+k+2,a+1) for i in range(n) for j in range(k) for a in [i*(k+1)+j]]
    return panel(name, verts, faces, mat, thickness, edge)


def wheel_set():
    bpy.ops.import_scene.gltf(filepath=str(here/'preview/TrackLabGTWheel.glb'))
    root = bpy.data.objects['GT_WheelCarrier']
    tree = [root, *root.children_recursive]
    for x, y, label in [(1.38,-.84,'FL'),(1.38,.84,'FR'),(-1.38,-.84,'RL'),(-1.38,.84,'RR')]:
        copies = {}
        for obj in tree:
            new = obj.copy()
            new.name = label + '_' + obj.name
            scene.collection.objects.link(new)
            copies[obj] = new
        for obj in tree[1:]:
            copies[obj].parent = copies[obj.parent]
        copies[root].location = (x,y,.340)
        copies[root].rotation_mode = 'XYZ'
        copies[root].rotation_euler.z = pi if y < 0 else 0
    for obj in reversed(tree):
        bpy.data.objects.remove(obj, do_unlink=True)


wheel_set()
body = part('gt_body')
z_at, paint = body['gt_z'], body['gt_paint']
part('gt_aero', tail=body['gt_tail'])
part('gt_cabin', articulated=bool(globals().get('quadrants')))
carbon = finish('Autoclave charcoal', (.014,.017,.024), .38, .32, .3)
grille = finish('Black chrome mesh', (.016,.018,.021), .66, .45)
duct = finish('Intake shadow', (.002,.003,.004), .02, .87)
ice = finish('Glacier blue', (.26,.61,.8), .4, .21, .7)


def nose(y):
    return 2.40 - .22*(abs(y)/.96)**3


def mouth(t):
    return .565-.088*t-.032*max(0,1-t*6)**2-.044*max(0,6*t-5)**2


def fascia(y,t):
    return (nose(y)-.048*(1-t)**2, y, .103+.22*t-.013*(abs(y)/.96)**2)


def header(u,t):
    y = (u*2-1)*.96
    x, _, z = fascia(y,1)
    return (x+.003*sin(t*pi), y, z*(1-t)+(.38+.01*(abs(y)/.96)**4)*t)


loft('Nose bridge',paint,header,120,12,.006,.002)
loft('Centre pinstripe',ice,lambda u,t:(header(.5+(u-.5)*.01354,t)[0]+.004,(u-.5)*.026,header(.5,t)[2]),6,12,.0004,0)
for side in [-1,1]:
    def cheek(u,t):
        y = side*(mouth(t)+(.96-mouth(t))*u)
        x, _, z = fascia(y,t)
        return x-.074*(sin(u*pi)**2)*((1-t)**1.7), y, z
    loft('Curved cheek',paint,cheek,40,44,.007,.002)
    def return_wall(u,t):
        x,y,z = cheek(0,t)
        return x-.147*u, y*(1-.073*u), z
    loft('Mouth return',carbon,return_wall,6,40,.005,.002)
    def corner(u,t):
        x,y,z = cheek(1,t)
        return x-u*(x-1.773), y+side*(.041*sin(pi*u)+.025*u), z+u*(.026+.035*t)
    loft('Bumper return',paint,corner,36,14,.005,.002)
    def inlet(u,t):
        x,y,z = cheek(.47+u*.44, .093+.54*t*(sin(pi*u)**.43))
        return x+.006,y,z
    loft('Brake duct',duct,inlet,40,10,.002,0)
    for i in range(2):
        def dive(u,t):
            x = 2.341-.438*u-.046*i
            y0 = min(1.0, .662+.386*(1-(1-u)**3)+i*.019)
            y = side*(y0-.068+t*(.098+.049*sin(u*pi))*max(.025,sin(pi*u))**.45)
            return x,y,.102+.118*u**2+.089*i+.018*t-.013*sin(u*pi)
        loft('Carbon dive plane',carbon,dive,60,8,.006,.002)
    # Recessed radiator exits. Match the body cut in plan, then roll the
    # carbon rim down to the core and taper the guides into both returns.
    rail = body['gt_extractor']
    def frame(edge, height, t):
        a,b = cos(2*pi*t),sin(2*pi*t)
        r = (a**4+b**4)**-.25
        x = 1.45+(.31+edge)*r*a
        axis,radius = rail(x)
        y = side*axis+(radius+edge)*r*b
        return x,y,z_at(x,y)+height

    roll = ((.009,-.001),(.008,.002),(.006,.0032),(.003,.0036),
            (.001,.003),(-.001,.001),(-.002,-.004),(-.004,-.026),
            (-.009,-.051),(-.013,-.064))
    loft('Bonnet extractor return',carbon,
         lambda u,t:frame(*roll[round(t*(len(roll)-1))],u),104,len(roll)-1,0,0)
    # A black tank behind the cooling stack prevents daylight passing through
    # the shell. Its perimeter crosses the lower flange on every side.
    def cooler(x,v,h):
        axis,radius = rail(x)
        y = side*axis+v*radius
        return x,y,z_at(x,y)+h
    loft('Bonnet extractor well',duct,
         lambda u,t:cooler(1.14+.62*u,2*t-1,-.062),30,8,0,0)
    for i in range(32):
        loft('Extractor core',duct,
             lambda u,t:cooler(1.164+.0183*i+.005*u,2*t-1,-.061+.009*sin(pi*u)),3,6,0,0)

    # Anti-lift louvres span the aperture. Roll the trailing hem over the
    # underside of each vane to give the thin edge a continuous highlight.
    section = ((.043,-.043),(.022,-.025),(.007,-.009),(-.006,.005),
               (-.015,.009),(-.020,.009),(-.022,.010),(-.022,.012),
               (-.020,.013),(-.015,.013),(-.005,.009),(.007,-.004),
               (.024,-.023),(.045,-.041),(.043,-.043))
    for blade in range(5):
        def vane(u,t):
            dx,h = section[round(u*(len(section)-1))]
            q = 2*t-1
            x = 1.213+.112*blade+dx+.009*q*q
            axis,radius = rail(x)
            width = radius*(1-((x-1.45)/.31)**4)**.25
            y = side*axis+q*(width+.004)
            return x,y,z_at(x,y)+h+.003*(1-q*q)-.015*abs(q)**8
        loft('Extractor vane',carbon,vane,len(section)-1,20,0,0)


def lip(u,t):
    y=(u*2-1)*1.038
    outer=2.49-.249*(abs(y)/1.038)**3-.064*(abs(y)/1.038)**16
    return 1.74+t*(outer-1.74), y, .072+.027*(y/1.038)**6+.008*t


loft('Front splitter',carbon,lip,132,22,.022,.005)
loft('Intake sill',carbon,lambda u,t:(2.211+.16*t,(2*u-1)*.574,.096+.004*t),60,4,.021,.003)
loft('Inlet ceiling',carbon,lambda u,t:(2.19+.209*t,(2*u-1)*.48,.318),40,4,.008,.002)
loft('Radiator',duct,lambda u,t:(2.173,(2*u-1)*.575,.086+.24*t),4,2,.006,0)

verts, faces = [], []
for row in range(8):
    z=.115+.028*row
    for col in range(-19,20):
        y=.03233*(col+.5*(row%2))
        if abs(y)>mouth((z-.103)/.22)-.009:
            continue
        base=len(verts)
        for radius,depth in [(.0166,0),(.0153,0),(.0153,.027)]:
            for j in range(6):
                a=(j+.5)*pi/3
                sy=y+radius*cos(a)
                verts.append((nose(sy)-.063-depth,sy,z+radius*1.12*sin(a)))
        for j in range(6):
            for start in (base,base+6):
                a,b=start+j,start+(j+1)%6
                faces.append((a,b,b+6,a+6))
panel('Hexagonal radiator screen',verts,faces,grille)

# Export before adding the photographic set. Evaluate the final modifier stack.
bpy.context.view_layer.update()
suffix = ''
if args.livery is not None:
    palette = part('gt_livery')['apply_livery'](body, args.livery)
    part('gt_decals')['apply_decals'](body, args.livery, palette)
    print("Livery", palette, flush=True)
    suffix += f'-L{args.livery:03d}'
if args.scuff:
    part('gt_scuffs')['apply_scuff'](body)
    part('gt_impact')['dent_door'](scene)
    suffix += '-scuff'
if args.impact is not None:
    if globals().get('right_impact'):
        quadrants['reverse_jig'](scene)
    amount = args.impact/.30
    glazing = part('gt_glazing')
    if amount:
        part('gt_scuffs')['impact_scuffs'](body, amount)
        damage = part('vehicle_damage')
        damage_groups = damage['gt_groups'](scene)
        print('Optics', damage['apply_damage'](scene,damage_groups,'FL',
              fail=amount >= .20,detach=('emitters','housings') if amount >= .70 else ()),flush=True)
        part('gt_impact')['scar_nose'](body,amount)
    sample = None
    if args.flight_ms is not None:
        flight = part('vehicle_debris')['flight']
        def sample(points,pivot,velocity,spin):
            return flight(points,pivot,velocity,spin,args.flight_ms/1000)
    part('gt_impact')['deform_front'](scene, args.impact, args.separated, sample,globals().get('quadrants'))
    part('race_tear')['tear'](scene,'GT',amount,args.separated)
    glazing['damage_corner'](scene, amount)
    suffix += f'-crush-{round(args.impact*1000)}' + ('-released' if args.separated else '')
    if args.flight_ms is not None:
        suffix += f'-{args.flight_ms}ms'
    if args.screen:
        body['windscreen_material'] = args.screen
        glazing['damage_glass'](body, amount)
        suffix += '-' + args.screen
if args.export:
    part('gt_export')['export_clean'](str(here/'preview/TrackLabGTStudy.glb'))
print("Assembly", len(scene.objects), "objects", flush=True)
if args.save:
    bpy.ops.wm.save_as_mainfile(filepath=str(repo/'.tools/TrackLabGT.blend'))

if __name__ == '__main__':
    world = scene.world = bpy.data.worlds.new("Zwartkops pit")
    world.use_nodes = True
    env = world.node_tree.nodes.new('ShaderNodeTexEnvironment')
    env.image = bpy.data.images.load(str(next((repo/'.tools/asset-intake').rglob('zwartkops_pit_2k.hdr'))))
    world.node_tree.links.new(env.outputs[0],world.node_tree.nodes['Background'].inputs[0])
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = .58
    bpy.ops.mesh.primitive_plane_add(size=26, location=(1,3,-.0005))
    mat = finish('Garage pad',(.16,.16,.17),.16,.37)
    t = mat.node_tree
    bs = t.nodes.get('Principled BSDF')
    uv = t.nodes.new('ShaderNodeTexCoord')
    mapping = t.nodes.new('ShaderNodeMapping')
    mapping.inputs['Scale'].default_value = (11,11,1)
    t.links.new(uv.outputs['UV'],mapping.inputs['Vector'])
    for typ in ['diff','arm','nor_dx']:
        im = t.nodes.new('ShaderNodeTexImage')
        im.image = bpy.data.images.load(str(repo/('.tools/polyhaven-review/asphalt_01_'+typ+'_2k.jpg')))
        t.links.new(mapping.outputs[0],im.inputs[0])
        if typ == 'diff':
            t.links.new(im.outputs[0],bs.inputs['Base Color'])
        else:
            im.image.colorspace_settings.name = 'Non-Color'
            if typ == 'arm':
                channels = t.nodes.new('ShaderNodeSeparateColor')
                t.links.new(im.outputs[0],channels.inputs[0])
                rough = t.nodes.new('ShaderNodeMapRange')
                rough.inputs['To Min'].default_value = .23
                rough.inputs['To Max'].default_value = .55
                t.links.new(channels.outputs[1],rough.inputs[0])
                t.links.new(rough.outputs[0],bs.inputs['Roughness'])
            else:
                # Convert the DirectX tangent Y channel for Blender.
                invert = t.nodes.new('ShaderNodeVectorMath')
                invert.operation = 'MULTIPLY_ADD'
                invert.inputs[1].default_value = (1,-1,1)
                invert.inputs[2].default_value = (0,1,0)
                t.links.new(im.outputs[0],invert.inputs[0])
                normal = t.nodes.new('ShaderNodeNormalMap')
                normal.inputs['Strength'].default_value = .32
                t.links.new(invert.outputs[0],normal.inputs['Color'])
                t.links.new(normal.outputs[0],bs.inputs['Normal'])
    bpy.context.object.data.materials.append(mat)

    def slab(label, loc, half, material, edge):
        bpy.ops.mesh.primitive_cube_add(size=2, location=loc)
        obj = bpy.context.object
        obj.name = label
        obj.scale = half
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        obj.data.materials.append(material)
        bevel = obj.modifiers.new('Chamfer','BEVEL')
        bevel.width = edge
        bevel.segments = 3
        bevel.harden_normals = True
        return obj


    cement = finish('Formed concrete', (.17,.16,.15), .08, .68)
    rail = finish('Drain grate', (.10,.091,.077), .77, .44)
    enamel = finish('Line marking', (.6,.6,.58), .04, .57)
    slab('Drain channel',(0,-1.64,.0001),(8,.066,.0005),duct,.0004)
    for y in (-1.703,-1.577):
        slab('Drain lip',(0,y,.002),(8,.005,.002),rail,.0007)
    bars = slab('Grating',(-8,-1.64,.001),(.006,.057,.0015),rail,.001)
    array = bars.modifiers.new('Repeating bars','ARRAY')
    array.count = 640
    array.relative_offset_displace = (2.08333,0,0)
    slab('Pit lane line',(0,-2.16,.0001),(8,.055,.0005),enamel,.0003)
    for x in (-7.2,-2.6,2.4,7.4):
        slab('Concrete column',(x,5,2.7),(.235,.28,2.7),cement,.017)
        slab('Kick plate',(x,5,.235),(.25,.292,.235),carbon,.01)
    for y in (-6,-1,4,9):
        slab('Concrete pier',(-5.4,y,2.7),(.30,.22,2.7),cement,.012)
    for x in [-4.3, -2.72, 2.95, 4.65]:
        slab('Expansion joint',(x,1,.00005),(.003,9,.00045),duct,.0004)

    def light(pos, target, power, width, height):
        bpy.ops.object.light_add(type='AREA', location=pos)
        lamp = bpy.context.object
        lamp.rotation_euler = (Vector(target)-lamp.location).to_track_quat('-Z','Y').to_euler()
        lamp.data.shape = 'RECTANGLE'
        lamp.data.size = width
        lamp.data.size_y = height
        lamp.data.energy = power

    light((0,-2.5,4.2),(0,0,.7),280,5.6,.13)
    light((1,2.4,3.8),(0,0,.5),300,5,.18)
    light((-3,-3,1.8),(-1,0,.7),170,2.2,1.4)
    bpy.ops.object.camera_add()
    cam = scene.camera = bpy.context.object
    cam.data.lens = 62
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24 if args.final else 8
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 5
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1000
    scene.render.resolution_percentage = 100 if args.final else 70
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 12
    scene.view_settings.exposure = -.35
    views = [('GT-Study',(5.81,-4.23,1.26),(.33,.04,.57))]
    if args.review:
        views.extend([('GT-Profile',(0,-9.6,1.05),(0,0,.56)),('GT-Tail',(-6.52,-5.75,1.65),(-.14,0,.58))])
    if args.detail:
        if args.impact is not None:
            views.append(('GT-Corner',(4.01,-2.62,1.20),(1.72,-.57,.41)))
            if args.screen:
                views.append(('GT-Glass',(2.53,-1.28,1.49),(.52,-.30,.98)))
        elif args.scuff:
            views.append(('GT-Door',(1.31,-3.17,.82),(.10,-.87,.46)))
        else:
            views.append(('GT-Wheel',(3.22,-3.14,.72),(1.57,-.78,.41)))
    if args.barrier:
        for obj in scene.objects:
            if obj.type in ('MESH','CURVE') and obj.name not in ('Plane','Concrete column','Concrete column.001'):
                obj.hide_render = True
        part('gt_barrier')['build_barrier']()
        views = [('GT-Barrier',(3.3,-2,1.3),(0,2.2,.43))]
    for name,eye,aim in views:
        cam.data.lens = 51 if name in ('GT-Study','GT-Barrier') else 62
        if args.impact is not None:
            cam.data.lens *= .89
        cam.location = eye
        cam.rotation_euler = (Vector(aim)-cam.location).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath = str(repo/'.tools'/(name+suffix+'.png'))
        bpy.ops.render.render(write_still=True)

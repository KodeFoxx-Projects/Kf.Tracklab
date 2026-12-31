"""Blender 5.3 --background --factory-startup --disable-autoexec --python tools/blender/gt_wheel.py

Append -- --render for the optional Zwartkops Pit HDRI inspection.
Use -- --wear-review for three illustrative stills without exporting a GLB.
Use -- --pickup-review for matched grass and dirt on the scrubbed tyre.
Use -- --pickup-export for a standalone studio overlay on the original slick.

Original TrackLab endurance wheel. Model in millimetres, export metres.
Blender +X forward, +Y outboard axle, +Z up. All parts pivot at axle centre.
"""
import math
from math import cos, sin, tau, radians
from pathlib import Path
import os
import random
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector

if not bpy.app.background:
    raise RuntimeError("Run in a dedicated background process")
bpy.ops.wm.read_factory_settings(use_empty=True)
print("Wheel authoring PID", os.getpid(), flush=True)
here = Path(__file__).resolve().parent
root = here.parents[1]
target = here / "preview" / "TrackLabGTWheel.glb"
target.parent.mkdir(exist_ok=True)
scene = bpy.context.scene


def finish(name, rgb, metal, rough):
    mat = bpy.data.materials.new(name)
    if not mat.node_tree:
        mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = rough
    return mat


rubber = finish("Slick casing", (.014, .016, .020), 0, .61)
tread = finish("Scrubbed compound", (.021, .022, .025), 0, .77)
mould = finish("Raised rubber", (.034, .036, .041), 0, .50)
alloy = finish("Forged graphite", (.115, .127, .155), .88, .29)
silver = finish("Turned aluminium", (.56, .59, .62), .93, .26)
hat = finish("Black anodised", (.042, .046, .055), .81, .38)
iron = finish("Brake iron", (.33, .32, .30), .85, .42)
black = finish("Recess", (.009, .009, .011), .38, .69)
lock = finish("Titanium lock", (.43, .29, .146), .89, .30)
paint = finish("Vermilion caliper", (.65, .031, .009), .28, .26)
chalk = finish("Warm white ink", (.72, .71, .66), .02, .60)
gold = finish("Amber ink", (1, .52, .035), .08, .45)


def pivot(name, parent=None):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.parent = parent
    return obj


axle = pivot("GT_WheelCarrier")
spin = pivot("Spin", axle)
stationary = pivot("BrakeFixed", axle)


def polar(r, y, a, offset=0):
    return (r*cos(a) - offset*sin(a), y, r*sin(a) + offset*cos(a))


class Part:
    def __init__(self, name, parent=spin):
        self.name, self.parent = name, parent
        self.v, self.f, self.materials, self.attrs = [], [], [], []

    def face(self, ids, mat, smooth=True):
        if mat not in self.materials:
            self.materials.append(mat)
        self.f.append(tuple(ids))
        self.attrs.append((self.materials.index(mat), smooth))

    def loft(self, loops, mat, closed=False, smooth=True):
        n = len(loops[0])
        first = len(self.v)
        for loop in loops:
            self.v.extend(loop)
        for i in range(len(loops) if closed else len(loops)-1):
            p, q = first + i*n, first + ((i+1) % len(loops))*n
            for j in range(n):
                k = (j+1) % n
                self.face([p+j, p+k, q+k, q+j], mat, smooth)
        if not closed:
            self.face(range(first+n-1, first-1, -1), mat, False)
            self.face(range(len(self.v)-n, len(self.v)), mat, False)

    def lathe(self, profile, mat, n=144, start=0, arc=tau, centre=(0, 0), smooth=True):
        loops = []
        for i in range(n + int(arc != tau)):
            a = start + arc*i/n
            loops.append([(x+centre[0], y, z+centre[1]) for x,y,z in
                          (polar(r, y, a) for r,y in profile)])
        self.loft(loops, mat, arc == tau, smooth)

    def stud(self, radius, angle, r, y, depth, mat, sides=12):
        x, _, z = polar(radius, 0, angle)
        self.lathe([(r*.05,y), (r,y), (r,y+depth-.5), (r*.85,y+depth),
                    (r*.05,y+depth)], mat, sides, centre=(x,z), smooth=sides>8)

    def build(self, bevel=0):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata([tuple(c*.001 for c in v) for v in self.v], [], self.f)
        for m in self.materials:
            mesh.materials.append(m)
        for face, (index, smooth) in zip(mesh.polygons, self.attrs):
            face.material_index, face.use_smooth = index, smooth
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        for edge in bm.edges:
            if edge.calc_face_angle(0) > .67:
                edge.smooth = False
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        scene.collection.objects.link(obj)
        obj.parent = self.parent
        if bevel:
            mod = obj.modifiers.new("Machined edge", 'BEVEL')
            mod.width, mod.segments, mod.angle_limit = bevel*.001, 3, .39
            obj.modifiers.new("Face normals", 'WEIGHTED_NORMAL')
        return obj


# Continuous casing with a slightly crowned contact band and round shoulders.
tyre = Part("Tyre")
wall = [(229,122),(229,135),(234,139),(240,140),(247,142),(256,146),
        (268,150),(283,152),(294,152.5),(308,152),(316,151),(323,149),
        (328,146),(333,140),(336,133),(338,120)]
# Shallow witness lines from the mould, below the crown of the racing slick.
band = [(339.5,80),(340,0),(339.5,-80)]
for y in (106,96,59,19,-34,-76,-101):
    r = 340 - 2*(abs(y)/120)**3
    band.extend([(r,y+1.3),(r-.38,y+.35),(r-.38,y-.35),(r,y-1.3)])
band.sort(key=lambda v:-v[1])
profile = wall + band + [(r,-y) for r,y in wall[::-1]]
profile += [(258,-133),(294,-142),(319,-137),(325,-115),(325,115),(319,137),(294,142),(258,133)]
tyre.lathe(profile, rubber, 192)
tyre.materials.append(tread)
for i in range(len(tyre.attrs)):
    if 13 <= i % len(profile) <= 17+len(band):
        tyre.attrs[i] = (1, True)
for side in [-1, 1]:
    for r,y in [(247,142),(255,145.6),(265,149),(271,150.5),(311,151.6),
                (314,151.3),(317,150.7),(321,149.5)]:
        tyre.lathe([(r-1,y*side), (r-.4,(y+.7)*side), (r+.5,(y+.7)*side),
                    (r+1,y*side), (r,(y-1)*side)], mould, 144)
tyre_object = tyre.build()

wheel = Part("Rim")
wheel.lathe([(216,-132),(217,130),(220,137),(233,139),(237,141),
             (239,140),(239,134),(230,130),(227,119),(225,74),(222,45),
             (222,-69),(227,-99),(230,-124),(236,-129),(237,-137),(221,-137)], alloy)
wheel.lathe([(226,138),(227,139.5),(230,139.5),(231,138)], silver)
wheel.lathe([(35,36),(38,94),(49,100),(64,98),(72,88),(71,62),(49,36)], alloy)
wheel.build(1)

# Five forged Y spokes, swept away from the caliper toward the outer flange.
spokes = Part("Spokes")
for i in range(5):
    a = tau*i/5 + .18
    for sign in (-1, 1):
        sections = []
        for r,y,w,h,spread in [(52,80,15,17,6),(71,88,14,17,9),(92,99,11,16,13),
                               (128,112,8.5,14,23),(170,120,8,13,39),
                               (200,121,9,13,53),(217,120,13,15,60)]:
            b = a + sign*spread/r + (r-50)*.00035
            sections.append([polar(r,y+dy,b,dx) for dx,dy in
                             [(-w,-h),(w,-h),(w*.95,h*.65),(w*.68,h),(-w*.68,h),(-w*.95,h*.65)]])
        spokes.loft(sections, alloy, smooth=False)
spokes.build(2.2)

# Perforations go through the two rotor faces. Share patch boundary vertices.
disc = Part("Rotor")
lookup = {}


def vertex(point):
    key = tuple(round(v,5) for v in point)
    if key not in lookup:
        lookup[key] = len(disc.v)
        disc.v.append(point)
    return lookup[key]


for row in range(4):
    for sector in range(48):
        r = 126 + (row+.5)*16
        a = (sector+.5)*tau/48
        rings = []
        for y in [17,45]:
            outer, hole = [], []
            for k in range(12):
                b = k*tau/12 + tau/24
                x,z = cos(b),sin(b)
                scale = max(abs(x),abs(z))
                outer.append(vertex(polar(r+8*x/scale,y,a+z/scale*tau/96)))
                hole.append(vertex(polar(r+2.35*x,y,a+(2.35*z+(row-1.5)*2.1)/r)))
            rings.append((outer,hole))
            for k in range(12):
                j = (k+1)%12
                disc.face([outer[k],outer[j],hole[j],hole[k]],iron,False)
        (u,h),(v,g) = rings
        for k in range(12):
            j = (k+1)%12
            disc.face([h[k],h[j],g[j],g[k]],black)
            if (row==3 and k in [10,11,0]) or (row==0 and k in [4,5,6]):
                disc.face([u[k],v[k],v[j],u[j]],iron)
disc.lathe([(39,5),(39,40),(96,40),(115,33),(128,35),(128,23),(95,19)],hat)
for i in range(12):
    disc.stud(118,tau*i/12,6,33,8,silver)
    disc.stud(118,tau*i/12,3,40,1.5,black,6)
disc.build()

hub = Part("CentreLock")
hub.lathe([(28,90),(28,104),(46,104),(50,100),(50,95)],hat)
hub.lathe([(22,99),(22,119),(27,123),(35,123),(39,118),(39,104),(43,101),(43,99)],lock,12,smooth=False)
hub.lathe([(9,88),(9,122),(16,123),(21,122),(22,112),(22,89)],hat,64)
hub.lathe([(18,121),(18,124),(21,124),(21,121)],silver,64)
for i in range(5):
    hub.stud(56,.18+tau*(i+.5)/5,5.2,96,4,black,16)
hub.lathe([(201,92),(218,92),(219,109),(209,110),(201,103)],alloy,8,.75,.08)
hub.stud(203,.79,4,96,34,hat,16)
hub.stud(203,.79,4.6,130,6,silver,12)
hub.build(.5)

caliper = Part("Caliper",stationary)
for y in [5,60]:
    caliper.lathe([(127,y-9),(139,y-11),(192,y-11),(204,y-3),(201,y+8),
                   (185,y+14),(147,y+14),(129,y+6)],paint,36,-.67,1.34)
for b in [-.52,0,.52]:
    caliper.lathe([(193,-1),(208,-1),(209,63),(195,67)],paint,8,b-.09,.18)
for b in [-.48,.48]:
    caliper.stud(163,b,6.6,72,5,hat,6)
    caliper.stud(163,b,3.8,76,2,silver,6)
for b in [-.36, .36]:
    caliper.lathe([(145,73),(192,73),(190,77),(148,77)],paint,5,b-.033,.066)
for b in [-.18,.18]:
    caliper.lathe([(148,73),(184,73),(180,76),(151,76)],hat,5,b-.012,.024)
for radius in [137,191]:
    caliper.lathe([(radius,71),(radius+2,71),(radius+2,74),(radius,74)],paint,28,-.38,.76)
caliper.build(1.7)


def lettering(text,r,y,angle,size,spacing,mat,part,reverse=False):
    for i,c in enumerate(text):
        if c==' ':
            continue
        a = angle + (i-(len(text)-1)/2)*spacing/r*(-1 if reverse else 1)
        font = bpy.data.curves.new("Glyph",type='FONT')
        font.body = c
        font.size, font.extrude, font.shear = size*.001,.00018,.12
        font.align_x, font.align_y = 'CENTER','CENTER'
        glyph = bpy.data.objects.new("Glyph",font)
        scene.collection.objects.link(glyph)
        glyph.location = Vector(polar(r,y,a))*.001
        glyph.rotation_euler = (Matrix.Rotation(-a,4,'Y') @ Matrix.Rotation(-math.pi/2,4,'X')
                                @ Matrix.Rotation(-math.pi/2 + (math.pi if reverse else 0),4,'Z')).to_euler()
        bpy.context.view_layer.update()
        deps = bpy.context.evaluated_depsgraph_get()
        mesh = glyph.evaluated_get(deps).to_mesh()
        start = len(part.v)
        for v in mesh.vertices:
            x,depth,z = (glyph.matrix_world @ v.co)*1000
            if part.parent==spin:
                # Lay the print on the varying radius of the sidewall.
                radius=math.hypot(x,z)
                for (ra,ya),(rb,yb) in zip(wall,wall[1:]):
                    if ra<=radius<rb:
                        depth += ya + (yb-ya)*(radius-ra)/(rb-ra) - 152.5
                        break
            part.v.append((x,depth,z))
        for f in mesh.polygons:
            part.face([start+j for j in f.vertices],mat,False)
        glyph.evaluated_get(deps).to_mesh_clear()
        bpy.data.objects.remove(glyph,do_unlink=True)


labels = Part("SidewallInk")
lettering("TRACKLAB",292,152.8,tau/4,39,30,chalk,labels)
lettering("ENDURANCE",292,152.8,-tau/4,30,24,gold,labels,True)
lettering("305/680 R18",291,152.8,0,13,9,mould,labels)
lettering("SLICK  M2",291,152.8,tau/2,14,10,chalk,labels)
for b in [tau/4-.61,tau/4+.61,-tau/4-.55,-tau/4+.55]:
    labels.lathe([(288,152),(288,153),(296,153),(296,152)],gold,9,b-.087,.174)
labels.build()
badge = Part("CaliperMark",stationary)
lettering("TL",167,74.5,.255,14,10,chalk,badge)
lettering("TL",167,74.5,-.255,14,10,chalk,badge)
badge.build()

pickup_export = '--pickup-export' in sys.argv
pickup_review = '--pickup-review' in sys.argv or pickup_export
review = '--wear-review' in sys.argv or pickup_review
if not review:
    bpy.ops.export_scene.gltf(filepath=str(target),export_format='GLB',export_apply=True,
                              export_yup=True,export_normals=True,export_animations=False)
    print("Exported", target.name, target.stat().st_size, flush=True)

if not review and '--render' not in sys.argv:
    sys.exit(0)

# Inspection lighting and microtexture stay outside the exported assembly.
scene.render.engine = 'CYCLES'
prefs = bpy.context.preferences.addons['cycles'].preferences
try:
    prefs.compute_device_type = 'OPTIX'
    prefs.get_devices()
    for dev in prefs.devices:
        dev.use = dev.type == 'OPTIX'
    if any(d.use for d in prefs.devices):
        scene.cycles.device = 'GPU'
except TypeError:
    pass
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 1280,800
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.world = bpy.data.worlds.new("Pit")
if not scene.world.node_tree:
    scene.world.use_nodes=True
tree = scene.world.node_tree
env = tree.nodes.new("ShaderNodeTexEnvironment")
if not pickup_export:
    env.image = bpy.data.images.load(str(root / '.tools/asset-intake/environment/zwartkops_pit/zwartkops_pit_2k.hdr'))
tree.links.new(env.outputs[0],tree.nodes['Background'].inputs[0])
tree.nodes['Background'].inputs[1].default_value = .35
bpy.ops.mesh.primitive_plane_add(size=70,location=(0,0,-.3399))
floor_object = bpy.context.object
floor = finish("Floor",(.061,.069,.083),0,.54)
bpy.context.object.data.materials.append(floor)
for mat,scale,strength in [(tread,280,.55),(rubber,470,.24),(floor,155,.16),(iron,320,.1)]:
    tree = mat.node_tree
    noise = tree.nodes.new("ShaderNodeTexNoise")
    noise.inputs['Scale'].default_value=scale
    bump = tree.nodes.new("ShaderNodeBump")
    bump.inputs['Strength'].default_value=strength
    bump.inputs['Distance'].default_value=.0008
    coords = tree.nodes.new('ShaderNodeTexCoord')
    tree.links.new(coords.outputs['Object'],noise.inputs['Vector'])
    tree.links.new(noise.outputs['Fac'],bump.inputs['Height'])
    tree.links.new(bump.outputs['Normal'],tree.nodes['Principled BSDF'].inputs['Normal'])
    if mat==tread:
        grain = bump
        wear = tree.nodes.new('ShaderNodeTexNoise')
        wear.inputs['Scale'].default_value=34
        ramp = tree.nodes.new('ShaderNodeValToRGB')
        ramp.color_ramp.elements[0].position=.33
        ramp.color_ramp.elements[0].color=(.011,.012,.014,1)
        ramp.color_ramp.elements[1].position=.67
        ramp.color_ramp.elements[1].color=(.037,.038,.040,1)
        tree.links.new(coords.outputs['Object'],wear.inputs['Vector'])
        tree.links.new(wear.outputs['Fac'],ramp.inputs['Fac'])
        tree.links.new(ramp.outputs['Color'],tree.nodes['Principled BSDF'].inputs['Base Color'])
for loc,power,width in [((.25,1.1,1.25),42,1.2),((-1,-.4,.85),55,1),((1,-.5,.4),22,.55)]:
    bpy.ops.object.light_add(type='AREA',location=loc)
    light=bpy.context.object
    light.data.energy,light.data.size=power,width
    light.rotation_euler=(-light.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(-.88,1.83,.56))
scene.camera=bpy.context.object
scene.camera.rotation_euler=(-scene.camera.location).to_track_quat('-Z','Y').to_euler()
scene.camera.data.lens=57


def off_track(name, surface, loss):
    """Illustrative material on the rotating surface. Dimensions are millimetres."""
    grass = name == 'Grass'
    rng = random.Random(681 if grass else 682)
    soil = [finish('Wet loam',(.046,.021,.009),0,.28),
            finish('Damp clay',(.116,.055,.022),0,.41),
            finish('Dry aggregate',(.187,.106,.051),0,.76)]
    for m in soil:
        nodes = m.node_tree
        noise = nodes.nodes.new('ShaderNodeTexNoise')
        noise.inputs['Scale'].default_value = 420
        bump = nodes.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = .58
        bump.inputs['Distance'].default_value = .0013
        coord = nodes.nodes.new('ShaderNodeTexCoord')
        nodes.links.new(coord.outputs['Object'],noise.inputs['Vector'])
        nodes.links.new(noise.outputs['Fac'],bump.inputs['Height'])
        nodes.links.new(bump.outputs['Normal'],nodes.nodes['Principled BSDF'].inputs['Normal'])
    greens = [finish('Verge blade',c,0,.49) for c in
              [(.034,.083,.012),(.073,.17,.018),(.167,.255,.035),(.24,.26,.055),(.40,.29,.095)]]

    # Follow the casing around the shoulder to the sidewall. Every cluster
    # starts on the tyre, with its longer axis generally following rotation.
    edge = []
    distance = 120
    for r,y in wall[::-1]:
        r -= loss*(1+.43*(y/120)**2)*min(1,max(0,(r-316)/22))
        if edge:
            distance += math.hypot(r-edge[-1][1],y-edge[-1][2])
        edge.append((distance,r,y))

    def point(a,s,h):
        if abs(s)<=120:
            return polar(surface(a,s)[0]+h,s,a)
        for (u,r,y),(v,r2,y2) in zip(edge,edge[1:]):
            if abs(s)<=v:
                t = (abs(s)-u)/(v-u)
                return polar(r+t*(r2-r)+h*(y2-y)/(v-u),
                             math.copysign(y+t*(y2-y)+h*(r-r2)/(v-u),s),a)
        raise ValueError("Pickup outside tyre shoulder")

    if pickup_export:
        batches = [Part(name+'Pickup'+str(i+1),None) for i in range(8)]
        exported = 0
    else:
        part = Part(name+' pickup')
    counts = dict(blades=0,clods=0)
    for i in range(160 if grass else 245):
        a = rng.uniform(0,tau)
        # A few isolated splashes on the outer face, mostly near the shoulder.
        side = i%14==0
        s = rng.uniform(156,184) if side else rng.uniform(-114,123)
        for j in range(rng.randint(2,5) if side else rng.randint(8,24)):
            b = a+rng.gauss(0,.035 if side else .077)
            y = s+max(-24,min(24,rng.gauss(0,6 if side else 14)))
            blade = rng.random() < (.59 if grass else .018)
            angle = rng.uniform(-1.3,1.3) if blade else rng.uniform(-.42,.25)
            length = rng.uniform(7,39) if blade else rng.uniform(1.3,10)
            if side:
                length *= .47
            width = rng.uniform(.45,1.75) if blade else length*rng.uniform(.16,.42)
            height = rng.uniform(.5,3.8) if blade else width*rng.uniform(.45,1.5)
            rows = []
            if blade:
                counts['blades'] += 1
                curl = rng.uniform(-.14,.14)*length
                for t in (0,.2,.4,.6,.8,1):
                    u = length*(t-.5)
                    w = width*(1-.5*t)*rng.uniform(.7,1.12)
                    h = .15+height*t*t
                    v = curl*sin(t*math.pi)
                    # Raised midrib and a torn tip. Keep the root embedded.
                    rows.append([point(b+(u*cos(angle)-z*sin(angle))/339,
                                       y+u*sin(angle)+z*cos(angle),h+dh)
                                 for z,dh in [(v-w,-.18),(v,.22),(v+w,-.09),(v,-.23)]])
                mat = rng.choice(greens)
            else:
                counts['clods'] += 1
                if j==0 and not side and not grass:
                    length *= 3
                    width *= 2.8
                    height *= .8
                for t,amp in [(-1,.18),(-.6,.88),(0,1),(.48,.74),(1,.09)]:
                    offset = t*length
                    rows.append([point(b+(offset*cos(angle)+rng.uniform(-.3,.3))/339,
                                       y+offset*sin(angle)+width*amp*sin(k)*rng.uniform(.64,1.26),
                                       height*(amp*cos(k)*rng.uniform(.6,1.3)+.09))
                                 for k in (n*tau/7 for n in range(7))])
                mat = rng.choices(soil,weights=[5,4,1])[0]
            # Keep both random streams intact when selecting one material family.
            if pickup_export:
                if blade!=grass:
                    continue
                part = batches[exported%len(batches)]
                exported += 1
            part.loft(rows,mat)
    if pickup_export:
        print(name,exported,"pieces",flush=True)
        return [batch.build() for batch in batches]
    print(name,counts,flush=True)
    return part.build(),soil


def wear_review():
    """Offline art review only. The three wear depths are illustrative inputs."""
    scene.camera.location = (-1.68,1.08,.64)
    scene.camera.rotation_euler = (-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    # Keep the existing sidewalls and shoulders. Replace the contact band only.
    mesh = tyre_object.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    remove = [f for f in bm.faces if f.material_index == 1
              and abs(f.calc_center_median().y) < .120]
    bmesh.ops.delete(bm,geom=remove,context='FACES')
    bm.to_mesh(mesh)
    bm.free()
    base = [v.co.copy() for v in mesh.vertices]
    pit = finish('Gauge recess',(.005,.005,.006),0,.87)
    picked = finish('Rubber pickup',(.009,.010,.011),0,.57)
    torn = finish('Rolled rubber',(.029,.028,.026),0,.82)
    scuff = finish('Lockup abrasion',(.072,.068,.063),0,.82)
    streak = finish('Abraded streak',(.014,.014,.015),0,.72)
    shoulder = finish('Scrubbed edge',(.022,.021,.020),0,.62)
    for mat in [scuff,streak,shoulder]:
        nodes = mat.node_tree
        noise = nodes.nodes.new('ShaderNodeTexNoise')
        noise.inputs['Scale'].default_value = 240
        bump = nodes.nodes.new('ShaderNodeBump')
        bump.inputs['Strength'].default_value = .58
        bump.inputs['Distance'].default_value = .001
        coord = nodes.nodes.new('ShaderNodeTexCoord')
        nodes.links.new(coord.outputs['Object'],noise.inputs['Vector'])
        nodes.links.new(noise.outputs['Fac'],bump.inputs['Height'])
        nodes.links.new(bump.outputs['Normal'],nodes.nodes['Principled BSDF'].inputs['Normal'])

    # Dimple rows travel with the tyre. As compound disappears, the depth
    # shrinks to zero. A local flat spot cuts across the leading shoulder.
    segments = 1152
    cases = [(1,'Grass',.85),(1,'Dirt',.85)] if pickup_review else [
        (0,'New',0),(1,'Scrubbed',.85),(2,'Worn',2.7)]
    for stage,name,loss in cases:
        rng = random.Random(420)
        floor_object.location.z = -.3399 + loss*.001
        shader = tread.node_tree.nodes['Principled BSDF']
        shader.inputs['Roughness'].default_value = [.49,.75,.66][stage]
        grain.inputs['Strength'].default_value = [.17,.52,.65][stage]
        for i,col in enumerate([(.012,.017),(.014,.032),(.018,.040)][stage]):
            ramp.color_ramp.elements[i].color=(col,col*1.03,col*1.09,1)

        def surface(a,y):
            crown = 340 - 2*(abs(y)/120)**3
            # The loaded outside shoulder loses rubber faster.
            worn = loss * (1 + .43*max(y/120,0)**2)
            spot = 0
            if stage==2:
                flat = (a-2.70)*340 + y*.07
                spot = max(0,1.72-flat**2/680 - ((y-25)/99)**2) * min(1,(120-abs(y))*.05)
            return crown-worn-spot, worn+spot, spot

        for vert,co in zip(mesh.vertices,base):
            radius = math.hypot(co.x,co.z)*1000
            if radius>316:
                amount = loss*(1+.43*max(0,co.y/.12)**2)*min(1,(radius-316)/22)
                vert.co = (co.x*(1-amount/radius),co.y,co.z*(1-amount/radius))
        mesh.update()
        # A regular radial grid preserves the recessed geometry in glancing light.
        skin = bpy.data.meshes.new("Inspection band")
        for m in [tread,pit,scuff,streak,shoulder]:
            skin.materials.append(m)
        if pickup_review:
            deposits,soil = off_track(name,surface,loss)
            for m in soil:
                skin.materials.append(m)
        vs,fs,indices = [],[],[]
        streaks = [rng.random() for _ in range(241)]
        for i in range(segments):
            a = tau*i/segments
            x = ((i+36)%72-36)*tau*340/segments
            for j in range(241):
                y = j-120
                radius, worn, spot = surface(a,y)
                d = math.hypot(x, (y+25)%50-25)
                indent = max(0,3.8-worn)*min(1,max(0,(5-d)*.75))
                if stage==0 and y in (-102,-76,-34,19,59,96,106):
                    radius -= .37
                if stage:
                    radius += stage*.055*sin(a*152+sin(y*.35)*2)*sin(y*.94)
                vs.append(tuple(t*.001 for t in polar(radius-indent,y,a)))
                if j==240:
                    continue
                u,v = i*241+j, ((i+1)%segments)*241+j
                fs.append((u,u+1,v+1,v))
                material = 0
                if stage and y>84+4*sin(11*a)+3*sin(48*a)+rng.uniform(-7,7):
                    material = 4
                if spot>.02+streaks[j]*.56+rng.random()*.55:
                    material = 2 if streaks[j]+rng.uniform(-.27,.27)>.46 else 3
                if indent>1.3 and d<4.2:
                    material = 1
                if pickup_review:
                    # Thin pressed-on mud between raised clumps. Stretch the
                    # smears along the tread, scattering grit at their edges.
                    patch = (sin(13*a+.034*y)+.73*sin(23*a-.11*y)+.64*cos(32*a+.05*y)
                             +.46*sin(47*a+.53*y)+.34*sin(63*a-.91*y)
                             +.3*sin(174*a+1.6*y)+.18*cos(62*a-2.85*y))
                    if patch > (2.05 if name=='Grass' else .74):
                        material = 5 if patch>1.46 else 6
                indices.append(material)
        skin.from_pydata(vs,[],fs)
        skin.polygons.foreach_set('material_index',indices)
        skin.polygons.foreach_set('use_smooth',[True]*len(fs))
        skin.update()
        band_obj = bpy.data.objects.new('Review '+name,skin)
        scene.collection.objects.link(band_obj)
        # Thin ridges of rolled compound and irregular pickup accumulate at
        # the edges of the contact patch. Exclude the abraded lockup patch.
        flecks = Part("Marbles")
        for i in range([0,1300,3600][stage]):
            a = rng.uniform(0,tau)
            y = rng.choice([-1,1])*rng.uniform(72,116) if rng.random()<.67 else rng.uniform(-114,114)
            if surface(a,y)[2]>.75:
                continue
            marble = rng.random()<.24
            length = rng.uniform(1,5 if marble else 12)
            width = rng.uniform(.45,2.7 if marble else 1.25)
            height = rng.uniform(.4,2.6 if marble else 1.2)
            tilt = rng.uniform(-1,1) if marble else rng.uniform(.05,.4)
            rows = []
            for k,amp in [(-1,.11),(-.55,.8),(0,1),(.48,.78),(1,.09)]:
                b = a + k*length/340
                local_y = y+k*length*tilt+rng.uniform(-.45,.45)
                r = surface(b,local_y)[0]
                rows.append([polar(r+height*amp*cos(t),local_y+width*amp*sin(t),b)
                             for t in (tau*n/6 for n in range(6))])
            flecks.loft(rows,rng.choice([picked,picked,torn]))
        debris = flecks.build() if flecks.v else None
        scene.render.filepath = str(root/'.tools'/('GT-Tyre-'+name+'.png'))
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(band_obj,do_unlink=True)
        bpy.data.meshes.remove(skin)
        if debris:
            bpy.data.objects.remove(debris,do_unlink=True)
        if pickup_review:
            bpy.data.objects.remove(deposits,do_unlink=True)


if pickup_export:
    # Fit the undeformed production candidate, with both origins on its axle.
    # No wheel, lights, floor or development-only wear meshes in this overlay.
    def base_surface(a,y):
        samples = [(338,120),*band,(338,-120)]
        for (r1,y1),(r2,y2) in zip(samples,samples[1:]):
            if y2<=y<=y1:
                return (r1+(r2-r1)*(y-y1)/(y2-y1),)
        raise ValueError("Outside tread")

    bpy.ops.object.select_all(action='DESELECT')
    for kind in ('Grass','Dirt'):
        for obj in off_track(kind,base_surface,0):
            obj.data.polygons.foreach_set('use_smooth',[True]*len(obj.data.polygons))
            obj.data.edges.foreach_set('use_edge_sharp',[False]*len(obj.data.edges))
            obj.data.update()
            obj.select_set(True)
    overlay = target.with_name('TrackLabPickup.glb')
    bpy.ops.export_scene.gltf(filepath=str(overlay),export_format='GLB',use_selection=True,
                              export_yup=True,export_normals=True,export_animations=False)
    print("Exported",overlay.name,overlay.stat().st_size,flush=True)
elif review:
    wear_review()
else:
    scene.render.filepath=str(root/'.tools/GT-Wheel.png')
    bpy.ops.render.render(write_still=True)

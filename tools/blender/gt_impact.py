"""Illustrate a measured C++ zone state on a GT copy, in metres.

Folds, launch velocities and rest poses are art direction. Flight samples
use rigid transforms and gravity up to the first ground contact.
"""
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Euler
from random import Random


def _tear(mesh, original, primer):
    """Split the loaded corner along panel edges and the bent grille cells."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    rng = Random(213)
    removed = []
    for face in bm.faces:
        p = original[face.verts[0].index]
        if p[0] < 1.75 or p[1] > -.06:
            continue
        x,y,z = sum((original[v.index] for v in face.verts))/len(face.verts)
        edge = max(1.885+.56*(y+1), 2.26+1.6*(y+.22)) + rng.uniform(-.011,.011)
        if x > edge and y < -.138 + .23*(.21-z):
            removed.append(face)
    rim = {e for f in removed for e in f.edges if not e.is_boundary}
    bmesh.ops.delete(bm,geom=removed,context='FACES')
    if removed:
        mesh.materials.append(primer)
        edge_verts = set()
        for e in rim:
            if e.is_valid and e.is_boundary:
                edge_verts.update(e.verts)
        for v in sorted(edge_verts,key=lambda p:p.index):
            v.co.z += rng.uniform(-.006,.004)
        # A thin dark backing with flecks of primer at the fractured edge.
        for e in sorted((e for e in rim if e.is_valid and e.is_boundary),key=lambda p:p.index):
            a,b = e.verts
            tip = bm.verts.new((a.co+b.co)/2 + Vector((-.003,.001,-rng.uniform(.003,.018))))
            f = bm.faces.new([a,b,tip])
            if rng.random() < .53:
                f.material_index = len(mesh.materials)-1
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def _wreckage(primer, sample):
    """Expose the bent frame, radiator fins, torn loom and broken fasteners."""
    rng = Random(177)
    metal = bpy.data.materials['GT | Satin machined edge']
    rubber = bpy.data.materials['GT | Flush window seal']
    steel = bpy.data.materials['GT | Smoked graphite']
    paint = bpy.data.objects['Nose bridge'].data.materials[0]
    def beam(a,b,w,h,mat,roll=0):
        a,b = Vector(a),Vector(b)
        bpy.ops.mesh.primitive_cube_add(size=2,location=(a+b)*.5)
        obj = bpy.context.object
        obj.name = 'GT | Torn support'
        obj.scale = (w/2,h/2,(b-a).length/2)
        bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        obj.rotation_euler = (b-a).to_track_quat('Z','Y').to_euler()
        obj.rotation_euler.rotate_axis('Z',roll)
        obj.data.materials.append(mat)
        bevel = obj.modifiers.new('Stamped return','BEVEL')
        bevel.width = min(.004,h*.18,w*.18)
        bevel.segments = 2
    beam((1.56,-.52,.245),(1.846,-.60,.26),.125,.135,steel)
    beam((1.84,-.60,.26),(1.945,-.53,.21),.118,.128,steel,.23)
    beam((1.916,-.53,.215),(2.065,-.208,.165),.09,.12,steel,.24)
    for z in (.134,.195):
        beam((1.974,-.545,z+.056),(2.11,-.228,z),.009,.008,metal,.24)
    # Folded upper lamp cradle and an exposed triangulated frame behind it.
    beam((1.48,-.69,.55),(1.78,-.59,.48),.053,.06,steel)
    beam((1.78,-.59,.48),(1.89,-.77,.35),.044,.042,primer)
    beam((1.78,-.59,.48),(1.94,-.32,.37),.037,.028,metal)
    beam((1.68,-.78,.52),(1.85,-.74,.47),.019,.028,steel)
    beam((1.85,-.74,.47),(1.91,-.595,.38),.019,.028,steel)
    for j in range(6):
        a = (1.816+j*.025,-.773+.048*j,.433-.012*j)
        b = (a[0]+.039,a[1]+.012,a[2]-.044)
        beam(a,b,.024,.016,steel if j%2 else metal,.61)
    beam((1.60,-.81,.49),(1.83,-.69,.374),.043,.031,metal)
    beam((1.83,-.69,.374),(1.95,-.532,.395),.039,.02,steel)
    beam((1.86,-.69,.31),(1.99,-.29,.257),.086,.20,rubber)
    for j in range(38):
        u = j/38
        q = rng.uniform(-.009,.009)
        x,y = 1.903+.13*u+q,-.70+.40*u
        beam((x,y,.286-.049*u),(x+.009+q,y+.022,.397-.048*u+q),.005,.006,steel if j%5 else primer)
    for i in range(3):
        wire = bpy.data.curves.new('Torn harness','CURVE')
        wire.dimensions = '3D'
        wire.bevel_depth = .007 if i==0 else .003
        wire.bevel_resolution = 2
        spline = wire.splines.new('BEZIER')
        spline.bezier_points.add(3)
        for pt,p in zip(spline.bezier_points,[(1.66,-.83,.47),(1.87,-.845,.28+i*.032),
                  (1.922,-.789,.13+i*.027),(1.88+i*.012,-.64,.302-i*.066)]):
            pt.co = p
            pt.handle_left_type = pt.handle_right_type = 'AUTO'
        wire.materials.append(rubber if i!=1 else primer)
        bpy.context.collection.objects.link(bpy.data.objects.new(wire.name,wire))
    for _ in range(68):
        x,y = rng.triangular(1.8,3.04,2.24),rng.triangular(-1.68,-.46,-1.02)
        if x>2.20 and y> -1.32:
            continue
        w = rng.uniform(.006,.061)
        m = bpy.data.meshes.new('Chipped laminate')
        points = np.array([(x,y,.004),(x+w,y+w*.16,.004),(x+w*.68,y+w*.42,.004+.32*w),
                           (x-.004,y+w*.68,.004)])
        if sample:
            pivot = np.array([2.10+.26*(x-2.2),-.79+.35*(y+1),rng.uniform(.24,.50)])
            points = sample(points-[x,y,.004]+pivot,pivot,
                            (rng.uniform(.32,4),rng.uniform(-5,-1),rng.uniform(.4,3.8)),
                            [rng.uniform(-32,32) for i in range(3)])
        m.from_pydata(points.tolist(),[],[(0,1,2),(0,2,3)])
        m.materials.append(rng.choice((steel,paint,rubber,metal)))
        bpy.context.collection.objects.link(bpy.data.objects.new(m.name,m))


def deform_front(scene, crush_m, separated, sample=None):
    if not 0 <= crush_m <= .30 or (separated and crush_m < .30):
        raise ValueError("Expected the front impact review specification")
    if crush_m == 0:
        return
    amount = crush_m / .30
    primer = bpy.data.materials.new('GT | Fractured primer')
    primer.diffuse_color = (.079,.073,.065,1)
    primer.roughness = .72
    lamps = ('GT | Headlamp bezel','GT | Headlight gasket','GT | Reflector channel',
             'GT | LED blade','GT | Projector ring','GT | Projector element')
    torn = ('GT | Rolled fenders','GT | Sculpted flank','GT | Front sweep','GT | Crown',
            'GT | Nose abrasion','GT | Front parting seam','Nose bridge','Hexagonal radiator screen','Inlet ceiling','Intake sill','Radiator')
    for obj in list(scene.objects):
        if obj.type != 'MESH' or not obj.data.vertices or obj.name[:3] in {'FL_', 'FR_', 'RL_', 'RR_'}:
            continue
        if max((obj.matrix_world @ Vector(v)).x for v in obj.bound_box) <= 1.48:
            continue
        if obj.data.users > 1:
            obj.data = obj.data.copy()
        mesh = obj.data
        coords = np.empty((len(mesh.vertices), 3), dtype=np.float32)
        mesh.vertices.foreach_get("co", coords.reshape(-1))
        transform = np.array(obj.matrix_world)
        world = coords @ transform[:3, :3].T + transform[:3, 3]
        x, y, z = world.T.copy()
        near = y.mean() < -.38
        if obj.name.startswith(lamps):
            if not near or obj.hide_render:
                continue
            if amount >= .20 and obj.name.startswith(('GT | Reflector channel','GT | Projector ring')):
                obj.material_slots[0].link = 'OBJECT'
                obj.material_slots[0].material = bpy.data.materials['GT | Smoked graphite']
        cut = separated and obj.name.startswith(torn)
        original = world.copy() if cut else None
        # Front-left impact. Keep the rear of the arch and cabin fixed.
        length = np.clip((x - 1.48) / .77, 0, 1)
        across = np.clip((.39 - y) / .86, 0, 1)
        influence = across * across * (3 - 2*across)
        # Opposed triangular folds run along separate creases on the loaded side.
        fold = 4*length*(1-length)
        def crease(axis, width):
            return np.maximum(0, 1-np.abs(axis)/width)
        ridge = crease(x-1.785+.245*y, .145)
        trough = crease(x-1.943+.203*y, .116)
        ridge2 = crease(x-2.117-.08*y, .083)
        dent = crease(y+.675+.28*(z-.25), .292)
        jam = crease(y+.268-.46*(x-2), .084)
        upper = np.clip((z - .27)/.22, 0, 1)
        work = amount * influence
        world[:, 0] -= work * (.30*length**1.55 + .07*length*dent - .033*fold*ridge)
        world[:, 1] -= work * (.078*fold - .055*length*dent + .03*jam*length)
        world[:, 2] += work * (upper*fold*(.044+.21*ridge-.092*trough+.075*ridge2) +
                               length*(.031-.054*dent+.034*jam) + .032*ridge2)
        if obj.name.startswith('Hexagonal radiator screen'):
            buckle = work * crease(y+.29-.26*z,.213)
            world[:,0] -= buckle*(.10+.092*crease(z-.183,.11))
            world[:,2] += buckle*(.166-z)*.88
        if near and obj.name.startswith(('Curved cheek','Bumper return','Mouth return','Brake duct','Carbon dive plane')):
            if sample:
                # Common pivot preserves distances across the duct and its six meshes.
                world = sample(np.column_stack((x,y,z)),(2.24,-.78,.22),
                               (.72,-4.2,2.4),(4.5,-1.7,-5.2))
            elif separated:
                # The bumper corner lands outside the wheel with its duct still attached.
                turn = np.array(Euler((.28,-.35,-.67)).to_matrix())
                world = (world-[2.24,-.78,.22]) @ turn.T + [1.86,-1.42,.117]
                world[:,2] = np.maximum(.009,world[:,2])
            else:
                sag = amount*np.clip((x-1.77)/.40,0,1)
                world[:,2] -= .126*sag
                world[:,1] -= .142*sag
        if sample and obj.name == "Front splitter":
            world = sample(np.column_stack((x,y,z)),(2.1,0,.08),(3.1,-.77,1.52),(-.58,.51,.69))
        elif separated and obj.name == "Front splitter":
            # Pose the released part clear of its mounts for close inspection.
            world[:, 0] = x + .365 + .085*y - .072*dent
            world[:, 1] = y - .395 - .084*(x-1.75)
            world[:, 2] = .042*crease(y+.746,.29)+.046*crease(x-2.1,.20)*dent
            world[:, 2] -= min(world[:, 2]) - .013
        inverse = np.linalg.inv(transform)
        local = world @ inverse[:3, :3].T + inverse[:3, 3]
        mesh.vertices.foreach_set("co", local.astype(np.float32).reshape(-1))
        mesh.update()
        if cut:
            _tear(mesh,original,primer)
    if separated:
        _wreckage(primer,sample)
    print("Front left", crush_m, "m, mount separated", separated, flush=True)

def dent_door(scene):
    """Shallow indentation and narrow crease, including the overlaid paint films."""
    for obj in scene.objects:
        if obj.type != 'MESH' or not obj.name.startswith(('GT | Sculpted flank', 'GT | Scuff', 'Left door')):
            continue
        matrix = obj.matrix_world
        inv = matrix.inverted()
        for v in obj.data.vertices:
            p = matrix @ v.co
            if p.y > -.78:
                continue
            h = p.z - .47 - .076*p.x
            depth = max(0, 1-((p.x-.20)/.435)**2 - (h/.128)**2)
            p.y += depth**2 * (.011+.005*max(0,1-abs(h)/.025))
            v.co = inv @ p
        obj.data.update()


def scar_nose(body, amount):
    """Project broken coating across the struck nose and chip an attached lens."""
    if amount < .10:
        return
    rng = Random(774)
    top = body['gt_z']
    raw = bpy.data.materials['Impact scuff | Fractured primer']
    white = bpy.data.materials['Impact scuff | Barrier transfer']
    black = bpy.data.materials['Impact scuff | Rubber drag']
    marks = {}

    def mark(a,b,width,mat,lift,face=False):
        verts,faces = marks.setdefault(mat,([],[]))
        for i in range(31):
            u = i/30
            y = a[0]+u*(b[0]-a[0])
            axis = a[1]+u*(b[1]-a[1])
            n = len(verts)
            for sign in (-1,1):
                q = axis+sign*width*rng.uniform(.22,1)*min(1,u*7,(1-u)*7)
                if face:
                    verts.append((2.40-.22*(abs(y)/.96)**3+.004+lift,y,q))
                else:
                    verts.append((q,y,top(q,y)+lift))
            if i:
                faces.append((n-2,n,n+1,n-1))

    for face in (True,False):
        for i in range(40):
            y = rng.uniform(-.91,-.39) if not face else rng.uniform(-.84,-.29)
            if amount >= .70:
                y = rng.uniform(-.48,-.17)
            stop = min(-.056,y+rng.uniform(.036,.265)*(.5+amount))
            q = rng.uniform(.328,.368) if face else 2.08+(y+.60)*.40+rng.uniform(-.092,.078)
            rake = rng.uniform(-.006,.002) if face else (stop-y)*rng.uniform(.24,.54)
            width = rng.uniform(.0015,.008) * (.44+amount)
            mark((y,q),(stop,q+rake),width*1.6,black,.003,face)
            mark((y,q+.001),(stop-.003,q+rake),width,rng.choice((raw,white)),.004,face)

    if .2 <= amount < .7:
        # Fracture the retained bezel, leaving a dark pocket behind the broken optics.
        from math import cos,sin
        center = Vector((2.134,-.731))
        for i in range(13):
            angle = i*.483+rng.uniform(-.16,.16)
            p = center.copy()
            for j in range(rng.randint(2,5)):
                t = angle+rng.uniform(-.46,.46)
                end = p+Vector((cos(t),sin(t)))*rng.uniform(.012,.026)
                mark((p.y,p.x),(end.y,end.x),.0025/(1+j*.52),white,.017)
                p = end
        for obj in bpy.context.scene.objects:
            if not obj.name.startswith(('GT | LED blade','GT | Projector','GT | Reflector','GT | Headlamp bezel')):
                continue
            mesh = obj.data
            bm = bmesh.new()
            bm.from_mesh(mesh)
            broken = [f for f in bm.faces if (f.calc_center_median().xy-center).length < rng.uniform(.031,.048)]
            if broken:
                bmesh.ops.delete(bm,geom=broken,context='FACES')
                bm.to_mesh(mesh)
                mesh.update()
            bm.free()
        for i in range(11):
            x = center.x+rng.uniform(-.042,.042)
            mark((-.77,x),(-.692,x-.008),.006,black,.007)
    for material,(pts,faces) in marks.items():
        mesh = bpy.data.meshes.new("Abrasions")
        mesh.from_pydata(pts,[],faces)
        mesh.materials.append(material)
        obj = bpy.data.objects.new('GT | Nose abrasion',mesh)
        obj.visible_shadow = False
        bpy.context.collection.objects.link(obj)

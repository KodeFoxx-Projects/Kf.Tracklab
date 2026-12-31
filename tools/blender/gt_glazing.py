"""Severe-impact Blender study. The default preview substitutes laminated glass
on the windscreen only. Its retained outer ply shows a chip and branching
fractures. Set body['windscreen_material'] = 'polycarbonate' for local scuffs
instead. These are art-directed marks, independent of the crash solver.
"""
import math
import random

import bpy
from mathutils import Vector


def damage_glass(body, amount):
    if not 0 <= amount <= 1:
        raise ValueError("Impact amount must be in [0, 1]")
    if amount < .70:
        return None
    kind = body.get('windscreen_material','laminated')
    if kind not in ('laminated','polycarbonate'):
        raise ValueError(kind)
    screens = [o for o in bpy.context.scene.objects if o.name.startswith('GT | Front screen')]
    if len(screens)!=2 or any(len(o.data.vertices)!=89*57 for o in screens):
        raise ValueError("Expected the two gt_body front screen grids")
    pane = min(screens,key=lambda o:o.data.vertices[56].co.y)
    laminated = kind == 'laminated'
    if laminated:
        film = pane.data.materials[0].copy()
        film.name = 'GT | Laminated windscreen'
        for o in screens:
            o.data.materials[0] = film

    # Interpolate the actual 88 by 56 windscreen mesh in local space, including
    # any deformation already applied to the vehicle. Avoid the black frit.
    def locate(uv):
        u,v = uv.x*88,uv.y*56
        i,j = int(u),int(v)
        if not (0<=i<88 and 0<=j<56) or pane.data.polygons[i*56+j].material_index:
            raise ValueError("Mark outside glazing")
        k = i*57+j
        a,b,c,d = (pane.data.vertices[k+n].co for n in (0,1,57,58))
        p = a.lerp(b,v-j).lerp(c.lerp(d,v-j),u-i)
        return p+pane.data.polygons[i*56+j].normal*.00038

    rng = random.Random(1837)
    centre = Vector((.242,.587))
    scale = .53+.47*(amount-.70)/.30
    vertices, faces, shades = [], [], []

    def facet(points, colour):
        first = len(vertices)
        vertices.extend(locate(p) for p in points)
        faces.append(tuple(range(first,len(vertices))))
        shades.append(colour)

    def trace(start, angle, length, width, bend, fork=False):
        count = max(4,int(length/.006))
        at = start
        previous = None
        for n in range(count+1):
            t = n/count
            if n:
                angle += bend/count+rng.uniform(-.135,.135)
                at = at+Vector((math.cos(angle),math.sin(angle)))*(length/count)
            normal = Vector((-math.sin(angle),math.cos(angle)))
            radius = width*(1-.94*t)*rng.uniform(.78,1.14)
            pair = (at-normal*radius,at+normal*radius)
            if previous:
                facet((previous[0],pair[0],pair[1],previous[1]),0 if n%7 else 1)
            previous = pair
            if fork and n in (count//5,count*3//5):
                trace(at,angle+rng.choice((-.53,.69)),length*rng.uniform(.12,.28),radius*.53,.17)

    if laminated:
        # Sparse, asymmetrical runs. Longest fissure leads up and inboard.
        for theta,length,bend in ((-.62,.344,-.44),(.38,.206,.61),(2.58,.121,-.36),
                                  (-2.03,.095,.33),(1.39,.057,-.22)):
            trace(centre,theta,length*scale,.00176*scale,bend,length>.15)
        for _ in range(13):
            trace(centre,rng.uniform(-math.pi,math.pi),rng.uniform(.014,.064)*scale,.00086,.38)
        for i in range(26):
            theta = rng.uniform(-math.pi,math.pi)
            axis = Vector((math.cos(theta),math.sin(theta)))
            across = Vector((-axis.y,axis.x))
            base = centre+axis*rng.uniform(.0001,.008)
            facet((base,base+axis*rng.uniform(.005,.019)*scale,base+across*.004),i%3)
    else:
        for i in range(9):
            trace(centre+Vector((rng.uniform(-.019,.02),rng.uniform(-.018,.012))),
                  -.57,rng.uniform(.021,.071)*scale,.00079,.07)

    mesh = bpy.data.meshes.new("GT | Windscreen contact")
    mesh.from_pydata(vertices,[],faces)
    mesh.update()
    material = body['_gt_material']
    mesh.materials.append(material("GT | Frosted edge",(.55,.64,.68),.16,.22,.78,
                                   transparency=.19 if laminated else .56))
    mesh.materials.append(material("GT | Edge reflection",(.82,.89,.92),.27,.14,.95,.32))
    mesh.materials.append(material("GT | Chip shadow",(.028,.052,.066),.18,.24,.52))
    mesh.polygons.foreach_set('material_index',shades)
    obj = bpy.data.objects.new("GT | Windshield "+kind,mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = pane
    return obj


def damage_corner(scene, amount):
    """Pose a stationary damaged left corner after deform_front, once per copy.

    Toe, camber, load deflection and the mirror strike are illustrative. No
    suspension kinematics or tyre pressure are derived from the crush distance.
    """
    from mathutils import Matrix

    if not 0 <= amount <= 1:
        raise ValueError("Impact amount must be in [0, 1]")
    load = max(0, (amount-.16)/.84)
    if not load:
        return
    bpy.context.view_layer.update()
    carrier = scene.objects['FL_GT_WheelCarrier']
    tyre = scene.objects['FL_Tyre']
    if tyre not in carrier.children_recursive:
        raise ValueError("Expected the front-left wheel hierarchy")
    # Keep one carrier transform for the rotor, caliper and spinning assembly.
    pose = carrier.matrix_world.copy()
    hub = pose.translation.copy()
    radians = math.radians
    rotation = (Matrix.Rotation(radians(-16*load),4,'Z')
                @ Matrix.Rotation(radians(-9*load),4,'X'))
    carrier.matrix_world = (Matrix.Translation(hub+Vector((-.036,-.018,0))*load)
                            @ rotation @ Matrix.Translation(-hub) @ pose)
    bpy.context.view_layer.update()
    # Press the lowest tread into the contact plane, allowing for camber. The
    # copies share GLB data, so local tread deformation requires its own mesh.
    lowest = min((tyre.matrix_world @ p.co).z for p in tyre.data.vertices)
    carrier.location.z -= lowest+.039*load
    bpy.context.view_layer.update()
    ground = 0.0
    for name in ('FL_Tyre','FL_SidewallInk'):
        part = scene.objects.get(name)
        if not part:
            continue
        part.data = part.data.copy()
        to_world = part.matrix_world.copy()
        local = to_world.inverted()
        for v in part.data.vertices:
            p = to_world @ v.co
            if p.z < ground:
                p.z = ground
                v.co = local @ p
        part.data.update()

    # The original wheelhouse has two vertices per arch station. Leave each
    # outer return fixed and fold the flexible inner liner clear of the wheel.
    for liner in scene.objects:
        if not liner.name.startswith("GT | Inner wheelhouse"):
            continue
        mesh = liner.data
        if mesh.vertices[0].co.x < 0 or mesh.vertices[0].co.y >= 0:
            continue
        verts = []
        # The exposed wheelhouse is a moulded liner. Press two shallow ribs
        # along its inner arc, leaving the painted return and both ends fixed.
        stations = (0.,.05,.16,.19,.22,.25,.28,.59,.62,.65,.68,.71,1.)
        for i in range(0,len(mesh.vertices),2):
            outer, inner = (mesh.vertices[j].co for j in (i,i+1))
            for t in stations:
                p = outer.lerp(inner,t)
                if t:
                    p.x += (p.x-hub.x)*.22*load
                    p.z += max(0,p.z-hub.z)*.075*load
                    bead = max(0.,1.-min(abs(t-.22),abs(t-.65))/.06)
                    p.x += .014*bead*load*max(0.,min(1.,(p.x-hub.x-.14)*9.))
                    # Keep the inner leading rib outside the steering sweep.
                    # The 340 mm casing and 152.5 mm half section reach
                    # 373 mm radially under Ackermann lock, before deflection.
                    if p.x>hub.x+.22:
                        radius = max(0.,.383**2-(p.z-hub.z)**2)**.5
                        p.x = max(p.x,hub.x+radius)
                verts.append(p)
        n = len(stations)
        faces = [(i,i+n,i+n+1,i+1) for i in range(len(verts)-n) if i%n!=n-1]
        mesh.clear_geometry()
        mesh.from_pydata(verts,[],faces)
        mesh.polygons.foreach_set('use_smooth',[True]*len(faces))
        mesh.update()

    # A glancing impact folds the housing back about its mount. Keep the two
    # stanchion roots anchored by blending the bend over their lower 70 mm.
    fold = max(0,(amount-.7)/.3)
    if fold <= 0:
        return
    pivot = Vector((.503,-.784,.719))
    turn = (Matrix.Rotation(radians(-57*fold),3,'Z')
            @ Matrix.Rotation(radians(13*fold),3,'X'))
    mirror_names = ('GT | Mirror stanchion','GT | Aerodynamic mirror pod',
                    'GT | Convex mirror','GT | Mirror trim','GT | Mirror ribbon')
    for mirror in scene.objects:
        if not mirror.name.startswith(mirror_names):
            continue
        world = mirror.matrix_world.copy()
        if (world @ mirror.data.vertices[0].co).y >= 0:
            continue
        local = world.inverted()
        if mirror.data.users > 1:
            mirror.data = mirror.data.copy()
        if mirror.name.startswith('GT | Aerodynamic mirror pod'):
            scuff = bpy.data.materials.new('GT | Mirror abrasion')
            scuff.diffuse_color = (.205,.212,.201,1)
            scuff.roughness = .71
            shader = scuff.node_tree.nodes.get('Principled BSDF')
            shader.inputs['Base Color'].default_value = scuff.diffuse_color
            shader.inputs['Roughness'].default_value = scuff.roughness
            mirror.data.materials.append(scuff)
            for face in mirror.data.polygons:
                x,y,z = world @ face.center
                if y < -1.059 and abs(x-.454) < .053*fold:
                    h = z-.891+.17*(x-.454)
                    if abs(h)<.005 or abs(h-.011)<.0025 or abs(h+.013)<.002:
                        face.material_index = len(mirror.data.materials)-1
        for v in mirror.data.vertices:
            p = world @ v.co
            weight = max(0,min(1,(p.z-.739)/.07))
            v.co = local @ p.lerp(pivot+turn @ (p-pivot),weight)
        mirror.data.update()

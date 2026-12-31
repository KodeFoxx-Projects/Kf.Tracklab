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



def _liner_damage(mesh,verts,n):
    """The loaded tyre tears the moulded arch liner away from its clips."""
    from pathlib import Path
    from runpy import run_path
    parts = run_path(str(Path(__file__).with_name('race_parts.py')))
    p = parts['Part']('GT | Torn arch liner and cassette wiring')
    finish = parts['finish']
    resin = finish('GT | Exposed liner',(.049,.054,.058),.07,.75)
    foil = finish('GT | Oxidised heat shield',(.233,.228,.207),.37,.68)
    brass = finish('GT | Exposed braid',(.406,.235,.085),.49,.52)
    alloy = bpy.data.materials['GT | Satin machined edge']
    black = bpy.data.materials['GT | Flush window seal']
    primer = bpy.data.materials['Impact scuff | Fractured primer']
    mesh.materials[0] = resin
    # Pressed foil attached to the aft return. Follow the actual liner
    # stations, leaving room for the tyre with either steering direction.
    rows = []
    for i in range(2,31):
        row = []
        for j in range(3,12):
            q = verts[n*i+j]
            t = (i-2)/28
            crease = max(0.,1.-abs(t-.36+.012*j)*7.)
            foil_depth = .002+.003*(j in (4,8))+.009*crease
            row.append(q+Vector((foil_depth,.0015,.002*math.cos(j))))
        rows.append(row)
    p.loft(rows,foil,closed=False,caps=False)
    # A thin adhesive strip remains along the folded heat shield.
    for i in (1,5,8):
        p.hose([r[i] for r in rows],.0023,primer,6)
    for i in (0,10,26):
        a,b = rows[i][1],rows[i][-2]
        p.rod(a,b,.0033,primer,6)
        for pin in (a,b):
            p.turn(pin,(1,0,0),[(-.009,.008),(.004,.008),(.006,.005)],alloy,8)
    # The front lining came away from its screw. Pinch the exposed
    # edge at the mounting hole, then roll the free end back forward,
    # away from the rising shoulder of the steered tyre.
    hem = []
    for i in range(24,0,-1):
        a,b = verts[-i*n],verts[-i*n+1]
        t = 1.-i/24
        fold = max(0.,1.-abs(t-.39)/.17)
        kick = max(0.,(t-.68)/.32)
        d = .027*fold+.055*kick+.005*math.sin(26*t)
        a += Vector((.013*fold+.036*kick,d,.002*math.cos(15*t)))
        b += Vector((.011*fold+.023*kick,d*.59,.001*math.sin(11*t)))
        v = Vector((.017+.016*fold+.012*kick,-.007,.003*math.sin(17*t)))
        hem.append([a,a+.47*v,a+v,a+v+Vector((.003,.005,0)),a+Vector((.001,.005,0))])
    p.loft(hem,resin,smooth=False)
    p.hose([r[2] for r in hem[7:15]],.0022,primer,6)
    p.hose([r[2] for r in hem[18:]],.0018,foil,6)
    # The leading half has a belt folded out across the remains of the
    # lamp cradle. Its split hem is visible edge-on from the front.
    anchor = verts[-n*13+2]
    ribbon = []
    for dx,dy,dz,tilt in [(0,0,0,.03),(.029,-.015,.031,.18),
                           (.097,-.039,.016,.33),(.125,-.052,.017,.61),
                           (.141,-.078,-.027,1.28),(.165,-.061,-.076,1.53)]:
        row = []
        for d,h in [(-.006,-.032),(.001,-.034),(.003,.035),(-.009,.031),
                    (-.009,.029),(0,.032),(-.002,-.031),(-.006,-.03)]:
            row.append(anchor+Vector((dx+h*math.sin(tilt),dy+d,dz+h*math.cos(tilt))))
        ribbon.append(row)
    p.loft(ribbon,foil,smooth=False)
    p.hose([r[2] for r in ribbon[1:]],.0024,alloy,5)
    for i in (1,3):
        q = ribbon[i][1].lerp(ribbon[i][2],.54)
        p.turn(q,(0,-1,0),[(-.009,.012),(.011,.013),(.015,.006)],black,10)
        p.rod(q,q+Vector((0,-.018,0)),.005,alloy,6)
    # A short layer of pressed foil peels away from the top flange.
    # It retains one end of the screw seat while the other turns down.
    rip = []
    for k,j in enumerate((2,3,4,5)):
        a = ribbon[j][2]
        step = Vector((.013*k,-.007*k,.006-.012*k*k))
        rip.append([a,a+Vector((.006,.002,.003)),a+step+Vector((.009,0.,.002)),
                    a+step+Vector((.008,0.,-.001))])
    p.loft(rip,foil,smooth=False)
    p.hose([r[2] for r in rip],.0025,primer,6)
    # Lamp harness stays clipped to the captive rail. A torn branch
    # hangs beyond it with a two-piece strain relief and exposed copper.
    root = ribbon[3][1]
    wire = [root, root+Vector((.012,-.015,-.03)),Vector((1.924,-1.088,.224)),
            Vector((1.939,-1.054,.167)),Vector((1.974,-1.018,.149)),
            Vector((2.02,-.943,.155)),Vector((2.021,-.846,.19)),
            Vector((1.981,-.812,.246)),Vector((1.938,-.763,.273))]
    # Leave the torn branch straight near the plug. The two retained
    # loops turn smoothly around the fasteners and across the cassette.
    guide = [wire[0],*wire,wire[-1]]
    curve = []
    for a,b,c,d in zip(guide,guide[1:],guide[2:],guide[3:]):
        for j in range(5):
            t = j/5
            curve.append(b+.5*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a))))
    curve.append(wire[-1])
    p.hose(curve,.007,black,8)
    p.hose([q+Vector((.004,0,.006)) for q in curve[5:]],.0024,brass,6)
    for i in (2,4,6):
        p.turn(wire[i],wire[i+1]-wire[i-1],[(-.005,.009),(.006,.009)],primer,8)
    end = wire[4]+Vector((.058,.01,-.029))
    p.hose([wire[4],wire[4]+Vector((.019,0,-.017)),end],.005,black)
    p.box(end,(.029,.025,.018),resin,.003)
    p.box(end+Vector((.011,0,.007)),(.011,.018,.009),brass,.001)
    for dz in (-.003,.003):
        p.rod(end,end+Vector((.029,.009,dz)),.0016,brass,5)
    p.link(bpy.context.scene)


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

    # Keep the outer return fixed. Fold the inner ribs away from the tyre.
    for liner in list(scene.objects):
        if not liner.name.startswith("GT | Inner wheelhouse"):
            continue
        mesh = liner.data
        if mesh.vertices[0].co.x < 0 or mesh.vertices[0].co.y >= 0:
            continue
        verts = []
        # The exposed wheelhouse is a moulded liner. Press two shallow ribs
        # along its inner arc, leaving the painted return and both ends fixed.
        stations = (0.,.05,.16,.19,.22,.25,.28,.59,.62,.65,.68,.71,1.)
        for i in range(0,len(mesh.vertices),8):
            outer, inner = (mesh.vertices[j].co for j in (i,i+7))
            for t in stations:
                p = outer.lerp(inner,t)
                if t:
                    p.x += (p.x-hub.x)*.22*load
                    p.z += max(0,p.z-hub.z)*.062*load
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
        if amount>=.99:
            _liner_damage(mesh,verts,n)
        mesh.clear_geometry()
        mesh.from_pydata(verts,[],faces)
        mesh.polygons.foreach_set('use_smooth',[True]*len(faces))
        mesh.update()

    # As a displaced front wheel digs into the sill, fold the inner
    # return and the torn tongue back with it. Move all surface films
    # through the same smooth displacement, preserving the bonded edge.
    if amount>=.99:
        for obj in list(scene.objects):
            if obj.type!='MESH' or not obj.name.startswith((
                    'GT | Sculpted flank','GT | Inner wheelhouse','GT | Arch return',
                    'GT | Rolled arch edge','GT | Torn arch liner','GT | Rocker blade',
                    'Bonded shell','Scrubbed tyre rubber','GT | Impact scuff')):
                continue
            for v in obj.data.vertices:
                x,y,z = v.co
                if .751<x<1.231 and y<-.63 and z<.62:
                    w = min(1.,(x-.751)/.166,(1.231-x)/.137,(.62-z)/.211)
                    v.co.x -= .069*w*w*(3.-2.*w)
            obj.data.update()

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

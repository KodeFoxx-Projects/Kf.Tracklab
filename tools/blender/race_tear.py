"""Split a loaded skin into a retained flap and a torn opening on a posed car.

Offline art direction. The simulation chooses the damage stage. The split,
remaining attachment and tyre transfer are modelled on the Blender mesh.
"""
from math import cos, sin, tau
from pathlib import Path
from random import Random
from runpy import run_path

import bmesh
import bpy
from mathutils import Vector, Quaternion
from mathutils.bvhtree import BVHTree


def _materials():
    finish = run_path(str(Path(__file__).with_name('race_parts.py')))['finish']
    return [bpy.data.materials.get(name) or finish(name, rgb, metal, rough)
            for name,rgb,metal,rough in [
                ('Ply fracture',(.084,.079,.065),.09,.79),
                ('Broken tow',(.024,.024,.027),.21,.47),
                ('Split coating',(.32,.294,.237),.24,.52),
                ('Tyre transfer',(.004,.0038,.0036),0,.87),
                ('Tyre grain',(.017,.015,.013),.01,.71)]]


def _laminate(sheet, rim, rest, frame, out, along, seed, group):
    """Build the underside and recessed pressing from opposite sides of the split."""
    rng = Random(seed+137)
    points, faces, slots = [], [], []
    def vertex(p):
        points.append(p)
        return len(points)-1
    def face(indices,slot):
        faces.append(indices)
        slots.append(slot)
    # Keep a nearly continuous liner beneath the paint. The bonded ribs turn
    # diagonally across it. Each fold uses the actual pre-tear vertex positions.
    def rib_distance(u,t):
        return abs((u+.32*t+.025*sin(9*t)+.06)%.245-.1225)
    deck, under, edge, seal = {}, {}, {}, {}
    for v,p in rest.items():
        u,t,_ = frame(p)
        rib = rib_distance(u,t)
        height = .009*max(0.,1.-rib/.062)
        deck[v] = vertex(p-out*(.026+.009*u-height+.004*sin(u*13.+t*9.)))
        edge[v] = vertex(p-out*.0005)
        seal[v] = vertex(p-out*(.0045+.001*sin(53*u+16*t)))
        # A second ply bends with the released sheet instead of hovering
        # inside the opening. Peel its last few millimetres at isolated spots.
        n = v.normal if v.normal.dot(out)>0 else -v.normal
        depth = .0038+.004*max(0.,sin(15*u+6*t))*max(0.,u)
        under[v] = vertex(v.co-n*depth)
    for f in sheet:
        u,t,_ = frame(sum((rest[v] for v in f.verts),Vector())/len(f.verts))
        rib = rib_distance(u,t)
        face([deck[v] for v in f.verts],0 if rib<.035 else 1)
        face([under[v] for v in reversed(list(f.verts))],1)
    top = {}
    for e in rim:
        a,b = e.verts
        for v in e.verts:
            if v not in top:
                top[v] = vertex(v.co)
        face([edge[a],edge[b],seal[b],seal[a]],2 if rng.random()<.21 else 0)
        face([seal[a],seal[b],deck[b],deck[a]],0)
        face([top[a],top[b],under[b],under[a]],0 if rng.random()<.83 else 2)
        # Short broken bundles have two bends and taper to a strand. A few
        # remain under tension between the peeled laminate and the inner skin.
        if rng.random()>.15 or e.calc_length()<.004:
            continue
        tangent = (a.co-b.co).normalized()
        for j in range(rng.randint(1,3)):
            k = rng.uniform(.14,.86)
            root = a.co.lerp(b.co,k)
            mate = rest[a].lerp(rest[b],k)
            reach = (mate-root).length
            tip = (mate if .009<reach<.051 and j==0 else
                   root+along*rng.uniform(.005,.021)-out*rng.uniform(.006,.026))
            w = tangent*rng.uniform(.00025,.00072)
            strip = []
            for t in (0.,.38,.75,1.):
                p = root.lerp(tip,t)-out*(.004*sin(t*3.1416))
                half = w*(1.-t*.82)
                strip.extend((vertex(p-half),vertex(p+half)))
                if len(strip)>2:
                    face([strip[-4],strip[-3],strip[-1],strip[-2]],2 if j==0 else 0)
    mesh = bpy.data.meshes.new('Bonded shell and inner pressing')
    mesh.from_pydata(points,[],faces)
    for mat in _materials()[:3]:
        mesh.materials.append(mat)
    mesh.polygons.foreach_set('material_index',slots)
    mesh.update()
    obj = bpy.data.objects.new(mesh.name,mesh)
    obj['race_part'] = group
    bpy.context.scene.collection.objects.link(obj)


def _returned_edge(rim,frame,out,along,group,clip):
    """Loose outer fibre bundles and the folded return below a loaded split."""
    Part = run_path(str(Path(__file__).with_name('race_parts.py')))['Part']
    p = Part('GT | Pulled laminate',group)
    resin,carbon,chip = _materials()[:3]
    seal = bpy.data.materials['GT | Flush window seal']
    across = out.cross(along)
    # Take a continuous part of the actual cut, following both its bends
    # and its varying surface normal. Do not scatter teeth along every edge.
    edges = [e for e in rim if e.calc_length()>.0001]
    if not edges:
        return
    seed = max(edges,key=lambda e:frame(sum((v.co for v in e.verts),Vector())*.5)[0])
    band = list(seed.verts)
    edges.remove(seed)
    for _ in range(2):
        band.reverse()
        reach = 0.
        while reach<.054:
            e = next((e for e in edges if band[-1] in e.verts),None)
            if not e:
                break
            edges.remove(e)
            band.append(e.other_vert(band[-1]))
            reach += e.calc_length()
    if len(band)<4:
        return
    rows = []
    for i,v in enumerate(band):
        u = i/(len(band)-1)
        w = sin(u*3.14159)
        h = (.006+.008*w)*(.65+.4*sin(11*u))
        root = v.co-out*.001
        curve = root+along*(.006+.008*w)-out*h
        end = curve+along*(.004+.013*w+.004*sin(17*u))-out*(.006+.006*w)
        rows.append([root,curve,end,end-out*.0025,curve-out*.003,root-out*.003])
    p.loft(rows,carbon,smooth=False)
    p.hose([r[1] for r in rows],.0016,resin,5)
    a = len(rows)//3
    b = min(len(rows),a+max(2,len(rows)//3))
    p.hose([r[2] for r in rows[a:b]],.00145,chip,5)
    for i in (a,b-1):
        for j in range(3 if i==a else 2):
            start = rows[i][2]
            bend = start+along*(.007+.005*j)-out*.009+across*(.003*j)
            tip = bend+along*(.013-.002*j)-out*(.007+.004*j)+across*(.006-.008*j)
            p.hose([start,bend,tip],.00086 if j else .0012,resin if j else chip,4)
    if clip:
        # The washer and the oblong slot stay with the folded flange,
        # while the severed stud stands at an angle on the free end.
        root = rows[len(rows)//2][0]-along*.009
        normal = (out+.36*along).normalized()
        pin = root+normal*.006
        p.turn(root,normal,[(-.006,.013),(.003,.014),(.006,.011)],resin,14)
        p.turn(pin,normal,[(0,.009),(.0018,.009),(.002,.006)],chip,14)
        p.turn(pin,normal,[(.001,.005),(.009,.005),(.012,.003)],seal,7)
    p.link(bpy.context.scene)


def _split(obj, slots, target, out, advance, length, width, severity, seed, lined=False, group='Body', return_lip=None):
    """Unzip three sides of an irregular tongue. Leave its root welded."""
    rng = Random(seed)
    if obj.data.users>1:
        obj.data = obj.data.copy()
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    out.normalize()
    along = (advance-out*advance.dot(out)).normalized()
    across = out.cross(along)
    def eligible(f):
        return f.material_index in slots and (f.calc_center_median()-target).length < length*1.35
    local = [f for f in bm.faces if eligible(f)]
    # Sparse stamped panels need additional edges only around the loaded patch.
    edges = [e for e in {e for f in local for e in f.edges} if e.calc_length()>width*.25]
    if edges:
        ordered = sorted(edges,key=lambda e:e.index)
        cuts = min(7,max(1,int(max(e.calc_length() for e in edges)/(width*.18))))
        bmesh.ops.subdivide_edges(bm,edges=ordered,cuts=cuts,use_grid_fill=True)
        local = [f for f in bm.faces if eligible(f)]
    def frame(p):
        d = p-target
        return d.dot(along)/length+.5,d.dot(across)/width,d.dot(out)
    def inside(f):
        u,v,w = frame(f.calc_center_median())
        edge = .48-.24*u+.041*sin(u*16.)+.024*sin(u*49.)
        return (-.015 < u < .97+.34*v+.058*sin(21*v)
                and abs(v-.12*u-.037*sin(u*8.))<edge and abs(w)<.098)
    wanted = {f for f in local if inside(f)}
    if not wanted:
        bm.free()
        return 0
    # One connected painted sheet only. Keep the cooler, braces and lamps intact.
    root = min(wanted,key=lambda f:(target-f.calc_center_median()).length_squared)
    selected,stack = {root},[root]
    while stack:
        for edge in stack.pop().edges:
            for face in edge.link_faces:
                if face in wanted and face not in selected:
                    selected.add(face)
                    stack.append(face)
    bm.edges.index_update()
    boundary = sorted({e for f in selected for e in f.edges if
                       any(adj not in selected for adj in e.link_faces)},key=lambda e:e.index)
    if not boundary:
        bm.free()
        return 0
    if lined:
        # Round staircase corners before either side moves. Both edges now
        # follow the same break without the regular teeth of the source grid.
        neighbors = {}
        for e in boundary:
            for v in e.verts:
                neighbors.setdefault(v,[]).append(e.other_vert(v))
        for _ in range(2):
            moved = {v:v.co.lerp((ns[0].co+ns[1].co)*.5,.51)
                     for v,ns in neighbors.items() if len(ns)==2}
            for v,p in moved.items():
                v.co = p
    # Preserve the last strip as a hinge, even where an edge has already gone.
    def pos(e):
        return frame((e.verts[0].co+e.verts[1].co)*.5)[0]
    hinge = min(boundary,key=pos)
    start = max(.01,pos(hinge))
    sever = [e for e in boundary if pos(e)>start+.045]
    if not sever:
        bm.free()
        return 0
    mount = max(sever,key=pos)
    tang = (mount.verts[0].co+mount.verts[1].co)*.5
    bmesh.ops.split_edges(bm,edges=sever)
    bm.verts.index_update()
    bm.edges.index_update()
    verts = {v for f in selected for v in f.verts}
    rim = sorted({e for f in selected for e in f.edges if e.is_boundary and pos(e)>start+.055},
                 key=lambda e:e.index)
    broken = {v for e in rim for v in e.verts}
    anchor = (hinge.verts[0].co+hinge.verts[1].co)*.5
    axis = (across+along*.097).normalized()
    angle = -(.26+.74*severity)
    if lined:
        bm.faces.index_update()
        rest = {v:v.co.copy() for v in sorted(verts,key=lambda v:v.index)}
        angle *= .78
    for v in sorted(verts,key=lambda v:v.index):
        if any(f not in selected for f in v.link_faces):
            continue
        u,_,_ = frame(v.co)
        turn = max(0.,min(1.,(u-start)*6.))
        # A near-rigid lever with its bend confined to the first few rows.
        rot = Quaternion(axis,turn*angle)
        v.co = anchor + rot @ (v.co-anchor)
        if v in broken:
            v.co += (out*rng.uniform(-.003,.003)+along*rng.uniform(-.002,.002))*turn*(.37 if lined else 1.)
    if lined:
        bm.normal_update()
        _laminate(sorted(selected,key=lambda f:f.index),rim,rest,frame,out,along,seed,group)
        if return_lip:
            _returned_edge(rim,frame,out,along,group,return_lip=='clip')
        bm.transform(obj.matrix_world.inverted())
        bm.normal_update()
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
        return len(sever)
    mesh = obj.data
    offset = len(mesh.materials)
    for mat in _materials()[:3]:
        mesh.materials.append(mat)
    def patch(points,index):
        face = bm.faces.new(points)
        face.material_index = offset+index
    # Fracture cross section with a second skin broken into little bundles.
    lip = {v:bm.verts.new(v.co-out*.0042) for v in sorted(broken,key=lambda v:v.index)}
    for e in rim:
        a,b = e.verts
        patch([a,b,lip[b],lip[a]],2 if rng.random()<.30 else 0)
        if (b.co-a.co).length<.001:
            continue
        for j in range(rng.randint(1,3)):
            mid = a.co.lerp(b.co,rng.uniform(.11,.89))
            tangent = (b.co-a.co).normalized()
            thick = rng.uniform(.0004,.0025)
            blade = (along+across*rng.uniform(-.68,.54)+out*rng.uniform(-1.1,.18)).normalized()
            tip = mid+blade*rng.uniform(.005,.032)
            patch([bm.verts.new(mid-tangent*thick),bm.verts.new(mid+tangent*thick),
                   bm.verts.new(tip)],1 if j else 0)
    # Torn fastener tab left on the stationary skin. Its centre hole really
    # passes through both faces. One leg kinks up and clears the torn rim.
    if (tang-anchor).length>.074 and seed!=119:
        bend = (out*.49-along*.87).normalized()
        centre = tang+bend*.037-out*.003
        rings = []
        for r,lift in ((.005,-.003),(.016,-.003),(.016,0.),(.005,0.)):
            ring = []
            for i in range(16):
                angle = tau*i/16
                v,w = cos(angle),sin(angle)
                edge = r/max(abs(v),abs(w))**.45 if r>.01 else r
                ring.append(bm.verts.new(centre+out*lift+(bend*v+across*w)*edge))
            rings.append(ring)
        for row in range(4):
            r,s = rings[row],rings[(row+1)%4]
            for i in range(16):
                j = (i+1)%16
                patch([r[i],r[j],s[j],s[i]],2 if row==3 else 0)
        for i in (6,7,8,9):
            a,b = rings[2][i:i+2]
            patch([a,b,bm.verts.new(b.co-bend*.031-out*.005),
                   bm.verts.new(a.co-bend*.031-out*.005)],0)
        # A few de-bonded strands bridge short gaps next to the retained root.
        for e in rim[::max(1,len(rim)//14)]:
            p = (e.verts[0].co+e.verts[1].co)*.5
            q = anchor+Quaternion(axis,-angle) @ (p-anchor)
            if .016<(p-q).length<.078:
                w = across*rng.uniform(.00046,.0017)
                patch([bm.verts.new(p-w),bm.verts.new(p+w),bm.verts.new(q+w*.3),bm.verts.new(q-w*.3)],0)
    count = len(sever)
    bm.transform(obj.matrix_world.inverted())
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return count


def _rub(scene,objects,target,out,axis,length,width,group,seed,chips=False,glance=False):
    """Dab sheared contact streaks only on actual, exposed painted surfaces."""
    points,polys = [],[]
    for obj,slots in objects:
        offset = len(points)
        points.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
        polys.extend([offset+i for i in p.vertices] for p in obj.data.polygons if p.material_index in slots)
    if not polys:
        return 0
    tree = BVHTree.FromPolygons(points,polys)
    verts,faces,indices = [],[],[]
    # Keep the fracture jig repeatable. Only secondary deposits vary by
    # vehicle and struck side. A broken streak follows one grazing contact.
    variant = scene.get('race_transfer_seed',0)
    rng = Random(seed+variant)
    out.normalize()
    axis = (axis-out*axis.dot(out)).normalized()
    across = out.cross(axis)
    rake = rng.uniform(-.13,.08) if variant else 0.
    lanes = (23 if chips else 26) if variant else (31 if chips else 40)
    for lane in range(lanes):
        base = rng.uniform(-.51,.51)*width
        size = width*rng.uniform(.015,.092) * (.36 if lane>=15 else 1.)
        x0 = rng.uniform(-.55,-.16)
        span = rng.uniform(.35,.99)
        slope = rng.uniform(-.08,.06)
        if variant:
            slope = .55*slope+rake
            span *= rng.uniform(.44,1.08)
            gap = rng.uniform(.12,.78)
            missing = rng.uniform(.02,.17) if lane%3 else 0.
            chip = rng.uniform(.2,.8) if lane < 9 and rng.random() < .58 else -1.
        prev = None
        index = 0 if lane<12 or rng.random()>.39 else 1
        if glance:
            # A broad dull deposit at first contact breaks into thin dark
            # arcs where the rubber skips across the painted leading edge.
            index = 1 if lane < 5 or lane%3 == 0 else 0
            size *= .81 if lane < 5 else .32
            if lane < 5:
                base *= .45
                span *= .78
        for i in range(48):
            t = i/47
            x = x0+span*t
            y = base+length*(slope*x+.2*x*x)+rng.uniform(-.32,.32)*size
            p = target+axis*(x*length)+across*y
            hit = tree.ray_cast(p+out*.30,-out,.60)[0]
            skip = .10 if glance else .032 if lane<18 else .17
            if hit is None or (variant and abs(t-gap)<missing) or rng.random() < skip:
                prev = None
                continue
            hit += out*(.0017+.000037*lane)
            d = across*(size*rng.uniform(.39,1.)*sin(t*3.14)**.54+.00005)
            if prev is not None and (hit-prev).length<length*.05:
                k = len(verts)
                verts.extend((prev-edge,prev+edge,hit+d,hit-d))
                faces.append((k,k+3,k+2,k+1) if chips else (k,k+1,k+2,k+3))
                indices.append(index)
                # Primer catches the high side of a few tyre tracks. Reuse
                # their ray hits so a chip cannot bridge a missing panel.
                if chips and (abs(t-chip)<.065 if variant else lane<11 and (i+lane*7)%27 in range(5,12)):
                    k = len(verts)
                    a = prev+out*.00155+edge*.81
                    b = hit+out*.00155+d*.81
                    thin = across*(.00068+.00055*sin(11*lane+5*i))*(.48 if variant else 1.)
                    verts.extend((a-thin,b-thin,b+thin,a+thin))
                    faces.append((k,k+1,k+2,k+3))
                    indices.append(2)
            prev,edge = hit,d
    if faces:
        mesh = bpy.data.meshes.new('Scrubbed tyre rubber')
        mesh.from_pydata(verts,[],faces)
        for mat in _materials()[3:]:
            mesh.materials.append(mat)
        if chips:
            mesh.materials.append(_materials()[2])
        mesh.polygons.foreach_set('material_index',indices)
        mesh.update()
        ob = bpy.data.objects.new(mesh.name,mesh)
        ob['race_part'] = group
        ob.visible_shadow = False
        scene.collection.objects.link(ob)
    return len(faces)


def tear(scene,model,amount,separated,pivots=None,offroad=False):
    if amount<.16:
        return
    bpy.context.view_layer.update()
    cuts = streaks = 0
    salts = {'GT':417,'Clio':1031,'M2':1553,'Apex':2027}
    if model in salts:
        scene['race_transfer_seed'] = salts[model]+(271 if scene.get('race_right_impact') else 0)
    if model=='GT':
        def part(prefix):
            return [(o,{0}) for o in scene.objects if o.type=='MESH' and o.name.startswith(prefix)
                    and o.location.y<=0 and min(c[1] for c in o.bound_box)<-.1 and max(c[0] for c in o.bound_box)>1.65]
        crown, = part('GT | Crown')
        x,y = (1.84,-.275) if separated else (1.881,-.397)
        target = Vector((x,y,.547))
        skin = min(crown[0].data.vertices,key=lambda v:(v.co-target).length_squared).co.copy()
        cuts += _split(*crown,skin,Vector((.21,0,1)),Vector((1,-.38,0)),.256,.183,amount,92,lined=True,return_lip='ply')
        if not separated:
            cheek, = part('Curved cheek')
            cuts += _split(*cheek,Vector((2.145,-.803,.228)),Vector((1,-.54,0)),
                           Vector((0,-1,.37)),.248,.123,amount,119,lined=True,group='CornerL',return_lip='clip')
        flank = part('GT | Sculpted flank') + part('GT | Rolled fenders')
        if separated:
            # Lift a small tongue of the surviving return into the air
            # at the sill, following the sheared rear arch fixing.
            cuts += _split(*flank[0],Vector((.923,-.978,.257)),Vector((.07,-1,.16)),
                           Vector((.791,-.1,.344)),.173,.094,amount,73,lined=True)
            streaks += _rub(scene,flank,Vector((.908,-.975,.255)),Vector((.08,-1,.13)),
                            Vector((1,-.15,.42)),.33,.102,'Body',142,chips=True)
        # A failed arch latch leaves a narrow strip clear of the wheel.
        if not separated:
            cuts += _split(*flank[0],Vector((1.916,-1.018,.407)),Vector((.12,-1,.05)),
                           Vector((1,0,.33)),.238,.124,amount,61,lined=True)
        streaks += _rub(scene,flank,Vector((1.824,-1.,.452)),Vector((.13,-1,.09)),
                        Vector((1,0,-.23)),.47,.157,'Body',81,chips=True)
        streaks += _rub(scene,part('GT | Rolled fenders'),Vector((1.57,-.926,.728)),
                        Vector((0,-.51,1)),Vector((1,.1,-.1)),.45,.084,'Body',47,chips=True)
        if not separated:
            streaks += _rub(scene,[cheek],Vector((2.17,-.804,.231)),Vector((1,-.63,0)),
                            Vector((1,1,.28)),.451,.114,'CornerL',7,chips=True)
    elif model in ('Vela','Montier','Aster'):
        formula = run_path(str(Path(__file__).with_name('race_formula.py')))
        cuts,streaks = formula['damage'](scene,model,separated,_split,_rub,_materials())
    elif offroad:
        monsters = run_path(str(Path(__file__).with_name('race_monster_impact.py')))
        cuts,streaks = monsters['damage'](scene,model,amount,separated,_split,_rub,_materials())
    elif model in ('Ironvale','Kessel','Boreal'):
        trucks = run_path(str(Path(__file__).with_name('race_truck_impact.py')))
        streaks = trucks['damage'](scene,model,separated,_rub,_materials())
    elif model=='FunCup':
        cup = run_path(str(Path(__file__).with_name('race_funcup.py')))
        cuts,streaks = cup['damage_skin'](scene,amount,separated,_split,_rub,_materials())
    else:
        group = 'Body' if separated else 'CornerL'
        skins = []
        for obj in scene.objects:
            if obj.type!='MESH' or obj.get('race_part')!=group:
                continue
            slots = {i for i,mat in enumerate(obj.data.materials)
                     if mat and mat.name in ('Body paint','Team accents','Porcelain white','Gunmetal')}
            if slots:
                skins.append((obj,slots))
        if not skins:
            return
        guess = Vector(pivots['LampL'])
        if separated:
            guess.y *= .55
            guess.x -= .24
            guess.z += .14
        else:
            guess = guess.lerp(Vector(pivots[group]),.42)
        out = Vector((.74,-.55,.61)).normalized()
        best = None
        for obj,slots in skins:
            for poly in obj.data.polygons:
                if poly.material_index not in slots or poly.area<.000015:
                    continue
                centre = obj.matrix_world @ poly.center
                normal = obj.matrix_world.to_3x3() @ poly.normal
                strength = abs(normal.dot(out))
                score = (centre-guess).length-.11*strength
                if best is None or score<best[0]:
                    best = score,obj,slots,centre,normal if normal.dot(out)>0 else -normal
        if best is None:
            return
        _,obj,slots,centre,normal = best
        direction = Vector((.82,-.6,.15))
        if abs(direction.dot(normal))>.85:
            direction = Vector((.1,-.94,.37))
        scale = 1.18
        cuts = _split(obj,slots,centre,normal,direction,.20*scale,.12*scale,amount,83,
                      lined=True,group=group)
        # Sweep laterally across the bonnet. Projecting the punch vector
        # nearly along the casting ray made a vertical comb on the nose.
        glancing = {'Apex':(.27,.98,.11),'Clio':(.49,.81,-.12),'M2':(.39,.89,.23)}
        sweep = Vector(glancing[model]) if model in glancing else direction
        streaks = _rub(scene,skins,centre,out,sweep,.43*scale,.087*scale,group,38,
                       chips=True,glance=model in glancing)
        if separated:
            rig = run_path(str(Path(__file__).with_name('race_upright.py')))
            rig['broken_mount'](scene,model,pivots['LampL'])
        elif model in ('M2','Volante','Mirage'):
            # Relax the damaged return around the swept shoulder, including
            # the laminate underneath. The healthy arch is never touched.
            x,_,r = pivots['WheelFL']
            for patch in scene.objects:
                if patch.get('race_part')!='CornerL':
                    continue
                for vert in patch.data.vertices:
                    v = vert.co
                    if v.x>x+.105 and v.y<-.47:
                        limit = x+max(0.,(r+.061)**2-(v.z-r)**2)**.5
                        v.x = max(v.x,limit+.063*(v.x-limit))
                patch.data.update()
    if separated and model in ('Clio','M2','Apex','Firewatch'):
        bay = run_path(str(Path(__file__).with_name('race_bay.py')))
        bay['build'](scene,model,pivots)
    print('RACE_TEAR',model,amount,'split_edges',cuts,'rubber_dabs',streaks,flush=True)

"""Illustrate a measured C++ zone state on a GT copy, in metres.

Folds, launch velocities and rest poses are art direction. Flight samples
use rigid transforms and gravity up to the first ground contact.
"""
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Euler
from random import Random


def _break_line(y,z):
    # Low-frequency fracture follows the fibre direction around the return.
    return (np.maximum(1.885+.56*(y+1),2.26+1.6*(y+.22))
            + .013*np.sin(26*y+31*z)+.005*np.sin(48*y-51*z))


def _tear(mesh, original, primer, film, skin):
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
        edge = _break_line(y,z) + rng.uniform(-.002,.002)
        if x > edge and y < -.138 + .23*(.21-z):
            removed.append(face)
    rim = {e for f in removed for e in f.edges if not e.is_boundary}
    bmesh.ops.delete(bm,geom=removed,context='FACES')
    if removed and not film:
        mesh.materials.append(primer)
        edge_verts = set()
        for e in rim:
            if e.is_valid and e.is_boundary:
                edge_verts.update(e.verts)
        if skin:
            connected = {v:[e.other_vert(v) for e in v.link_edges
                            if e in rim and e.is_boundary] for v in edge_verts}
            for _ in range(2):
                adjust = {v:v.co.lerp((a[0].co+a[1].co)*.5,.57)
                          for v,a in connected.items() if len(a)==2}
                for v,p in adjust.items():
                    v.co = p
        for v in sorted(edge_verts,key=lambda p:p.index):
            v.co.z += rng.uniform(-.002,.002)
        # A laminated return stays attached to the loaded edge in short
        # sections. Join adjacent torn faces across two bending folds.
        if skin:
            mesh.materials.append(bpy.data.materials['Impact scuff | Fractured primer'])
        lip = {}
        def ply(v):
            if v not in lip:
                x,y,z = v.co
                lift = max(0.,1.-abs(y+.725)/.096,.85-abs(y+.39)/.094)
                length = .005+.056*lift**2*(1.+.13*np.sin(87*y+33*z))
                root = v.co+Vector((.44,-.095,-.31))*length
                end = root+Vector((-.093,.12,-.64))*length
                lip[v] = bm.verts.new(root),bm.verts.new(end)
            return lip[v]
        # A thin dark backing with flecks of primer at the fractured edge.
        for e in sorted((e for e in rim if e.is_valid and e.is_boundary),key=lambda p:p.index):
            a,b = e.verts
            if skin:
                c,d = ply(a)
                g,h = ply(b)
                shoulder = bm.faces.new([a,b,g,c])
                shoulder.material_index = len(mesh.materials)-(1 if rng.random()<.54 else 2)
                strip = bm.faces.new([c,g,h,d])
                strip.material_index = len(mesh.materials)-2
                # Several plies unzip just behind the loaded shoulder.
                # Only continue the pale resin lip near the two stress
                # peaks. The dark backing still shows through elsewhere.
                def loose(v):
                    y = v.co.y
                    lift = max(0.,1.-abs(y+.735)/.057,.81-abs(y+.406)/.076)
                    return (.012+.021*lift)*lift
                if max(loose(a),loose(b))>.002:
                    def tongue(v):
                        lift = loose(v)
                        q = v.co+Vector((.003,.002,-.002))
                        u = q+Vector((.71,-.25,-.53))*(.005+lift)
                        t = u+Vector((.54,-.27,-1.34+.3*np.sin(187*v.co.y)))*(.001+lift)
                        return tuple(bm.verts.new(p) for p in (q,u,t))
                    e0,e1,e2 = tongue(a)
                    f0,f1,f2 = tongue(b)
                    bm.faces.new([e0,f0,f1,e1]).material_index = len(mesh.materials)-1
                    bm.faces.new([e1,f1,f2,e2]).material_index = len(mesh.materials)-2
            else:
                thickness = Vector((-.003,.001,-.003))
                f = bm.faces.new([a,b,bm.verts.new(b.co+thickness),bm.verts.new(a.co+thickness)])
                f.material_index = len(mesh.materials)-1
            if rng.random()<.86:
                continue
            # Sparse bundles pulled along the tear rather than a row of teeth.
            p = a.co.lerp(b.co,rng.uniform(.17,.95))
            axis = (a.co-b.co).normalized()*rng.uniform(.0006,.0019)
            pull = Vector((-.012,rng.uniform(-.011,.008),-rng.uniform(.006,.032)))
            last = (bm.verts.new(p+axis),bm.verts.new(p-axis))
            for t in (.53,1.):
                q = p+pull*t+Vector((.004,0.,.002))*(t-t*t)*4.
                w = axis*(1.-.91*t)
                pair = bm.verts.new(q+w),bm.verts.new(q-w)
                f = bm.faces.new([*last,pair[1],pair[0]])
                f.material_index = len(mesh.materials)-1
                last = pair
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def _duct(name, runs):
    """Loft connected folded strips in metres, with a slot for each finish."""
    points,polys,indices = [],[],[]
    mesh = bpy.data.meshes.new(name)
    for mat,rows in runs:
        if mat.name not in mesh.materials:
            mesh.materials.append(mat)
        slot = mesh.materials.find(mat.name)
        n = len(rows[0])
        first = len(points)
        for i,row in enumerate(rows):
            points.extend(row)
            if not i:
                continue
            for j in range(n-1):
                k = first+(i-1)*n+j
                polys.append((k,k+1,k+n+1,k+n))
                indices.append(slot)
    mesh.from_pydata(points,[],polys)
    mesh.polygons.foreach_set('material_index',indices)
    mesh.update()
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.scene.collection.objects.link(obj)


def _retainer(seat, free, primer):
    """The bumper drops off its upper clips. Expose the return and retainers."""
    steel = bpy.data.materials['GT | Smoked graphite']
    metal = bpy.data.materials['GT | Satin machined edge']
    def profile(ids,section):
        return [[seat[i]+(free[i]-seat[i])*t-Vector((d,0.,0.))
                 for t,d in section] for i in ids]
    span = range(len(seat))
    runs = [(steel,profile(span,[(0.,.002),(.09,.022),(.28,.023),(.83,.053),(1.,.026)])),
            (primer,profile(span,[(.20,.021),(.23,.015),(.29,.016),(.34,.025)]))]
    for i in (3,13,31,37):
        runs.append((metal,profile((i-1,i,i+1),[(.05,.017),(.24,.010),(.39,.012),(.57,.027)])))
    _duct('GT | Broken retainer',runs)


def _cooler(metal,steel,rubber,primer):
    """A raked cooling cassette, bent fin pack and torn shutter-side flange."""
    def core(u,v,d=0.):
        buckle = max(0.,1.-abs(u-.18*v-.19)*6.5)
        return (1.951+.129*u-.063*v-.041*buckle+d,
                -.736+.454*u+.015*v, .262+.165*v-.041*u+.016*buckle)
    def band(profile):
        return [[core(i/34.,v,d) for v,d in profile] for i in range(35)]
    def rail(profile):
        return [[core(u,j/9.,d) for u,d in profile] for j in range(10)]
    # Follow the same buckle on both sides of the fine cooling tubes.
    # A coarse rear plate would bridge the fold and poke through the core.
    runs = [(rubber,band([(j/17.,-.021) for j in range(18)])),
            (steel,band([(1.,-.024),(1.05,-.093),(1.27,-.112),(1.29,-.142)]))]
    for i in range(62):
        u = (i+.5)/62
        runs.append((steel,rail([(u-.003,-.012),(u,.003),(u+.004,-.003)])))
    for i in range(17):
        v = (i+.5)/17
        runs.append((metal,band([(v-.009,-.007),(v-.007,.003),(v+.005,.004),(v+.012,-.005)])))
    for v,sign in ((0.,-1.),(1.,1.)):
        runs.append((steel,band([(v,-.066),(v,.009),(v+sign*.058,.012),(v+sign*.073,-.055)])))
        runs.append((metal,band([(v,.006),(v,.011),(v+sign*.013,.012)])))
    for u,sign in ((0.,-1.),(1.,1.)):
        runs.append((steel,rail([(u,-.055),(u,.013),(u+.034*sign,.012),(u+.049*sign,-.053)])))
    # Folded upper retainers follow the header instead of piercing the fins.
    for u in (.13,.7,.87):
        runs.append((primer,[[core(u+b,v,d) for v,d in
                  ((1.046,-.034),(1.084,-.016),(1.084,.012),(1.04,.017),(.94,.014))]
                  for b in (-.023,0.,.023)]))
    # Fold the edge of the remaining duct back over the header tank.
    shield = []
    for i in range(18):
        t = i/17
        kink = max(0.,1.-abs(t-.27)*6.)
        edge = Vector(core(0.,t,-.029))
        shield.append([edge+Vector((d+.017*kink,b,z+.019*kink))
                       for d,b,z in ((0.,0.,0.),(.043,-.043,.005),(.029,-.076,.009),
                                     (.008,-.089,.012),(.006,-.086,.014))])
    runs.append((primer,shield))
    _duct('GT | Torn cooling cassette',runs)


# The intake blackout and tray are broad plates. Their original triangles
# touch the centre plane and would otherwise lock the whole damaged side.
_FOLDS = (.054,.139,.187,.213,.267,.336,.374,.405,.453,.517,.564,.637,.714)


def _collapse(points,screen):
    """Fold in car space without moving a single point on the cut plane."""
    x,y,z = points.T.copy()
    d = -y
    if screen:
        t = np.clip((d-.055)/.24,0.,1.)
        kick = np.maximum(0.,1.-abs(d-.228+.34*(z-.21))/.069)
        points[:,0] -= t*(.192+.041*kick+.126*(d-.24))
        points[:,1] += t*(.088+.021*kick+.022*np.sin(56*z))
        points[:,2] += t*(.113*(.2-z)+.046*kick)
    else:
        t = np.clip((d-.088)/.64,0.,1.)*np.clip((x-1.764)/.413,0.,1.)
        def ridge(a,w):
            return np.maximum(0.,1.-abs(d-a)/w)
        points[:,0] -= t*(.205+.176*ridge(.405,.13)-.128*ridge(.564,.112)+.153*ridge(.714,.10))
        points[:,1] += t*(.059+.09*ridge(.453,.074))
        points[:,2] += t*(.027+.102*ridge(.405,.107)-.004*ridge(.564,.087)+.122*ridge(.714,.063))


def fold_plates(faces,screen,right,halves):
    """Add narrow fold stations after the assembly's exact seam has been restored.
    Input contains interleaved positions and normals in the glTF frame."""
    xyz = faces[:,:,:3]
    active = (xyz[:,:,0].max(axis=1)>1.77)&(xyz[:,:,1].min(axis=1)<.34)
    if not active.any():
        return faces
    outer = faces[active].copy()
    sign = -1 if right else 1
    outer[:,:,2] *= sign
    strips = []
    for distance in _FOLDS:
        outer[:,:,2] += distance
        outer,inner = halves(outer,2)
        inner[:,:,2] -= distance
        strips.append(inner)
        if screen and distance>=.336:
            break
        outer[:,:,2] -= distance
        if not len(outer):
            break
    if not screen:
        strips.append(outer)
    panel = np.concatenate(strips)
    panel[:,:,2] *= sign
    # Normals follow the metal through a fold. The centre edge keeps the
    # smooth split normals of the intact mesh, including its original bevel.
    pos = panel[:,:,:3]
    p = pos.reshape(-1,3)[:,[0,2,1]]
    p[:,1] *= sign
    _collapse(p,screen)
    p[:,1] *= sign
    pos[:] = p[:,[0,2,1]].reshape(-1,3,3)
    a,b,c = pos.astype(np.float64).transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    lengths = np.linalg.norm(cross,axis=1)
    n = cross / np.maximum(lengths[:,None],1.e-12)
    panel[:,:,3:] = np.where((abs(pos[:,:,2])>.053)[:,:,None],n[:,None,:],panel[:,:,3:])
    return np.concatenate([faces[~active],panel[lengths>1.e-12]])


def _fold_review_plate(mesh,screen):
    """The standalone Blender inspection uses the same stations in Z-up."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for d in _FOLDS:
        bmesh.ops.bisect_plane(bm,geom=[*bm.verts,*bm.edges,*bm.faces],
            plane_co=(0.,-d,0.),plane_no=(0.,-1.,0.),dist=.000001)
        if screen and d>=.336:
            bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.co.y<-.33601],context='VERTS')
            break
    pts = np.array([v.co for v in bm.verts])
    _collapse(pts,screen)
    for v,p in zip(bm.verts,pts):
        v.co = p
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def _screen(mesh,world,amount,separated):
    """Fold the real mesh cells in rows, stripping individual walls at the break."""
    x,y,z = world.T.copy()
    damage = np.clip((-y-.025)/.167,0.,1.)*amount
    bend = np.maximum(0.,1.-abs(y+.142+.36*(z-.2))/.077)
    twist = np.maximum(0.,1.-abs(y+.245-.18*(z-.2))/.081)
    peel = np.clip((-y-.165)/.126,0.,1.)
    # One low strip curls forward where the side clips release. The upper
    # cells bunch inwards under the folded lip of the bonnet.
    curl = np.clip((.275-z)/.093,0.,1.)*peel
    world[:,0] -= damage*(.041+.089*bend+.068*twist+.137*(-y-.198)-.117*curl)
    world[:,1] += damage*(.008+.039*bend-.027*twist)
    world[:,2] += damage*(.034*bend-.011*twist+(.196-z)*(.48*bend+.28*twist)+.014*curl)
    mesh.materials.append(bpy.data.materials['GT | Fractured primer'])
    mesh.materials.append(bpy.data.materials['GT | Flush window seal'])
    rng = Random(727)
    removed = []
    # Each hex carries six face webs and six throat walls. Damaged walls
    # catch soot, rubber and occasional pale substrate on their torn faces.
    for i,face in enumerate(mesh.polygons):
        j = i//12*18
        yz = y[j:j+6].mean()
        if yz>-.025:
            continue
        h = z[j]
        edge = .29+.04*np.sin(47*h)+.025*np.sin(82*h)+.075*np.exp(-((h-.164)/.074)**2)
        if separated and (-yz>edge+.021 or (-yz>edge-.025 and rng.random()<.48)):
            removed.append(i)
        elif -yz>.057 and rng.random()<.38+min(.41,-yz*1.6):
            face.material_index = 1 if (i%2==0 and rng.random()<.44) else 2
    return removed


def _screen_frame(primer):
    """Lower return, sheared clips and detached stays on the loaded side."""
    steel = bpy.data.materials['GT | Smoked graphite']
    rubber = bpy.data.materials['GT | Flush window seal']
    rubbed = bpy.data.materials['Impact scuff | Fractured primer']
    runs = []
    # Dark duct behind the remaining cell wall. Its opening follows the
    # folded support rather than presenting a square end to the camera.
    path = [(2.321,-.074,.103),(2.292,-.116,.104),(2.217,-.18,.128),
            (2.208,-.201,.131),(2.206,-.249,.137),(2.166,-.292,.157),
            (2.053,-.367,.138),(2.026,-.422,.144),(2.048,-.464,.111),
            (2.088,-.525,.112),(2.074,-.57,.112),(2.025,-.586,.123)]
    rows = []
    for j,(x,y,z) in enumerate(path):
        tip = max(0.,(j-8)/3)
        rows.append([Vector((x+d-tip*h*.48,y+b,z+h+d*.46*tip)) for d,b,h in
                     ((-.084,0,.017),(-.012,0,.009),(.012,0,.005),(.015,0,-.007),
                      (.009,0,-.012),(-.049,0,-.01))])
    runs.append((steel,rows))
    runs.append((primer,[[r[2],r[3]] for r in rows[5:]]))
    runs.append((rubber,[[r[0],r[1],r[1]+Vector((-.006,.015,.026+.019*np.sin(i*.62)))]
                         for i,r in enumerate(rows[:8])]))
    # One splinter of the lower sill stays with the grille, at a different
    # angle from the tray below it. Back it with the original bonded ply.
    jag = []
    for i,r in enumerate(rows[2:10]):
        a = r[2]
        drop = .0028*i+.006*np.sin(i*1.33)
        jag.append([a+Vector((.002,.008,.003)),a+Vector((.035,.001,.005-drop)),
                    a+Vector((.036,.000,-.002-drop)),a+Vector((.012,-.001,-.002-drop))])
    runs.append((steel,jag))
    runs.append((rubbed,[[r[1],r[2]] for r in jag[2:6]]))
    # The torn ends occur at different points on the two layers.
    for i in (0,1,2,4,5):
        a,b = rows[-1][i],rows[-2][i]
        pull = (a-b)*(.13+.094*i)
        runs.append((rubbed,[[a+pull*t,a+pull*t+Vector((.003*(1.-t*.87),0,.0013))]
                             for t in (0.,.39,1.)]))
    # Tabs at surviving fixing points, with screw heads and torn upper ends.
    for k in (3,6,9):
        base = rows[k][2]
        def tab(t,u):
            return base+Vector((.004+.005*u-.016*t*t,.009*u-.009*t,.048*t-.009*t*t+.004*u*t))
        runs.append((rubbed,[[tab(t,u) for u in (-1.,-.66,.71,1.)]
                             for t in (-.17,.07,.68,.95,1.14)]))
        origin = tab(.21,0.)+Vector((.005,0.,0.))
        for mat,d0,r0,d1,r1 in ((steel,-.004,.008,.003,.008),(primer,.003,.008,.005,.004),
                                (rubber,.005,.004,.005,.0001)):
            runs.append((mat,[[origin+Vector((d,r*np.cos(a),r*np.sin(a))) for d,r in
                          ((d0,r0),(d1,r1))] for a in np.linspace(0,2*np.pi,13)]))
    _duct('GT | Sheared grille carrier',runs)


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
    beam((1.56,-.421,.245),(1.846,-.533,.26),.106,.12,steel)
    beam((1.84,-.533,.26),(1.945,-.53,.21),.118,.128,steel,.23)
    beam((1.916,-.53,.215),(2.065,-.208,.165),.09,.12,steel,.24)
    for z in (.134,.195):
        beam((1.974,-.545,z+.056),(2.11,-.228,z),.009,.008,metal,.24)
    # Folded upper lamp cradle and an exposed triangulated frame behind it.
    beam((1.48,-.493,.568),(1.78,-.56,.48),.053,.06,steel)
    beam((1.78,-.56,.48),(1.89,-.77,.35),.044,.042,primer)
    beam((1.78,-.56,.48),(1.9,-.32,.37),.037,.028,metal)
    beam((1.754,-.78,.52),(1.85,-.74,.47),.019,.028,steel)
    beam((1.85,-.74,.47),(1.91,-.595,.38),.019,.028,steel)
    beam((1.763,-.81,.49),(1.83,-.69,.374),.043,.031,metal)
    beam((1.811,-.69,.374),(1.837,-.532,.395),.039,.02,steel)
    beam((1.815,-.69,.31),(1.951,-.29,.257),.061,.16,rubber)
    _cooler(metal,steel,rubber,primer)
    _screen_frame(primer)
    for i in range(3):
        wire = bpy.data.curves.new('Torn harness','CURVE')
        wire.dimensions = '3D'
        wire.bevel_depth = .007 if i==0 else .003
        wire.bevel_resolution = 2
        spline = wire.splines.new('BEZIER')
        spline.bezier_points.add(3)
        for pt,p in zip(spline.bezier_points,[(1.756,-.807,.47),(1.87,-.845,.28+i*.032),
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


def deform_front(scene, crush_m, separated, sample=None, quadrants=None):
    if not 0 <= crush_m <= .30 or (separated and crush_m < .30):
        raise ValueError("Expected the front impact review specification")
    if crush_m == 0:
        return
    amount = crush_m / .30
    primer = bpy.data.materials.new('GT | Fractured primer')
    primer.diffuse_color = (.079,.073,.065,1)
    primer.roughness = .72
    shader = primer.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = primer.diffuse_color
    shader.inputs['Roughness'].default_value = primer.roughness
    lamps = ('GT | Fractured optic','GT | Headlamp bezel','GT | Headlight gasket','GT | Reflector channel',
             'GT | LED blade','GT | Projector ring','GT | Projector element')
    torn = ('GT | Rolled fenders','GT | Sculpted flank','GT | Front sweep','GT | Crown',
            'GT | Nose abrasion','GT | Front parting seam','Nose bridge','Hexagonal radiator screen','Inlet ceiling','Intake sill','Radiator')
    for obj in list(scene.objects):
        if obj.type != 'MESH' or not obj.data.vertices or obj.name[:3] in {'FL_', 'FR_', 'RL_', 'RR_'}:
            continue
        if separated and obj.name.startswith('GT | Rocker blade'):
            # Fold the small kick-up ahead of the door where the tyre
            # has caught it. The sill mounts and the low support stay put.
            for v in obj.data.vertices:
                x,y,z = v.co
                if x>.746 and y<-.88 and z>.086:
                    f = ((x-.746)/.25)**2 * min(1.,(z-.086)/.021)
                    v.co.x -= .047*f
                    v.co.y -= .044*f
                    v.co.z += .036*f
            obj.data.update()
        if max((obj.matrix_world @ Vector(v)).x for v in obj.bound_box) <= 1.48:
            continue
        if obj.data.users > 1:
            obj.data = obj.data.copy()
        mesh = obj.data
        if separated and obj.name in ('Radiator','GT | Venturi floor'):
            if not quadrants:
                _fold_review_plate(mesh,obj.name=='Radiator')
            continue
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
        film = obj.name.startswith(('GT | Nose abrasion','GT | Impact scuff'))
        cut = separated and (film or obj.name.startswith(torn))
        original = world.copy() if cut else None
        # Front-left impact. Keep the rear of the arch and cabin fixed.
        length = np.clip((x - 1.48) / .77, 0, 1)
        across = np.clip((.39 - y) / .86, 0, 1)
        influence = across * across * (3 - 2*across)
        # Opposed triangular folds run along separate creases on the loaded side.
        fold = 4*length*(1-length)
        def crease(axis, width):
            return np.maximum(0, 1-np.abs(axis)/width)
        ridge = crease(x-1.785+.245*y, .087)
        trough = crease(x-1.943+.203*y, .094)
        ridge2 = crease(x-2.117-.08*y, .048)
        dent = crease(y+.675+.28*(z-.25), .292)
        jam = crease(y+.268-.46*(x-2), .084)
        upper = np.clip((z - .27)/.22, 0, 1)
        work = amount * influence
        if quadrants and not obj.name.startswith(lamps):
            work *= quadrants['seam'](mesh,world)
        world[:, 0] -= work * (.30*length**1.55 + .07*length*dent - .033*fold*ridge)
        world[:, 1] -= work * (.078*fold - .055*length*dent + .03*jam*length)
        world[:, 2] += work * (upper*fold*(.029+.083*ridge-.047*trough+.036*ridge2) +
                               length*(.031-.054*dent+.034*jam) + .032*ridge2)
        if obj.name=='GT | Venturi floor':
            # Leave the bolted tunnel edge on its mounting instead of
            # sweeping it sideways into the tyre at full droop.
            blend = np.clip((1.76-x)/.145,0.,1.)
            world[:,1] += (y-world[:,1])*blend
        if separated and obj.name=='Intake sill':
            # Curl the underside up where the screen has pulled free.
            world[:,2] += .017*work*np.clip((.14-z)/.042,0.,1.)
        if cut and (film or obj.name.startswith(('GT | Sculpted flank','GT | Rolled fenders',
                                                  'GT | Crown','GT | Front sweep'))):
            # Two concentrated bends roll the last 13 cm of the exposed lip
            # outwards. Move the surface films through the same folds.
            depth = _break_line(y,z)-x
            run = np.clip(.133-depth,0.,.133)
            upper = np.clip((z-.395)*5.5,0.,1.)
            roll = work*np.clip((-y-.195)*8.,0.,1.)*(.44+.27*np.sin(23*y+14*z)+.24*upper)
            tip = np.clip(run-.070,0.,.063)
            root = run-tip
            arc = root*np.sin(.39*roll)+tip*np.sin(1.44*roll)
            world[:,0] -= root*(1.-np.cos(.39*roll))+tip*(1.-np.cos(1.44*roll))
            world[:,1] -= arc*np.cos(1.36*upper)
            world[:,2] += arc*np.sin(1.36*upper)
        if obj.name.startswith(lamps):
            # The broken rear bracket tips and buries the retained rigid lamp.
            mount = np.array([2.145754,-.69155,.494504])
            turn = np.array(Euler((-.10*amount,.175*amount,.27*amount)).to_matrix())
            world = (np.column_stack((x,y,z))-mount)@turn.T+mount+amount*np.array([-.245,-.086,.041])
        shed = []
        if obj.name.startswith('Hexagonal radiator screen'):
            cut = False
            world[:] = np.column_stack((x,y,z))
            shed = _screen(mesh,world,amount,separated)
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
                cheek = obj.name.startswith('Curved cheek')
                if cheek:
                    # gt_study.cheek ends each station at its 45th point.
                    seat = [Vector(p) for p in world[44::45]]
                world[:,2] -= .126*sag
                world[:,1] -= .142*sag
                if cheek:
                    _retainer(seat,[Vector(p) for p in world[44::45]],primer)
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
        if shed:
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bm.faces.ensure_lookup_table()
            bmesh.ops.delete(bm,geom=[bm.faces[i] for i in shed],context='FACES')
            bm.to_mesh(mesh)
            bm.free()
        mesh.update()
        if cut:
            skin = obj.name.startswith(('GT | Sculpted flank','GT | Rolled fenders','GT | Crown'))
            _tear(mesh,original,primer,film,skin)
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


def _split_lens(body):
    """The lower flange still traps a curved strip of the optical cover."""
    from math import pi, sin
    from pathlib import Path
    from runpy import run_path
    Part = run_path(str(Path(__file__).with_name('race_parts.py')))['Part']
    p = Part('GT | Fractured optic strip','LampL')
    frost = body['_gt_material']('GT | Stressed polycarbonate',(.21,.247,.257),.035,.565)
    lens = bpy.data.materials['GT | Smoked graphite']
    gasket = bpy.data.materials['GT | Flush window seal']
    def skin(t,v,h):
        y = -.482-.419*t
        spread = (.013+.111*sin(pi*t)**.56+.092*t)*(1-.91*t**24)
        x = 2.291-.263*t**1.03+(v-.50)*spread
        return Vector((x,y,body['gt_z'](x,y)+h))
    # Hard-coated face and recessed backing. The whitest edge is only
    # a couple of millimetres wide. Break the flange near the impact.
    for path in (((.19,.947,0.),(.278,.835,.001),(.36,.728,.005),
                  (.394,.641,.009),(.419,.81,.005),(.465,.738,.015),
                  (.482,.726,.018),(.548,.902,.027),(.579,.96,.04)),
                 ((.614,.899,.018),(.621,.744,.027),(.643,.758,.024),
                  (.673,.589,.036),(.681,.625,.031),(.717,.732,.017),
                  (.754,.694,.012),(.803,.777,.006),(.871,.961,0.))):
        rows = []
        for t,v,h in path:
            a = skin(t,.991,.006)
            b = skin(t,v,.018+h)
            edge = (a-b).normalized()
            rows.append([a,a.lerp(b,.35)+Vector((0,0,.005)),
                         b+.003*edge,b,b-Vector((0,0,.0036)),a-Vector((0,0,.002))])
        p.loft(rows,lens,smooth=False)
        p.hose([r[3] for r in rows],.00195,frost,6)
        for j in (2,4,5):
            a = rows[j][3]
            b = rows[j+1][3]
            c = rows[j][0]
            seam = [a,a.lerp(c,.27)+Vector((.003,.002,.003)),
                    b.lerp(c,.53)+Vector((0,.004,.004)),c.lerp(a,.15)]
            p.hose(seam,.00095,frost,5)
    # A thin sprung clip remains on the black seal, with a snapped
    # locating ear visible between the two pieces of the lens.
    seat = skin(.59,.975,.004)
    p.hose([skin(.544,.987,.005),seat,skin(.643,.988,.005)],.006,gasket)
    p.turn(seat,(.6,-.4,.69),[(-.009,.008),(.015,.009),(.018,.006)],gasket,9)
    p.hose([skin(.58,.988,.012),skin(.594,.948,.018),skin(.608,.945,.014)],.002,frost,5)
    p.link(bpy.context.scene)


def scar_nose(body, amount):
    """Project broken coating across the struck nose and chip an attached lens."""
    if amount < .10:
        return
    rng = Random(774)
    # Independent secondary wear keeps the lens fracture stream unchanged.
    wear = Random(311 if bpy.context.scene.get('race_right_impact') else 527)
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
        for i in range(17):
            y = rng.uniform(-.91,-.39) if not face else rng.uniform(-.84,-.29)
            if amount >= .70:
                y = rng.uniform(-.48,-.17)
            stop = min(-.056,y+rng.uniform(.036,.265)*(.5+amount))
            q = rng.uniform(.328,.368) if face else 2.08+(y+.60)*.40+rng.uniform(-.092,.078)
            rake = rng.uniform(-.006,.002) if face else (stop-y)*rng.uniform(.24,.54)
            width = rng.uniform(.0015,.008) * (.44+amount)
            scale = wear.uniform(.39,1.)
            shift = wear.uniform(-.027,.023)
            stop = min(-.056,y+shift+(stop-y)*scale)
            y += shift
            q += wear.uniform(-.008,.008)
            rake = rake*scale+wear.uniform(-.004,.002)
            mark((y,q),(stop,q+rake),width*wear.uniform(.38,1.14),black,.0018,face)
            if i%3==0:
                a = y+.16*(stop-y)
                b = y+.59*(stop-y)
                mark((a,q+.16*rake+.002),(b,q+.59*rake+.001),width*.17,raw,.0022,face)
            if i%6==0:
                mark((y,q+.001),(stop-.003,q+rake),width*.12,rng.choice((raw,white)),.0024,face)

    if .2 <= amount < .7:
        # Fracture the retained bezel, leaving a dark pocket behind the broken optics.
        from math import cos,sin
        paint_marks = marks
        marks = {}
        _split_lens(body)
        center = Vector((2.134,-.731))
        for i in range(9):
            angle = i*.698+rng.uniform(-.26,.26)
            p = center.copy()
            for j in range(rng.randint(2,5)):
                t = angle+rng.uniform(-.46,.46)
                end = p+Vector((cos(t),sin(t)))*rng.uniform(.012,.026)
                mark((p.y,p.x),(end.y,end.x),.0014/(1+j*.52),raw if i%2 else white,.017)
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
            mesh = bpy.data.meshes.new("Optic break")
            mesh.from_pydata(pts,[],faces)
            mesh.materials.append(material)
            obj = bpy.data.objects.new('GT | Fractured optic',mesh)
            obj['race_part'] = 'LampL'
            obj.visible_shadow = False
            bpy.context.collection.objects.link(obj)
        marks = paint_marks
    for material,(pts,faces) in marks.items():
        mesh = bpy.data.meshes.new("Abrasions")
        mesh.from_pydata(pts,[],faces)
        mesh.materials.append(material)
        obj = bpy.data.objects.new('GT | Nose abrasion',mesh)
        obj.visible_shadow = False
        bpy.context.collection.objects.link(obj)

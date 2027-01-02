"""Original endurance cockpit. Metres, nose +X, driver on the negative Y side."""


def build_gt_cabin():
    import bpy
    import bmesh
    from math import cos, sin, tau, copysign
    from mathutils import Vector

    def finish(label, color, metal, rough):
        mat = bpy.data.materials.new("Cockpit " + label)
        if not mat.node_tree:
            mat.use_nodes = True
        mat.diffuse_color = (*color, 1)
        shader = mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = (*color, 1)
        shader.inputs['Metallic'].default_value = metal
        shader.inputs['Roughness'].default_value = rough
        return mat

    cage = finish("satin ceramic", (.29, .32, .36), .56, .34)
    metal = finish("brushed alloy", (.54, .58, .62), .84, .28)
    graphite = finish("graphite", (.044, .049, .061), .55, .28)
    shell = finish("composite", (.018, .022, .032), .36, .34)
    suede = finish("microsuede", (.023, .027, .036), .02, .87)
    rubber = finish("rubber", (.008, .010, .013), .04, .69)
    belts = finish("slate webbing", (.040, .080, .115), .07, .61)
    ice = finish("ice blue", (.29, .59, .76), .22, .38)
    red = finish("safety red", (.65, .025, .009), .24, .33)
    gold = finish("brass", (.61, .31, .052), .76, .27)
    lens = finish("display", (.003, .010, .018), .25, .16)
    parts = {}

    # Accumulate closed sweeps by assembly and finish, including the small fasteners.
    def sweep(material, rows, close=False):
        verts, faces = parts.setdefault((group, material), ([], []))
        start = len(verts)
        n = len(rows[0])
        for row in rows:
            verts.extend(row)
        for i in range(len(rows) if close else len(rows)-1):
            a, b = start + i*n, start + ((i+1) % len(rows))*n
            for j in range(n):
                k = (j+1) % n
                faces.append((a+j, a+k, b+k, b+j))
        if not close:
            faces.extend((tuple(range(start+n-1, start-1, -1)), tuple(range(len(verts)-n, len(verts)))))

    def tube(material, points, radius, sides=14, closed=False):
        p = list(map(Vector, points))
        axis = (p[1]-p[0]).orthogonal().normalized()
        rings = []
        for i, point in enumerate(p):
            prev = p[i-1] if i or closed else point
            after = p[(i+1) % len(p)] if i+1 < len(p) or closed else point
            tangent = (after-prev).normalized()
            normal = tangent.cross(axis).normalized()
            axis = normal.cross(tangent).normalized()
            rings.append([point + radius*(axis*cos(j*tau/sides)+normal*sin(j*tau/sides))
                          for j in range(sides)])
        sweep(material, rings, closed)

    def oval(t, exponent):
        return (copysign(abs(cos(t))**exponent, cos(t)), copysign(abs(sin(t))**exponent, sin(t)))

    # Z, centre X, centre Y, half-depth and half-width.
    def loft(material, levels, exponent=.54, count=32):
        curve = [oval(i*tau/count, exponent) for i in range(count)]
        sweep(material, [[(x+a*dx, y+b*dy, z) for a,b in curve] for z,x,y,dx,dy in levels])

    def pad(material, x, y, z, dx, dy, dz):
        loft(material, [(z+h*dz,x,y,dx*w,dy*w) for h,w in
                        [(-1,.72),(-.83,.94),(-.5,1),(.48,1),(.86,.95),(1,.76)]], .38, 24)

    def strap(material, line, width):
        sweep(material, [[(x+d, y+b, z) for d,b in
                         [(-.002,-width),(.002,-width),(.002,width),(-.002,width)]]
                         for x,y,z in line])

    group = "GT floor and bulkheads"
    pad(shell, -.18, 0, .159, 1.095, .739, .046)
    # Clear the inner shoulder as the body rolls onto the lower verge. Keep
    # its front return against the door liners and its full central spine.
    levels = [(.17,-1,.16,.71),(.40,-1.035,.151,.724),
              (.69,-1.09,.121,.70),(.735,-1.12,.088,.657)]
    def bulkhead(x,y,z):
        taper = max(0.,min(1.,(-x-.94)/.078))
        return x,copysign(abs(y)-taper*max(0.,abs(y)-.632),y),z
    shape = [oval(i*tau/32,.54) for i in range(32)]
    sweep(shell,[[bulkhead(x+a*dx,b*dy,z) for a,b in shape] for z,x,dx,dy in levels])
    pad(suede, -1.212, 0, .713, .265, .655, .032)
    for side in (-1,1):
        loft(shell, [(.175,-.18,.71*side,.834,.03),(.38,-.16,.692*side,.81,.052),
                     (.52,-.14,.710*side,.807,.032),(.737,-.181,.717*side,.827,.025),
                     (.766,-.194,.719*side,.809,.016)])
        tube(graphite, [(-.48,side*.672,.622),(-.07,side*.672,.65),(.31,side*.67,.636)],.013)
        tube(belts, [(.13,side*.662,.631),(.07,side*.633,.555),(-.02,side*.634,.54),
                     (-.081,side*.668,.633)],.011)

    group = "GT safety cell"
    # A continuous bent main hoop, with the two diagonals offset at their crossing.
    half = [(-.632,.638,.195),(-.632,.638,.732),(-.625,.572,.945),
            (-.592,.524,1.065),(-.568,.498,1.10),(-.556,.451,1.13),(-.553,.4,1.14)]
    tube(cage, half + [(-.55,0,1.158)] + [(x,-y,z) for x,y,z in reversed(half)], .024, 20)
    tube(cage, [(-.63,-.636,.72),(-.63,.636,.72)], .019)
    for side in (-1,1):
        top = (-.56,side*.462,1.123)
        front = (.082,side*.512,1.095)
        tube(cage, [top,(-.29,side*.507,1.132),(-.032,side*.518,1.126),front,
                    (.157,side*.534,1.054),(.465,side*.630,.824),(.547,side*.649,.733),
                    (.57,side*.656,.587),(.57,side*.656,.191)], .021, 20)
        tube(cage, [top,(-1.07,side*.578,.627),(-1.15,side*.594,.302)], .021)
        tube(cage, [(-.544,side*.465,1.121),(.068,-side*.465,1.074)],.015)
        tube(cage, [(-.572,side*.458,1.11),(-.653+.023*side,0,.914),
                    (-.632,-side*.638,.642)],.021,18)
        tube(cage, [(-.63,side*.639,.713),(-.17,side*.667,.522),(.566,side*.644,.266)],.019)
        tube(cage, [(-.63,side*.637,.26),(-.17,side*.628,.49),(.568,side*.65,.706)],.019)
        tube(rubber, [(-.435,side*.488,1.127),(-.29,side*.507,1.132),(-.075,side*.517,1.127)],.028)
        for x in (-.632,.57):
            pad(graphite,x,.638*side,.206,.061,.05,.009)
            for d in (-1,1):
                tube(metal,[(x+d*.041,.638*side,.21),(x+d*.041,.638*side,.221)],.008,6)
    tube(cage, [(.08,-.512,1.095),(.118,0,1.118),(.08,.512,1.095)], .019)
    tube(graphite, [(-.669,-.035,.927),(-.635,.035,.9)],.032)

    for side in (-1,1):
        group = "GT driver seat" if side < 0 else "GT passenger seat"
        cy = side*.343
        dz = 0 if side < 0 else -.055
        # Deep shell, raised thigh rolls, lumbar pad, shoulder wings and head surround.
        for sy in (-1,1):
            tube(graphite,[(-.46,cy+.128*sy,.225),(.143,cy+.128*sy,.225)],.017)
        sink = .045 if side < 0 else 0.
        pad(shell,-.139,cy,.274-sink,.27,.198,.047)
        pad(suede,-.119,cy,.315-sink,.243,.158,.037)
        loft(shell, [(z+dz*(z-.25)/.8,x,cy,dx,w) for z,x,dx,w in [
            (.25,-.345,.061,.182),(.39,-.325,.085,.202),(.57,-.363,.062,.197),
            (.714,-.395,.064,.209),(.798,-.41,.064,.239),(.843,-.423,.055,.229),
            (.902,-.447,.05,.183),(.998,-.465,.045,.155),(1.044,-.466,.035,.133),
            (1.061,-.469,.022,.097)]])
        loft(suede,[(z+dz*(z-.25)/.8,x,cy,dx,w) for z,x,dx,w in [
            (.34,-.277,.027,.125),(.472,-.283,.049,.153),(.613,-.32,.037,.141),
            (.721,-.339,.038,.16),(.815,-.364,.035,.185),(.91,-.399,.025,.123),
            (.985,-.419,.026,.13),(1.037,-.429,.019,.106)]])
        for sign in (-1,1):
            loft(suede,[(.275,-.136,cy+sign*.17,.239,.023),(.337,-.101,cy+sign*.176,.217,.032),
                        (.416,-.131,cy+sign*.171,.166,.027),(.478,-.221,cy+sign*.162,.075,.025),
                        (.57,-.269,cy+sign*.161,.066,.029),(.69,-.299,cy+sign*.179,.067,.033),
                        (.782+dz,-.324,cy+sign*.20,.09,.04),(.834+dz,-.36,cy+sign*.209,.056,.026)])
            loft(suede,[(z+dz,x,cy+sign*y,dx,dy) for z,x,y,dx,dy in [
                (.845,-.401,.165,.053,.021),(.896,-.358,.161,.102,.027),
                (.972,-.343,.157,.128,.03),(1.01,-.354,.149,.113,.029),
                (1.044,-.422,.129,.054,.018)]])
            # Shoulder-slot trim follows the rake of the backrest. The dark
            # recess sits just behind the rolled lip and the belt exits low.
            slot = []
            for j in range(32):
                u,v = oval(j*tau/32,.45)
                if side < 0:
                    slot.append((-.307-.016*v,cy+sign*.09+u*.036,.796+.048*v))
                else:
                    slot.append((-.307-.016*v,cy+sign*(.063-.008*v)+u*.023,.856+.048*v+dz*.74))
            sweep(rubber, [[(x-depth,y,z) for x,y,z in slot] for depth in (.068,.004)])
            tube(metal,slot,.0055,10,True)
            if side < 0:
                continue
            line=[(-.615,cy+sign*.08,.721),(-.445,cy+sign*.064,.827+dz*.74),
                  (-.291,cy+sign*.064,.82+dz*.74),(-.282,cy+sign*.092,.652),
                  (-.223,cy+sign*.102,.515),(-.15,cy+sign*.034,.398),(-.11,cy,.364)]
            strap(belts,line,.019)
            for edge in (-1,1):
                tube(graphite,[(x+.002,y+.018*edge,z) for x,y,z in line],.0014,6)
            pad(metal,-.258,cy+sign*.095,.605,.006,.026,.023)
            pad(belts,-.251,cy+sign*.095,.605,.004,.019,.016)
            tube(graphite,[(-.226,cy+sign*.162,.352),(-.112,cy,.363)],.014)
        if side < 0:
            continue
        tube(metal,[(-.123,cy,.37),(-.092,cy,.386)],.033,24)
        tube(red,[(-.10,cy,.381),(-.083,cy,.39)],.024,24)

    group = "GT dashboard"
    loft(shell,[(.18,.714,0,.104,.638),(.48,.654,0,.134,.681),(.602,.553,0,.181,.696),
                (.662,.536,0,.219,.692),(.694,.57,0,.235,.661),(.705,.598,0,.199,.625)],.33)
    loft(suede,[(.673,.547,0,.219,.687),(.702,.546,0,.251,.681),
                (.73,.563,0,.233,.644),(.742,.619,0,.132,.53)],.4)
    # Recessed smoked binnacle. No static instrument values or warning lights.
    cy = -.343
    def panel(u, v, depth=0.):
        return (.249+.385*v+depth, cy+u, .744+v-.385*depth)

    def bezel(mat, levels):
        perimeter = [oval(j*tau/32,.31) for j in range(32)]
        sweep(mat, [[panel(u*w,v*h,d) for u,v in perimeter] for w,h,d in levels])

    bezel(graphite,[(.165,.052,.095),(.168,.057,.007),(.167,.055,.001),(.161,.052,0)])
    bezel(rubber,[(.148,.044,.002),(.149,.044,-.002),(.145,.042,-.005)])
    bezel(lens,[(.138,.039,-.004),(.136,.038,-.006)])

    # Rolled edge, stitched return and tapered cowl with its base buried in the dash.
    profile = [(-.185,-.053),(-.183,.025),(-.179,.053),(-.17,.064),
               (-.157,.068),(-.121,.069),(0.,.07)]
    profile += [(-u,v) for u,v in profile[-2::-1]]
    def arch(x, width, z, scale):
        return [(x,cy+u*width,z+v*scale) for u,v in profile]
    sections = [(.231,1.,.741,1.),(.235,1.005,.741,1.045),
                (.276,1.,.74,1.03),(.394,.94,.732,.92),(.49,.81,.72,.72),(.56,.75,.7,.49)]
    # Separate outer and inner returns keep the non-convex opening clear.
    sweep(suede, [arch(x,w,z,s)+list(reversed(arch(x,w-.054,z-.003,s-.105)))
                  for x,w,z,s in sections])
    tube(shell,arch(.231,.984,.740,.997),.0042,8)
    tube(rubber,arch(.259,1.001,.740,1.039),.0014,6)
    for side in (-1,1):
        for j in range(19):
            u = .001+.0081*j
            z = .81295-.00103*(min(u/.121,1.)+max(0.,(u-.121)/.036))
            tube(cage,[(.265,cy+side*u,z),(.265,cy+side*(u+.0056),z)],.00079,4)
        for v in (-.03,.03):
            u = side*.157
            tube(metal,[panel(u,v,.001),panel(u,v,-.003)],.0056,12)
            tube(rubber,[panel(u,v,-.003),panel(u,v,-.0036)],.0028,6)

    # A pair of shallow angled outlets across the shoulder of the instrument panel.
    for sign in (-1,1):
        def duct(u, v, offset):
            return (.310+.802*v-.597*offset,cy+.237*sign+u,.746+.597*v+.802*offset)
        def ring(mat, radii, closed=False):
            sweep(mat,[[duct(r*cos(j*tau/24),r*sin(j*tau/24),h) for j in range(24)] for r,h in radii],closed)
        ring(shell,[(.048,-.089),(.044,.002),(.041,.007),(.035,.007),(.034,-.010)],True)
        ring(graphite,[(.041,.006),(.040,.009),(.036,.009),(.035,.006)],True)
        ring(rubber,[(.035,-.014),(.035,.002)])
        for j in range(-2,3):
            v = .011*j
            w = (.034**2-v*v)**.5
            sweep(graphite, [[duct(u,v+a,b)
                             for a,b in [(-.003,.001),(.001,.007),(.003,.007),(-.001,.001)]]
                             for u in (-w,w)])
    for y in (-.574,.228,.538):
        for mat,x,r in ((graphite,.352,.051),(metal,.34,.047),(rubber,.33,.041)):
            tube(mat,[(x,y,.631),(x+.042,y,.631)],r,28)
        for j in range(-2,3):
            w = (.04**2-(.012*j)**2)**.5
            tube(graphite,[(.328,y-w,.631+j*.012),(.328,y+w,.631+j*.012)],.0024,8)
    for y in (-.343,.343):
        pad(rubber,.625,y,.74,.025,.146,.008)
        for slit in range(-6,7):
            tube(graphite,[(.611,y+.018*slit,.747),(.64,y+.018*slit,.747)],.002,6)
    pad(shell,.013,0,.305,.435,.103,.119)
    tube(graphite,[(.146,0,.41),(.088,0,.583)],.013)
    tube(metal,[(.088,0,.563),(.073,0,.621)],.024,24)
    tube(rubber,[(.082,0,.581),(.071,0,.622)],.026,24)
    for y in (-.071,-.034,.003,.04,.077):
        tube(metal,[(.33,y,.623),(.311,y,.623)],.01,12)
        tube(red if y < -.06 else rubber,[(.31,y,.623),(.297,y,.634)],.006,10)
    for y in (-.44,-.35,-.26):
        tube(graphite,[(.605,y,.445),(.531,y,.307)],.012)
        pad(metal,.528,y,.297,.009,.031,.047)
        for dz in (-.024,0,.024):
            tube(rubber,[(.513,y,.297+dz),(.52,y,.297+dz)],.005,8)

    group = "GT steering column"
    def wheel(u,v,d=0):
        return (.115+.219*v+.976*d,-.343+u,.699+.976*v-.219*d)
    tube(graphite,[wheel(0,0),wheel(0,0,.325)],.042,24)
    group = "GT quick release wheel"
    tube(gold,[wheel(0,0,.022),wheel(0,0,.063)],.048,28)
    perimeter = []
    for j in range(88):
        u,v = oval(j*tau/88,.71)
        perimeter.append(wheel(.149*u,.118*v))
    tube(suede,perimeter,.017,14,True)
    tube(ice,[wheel(-.009,.118),wheel(.009,.118)],.0175,16)
    for side in (-1,1):
        tube(graphite,[wheel(0,-.013),wheel(.139*side,.036)],.019)
        tube(graphite,[wheel(0,-.013),wheel(.099*side,-.088)],.016)
        tube(metal,[wheel(.084*side,-.068,.043),wheel(.101*side,0,.047),
                    wheel(.086*side,.081,.043)],.011)
        for i,mat in enumerate((red,ice,gold)):
            tube(mat,[wheel(.098*side,.032-i*.026,-.027),wheel(.098*side,.032-i*.026,.002)],.009,14)
    pad(shell,.111,-.343,.706,.027,.093,.064)
    pad(lens,.081,-.343,.719,.007,.062,.033)
    for j in range(-6,7):
        tube(ice if abs(j)<4 else red,[(.08,-.343+j*.009,.756),(.092,-.343+j*.009,.756)],.0027,8)

    for (name,mat),(vertices,faces) in parts.items():
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices,[],faces)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        for face in bm.faces:
            face.smooth = len(face.verts) == 4
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(mat)
        mesh.update()
        obj = bpy.data.objects.new(name + " " + mat.name,mesh)
        if name == 'GT quick release wheel':
            obj['race_driver'] = 'Steering'
        bpy.context.scene.collection.objects.link(obj)


build_gt_cabin()

from pathlib import Path
from runpy import run_path
run_path(str(Path(__file__).with_name('race_driver.py')))['build']('GT',articulated=globals().get('articulated',False))

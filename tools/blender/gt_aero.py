"""Original TrackLab GT aerodynamic package. Execute inside the Blender body build.
Dimensions in metres. +X forward, +Z up. Each removable part has its own mesh.
"""


def gt_aero():
    import bpy
    import bmesh
    from math import cos, sin, pi, tau, sqrt

    def finish(name, rgb, metal, rough, coat=0, light=0):
        mat = bpy.data.materials.new(name)
        if not mat.node_tree:
            mat.use_nodes = True
        mat.diffuse_color = (*rgb, 1)
        shader = mat.node_tree.nodes["Principled BSDF"].inputs
        shader["Base Color"].default_value = (*rgb, 1)
        shader["Metallic"].default_value = metal
        shader["Roughness"].default_value = rough
        shader["Coat Weight"].default_value = coat
        if light:
            shader["Emission Color"].default_value = (*rgb, 1)
            shader["Emission Strength"].default_value = light
        return mat

    carbon = finish("Aero | lacquered graphite", (.018, .020, .025), .38, .275, .52)
    satin = finish("Aero | dry carbon", (.023, .025, .030), .28, .41)
    edge = finish("Aero | burnished edge", (.067, .071, .083), .66, .35)
    metal = finish("Aero | titanium", (.33, .29, .249), .90, .28)
    dark = finish("Aero | vent interior", (.003, .0035, .005), .09, .66)
    smoke = finish("Aero | smoke glass", (.008, .006, .011), .21, .19, .9)
    lens = finish("Aero | ruby lens", (.27, .002, .004), .27, .18, .9)
    led = finish("Aero | running light", (.98, .012, .008), .15, .16, .6, 2.4)

    class Part:
        def __init__(self, name):
            self.name = name
            self.verts, self.faces, self.materials, self.indices = [], [], [], []

        def loft(self, loops, mat, closed=False):
            if mat not in self.materials:
                self.materials.append(mat)
            base, n = len(self.verts), len(loops[0])
            first_face = len(self.faces)
            for loop in loops:
                self.verts.extend(loop)
            for i in range(len(loops) if closed else len(loops)-1):
                a, b = base + i*n, base + ((i+1) % len(loops))*n
                for j in range(n):
                    k = (j+1) % n
                    self.faces.append((a+j, a+k, b+k, b+j))
            if not closed:
                self.faces.extend([tuple(range(base+n-1, base-1, -1)),
                                   tuple(range(len(self.verts)-n, len(self.verts)))])
            self.indices.extend([self.materials.index(mat)]*(len(self.faces)-first_face))

        def build(self, bevel=0):
            mesh = bpy.data.meshes.new(self.name)
            mesh.from_pydata(self.verts, [], self.faces)
            for material in self.materials:
                mesh.materials.append(material)
            for face, index in zip(mesh.polygons, self.indices):
                face.material_index = index
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            bm.normal_update()
            if bevel:
                edges = [e for e in bm.edges if e.calc_face_angle(0) > .67]
                bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=3, clamp_overlap=True)
                bm.normal_update()
            for face in bm.faces:
                face.smooth = True
            for e in bm.edges:
                e.smooth = e.calc_face_angle(0) < .68
            bm.to_mesh(mesh)
            bm.free()
            mesh.update()
            obj = bpy.data.objects.new(self.name, mesh)
            bpy.context.scene.collection.objects.link(obj)

    def rounded(points, amount=.18):
        # Quadratic fillets along an arbitrary silhouette.
        ring = []
        for i, p in enumerate(points):
            a, b = points[i-1], points[(i+1) % len(points)]
            for j in range(7):
                t = j/6
                ring.append(tuple(m + amount*((l-m)*(1-t)**2 + (r-m)*t*t)
                                  for l, m, r in zip(a, p, b)))
        return ring

    def plate(part, profile, y, thickness, mat, amount=.18):
        rim = rounded(profile, amount)
        part.loft([[(x, y+d, z) for x, z in rim] for d in (-thickness/2, thickness/2)], mat)

    def fastener(part, x, y, z, side, radius=.006):
        for r, d0, d1, count, mat in [(radius*1.35, -.001, .001, 24, edge),
                                      (radius, .001, .003, 12, metal),
                                      (.48*radius, .003, .0032, 6, dark)]:
            part.loft([[(x+r*cos(tau*j/count), y+side*d, z+r*sin(tau*j/count))
                        for j in range(count)] for d in (d0, d1)], mat)

    # Inverted cambered section. Cosine sampling resolves the leading-edge radius.
    wing = Part("GT | Rear aerofoil")
    def foil(y, u, face):
        span = (y/.945)**2
        chord = .314 - .017*span
        x = -1.938 - .026*span - chord*u
        camber = 1.144 + .008*span + .037*u - .081*u*(1-u)
        half = chord*.62*(.2969*sqrt(u)-.126*u-.3516*u*u+.2843*u**3-.1015*u**4)
        return x, y, camber + face*half

    stations = [.945*i/48 for i in range(-48, 49)]
    us = [(1-cos(pi*i/48))/2 for i in range(49)]
    wing.loft([[foil(y, u, 1) for u in us] + [foil(y, u, -1) for u in us[:0:-1]]
               for y in stations], carbon)
    wing.loft([[(x+dx, y, z+dz) for dx, dz in
                ((.009,-.001), (.009,.001), (.002,.002), (0,.012), (-.0015,.012), (0,-.001))]
               for x, y, z in (foil(y, 1, 1) for y in stations)], satin)
    wing.build()

    for side, label in ((-1, "L"), (1, "R")):
        tip = Part("GT | Wing fence " + label)
        plate(tip, [(-2.282,1.219), (-1.953,1.212), (-1.916,1.137),
                    (-1.966,1.029), (-2.28,1.046)], side*.946, .008, carbon, .12)
        tip.build(.0013)
        hardware = Part("GT | Wing hardware " + label)
        for x, z in ((-2.016,1.148), (-2.053,1.149), (-2.171,1.158), (-2.213,1.17)):
            fastener(hardware, x, side*.95, z, side, .005)
        # Swan neck wraps over the wing, leaving its lower suction surface clear.
        mount = Part("GT | Wing upright " + label)
        y = .472*side
        plate(mount, [(-1.983,.714), (-1.916,.923), (-1.905,1.116), (-1.929,1.182),
                      (-2.105,1.18), (-2.116,1.155), (-1.966,1.154), (-1.945,1.109),
                      (-1.966,.930), (-2.082,.718)], y, .018, carbon, .29)
        mount.loft([[(x, y+w, .749 + .19*(x+2)+d)
                     for x,w in rounded([(-2.103,-.042),(-1.900,-.032),
                                         (-1.900,.032),(-2.103,.042)], .19)]
                    for d in (-.035,.010)], satin)
        mount.build(.002)
        for x in (-2.075, -1.975):
            fastener(hardware, x, y+side*.009, 1.168, side)
        hardware.build()

        # Outward flare at each arch and a rising kick at the rear of the sill.
        skirt = Part("GT | Rocker blade " + label)
        loops, trims = [], []
        for i in range(45):
            t = i/22 - 1
            x = .994*t
            outer = .963 + .047*t**4
            toe = .876 + .091*t**4
            lip = .108 + .040*max(0, -t)**9 + .016*max(0, t)**7
            section = [(.795,.081), (outer-.012,.079), (outer,.082), (outer,lip),
                       (outer-.006,lip+.001), (outer-.013,.099), (toe+.008,.103),
                       (toe,.151), (toe-.024,.172), (.795,.143)]
            loops.append([(x,side*w,z) for w,z in section])
            trims.append([(x,side*(outer+w),z) for w,z in
                          ((-.004,.081),(.0007,.081),(.0007,.086),(-.004,.086))])
        skirt.loft(loops, carbon)
        skirt.loft(trims, edge)
        skirt.build(.0008)

    # Tray narrows between the tyres. The upswept rear ramp carries seven fences.
    tray = Part("GT | Venturi floor")
    # The upper tray at z=.101 must clear the swept inner shoulder of the
    # front tyre at the maximum Ackermann angle, not just at straight ahead.
    floor = [(2.19,.74,.085), (1.76,.66,.077), (1.61,.562,.077), (1.15,.562,.077),
             (1.02,.656,.077), (.935,.828,.077),
             (-.935,.828,.077), (-1.02,.656,.077), (-1.74,.656,.077)]
    for i in range(1, 26):
        t = i/25
        floor.append((-1.74-.585*t, .656+.217*sin(pi*t/2)**2, .077+.057*t**1.7))
    def kick(y):
        return .129*(abs(y)/.873)**5
    def deck(x,width,z):
        # The trailing edge follows the rear quarters. The floor retains
        # its working width ahead of the diffuser strakes.
        curl = max(0.,(-x-1.79)/.535)**2
        return [(x+kick(y)*curl,y,z+dz) for dz,step in ((0.,1),(.024,-1))
                for y in (width*step*j/15 for j in range(-15,16))]
    tray.loft([deck(x,w,z) for x,w,z in floor], satin)
    tray.build()
    for i in range(-3,4):
        fin = Part("GT | Diffuser vane %d" % i)
        loops = []
        for j in range(25):
            t = j/24
            y = i*(.188+.089*t*t)
            x = -1.79-.552*t+kick(y)*t*t
            top = .087+.061*t**1.65
            bottom = .067+.012*t**9
            loops.append([(x,y+w,z) for w,z in ((-.0035,top),(.0035,top),(.002,bottom),(-.002,bottom))])
        fin.loft(loops, carbon)
        fin.build(.0008)

    def fascia(part, outline, depths, mat, fillet=.22):
        rim = rounded(outline, fillet)
        part.loft([[(x,y,z) for y,z in rim] for x in depths], mat)

    # Curved, deep extractor. Each longitudinal section follows the same
    # rear closure as the body so there are no planar n-gons across the bend.
    panel = Part("GT | Rear cooling exit")
    stations = [.858*j/42 for j in range(-42,43)]
    def section(y):
        a = abs(y)/.858
        sill = .17+.047*a**5
        reach = .102-.032*a*a
        # The lower flange sweeps around the outside of each exhaust.
        lip = tail(y,sill)-reach
        return [(tail(y,sill)+.009,y,sill), (lip+.012,y,sill-.022),
                (lip,y,sill-.013),(lip-.006,y,sill+.008),
                (lip+.006,y,sill+.017), (tail(y,sill)+.004,y,sill+.029)]
    panel.loft([section(y) for y in stations], carbon)
    panel.loft([[(tail(y,z)-d,y,z) for z,d in
                 ((.179+.032*(y/.858)**6,.003),(.268,.005),(.325,.005),
                  (.367,.005),(.39,.005),(.401,.005),(.403,-.003),
                  (.37,-.006),(.325,-.006),(.179+.032*(y/.858)**6,-.004))]
                for y in stations], dark)
    panel.loft([[(tail(y,.404)-d,y,.407+dz-.019*(y/.858)**6) for d,dz in
                 ((-.023,.012),(.011,.013),(.027,.005),(.026,-.004),
                  (.003,-.012),(-.025,-.009))] for y in stations], carbon)
    for i in range(6):
        z = .219+i*.028
        w = .468+i*.014
        panel.loft([[(tail(y,z)-d, y, z+dz-.014*(y/w)**2) for d,dz in
                     ((-.004,.003),(.026,.007),(.033,.003),(.032,-.001),(-.004,-.005))]
                    for y in [j*w/18 for j in range(-18,19)]], satin)
    for i in (-2,-1,1,2):
        y = .245*i
        panel.loft([[(tail(y,z)-d, y+w, z) for d,w in
                     ((-.006,-.003),(.038,-.003),(.038,.003),(-.006,.003))]
                    for z in (.19,.25,.32,.346,.37,.391)], carbon)
    panel.build()
    rain = Part("GT | Rain lamp")
    fascia(rain, [(-.068,.356),(.068,.356),(.06,.232),(-.06,.232)], (-2.306,-2.33), carbon)
    fascia(rain, [(-.057,.344),(.057,.344),(.048,.244),(-.048,.244)], (-2.329,-2.333), lens)
    for i in range(-2,3):
        for j in range(-2,3):
            rain.loft([[(x, .019*i+.006*cos(tau*k/12), .294+.019*j+.006*sin(tau*k/12))
                        for k in range(12)] for x in (-2.332,-2.334)], led)
    rain.build()
    for side, label in ((-1,"L"), (1,"R")):
        lamp = Part("GT | Tail lamp " + label)
        def band(start, end, z, thickness, depth, mat):
            loops = []
            samples = 32 if end-start > .05 else 6
            for j in range(samples+1):
                t = j/samples
                y = start+(end-start)*t
                h = z + .032*sin(3.6*y) - .069*(y/.85)**8
                radius = thickness*(.46+.54*sin(pi*t)**.52)
                loops.append([(tail(y,h)-depth-.013-.004*cos(tau*k/16), side*y,
                               h+radius*sin(tau*k/16)) for k in range(16)])
            lamp.loft(loops, mat)
        # Wrap the light around the rear corner under a brow with a
        # recessed dark lens and a separate perimeter gasket.
        def backing(t):
            y = .109+.736*t
            centre = .514+.032*sin(3.6*y)-.069*(y/.85)**8
            span = .025+.064*sin(pi*t)**.48
            return [(tail(y,z)-depth,side*y,z) for v,depth in
                    ((-1,-.005),(-1,.006),(-.91,.013),(-.6,.014),(0,.014),
                     (.58,.014),(.92,.013),(1,.006),(1,-.005),(.5,-.009),
                     (0,-.009),(-.5,-.009)) for z in (centre+v*span,)]
        lamp.loft([backing(i/64) for i in range(65)], smoke)
        band(.157,.829,.535,.026,.012,lens)
        band(.174,.813,.54,.008,.016,led)
        band(.272,.806,.487,.014,.012,lens)
        for j in range(15):
            band(.291+j*.034,.318+j*.034,.487,.005,.016,led)
        lamp.build()

        # A carbon return closes the gap between the kicked-up floor and
        # the wheel-arch fairing. Follow the surviving outer diffuser fin.
        end = Part("GT | Diffuser vane return " + label)
        end.loft([[(x,side*y,z) for y,z in ((w-.014,.132),(w,.132),(w,.154),
                    (w-.009,h-.006),(w-.014,h),(w-.019,h-.006),(w-.013,.158))]
                  for x,w,h in ((-2.195,.87,.179),(-2.154,.877,.218),
                               (-2.09,.891,.245),(-2.027,.898,.216),(-1.967,.885,.177))], carbon)
        end.build(.001)

        # Rolled outlets with separate heat shield, wall, inner bore and dark backing.
        outlet = Part("GT | Exhaust " + label)
        def ring(profile, mat):
            outlet.loft([[(x,side*.673+r*1.35*cos(tau*k/64),.305+r*sin(tau*k/64))
                          for x,r in profile] for k in range(64)], mat, True)
        ring([(-2.191,.089),(-2.291,.095),(-2.304,.089),(-2.301,.075),(-2.197,.070)], edge)
        ring([(-2.238,.066),(-2.343,.066),(-2.348,.064),(-2.349,.061),
              (-2.347,.058),(-2.341,.058),(-2.338,.061),(-2.238,.061)], metal)
        ring([(-2.229,.060),(-2.341,.060),(-2.342,.057),(-2.224,.055)], dark)
        for k in range(8):
            t=tau*(k+.5)/8
            outlet.loft([[(x,side*.673+.111*cos(t)+.004*cos(tau*j/8),
                           .305+.082*sin(t)+.004*sin(tau*j/8)) for j in range(8)]
                         for x in (-2.293,-2.305)], metal)
        outlet.build()


gt_aero()

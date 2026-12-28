"""TrackLab pit crew. Run with Blender 5.3 in background factory mode."""
from math import cos, sin, tau, radians, sqrt, pi, exp
from pathlib import Path
import json
import struct
import sys

import bpy
from mathutils import Matrix, Vector as V

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[2] / "Assets" / "PitCrew"
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
IDENTITY = Matrix.Identity(4)
PRIMARY, SECONDARY, ACCENT, DARK, VISOR, ALLOY, COMPOUND = range(7)
SKIN, HAIR, EYES = range(7,10)
PALETTE = [
    ("Primary", "c32b3b", .57, .04), ("Secondary", "f7f4e9", .55, .02),
    ("Accent", "ffad21", .45, .05), ("Graphite", "202634", .59, .08),
    ("Visor", "182f49", .16, .64), ("Alloy", "9ea9b7", .32, .78),
    ("Compound", "ffcf2a", .46, 0),
    ("Skin", "a46546", .78, 0), ("Hair", "432c24", .82, 0),
    ("Eyes", "e5dfce", .38, 0)
]


def frame(p, axis=Z, across=X):
    z = axis.normalized()
    if abs(z.dot(across)) > .998:
        across = Y
    y = z.cross(across).normalized()
    x = y.cross(z)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = V(p)
    return m


def material(name, hex_colour, roughness, metallic):
    mat = bpy.data.materials.new(name)
    if not mat.node_tree:
        mat.use_nodes = True
    shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    rgb = [(v / 255) ** 2.2 for v in bytes.fromhex(hex_colour)]
    mat.diffuse_color = shader.inputs['Base Color'].default_value = (*rgb, 1)
    shader.inputs['Metallic'].default_value = metallic
    shader.inputs['Roughness'].default_value = roughness
    return mat


class Parts:
    """Build continuous profile rings, retaining a single material slot per finish."""
    def __init__(self, low):
        self.low = low
        self.vertices, self.faces, self.paint = [], [], []
        self.groups = {}
        self.base = IDENTITY
        self.joint = None

    def face(self, ids, colour, smooth=True):
        self.faces.append(ids)
        self.paint.append((colour, smooth))

    def point(self, p):
        i = len(self.vertices)
        self.vertices.append(self.base @ V(p))
        if self.joint:
            self.groups.setdefault(self.joint, []).append(i)
        return i

    def bridge(self, a, b, colour, smooth=True, closed=True):
        n = len(a)
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            finish = colour((i+.5)*tau/n) if callable(colour) else colour
            self.face((a[i], a[j], b[j], b[i]), finish, smooth)

    def loft(self, profile, colour, sides=14, transform=IDENTITY, exponent=1.0):
        """Rings along +Z. Optional fourth value shifts the section forward."""
        n = max(6, sides // 2) if self.low else sides
        def rounded(v):
            return abs(v) ** exponent * (-1 if v < 0 else 1)
        ring = None
        for layer,row in enumerate(profile):
            z, rx, ry = row[:3]
            offset = row[3] if len(row) == 4 else 0
            finish = colour[layer] if isinstance(colour, list) else colour
            cap = finish(0) if callable(finish) else finish
            points = [self.point(transform @ V((rx * rounded(cos(i*tau/n)),
                        offset + ry * rounded(sin(i*tau/n)), z))) for i in range(n)]
            if ring is None:
                self.face(tuple(reversed(points)), cap, False)
            else:
                self.bridge(ring, points, finish)
            ring = points
        self.face(tuple(ring), cap, False)

    def tube(self, a, b, r, colour, sides=12):
        v = V(b) - V(a)
        self.loft([(0, r, r), (v.length, r, r)], colour, sides, frame(a, v))

    def pad(self, p, radius, colour, sides=12):
        rx, ry, rz = radius
        count = 4 if self.low else 7
        self.loft([(p[2]+rz*sin(t), rx*cos(t), ry*cos(t))
                   for t in ((i/count-.5)*2.87 for i in range(count+1))],
                  colour, sides, Matrix.Translation((p[0], p[1], 0)))

    def block(self, p, size, colour, radius=.006, rot=IDENTITY):
        x, y, z = (s / 2 for s in size)
        r = min(radius, min(x,y,z) * .68)
        self.loft([(-z,x-r,y-r),(-z+r,x,y),(z-r,x,y),(z,x-r,y-r)],
                  colour, 12, Matrix.Translation(p) @ rot, .23)

    def make(self, name, mats):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.vertices, [], self.faces)
        assert not mesh.validate(), name
        colours = sorted({c for c,_ in self.paint})
        for i in colours:
            mesh.materials.append(mats[i])
        for poly, (c,smooth) in zip(mesh.polygons, self.paint):
            poly.material_index = colours.index(c)
            poly.use_smooth = smooth
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        for key, ids in self.groups.items():
            obj.vertex_groups.new(name=key).add(ids, 1, 'REPLACE')
        return obj


# Blender forward +Y, height +Z. The glTF exporter converts to Godot -Z and +Y.
# Hip height, fore-aft offset, torso pitch, left/right grip centres, boot offsets.
POSES = {
    "clear":   (.934, 0, 5, (-.303,.094,.788),(.303,.094,.788), .07,-.09),
    "retreat": (.867,-.08,10,(-.35,.27,1.12),(.37,.21,1.15),-.29,.22),
    "carry":   (.856,-.06,13,(-.212,.40,.96),(.212,.40,.96), .22,-.22),
    "brace":   (.734,-.10,34,(-.185,.68,.75),(.185,.68,.75), .20,-.26),
    "lift":    (.665,-.16,46,(-.205,.53,.45),(.205,.53,.45), .18,-.20),
    "kneel":   (.526,-.06,27,(-.285,.52,.52),(.18,.48,.53),.36,None),
    "reach":   (.526,-.06,54,(-.08,.800,.315),(0,.695,.260),.36,None)
}


def bend(start, end, pole, a, b):
    d = end - start
    axis = d.normalized()
    along = (a*a - b*b + d.length_squared) / (2*d.length)
    assert abs(along) <= a + .002, (round(d.length, 3), a+b)
    radial = (pole - axis*axis.dot(pole)).normalized()
    return start + axis*along + radial*sqrt(max(0,a*a - along*along))


def pose(key):
    h, dy, pitch, left, right, foot_l, foot_r = POSES[key]
    hip = V((0,dy,h))
    chest = Matrix.Translation(hip) @ Matrix.Rotation(-radians(pitch),4,'X')
    neck = chest @ V((0,.026,.562))
    bones = {"Pelvis": (None,frame(hip),.13),
             "Chest": ("Pelvis",chest,.485),
             "Head": ("Chest",Matrix.Translation(neck) @ Matrix.Rotation(
                 -radians(min(23,pitch*.45)),4,'X'),.23)}
    for side, sign, foot, hand in [('L',-1,foot_l,left),('R',1,foot_r,right)]:
        root = hip + X*sign*.112
        if foot is None:
            knee = V((.157,.081,.099))
            ankle = V((.167,-.339,.203))
            boot = Matrix.Translation(ankle) @ Matrix.Rotation(-pi/2,4,'X')
        else:
            ankle = V((sign*(.164 if h>.84 else .235),foot,.105))
            pole = V((sign*(.72 if h<.6 else .27),1,0))
            knee = bend(root,ankle,pole,.452,.433)
            boot = frame(ankle)
        bones['Thigh'+side] = ('Pelvis',frame(root,knee-root),.452)
        bones['Shin'+side] = ('Thigh'+side,frame(knee,ankle-knee),.433)
        bones['Boot'+side] = ('Shin'+side,boot,.14)
        shoulder = chest @ V((sign*.207,0,.472))
        grip = V(hand)
        elbow = bend(shoulder,grip,V((sign*.75,-.38,-1)),.326,.390)
        arm = frame(elbow,grip-elbow)
        bones['UpperArm'+side] = ('Chest',frame(shoulder,elbow-shoulder),.326)
        bones['Forearm'+side] = ('UpperArm'+side,arm,.297)
        bones['Hand'+side] = ('Forearm'+side,frame(grip,grip-elbow),.060)
    return bones

# Adult suit blocks. The narrower and athletic women's cuts and the two men's
# cuts share the same joint locations, but not the same tailoring or PPE.
# Name, waist, upper chest, hips, sleeve, thigh, boot, shell.
CUTS = [
    ("Uniform",         1.00, 1.00, 1.00, 1.00, 1.00, 1.00, 1.00),
    ("UniformSprint",    .86,  .91, 1.02,  .84,  .90,  .91,  .96),
    ("UniformHeavy",    1.12, 1.08, 1.08, 1.14, 1.12, 1.04, 1.04),
    ("UniformEndurance", .93,  .96, 1.08,  .94, 1.02,  .96,  .98),
]


def eye_port(m, style):
    """Sewn balaclava edge, face and eyes under the transparent shield."""
    # The unbroken liner behind this opening prevents daylight at the
    # temples. Interpolate only features inside the opening, never the helmet.
    m.expression = {}
    def surface(x, z):
        bridge=.008*exp(-((z-.105)/.024)**2-(x/.014)**2)
        cheek=.003*exp(-((z-.108)/.015)**2-((abs(x)-.042)/.028)**2)
        return .178-.56*(x/.30)**2-.11*(z-.126)+bridge+cheek

    def point(x, z, offset=0, dx=0, dz=0):
        i=m.point((x,surface(x,z)+offset,z))
        if dx or dz:
            dy=surface(x+dx,z+dz)-surface(x,z)
            m.expression[i]=m.base.to_3x3()@V((dx,dy,dz))
        return i

    n=24 if m.low else 44
    def profile(r, depth):
        ring=[]
        for i in range(n):
            t=tau*i/n
            u,v=cos(t),sin(t)
            x=r*.091*u
            # A cloth bridge follows the nose; lower the edges over the cheeks.
            z=.129+r*(.036 if v>0 else .031)*v
            if v<0:
                z+=.011*r*exp(-(x/.019)**2)
            ring.append(point(x,z,depth))
        return ring

    centre=point(0,.129)
    last=None
    for radius in (.22,.44,.67,.85,1):
        ring=profile(radius,0)
        if last:
            m.bridge(last,ring,SKIN)
        else:
            for i in range(n):
                m.face((centre,ring[(i+1)%n],ring[i]),SKIN)
        last=ring
    for r,d in [(1.025,.0018),(1.095,.0015),(1.18,-.007)]:
        ring=profile(r,d)
        m.bridge(last,ring,DARK)
        last=ring

    eyes(m,style,point,covered=True)


def eyes(m, style, point, covered=False):
    # Follow the same face contour for the eyelids, brow and temples. Vary
    # the eye spacing and brow arch by member while keeping the gaze level.
    count=12 if m.low else 24
    for side in (-1,1):
        x0=side*(.033,.031,.035,.032)[style]
        z0=(.126,.128,.125,.127)[style]
        width=(.017,.018,.0185,.0175)[style]
        height=(.0057,.0065,.0055,.0060)[style]
        slope=(.0011,.002,.0004,.0016)[style]

        def eye(u,v,d):
            return point(x0+u,z0+v,d,side*.0031,.0007+.10*v-.0013*side*u/width)

        def disk(rx,ry,depth,colour,x=0,z=0,lid=False):
            centre=eye(x,z,depth+.0004)
            ring=[]
            for i in range(count):
                t=i*tau/count
                u,v=cos(t),sin(t)
                rise=slope*side*u if lid else 0
                taper=(1-.38*u*u) if lid else 1
                dz=z+rise+ry*v*taper
                # Rest the upper lid over the iris and avoid the startled
                # appearance of a fully exposed circular eye.
                if not lid:
                    dz=max(-height*.87,min(height*.78,dz))
                ring.append(eye(x+rx*u,dz,depth))
            for i in range(count):
                m.face((centre,ring[(i+1)%count],ring[i]),colour)

        disk(width+.0016,height+.0017,.0012,DARK,z=.00045,lid=True)
        disk(width,height,.0026,EYES,lid=True)
        disk(.0064,.006,.0037,DARK,-side*.0006,.0006)
        disk(.0051,.0049,.0046,HAIR,-side*.0006,.0005)
        disk(.0033,.0036,.0054,DARK,-side*.0006)
        disk(.0014,.0014,.0063,EYES,-.0017,.0019)

        # Tapered brow ribbon. Vary the outer tail separately from the arch.
        previous=None
        for i in range(9):
            u=i/8
            x=x0+side*(u*.045-.019)
            arch=(.004,.0065,.0035,.005)[style]*sin(pi*u)
            z=z0+.0155+arch-.003*u**4
            thick=(.0036,.0023,.0041,.0028)[style]*(.24+.76*sin(pi*(.19+.81*u)))
            pair=[point(x,z+t,.0019,side*.003,.001+.0035*sin(pi*u)-.0024*u)
                  for t in (-thick,thick)]
            if previous:
                ids=(previous[0],previous[1],pair[1],pair[0])
                m.face(ids if side>0 else tuple(reversed(ids)),HAIR)
            previous=pair

        if not covered:
            continue
        # A continuous swept hairline tucked into the upper seam.
        last=None
        for i in range(7):
            u=i/6
            x=side*(.052+u*.023)
            edge=.129+.036*sqrt(max(0,1-(x/.091)**2))
            length=(.004,.008,.004,.006)[style]*sin(pi*u)
            pair=[point(x,edge-length-.002,.0024),point(x,edge+.0002,.002)]
            if last:
                ids=(last[0],last[1],pair[1],pair[0])
                m.face(ids if side>0 else tuple(reversed(ids)),HAIR)
            last=pair


def uniform(m, rest, style):
    _, waist, chest, hips, sleeve, leg, shoe, shell = CUTS[style]
    def part(name):
        m.base = rest[name][1]
        m.joint = name
        width = {"Thigh":leg, "Shin":leg, "Boot":shoe,
                 "UpperArm":sleeve, "Forearm":sleeve}.get(name[:-1], 1)
        # A kneeling toe and the hard knee protector share a fixed contact
        # plane. Size these across the foot and leg without lengthening them.
        depth = 1 if name.startswith(("Shin","Boot")) else width
        m.base = m.base @ Matrix.Diagonal((width,depth,1,1))
    part('Pelvis')
    # Keep the rise inside the waistband. The two trouser legs carry
    # the outer volume as the wearer moves from standing into a squat.
    m.loft([(-.077,.078,.050,.009),(-.063,.118*hips,.077,.006),
            (-.042,.149*hips,.094,.004),(-.01,.167*hips,.103),
            (.024,.173*hips,.107),(.052,.170*hips,.108),(.076,.165*waist,.106),
            (.106,.153*waist,.102)],PRIMARY,22,exponent=.98)
    # A stretch panel under the belt bridges the lumbar fold at full reach.
    # The belt follows the pelvis at its lower edge, then turns with the back.
    m.loft([(.018,.158*hips,.099),(.036,.170*hips,.119),(.065,.167*hips,.121),
            (.086,.154*waist,.105)],PRIMARY,22,exponent=.92)
    part('Chest')
    # Cut the side panels into the suit surface. Slightly irregular rings
    # give the fireproof fabric some slack above and below the belt.
    def panel(angle):
        x=abs(cos(angle))
        if x > .94:
            return (DARK, SECONDARY, DARK, PRIMARY)[style]
        if x > .84:
            return (ACCENT, DARK, SECONDARY, ACCENT)[style]
        return PRIMARY
    yoke=(SECONDARY,PRIMARY,ACCENT,SECONDARY)[style]
    jacket=[(.012,.172*hips,.124),(.053,.169*hips,.126),(.099,.156*waist,.112),
            (.12,.156*waist,.115),(.135,.166*waist,.12),(.15,.16*waist,.113),
            (.175,.157*waist,.112),(.184,.159*waist,.114),(.198,.154*waist,.108),
            (.261,.161*waist,.115),(.285,.166*waist,.117,.001),
            (.308,.17*chest,.122,.003),(.325,.176*chest,.128,.005),
            (.342,.182*chest,.134,.007),(.359,.188*chest,.139,.009),
            (.374,.193*chest,.141,.009),(.386,.197*chest,.142,.009),
            (.397,.2*chest,.142,.009),(.405,.202*chest,.142,.009),
            (.422,.206*chest,.14,.008),(.44,.21*chest,.136,.006),
            (.457,.214*chest,.132,.003),(.474,.218*chest,.127),(.496,.212*chest,.118),
            (.518,.174*chest,.107),(.531,.137*chest,.099),(.55,.103,.086)]
    m.loft(jacket,[panel if row[0]<=.44 else yoke for row in jacket],32,exponent=.91)
    m.loft([(.057,.172*hips,.132),(.067,.174*hips,.135),(.111,.162*waist,.123),
            (.119,.16*waist,.12)],DARK,22,exponent=.82)
    m.block((0,.131,.091),(.074,.014,.032),ALLOY)
    m.block((0,.14,.091),(.048,.011,.021),DARK)
    m.loft([(.507,.105,.087),(.544,.093,.092),(.598,.088,.09)],DARK,16)
    m.loft([(.525,.109,.098),(.54,.107,.099)],ACCENT,16)
    m.block((0,-.137,.374),(.236,.013,.068),DARK)
    for sign in (-1,1):
        m.block((sign*.072,.14,.402),(.067,.014,.027),SECONDARY,
                rot=Matrix.Rotation(-sign*.20,4,'Z'))
        m.block((sign*.088,-.146,.374),(.019,.009,.045),ACCENT)
        if not m.low:
            m.tube((sign*.185,.036,.498),(sign*.094,.049,.542),.013,yoke)
            m.tube((sign*.109*waist,.095,.135),(sign*.108*waist,.088,.26),.004,ACCENT,8)
            m.tube((sign*.108*waist,.088,.26),(sign*.134*chest,.117,.444),.004,ACCENT,8)
    if not m.low:
        for i in range(style+1):
            m.block(((i-style*.5)*.032,-.146,.374),(.017,.010,.042),SECONDARY,
                    rot=Matrix.Rotation(.34,4,'Y'))
    # A continuous zipper follows every front vertex ring, including
    # the same blend weights. Long straight chords pierce a fitted suit.
    m.loft([(row[0],.005,.003,row[2]+sum(row[3:])+.002)
            for row in jacket[3:-1]],DARK,8)
    if not m.low:
        m.tube((0,.13,.485),(0,.143,.461),.006,ALLOY,8)
        m.block((-.139,-.086,.126),(.082,.069,.11),DARK)
        m.tube((-.135,-.109,.147),(-.154,-.118,.241),.005,DARK,8)
        m.block((-.14,-.121,.146),(.042,.006,.013),ACCENT)
    part('Head')
    m.base=m.base @ Matrix.Diagonal((shell*.94,shell*.94,.96,1))
    # A full-face shell, flared chin bar, recessed eye port and brow peak.
    def crown(a):
        x=abs(cos(a))
        if style==0:
            return SECONDARY if x<.2 else PRIMARY
        if style==1:
            return PRIMARY if x<.42 else ACCENT if x<.60 else SECONDARY
        if style==2:
            # At 16 sides the two inner samples are .195 and .556.
            # Preserve the dark centre between the two accent stripes.
            return ACCENT if .25<x<.56 else DARK if x<.7 else PRIMARY
        return SECONDARY if x<.6 else PRIMARY
    if style==2:
        for n in (16,32):
            bands=[crown((i+.5)*tau/n) for i in range(n)]
            assert bands.count(ACCENT)==n//4 and bands[n//4]==DARK and bands[0]==PRIMARY, bands
    m.loft([(-.016,.098,.118,.026),(.009,.117,.141,.024),(.036,.126,.153,.022),
            (.08,.131,.152,.014),(.121,.133,.154,.005),(.163,.13,.151),
            (.186,.126,.145,-.005),(.209,.119,.134,-.008),
            (.229,.109,.124,-.01),(.245,.093,.114,-.01),(.262,.073,.092,-.009),
            (.274,.05,.066,-.009),(.28,.029,.035,-.005),(.282,.009,.012)],
           [PRIMARY]*4+[DARK, PRIMARY, PRIMARY]+[crown]*7,32,exponent=.93)
    m.loft([(-.023,.098,.113,.028),(-.006,.112,.129,.026),
            (.005,.118,.142,.023)],DARK,24,exponent=.88)
    def lens(rows, colour):
        previous = None
        n = 16 if m.low else 32
        for z, rx, ry, offset in rows:
            rim=[]
            for j in range(n+1):
                t=(j/n-.5)*3.25
                taper=(.124-z)*.29
                rim.append(m.point((-rx*sin(t),offset+ry*cos(t),z+taper*(1-cos(t)))))
            if previous:
                m.bridge(previous,rim,colour,closed=False)
            previous=rim
    lens([(.064,.132,.146,.028),(.092,.138,.158,.025),(.106,.139,.157,.012),
          (.125,.14,.154,.011),(.169,.137,.157,.013),(.189,.13,.156,.01)],DARK)
    eye_port(m,style)
    lens([(.079,.134,.15,.029),(.102,.144,.171,.025),(.166,.145,.176,.015),
          (.174,.135,.156,.014)],VISOR)
    lens([(.179,.138,.155,.017),(.190,.135,.163,.016),(.201,.13,.146,.009)],yoke)
    lens([(.008,.123,.155,.022),(.022,.126,.159,.024),(.046,.13,.162,.022),
          (.071,.13,.149,.021)],PRIMARY)
    lens([(.008,.124,.156,.023),(.017,.126,.159,.025)],ACCENT)
    m.block((0,.184,.049),(.094,.014,.026),DARK)
    if not m.low:
        for i in range(-2,3):
            m.tube((i*.013,.191,.041),(i*.013,.191,.057),.0025,ALLOY,6)
        m.block((0,-.154,.18),(.111,.016,.027),DARK)
    for sign in (-1,1):
        m.tube((sign*.124,0,.137),(sign*.149,0,.137),.051,DARK,16)
        m.tube((sign*.146,0,.137),(sign*.152,0,.137),.036,yoke,16)
        if not m.low:
            m.tube((sign*.15,0,.137),(sign*.155,0,.137),.022,ALLOY)
            m.tube((sign*.13,-.04,.102),(sign*.114,-.061,.015),.013,SECONDARY)
            m.block((sign*.059,.044,.265),(.029,.073,.013),DARK,
                    rot=Matrix.Rotation(sign*.38,4,'Y'))
            m.tube((sign*.044,.09,.241),(sign*.058,.061,.266),.006,DARK,8)
            m.tube((sign*.037,.19,.037),(sign*.023,.19,.062),.004,ALLOY,8)
    for side,sign in [('L',-1),('R',1)]:
        part('UpperArm'+side)
        cuff=(SECONDARY,ACCENT,DARK,SECONDARY)[style]
        m.loft([(-.075,.028,.032),(-.064,.052,.054),(-.046,.072,.073),(-.022,.085,.084),
                (.018,.089,.092),(.059,.086,.089),(.067,.084,.088),(.112,.078,.082),
                (.129,.077,.081),(.143,.079,.081),(.163,.074,.078),
                (.192,.076,.075),(.239,.066,.072),(.263,.068,.071),(.279,.065,.069),
                (.303,.067,.068),(.331,.064,.061),(.357,.052,.048),(.377,.026,.031)],
               [yoke]*6+[PRIMARY,cuff,DARK,ACCENT]+[PRIMARY]*6+[DARK]*3,18)
        if not m.low:
            m.pad((0,.03,.301),(.059,.051,.074),DARK,12)
        part('Forearm'+side)
        m.loft([(-.059,.024,.029),(-.043,.05,.052),(-.012,.067,.067),(.022,.071,.071),
                (.053,.068,.069),(.068,.073,.071),(.093,.074,.074),(.14,.066,.067),
                (.161,.064,.063),(.18,.064,.064),(.193,.059,.061),(.209,.057,.059),
                (.22,.061,.061),(.229,.062,.062),(.243,.061,.06),(.273,.056,.055),
                (.31,.05,.049),(.33,.041,.045)],
               [DARK]*4+[PRIMARY]*5+[cuff,PRIMARY,PRIMARY,DARK,DARK,ACCENT,DARK,DARK,DARK],18)
        part('Hand'+side)
        m.pad((0,0,-.025),(.046,.049,.077),DARK)
        m.pad((sign*.033,.002,-.026),(.018,.042,.049),SECONDARY,10)
        m.pad((-sign*.031,-.034,-.012),(.021,.023,.052),DARK,10)
        if not m.low:
            for j in range(4):
                z=.035-.005*abs(j-1)
                m.pad((0,(j-1.5)*.022,z),(.042,.013,.028),DARK,8)
                m.pad((sign*.034,(j-1.5)*.022,z),(.011,.010,.015),ACCENT,8)
                m.tube((sign*.048,(j-1.5)*.018,-.045),(sign*.048,(j-1.5)*.018,-.009),
                       .004,DARK,6)
        part('Thigh'+side)
        m.loft([(-.052,.049,.048),(-.03,.069,.074),(.008,.081,.090),(.068,.091,.103),
                (.131,.094,.108),(.183,.093,.106),(.251,.091,.102),
                (.274,.093,.106),(.301,.088,.098),(.346,.08,.09),(.371,.084,.093),
                (.388,.078,.086),(.408,.081,.088),(.441,.072,.077),(.476,.063,.055)],
               [panel]*10+[PRIMARY]*2+[DARK]*3,20)
        if not m.low:
            m.block((sign*.081,-.022,.195),(.046,.142,.134),DARK)
            m.block((sign*.105,-.022,.154),(.012,.138,.022),ACCENT)
        m.pad((0,0,.447),(.088,.098/leg,.094),DARK)
        part('Shin'+side)
        m.loft([(-.024,.061,.054),(.041,.077,.078),(.092,.08,.084,.007),
                (.143,.082,.085,.014),(.178,.076,.082,.014),(.221,.066,.076,.011),
                (.25,.062,.07,.01),(.273,.062,.069,.008),(.301,.059,.066,.006),
                (.313,.058,.064,.005),(.324,.06,.062),(.342,.057,.061),
                (.35,.061,.064),(.376,.053,.054),(.404,.048,.05)],
               [DARK]*3+[PRIMARY]*5+[cuff,ACCENT]+[PRIMARY]*5,18)
        m.pad((0,-.045,.028),(.08,.053,.095),DARK)
        if not m.low:
            m.pad((0,-.086,.034),(.064,.019,.067),DARK)
            m.tube((-.022,-.102,.042),(.022,-.102,.042),.005,ACCENT,8)
        part('Boot'+side)
        m.loft([(-.105,.059,.127,.062),(-.1,.063,.133,.063),(-.085,.065,.139,.063),
                (-.077,.065,.139,.063),(-.071,.063,.137,.063),
                (-.051,.063,.135,.063),(-.04,.061,.131,.061),(-.03,.06,.117,.048),
                (-.018,.059,.098,.032),(.002,.057,.086,.019),(.035,.056,.075,.009),
                (.049,.057,.073,.006),(.069,.06,.071),(.084,.062,.071),(.121,.063,.071),
                (.135,.058,.068)],[DARK]*3+[ACCENT]+[DARK]*7+[PRIMARY,DARK,cuff,DARK,DARK],
               24,exponent=.68)
        m.tube((sign*.057,-.009,-.002),(sign*.06,.116,-.053),.008,SECONDARY,8)
        if not m.low:
            for i in range(4):
                y=.092+.015*i
                z=.017-.015*i
                for s in (-1,1):
                    m.tube((s*.032,y-.004,z),(-s*.024,y+.014,z-.009),.004,SECONDARY,6)
            for y in [-.04,-.011,.092,.12,.148]:
                m.block((0,y,-.101),(.094,.018,.008),DARK)

# Blender bones use local Y for their long axis. Geometry uses local Z.
def bone_matrix(m):
    return m @ Matrix.Rotation(pi/2,4,'X')


def tailor(body, parts, rest):
    # Blend skin weights across the waist and the tops of the sleeves,
    # thighs and shins. Local coordinates keep both detail levels identical.
    for limb, parent, start, end, influence in [
            ("Chest", "Pelvis", .056, .214, .98),
            ("ThighL", "Pelvis", -.04, .149, .65),
            ("ThighR", "Pelvis", -.04, .149, .65),
            ("ShinL", "ThighL", -.025, .078, .38),
            ("ShinR", "ThighR", -.025, .078, .38),
            ("ForearmL", "UpperArmL", -.053, .070, .46),
            ("ForearmR", "UpperArmR", -.053, .070, .46)]:
        local = rest[limb][1].inverted()
        for i in parts.groups[limb]:
            t = (end - (local @ parts.vertices[i]).z) / (end-start)
            if t <= 0:
                continue
            t = min(1.,t)
            w = influence*t*t*(3-2*t)
            body.vertex_groups[limb].add([i], 1-w, 'REPLACE')
            body.vertex_groups[parent].add([i], w, 'REPLACE')


def chest_shapes(body, mesh, rest, style):
    # Work in the upper torso's rest frame so the fitted chest moves with
    # the spine. Patches, piping and the zipper use the same deformation.
    chest=rest['Chest'][1]
    local=chest.inverted()
    front=[]
    for i in mesh.groups['Chest']:
        x,y,z=local @ mesh.vertices[i]
        if .19<z<.51 and y>.016:
            across=abs(x)
            weight=exp(-((z-.386)/.093)**2)*max(0,1-(across/.204)**3)*min(1,(y-.016)/.076)
            front.append((i,x,weight))
    body.shape_key_add(name='Basis')
    for amount,name in ((-1,'Flat'),(1,'Full')):
        key=body.shape_key_add(name=name,from_mix=False)
        depth=(.023 if amount<0 else .042) if style in (1,3) else .022
        for i,x,weight in front:
            arc=.78+.22*exp(-((abs(x)-.067)/.052)**2)
            shift=V((.075*x,depth*arc,0))*(weight*amount)
            key.data[i].co+=chest.to_3x3() @ shift


def crew(low, mats, build=uniform):
    rest = pose('clear')
    bodies=[]
    for style,cut in enumerate(CUTS):
        mesh = Parts(low)
        build(mesh, rest, style)
        bodies.append(mesh.make(cut[0], mats))
        tailor(bodies[-1], mesh, rest)
        chest_shapes(bodies[-1],mesh,rest,style)
        portrait=bodies[-1].shape_key_add(name="Portrait",from_mix=False)
        for i,delta in mesh.expression.items():
            portrait.data[i].co+=delta
    rig = bpy.data.objects.new("Crew", bpy.data.armatures.new("PitSkeleton"))
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for name,(parent,m,length) in rest.items():
        bone = rig.data.edit_bones.new(name)
        bone.head, bone.tail = m.translation, m @ (Z*length)
        bone.align_roll(m.to_3x3() @ -Y)
        if parent:
            bone.parent = rig.data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    for body in bodies:
        body.parent = rig
        body.modifiers.new("Fit", 'ARMATURE').object = rig
    rig.animation_data_create()
    actions = {}
    for key in POSES:
        target = pose(key)
        actions[key] = action = bpy.data.actions.new(key)
        rig.animation_data.action = action
        for name,(parent,m,_) in target.items():
            b = rig.pose.bones[name]
            relative = bone_matrix(m)
            if parent:
                relative = (b.parent.bone.matrix_local @ bone_matrix(target[parent][1]).inverted()
                            @ relative)
            b.matrix_basis = b.bone.matrix_local.inverted() @ relative
            for channel in ['location','rotation_quaternion']:
                for t in (0,30):
                    b.keyframe_insert(channel,frame=t,group=name)
        bpy.context.scene.frame_set(1)
        for name,(_,m,_) in target.items():
            assert (rig.pose.bones[name].head-m.translation).length < .0002, (key,name)
        graph=bpy.context.evaluated_depsgraph_get()
        for body in bodies:
            posed=body.evaluated_get(graph)
            floor=min(v.co.z for v in posed.data.vertices)
            assert abs(floor)<.002, (body.name,key,"ground clearance",floor)
        action.use_fake_user = True
        rig.animation_data.action = None
    rig.animation_data.action = actions['clear']
    bpy.context.scene.frame_set(1)
    return rig, bodies, actions


def export(name, animated):
    path = OUT / (name+'.glb')
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_yup=True,
        export_animations=animated, export_animation_mode='ACTIONS', export_anim_single_armature=True,
        export_optimize_animation_size=False, export_force_sampling=False,
        export_frame_range=False, export_leaf_bone=False, export_morph=True, export_morph_normal=True)
    data = path.read_bytes()
    size = struct.unpack_from('<I', data,12)[0]
    doc = json.loads(data[20:20+size])
    polys = [sum(doc['accessors'][p['indices']]['count']//3 for p in mesh['primitives'])
             for mesh in doc['meshes']]
    print('CREW',name,polys,'triangles',len(doc['materials']),'materials',
          len(data),'bytes',[a['name'] for a in doc.get('animations',[])])
    if animated:
        for model in doc['meshes']:
            assert model['extras']['targetNames']==['Flat','Full','Portrait']
            assert all(len(p['targets'])==3 for p in model['primitives'])
        assert len(doc['skins'][0]['joints'])==15
        assert {a['name'] for a in doc['animations']}==set(POSES)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps=30
    bpy.context.scene.frame_start=0
    bpy.context.scene.frame_end=30
    mats=[material(*item) for item in PALETTE]
    shield=mats[VISOR]
    shader=next(n for n in shield.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    shader.inputs['Alpha'].default_value=.26
    shield.surface_render_method='BLENDED'
    return mats



def gun(m):
    # Local +Y points through the drive socket towards the wheel hub.
    m.tube((0,-.243,0),(0,-.092,0),.066,PRIMARY,20)
    m.tube((0,-.229,0),(0,-.181,0),.069,DARK,20)
    m.tube((0,-.145,0),(0,-.091,0),.069,SECONDARY,20)
    m.tube((0,-.117,0),(0,-.077,0),.062,DARK,20)
    m.tube((0,-.077,0),(0,-.031,0),.032,ALLOY)
    m.tube((0,-.036,0),(0,0,0),.041,DARK)
    m.tube((0,-.046,0),(0,-.036,0),.040,ACCENT)
    m.tube((0,-.245,0),(0,-.268,0),.051,ALLOY)
    m.tube((0,-.190,-.025),(0,-.216,-.16),.026,DARK)
    m.tube((0,-.204,-.153),(0,-.216,-.177),.037,ACCENT)
    m.block((0,-.163,-.079),(.029,.033,.031),ACCENT)
    m.tube((-.037,-.10,.013),(-.097,-.10,-.069),.02,DARK)
    m.tube((-.086,-.10,-.054),(-.104,-.10,-.079),.023,ACCENT)
    if not m.low:
        for i in range(10):
            x,z=.066*cos(i*tau/10),.066*sin(i*tau/10)
            m.tube((x,-.214,z),(x,-.184,z),.005,ALLOY,6)
        m.tube((0,-.218,-.170),(0,-.218,-.202),.011,ALLOY)


def jack(m):
    # Twin rails, rubber saddle pads, exposed pins, low casters and operator grips.
    m.tube((-.248,0,0),(.248,0,0),.021,ALLOY)
    m.tube((-.23,-.546,-.057),(.23,-.546,-.057),.021,DARK)
    for s in (-1,1):
        m.block((s*.161,0,.006),(.137,.105,.038),DARK)
        m.tube((s*.173,0,-.023),(s*.142,-.576,-.064),.033,PRIMARY)
        m.tube((s*.156,-.31,-.034),(s*.135,-.587,.019),.023,SECONDARY)
        m.tube((s*.125,-.565,-.051),(s*.157,-1,.622),.019,ALLOY)
        m.tube((s*.146,-.86,.403),(s*.158,-1,.622),.024,PRIMARY)
        m.block((s*.135,-.562,-.016),(.040,.126,.118),PRIMARY)
        m.tube((s*.14,-.546,-.055),(s*.24,-.546,-.055),.07,DARK,18)
        m.tube((s*.234,-.546,-.055),(s*.245,-.546,-.055),.04,ALLOY)
        m.tube((s*.246,-.546,-.055),(s*.25,-.546,-.055),.018,ACCENT)
        m.tube((s*.12,-1,.625),(s*.24,-1,.625),.024,DARK)
        m.tube((s*.236,-1,.625),(s*.25,-1,.625),.025,ACCENT)
        if not m.low:
            m.tube((s*.135,-.36,-.043),(s*.135,-.71,.160),.013,ALLOY)
            m.tube((s*.135,-.36,-.043),(s*.135,-.50,.038),.019,DARK)
            m.tube((s*.153,-.534,.009),(s*.165,-.534,.009),.021,ALLOY)
    m.tube((-.238,-1,.625),(.238,-1,.625),.017,ALLOY)
    m.block((0,-.48,-.005),(.26,.17,.047),PRIMARY)
    m.block((0,-.485,.020),(.145,.055,.006),SECONDARY)


def spare(m):
    # Local axle +X. Keep the compound stripe independent of the team colours.
    def lathe(profile, colour):
        previous=None
        n=20 if m.low else 44
        for x,r in profile:
            ring=[m.point((x,r*cos(i*tau/n),r*sin(i*tau/n))) for i in range(n)]
            if previous:
                m.bridge(previous,ring,colour)
            previous=ring
    lathe([(-.129,.212),(-.1425,.252),(-.1425,.304),(-.139,.324),
           (-.115,.335),(.115,.335),(.139,.324),(.1425,.304),(.1425,.252),
           (.129,.212),(-.129,.212)],DARK)
    lathe([(-.139,.196),(-.139,.221),(-.124,.225),(.124,.225),(.139,.221),
           (.139,.196),(-.139,.196)],ALLOY)
    for s in (-1,1):
        lathe([(s*.143,.281+s*.009),(s*.143,.281-s*.009)],COMPOUND)
        for i in range(8):
            angle=tau*i/8
            m.tube((s*.082,.033*cos(angle),.033*sin(angle)),
                   (s*.109,.201*cos(angle+.16),.201*sin(angle+.16)),.017,ALLOY,8)
            if not m.low:
                angle+=.22
                m.tube((s*.079,.054*cos(angle),.054*sin(angle)),
                       (s*.11,.201*cos(angle-.04),.201*sin(angle-.04)),.010,ALLOY,6)
    m.tube((-.107,0,0),(.107,0,0),.056,ALLOY,20)
    m.tube((-.119,0,0),(.119,0,0),.031,DARK)


def tools(low, mats):
    models={}
    for name,build in [('WheelGun',gun),('Jack',jack),('Spare',spare)]:
        pieces=Parts(low)
        build(pieces)
        models[name]=pieces.make(name,mats)
    return models


def review(low, rig, bodies, actions, destination):
    # Bake inspection copies only. Never include a camera, lights or review
    # meshes in the player assets.
    scene=bpy.context.scene
    items=tools(low,[bpy.data.materials[name] for name,*_ in PALETTE])
    for ob in items.values():
        ob.hide_render=True
    def place(ob, position):
        bpy.context.collection.objects.link(ob)
        ob.hide_render=False
        ob.location=V(position)
        return ob
    for i, key in enumerate(('clear','retreat','carry','brace','lift','kneel','reach')):
        rig.animation_data.action=actions[key]
        scene.frame_set(1)
        graph=bpy.context.evaluated_depsgraph_get()
        body=bodies[i%len(bodies)]
        posed=bpy.data.meshes.new_from_object(body.evaluated_get(graph))
        pos=V(((3-i)*1.25,0,0))
        place(bpy.data.objects.new(key,posed),pos)
        if key=='reach':
            place(items['WheelGun'].copy(),pos+V((0,.90,.36)))
        if key=='brace':
            place(items['Jack'].copy(),pos+V((0,1.68,.125)))
        if key in ('carry','lift'):
            place(items['Spare'].copy(),pos+V((0,.49,.79) if key=='carry' else (0,.67,.34)))
    for body in bodies:
        body.hide_render=True
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0,0,-.003))
    plane=bpy.context.active_object
    plane.data.materials.append(material("Floor","606874",.8,.0))
    scene.world=bpy.data.worlds.new("Review")
    scene.world.color=(.43,.49,.57)
    for p,power,diameter in [((2,4,6),750,5),((-3,-3,4),900,4)]:
        light=bpy.data.lights.new('Softbox','AREA')
        light.energy=power
        light.shape='DISK'
        light.size=diameter
        obj=place(bpy.data.objects.new("Area",light),p)
        obj.rotation_euler=(-V(p)).to_track_quat('-Z','Y').to_euler()
    data=bpy.data.cameras.new("Rig inspection")
    data.type='ORTHO'
    data.ortho_scale=9.1
    scene.camera=place(bpy.data.objects.new("Camera",data),(-3.6,12,4.0))
    scene.camera.rotation_euler=(V((0,.2,.77))-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    scene.render.engine='CYCLES'
    scene.cycles.samples=6
    scene.cycles.use_denoising=True
    scene.render.resolution_x=1830
    scene.render.resolution_y=602
    scene.render.resolution_percentage=100
    scene.render.filepath=str(destination / ('review-low.png' if low else 'review.png'))
    bpy.ops.render.render(write_still=True)

def main():
    OUT.mkdir(parents=True,exist_ok=True)
    for low in (False,True):
        rig, body, actions = crew(low, reset())
        export('CrewLow' if low else 'Crew', True)
        if '--review' in sys.argv:
            target=Path(sys.argv[sys.argv.index('--review')+1]).resolve()
            target.mkdir(parents=True,exist_ok=True)
            review(low,rig,body,actions,target)
        if '--crew-only' not in sys.argv:
            tools(low, reset())
            export('ToolsLow' if low else 'Tools', False)


if __name__ == '__main__':
    main()

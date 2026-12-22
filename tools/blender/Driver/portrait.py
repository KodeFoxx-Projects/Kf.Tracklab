"""Generate the adult driver preview. Run Blender 5.3 with --background --factory-startup."""
import json
from math import cos, exp, pi, sin, sqrt, tau
from pathlib import Path
from struct import unpack_from

import bpy
import bmesh
from mathutils import Vector

DEST = Path(__file__).resolve().parents[3] / 'Assets/Driver/Portrait.glb'
# Centimetres, facing +Y. glTF exports the front along Godot's -Z.
materials = {}


class Part:
    def __init__(self):
        self.vertices, self.faces, self.paint = [], [], []

    def grid(self, rows, ink, closed=True):
        n = len(rows[0])
        for r, row in enumerate(rows):
            base = len(self.vertices)
            self.vertices.extend(row)
            if not r:
                continue
            for i in range(n if closed else n - 1):
                a, b = base + i, base + (i + 1) % n
                self.faces.append((a - n, b - n, b, a))
                self.paint.append(ink(i, r) if callable(ink) else ink)

    def loft(self, profile, ink, steps=24, sculpt=None):
        rows = []
        for x, y, z, width, depth in profile:
            ring = []
            for i in range(steps):
                t = i * tau / steps
                vx, vy = x + sin(t)*width, y + cos(t)*depth
                if sculpt:
                    vy += sculpt(vx, z)*max(0, cos(t))**2
                ring.append((vx, vy, z))
            rows.append(ring)
        self.grid(rows, ink)

    def oval(self, centre, radii, ink, steps=16, bands=10):
        x, y, z = centre
        a, b, c = radii
        self.loft([(x, y, z + c*sin(t), a*cos(t), b*cos(t))
                   for t in ((i/bands - .5)*(pi-.01) for i in range(bands+1))], ink, steps)

    def line(self, points, radius, ink, sides=8):
        rows = []
        for i, point in enumerate(points):
            tangent = (Vector(points[min(i+1, len(points)-1)]) - Vector(points[max(0, i-1)])).normalized()
            axis = tangent.cross(Vector((0, 1, 0))).normalized()
            if axis.length < .1:
                axis = tangent.cross(Vector((1, 0, 0))).normalized()
            across = tangent.cross(axis)
            r = radius[i] if isinstance(radius, list) else radius
            rows.append([Vector(point) + r*(cos(j*tau/sides)*axis + sin(j*tau/sides)*across)
                         for j in range(sides)])
        self.grid(rows, ink)

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([Vector(p)*.01 for p in self.vertices], [], self.faces)
        slots = list(dict.fromkeys(self.paint))
        for ink in slots:
            if ink not in materials:
                materials[ink] = bpy.data.materials.new(ink)
            mesh.materials.append(materials[ink])
        for polygon, ink in zip(mesh.polygons, self.paint, strict=True):
            polygon.material_index = slots.index(ink)
            polygon.use_smooth = True
        assert not mesh.validate(), name
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def head(female):
    p = Part()
    tag = 'F' if female else 'M'
    # Jaw, cheeks, brow, temples and occipital curve.
    sections = [
        (152.8, .15, 6.1, .2), (153.3, 2.4, 5.3, 3.2),
        (154.2, 4.1, 3.4, 5.5), (155.6, 4.95 if female else 5.81, 1.8, 7.0),
        (157.4, 6.07 if female else 6.55, .3, 8.5), (160, 6.95, -.3, 9.0),
        (162, 7.48, -.7, 9.6), (164.5, 7.36, -1.05, 9.55),
        (166.8, 7.46, -1.1, 10.1), (169.5, 7.43, -1.3, 10),
        (172.1, 6.67, -1.45, 9.0), (174, 5.37, -1.5, 7.1),
        (175.3, 3.38, -1.5, 4.6), (175.84, 1.65, -1.5, 2.25), (176, .08, -1.5, .10)]
    width = .968 if female else 1.03

    def profile(z):
        for i in range(len(sections)-1):
            a, b = sections[i:i+2]
            if z <= b[0]:
                u = max(0, (z-a[0])/(b[0]-a[0]))
                prev, nxt = sections[max(0,i-1)], sections[min(len(sections)-1,i+2)]
                result=[]
                for k in range(1,4):
                    m=(b[k]-prev[k])*(b[0]-a[0])/(b[0]-prev[0])
                    n=(nxt[k]-a[k])*(b[0]-a[0])/(nxt[0]-a[0])
                    result.append(a[k]+u*m+u*u*(3*(b[k]-a[k])-2*m-n)+u**3*(2*(a[k]-b[k])+m+n))
                return result
        return sections[-1][1:]

    def sculpt(x, z):
        x = abs(x)
        def feature(cx, cz, w, h):
            return exp(-((x-cx)/w)**2-((z-cz)/h)**2)
        return (.82*feature(0, 162, 1.0, 3.0) + (1.63 if female else 2)*feature(0, 159.85, 1.04, .98)
                + .87*feature(1.05, 159.45, .68, .69) - .51*feature(3.2, 163.3, 2.05, 1.06)
                + .74*feature(4.15, 161, 2.1, 1.62) + .42*feature(3.1, 165, 2.7, .9)
                + .38*feature(1.65, 157.4, 1.76, 1.6) + .17*feature(0, 154.6, 2.5, .75))

    def skin(x, z):
        w, y, d = profile(z)
        v = max(0, 1-(x/(w*width))**2)
        return y + d*sqrt(v) + v*sculpt(x, z)

    p.loft([(0, y, z, width*w, d) for z in (152.8 + i*23.2/84 for i in range(85))
            for w, y, d in [profile(z)]], 'Skin', 92, sculpt)
    p.loft([(0, 0, 144, 6.0, 6.5), (0, 0, 151, 5.1, 5.2), (0, 0, 160, 5.3, 5.25)], 'Skin')
    for s in (-1, 1):
        p.oval((s*7.31*width, -.23, 161.67), (1.04, 1.51, 2.13), 'Skin')
        p.oval((s*7.76*width, .68, 161.86), (.40, .69, 1.32), 'Fold')
        p.oval((s*.91, skin(.91,159.28),159.28),(.36,.127,.126),'Liner')
        # Almond-shaped eyes, inset coloured irises, dark rim and a catchlight.
        def eye(u, v):
            x = s*(3.08*width + u*1.59)
            z = 163.26 + .105*u + v*(1-u*u)
            y = skin(x,z)+.046+.485*(1-u*u)*max(.15, 1-(v/.8)**2)
            return x,y,z
        us = [i/13.12-.991 for i in range(27)]
        p.grid([[eye(u,v) for u in us] for v in [-.47,-.28,0,.22,.46,.61]],'White',False)
        p.line([eye(u,.61) for u in us], [.038+.068*(1-u*u) for u in us],'Liner')
        p.line([eye(u,-.47) for u in us], .057,'Fold')
        # Upper lid fold and a short lash at the outer corner.
        lid=[]
        for i in range(20):
            u=i/10-.95
            x,_,z=eye(u,.83)
            z+=.115
            lid.append((x,skin(x,z)+.015,z))
        p.line(lid,[.036+.012*sin(i*pi/19) for i in range(20)],'Fold')
        if female:
            x,y,z=eye(.93,.61)
            p.line([(x,y,z),(x+s*.24,y-.14,z+.07),(x+s*.54,y-.49,z+.32)],
                   [.076,.072,.012],'Liner')
        for radius, ink, advance in [(.593,'Liner',.018),(.517,'Iris',.055),(.25,'Pupil',.084)]:
            rings=[]
            for r in (.005,.42,.68,1):
                ring=[]
                for i in range(24):
                    t=i*tau/24
                    u=cos(t)*r*radius/1.59
                    x,y,z=eye(u,.064+sin(t)*radius*r/(1-u*u))
                    ring.append((x,y+advance,z))
                rings.append(ring)
            p.grid(rings,ink)
        x,y,z=eye(-s*.10,.245)
        p.oval((x,y+.12,z),(.089,.043,.09),'Light',10,6)
        brow=[]
        for i in range(13):
            t=i/12
            x=s*(1.16+4.14*t)
            z=164.83+(.22 if female else 0)+.59*sin(t*2.88)-.17*t
            brow.append((x,skin(x,z)+.04,z))
        p.line(brow,[.05+(.19 if female else .26)*sin(pi*(i+3)/15)**.6 for i in range(13)],'Brow')
    # Lips follow the muzzle instead of projecting a flat decal.
    def lip(t, layer):
        x=2.34*t
        z=157.01+.23*t*t
        z+=layer*(1-t*t)*(.41+.13*sin(abs(t)*8) if layer>0 else .54)
        return x, skin(x,z)+.057+(1-t*t)*(.30-.21*abs(layer)),z
    for layer,ink in [(1,'Lip'),(-1,'Blush')]:
        p.grid([[lip(j/16,i*layer*.25) for j in range(-16,17)] for i in range(5)],ink,False)
    p.line([lip(j/16,0) for j in range(-16,17)],.052,'Fold')
    face=p.finish(tag+'Face')
    # Warp the eyelids, eyes, brows and skin together. Keep the hairline,
    # ears and neck fixed so every hairstyle fits all three faces.
    face.shape_key_add(name='Basis')
    for angular,name in ((False,'Round'),(True,'Defined')):
        key=face.shape_key_add(name=name,from_mix=False)
        for vert in key.data:
            x,y,z=vert.co*100
            u=abs(x)
            front=max(0,min(1,(y-1)/5))
            def influence(h,r):
                return exp(-((z-h)/r)**2)
            jaw=influence(156,2.1)
            cheek=influence(160.1,1.9)
            eye=influence(163.6,1.9)*exp(-((u-3.1)/2.3)**2)
            brow=influence(165.3,.85)*exp(-((u-3.6)/2.2)**2)
            nose=influence(160,1.55)*exp(-(u/1.49)**2)
            # Broader jaw with a higher brow ridge, or a full cheek with
            # a softer jaw and a wider, shorter bridge.
            if angular:
                dx=.145*jaw+.037*cheek-.044*eye
                dy=.35*nose+.24*brow-.12*jaw
                dz=.26*brow+.11*(u-3)*eye
            else:
                dx=.073*jaw+.104*cheek+.048*eye+.176*nose
                dy=.46*cheek-.58*nose+.17*jaw
                dz=-.13*brow+.14*cheek
            vert.co+=Vector((x*dx,dy,dz))*(.01*front)

    for style in (0,1,2,4):  # 3 is the saved shaved option.
        hair=Part()
        def scalp(t,u):
            front=cos(t)
            z0=162.1+6.85*front-.57*cos(5*t)*max(0,front)+.56*sin(3*t)
            if style in (2,4):
                z0+=.84*cos(2*t)-.87*sin(2*t)
            if style==4:
                z0+=.68*sin(2*t)-.48*cos(4*t)
            if style==1:
                z0-=1.4*max(0,front)*max(0,-sin(t))
            z=z0+(176-z0)*sin(u*pi*.5)
            w,y,d=profile(z)
            thick=.35+(.98 if style==1 else .27)*sin(u*pi)
            z+=u*(1.35 if style==1 else .62)
            return (sin(t)*(w*width+thick),y+cos(t)*(d+thick),z)
        hair.grid([[scalp(i*tau/64,j/16) for i in range(64)] for j in range(17)],'Hair')
        for k in range(28):
            t=k*tau/28
            bend=.68 if style==1 else .19
            hair.line([scalp(t+bend*sin(u*pi*.75),u) for u in (j/16 for j in range(17))],
                      [.018+(.68 if style==1 else .148)*sin(pi*i/16)**.6 for i in range(17)],
                      'Gloss' if k%4==0 else 'Hair')
        if style in (2,4):
            for side in (-1,1):
                for i in range(3):
                    a=side*(1.025+i*.07)
                    hair.line([scalp(a,.38),scalp(a,.16),scalp(a,.015),
                               (side*6.92*width,2.2,163.7),(side*7.26*width,1.65,161.2),
                               (side*6.75*width,1.25,158.7+i*.42)],
                              [.19,.33,.32,.20,.14,.006],'Hair')
            if style==2:
                hair.oval((0,-10.62,169.7),(3.8,4.35,3.98),'Hair',24,16)
                hair.oval((0,-11.72,170.1),(3.87,1.3,3.91),'Accent',24,12)
            else:
                # The loose tail is for the garage. Only the temple strands
                # fall inside the crop used by the in-car balaclava.
                hair.oval((0,-11.4,167.9),(2.62,1.14,2.4),'Accent')
                for k in range(13):
                    t=k*tau/13
                    path=[]
                    for j in range(19):
                        u=j/18
                        a=t+.48*sin(u*pi)
                        r=(1.03+1.06*sin(u*pi))*(1-.23*u)
                        path.append((r*cos(a)+1.4*sin(u*5),-11-4.9*sin(u*pi*.6)+r*sin(a),
                                     168.4-(27+2.6*cos(3*t))*u*u))
                    hair.line(path,[.07+1.24*(1-(j/18)**3) for j in range(19)],
                              'Gloss' if k%4==0 else 'Hair')
        hair.finish(tag+'Hair'+str(style))



def suit(female):
    tag='F' if female else 'M'
    p=Part()
    def jacket(i,r):
        q=min(i,39-i)
        if q==7:
            return 'Seam'
        if q in (2,3):
            return 'Stripe'
        if 8<=q<=12:
            return 'Flank'
        if profile[r][0]>=131:
            return 'Yoke'
        return 'Primary'
    waist=14.5 if female else 16.3
    shoulder=19.1 if female else 21.3
    def drape(x,z):
        # Gentle shaping of the zipped fireproof outer layer.
        return (2.5 if female else .54)*exp(-((z-131)/8.6)**2)*(.78+.22*exp(-((abs(x)-7)/5)**2))
    profile=[(82,12.4,8.35),(85,16.3,10.55),(92,17.4,11.86),(97,16.65,11.44),
             (102,waist+.62,10.02),(105,waist+.1,9.7),(109,waist+.75,10.53),
             (110,waist+.51,10.23),(111,waist+.65,10.54),(112,waist,10.2),
             (117,waist+.88,10.61),(124,shoulder-1.6,11.66),
             (131,shoulder-1.01,12.0),(137,shoulder-.82,11.71),(142,shoulder,10.78),
             (145,shoulder-.28,9.55),(147,shoulder-2.25,8.71),(149,11.21,7.36),(150,6.45,5.92)]
    # Sample the fitted part at roughly one centimetre spacing. The same
    # rings drive the zip and both seam tapes on every blend target.
    rings=profile[:8]
    for a,b in zip(profile[8:],profile[9:]):
        steps=max(1,round(b[0]-a[0]))
        for i in range(steps):
            rings.append(tuple(x+(y-x)*i/steps for x,y in zip(a,b)))
    profile=rings+[profile[-1]]
    p.loft([(0,0,z,w,d) for z,w,d in profile],jacket,40,drape)
    p.loft([(0,0,z,w,d) for z,w,d in [(147,7.3,7.25),(150,6.69,6.85),(152,6.45,6.48),
                                    (152.45,6.32,6.4),(152.34,5.02,5.12)]],
           lambda i,r:'Accent' if r==3 else 'Primary')
    p.loft([(0,0,z,waist+.89,10.68) for z in [101,101.45,105.15,105.68]],
           lambda i,r:'Secondary' if r==2 else 'Accent')
    p.oval((0,10.74,103.3),(2.82,.79,1.93),'Zip')
    # Recessed centre zip, pull, collar closure and parallel seam tapes.
    p.line([(0,d+drape(0,z),z) for z,w,d in profile[6:]],.32,'Zip')
    p.oval((0,8.94,147.2),(.55,.38,1.21),'Secondary')
    p.oval((1.37,6.52,150.51),(2.32,.52,1.12),'Accent')
    for s in (-1,1):
        p.line([(w*.236*s,d*.978+drape(w*.236,z),z) for z,w,d in profile[6:]],
               .15,'Secondary')
        p.line([(w*.597*s,d*.81+drape(w*.597,z),z) for z,w,d in profile[6:]],
               .15,'Accent')
    obj=p.finish(tag+'Jacket')
    p=Part()
    for s in (-1,1):
        # Relax the resting arms toward the ribs. The seated driver uses
        # separate articulated sleeves, independent of this standing pose.
        a=shoulder-1.4
        def sleeve(i,r):
            if r in (3,7,9,13):
                return 'Accent'
            if r in (4,8):
                return 'Secondary'
            if 3<=i<=8 and r>4:
                return 'Stripe'
            return 'Primary'
        arm=[(a+7,4.6,84,3.54),(a+7,4.4,86,3.95),(a+7,4.3,87,4.15),
             (a+7,4.1,88,4.42),(a+7,4.2,89.6,4.64),(a+6.9,3.7,91,5.14),
             (a+6.4,1.8,100,5.14),(a+6,1.6,101,5.23),(a+5.9,1.3,103,5.51),
             (a+5.9,.8,104,5.65),(a+5.2,.35,110,5.81),(a+5.5,.15,113,5.97),
             (a+4.9,.05,114.2,5.42),(a+5.16,-.2,116,6.01),(a+5.12,-.4,117,6.1),
             (a+4.1,-.54,126,6.08),(a+2.55,-.96,135,6.33),(a+1.55,-.8,139,6.23),
             (a+.28,-.62,142.2,5.9),(a-.88,-.56,144.5,4.87),(a-1.8,-.37,146,3.17),
             (a-2.7,-.25,146.8,.84)]
        p.loft([(x*s,y,z,r,.98*r) for x,y,z,r in arm],sleeve,22)
        p.oval(((a+7.61)*s,4.7,81.7),(3.16,4.53,5.56),'Glove')
        p.line([((a+5.5)*s,7,83),((a+4.45)*s,8.1,80.8),((a+4.01)*s,8.4,78.9)],
               [1.71,1.43,.68],'Secondary')
        for finger in range(4):
            y=1.55+finger*2.08
            reach=(4.8,6.03,6.33,5.66)[finger]
            p.line([((a+7.46)*s,y,80.6),((a+7.6)*s,y,78.7),
                    ((a+7.07)*s,y+.09,80.6-reach),((a+6.1)*s,y+.15,80.08-reach)],
                   [1.04,1.14,1.02,.52],'Glove')
        # Reinforcement pieces follow the outside of each thigh.
        def trouser(i,r):
            if r in (2,7,12):
                return 'Seam'
            if 4<=i<=7:
                return 'Stripe'
            if i in (0,1,22,23) and r in (8,9,10,11):
                return 'Flank'
            return 'Primary'
        leg=[(13.9,0,9,5.2),(13.8,.12,12,5.67),(13.76,.16,13,6.1),(13.74,.25,15.2,6),
             (13.7,.04,21,6.05),(13.42,-.8,34,7.45),(12.97,.05,41,7.26),
             (12.52,1.3,45,7.15),(12.27,1.78,46,7.45),(12.05,2.1,49,7.22),
             (11.94,1.79,52,7.45),(11.81,1.41,54,7.29),(11.54,1.24,55.55,7.57),
             (10.59,1.21,67,8.22),(9.46,.65,75,8.96),(8.44,.45,82,9.15),
             (8.33,.16,86,9.22),(8.37,0,89,8.57),(8.35,0,92,7.46)]
        p.loft([(s*x,y,z,w,w*1.14) for x,y,z,w in leg],trouser)
        boot=[(0,5.63,12.03,6.4),(.7,5.8,12.35,6.5),(1.72,5.95,12.45,6.6),
              (2.31,5.85,12.41,6.6),(4.5,5.62,12.11,6.62),(6.1,5.41,10.96,5.6),
              (8.2,5.15,7.76,2.32),(11.7,5.12,6.13,.37),(15,5.06,5.44,.2),(16,4.61,4.9,.25)]
        p.loft([(s*(14+y*.16),y,z,w,d) for z,w,d,y in boot],
               lambda i,r:'Glove' if r<3 else 'Accent' if r in (3,8) else 'Secondary')
        for j in range(3):
            y=13.7-j*2.12
            p.line([(s*(14+y*.1)+k,y,6.9+j*.68-k*k*.089) for k in (-3,-1.6,0,1.6,3)],.27,'Primary')
    p.finish(tag+'Suit')
    # Blend targets keep all adjacent colour seams on the same surface.
    obj.shape_key_add(name='Basis')
    for amount, name in ((-1,'Tapered'),(1,'Roomy')):
        key=obj.shape_key_add(name=name,from_mix=False)
        for vert in key.data:
            x,y,z=vert.co
            # Deform the tape, seams and centre closure with the jacket.
            # The flat cut removes the extra drape. Fuller cuts carry the
            # fabric over the upper torso while keeping the waist fixed.
            across=abs(x)
            front=max(0,min(1,y/.075))
            fit=exp(-((z-1.308)/.103)**2)*(1-min(1,across/.213)**3)
            depth=(.031 if amount<0 else .042) if female else .025
            curve=.77+.23*exp(-((across-.066)/.052)**2) if female else 1
            vert.co.y+=amount*depth*fit*front*curve
            vert.co.x+=amount*(.094 if female else .052)*x*fit*front


def build():
    if not bpy.app.background:
        raise RuntimeError('Run in a fresh background Blender process')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for female in (False,True):
        head(female)
        suit(female)
    DEST.parent.mkdir(parents=True,exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(DEST),export_format='GLB',export_yup=True,
                              export_animations=False,export_morph=True,export_morph_normal=True)
    data=DEST.read_bytes()
    size,=unpack_from('<I',data,12)
    doc=json.loads(data[20:20+size])
    assert len(doc['meshes'])==14 and 'images' not in doc
    counts={}
    for mesh in doc['meshes']:
        counts[mesh['name']]=sum(doc['accessors'][p['indices']]['count']//3 for p in mesh['primitives'])
        if mesh['name'].endswith('Face'):
            assert mesh['extras']['targetNames']==['Round','Defined']
        if mesh['name'].endswith('Jacket'):
            assert all(len(p['targets'])==2 for p in mesh['primitives'])
            # Both fits start at the regular jacket, even if Blender has
            # left the previous key active. glTF exports forward as -Z.
            for index, extreme, direction in ((0,'max',1),(1,'min',-1)):
                assert max(direction*doc['accessors'][p['targets'][index]['POSITION']][extreme][2]
                           for p in mesh['primitives'])>.02
    print('Driver export',counts)


if __name__=='__main__':
    build()

"""Editable hardware for the +X, left −Y, Z-up race vehicle studies, in metres."""
from math import cos, sin, pi, tau
from pathlib import Path
from runpy import run_path

import bpy
from mathutils import Vector


_lettering = run_path(str(Path(__file__).with_name('gt_decals.py')))['_lettering']


def finish(name, rgb, metal=0, rough=.42, coat=0, light=0, alpha=1):
    mat = bpy.data.materials.new(name)
    if not mat.node_tree:
        mat.use_nodes = True
    shader = mat.node_tree.nodes['Principled BSDF'].inputs
    mat.diffuse_color = (*rgb,alpha)
    shader['Base Color'].default_value = (*rgb,1)
    shader['Metallic'].default_value = metal
    shader['Roughness'].default_value = rough
    shader['Coat Weight'].default_value = coat
    shader['Coat Roughness'].default_value = .105
    if light:
        shader['Emission Color'].default_value = (*rgb,1)
        shader['Emission Strength'].default_value = light
    if alpha < 1:
        shader['Alpha'].default_value = alpha
        mat.surface_render_method = 'DITHERED'
    return mat


class Finishes:
    def __init__(self, colour, accent):
        self.paint = finish('Body paint', colour, .55,.235,.89)
        self.accent = finish('Team accents', accent,.32,.27,.68)
        self.alloy = finish('Brushed alloy', (.42,.455,.51),.90,.32)
        self.rim = finish('Machined lip', (.78,.795,.83),.96,.158,.17)
        self.black = finish('Gunmetal', (.019,.024,.033),.69,.34,.18)
        self.ink = finish('Fibre and seals', (.005,.006,.008),.05,.55)
        self.rubber = finish('Tyre', (.016,.018,.021),.04,.69)
        self.glass = finish('Solar glazing', (.045,.079,.114),.34,.12,.72,alpha=.43)
        self.white = finish('Porcelain white', (.90,.91,.89),.11,.30,.23)
        self.led = finish('Projector', (.84,.92,1),.19,.15,.37,2.4)
        self.stop = finish('Tail lens', (.60,.012,.008),.23,.19,.66,1.3)
        self.amber = finish('Marker lamp', (.99,.22,.006),.28,.21,.56,.63)


def steps(n):
    return (i/n for i in range(n+1))


def rounded(w,h,r,n=4):
    """A counterclockwise ring about the origin, without a repeated seam."""
    for i, (x,y) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
        for j in range(n+1):
            a = (i+j/n)*pi/2
            yield x*(w/2-r)+r*cos(a), y*(h/2-r)+r*sin(a)


class Part:
    """Batch pieces carried by one rigid assembly, keeping material slots."""
    def __init__(self, name, group='Body'):
        self.name, self.group = name, group
        self.points, self.faces, self.indices, self.smooth = [], [], [], []
        self.slots = {}
        self._wipers = None

    def wipers(self):
        """Keep arms and blades out of every damage skin in the split export."""
        if not bpy.context.scene.get('race_split_wipers',False):
            return self
        if self._wipers is None:
            self._wipers = Part('Parked wiper assembly','ParkedWipers')
        return self._wipers

    def _face(self, indices, mat, smooth=True):
        self.faces.append(indices)
        self.indices.append(self.slots.setdefault(mat,len(self.slots)))
        self.smooth.append(smooth)

    def loft(self, rows, mat, *, closed=True, caps=True, flip=False, smooth=True):
        """Rows wind counterclockwise looking back from the final station."""
        rows = list(rows)
        n = len(rows[0])
        a = len(self.points)
        for row in rows:
            if len(row) != n:
                raise ValueError(f'Inconsistent ring width on {self.name}')
            self.points.extend(row)
        for j in range(len(rows)-1):
            for i in range(n if closed else n-1):
                p = a+j*n+i
                q = a+j*n+(i+1)%n
                f = (p,q,q+n,p+n)
                self._face(f[::-1] if flip else f,mat,smooth)
        if caps:
            start,end = tuple(range(a,a+n)),tuple(range(len(self.points)-n,len(self.points)))
            self._face(start if flip else start[::-1],mat,False)
            self._face(end[::-1] if flip else end,mat,False)

    def box(self, pos, size, mat, bevel=.004, *, axis=0, radius=None, n=2):
        """Rolled edges on a rectangular billet, optionally with a broader face radius."""
        a,b = (axis+1)%3, (axis+2)%3
        d,w,h = size[axis],size[a],size[b]
        bevel = min(bevel,.44*min(size))
        r = min(.49*min(w,h),max(bevel*1.35,radius or 0))
        rows = []
        for u, shrink in ((-d/2,.83*bevel),(-d/2+bevel,0),(d/2-bevel,0),(d/2,.83*bevel)):
            row = []
            for v,z in rounded(w-2*shrink,h-2*shrink,r-shrink,n):
                p = list(pos)
                p[axis] += u
                p[a] += v
                p[b] += z
                row.append(p)
            rows.append(row)
        self.loft(rows,mat)

    def turn(self, origin, axis, profile, mat, n=32, *, caps=True, smooth=True):
        """Turn a (distance, radius) profile about a unit direction."""
        normal = Vector(axis).normalized()
        u = normal.orthogonal().normalized()
        v = normal.cross(u)
        radial = [cos(tau*i/n)*u + sin(tau*i/n)*v for i in range(n)]
        origin = Vector(origin)
        self.loft([[origin+normal*d+vec*r for vec in radial] for d,r in profile],
                  mat,caps=caps,smooth=smooth)

    def rod(self, a, b, radius, mat, n=10):
        v = Vector(b)-Vector(a)
        self.turn(a,v,((0,radius),(v.length,radius)),mat,n,smooth=n>6)

    def hose(self, points, radius, mat, n=8):
        p = list(map(Vector,points))
        u = (p[1]-p[0]).orthogonal().normalized()
        rows = []
        for i,point in enumerate(p):
            axis = (p[min(i+1,len(p)-1)]-p[max(0,i-1)]).normalized()
            v = axis.cross(u).normalized()
            u = v.cross(axis)
            rows.append([point+radius*(u*cos(tau*j/n)+v*sin(tau*j/n)) for j in range(n)])
        self.loft(rows,mat)

    def text(self, label, mat, surface, spacing=1.05):
        # The player keeps +X forward and −Y left when moving from Blender's
        # right-handed scene to Unreal's left-handed one. Reverse the glyphs
        # in their own plane for that export only, maintaining face winding.
        unreal = bpy.context.scene.get('race_ue_text',False)
        for tri in _lettering(label,spacing):
            i = len(self.points)
            if unreal:
                tri = [(-u,v) for u,v in reversed(tri)]
            self.points.extend(surface(u,v) for u,v in tri)
            self._face((i,i+1,i+2),mat,False)

    def link(self, scene):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.points,[],self.faces)
        for mat in self.slots:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set('material_index',self.indices)
        mesh.polygons.foreach_set('use_smooth',self.smooth)
        mesh.update()
        obj = bpy.data.objects.new(self.name,mesh)
        obj['race_part'] = self.group
        scene.collection.objects.link(obj)
        if self._wipers is not None:
            self._wipers.link(scene)
        return obj


def wheel(scene, m, name, hub, radius, width, truck=False):
    """Millimetre-scale rain grooves, rolled rim, drilled disc and wheel fasteners."""
    p = Part(name,name)
    x,y,z = hub
    sign = -1 if y < 0 else 1
    axis = (0,sign,0)
    d,r = width/2,radius
    def spin(profile, mat, n=72):
        p.turn(hub,axis,[(u*d,v*r) for u,v in profile],mat,n,caps=False)
    profile = [(-.93,.60),(-1,.74),(-.98,.88),(-.905,.966),(-.80,.994)]
    for u in (-.48,-.16,.16,.48):
        profile.extend(((u-.038,1),(u-.026,.982),(u+.026,.982),(u+.038,1)))
    profile.extend(((.80,.994),(.905,.966),(.98,.88),(1,.81),(.991,.80),
                    (.994,.785),(1,.78),(.978,.717),(.95,.649),(.92,.60)))
    spin(profile,m.rubber,96)
    # Moulded bead and sidewall type share the spinning mesh. Read the wordmark
    # from outside either wheel. The back of the glyphs sits clear of the bead.
    spin([(.983,.718),(.994,.72),(.998,.725),(.985,.73)],m.rubber)
    for angle,label in ((pi/2,'TRACKLAB'),(3*pi/2,'ENDURANCE')):
        def raised(u,v):
            theta = angle+sign*.99*u
            dist = r*(.842+.058*v)
            return (x+cos(theta)*dist,y+sign*d*(1.006-.014*v),z+sin(theta)*dist)
        p.text(label,m.black,raised,1.21)
    spin([(-.93,.60),(.83,.58),(.94,.59),(1,.616),(1,.642),(.95,.654),(.91,.646)],m.rim)
    spin([(-.65,.605),(-.80,.564),(-.8,.47),(-.45,.36),(-.25,.25)],m.black,48)
    spin([(.025,.25),(.025,.5),(.145,.50),(.145,.249)],m.alloy,56)
    count = 10 if truck else 6
    if truck:
        spin([(.15,.16),(.41,.19),(.46,.29),(.34,.50),(.35,.565),(.49,.59)],m.alloy)
    else:
        key = 'Brake'+name[-2:]
        brake = Part(key,key)
        brake.box((x+.369*r,y+sign*.35*d,z),(.20*r,.14*width,.54*r),m.accent,.012,axis=1)
        for offset in (-.13,.13):
            brake.turn((x+.363*r,y+sign*.48*d,z+offset*r),axis,
                       [(0,.046*r),(.039*d,.042*r)],m.black,14)
        brake.link(scene)
    for j in range(count):
        a = tau*j/count
        def at(u,dist,t=0):
            return x+r*(dist*cos(a)-t*sin(a)),y+sign*d*u,z+r*(dist*sin(a)+t*cos(a))
        if truck:
            p.turn(at(.35,.428),axis,[(0,.095*r),(.038*d,.088*r),(.048*d,.078*r)],m.black,24)
        else:
            for branch in (-1,1):
                path = []
                for u,v,t,w in ((.67,.13,0,.063),(.76,.27,.019,.05),
                                (.94,.545,.096,.037),(.90,.597,.10,.043)):
                    path.append([at(u+du,v,branch*t+dv) for du,dv in rounded(.188,w*2,.011,1)])
                p.loft(path,m.alloy,flip=sign<0)
            for k in range(3):
                p.rod(at(.144,.455,k*.035),at(.16,.455,k*.035),.011*r,m.ink,6)
        centre = at(.50 if truck else .735,.219 if truck else .15)
        p.turn(centre,axis,[(0,r*.039),(.12*d,r*.039)],m.rim,6,smooth=False)
    if truck:
        spin([(.27,.20),(.55,.28),(.61,.275),(.63,.17),(.976,.169),(1,.154)],m.black,48)
        p.turn((x,y+.975*d*sign,z),axis,[(0,.144*r),(.035*d,.139*r)],m.alloy,36)
    else:
        p.turn((x,y+.59*sign*d,z),axis,[(0,.20*r),(.187*d,.199*r),(.227*d,.117*r)],m.black,32)
        p.turn((x,y+.80*sign*d,z),axis,[(0,.109*r),(.057*d,.097*r)],m.accent,24)
    return p.link(scene)

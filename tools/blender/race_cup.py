"""Shared Cup car tooling. Keep the approved TrackLab door and roof sections."""
from math import cos, sin, tau, pi, sqrt
from pathlib import Path
from runpy import run_path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


_here = Path(__file__).parent
parts = run_path(str(_here/'race_parts.py'))
Part, Finishes, steps, wheel = (parts[k] for k in ('Part','Finishes','steps','wheel'))


class Shell:
    """Split the subdivided body along existing panel rows, keeping split normals."""
    def __init__(self,scene,m,hatch):
        self.hatch = hatch
        self.shift = .0945 if hatch else -.0385
        self.half = 1.2895 if hatch else 1.3465
        self.track = .756 if hatch else .77868
        self.radius = .309 if hatch else .325
        self.tail = -2.014 if hatch else -2.208
        self.nose = 2.016 if hatch else 2.218
        self.floor = .135 if hatch else .108
        model = 'ClioCup' if hatch else 'M2CS'
        with bpy.data.libraries.load(str(_here/'CupCars'/(model+'.blend'))) as (src,dst):
            dst.objects = [model]
        obj, = dst.objects
        scene.collection.objects.link(obj)
        obj.data.materials.clear()
        for i in range(3):
            obj.data.materials.append(m.paint)
        for face in obj.data.polygons:
            lateral,forward,z = face.center
            if forward>.869 and abs(lateral)>(.554 if forward>1.63 else .64):
                face.material_index = 1 if lateral<0 else 2
        for md in obj.modifiers:
            if md.type=='DECIMATE':
                md.show_viewport = False
            if md.type=='SUBSURF':
                md.levels = 2
        bpy.context.view_layer.update()
        graph = bpy.context.evaluated_depsgraph_get()
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh()
        try:
            # The imported strut arches match the unladen wheel. Sweep
            # the rolled return upward into the fender with full bump,
            # continuing the same section across the front panel cut.
            for vert in mesh.vertices:
                v = vert.co
                x = v.y+self.shift
                dx = abs(x)-self.half
                radius = sqrt(dx**2+max(0.,v.z-self.radius)**2)
                weight = max(0.,min(1.,(.511-radius)/.151,(abs(v.x)-.556)/.13))
                weight = weight*weight*(3.-2.*weight)
                if not weight:
                    continue
                rise = max(0.,min(1.,(v.z-self.radius+.023)/.252))
                rise = rise*rise*(3.-2.*rise)
                v.z += weight*rise*(.058 if hatch else .049)
                # The leading end of the sill needs room for a displaced
                # front tyre in addition to the static steering section.
                if hatch and x>0 and dx<0:
                    v.y -= .044*weight*min(1.,-dx/.312)*(1.-.6*rise)
            mesh.update()
            verts = [(v.co.y+self.shift,v.co.x,v.co.z) for v in mesh.vertices]
            normals = [(v.normal.y,v.normal.x,v.normal.z) for v in mesh.vertices]
            faces = [tuple(reversed(f.vertices[:])) for f in mesh.polygons]
            self.skin = BVHTree.FromPolygons(verts,faces)
            for index,group in enumerate(('Body','CornerL','CornerR')):
                panel = Part(model+' '+group,group)
                remap = {}
                for face,ring in zip(mesh.polygons,faces):
                    if face.material_index!=index:
                        continue
                    ids = [remap.setdefault(v,len(remap)) for v in ring]
                    panel._face(ids,m.paint)
                panel.points = [verts[v] for v in remap]
                result = panel.link(scene)
                result.data.normals_split_custom_set_from_vertices([normals[v] for v in remap])
        finally:
            evaluated.to_mesh_clear()
            bpy.data.objects.remove(obj,do_unlink=True)

    def cast(self,origin,direction,depth):
        pos = self.skin.ray_cast(origin,direction)[0]
        if pos is None:
            raise ValueError(f'Cup panel outside the skin at {origin}')
        return pos-Vector(direction)*depth

    def front(self,y,z,h=.006):
        return self.cast((3,y,z),(-1,0,0),h)

    def rear(self,y,z,h=.006):
        return self.cast((-3,y,z),(1,0,0),h)

    def flank(self,s,x,z,h=.006):
        return self.cast((x+self.shift,1.3*s,z),(0,-s,0),h)

    def bonnet(self,x,y,h=.003):
        return self.cast((x+self.shift,y,1.65),(0,0,-1),h)


def band(p, surface, outline, mat, h, flip=False, resolution=5):
    """Lay a vertical band on a swept fascia from (lateral, low, high) keys."""
    rows = []
    for a,b in zip(outline,outline[1:]):
        for i in range(resolution):
            y,z0,z1 = [u+(v-u)*i/resolution for u,v in zip(a,b)]
            rows.append([surface(y,z0+(z1-z0)*v,h) for v in steps(4)])
    y,z0,z1 = outline[-1]
    rows.append([surface(y,z0+(z1-z0)*v,h) for v in steps(4)])
    p.loft(rows,mat,closed=False,caps=False,flip=not flip)


def line(p, surface, path, mat, h, radius):
    pts = []
    for left,right in zip(path,path[1:]):
        for j in range(6):
            pts.append(surface(*(a+(b-a)*j/6 for a,b in zip(left,right)),h))
    pts.append(surface(*path[-1],h))
    p.hose(pts,radius,mat,7)


def _glass(scene,m,car,rails,label):
    p = Part('Windscreens, weather seals and quarter lights')
    def rail(i,t):
        upper,lower = rails[i]
        y,z,x = (a+t*(b-a) for a,b in zip(lower,upper))
        bow = t*(1-t)*4
        if i==0:
            y,z,x = y+.019*bow,z+.03*bow,x-.038*bow
        elif i>=4:
            y,z,x = y+.035*bow,z+.015*bow,x+.035*bow
        return Vector((car.shift-x,y,z))
    def screen(s,u,t):
        x,y,z = rail(0 if s>0 else 5,t)
        crest = 1-u*u
        return x+s*crest*(.092-.027*t if s>0 else .046),u*y,z+crest*(.005+t*.028)
    for s in (-1,1):
        p.loft([[screen(s,u*2-1,t) for u in steps(34)] for t in steps(18)],
               m.glass,closed=False,caps=False,flip=s<0)
        for t in (.018,.98):
            p.hose([screen(s,u*2-1,t) for u in steps(34)],.019,m.ink,8)
    for s in (-1,1):
        def side(i,u,t):
            q = rail(i,t).lerp(rail(i+1,t),u)
            return q.x,s*q.y,q.z
        for i in range(4):
            p.loft([[side(i,u,t) for u in steps(7)] for t in steps(14)],
                   m.glass,closed=False,caps=False,flip=s<0)
            for t in (.021,.981):
                p.hose([side(i,u,t) for u in steps(7)],.017,m.ink,8)
        for j in (0,2,4):
            p.hose([side(min(3,j),int(j==4),t) for t in steps(18)],
                   .038 if j==2 else .019,m.ink,10)
        for i in range(9):
            x,y,z = side(i//5,(i%5+.45)/5,.064)
            p.rod((x,y,z),(x,y+.009*s,z),.004,m.alloy,8)
    def visor(u,v):
        return Vector(screen(1,u,v))+Vector((.008,0,.006))
    p.loft([[visor((u*2-1)*.983,t) for u in steps(38)] for t in (.774,.988)],
           m.ink,closed=False,caps=False)
    p.text(label,m.white,lambda u,v:visor(u*1.17,.878+.129*v)+Vector((.01,0,.006)))
    for s in (-1,1):
        p.wipers().hose([Vector(screen(1,.782*s-.776*s*u,.089+.066*u))+Vector((.018,0,.014))
                for u in steps(16)],.008,m.ink)
    p.link(scene)


def _cabin(scene,m,car):
    p = Part('Interior tub, cage and seat')
    h = 1.309 if car.hatch else 1.239
    y = -.295
    if car.hatch:
        p.box((.0,0,.878),(1.32,1.452,.085),m.ink,.031)
        # Rear parcel cover sits beneath the rising hatch glass.
        p.loft([[(car.shift-x,y,z-.026*(y/.684)**2) for y in
                 (-.684,-.554,-.231,0,.231,.554,.684)] for x,z in
                ((.491,.912),(.82,.942),(1.104,.982),(1.414,1.007),(1.782,1.038))],
               m.ink,caps=False,closed=False)
        p.box((.443,0,.916),(.422,1.309,.145),m.black,.041)
    else:
        p.box((-.108,0,.796),(1.216,1.402,.073),m.ink,.031)
        p.box((.295,0,.864),(.342,1.272,.128),m.black,.041)
        p.box((-1.083,0,.872),(1.038,1.391,.08),m.ink,.026)
    p.box((-.162,y,h-.211),(.183,.413,.427),m.ink,.066)
    for side in (-1,1):
        p.box((-.064,y+.079*side,1.023),(.032,.052,.319),m.accent,.009)
        p.box((-.085,y+.184*side,h-.097),(.231,.077,.131),m.ink,.022)
        p.hose([(.577,side*.653,.79),(.127,side*.519,h-.041),(.051,side*.51,h),
                (-.566,side*.512,h),(-.643,side*.554,h-.041),(-.693,side*.64,.726)],
               .019,m.alloy)
        p.rod((-.663,side*.61,.861),(-.615,-side*.526,h-.021),.022,m.alloy)
        p.rod((-.615,side*.506,h-.027),(-1.312,side*.492,.841),.021,m.alloy)
    p.rod((-.587,-.524,h-.013),(-.587,.524,h-.013),.021,m.alloy)
    p.rod((.465,y,.908),(.214,y,1.022),.041,m.black)
    p.hose([(.214-.057*sin(tau*t),y+.149*cos(tau*t),1.022+.14*sin(tau*t))
            for t in steps(34)],.015,m.ink)
    p.rod((.214,y-.149,1.022),(.214,y+.149,1.022),.014,m.black)
    p.link(scene)


def _doors(scene,m,car,number):
    p = Part('Race plates, door trim and sill guards')
    for s in (-1,1):
        def flank(x,z,h=.005):
            return car.flank(s,x,z,h)
        rear = -.373 if car.hatch else -.508
        for x in (rear,.688,*((-.847,) if car.hatch else ())):
            line(p,flank,[(x-.005,.734),(x,.505),(x+.019,.251),(x+.064,.181)],
                 m.ink,.002,.0037)
        for x in (rear+.117,*((-.742,) if car.hatch else ())):
            p.box(flank(x,.711),(.154,.025,.038),m.black,.009,axis=1)
            p.box(flank(x,.714,.016),(.119,.019,.023),m.paint,.007,axis=1)
        trim = .079 if car.hatch else 0.
        p.box((car.shift-.5*trim,s*(.866 if car.hatch else .892),car.floor+.009),
              (1.836-trim,.094,.069),m.black,.013,axis=1)
        p.box((car.shift-.5*trim,s*(.906 if car.hatch else .937),car.floor+.021),
              (1.806-trim,.014,.021),m.accent,.005)
        band(p,flank,[(-.112,.293,.736),(.389,.293,.736)],m.white,.007,s>0,14)
        band(p,flank,[(-.112,.66,.736),(.389,.66,.736)],m.ink,.011,s>0,14)
        p.text(number,m.ink,lambda u,v:flank(.138-s*.344*u,.481+.294*v,.018))
        p.text('TRACKLAB',m.white,lambda u,v:flank(.138-s*.375*u,.697+.046*v,.019))
        for j in range(3):
            x = -.771+.103*j
            rows = [[flank(x+t*.233+u*.068,.184+t*.474,.007) for u in (0,1)] for t in steps(16)]
            p.loft(rows,(m.accent,m.black,m.accent)[j],closed=False,caps=False,flip=s>0)
        p.rod((car.shift+.54,s*.726,.881),(car.shift+.51,s*.896,.945),.023,m.ink)
        p.box((car.shift+.525,s*.921,.958),(.148,.224,.117),m.accent,.039,radius=.054,n=4)
        p.box((car.shift+.448,s*.921,.958),(.012,.182,.087),m.black,.005,radius=.041)
        p.box((car.shift+.44,s*.921,.958),(.005,.161,.075),m.rim,.002,radius=.034)
    p.link(scene)


def _structure(scene,m,car):
    p = Part('Undertray, anti-intrusion beam and suspension pickups')
    p.box((car.shift,0,car.floor),((car.nose-car.tail)*.922,1.011 if car.hatch else 1.044,.051),m.ink,.017)
    for s in (-1,1):
        for end in (-1,1):
            x = end*car.half
            p.rod((x,0,car.radius),(x,s*.725,car.radius),.029,m.alloy,14)
            p.rod((x,s*.568,.212),(x,s*.473,.693),.033,m.black)
            p.rod((x-.27,s*.421,.239),(x,s*.574,.208),.024,m.black)
        # The inner wheelhouse, strut tower and cable stay with the chassis
        # when the painted outer moulding comes away.
        x = car.half
        # The inside shoulder reaches y=0.49 m under full Ackermann lock.
        # Keep the rail inboard and open the wheelhouse up to the strut cap.
        p.box((x,s*.433,.462),(.972,.067,.507),m.black,.031,axis=1,radius=.088,n=3)
        p.box((x,s*.55,.688),(.707,.075,.062),m.alloy,.013)
        p.hose([(x-.416,s*.449,.446),(x-.293,s*.554,.623),
                (x-.148,s*.552,.681),(x+.255,s*.552,.68),
                (x+.516,s*.618,.525)],.022,m.alloy)
        for i in range(-2,3):
            p.rod((x+i*.124,s*.556,.683),(x+i*.124,s*.594,.683),.012,m.ink,6)
        p.hose([(x+.061*cos(10*pi*t),s*(.55+.042*sin(10*pi*t)),.452+.18*t)
                for t in steps(48)],.006,m.accent,7)
        p.box((car.half+.247,s*.424,.319),(.805,.09,.121),m.alloy,.013)
        p.rod((car.half+.241,s*.412,.586),
              (car.half+.476,s*(.68 if car.hatch else .585),.31),.019,m.black)
        p.hose([(car.half+.302,s*.431,.523),(car.half+.481,s*.57,.411),
                (car.half+.501,s*.686,.404),(car.half+.55,s*.619,.303)],.009,m.accent)
    p.box((car.half+.547,0,.313),(.081,1.321,.102),m.black,.021)
    p.link(scene)
    q = Part('Splitter and blade','Lip')
    rows = []
    length = car.nose+car.shift
    w = .859 if car.hatch else .906
    for i in steps(48):
        u = 2*i-1
        x = length+.044-.241*u**6
        z = car.floor-.039+.014*u**4
        rows.append([(x+k,u*w,z+h) for k,h in
                     ((.0,.0),(-.016,.031),(-.317,.029),(-.334,.003),(-.042,-.011))])
    q.loft(rows,m.black,flip=True)
    q.hose([r[0] for r in rows],.007,m.accent)
    q.link(scene)


def _deform(scene,crush,separated):
    """Shorten the left crash box while keeping the arch clear of the wheel."""
    hub = next(o for o in scene.objects if o.get('race_part')=='WheelFL')
    left = min(v.co.x for v in hub.data.vertices)
    right = max(v.co.x for v in hub.data.vertices)
    centre,radius = (left+right)*.5,(right-left)*.5
    for obj in scene.objects:
        group = obj.get('race_part')
        if group not in ('Body','Lip','LampL','CornerL'):
            continue
        if group=='LampL':
            for slot in obj.material_slots:
                light = slot.material.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']
                if light.default_value>0:
                    failed = slot.material.copy()
                    bs = failed.node_tree.nodes['Principled BSDF'].inputs
                    bs['Emission Strength'].default_value = 0
                    bs['Base Color'].default_value = (.014,.019,.022,1)
                    slot.material = failed
        for vert in obj.data.vertices:
            x,y,z = vert.co
            if x<centre-.159 or y>.441:
                continue
            if obj.name.startswith('Undertray') and x<centre+.30:
                continue
            t = min(1,(x-centre+.159)/.93)
            w = t*t*min(1,(.441-y)/1.07)
            ridge = max(0,1-abs(x-centre-.362+.105*y)/.099)
            fold = max(0,1-abs(x-centre-.529+.131*y)/.079)
            v = vert.co
            v.x -= crush*w*(.913+.087*ridge)
            v.y -= crush*w*(.177+.282*ridge-.15*fold)
            v.z = max(.019,z+crush*w*(.59*ridge-.329*fold-.168))
            if v.y<-.514 and x>centre:
                v.x = max(v.x,centre+sqrt(max(0,(radius+.013)**2-(v.z-radius)**2)))
                if group in ('Lip','CornerL') and v.z<radius and centre<1.3:
                    # Roll the lower flange forward under the latch. A
                    # hanging wheel still needs room to turn in the arch.
                    v.x = max(v.x,centre+.354+.06*(v.x-centre-.354))
        obj.data.update()


def complete(scene,m,car,rails,label,number):
    _glass(scene,m,car,rails,label)
    _cabin(scene,m,car)
    _doors(scene,m,car,number)
    _structure(scene,m,car)
    end = car.nose+car.shift
    pivots = dict(CornerL=(car.half,-.74,.411),CornerR=(car.half,.74,.411),
                  LampL=(end-.066,-.632,.535),LampR=(end-.066,.632,.535),
                  Lip=(end-.13,0,car.floor-.022))
    for key in ('FL','FR','RL','RR'):
        pos = (car.half if key[0]=='F' else -car.half,
               -car.track if key[1]=='L' else car.track,car.radius)
        pivots['Wheel'+key] = pos
        wheel(scene,m,'Wheel'+key,pos,car.radius,.215 if car.hatch else .254)
    return {'pivots':pivots,'deform':_deform}

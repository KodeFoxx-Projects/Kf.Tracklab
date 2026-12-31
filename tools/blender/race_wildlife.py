"""Original wayside wildlife for the TrackLab race exporter.

Run race_export.py -- Wildlife in background Blender. Measurements below are
centimetres, relative to ground level between the feet. The wing sets are
alternatives. Show JackdawFolded on the perch and JackdawL/R in flight.

The Wildlife Trusts' British adult reference dimensions are 33–34 cm from
bill to tail and 70 cm wingspan for the jackdaw. The Eurasian beaver measures
70–100 cm from nose to rump, with another 30–40 cm of tail.
https://www.wildlifetrusts.org/wildlife-explorer/birds/crows-and-shrikes/jackdaw
https://www.wildlifetrusts.org/wildlife-explorer/mammals/beaver
"""
from math import cos, sin, pi
from random import Random

import bpy
from mathutils import Vector


def interpolate(rows, steps):
    """Interpolate irregular anatomy stations without resampling the endpoints."""
    for i, b in enumerate(rows[:-1]):
        a, c, d = rows[max(0,i-1)], rows[i+1], rows[min(i+2,len(rows)-1)]
        for j in range(steps):
            t = j/steps
            yield tuple(q + .5*t*((r-p)+t*((2*p-5*q+4*r-s)+t*(3*(q-r)+s-p)))
                        for p,q,r,s in zip(a,b,c,d))
    yield rows[-1]


class Part:
    def __init__(self, name, pivot=(0,0,0)):
        self.name = name
        self.pivot = tuple(c*.01 for c in pivot)
        self.points, self.faces, self.coatings = [], [], []

    def sweep(self, material, stations, sides=8, steps=1, across=(0,1,0)):
        """Taper a closed cross section along a spine with a stable lateral axis."""
        stations = list(interpolate(stations,steps))
        centres = [Vector(s[:3]) for s in stations]
        start = len(self.points)
        ref = Vector(across)
        for j,(centre,entry) in enumerate(zip(centres,stations)):
            along = (centres[min(j+1,len(centres)-1)]-centres[max(0,j-1)]).normalized()
            axis = ref if abs(along.dot(ref.normalized())) < .99 else Vector((0,0,1))
            if not ref.length:
                axis = Vector((-along.y,along.x,0))
            normal = along.cross(axis).normalized()
            width = normal.cross(along)*max(.002,entry[3])
            depth = normal*max(.002,entry[-1])
            for i in range(sides):
                angle = 2*pi*i/sides
                self.points.append((centre+width*cos(angle)+depth*sin(angle))*.01)
                if j:
                    u = start+j*sides+i
                    v = start+j*sides+(i+1)%sides
                    self.faces.append((u-sides,v-sides,v,u))
        self.faces += [tuple(reversed(range(start,start+sides))),
                       tuple(range(len(self.points)-sides,len(self.points)))]
        self.coatings.extend([material]*(len(self.faces)-len(self.coatings)))

    def oval(self, material, centre, radii, sides=12, rings=8):
        x,y,z = centre
        a,b,c = radii
        self.sweep(material,[(x-a*cos(t*pi/rings),y,z,b*sin(t*pi/rings),c*sin(t*pi/rings))
                             for t in range(rings+1)],sides)

    def coat(self, base, colours, levels, length, seed, axis=(-1,0,-.4)):
        """Root tapered guard hairs or contour feathers in the lofted skin."""
        rng = Random(seed)
        direction = Vector(axis)
        skin = [f for f,coat in zip(self.faces,self.coatings) if coat==base and len(f)==4
                and (self.points[f[0]]-self.points[f[1]]).length>.0009]
        for face in skin:
            a,b,c,d = [self.points[i] for i in face]
            normal = (b-a).cross(d-a).normalized()
            tangent = direction-normal*direction.dot(normal)
            if tangent.length<.23:
                continue
            tangent.normalize()
            lateral = normal.cross(tangent)
            for _ in range(levels):
                u,v = rng.random(),rng.random()
                p = a.lerp(b,u).lerp(d.lerp(c,u),v)
                reach = rng.uniform(.41,1)*length*.01
                height = rng.uniform(.018,.056)*reach
                width = rng.uniform(.034,.12)*reach
                grain = tangent+lateral*rng.uniform(-.28,.28)
                offset = p+normal*height+grain*(.23*reach)
                n = len(self.points)
                self.points.extend((p-normal*height,offset-lateral*width,
                                    p+normal*(height*.65)+grain*reach,offset+lateral*width))
                self.faces.extend(((n,n+1,n+2),(n,n+2,n+3)))
                self.coatings.extend([rng.choice(colours)]*2)

    def finish(self,scene,materials):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.points,[],self.faces)
        mesh.update()
        slots = {key:i for i,key in enumerate(dict.fromkeys(self.coatings))}
        for key in slots:
            mesh.materials.append(materials[key])
        for poly,key in zip(mesh.polygons,self.coatings):
            poly.material_index = slots[key]
            poly.use_smooth = True
        obj = bpy.data.objects.new(self.name,mesh)
        obj['race_pivot'] = self.pivot
        scene.collection.objects.link(obj)
        return obj


def feather(part,colour,start,tip,width,bow,axis,shaft=False):
    """Slightly arched vane, broad before the tip, with a raised rachis."""
    a,b = Vector(start),Vector(tip)
    def at(t):
        return a.lerp(b,t)+Vector(bow)*(4*t*(1-t))
    part.sweep(colour,[(*at(t),width*w,.088*w) for t,w in
                       ((0,.17),(.28,.77),(.58,1),(.85,.76),(.965,.55),(1,.093))],6,across=axis)
    if shaft:
        part.sweep('Quill',[(*(at(t)+Vector((0,0,.068))),.044*(1-t)) for t in (0,.25,.5,.75,.93)],
                   4,across=axis)


def jackdaw():
    body = Part('Jackdaw')
    folded = Part('JackdawFolded')
    # Rump, breast, throat and the characteristic pewter nape of an adult bird.
    body.sweep('Breast',[(-10,0,8.5,.5,.58),(-6,0,9.6,3.3,2.52),(-1.5,0,10.45,4.27,4.68),
                (2.3,0,11.4,4.24,4.75),(5.2,0,13.2,3.44,3.41),(6.1,0,15.2,2.7,2.65),
                (6.2,0,17,2,1.3)],20,4)
    body.sweep('Nape',[(2.4,0,12.4,2.9,2.65),(3.48,0,15.4,3.4,3.59),
               (4.38,0,17.8,3.32,3.59),(5.1,0,19.65,2.52,2.86),(5.6,0,20.8,.26,.7)],20,4)
    body.sweep('Crown',[(6.2,0,13.66,1.43,1.42),(6.31,0,15.9,2.46,2.64),
               (6.33,0,18,3.08,3.31),(6.13,0,19.92,2.93,3.25),
               (5.77,0,21.42,1.82,2.24),(5.75,0,22,.14,.15)],20,4)
    body.sweep('Horn',[(8.14,0,18.3,1.4,.78),(9.74,0,18.53,1.19,.74),
               (11.7,0,18.27,.68,.49),(13.1,0,17.92,.17,.19),(13.28,0,17.62,.05,.04)],12,3)
    body.sweep('Jet',[(8.16,0,17.66,1.46,.56),(9.9,0,17.6,1.06,.4),
               (11.3,0,17.55,.61,.24),(13.04,0,17.63,.085,.064)],10,2)
    for i in range(9):
        m = i-4
        feather(body,'Slate' if i%2 else 'Crown',(-4.3,m*.37,10.3-.1*abs(m)),
                (-18+.128*m*m,m*.76,6.35-.051*abs(m)),1.08,(0,0,.38),(0,1,0),True)
    wings = []
    for s,side in ((-1,'L'),(1,'R')):
        body.oval('Jet',(7.54,s*2.65,18.93),(.652,.296,.617))
        body.oval('Iris',(7.63,s*2.87,18.95),(.444,.138,.427))
        body.oval('Jet',(7.68,s*2.958,18.95),(.269,.114,.28))
        body.oval('Iris',(7.785,s*3.053,19.071),(.064,.034,.057),8,5)
        body.oval('Jet',(10.1,s*1.028,18.78),(.365,.125,.116),8,5)
        for i in range(7):
            feather(body,'Nape' if i%2 else 'Quill',(4.42+i*.31,s*2.8,17.9),
                    (1.05+i*.61,s*(2.88+.12*sin(i)),14.7-.16*i),.43,
                    (0,s*.54,0),(1,0,-.55))
        # Tarsus and three forward toes opposed by the hooked rear toe.
        body.oval('Breast',(-.3,s*2.19,7.14),(1.58,1.34,2.66))
        folded.sweep('Horn',[(.24,s*2,6.6,.45),(-1.05,s*2.3,4.2,.31),
                   (-1.06,s*2.33,3.97,.335),(-.17,s*2.54,.59,.22),(.26,s*2.56,.36,.25)],8,2)
        for k in (-1,0,1,2):
            x = -2.29 if k==2 else 3.24-.6*abs(k)
            y = s*(2.52+(.2 if k==2 else 1.53*k))
            folded.sweep('Horn',[(.01,s*2.54,.35,.195),(x*.54,.5*(y+s*2.54),.19,.116),
                       (x*.9,y,.26,.126),(x,y,.06,.03)],6,2)
        # Tucked claws are nestled against the belly in both poses.
        for i in range(-1,2):
            body.sweep('Horn',[(-.52,s*2.11,5.87,.161),(-2.41,s*(1.72+.21*i),6.31,.126),
                       (-4.2+i*.23,s*(1.75+.29*i),7.11,.055)],5,2)
        folded.sweep('Slate',[(3.12,s*2.87,14.4,.31,.51),(1,s*3.49,13,1.35,2.52),
                     (-3.38,s*3.89,11.85,1.42,2.85),(-8,s*3.08,10.38,.85,1.96),
                     (-13.9,s*1.47,8.27,.28,.39)],14,3)
        for i in range(9):
            feather(folded,'Crown' if i%2 else 'Slate',(-2.2,s*4.43,9.92+i*.49),
                    (-12.51-.48*i,s*(2.9-.243*i),7.29+.175*i),.69,
                    (0,s*1.02,-.31),(0,-s*.28,1))
        for row in range(2):
            for i in range(7):
                feather(folded,'Slate' if i%3 else 'Quill',(2.4-3*row,s*3.38,11.85+i*.49),
                        (-3.69-3.68*row-.37*i,s*(5.17-.52*row-.066*(i-2)**2),9.48+i*.65-row*.72),
                        .63,(0,s*.72,.33),(0,-s*.3,1))
        wing = Part('Jackdaw'+side,(1,s*3.5,13))
        wing.sweep('Slate',[(1,s*2.04,13,3.71,1.7),(.86,s*7.4,13.26,3.91,1.18),
                   (1.77,s*13.4,14.3,3.52,.88),(2.47,s*17.9,14.45,2.6,.61),
                   (1.12,s*23.5,13.71,.66,.29)],12,3,(1,0,0))
        # Broad secondaries merge into slotted, splayed primary tips.
        for i in range(9):
            t = i/8
            feather(wing,'Crown' if i%3 else 'Slate',(1,s*(3.28+13.34*t),13.3+.89*t),
                    (-9.94-.73*sin(t*pi),s*(3+15.6*t),12.39+.6*t),1.85,
                    (0,s*.56,.65),(0,1,0),True)
        for i,(x,y) in enumerate([(-10.6,20.6),(-10.15,23.4),(-9.44,26.21),(-8.66,28.96),
                        (-7.23,31.29),(-5.32,33.39),(-3.06,34.2),(-.35,33.75),(1.62,31.62),(2.6,28.34)]):
            feather(wing,'Crown' if i%3 else 'Slate',(.21+.28*i,s*(14.9+.43*i),14.45),
                    (x,s*y,12.62-.13*i),1.5,(1.13,s*.16,.57),(0,0,0),True)
        for i in range(11):
            feather(wing,'Slate' if i%3 else 'Quill',(2.44,s*(4+i*1.53),14.18+.075*i),
                    (-4.65+i*.43,s*(4.23+i*2.24),13.46+.47*sin(i*.36)),1.54,
                    (0,s*.3,.69),(0,0,0))
        # Adjust the outboard reach only, leaving both shoulder joints fixed.
        reach = max(abs(p.y) for p in wing.points)
        for point in wing.points:
            point.y = s*.035+(point.y-s*.035)*(.35-.035)/(reach-.035)
        wings.append(wing)
    body.coat('Breast',('Breast','Breast','Slate'),2,1.64,122)
    body.coat('Crown',('Crown','Crown','Slate'),1,.7,223)
    body.coat('Nape',('Nape','Nape','Quill'),2,1.24,904,(-.41,0,-1))
    folded.coat('Slate',('Slate','Slate','Crown'),1,1.74,207)
    return [body,folded,*wings]


def beaver():
    body = Part('Beaver')
    head = Part('BeaverHead',(24,0,22))
    tail = Part('BeaverTail',(-26,0,11))
    rng = Random(2604)
    body.sweep('Fur',[(-30,0,13,1.9,2.1),(-26,0,14.4,8.5,8.1),
               (-18,0,16.3,13.3,12.9),(-9,0,16.72,14.4,13.71),
               (1.3,0,16.08,13.33,12.69),(10,0,15.77,12.22,11.65),
               (18,0,16.67,10.17,10.56),(25.2,0,19.36,8.02,8.73),
               (29,0,19.77,3.8,4.52)],26,4)
    body.coat('Fur',('Fur','Fur','Guard','Down'),6,3.98,2604)
    head.sweep('Fur',[(19,0,19.45,3.45,5.17),(23,0,20.31,8.21,8.3),
               (27.8,0,20.7,9.4,8.69),(33.2,0,20.9,8.11,7.66),
               (37.5,0,20.12,6.54,5.77),(41.16,0,19.17,4.68,3.89),
               (43,0,19.08,2.56,2.63)],20,4)
    head.coat('Fur',('Fur','Guard','Down'),4,1.77,2704)
    head.oval('Guard',(38.73,0,15.72),(3.68,5.31,2.36))
    head.oval('Snout',(42.51,0,21.14),(2.12,3.49,1.86))
    for s in (-1,1):
        head.oval('Jet',(44.16,s*1.48,21.48),(.52,.92,.66))
        head.oval('Muzzle',(40.64,s*2.88,18.55),(3.47,3.36,2.92))
        head.sweep('Enamel',[(42.21,s*.744,17.4,.732,.75),
                   (42.54,s*.756,16,.703,.56),(42.13,s*.756,14.91,.677,.33)],8,2)
        head.oval('Snout',(34.97,s*6.58,23.26),(1.39,.75,1.12))
        head.oval('Jet',(35.19,s*6.87,23.34),(.964,.72,.95))
        head.oval('Iris',(35.74,s*7.42,23.7),(.119,.095,.113),7,4)
        head.oval('Fur',(26.6,s*7.65,26.01),(1.85,1.42,2.18))
        head.oval('Snout',(27.04,s*8.46,26.3),(1.17,.832,1.58))
        head.oval('Guard',(27.6,s*8.96,26.07),(.619,.593,.82))
        for i in range(9):
            z = 17.4+i*.35
            x = rng.uniform(40.9,43.04)
            head.sweep('Whisker',[(x,s*4.62,z,.073),(x+.18,s*8.82,z+.43,.051),
                       (x-rng.uniform(.15,5.8),s*rng.uniform(11,15),z+(i-4)*.3+rng.uniform(-.3,.3),.007)],4,2,(1,0,0))
    # A scaly paddle, with raised lozenges restricted to its upper face.
    paddle = [(-24,0,12,4,3.56),(-29,0,8.31,5.55,3.2),(-33,0,4.91,6.25,2.24),
              (-39,0,3.08,7.47,1.92),(-47,0,1.92,7.2,1.67),(-53,0,1.38,4.93,1.2),
              (-56,0,.96,2.19,.76),(-56.8,0,.72,.33,.31)]
    tail.sweep('Paddle',paddle,20,4)
    for j,(x,_,z,w,h) in enumerate(list(interpolate(paddle,6))[11:-4]):
        for k in range(-4,5):
            y = (k+.5*(j%2))*1.56
            if abs(y)>.88*w:
                continue
            top = z+h*(1-(y/w)**2)**.5
            tail.sweep('Scute',[(x-.69,y,top-.24,.036,.03),
                       (x,y,top-.013,.714,.14),(x+.81,y,top-.058,.07,.07)],4)
    legs = []
    for s,side in ((-1,'L'),(1,'R')):
        for front,x in [('F',17),('R',-17)]:
            hind = front=='R'
            leg = Part('Beaver'+front+side,(x,s*10,12))
            size = 1.36 if hind else 1
            leg.sweep('Fur',[(x,s*9,17,3.88*size,4.47*size),
                      (x+.72,s*10,11.87,3.37*size,4.74*size),
                      (x-1.11,s*11.02,6.53,2.52*size,2.85*size),
                      (x-.32,s*11.22,2.58,1.61*size,1.7*size)],14,3)
            leg.sweep('Paddle',[(x-1,s*11.1,4,1.44*size),
                      (x-.5,s*11.5,1.77,1.56*size,1.21),
                      (x+2.18,s*12.01,1.21,2.22*size,.99),
                      (x+3.46*size,s*12.22,.81,2.34*size,.54)],10,2)
            for i in range(-2,3):
                length = (6-.42*i*i)*size
                y = s*(12.42+1.32*i*size+(1.54 if hind else 0))
                leg.sweep('Paddle',[(x+1.58,s*(12+i*.72),1.02,.68),
                          (x+length*.76,y,.62,.56),(x+length,y,.49,.351)],7,2)
                leg.sweep('Snout',[(x+length-.24,y,.68,.297),(x+length+.43,y,.47,.216),
                          (x+length+.91,y,.047,.046)],5)
                if hind and i<2:
                    leg.sweep('Paddle',[(x+2,s*(12+i*.72),.87,1.5,.51),
                              (x+length*.78,y+.74*s,.46,1.09,.21)],6)
            # Compress the soft pads where the stance contacts the ground.
            for point in leg.points:
                if point.z<.008:
                    point.z = .008*((point.z+.012)/.02)**2
            leg.coat('Fur',('Fur','Guard','Down'),2,2.14,2804,(-.3,0,-1))
            legs.append(leg)
    return [body,head,tail,*legs]


def build(scene):
    materials = {}
    for key, colour, rough in (
            ('Breast',(.033,.039,.049),.63), ('Nape',(.115,.131,.146),.59),
            ('Crown',(.012,.014,.026),.58), ('Slate',(.021,.03,.046),.56),
            ('Quill',(.059,.071,.089),.52), ('Horn',(.029,.03,.033),.37),
            ('Jet',(.004,.003,.006),.16), ('Iris',(.63,.795,.87),.26),
            ('Fur',(.079,.033,.016),.63), ('Guard',(.107,.049,.024),.55),
            ('Down',(.055,.023,.011),.71),
            ('Snout',(.022,.012,.009),.33), ('Muzzle',(.187,.092,.047),.64),
            ('Enamel',(.41,.172,.042),.38), ('Whisker',(.25,.191,.117),.66),
            ('Paddle',(.04,.023,.017),.51), ('Scute',(.056,.035,.027),.44)):
        mat = bpy.data.materials.new(key)
        mat.use_nodes = True
        shader = mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = (*colour,1.)
        shader.inputs['Roughness'].default_value = rough
        materials[key] = mat
    return [part.finish(scene,materials) for part in (*jackdaw(),*beaver())]

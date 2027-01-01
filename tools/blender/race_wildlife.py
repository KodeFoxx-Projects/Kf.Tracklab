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


def vane(part,colour,curve,normal,width,tip=.12,camber=.08,shaft=False):
    """Asymmetric flight vane. The broad web overlaps the next remex."""
    edge, spine = [], []
    for t,r in ((0,.19),(.22,.67),(.49,1.),(.74,.97),(.91,.67),(.98,.37),(1.,tip)):
        point = curve(t)
        along = (curve(min(t+.015,1.))-curve(max(t-.015,0.))).normalized()
        cross = along.cross(normal).normalized()
        face = cross.cross(along)
        ridge = point+face*camber*r
        i = len(part.points)
        for q in (-.83,0.,1.17):
            z = ridge if q==0 else point+cross*(width*q*r)-along*(camber*abs(q)*r)
            part.points.append(z*.01)
        if edge:
            part.faces.extend([(i-3,i-2,i+1,i),(i-2,i-1,i+2,i+1)])
            part.coatings.extend((colour,colour))
        edge.append(i)
        spine.append(ridge)
    # Fine, oblique barb groups follow the actual outer web. They taper
    # toward the rachis and break up the regular spacing under grazing light.
    if shaft:
        for j in (2,3,4):
            for side in (0,2):
                back,front = edge[j-1],edge[j]
                base,tip = part.points[back+1],part.points[front+1]
                end = part.points[front+side]
                t = .3+.16*sin(.7*edge[0]+j*1.7)
                start = base.lerp(tip,t)
                delta = (tip-base).normalized()*.00033
                outer = tip.lerp(end,.88)
                h = len(part.points)
                rise = normal*.00017
                part.points.extend([start+rise,start+rise+delta,outer+rise])
                part.faces.append((h,h+1,h+2) if side==2 else (h+2,h+1,h))
                part.coatings.append('Breast' if colour=='Slate' else 'Slate')
    if shaft:
        for i,p in enumerate(spine[:-1]):
            n = len(part.points)
            cross = (part.points[edge[i]+2]-part.points[edge[i]]).normalized()
            delta = (.036-i*.005)*cross
            part.points.extend([(.01*(p+normal*.011-delta)),(.01*(p+normal*.011+delta))])
            if i:
                part.faces.append((n-2,n-1,n+1,n))
                part.coatings.append('Quill')


def head_and_breast(body,rng):
    # A single loft from keel to forehead. Each station gives its height,
    # posterior / anterior limits and lateral radius, in centimetres.
    profile = [(5.1,-2.,-.3,.63),(5.62,-4.88,2.4,2.69),(6.65,-7.55,5.12,3.7),
               (8.35,-10.51,7.05,4.56),(9.7,-9.41,7.98,4.71),(11.3,-7.02,8.63,4.55),
               (12.74,-4.12,8.76,4.03),(14.28,-1.03,8.59,3.51),(15.96,.28,9.12,3.3),
               (17.18,.72,9.81,3.33),(18.53,1.16,10.05,3.24),(19.65,1.96,9.66,2.95),
               (20.55,3.38,8.6,2.17),(21.03,4.64,7.55,1.09),(21.13,5.65,6.52,.38)]
    data = list(interpolate(profile,8))
    def skin(v,a):
        q = min(len(data)-1.001,max(0.,8.*v))
        k = int(q)
        z,back,front,w = [b+(c-b)*(q-k) for b,c in zip(data[k],data[k+1])]
        return Vector((.5*(back+front+(front-back)*cos(a)),w*sin(a),z))
    def colour(p,jitter):
        x,y,z = p
        if z>18.62+.23*(5.2-x)+jitter or x>6.+.42*(17.8-z)+jitter and z>14.+jitter:
            return 'Crown'
        if z>13.7+.17*(x-3.8)+jitter:
            return 'Nape' if z>15.1+jitter else 'Quill'
        return 'Breast'
    for k in range(43):
        for i in range(36):
            a = i*2*pi/36
            p = skin(k/3.,a)
            n = len(body.points)
            body.points.append(p*.01)
            if k:
                m = n+1 if i<35 else n-35
                body.faces.append((n-36,m-36,m,n))
                body.coatings.append(colour(p,0.))
    body.faces.extend((tuple(reversed(range(36))),tuple(range(len(body.points)-36,len(body.points)))))
    body.coatings.extend(('Breast','Crown'))
    # Short velvet on the face, silver neck hackles and broad overlapping
    # breast contour feathers. Tip exposure falls off toward the crown.
    for j in range(45):
        v = .26+j*.30
        count = int(38+28*sin(min(1.,v/13.7)*pi))
        for i in range(count):
            angle = 2*pi*(i+rng.random())/count
            height = v+rng.uniform(-.13,.13)
            root = skin(height,angle)
            x,y,z = root
            if (x-8.08)**2+(z-18.52)**2 < .26: continue
            if z<7 and x<-6: continue
            hand = 1 if y>0 else -1
            crest = z>19.
            along = rng.uniform(.41,1.04) if not crest else rng.uniform(.26,.64)
            drift = hand*(rng.uniform(.10,.29) if crest else .114+rng.uniform(-.06,.08))*abs(sin(angle))
            half = rng.uniform(.51,1.09)*pi/count
            tone = colour(root,rng.uniform(-.38,.38))
            if tone=='Nape' and rng.random()<.21: tone='Quill'
            if tone=='Quill' and rng.random()<.33: tone='Breast'
            if tone=='Breast' and rng.random()<.26: tone='Slate'
            if tone=='Crown' and rng.random()<.14: tone='Slate'
            for step,(t,spread,rise) in enumerate(((0,.3,-.03),(.52,1.,.013),(.96,.24,.017))):
                b = angle+t*drift
                h = height-t*along
                for m in (-1,0,1):
                    theta = b+half*spread*m
                    u = h-(rng.uniform(.025,.081) if step==2 and m==0 else 0)
                    here = skin(u,theta)
                    da = skin(u,theta+.01)-skin(u,theta-.01)
                    dh = skin(u+.02,theta)-skin(u-.02,theta)
                    lift = (rise+.011*(1-abs(m)))*min(1.,max(.45,along))
                    body.points.append((here+da.cross(dh).normalized()*lift)*.01)
                if step:
                    n = len(body.points)-3
                    body.faces.extend(((n-3,n,n+1,n-2),(n-2,n+1,n+2,n-1)))
                    body.coatings.extend((tone,tone))


def bill_and_eyes(body,rng):
    body.sweep('Horn',[(8.22,0,17.92,1.41,.84),(9.71,0,17.99,1.27,.91),
               (11.54,0,17.93,.84,.68),(13.17,0,17.52,.31,.31),
               (13.65,0,17.16,.093,.13),(13.67,0,17.04,.024,.038)],16,3)
    body.sweep('Crown',[(8.1,0,16.91,1.52,.71),(9.74,0,16.94,1.18,.47),
               (11.77,0,17.025,.75,.29),(13.38,0,17.11,.098,.084)],14,3)
    for s in (-1,1):
        # The cornea is slightly convex. Its catchlight comes from the sky.
        c = Vector((8.08,s*2.8,18.52))
        face = Vector((.36,s*.93,.014)).normalized()
        side = Vector((.95,-s*.315,.125)).normalized()
        up = Vector((-.115,s*.04,1.)).normalized()
        for k,(r,h,m) in enumerate(((.624,-.10,'Crown'),(.518,.052,'Horn'),(.445,.093,'Crown'),
                                 (.347,.121,'Crown'),(.288,.149,'Iris'),(.224,.164,'Iris'),
                                 (.19,.178,'Jet'),(.022,.18,'Jet'))):
            for i in range(24):
                t = 2.*pi*i/24
                pt = c+side*(r*cos(t))+up*(r*(.83 if k<4 else .946)*sin(t))+face*h
                n = len(body.points)
                body.points.append(pt*.01)
                if k:
                    v = n+1 if i<23 else n-23
                    f = (n-24,v-24,v,n)
                    body.faces.append(f if s<0 else tuple(reversed(f)))
                    body.coatings.append('Pewter' if m=='Iris' else m)
        body.oval('Jet',tuple(c+face*.15),(.202,.063,.193),10,5)
        for j in (-1,1):
            lid=[]
            for i in range(9):
                f = -1.+i*.25
                pt = c+side*(.56*f)+up*(j*(1.-f*f)**.72*(.285 if j==1 else .328))+face*.128
                lid.append((*pt,.026+(.045 if j==1 else .018)*(1.-f*f)))
            body.sweep('Crown',lid,6,1)
        body.oval('Jet',(10.76,s*.908,18.34),(.28,.11,.084),10,5)
        for k in range(17):
            t = k/16
            x = 9.91+.49*t
            body.sweep('Crown',[(x-.91,s*1.07,18.28+.58*t,.069),
                       (x-.36,s*(1.17-.43*t),18.21+.53*t,.034),
                       (x+rng.uniform(-.16,.33),s*(1.19-.47*t),18.16+.42*t,.008)],4)
        body.sweep('Jet',[(8.85,s*1.35,17.21,.045),(10.1,s*1.16,17.15,.04),
                   (11.67,s*.795,17.23,.032),(13.39,s*.144,17.12,.019)],6,2)
        for i in range(19):
            u = (i+rng.uniform(-.33,.33))/18
            h = 17.24+u*1.52
            body.sweep('Crown',[(8.65,s*(1.55-.22*u),h,.068),
                       (9.74,s*(1.32-.46*u*u),h-.05,.055),
                       (10.46+rng.uniform(-.43,.67),s*(1.13-.46*u*u),h-rng.uniform(.09,.26),.009)],4)


def feet(body,folded,s):
    body.oval('Breast',(-.87,s*2.11,6.39),(1.67,1.29,1.89))
    folded.sweep('Horn',[(-.53,s*2.,6.32,.42),(-1.57,s*2.25,4.7,.295),
                 (-1.6,s*2.33,4.22,.336),(-1.41,s*2.35,3.94,.256),
                 (-.37,s*2.47,.74,.19),(-.12,s*2.54,.41,.267)],10,2)
    for j in range(11):
        t = j/11
        x,y,z = -1.35+1.065*t,s*(2.34+.16*t),3.88-3.15*t
        folded.sweep('Crown',[(x,y,z,.222-.026*t),(x+.028,y,z-.076,.23-.025*t)],7)
    for k in (-1,0,1,2):
        x = -2.63 if k==2 else 3.63-.77*abs(k)
        y = s*(2.52+(.39 if k==2 else 1.63*k))
        f = -1 if k==2 else 1
        toe = [(-.12,s*2.52,.39,.189)]
        for t in (.23,.43,.66,.85,1.):
            toe.append((x*t,2.52*s+(y-s*2.52)*t,.173+.085*abs(cos(t*10.)),.191-.074*t))
        folded.sweep('Horn',toe,7,2)
        folded.sweep('Crown',[(x*.88,y,.23,.124),(x,y,.296,.136),(x+.289*f,y,.246,.093),
                              (x+.512*f,y,.061,.018)],7,2)


def wingtip(wing,rng,s):
    # Broad secondary curtain and slotted primaries, each with a separate
    # fine rachis, curved leading edge and asymmetric overlapping webs.
    up = Vector((0,0,1))
    for i in range(10):
        t = i/9
        a = Vector((2.1,s*(3.25+13.8*t),13.58+.77*t))
        b = Vector((-9.59-1.11*sin(t*pi)+rng.uniform(-.2,.2),s*(1.59+17.52*t),12.24+.52*t))
        bow = Vector((0,s*.42,.97))
        vane(wing,'Crown' if i%3 else 'Slate',lambda u:a.lerp(b,u)+bow*4*u*(1-u),up,1.59,.23,.095,True)
    outer = [(-10.,20.18),(-9.81,22.7),(-9.18,25.2),(-8.57,27.56),(-7.6,30.23),
             (-6.2,32.96),(-4.22,34.41),(-1.58,34.64),(.94,33.15),(2.09,29.8)]
    for i,(x,y) in enumerate(outer):
        a = Vector((.05+.31*i,s*(14.3+.59*i),14.45+.03*i))
        b = Vector((x,s*y,12.41-.19*i+.49*sin(.77*i)))
        bow = Vector((.42+.173*i,s*.08,1.31-.042*i))
        vane(wing,'Crown' if i%4 else 'Slate',lambda u:a.lerp(b,u)+bow*4*u*(1-u),up,
             1.52-.031*i,.082 if i>4 else .16,.114,True)
    wing.sweep('Slate',[(.23,s*1.9,13.,3.59,1.54),(.59,s*7.4,13.4,3.78,1.26),
               (1.55,s*13.4,14.18,3.4,.84),(2.47,s*17.9,14.47,2.66,.61),
               (1.24,s*23.69,13.69,1.36,.317),(1.18,s*26.73,12.61,.12,.08)],12,4,(1,0,0))
    for row in range(3):
        for i in range(14):
            t = (i+.4*row+rng.uniform(-.17,.17))/14.
            a = Vector((2.58+1.95*sin(t*pi)-row*.42,s*(3.16+t*18.77),13.87+1.13*sin(t*2.35)))
            b = Vector((-.93-2.37*row+2.42*t+rng.uniform(-.41,.41),s*(3.17+t*(20.9+row*1.48)),
                        14.94-.49*row+.55*sin(t*pi)-1.47*t*t))
            bow = Vector((.18,s*.11,.28+rng.uniform(-.07,.07)))
            vane(wing,'Slate' if rng.random()<.72 else 'Breast',
                 lambda u:a.lerp(b,u)+bow*4*u*(1-u),up,.91+.102*row,.21,.076)
    reach = max(abs(p.y) for p in wing.points)
    for point in wing.points:
        point.y = s*.035+(point.y-s*.035)*(.35-.035)/(reach-.035)


def jackdaw():
    rng = Random(2604352)
    body = Part('Jackdaw')
    folded = Part('JackdawFolded')
    head_and_breast(body,rng)
    bill_and_eyes(body,rng)
    # Undertail coverts support the twelve overlapping rectrices. The
    # convex fan exposes their edges in profile as well as from above.
    body.sweep('Crown',[(-6.48,0,9.,2.8,.82),(-11.12,0,8.13,3.51,.64),
              (-16.74,0,6.55,3.16,.41),(-18.91,0,5.88,1.82,.18),
              (-19.29,0,5.78,.41,.068)],12,2)
    for i in range(12):
        t = (i-5.5)/5.5
        a = Vector((-4.3,t*1.84,10.14))
        b = Vector((-19.47+1.63*t*t,t*3.89,6.19-.86*t*t))
        bow = Vector((.0,.07*t,.49))
        vane(body,'Slate' if i%3==0 else 'Crown',lambda u:a.lerp(b,u)+bow*4*u*(1-u),
             Vector((0,.36*t,1.)).normalized(),1.14,.36,.15,True)
    wings = []
    for s,side in ((-1,'L'),(1,'R')):
        feet(body,folded,s)
        folded.sweep('Slate',[(3.58,s*2.51,13.6,.89,1.29),(1.57,s*3.22,12.63,1.27,2.38),
                 (-2.72,s*3.45,11.8,1.24,2.56),(-6.34,s*3.05,10.74,1.28,2.1),
                 (-10.9,s*1.89,9.49,.47,1.17),(-15.84,s*1.03,7.87,.15,.147)],16,3)
        face=Vector((0,s,0))
        for i in range(10):
            t=i/9.
            a=Vector((-.38,s*(4.21-.56*t),10.03+4.57*t))
            b=Vector((-13.97-3.39*t,s*(2.43-1.49*t),6.77+1.61*t))
            bow=Vector((0,s*(1.54-.68*t),-.14+.28*t))
            vane(folded,'Crown' if i%4 else 'Slate',lambda u:a.lerp(b,u)+bow*4*u*(1-u),face,.64,.18,.095,i%3==2)
        for row in range(3):
            for i in range(10):
                t = (i+rng.uniform(.0,.35))/10
                a = Vector((3.43-1.71*row,s*(3.23+.72*row-.37*t),11.09+3.19*t-.29*row))
                b = Vector((-2.54-2.75*row-3.71*t,s*(5.03-.41*row-2.11*(t-.31)**2),
                            9.18+4.62*t-.52*row+rng.uniform(-.28,.28)))
                bow=Vector((0,s*(.63+.095*row),.45-.49*t))
                vane(folded,'Slate' if rng.random()<.73 else 'Breast',lambda u:a.lerp(b,u)+bow*4*u*(1-u),
                     face,.53+rng.uniform(-.084,.075),.14,.073,False)
        # Follow the outer flank over the shoulder and settle the lesser
        # coverts onto it. Reduce the chord and shaft width toward the neck.
        for row in range(3):
            for i in range(12):
                h = (i+rng.uniform(.09,.71))/12
                x = 4.62-1.92*row-.72*h*h+rng.uniform(-.26,.21)
                y = 4.57-.14*row-2.1*(h-.32)**2
                a = Vector((x,s*(y-1.42+.54*row),11.13+3.24*h))
                b = Vector((x-2.82-1.64*h,s*(y+.385),9.81+4.56*h+rng.uniform(-.22,.13)))
                bow=Vector((.085,s*.63,.12))
                vane(folded,'Slate' if rng.random()<.78 else 'Breast',
                     lambda u:a.lerp(b,u)+bow*4*u*(1-u),face,rng.uniform(.31,.43),.10,.045)
        wing = Part('Jackdaw'+side,(1,s*3.5,13))
        wingtip(wing,rng,s)
        wings.append(wing)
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
            ('Breast',(.020,.022,.027),.79), ('Nape',(.078,.088,.096),.78),
            ('Crown',(.008,.010,.016),.71), ('Slate',(.012,.017,.024),.69),
            ('Quill',(.036,.041,.046),.73), ('Horn',(.014,.014,.016),.46),
            ('Jet',(.004,.003,.006),.16), ('Iris',(.63,.795,.87),.26), ('Pewter',(.239,.298,.326),.34),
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

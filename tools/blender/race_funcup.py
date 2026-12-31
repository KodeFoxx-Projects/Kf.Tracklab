"""Fun Cup 1.8. TrackLab's rounded endurance body and separate corner mouldings.

Metres, +X nose, left −Y, Z up. Wheel centres follow Racing/Vehicle.cs.
"""
from math import cos, sin, pi, tau, sqrt
from pathlib import Path
from runpy import run_path

import bpy
from mathutils import Vector


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, Finishes, wheel, steps = (_parts[k] for k in ('Part','Finishes','wheel','steps'))


def _skin(scene, m):
    p = Part('Centre tub and engine cover')
    # Refine the waist and crown from CupCars/fun_cup.py. The door section
    # has a long vertical land for the roundels. The wheel bays stay open.
    stations = (
        (1.836,.239,.262,.312,.211),(1.796,.31,.371,.431,.258),
        (1.617,.376,.544,.642,.324),(1.405,.432,.677,.759,.452),
        (1.185,.503,.748,.815,.449),(.954,.576,.809,.861,.451),
        (.76,.645,.836,.882,.570),(.696,.658,.847,.883,.641),
        (.55,.667,.847,.849,.655),(.318,.667,.847,.849,.655),
        (-.32,.667,.847,.849,.655),(-.535,.667,.847,.851,.655),
        (-.6,.662,.846,.854,.612),(-.862,.657,.847,.857,.472),
        (-1.208,.646,.845,.87,.464),(-1.36,.614,.826,.866,.468),
        (-1.529,.511,.691,.744,.439),(-1.65,.433,.503,.566,.427),
        (-1.695,.368,.325,.366,.366),(-1.703,.332,.216,.239,.342))
    rows = []
    for x,w,edge,top,base in stations:
        half = [(0,top),(.37*w,top-.04*(top-edge)),(.70*w,top-.17*(top-edge)),
                (.92*w,top-.47*(top-edge)),(.983*w,edge),(w,edge-.037),
                (w*.997,edge-.071),(base*.2+w*.8,edge*.76),(base,.243),
                (base,.157),(.93*base,.106),(0,.105)]
        rows.append([(x,y,z) for y,z in half+[(-y,z) for y,z in reversed(half[1:-1])]])
    p.loft(rows,m.paint)
    shell = p.link(scene)
    mod = shell.modifiers.new('Continuous waist','SUBSURF')
    mod.levels = mod.render_levels = 2
    p = Part('Sills, number films and latches')
    p.box((0,0,.098),(3.155,1.005,.057),m.ink,.015,axis=2)
    for s in (-1,1):
        rows = []
        for x in (.852,.735,.46,-.46,-.701,-.852):
            rows.append([(x,s*y,z) for y,z in
                         ((.49,.231),(.678,.228),(.753,.212),(.799,.193),
                          (.814,.164),(.816,.107),(.791,.084),(.503,.084))])
        p.loft(rows,m.paint,flip=s<0)
        p.box((0,s*.799,.104),(1.712,.067,.046),m.black,.012,axis=2)
        p.box((0,s*.814,.157),(1.705,.013,.046),m.accent,.003,axis=1)
        for x in (-.193,.62):
            p.rod((x,s*.667,.785),(x,s*.658,.223),.0046,m.ink,6)
        p.rod((-.545,s*.664,.794),(.596,s*.664,.794),.004,m.ink,6)
        p.box((-.108,s*.666,.722),(.103,.017,.031),m.black,.006,axis=1)
        p.turn((.21,s*.666,.532),(0,s,0),[(0,.216),(.004,.215)],m.white,64)
        p.text('18',m.black,lambda u,v:(.21-s*.244*u,s*.673,.535+.283*v))
        p.text('TRACKLAB',m.white,lambda u,v:(.21-s*.569*u,s*.669,.274+.064*v))
        for x in (-.385,-.44,-.495):
            p.loft([[(x+.085*t,s*.666,.39+t*.279),(x+.085*t+.036,s*.666,.39+t*.279)]
                    for t in (0,1)],m.accent,closed=False,caps=False,flip=s>0)
    p.link(scene)
    # Project stripe films and latch plates against the evaluated bonnet.
    bpy.context.view_layer.update()
    hull = shell.evaluated_get(bpy.context.evaluated_depsgraph_get())
    def skin(x,y,lift=.0013):
        ok,hit,normal,_ = hull.ray_cast((x,y,1.8),(0,0,-1))
        if not ok:
            raise ValueError('Bonnet fitting outside the moulding')
        return hit+normal*lift
    details = Part('Bonnet quick releases and twin pinstripes')
    for s in (-1,1):
        for y,w,mat in ((.202,.061,m.accent),(.162,.006,m.white)):
            details.loft([[skin(.74+t*1.011,s*(y+w*(u-.5))) for u in steps(4)]
                          for t in steps(54)],mat,closed=False,caps=False,flip=s>0)
        for x,y in ((.855,.403),(1.485,.268)):
            pos = skin(x,s*y)
            axis = (skin(x+.002,s*y)-pos).cross(skin(x,s*y+.002)-pos).normalized()
            details.turn(pos,axis,[(0,.023),(.004,.023),(.006,.019)],m.black,18)
            details.turn(pos,axis,[(.005,.014),(.009,.013)],m.rim,18)
            details.rod(pos+axis*.009,pos+axis*.015,.005,m.ink,6)
    details.link(scene)


def _wings(scene, m):
    for side in (-1,1):
        tag = 'L' if side<0 else 'R'
        for end in (-1,1):
            front = end>0
            wing = Part(('Front moulding ' if front else 'Engine bay shoulder ')+tag,
                        'Corner'+tag if front else 'Body')
            def section(t,low=False):
                a = t*pi
                u,v = cos(a),sin(a)
                k = .5+.5*end*u
                reach = .58+k*(.037 if front else -.072)
                inner = .49-k*(.293 if front else .194)
                def point(y,r,h):
                    return (1.205*end+u*r,side*y,.107 if low else .288+h*v)
                return [point(.462,.343,.337),point(.826,.343,.337),point(.850,.349,.344),
                        point(.862,.363,.356),point(.869,.401,.396),point(.862,.451,.432),
                        point(.837,.489,.458),point(.782,.527,.475),point(.685,.96*reach,.488),
                        point(.556,.995*reach,.474),point(inner,reach,.374),
                        point(inner*.89,reach-.049,.241)]
            rows = [section(0,True),*[section(t) for t in steps(56)],section(1,True)]
            wing.loft([row[0:2] for row in rows],m.ink,closed=False,caps=False,flip=side>0)
            wing.loft([row[1:] for row in rows],m.paint,closed=False,caps=False,flip=side>0)
            wing.hose([row[2] for row in rows],.0045,m.accent,7)
            for j in (5,12,22,32,42,51):
                x,y,z = rows[j][4]
                wing.rod((x,y,z),(x,y+.004*side,z),.006,m.alloy,8)
            if not front:
                # Oval cooling intake atop each rear wing.
                for factor,h,mat in ((1,.009,m.accent),(.83,.013,m.ink)):
                    points = []
                    for j in range(36):
                        x = -1.187+.119*factor*cos(tau*j/36)
                        y = .783+.042*factor*sin(tau*j/36)
                        z = .763-.296*(y-.783)-.92*(x+1.205)**2+h
                        points.append((x,side*y,z))
                    wing.loft([[(x,y,z-.026) for x,y,z in points],points],mat,flip=side<0)
            wing.link(scene)


def _greenhouse(scene, m):
    p = Part('Canopy, glazing and weather seals')
    def front(t):
        return .713-.358*t**1.36
    def back(t):
        return -1.382+.816*t**1.51
    def belt(t):
        return .649-.110*t**1.45
    def crown(u):
        return .059*max(0,sin(pi*u))**.81
    def pane(end,u,t):
        width = belt(t)-(.077*(1-t)**2 if end<0 else 0)
        x = (front if end>0 else back)(t)+end*.041*(1-u*u)*(1-t)
        return x,u*width,.802+.483*t+(.055+.021*t)*(1-u*u)
    def flank(s,u,t):
        x = front(t)+(back(t)-front(t))*u
        y = belt(t)+.011*sin(pi*u)-.077*(1-t)**2*u**6
        return x,s*y,.802+.483*t+crown(u)*t*t
    for end in (-1,1):
        p.loft([[pane(end,2*u-1,t) for u in steps(32)] for t in steps(18)],
               m.glass,closed=False,caps=False,flip=end<0)
        for t in (.064,.965):
            p.hose([pane(end,2*u-1,t) for u in steps(32)],.014,m.ink)
        p.hose([pane(end,2*u-1,1) for u in steps(32)],.023,m.paint)
    for s in (-1,1):
        p.loft([[flank(s,u,t) for u in steps(36)] for t in steps(18)],
               m.glass,closed=False,caps=False,flip=s<0)
        p.hose([flank(s,u,.092) for u in steps(36)],.013,m.ink)
        p.hose([flank(s,u,1) for u in steps(36)],.024,m.paint)
        for u in (0,1):
            p.hose([flank(s,u,t) for t in steps(24)],.029 if u==0 else .041,m.paint,12)
        for u in (.029,.965):
            p.hose([flank(s,u,t) for t in steps(24)],.011,m.ink)
        for u in (.074,.137,.203,.269,.328):
            x,y,z = flank(s,u,.111)
            p.rod((x,y,z),(x,y+.005*s,z),.004,m.alloy,8)
        p.hose([flank(s,(front(t)+.199)/(front(t)-back(t)),t) for t in steps(22)],
               .035,m.paint,12)
        # A low mirror stalk grows from the A-pillar.
        p.rod((.626,s*.62,.915),(.785,s*.774,.961),.015,m.alloy)
        p.turn((.836,s*.774,.963),(-1,0,0),[(0,.015),(.023,.043),(.049,.059),
                                         (.079,.061),(.085,.056)],m.accent,28)
        p.turn((.750,s*.774,.963),(-1,0,0),[(0,.049),(.004,.047)],m.rim,28)
    def roof(k,u):
        x = front(1)+(back(1)-front(1))*k
        y = u*(belt(1)+.011*sin(pi*k))
        return x,y,1.285+crown(k)+(.076-.012*sin(pi*k))*(1-u*u)
    p.loft([[roof(k,2*u-1) for u in steps(30)] for k in steps(32)],
           m.paint,closed=False,caps=False)
    # Wide roof scoop with a narrow turned lip.
    rows = []
    for d,w,z in ((.075,.174,1.459),(.083,.184,1.47),(.19,.168,1.466),
                  (.31,.133,1.43),(.403,.068,1.376)):
        rows.append([(-d,w*u,z-(z-1.355)*abs(u)**5) for u in (2*i-1 for i in steps(24))])
    p.loft(rows,m.paint,closed=False,caps=False)
    p.loft([[(x,y,1.376) for x,y,z in rows[0]],rows[0]],m.ink,closed=False,caps=False)
    p.hose(rows[0],.004,m.accent)
    def screen(u,t,depth):
        x,y,z = pane(1,u,t)
        return x+depth,y,z
    p.loft([[screen(1.87*u-.935,t,.006) for u in steps(36)] for t in (.742,.973)],
           m.black,closed=False,caps=False)
    p.text('TRACKLAB',m.white,lambda u,v:screen(1.07*u,.861+.148*v,.011))
    p.hose([screen(-.624+u*1.082,.139+.13*u,.014) for u in steps(18)],.008,m.ink)
    p.rod(screen(.662,.05,.024),screen(-.131,.207,.026),.008,m.black)
    p.link(scene)


def _cabin(scene,m):
    p = Part('Welded cockpit and rear stays')
    p.box((-.128,0,.833),(1.452,1.238,.066),m.ink,.019)
    p.box((.49,0,.895),(.278,1.124,.105),m.black,.031)
    for s in (-1,1):
        p.hose([(.617,s*.531,.781),(.33,s*.467,1.22),(.27,s*.457,1.254),
                (-.353,s*.448,1.285),(-.408,s*.448,1.244),(-.409,s*.451,.779)],.019,m.alloy)
        p.rod((-.389,s*.439,1.248),(-1.186,-s*.434,.831),.018,m.alloy)
        p.rod((-.397,s*.449,.859),(-.397,-s*.449,1.248),.014,m.black)
    p.rod((-.391,-.452,1.266),(-.391,.452,1.266),.017,m.alloy)
    p.box((-.138,-.268,1.008),(.121,.391,.442),m.ink,.04,radius=.083,n=4)
    for side in (-1,1):
        p.box((-.072,-.268+side*.076,.992),(.022,.048,.253),m.accent,.007)
        p.box((-.025,-.268+side*.165,1.144),(.183,.069,.089),m.ink,.021)
    p.rod((.478,-.278,.872),(.214,-.278,.926),.032,m.black)
    p.hose([(.214-.054*sin(tau*t),-.278+.142*cos(tau*t),.926+.131*sin(tau*t))
            for t in steps(32)],.013,m.ink)
    p.rod((.214,-.42,.926),(.214,-.136,.926),.015,m.black)
    p.link(scene)


def _front(scene,m):
    p = Part('Front impact structure')
    lip = Part('Front bib and splitter','Lip')
    for s in (-1,1):
        controls = ((0,1.842,.273),(.243,1.842,.286),(.341,1.827,.337),(.584,1.801,.378),
                    (.745,1.758,.384),(.852,1.638,.30),(.864,1.579,.213))
        rows = []
        for y,x,z in controls:
            rows.append([(1.552,s*y,z-.011),(max(x-.065,1.554),s*y,z),
                         (x-.028,s*y,z-.024),(x-.006,s*y,.135),(x,s*y,.103),
                         (x+.042,s*y,.084),(x+.046,s*y,.063),(1.551,s*y,.063)])
        for j,mat in enumerate((m.paint,m.paint,m.paint,m.accent,m.black,m.black,m.ink)):
            lip.loft([row[j:j+2] for row in rows],mat,closed=False,caps=False,flip=s<0)
        lip.turn((1.753,s*.41,.289),(1,0,.066),[(0,.054),(.068,.056),(.084,.052)],m.accent,24)
        lip.turn((1.824,s*.41,.294),(1,0,.066),[(0,.043),(.016,.043)],m.ink,24)
        p.rod((1.414,s*.299,.362),(1.592,s*.662,.44),.023,m.black)
        p.rod((1.682,s*.361,.209),(1.587,s*.671,.423),.018,m.alloy)
        p.box((1.612,s*.629,.432),(.068,.249,.077),m.black,.014)
        p.rod((1.632,s*.683,.432),(1.668,s*.683,.432),.011,m.rim,6)
        p.hose([(1.582,s*.364,.372),(1.683,s*.481,.416),(1.679,s*.547,.453),
                (1.646,s*.588,.417)],.007,m.ink)
        p.box((1.392,s*.464,.584),(.296,.061,.041),m.black,.008)
        for i in (-1,1):
            p.rod((1.392+.096*i,s*.488,.584),(1.392+.096*i,s*.501,.584),.012,m.rim,6)
        p.rod((1.492,s*.472,.587),(1.624,s*.617,.501),.013,m.alloy)
        p.hose([(1.445,s*.464,.574),(1.497,s*.512,.554),(1.531,s*.559,.576),
                (1.62,s*.582,.49)],.006,m.accent)
        a = (1,.066*s,.511)
        p.turn((1.73,s*.108,.432),a,[(0,.068),(.059,.068),(.064,.061)],m.black,28)
        p.turn((1.78,s*.112,.458),a,[(0,.05),(.018,.049)],m.ink,28)
        for i in (-2,-1,0,1,2):
            p.rod((1.798-.004*i,s*.112-.033,.463+.013*i),
                  (1.798-.004*i,s*.112+.033,.463+.013*i),.0025,m.black,6)
        # Recessed circular optics and a ring of individual reflective facets.
        tag = 'LampL' if s<0 else 'LampR'
        lamp = Part(tag+' lamp bucket',tag)
        pivot = (1.719,s*.603,.498)
        lamp.turn(pivot,a,[(-.038,.141),(.015,.142),(.029,.133)],m.ink,56)
        lamp.turn(pivot,a,[(.014,.133),(.031,.135),(.041,.129),(.042,.12),(.031,.112)],
                  m.rim,56,caps=False)
        lamp.turn(pivot,a,[(.023,.113),(.033,.11),(.044,.075),(.051,.024)],m.alloy,56)
        lamp.turn(pivot,a,[(.034,.112),(.041,.11),(.041,.095)],m.led,56,caps=False)
        lamp.turn(pivot,a,[(.041,.055),(.048,.053),(.058,.046),(.062,.019)],m.led,48)
        axis = Vector(a).normalized()
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        centre = Vector(pivot)+axis*.042
        for j in range(20):
            spoke = u*cos(tau*j/20)+v*sin(tau*j/20)
            lamp.rod(centre+.062*spoke,centre+.091*spoke,.002,m.rim,5)
        lamp.link(scene)
    lip.box((1.847,0,.203),(.032,.545,.123),m.ink,.011,radius=.036,n=4)
    for i in range(-8,9):
        lip.rod((1.868,i*.03,.158),(1.868,i*.03,.246),.0035,m.alloy,6)
    lip.link(scene)
    p.link(scene)


def _rear(scene,m):
    p = Part('Aerofoil, wing stays and engine bay')
    profile = ((-1.653,1.245),(-1.655,1.261),(-1.67,1.272),(-1.732,1.275),
               (-1.815,1.279),(-1.905,1.302),(-1.916,1.297),(-1.901,1.288),
               (-1.812,1.253),(-1.731,1.231),(-1.675,1.23))
    p.loft([[(x,y,z) for x,z in profile] for y in (-.763,-.363,0,.363,.763)],m.black,flip=True)
    p.box((-1.904,0,1.301),(.022,1.526,.018),m.accent,.006)
    p.box((-1.695,0,.241),(.067,.761,.239),m.ink,.018)
    for i in range(-4,5):
        p.box((-1.729,0,.247+.022*i),(.022,.717,.009),m.black,.002,n=1)
    for i in range(6):
        p.box((-1.693+.017*i,0,.404+i*.036),(.074,.448,.025),m.black,.006)
    p.box((-1.557,0,.112),(.397,1.236,.051),m.black,.009)
    p.turn((-1.604,0,.199),(-1,0,0),[(0,.068),(.164,.068),(.19,.065),(.192,.055),
                                      (.123,.05)],m.rim,36,caps=False)
    p.rod((-1.724,0,.199),(-1.762,0,.199),.052,m.ink,32)
    for s in (-1,1):
        p.box((-1.788,s*.766,1.246),(.276,.013,.149),m.accent,.005,axis=1,radius=.028,n=5)
        p.text('18',m.ink,lambda u,v:(-1.787-s*.133*u,s*.775,1.246+.094*v))
        foot = (-1.486,s*.355,.702)
        p.rod(foot,(-1.718,s*.324,1.253),.021,m.black)
        p.rod(foot,(-1.859,s*.324,1.264),.021,m.black)
        p.rod((-1.599,s*.342,.97),(-1.80,s*.33,1.178),.011,m.alloy)
        p.box(foot,(.119,.09,.052),m.rim,.011)
        for u in (-1,1):
            p.rod((-1.488+.041*u,s*.355,.72),(-1.488+.041*u,s*.355,.74),.008,m.black,6)
        for y in (.212,.414,.576):
            p.box((-1.595,s*y,.113),(.283,.016,.097),m.ink,.005)
        a = (-1,.111*s,.408)
        pivot = (-1.66,s*.626,.479)
        p.turn(pivot,a,[(-.069,.098),(.013,.099),(.028,.089)],m.black,44)
        p.turn(pivot,a,[(.023,.087),(.038,.085),(.047,.075)],m.stop,40)
        p.turn(pivot,a,[(.046,.048),(.055,.041)],m.rim,36)
        p.turn(pivot,a,[(.052,.035),(.059,.028)],m.amber,32)
    p.link(scene)


def _axles(scene,m):
    p = Part('Tubular suspension and uprights')
    for x in (-1.205,1.205):
        p.rod((x,-.708,.288),(x,.708,.288),.034,m.black)
        for s in (-1,1):
            for h in (.18,.365):
                for d in (-.142,.142):
                    p.rod((x+d,s*.406,h),(x,s*.599,h+.014),.018,m.black)
            p.rod((x,s*.592,.191),(x,s*.592,.39),.035,m.alloy)
            p.rod((x,s*.598,.189),(x+.037,s*.451,.544),.018,m.rim)
            p.hose([(x+.037*t+.047*cos(tau*7*t),
                     s*(.598-.147*t+.032*sin(tau*7*t)),.212+.301*t+.019*sin(tau*7*t))
                    for t in steps(72)],.006,m.accent,6)
    p.link(scene)


def _deform(scene,crush,separated):
    """Approximate breakaway of the left composite nose in the review poses."""
    shell = scene.objects['Centre tub and engine cover']
    film = scene.objects['Bonnet quick releases and twin pinstripes']
    def heights():
        bpy.context.view_layer.update()
        hull = shell.evaluated_get(bpy.context.evaluated_depsgraph_get())
        for vert in film.data.vertices:
            hit,point,_,_ = hull.ray_cast((vert.co.x,vert.co.y,1.8),(0,0,-1))
            yield point.z if hit else vert.co.z
    offsets = [v.co.z-h for v,h in zip(film.data.vertices,heights())]
    for obj in scene.objects:
        group = obj.get('race_part')
        if group not in ('Body','LampL','Lip','CornerL') or obj.name=='Tubular suspension and uprights':
            continue
        if group=='LampL':
            for slot in obj.material_slots:
                light = slot.material.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']
                if light.default_value > 0:
                    failed = slot.material.copy()
                    failed.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = 0
                    failed.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.02,.024,.03,1)
                    slot.material = failed
            for v in obj.data.vertices:
                x,y,z = v.co
                a = 1.99*crush
                v.co.x = 1.719-.696*crush+(x-1.719)*cos(a)+(y+.603)*sin(a)
                v.co.y = -.603-.38*crush+(y+.603)*cos(a)-(x-1.719)*sin(a)
                v.co.z -= .37*crush
        else:
            for v in obj.data.vertices:
                x,y,z = v.co
                if x<1.173 or y>.286:
                    continue
                w = min(1,(x-1.173)/.58)*min(1,(.286-y)/.83)
                if obj.name=='Front impact structure' and y<-.305:
                    v.co.x -= .195*crush
                    v.co.y -= .147*crush
                    v.co.z += .06*crush
                    continue
                ridge = max(0,1-abs(x-1.465+.125*y)/.078)
                fold = max(0,1-abs(x-1.507-.124*y)/.061)
                v.co.x -= crush*w*(.911+.048*sin(y*13+z*4))
                v.co.y -= crush*w*(.16+.42*ridge-.151*fold)
                v.co.z = max(.025,z+crush*w*(.56*ridge-.36*fold-.21))
                # The narrow stay folds outboard of the swept tyre. Keep the
                # damaged arch edge and bib clear of the rolling circumference.
                if y<-.425 and group in ('CornerL','Lip'):
                    dx,dz = v.co.x-1.205,v.co.z-.288
                    radial = sqrt(dx*dx+dz*dz)
                    if radial < .318:
                        v.co.x = 1.205+dx*.318/radial
                        v.co.z = .288+dz*.318/radial
        obj.data.update()
    # Project again after subdivision so the film follows the bent bonnet.
    for v,lift,h in zip(film.data.vertices,offsets,heights()):
        v.co.z = h+max(.001,lift)
    film.data.update()


def build(scene):
    m = Finishes((.009,.143,.415),(.988,.46,.014))
    _skin(scene,m)
    _wings(scene,m)
    _greenhouse(scene,m)
    _cabin(scene,m)
    _front(scene,m)
    _rear(scene,m)
    _axles(scene,m)
    pivots = dict(CornerL=(1.205,-.65,.45),CornerR=(1.205,.65,.45),
                  LampL=(1.719,-.603,.498),LampR=(1.719,.603,.498),Lip=(1.755,0,.151))
    for key in ('FL','FR','RL','RR'):
        pos = (1.205 if key[0]=='F' else -1.205, -.7308 if key[1]=='L' else .7308,.288)
        pivots['Wheel'+key] = pos
        wheel(scene,m,'Wheel'+key,pos,.288,.205)
    return {'pivots':pivots,'deform':_deform}

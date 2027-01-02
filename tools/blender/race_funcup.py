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
        # Pull the inner return under the rear arch inboard of the
        # loaded shoulder. Retain the outer crease above the intake.
        well = .42 if -1.53 <= x <= -.86 else .2
        half = [(0,top),(.37*w,top-.04*(top-edge)),(.70*w,top-.17*(top-edge)),
                (.92*w,top-.47*(top-edge)),(.983*w,edge),(w,edge-.037),
                (w*.997,edge-.071),(base*well+w*(1.-well),edge*.76),(base,.243),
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
    _film(scene,m,shell)


def _film(scene,m,shell):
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
        # Panel reveal inside the front wings. Sample the finished shell so
        # the rubber joint follows the skin through both stages of crush.
        edge = []
        for t in steps(72):
            x = .695+1.064*t
            y = .493-.229*t-.013*sin(pi*t)
            edge.append([skin(x,s*(y+dy),lift) for dy,lift in (
                (-.0022,.0002),(-.0014,.0012),(.0014,.0012),(.0022,.0002))])
        details.loft(edge,m.ink,closed=False,caps=False,flip=s>0)
        for x,y in ((.855,.403),(1.485,.268)):
            pos = skin(x,s*y)
            fore = (skin(x+.002,s*y)-pos).normalized()
            axis = fore.cross(skin(x,s*y+.002)-pos).normalized()
            span = axis.cross(fore)*s
            # Recessed pin on a rubber isolator and a spun retaining plate.
            details.turn(pos,axis,[(-.004,.022),(.001,.024),(.003,.023)],m.ink,24)
            details.turn(pos,axis,[(.002,.022),(.004,.021),(.005,.019),
                        (.005,.009),(.003,.008)],m.black,24,caps=False)
            details.turn(pos,axis,[(.0026,.0085),(.007,.0082),(.008,.006),
                        (.008,.00485)],m.rim,18,caps=False)
            details.turn(pos,axis,[(.002,.005),(.015,.005),(.016,.004)],m.alloy,12)
            for direction in (-1,1):
                pin = pos+.016*direction*fore
                details.turn(pin,axis,[(.0045,.0026),(.0058,.0023)],m.alloy,10)
                details.rod(pin+.0057*axis,pin+.006*axis,.0011,m.ink,6)
            # Spring steel R-clip. One leg crosses the pin, the return leg
            # bears on its outside. The loop stays clear of the stripe.
            clip = [(.000,-.020),(.000,.013),(-.001,.018),(-.003,.022),
                    (-.0045,.0233),(-.0062,.024),(-.008,.02425),(-.010,.024),
                    (-.0116,.0232),(-.013,.022),(-.0143,.0202),(-.015,.018),
                    (-.0152,.016),(-.015,.014),(-.0144,.0124),(-.013,.011),
                    (-.008,.007),(-.006,.003),(-.006,-.003),(-.010,-.009),
                    (-.010,-.015)]
            details.hose([pos+fore*u+span*v+axis*(.011+.32*max(0.,v-.009))
                          for u,v in clip],.00145,m.alloy,6)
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
                    # Leave room for kerb travel and the retained wheel's
                    # forward shift after a rear impact. Keep the top intake.
                    if front:
                        # Keep the front tyre under the return at full bump.
                        h += .022*min(1.,max(0.,(.438-h)/.056))
                    else:
                        inner_lip = min(1.,max(0.,(.438-h)/.056))
                        h += .027*inner_lip
                        r += .008*max(0.,u)*inner_lip
                    return (1.205*end+u*r,side*y,.107 if low else .288+h*v)
                return [point(.462,.343,.363),point(.826,.343,.363),point(.850,.349,.370),
                        point(.862,.363,.382),point(.869,.401,.414),point(.862,.451,.438),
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
            p.hose([flank(s,u,.092+.87*t) for t in steps(22)],.011,m.ink)
        # A flush polycarbonate window needs a retainer along the roof
        # and a continuous sill section around the base of the B pillar.
        def seal(u,t,out):
            x,y,z = flank(s,u,t)
            return x,y+s*out,z
        p.loft([[seal(u,t,d) for t,d in
                 ((.061,-.005),(.067,.009),(.079,.014),(.112,.014),(.124,.007),(.121,-.005))]
                for u in steps(36)],m.ink,flip=s>0)
        p.hose([seal(u,.962,.002) for u in steps(36)],.007,m.ink,7)
        for u in (.074,.137,.203,.269,.328,.59,.79,.917):
            x,y,z = seal(u,.094,.013)
            p.turn((x,y,z),(0,s,.028),[(0,.005),(.002,.005),(.003,.003)],m.alloy,8)
        pillar = [(front(t)+.199)/(front(t)-back(t)) for t in steps(22)]
        p.hose([flank(s,u,t) for u,t in zip(pillar,steps(22))],.035,m.paint,12)
        for edge in (-1,1):
            p.hose([seal(u+edge*.037/(front(t)-back(t)),t,.001)
                    for u,t in zip(pillar,steps(22))],.008,m.ink,6)

        # Mount the mirror on the outside of the A pillar. The curved
        # stalk terminates at the lower swivel instead of piercing the face.
        base = Vector(flank(s,0,.226))
        p.turn(base,(0,s,.11),[(.014,.038),(.027,.036),(.031,.03),(.035,.022)],m.black,20)
        p.turn(base,(0,s,.11),[(.034,.022),(.041,.02)],m.alloy,18)
        p.hose([base+Vector((.0,s*.035,.004)),(.654,s*.687,.916),(.65,s*.699,.912),
                (.638,s*.72,.906),(.627,s*.738,.903),(.613,s*.757,.902),
                (.601,s*.773,.906),(.594,s*.783,.911),
                (.59,s*.791,.917),(.59,s*.793,.927)],.011,m.black,10)
        foot = (.59,s*.793,.913)
        p.turn(foot,(0,0,1),[(0,.011),(.008,.015),(.013,.015),(.019,.023)],m.alloy,18)
        p.turn(foot,(0,0,1),[(.016,.025),(.021,.028),(.034,.031)],m.ink,18)

        # Tilt the convex insert towards the seat. The rolled edge and
        # bedding share the same oval as the glass, including its rake.
        def oval(x,y,z,w,h,rake):
            return [(x-rake*w*cos(t),s*(y+w*cos(t)),z+h*sin(t)+.041*w*cos(t))
                    for t in (tau*j/32 for j in range(32))]
        body = ((.550,.793,.982,.071,.052,.315),(.556,.793,.982,.076,.056,.296),
                (.566,.793,.982,.076,.058,.26),(.584,.792,.983,.074,.059,.202),
                (.611,.788,.984,.064,.053,.106),(.631,.784,.986,.051,.041,.067),
                (.648,.781,.984,.032,.026,.015),(.657,.78,.982,.012,.011,0.),
                (.658,.78,.982,.004,.004,0.))
        p.loft([oval(*r) for r in body],m.accent,flip=s<0)
        def inset(d,w,h):
            return oval(.55+d,.793,.982,w,h,.315)
        p.loft([inset(*r) for r in ((.002,.071,.052),(-.003,.072,.054),
                (-.007,.071,.051),(-.008,.065,.046),(-.004,.062,.044))],
               m.ink,caps=False,flip=s>0)
        p.loft([inset(-.011+.006*t*t,.064*t,.046*t) for t in (.124,.28,.53,.76,1.)],
               m.rim,flip=s<0)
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
    p.wipers().hose([screen(-.624+u*1.082,.139+.13*u,.014) for u in steps(18)],.008,m.ink)
    p.wipers().rod(screen(.662,.05,.024),screen(-.131,.207,.026),.008,m.black)
    p.link(scene)


def _cabin(scene,m):
    p = Part('Welded cockpit and rear stays')
    if scene.get('race_seated',False):
        p.box((-.128,0,.686),(1.452,1.238,.066),m.ink,.019)
        for side in (-1,1):
            p.box((-.128,.595*side,.772),(1.452,.054,.183),m.ink,.025)
        p.box((-.638,0,.787),(.466,1.113,.168),m.ink,.023)
        p.box((.456,0,.785),(.275,1.113,.167),m.ink,.021)
    else:
        p.box((-.128,0,.833),(1.452,1.238,.066),m.ink,.019)
    p.box((.49,0,.895),(.278,1.124,.105),m.black,.031)
    for s in (-1,1):
        p.hose([(.617,s*.531,.781),(.33,s*.467,1.22),(.27,s*.457,1.254),
                (-.353,s*.448,1.285),(-.408,s*.448,1.244),(-.409,s*.451,.779)],.019,m.alloy)
        p.rod((-.389,s*.439,1.248),(-1.186,-s*.434,.831),.018,m.alloy)
        p.rod((-.397,s*.449,.859),(-.397,-s*.449,1.248),.014,m.black)
    p.rod((-.391,-.452,1.266),(-.391,.452,1.266),.017,m.alloy)
    if scene.get('race_seated',False):
        # Recess the seat and tip the top of the rim away from the chin guard.
        p.rod((-.409,-.449,.907),(-.409,.449,.907),.017,m.alloy,14)
        p.box((-.258,-.268,1.008),(.121,.391,.442),m.ink,.04,radius=.083,n=4)
        for side in (-1,1):
            p.box((-.145,-.268+side*.169,1.144),(.183,.056,.089),m.ink,.021)
        p.rod((.478,-.268,.851),(.294,-.268,.926),.032,m.black)
        p.link(scene)
        p = Part('Cup steering wheel','Steering')
        p.hose([(.294+.054*sin(tau*t),-.268+.142*cos(tau*t),.926+.131*sin(tau*t))
                for t in steps(40)],.013,m.ink)
        # Dish the two side spokes towards the lower half of the rim, so
        # the column display stays readable through both steering locks.
        for side in (-1,1):
            def spoke(u,v,d):
                return (.294+.381*v+.925*d,-.268+side*u,.926+.925*v-.381*d)
            def section(u,v,w):
                return [spoke(u,v+a,b) for a,b in (
                    (-w+.002,-.004), (w-.002,-.004), (w,-.002), (w,.002),
                    (w-.002,.004), (-w+.002,.004), (-w,.002), (-w,-.002))]
            p.loft([section(*k) for k in (
                (.012,-.011,.019), (.041,-.027,.017), (.068,-.052,.012),
                (.094,-.067,.011), (.113,-.086,.014))],m.black,flip=side<0)
        p.turn((.294,-.268,.926),(.925,0,-.381),[(-.024,.031),(-.019,.039),(.01,.039)],m.black,20)
        p.rod((.294,-.268,.926),(.246,-.268,.809),.013,m.black)
        p.hose([(.294+.054*cos(a),-.268+.142*sin(a),.926+.131*cos(a))
                for a in (-.08,-.04,0.,.04,.08)],.0142,m.accent,14)
    else:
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


def _rear_ring(width,height,radius,point):
    # Rounded aperture, including intermediate stations on each straight
    # so both the deck crown and the hip returns survive the damage poses.
    corners = list(_parts['rounded'](width,height,radius,5))
    ring = []
    for i,(y,z) in enumerate(corners):
        a,b = corners[(i+1)%len(corners)]
        count = (18 if abs(y-a)>abs(z-b) else 4) if i%6==5 else 1
        for j in range(count):
            ring.append(point(y+(a-y)*j/count,z+(b-z)*j/count))
    return ring


def _rear_bumper(scene,p,m):
    # One moulded shell. The opening tapers back to its grille rather than
    # carrying a rectangular insert on the face of the painted tail.
    def ring(x,w,h,r):
        def form(y,z):
            y *= 1.+(.63 if w<1.24 else .145)*z
            return (-x+.214*(y/.87)**4, y, .239+z*(1.-.19*y*y)+.018*y*y)
        return _rear_ring(w,h,r,form)
    shell = [ring(*section) for section in (
        (1.688,1.648,.225,.083),(1.735,1.684,.241,.093),(1.775,1.713,.254,.103),
        (1.813,1.725,.262,.111),(1.832,1.684,.272,.112),
        (1.846,1.54,.276,.104),(1.85,1.42,.278,.097),
        (1.853,1.301,.279,.089),(1.855,1.198,.277,.081),
        (1.856,1.098,.275,.073),(1.855,.994,.256,.066),
        (1.85,.954,.229,.059),(1.843,.936,.212,.052),
        (1.834,.928,.206,.051),(1.822,.918,.204,.05))]
    # Keep deformation cuts on the outer skin separate from the core,
    # louvres and optics. All parts still merge in the same rear quarters.
    panel = Part('Moulded rear bumper and grille return')
    panel.loft(shell,m.paint,caps=False,flip=True)
    panel.loft([shell[-1],ring(1.812,.912,.198,.049),ring(1.736,.85,.173,.041)],
           m.black,caps=False,flip=True)
    panel.link(scene)
    p.box((-1.73,0,.24),(.023,.893,.194),m.ink,.006,radius=.049,n=5)
    for i in range(-10,11):
        y = i*.039
        p.rod((-1.747,y,.164),(-1.747,y,.322),.0025,m.black,5)
    for i in range(-3,4):
        z = .241+.021*i
        w = .411+.34*(z-.241)
        p.loft([[(-x,y*w,z+d) for x,d in ((1.741,-.002),(1.765,-.004),
                (1.768,-.002),(1.766,.002),(1.741,.007))] for y in (-1,1)],m.black)
    # The return is part of the moulding. A flexible bedding strip seats
    # the removable bumper beneath the rear clip and catches its shadow.
    p.loft([ring(1.849,1.486,.273,.101),ring(1.847,1.506,.282,.107),
            ring(1.833,1.549,.274,.106)],m.ink,caps=False,flip=True)
    # A recessed stainless shield, dark bore and rolled tailpipe.
    axis = (-1.,0.,.04)
    origin = (-1.75,0,.221)
    p.turn(origin,axis,[(0,.089),(.029,.086),(.033,.081),(.035,.076)],m.alloy,40)
    p.turn(origin,axis,[(.035,.076),(.037,.069),(.039,.061)],m.ink,40)
    p.turn(origin,axis,[(.029,.056),(.108,.058),(.12,.059),(.124,.057),(.125,.053),
                        (.123,.05),(.111,.049)],m.rim,48,caps=False)
    # The bore runs inward, so its normals face the centreline. Only
    # the manifold end behind the shield closes the tube.
    p.turn(origin,axis,[(.111,.049),(.105,.048),(.088,.047)],m.black,48,caps=False)
    p.turn(origin,axis,[(.088,.047),(.068,.046),(.037,.045)],m.ink,48,caps=False)
    # Dark heat break inside the rolled lip, then a short sprung sleeve.
    p.turn(origin,axis,[(.072,.057),(.077,.060),(.092,.061),(.095,.058)],m.black,40,caps=False)
    p.turn(origin,axis,[(.116,.051),(.12,.05),(.12,.047),(.082,.045)],m.ink,40,caps=False)
    # Rising floor with diverging fences, rolled outboard corners and a
    # thin stripe that continues the colour of the sill and wing endplates.
    floor = []
    for t in steps(30):
        u = 2*t-1.
        y = .837*u
        x = -1.883+.218*u**4
        z = .102+.042*u**4
        floor.append([(-1.564,y,.087),(x+.078,y,z-.026),(x+.008,y,z-.018),
                      (x,y,z-.011),(x+.004,y,z),(x+.058,y,z+.023),(-1.563,y,.138)])
    p.loft(floor,m.black)
    p.loft([[(x-.001,y,z) for x,y,z in row[3:5]] for row in floor],
           m.accent,closed=False,caps=False)
    for s in (-1,1):
        for y in (.194,.394,.561,.729):
            x = -1.859+.214*(y/.835)**4
            profile = ((-1.566,.083),(x+.055,.065),(x+.007,.066),
                       (x,.072),(x+.009,.09+.04*y**4),(-1.56,.109))
            p.loft([[(u,s*(y-.094*(u-x))+d,z) for u,z in profile]
                    for d in (-.005,.005)],m.ink)
        for y in (.494,.745):
            x = -1.852+.216*(y/.87)**4
            p.turn((x,s*y,.248),(-1,s*y**3,0),[(-.013,.009),(.006,.009),(.008,.006)],m.alloy,8)


def _deck_detail(scene,p,m):
    # Fit the seal and two banks of engine-bay vents to the subdivided deck,
    # including the compound curvature at the base of each rear stay.
    bpy.context.view_layer.update()
    shell = scene.objects['Centre tub and engine cover'].evaluated_get(
        bpy.context.evaluated_depsgraph_get())
    def skin(y,z,d=0.):
        ok,hit,normal,_ = shell.ray_cast((-2.,y,z),(1,0,0))
        if not ok:
            raise ValueError('Rear engine cover fitting is outside the moulding')
        return hit+normal*d
    for s in (-1,1):
        hip = scene.objects['Engine bay shoulder '+('L' if s<0 else 'R')]
        def seam(y,z):
            v = skin(s*y,z,.001)
            hit,point,_,_ = hip.ray_cast((-2.,s*y,z),(1,0,0))
            if hit:
                v.x = min(v.x,point.x-.001)
            return v
        outline = [seam(y,.392) for y in (.0,.14,.245,.288,.311)]
        outline += [seam(y,z) for y,z in (
            (.332,.397),(.351,.411),(.364,.431),(.37,.45),(.375,.47),(.38,.49),(.387,.511),(.394,.535),
            (.406,.58),(.419,.62),(.431,.66),(.438,.694),(.445,.723),(.447,.75),
            (.447,.778),(.443,.8),(.438,.814),(.426,.824),(.407,.831),(.38,.834))]
        outline.extend(skin(s*y,.834,.001) for y in (.323,.254,.146,0.))
        p.hose(outline,.0033,m.ink,5)
        for z,span in ((.677,.28),(.709,.263),(.739,.247)):
            # Flared stamped outlet, with its opening facing down the lid.
            rows = []
            for t,depth in ((0,.12),(.018,.58),(.05,.95),(.14,1.),(.5,1.),
                            (.82,.99),(.95,.90),(.982,.56),(1.,.12)):
                y = s*(.027+t*span)
                h = z-.006*t*t
                rows.append([skin(y,h+dz*depth,d*depth) for dz,d in
                             ((-.008,-.002),(-.007,.013),(-.004,.016),
                              (.001,.013),(.009,.006),(.014,-.002))])
            p.loft([row[1:] for row in rows],m.paint,caps=False,closed=False,flip=s<0)
            p.loft([row[:2] for row in rows],m.ink,caps=False,closed=False,flip=s<0)
        # Recessed latch socket and its hinged pull ring.
        at = skin(s*.353,.568,.011)
        a = Vector((-1.,s*.032,.423)).normalized()
        p.turn(at,a,[(-.023,.024),(.001,.024),(.003,.021)],m.black,16)
        p.turn(at,a,[(.003,.016),(.006,.013)],m.alloy,16)
        p.rod(at+a*.006,at+a*.011,.006,m.ink,6)
        down = Vector((-.391,0.,-.92))
        p.hose([at+a*.009+down*(.017*(1-cos(t)))+
                Vector((0,.013*sin(t),0)) for t in (tau*i/14 for i in range(15))],.0024,m.rim,5)


def _rear_extractor(p,m):
    # Sloped deck, shaped against the evaluated rear surface. Offset d is
    # measured from the deck towards the rear, with a deeper return below.
    def deck(y,z,d):
        h = z-.5
        return (-1.661+.319*h+1.11*h*h+.023*y*y-d,y,z)
    def ring(w,h,r,d):
        return _rear_ring(w,h,r,lambda y,z:deck(y*(1.+.44*z),.511+z,d))
    skin = [ring(*section) for section in (
        (.65,.268,.067,-.018),(.623,.258,.063,.008),(.597,.249,.06,.025),
        (.564,.231,.056,.037),(.544,.215,.05,.039),(.529,.204,.047,.034))]
    p.loft(skin,m.paint,caps=False,flip=True)
    p.loft([skin[-1],ring(.52,.198,.043,.027),ring(.498,.184,.04,.012)],
           m.black,caps=False,flip=True)
    p.loft([[deck(u*.25,.511+(t-.5)*.188,.013) for u in (-1,0,1)]
            for t in steps(8)],m.ink,closed=False,caps=False,flip=True)
    for i in range(-2,3):
        h = .511+.034*i
        w = .255+.105*(h-.511)-.003*i*i
        p.loft([[deck(y*w,h+z,d+.008*(1.-y*y)) for z,d in
                 ((-.004,.013),(-.012,.045),(-.01,.05),(-.006,.051),(.009,.032),(.008,.012))]
                for y in (-1,-.77,-.44,0,.44,.77,1)],m.black)
    # Two depth ribs support the louvres and catch the trailing edges.
    for s in (-1,1):
        p.loft([[deck(s*.164+y,h,d) for y,d in
                 ((-.004,.013),(-.004,.053),(-.002,.058),(.002,.058),(.004,.053),(.004,.013))]
                for h in (.415,.447,.487,.529,.576,.607)],m.black,flip=True)


def _rear_lamp(p,m,s):
    # The projector is seated in a painted plinth with a rolled black seal.
    # Both illuminated elements retain their separate damage materials.
    a = Vector((-1.,.144*s,.367)).normalized()
    pivot = Vector((-1.658,s*.626,.486))
    p.turn(pivot,a,[(-.077,.127),(-.024,.121),(-.006,.114),(.009,.105),(.012,.098)],m.paint,48,caps=False)
    p.turn(pivot,a,[(.009,.099),(.015,.102),(.021,.101),(.028,.095),(.029,.091),
                    (.024,.088)],m.ink,48,caps=False)
    p.turn(pivot,a,[(.022,.089),(.026,.092),(.031,.088),(.032,.085),(.024,.081)],
           m.rim,48,caps=False)
    p.turn(pivot,a,[(.006,.101),(.018,.088),(.026,.085)],m.black,48)
    p.turn(pivot,a,[(.023,.081),(.032,.082),(.038,.076),(.04,.067),(.038,.06),
                    (.034,.057),(.023,.056)],m.stop,48,caps=False)
    p.turn(pivot,a,[(.026,.053),(.033,.048),(.036,.039),(.033,.032)],m.alloy,36)
    p.turn(pivot,a,[(.034,.036),(.041,.032),(.044,.018),(.045,.009)],m.amber,32)
    u = a.orthogonal().normalized()
    v = a.cross(u)
    # Cut the red optic into radial cells and give the indicator a
    # Fresnel step. Use the existing emitters so broken units stay dark.
    for j in range(12):
        t = tau*j/12
        d = u*cos(t)+v*sin(t)
        p.rod(pivot+a*.036+.057*d,pivot+a*.040+.079*d,.0025,m.ink,5)
    p.turn(pivot,a,[(.042,.027),(.046,.025),(.046,.022),(.041,.02)],m.black,32,caps=False)
    p.turn(pivot,a,[(.041,.019),(.046,.017),(.049,.01),(.05,.005)],m.amber,24)


def _rear(scene,m):
    p = Part('Aerofoil, wing stays and engine bay')
    profile = ((-1.653,1.245),(-1.655,1.261),(-1.67,1.272),(-1.732,1.275),
               (-1.815,1.279),(-1.905,1.302),(-1.916,1.297),(-1.901,1.288),
               (-1.812,1.253),(-1.731,1.231),(-1.675,1.23))
    p.loft([[(x,y,z) for x,z in profile] for y in (-.763,-.363,0,.363,.763)],m.black,flip=True)
    p.box((-1.904,0,1.301),(.022,1.526,.018),m.accent,.006)
    _rear_bumper(scene,p,m)
    _rear_extractor(p,m)
    _deck_detail(scene,p,m)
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
        _rear_lamp(p,m,s)
    p.link(scene)


def _axles(scene,m):
    p = Part('Tubular suspension and uprights')
    for x in (-1.205,1.205):
        p.rod((x,-.708,.288),(x,.708,.288),.034,m.black)
        for s in (-1,1):
            # Incline the steering axis so the upper ball joint clears
            # the inside shoulder at full droop and steering lock.
            top = .534 if x>0 else .592
            inset = .065 if x>0 else 0.
            for h in (.18,.365):
                for d in (-.142,.142):
                    p.rod((x+d,s*.406,h),(x,s*(top if h>.2 else .599-inset),h+.014),.018,m.black)
            joint = .592-inset if x>0 else .579
            p.rod((x,s*joint,.191),(x,s*top,.39),.035,m.alloy)
            p.rod((x,s*(.598-inset),.189),(x+.037,s*.451,.544),.018,m.rim)
            p.hose([(x+.037*t+.047*cos(tau*7*t),
                     s*(.598-inset-(.147-inset)*t+.032*sin(tau*7*t)),.212+.301*t+.019*sin(tau*7*t))
                    for t in steps(72)],.006,m.accent,6)
    p.link(scene)


def _deform(scene,crush,separated):
    """Approximate breakaway of the left composite nose in the review poses."""
    for obj in scene.objects:
        group = obj.get('race_part')
        if group not in ('Body','LampL','Lip','CornerL') or obj.name=='Tubular suspension and uprights':
            continue
        if obj.name=='Bonnet quick releases and twin pinstripes':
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
                # Pinch the unloaded outboard bezel at its contact with
                # the folded arch, leaving the projector on its carrier.
                pinch = min(1.,max(0.,(-y-.679+.37*(z-.498))/.063))
                v.co.x -= .16*crush*pinch**2
                v.co.y += .074*crush*pinch
                v.co.z -= (.37+.053*pinch)*crush
        else:
            for v in obj.data.vertices:
                x,y,z = v.co
                if x<1.173 or y>.286:
                    continue
                w = min(1,(x-1.173)/.58)*min(1,(.286-y)/.83)
                if obj.name=='Front impact structure':
                    if y>-.305:
                        # Keep the round bonnet intake on its undisturbed pad.
                        continue
                    v.co.x -= .195*crush
                    v.co.y -= .147*crush
                    v.co.z += .06*crush
                    continue
                if group=='Lip':
                    # The centre grille and vertical fins remain seated.
                    if .35 < -y < .47 and x>1.74 and .228<z<.35:
                        # Keep the duct round on its folded mounting face.
                        v.co.x -= .485*crush
                        v.co.y -= .09*crush
                        v.co.z -= .145*crush
                        continue
                    w *= min(1.,max(0.,(-y-.275)/.197))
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
                    if dx>.125 and v.co.z<.309:
                        v.co.x = max(v.co.x,1.53+.071*(v.co.x-1.53))
        obj.data.update()


def _remnant(scene,m,ply,tow,primer):
    """The forward skin has left the car. Its bonded flange still follows
    the rounded inner tub, with a folded return above the suspension."""
    p = Part('Split wheelhouse return')
    rows = []
    for t in steps(72):
        x = .886+.665*t
        z = .772-.085*(t-.32)**2-.176*t**3
        y = .544-.206*t
        # The inboard edge of the remnant runs into the tub. The outer
        # edge steps back where a piece of the wing peeled off the fastener.
        edge = (.183+.071*sin(7.*t)-.071*max(0.,1.-abs(t-.36)*13.)+
                .046*max(0.,1.-abs(t-.714)*17.)+.006*sin(135*t)+.0027*sin(263*t))
        line = []
        for u in (-.68,0.,.1,.22,.33,.36,.41,.56,.67,.71,.76,.83,.88,1.):
            fold = max(0.,u-.5)*max(0.,1.-abs(t-.51)*5.5)
            rise = .166*fold + .029*u*sin(17*t) - .038*u*u
            last = max(0.,(t-.79)/.21)**2
            fracture = last*(.041*u+.016*sin(11*u)+.007*cos(23*u))
            line.append(Vector((x+.026*fold-fracture,-y-u*edge,z+rise+fracture*.8)))
        rows.append(line)
    bottom = [[v-Vector((.0007,.0004,.005)) for v in row] for row in rows]
    p.loft(rows,m.paint,closed=False,caps=False)
    p.loft(bottom,tow,closed=False,caps=False,flip=True)
    for end in (0,-1):
        p.loft([rows[end],bottom[end]],ply,closed=False,caps=False,flip=end==0)
    # A bent backing strip and the remains of the wheel-liner lip hang
    # beneath the laminate. Neither carries the released wheelhouse bolts.
    lip = []
    for i,row in enumerate(bottom):
        d = .027+.011*sin(i*.36)+.004*sin(i*1.65)
        a = row[-1]
        lip.append([row[-2],a+Vector((0,.005,-d*.61)),a+Vector((0,.008,-d))])
    p.loft(lip,m.ink,closed=False,caps=False,flip=True)
    for i in range(len(rows)-1):
        p.loft([[rows[j][-1],bottom[j][-1]] for j in (i,i+1)],
               primer if sin(i*1.377)>.42 else ply,closed=False,caps=False)
        if i%7 in (0,2):
            a = bottom[i][-1]
            b = a+Vector((.006,-.002,-.008))
            c = b+Vector((.002+.016*sin(11.*i),.008*sin(3.*i),-.012))
            p.loft([[v,v+Vector((.0016*w,0,0))] for v,w in ((a,1.),(b,.7),(c,.1))],
                   ply,closed=False,caps=False)
    trim = p.link(scene)
    # The upper and lower sockets are still on the chassis. Tie them to
    # their existing diagonal tubes with rolled edges and bent mounting ears.
    p = Part('Buckled carrier and lamp loom')
    # Damper top and mounting bridge follow the original spring axis.
    p.hose([(1.225,-.416,.522),(1.239,-.459,.555),(1.276,-.494,.589),
            (1.374,-.51,.602),(1.492,-.514,.554)],.015,m.black,12)
    p.turn((1.242,-.451,.544),(.037,.147,.355),
           [(-.039,.044),(-.035,.051),(-.029,.052),(-.026,.041),(.008,.026)],m.black,24)
    p.rod((1.242,-.451,.544),(1.296,-.464,.642),.013,m.alloy)
    p.rod((1.296,-.464,.642),(1.472,-.52,.602),.011,m.black)
    p.box((1.302,-.452,.641),(.073,.057,.039),m.black,.007)
    for x in (1.286,1.321):
        p.rod((x,-.471,.643),(x,-.487,.643),.008,m.rim,6)
    p.hose([(1.628,-.397,.227),(1.634,-.48,.232),(1.616,-.589,.272),
            (1.589,-.649,.364),(1.558,-.665,.442)],.016,m.black,12)
    p.hose([(1.528,-.667,.454),(1.541,-.622,.49),(1.553,-.57,.519),
            (1.492,-.514,.554),(1.432,-.51,.607)],.012,m.alloy,10)
    p.rod((1.542,-.294,.245),(1.612,-.424,.231),.022,m.black)
    p.rod((1.504,-.392,.139),(1.598,-.419,.236),.014,m.black)
    p.box((1.612,-.424,.231),(.071,.109,.092),m.black,.007)
    for y in (-.397,-.447):
        p.rod((1.647,y,.239),(1.655,y,.239),.009,m.rim,6)
    for y in (-.576,-.698):
        p.turn((1.568,y,.453),(1.,0.,.11),[(0,.022),(.008,.022),(.01,.014)],m.alloy,16)
        p.rod((1.577,y,.454),(1.586,y,.454),.009,m.black,6)
    # A pressed C-shaped bucket bracket ripped out of its blade mount.
    arch = []
    for t in steps(31):
        a = -.38+3.69*t
        x = 1.585+.032*sin(9*t)+.026*t
        y = -.602+.126*cos(a)
        z = .431-.118*sin(a)
        arch.append([(x+d,y+r*cos(a),z-r*sin(a)) for d,r in
                     ((-.024,0.),(-.024,.016),(-.018,.021),(.003,.021),(.003,.018),
                      (-.016,.018),(-.021,.014),(-.021,0.))])
    p.loft(arch,m.black)
    p.hose([row[3] for row in arch[4:23]],.0018,m.alloy,6)
    for i in (-1,1):
        p.hose([(1.559,-.534,.444),(1.589,-.538+i*.003,.425),(1.637,-.563,.389),
                (1.654,-.599+i*.006,.327),(1.653,-.623,.248),(1.652,-.604+i*.004,.219)],
               .0032,m.ink if i<0 else m.accent,7)
    p.box((1.652,-.601,.207),(.023,.026,.037),m.ink,.003,axis=2)
    p.box((1.652,-.601,.19),(.026,.029,.008),m.black,.001,axis=2)
    p.link(scene)
    return trim


def damage_skin(scene,amount,separated,split,rub,materials):
    """Follow the moulded arch or the exposed tub after releasing the wing."""
    from types import SimpleNamespace
    m = SimpleNamespace(**{key:bpy.data.materials[name] for key,name in (
        ('paint','Body paint'),('accent','Team accents'),('white','Porcelain white'),
        ('black','Gunmetal'),('ink','Fibre and seals'),('rim','Machined lip'),('alloy','Brushed alloy'))})
    shell = scene.objects['Centre tub and engine cover']
    # The quadrant lock changes the bonnet after the original deformation.
    # Seat both stripes and the two latch plates on the final evaluated shape.
    bpy.data.objects.remove(scene.objects['Bonnet quick releases and twin pinstripes'],do_unlink=True)
    _film(scene,m,shell)
    cuts = streaks = 0
    def mark(obj,p,n,d,length,width,seed):
        slots = {i for i,f in enumerate(obj.data.materials) if f==m.paint}
        return rub(scene,[(obj,slots)],Vector(p),Vector(n),Vector(d),
                   length,width,obj['race_part'],seed,chips=True)
    if separated:
        trim = _remnant(scene,m,*materials[:3])
        bpy.context.view_layer.update()
        # Split the evaluated shell, never the widely spaced cage of the
        # subdivision surface. Keep the centreline and stripe untouched.
        evaluated = shell.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = bpy.data.meshes.new_from_object(evaluated)
        shell.modifiers.clear()
        shell.data = mesh
        cuts += split(shell,{0},Vector((1.492,-.398,.484)),Vector((.39,-1,.21)),
                      Vector((.8,.11,-.23)),.174,.083,amount,411,lined=True)
        streaks += mark(shell,(1.46,-.39,.505),(.57,-1,.38),(1,0,-.37),.254,.079,138)
        streaks += mark(shell,(1.554,-.351,.371),(.66,-1,.13),(1,0,-.24),.423,.10,124)
        streaks += mark(trim,(1.156,-.61,.723),(.27,-.14,1),(.98,.22,-.1),.327,.105,67)
    else:
        wing, = [o for o in scene.objects if o.get('race_part')=='CornerL']
        slots = {i for i,f in enumerate(wing.data.materials) if f==m.paint}
        cuts += split(wing,slots,Vector((1.533,-.81,.511)),Vector((.79,-.56,.31)),
                      Vector((-.38,-1,.81)),.14,.085,amount,131,lined=True,group='CornerL')
        streaks += mark(wing,(1.554,-.837,.411),(.57,-1,.24),(.89,.82,-.32),.318,.10,127)
        streaks += mark(wing,(1.424,-.668,.675),(.61,-.1,1),(.39,1,-.15),.289,.075,257)
        streaks += mark(wing,(1.668,-.585,.226),(.92,-.33,0),(.38,1,-.17),.433,.064,74)
    return cuts,streaks


def seat_recess(scene):
    """Lower only the hidden shelf after the outer panels have been shaped."""
    shell = scene.objects['Centre tub and engine cover']
    if shell.modifiers:
        bpy.context.view_layer.update()
        mesh = bpy.data.meshes.new_from_object(shell.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        shell.modifiers.clear()
        shell.data = mesh
    for v in shell.data.vertices:
        x,y,z = v.co
        if -.68<x<.59 and abs(y)<.614 and z>.8:
            v.co.z -= .156*min(1.,(.59-x)/.24,(x+.68)/.25,(.614-abs(y))/.099)
    shell.data.update()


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

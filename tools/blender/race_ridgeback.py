"""Ridgeback long-travel pickup. +X nose, driver left −Y, Z up, metres."""
from math import cos, sin, sqrt, pi, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, Finishes, steps = (_parts[k] for k in ('Part','Finishes','steps'))


def _wheel(scene,m,key,pos,tyre='RIDGEBACK'):
    p = Part('Wheel'+key,'Wheel'+key)
    x,y,z = pos
    sign = -1 if y<0 else 1
    axis = (0,sign,0)
    # 1.68 m rolling diameter at the cleats. The unloaded carcass crowns
    # under the centre bars and the shoulders roll into the moulded sidewall.
    half = [(.0,.777),(.216,.777),(.375,.768),(.442,.752),(.489,.719),
            (.516,.671),(.532,.611),(.540,.563),(.539,.513),(.528,.478),
            (.512,.458),(.497,.415),(.48,.391)]
    p.turn(pos,axis,[(-u,r) for u,r in reversed(half[1:])]+half,m.rubber,80,caps=False)
    def point(a,u,r):
        return x+r*cos(a),y+sign*u,z+r*sin(a)
    for row in (-1,1):
        for j in range(20):
            rows = []
            # Stagger the tread blocks on either half. Chamfers around the
            # exposed face give each cleat a highlight even at low sun angles.
            for u,base,h,w in ((.009,.754,.824,.026),(.024,.754,.84,.042),
                               (.138,.754,.84,.047),(.317,.748,.839,.049),
                               (.421,.734,.814,.05),(.481,.716,.771,.055),
                               (.505,.699,.728,.043)):
                a = tau*j/20+.58*u+.117*u*u+(.076 if row<0 else 0)
                ring = [(-w-.009,base),(-w,h-.009),(-w+.012,h),(w-.012,h),
                        (w,h-.009),(w+.009,base)]
                rows.append([point(a+da,row*u,r) for da,r in ring])
            p.loft(rows,m.rubber,flip=sign*row>0)
    p.turn(pos,axis,[(.527,.641),(.534,.64),(.537,.634),(.531,.63)],m.ink,80,caps=False)
    for angle,label in ((pi/2,tyre),(3*pi/2,'TRACKLAB')):
        def raised(u,v):
            r = .572+.082*v
            return point(angle+sign*1.41*u,.543-.007*max(0,2*v),r)
        p.text(label,m.white,raised,1.20)
    # Deep dish and clamp ring surround the individually machined lugs.
    p.turn(pos,axis,[(-.489,.395),(-.49,.343),(-.348,.324),(.213,.321),
                     (.372,.348),(.479,.387),(.509,.402),(.511,.429)],m.black,68,caps=False)
    p.turn(pos,axis,[(.479,.395),(.521,.391),(.531,.402),(.531,.46),
                     (.516,.468),(.495,.454)],m.accent,72,caps=False)
    p.turn(pos,axis,[(.052,.084),(.13,.135),(.182,.153),(.26,.296),(.278,.326)],
           m.ink,48,caps=False)
    for j in range(24):
        a = tau*j/24
        p.turn(point(a,.528,.431),axis,[(0,.017),(.014,.016)],m.rim,6,smooth=False)
        if j%3:
            continue
        rows = []
        for r,v,k in ((.105,.207,.19),(.188,.239,.133),(.302,.299,.104),(.343,.337,.144)):
            rows.append([point(a+b*k+.39*r,v+t,r) for b,t in
                         ((-1,-.027),(-1,.018),(-.77,.029),(.77,.029),(1,.018),(1,-.027))])
        p.loft(rows,m.alloy,flip=sign<0)
        p.turn(point(a,.238,.126),axis,[(0,.017),(.023,.017)],m.rim,6,smooth=False)
    p.turn(pos,axis,[(.071,.153),(.218,.159),(.245,.144),(.259,.093),
                     (.337,.091),(.347,.078)],m.black,36)
    p.turn(pos,axis,[(.336,.068),(.36,.065)],m.rim,24)
    p.link(scene)
    hub = Part('Brake'+key,'Brake'+key)
    hub.turn((x,.614*sign,.84),axis,[(0,.048),(.06,.064)],m.black,18)
    hub.turn((x,.674*sign,.84),axis,[(0,.141),(.091,.172),(.14,.211),(.341,.194),
                                            (.418,.119),(.541,.081)],m.black,36)
    hub.turn((x,.77*sign,.84),axis,[(0,.209),(.046,.21),(.059,.19)],m.alloy,32)
    for j in range(8):
        a = tau*j/8
        hub.rod((x+.161*cos(a),sign*.752,.84+.161*sin(a)),
                (x+.161*cos(a),sign*.79,.84+.161*sin(a)),.016,m.rim,6)
    hub.link(scene)


def _dampers(p,m,a,b):
    a,b = Vector(a),Vector(b)
    axis = b-a
    length = axis.length
    p.turn(a,axis,[(0,.062),(.071,.064),(.093,.038),(length*.573,.038)],m.rim,16)
    p.turn(a,axis,[(.411*length,.074),(.44*length,.079),(.48*length,.066),
                   (length-.061,.065),(length-.016,.057)],m.accent,20)
    for t in (.462,.73,.886):
        p.turn(a,axis,[(length*t,.065),(length*t+.008,.075),(length*t+.039,.075),
                       (length*t+.046,.065)],m.black,16,caps=False)
    for pt in (a,b):
        p.rod(pt-Vector((0,.079,0)),pt+Vector((0,.079,0)),.061,m.black,16)
        p.rod(pt-Vector((0,.089,0)),pt+Vector((0,.089,0)),.033,m.rim,8)


def _underframe(scene,m):
    p = Part('Ridgeback | Triangulated frame')
    p.box((0,0,1.143),(1.318,.744,.246),m.black,.064)
    p.box((-.101,0,1.32),(.764,.671,.386),m.alloy,.041)
    p.box((-.101,0,1.107),(.902,.837,.144),m.ink,.023)
    for s in (-1,1):
        primary = [(-2.611,s*.444,1.994),(-2.493,s*.441,1.861),(-1.473,s*.411,1.546),
                   (-.65,s*.398,1.078),(-.497,s*.39,1.052),(.494,s*.39,1.052),
                   (.659,s*.398,1.078),(1.472,s*.411,1.546),(2.493,s*.441,1.861),
                   (2.611,s*.444,1.994)]
        p.hose(primary,.056,m.black,12)
        p.rod((-2.641,s*.439,2.067),(2.641,s*.439,2.067),.052,m.black,12)
        p.rod((-.725,s*.475,1.34),(.725,s*.475,1.34),.043,m.accent)
        p.rod((-.457,s*.458,1.125),(.674,s*.453,1.95),.038,m.black)
        p.rod((.457,s*.458,1.125),(-.674,s*.453,1.95),.038,m.black)
        for end in (-1,1):
            p.rod((end*.609,s*.399,1.098),(end*1.246,s*.442,2.054),.038,m.black)
            p.rod((end*1.459,s*.405,1.536),(end*1.839,s*.446,2.274),.036,m.accent)
            p.rod((end*2.396,s*.442,1.823),(end*1.814,s*.476,2.286),.036,m.black)
        # Header primaries turn away from the cabin into individual outlets.
        for i in range(4):
            x=.32-.156*i
            p.hose([(x,s*.331,1.314),(x,s*.445,1.288),(x-.053,s*.554,1.269),
                    (x-.104,s*.697,1.294),(x-.15,s*.751,1.337)],.047,m.alloy,10)
            p.rod((x-.144,s*.745,1.335),(x-.155,s*.758,1.343),.04,m.ink,12)
    for x in (-2.464,-1.67,-.85,.85,1.67,2.464):
        p.rod((x,-.532,2.062),(x,.532,2.062),.043,m.black,12)
    p.link(scene)
    axle = Part('Ridgeback | Steered axles, four links and reservoirs')
    for end in (-1,1):
        x = end*1.9
        # Route the long-travel hardpoints inboard of the swept 1.68 m
        # tyres. The outboard reduction hub pivots with the brake carrier.
        axle.turn((x,0,.84),(0,1,0),[(-.622,.043),(-.577,.093),(-.506,.094),
                  (.506,.094),(.577,.093),(.622,.043)],m.black,18)
        axle.turn((x,0,.84),(0,1,0),[(-.372,.095),(-.27,.146),(-.115,.233),
                                    (0,.245),(.115,.233),(.27,.146),(.372,.095)],m.alloy,24)
        # The removable rear cover stands proud of the cast axle housing.
        # Its machined flange carries the bolt circle and the raised filler.
        if end<0:
            axle.turn((x,0,.84),(-1,0,0),[(.12,.154),(.174,.187),(.211,.187),
                      (.221,.178),(.221,.144),(.252,.124),(.261,.104)],m.black,28)
            axle.turn((x,0,.84),(-1,0,0),[(.209,.186),(.217,.186),(.222,.177),
                      (.222,.143),(.219,.143)],m.alloy,28,caps=False)
            axle.turn((x-.258,0,.883),(-1,0,0),[(0,.033),(.015,.031)],m.alloy,6)
            for s in (-1,1):
                axle.rod((x-.237,s*.109,.831),(x-.254,s*.045,.754),.013,m.black,7)
                axle.hose([(x-.095,s*.181,.96),(x-.073,s*.255,.978),
                           (x-.084,s*.355,.946),(x-.11,s*.409,.975)],.009,m.ink,6)
        else:
            axle.turn((x,0,.84),(end,0,0),[(.167,.167),(.205,.153),(.223,.118)],m.black,24)
        axle.rod((end*.277,0,1.117),(x,0,.84),.056,m.alloy,20)
        axle.rod((x-.117*end,-.512,.793),(x-.117*end,.512,.793),.026,m.alloy)
        axle.rod((x-.117*end,-.437,.79),(x-.117*end,.291,.79),.046,m.black)
        for i in range(10):
            r = .161 if end<0 else .147
            y,z = r*cos(tau*i/10),.84+r*sin(tau*i/10)
            depth = .237 if end<0 else .219
            axle.rod((x+.192*end,y,z),(x+depth*end,y,z),.014,m.rim,6)
        for s in (-1,1):
            axle.rod((x-.117*end,s*.503,.793),(x,s*.584,.827),.034,m.black)
            axle.box((x,s*.448,.913),(.289,.121,.22),m.black,.019,axis=1)
            axle.rod((x,s*.412,.758),(end*.594,s*.448,.998),.044,m.accent,14)
            # Capture the lower rod end between the chassis clevis ears.
            for offset in (-.051,.051):
                axle.box((end*.594,s*(.448+offset),1.037),(.166,.024,.195),m.black,
                         .008,axis=1,radius=.052)
            axle.rod((end*.594,s*.365,.998),(end*.594,s*.528,.998),.031,m.rim,6)
            axle.rod((end*.594,s*.528,.998),(end*.594,s*.544,.998),.017,m.ink,6)
            axle.rod((x,s*.236,.996),(end*.674,s*.394,1.343),.039,m.black,14)
            for j in (-1,1):
                a=(x+.112*j,s*.438,.988)
                b=(x*.872+.139*j,s*.476,2.27)
                _dampers(axle,m,a,b)
                axle.rod((b[0],s*.476,2.245),(b[0],s*.411,2.038),.048,m.black)
            axle.rod((x*.762,s*.545,1.695),(x*.762,s*.545,2.115),.052,m.alloy)
            axle.hose([(x*.762,s*.545,1.708),(x*.781,s*.552,1.637),
                       (x*.815,s*.534,1.62),(x*.89,s*.509,1.746)],.011,m.ink,6)
    axle.link(scene)


def _gate(p,m,name,top):
    # All fittings stay in the same rigid group as the folded rear panel.
    # The outer light pods pivot about their last stud on a rear impact.
    pickup = name=='Ridgeback'
    x = -2.78 if pickup else -2.777
    plate = 2.19 if pickup else 2.138
    base = 1.928 if pickup else 1.89
    beam = -2.8075 if pickup else -2.836
    z = top-.078
    p.box((x-.003,0,z),(.031,.305,.087),m.black,.012,radius=.027,n=3)
    p.box((x-.021,0,z-.009),(.022,.244,.045),m.ink,.009,radius=.019)
    p.box((x-.033,0,z+.009),(.028,.197,.028),m.alloy,.006)
    p.box((x+.012,0,top-.009),(.066,1.436,.032),m.black,.008)
    # A reinforced fairlead on the centre of the transverse guard.
    p.box((beam-.004,0,base),(.048,.344,.108),m.alloy,.011,radius=.041)
    p.box((beam-.029,0,base),(.014,.226,.058),m.ink,.005,radius=.027,n=4)
    for s in (-1,1):
        p.turn((beam-.022,s*.14,base),(-1,0,0),[(0,.013),(.015,.013)],m.black,6)
        p.box((beam+.004,s*.568,base),(.027,.643,.076),m.black,.009)
        for y in (.293,.842):
            p.rod((beam,s*y,base),(beam-.018,s*y,base),.014,m.alloy,6)
        # Beaded tailgate return and fasteners clear of the type.
        p.rod((x,s*.725,plate-.149),(x,s*.725,top-.042),.008,m.ink,8)
        p.rod((x,s*.338,z),(x,s*.663,z),.021,m.paint,10)
        for y in (.356,.64):
            p.rod((x-.014,s*y,z),(x-.029,s*y,z),.011,m.alloy,6)
        for h in (-.096,.096):
            y = s*(.676 if pickup else .657)
            p.rod((x-.009,y,plate+h),(x-.025,y,plate+h),.009,m.alloy,6)
        if top>2.61:
            # Taller beds have a pressed stiffener beneath the shoulder.
            edge = [(x-.008,s*y,plate+h) for y,h in
                    ((.072,.19),(.17,.18),(.501,.18),(.652,.228),(.697,.228))]
            p.hose(edge,.016,m.paint,8)
            if name=='WildComet':
                # Heat relief at the base of each turbine cowling.
                p.box((x-.002,s*.46,z-.136),(.023,.445,.1),m.ink,.009,radius=.038)
                for i in (-1,1):
                    p.box((x-.017,s*.46,z-.136+i*.019),(.028,.384,.013),
                          m.black,.004,n=1)
        # Bolted tread plates on the lower return of each bumper hoop.
        p.box((-2.704,s*.559,1.59),(.103,.211,.028),m.black,.009)
        for i in (-1,0,1):
            p.box((-2.704,s*.559+i*.058,1.606),(.087,.029,.009),m.alloy,.003,n=1)
        cy = s*(.889 if pickup else .875)
        cz = 2.18 if pickup else 2.155
        dz = .109 if pickup else .097
        if name in ('Ridgeback','Sandcat','Breakwater','Thunderhead'):
            # Twin round sealed units in rubber grommets.
            for j in (-1,0,1):
                for i in (-1,1):
                    pos = (-2.808,cy+i*.044,cz+dz*j)
                    p.turn(pos,(-1,0,0),[(0,.042),(.019,.042),(.023,.037),(.023,.032)],
                           m.alloy,14,caps=False)
                    p.turn(pos,(-1,0,0),[(.014,.033),(.026,.033),(.032,.024)],
                           m.amber if j<0 else m.stop,14)
        else:
            guard = name in ('Firewatch','Icebreaker','Sawtooth')
            for j in (-1,0,1):
                lamp = m.amber if j<0 else m.stop
                h = cz+dz*j
                if guard:
                    p.box((-2.819,cy,h),(.036,.154,.064),lamp,.012)
                else:
                    # Split light guides follow the shoulder of the pod.
                    guide = [(-2.828,cy+s*y,h+t) for y,t in
                             ((-.066,.019),(.046,.019),(.061,.014),(.065,.004),
                              (.065,-.007),(.057,-.017),(.036,-.02),(-.066,-.02))]
                    p.hose(guide,.012,lamp,8)
                    p.box((-2.812,cy,h),(.018,.146,.069),m.ink,.008)
            if guard:
                for i in (-1,1):
                    u = cy+i*.09
                    p.hose([(-2.797,u,cz-.151),(-2.85,u,cz-.144),
                            (-2.85,u,cz+.144),(-2.797,u,cz+.151)],.009,m.alloy,8)
                    p.rod((-2.85,cy-.092,cz+i*.048),(-2.85,cy+.092,cz+i*.048),.008,m.black,8)


def _seat(p,m):
    """Cut the occupied centre tub before adding the external equipment."""
    driver=run_path(str(Path(__file__).with_name('race_driver.py')))
    driver['seat_well'](p,m,'Ridgeback')
    driver['truck_seat'](p,m,'Ridgeback')


def _panels(scene,m):
    p = Part('Ridgeback | Tub and open bed')
    p.box((0,0,1.963),(1.575,2.214,.979),m.paint,.072,axis=1,radius=.088,n=5)
    if scene.get('race_seated',False):
        _seat(p,m)
    p.box((-.789,0,2.106),(.129,1.915,.714),m.black,.041)
    # Keep generous space over the tyres for the compression stroke.
    for end in (-1,1):
        for s in (-1,1):
            tag = 'L' if s<0 else 'R'
            q = Part(('Ridgeback | Front clip ' if end>0 else 'Ridgeback | Bed ')+tag,
                     'Corner'+tag if end>0 else 'Body')
            rows,edge = [],[]
            for t in steps(68):
                x = .705+2.056*t
                k = max(0,min(1,(x-.705)/.276))
                v = min(1,abs((x-1.9)/1.152))
                roll = sqrt(max(0,1-v**3.8))
                bottom = 1.455+.802*roll
                top = 2.473-(.049 if end>0 else 0)*t**1.42
                w = 1.07+.077*k+.065*roll-.081*t**12
                y0 = .481 if end>0 else .914
                profile = [(y0,top),(.926,top),(w-.098,top-.009),(w-.046,top-.024),
                           (w-.012,top-.05),(w,top-.085),(w,bottom+.076),(w-.008,bottom+.029),
                           (w-.033,bottom+.006),(w-.054,bottom),(w-.072,bottom+.003),
                           (w-.074,bottom+.03),(w-.058,top-.098),(y0,top-.081)]
                rows.append([(end*x,s*y,z) for y,z in profile])
                edge.append((end*x,s*(w-.019),bottom+.016))
            q.loft(rows,m.paint,flip=s==end)
            q.hose(edge,.016,m.black,7)
            q.hose([r[2] for r in rows],.011,m.accent)
            if end<0:
                q.box((-1.728,s*.972,2.505),(2.042,.157,.102),m.paint,.031)
                q.box((-1.728,s*.972,2.562),(2.038,.169,.018),m.ink,.006)
                for i in range(10):
                    q.rod((-2.62+.193*i,s*.976,2.563),(-2.62+.193*i,s*.976,2.577),.013,m.rim,6)
            q.link(scene)
    p.box((-1.726,0,2.271),(2.038,1.924,.092),m.black,.029)
    for i in range(-9,10):
        p.box((-1.726,i*.093,2.316),(1.945,.042,.022),m.ink,.009,n=1)
    p.box((-2.718,0,2.205),(.124,2.142,.538),m.paint,.041)
    p.box((-2.786,0,2.19),(.03,1.406,.273),m.black,.012)
    p.text('RIDGEBACK',m.white,lambda u,v:(-2.807,-1.23*u,2.188+.161*v),1.11)
    p.box((-2.741,0,1.928),(.133,2.145,.128),m.black,.022)
    for s in (-1,1):
        p.box((-2.773,s*.889,2.182),(.079,.211,.375),m.ink,.026,radius=.045,n=4)
        p.hose([(-2.672,s*.721,1.924),(-2.706,s*.704,1.678),(-2.694,s*.613,1.581),
                (-2.663,s*.445,1.587),(-2.656,s*.402,1.78),(-2.649,s*.396,1.945)],.033,m.rim)
    _gate(p,m,'Ridgeback',2.474)
    p.link(scene)


def _front(scene,m):
    p = Part('Ridgeback | Bonnet and cooling stack')
    rows = []
    def skin(t,u):
        return (.709+2.047*t,.706*u,2.483-.055*t**1.45-.004*u*u)
    for t in steps(29):
        rows.append([skin(t,2*u-1) for u in steps(12)])
    p.loft(rows,m.paint,closed=False,caps=False,flip=True)
    p.box((1.693,0,2.343),(2.031,1.394,.167),m.black,.043)
    p.box((2.672,0,2.167),(.147,1.606,.564),m.paint,.036,axis=0,radius=.081,n=5)
    p.box((2.756,0,2.116),(.131,1.531,.409),m.black,.037,radius=.102,n=4)
    p.box((2.818,0,2.116),(.024,1.432,.328),m.ink,.011,radius=.089,n=4)
    for j in range(-5,6):
        p.box((2.829,j*.118,2.116),(.045,.034,.291),m.alloy,.011)
    p.box((2.854,0,2.128),(.031,.379,.135),m.paint,.013)
    p.text('TL',m.white,lambda u,v:(2.874,.212*u,2.126+.104*v))
    for s in (-1,1):
        for inner,outer,mat in ((.257,.461,m.black),(.483,.519,m.accent)):
            strips = []
            for t in steps(25):
                strips.append([(x,y,z+.003) for x,y,z in
                               (skin(t,s*inner/.706),skin(t,s*outer/.706))])
            p.loft(strips,mat,closed=False,caps=False,flip=s>0)
        p.rod((2.628,s*.402,2.137),(2.674,s*.999,2.074),.036,m.black)
        p.rod((2.23,s*.487,2.048),(2.654,s*.973,2.039),.027,m.alloy)
        p.hose([(2.577,s*.536,2.218),(2.634,s*.657,2.103),(2.655,s*.937,2.081)],.012,m.ink)
        key = 'LampL' if s<0 else 'LampR'
        q = Part(key+' double driving lights',key)
        q.box((2.709,s*.956,2.132),(.145,.461,.325),m.black,.034,radius=.097,n=5)
        for j in (-1,1):
            centre = (2.766,s*(.961+j*.108),2.156)
            q.turn(centre,(1,0,0),[(0,.101),(.021,.106),(.041,.096),(.042,.083)],m.rim,32)
            q.turn(centre,(1,0,0),[(.04,.082),(.05,.074),(.051,.063)],m.led,32,caps=False)
            q.turn(centre,(1,0,0),[(.041,.062),(.048,.053),(.053,.038)],m.black,28)
            q.turn(centre,(1,0,0),[(.053,.038),(.066,.03),(.069,.019)],m.led,24)
        q.box((2.791,s*.93,2.02),(.022,.267,.038),m.amber,.008)
        q.link(scene)
    p.link(scene)
    q = Part('Ridgeback | Front crossbar','Lip')
    q.box((2.739,0,1.891),(.177,2.213,.157),m.black,.038,axis=2,radius=.084,n=5)
    q.box((2.819,0,1.911),(.026,1.827,.045),m.accent,.009)
    for s in (-1,1):
        q.hose([(2.721,s*.672,1.957),(2.736,s*.67,1.672),(2.741,s*.627,1.591),
                (2.739,s*.467,1.591),(2.736,s*.425,1.659),(2.72,s*.426,1.888)],.035,m.alloy,10)
        for u in (.312,.794,.998):
            q.rod((2.813,s*u,1.861),(2.846,s*u,1.861),.015,m.alloy,6)
    q.link(scene)


def _cab(scene,m):
    p = Part('Ridgeback | Bowed glazing and pillars')
    rows = []
    for x,w,z in ((.659,.78,3.292),(.618,.84,3.337),(.496,.869,3.367),
                  (.219,.894,3.379),(-.443,.894,3.379),(-.598,.889,3.371),
                  (-.681,.863,3.343),(-.728,.796,3.304)):
        half = [(0,z),(.691*w,z-.006),(.891*w,z-.018),(.962*w,z-.033),
                (w,z-.057),(.993*w,3.242),(.943*w,3.221),(0,3.218)]
        rows.append([(x,y,h) for y,h in half+[(-y,v) for y,v in reversed(half[1:-1])]])
    p.loft(rows,m.paint)
    def windshield(u,t):
        return (.94-.38*t+.047*(1-u*u),u*(.978-.112*t),2.415+.844*t)
    p.loft([[windshield(2*u-1,t) for u in steps(23)] for t in steps(8)],
           m.glass,closed=False,caps=False)
    p.box((-.685,0,2.848),(.073,1.769,.815),m.paint,.024)
    p.box((-.728,0,2.85),(.02,1.461,.57),m.black,.008,radius=.057)
    for t in (.064,.955):
        p.hose([windshield(2*u-1,t) for u in steps(27)],.028,m.ink)
    for s in (-1,1):
        p.rod(windshield(s,0),windshield(s,1),.061,m.paint,16)
        p.loft([[(-.673,s*(.98-.114*t),2.433+.821*t),windshield(s,t)]
                for t in steps(10)],m.glass,closed=False,caps=False,flip=s>0)
        p.rod((-.626,s*.976,2.401),(-.626,s*.869,3.272),.109,m.paint,16)
        p.rod((-.498,s*.98,2.468),(-.498,s*.868,3.257),.024,m.ink)
        p.rod((-.621,s*.976,2.475),(.928,s*.976,2.475),.024,m.ink)
        p.rod((.752,s*.958,2.557),(.786,s*1.257,2.651),.026,m.black)
        p.box((.785,s*1.264,2.69),(.158,.252,.183),m.paint,.039,radius=.065,n=4)
        p.box((.703,s*1.264,2.69),(.019,.211,.14),m.rim,.008,radius=.046,n=4)
        for x in (-.622,.633):
            p.rod((x,s*1.109,1.588),(x,s*1.109,2.358),.008,m.ink,6)
        p.box((-.486,s*1.112,2.282),(.169,.037,.044),m.black,.013,axis=1)
        p.text('RIDGEBACK',m.white,lambda u,v:(-s*1.121*u,s*1.111,2.03+.231*v))
        p.box((0,s*1.112,1.811),(1.266,.016,.076),m.black,.005,axis=1)
        p.text('TRACKLAB',m.accent,lambda u,v:(-s*.697*u,s*1.124,1.814+.065*v),1.25)
        p.box((0,s*1.113,1.682),(1.271,.016,.048),m.accent,.005,axis=1)
        p.rod((-.684,s*1.137,1.496),(.684,s*1.137,1.496),.034,m.black)
    p.link(scene)
    cockpit = Part('Ridgeback | Central seat and welded safety cell')
    seated = scene.get('race_seated',False)
    if seated:
        cockpit.box((.722,0,2.466),(.258,1.702,.064),m.black,.019)
    else:
        cockpit.box((-.072,0,2.453),(1.518,1.744,.09),m.ink,.04)
        cockpit.box((-.247,0,2.775),(.209,.535,.702),m.ink,.081)
        cockpit.box((.62,0,2.539),(.492,1.702,.159),m.black,.042)
    for s in (-1,1):
        if not seated:
            cockpit.box((-.123,s*.101,2.759),(.056,.076,.577),m.accent,.02)
        cockpit.rod((-.53,s*.783,2.354),(-.53,-s*.783,3.191),.037,m.alloy)
        cockpit.rod((-.53,s*.783,3.16),(.51,s*.766,3.16),.037,m.alloy)
        cockpit.rod((.51,s*.766,3.16),(.772,s*.819,2.384),.037,m.alloy)
        cockpit.rod((-.51,s*.844,2.411),(.432,s*.797,3.131),.027,m.black)
    if not seated:
        cockpit.rod((.564,0,2.529),(.274,0,2.675),.039,m.black)
        cockpit.hose([(.274+.073*sin(tau*t),.186*cos(tau*t),2.675+.172*sin(tau*t))
                      for t in steps(32)],.019,m.ink,10)
    cockpit.link(scene)


def _rack(scene,m):
    p = Part('Ridgeback | Twin hoops, deck struts and spotlights')
    for i in range(2):
        x = -.951-i*.166
        arc = [(x,-.834,2.299),(x,-.804,3.161)]
        arc += [(x,-.668-.136*cos(t*pi/2),3.161+.136*sin(t*pi/2)) for t in steps(8) if t]
        arc += [(x,.668+.136*sin(t*pi/2),3.161+.136*cos(t*pi/2)) for t in steps(8)]
        arc += [(x,.834,2.299)]
        p.hose(arc,.052,m.rim,14)
        for s in (-1,1):
            p.rod((x,s*.786,3.226),(x-.946,s*.823,2.341),.041,m.alloy,12)
            p.box((x-.946,s*.823,2.331),(.217,.152,.041),m.black,.008)
    for s in (-1,1):
        for y in (.241,.686):
            centre = (-.987,s*y,3.426)
            p.rod((-.978,s*y,3.278),centre,.022,m.black)
            p.turn(centre,(1,0,0),[(-.052,.063),(-.028,.105),(.082,.109),(.094,.093)],m.black,32)
            p.turn(centre,(1,0,0),[(.093,.091),(.103,.087),(.112,.064)],m.led,32)
            for u in (-1,0,1):
                p.rod((-.873,s*y+u*.046,3.359),(-.873,s*y+u*.046,3.493),.005,m.black,6)
    p.link(scene)


def _deform(scene,crush,separated):
    """Twist the front cage at the left rail without moving the steered axles."""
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
                    bs['Base Color'].default_value = (.012,.016,.018,1)
                    slot.material = failed
            for v in obj.data.vertices:
                x,y,z = v.co
                a = 1.99*crush
                v.co.x = 2.709-.933*crush+(x-2.709)*cos(a)-(z-2.132)*sin(a)
                v.co.y += .147*crush
                v.co.z = 2.132-.633*crush+(x-2.709)*sin(a)+(z-2.132)*cos(a)
        else:
            for v in obj.data.vertices:
                x,y,z = v.co
                if x<1.677 or y>.474 or z<1.457:
                    continue
                w = min(1,(x-1.677)/.982)*min(1,(.474-y)/1.218)
                ridge = max(0,1-abs(x-2.184+.244*y)/.118)
                fold = max(0,1-abs(x-2.404+.133*y)/.076)
                if x>2.65 and abs(y)<.21 and 2.043<z<2.213:
                    # The small badge and lettering remain on the same flat land.
                    w = (.474-y)/1.218
                    v.co.x -= .911*crush*w
                    v.co.y -= .09*crush*w
                    v.co.z -= .217*crush*w
                    continue
                v.co.x -= crush*w*(.911+.048*sin(y*13+z*4))
                v.co.y -= crush*w*(.09+.394*ridge-.217*fold)
                v.co.z += crush*w*(.813*ridge-.426*fold-.217)
                if group=='Lip':
                    v.co.z+=.089*crush*w
                    if obj.name.startswith('Icebreaker'):
                        # The blade rotates up on its hitch when the left
                        # mount folds. The stamped lower edge clears the tyre.
                        v.co.z+=1.02*crush*w
        obj.data.update()


def build(scene):
    m = Finishes((.615,.101,.009),(.932,.391,.019))
    _underframe(scene,m)
    _panels(scene,m)
    _front(scene,m)
    _cab(scene,m)
    _rack(scene,m)
    pivots = dict(CornerL=(1.859,-.927,2.284),CornerR=(1.859,.927,2.284),
                  LampL=(2.709,-.956,2.132),LampR=(2.709,.956,2.132),Lip=(2.739,0,1.891))
    for key in ('FL','FR','RL','RR'):
        pos = (1.90 if key[0]=='F' else -1.90,-1.355 if key[1]=='L' else 1.355,.84)
        pivots['Wheel'+key] = pos
        _wheel(scene,m,key,pos)
    return {'pivots':pivots,'deform':_deform}

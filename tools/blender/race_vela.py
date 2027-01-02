"""Vela F26 open-wheel car, metres. Nose along +X, driver left −Y.

The front wing has no lamps. LampL/R in the shared player attachment table represent
the endplates. CornerL/R carry the swept planes and Lip carries the centre bib.
"""
from math import cos, sin, sqrt, pi, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, Finishes, steps = (_parts[k] for k in ('Part','Finishes','steps'))


def _loft(stations, n=5):
    """Interpolate matching sections without overshooting local peaks."""
    def tangent(a,b):
        return 2*a*b/(a+b) if a*b>0 else 0
    for i,(p,q) in enumerate(zip(stations,stations[1:])):
        prev,nxt = stations[max(0,i-1)],stations[min(len(stations)-1,i+2)]
        for j in range(n):
            t = j/n
            yield tuple(a+(b-a)*t*t*(3-2*t)+t*(1-t)*(
                (1-t)*tangent(a-u,b-a)-t*tangent(b-a,v-b))
                for u,a,b,v in zip(prev,p,q,nxt))
    yield stations[-1]


def _power(value, power=.65):
    return abs(value)**power if value>=0 else -abs(value)**power


def _shell(p, stations, mat, *, roundness=.65, n=32):
    # Sections travel towards the rear, with the local profile winding clockwise.
    rows = []
    for x,w,base,top in _loft(stations):
        rows.append([(x,w*_power(sin(tau*i/n),roundness),
                      .5*(top+base)+.5*(top-base)*_power(cos(tau*i/n),roundness))
                     for i in range(n)])
    p.loft(rows,mat)


def _chassis(scene,m):
    p = Part('Vela | Survival cell and prow')
    nose = [(2.579,.051,.157,.211),(2.551,.085,.141,.231),(2.49,.104,.143,.264),
            (2.281,.119,.197,.327),(1.802,.164,.229,.471),(1.492,.191,.19,.562),
            (1.061,.234,.118,.637),(.729,.26,.071,.677),(.515,.298,.065,.675),
            (.417,.316,.065,.657),(.383,.312,.107,.622)]
    _shell(p,nose,m.paint)
    crowns = list(_loft(nose))
    def printed(x,y):
        j = next(i for i,row in enumerate(crowns) if row[0]<=x)
        p0,p1 = crowns[j-1],crowns[j]
        t = (p0[0]-x)/(p0[0]-p1[0])
        _,w,b,h = (a+t*(b-a) for a,b in zip(p0,p1))
        return x,y,.5*(b+h)+.5*(h-b)*(1-abs(y/w)**(2/.65))**(.65/2)+.002
    p.text('26',m.white,lambda u,v:printed(1.403-.269*v,.211*u))
    p.text('VELA',m.white,lambda u,v:printed(1.742-.079*v,.164*u))
    _shell(p,[(-.355,.339,.062,.709),(-.54,.339,.065,.781),(-.819,.309,.072,.756),
              (-1.145,.261,.086,.636),(-1.59,.195,.114,.52),(-2.141,.163,.189,.407),
              (-2.234,.137,.203,.378)],m.paint)
    p.box((0,0,.196),(.947,.621,.256),m.ink,.055)
    # Open cockpit, with fibre returns rather than a solid slab under the halo.
    for s in (-1,1):
        rows = []
        for t in steps(30):
            u = 2*t-1
            x = .489-.962*t
            inner = .236*(1-.447*u**4)
            outer = .313+.026*sin(pi*t)
            top = .635+.037*u*u+.035*t
            rows.append([(x,s*y,z) for y,z in
                         ((inner,.22),(inner,top-.021),(inner+.017,top),
                          (outer-.029,top+.011),(outer,top-.014),(outer+.01,.493),
                          (outer,.162),(.258,.087),(.201,.078))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([r[2] for r in rows],.013,m.ink)
        # Two thin accent strips ride the edge of the nose.
        p.loft([[(x,s*w*u,(a+b)*.5+(b-a)*.5*(1-u**(2/.65))**(.65/2)+.0023)
                 for u in (.672,.809)] for x,w,a,b in _loft(nose[2:-1])],m.accent,
               closed=False,caps=False,flip=s<0)
        p.rod((.55,.254*s,.622),(.487,.549*s,.73),.013,m.black)
        p.rod((.466,.252*s,.646),(.476,.448*s,.719),.011,m.black)
        p.box((.49,.536*s,.747),(.11,.189,.074),m.paint,.023,radius=.035,n=4)
        p.box((.433,.536*s,.747),(.014,.162,.055),m.ink,.005,radius=.024)
        p.box((.425,.536*s,.747),(.004,.151,.049),m.rim,.001,radius=.021)
        p.box((.549,.536*s,.74),(.011,.137,.014),m.accent,.003)
    p.link(scene)

    p = Part('Vela | Airbox and spine')
    _shell(p,[(-.365,.143,.651,.972),(-.438,.176,.637,1.099),(-.513,.182,.576,1.123),
              (-.717,.155,.557,1.067),(-1.154,.128,.451,.866),(-1.614,.101,.39,.641),
              (-2.126,.079,.308,.461)],m.paint,roundness=.78)
    # Triangular ram-air mouth with a radiused lower edge and an upper fin.
    for dx,size,mat in ((.0,1,m.accent),(.007,.86,m.ink)):
        rows = []
        for x,k in ((-.454,.876),(-.393,.991),(-.359,1),(-.352,.97)):
            row = []
            for i in range(32):
                a = tau*i/32
                y = .141*size*k*sin(a)*(1-.236*cos(a))
                z = .955+.105*size*k*cos(a)
                row.append((x+dx-.23*(z-.955),y,z))
            rows.append(row)
        p.loft(rows,mat,flip=True)
    p.rod((-.331,0,.887),(-.379,0,1.042),.011,m.black)
    p.loft([[(x,-.011,b),(x,-.008,t),(x,.008,t),(x,.011,b)] for x,b,t in
            _loft([(-.521,1.011,1.124),(-.774,.94,1.084),(-1.331,.681,.955),
                   (-1.84,.483,.718),(-1.934,.456,.645)])],m.black)
    for s in (-1,1):
        p.text('26',m.white,lambda u,v:(-1.383-s*.191*u,s*.012,.842+.121*v))
    p.rod((.927,0,.639),(.898,0,.782),.005,m.ink)
    p.rod((1.039,0,.621),(1.038,0,.701),.004,m.ink)
    p.link(scene)


def _floor(scene,m):
    p = Part('Vela | Ground effect floor and diffuser')
    rows = []
    for x,w,z in _loft([(1.17,.202,.048),(.879,.426,.045),(.77,.653,.044),
                         (.441,.821,.043),(-.642,.816,.046),(-1.17,.752,.055),
                         (-1.353,.539,.067),(-1.751,.51,.093),(-2.276,.544,.208),
                         (-2.338,.542,.23)]):
        curve = [(0,z+.079),(.321,z+.108),(.522,z+.129),(.779,z+.096),
                 (.963,z+.042),(1,z+.021),(.996,z+.009),(.932,z+.016),
                 (.732,z+.058),(.419,z+.063),(.219,z+.018),(0,z+.009)]
        rows.append([(x,u*w,h) for u,h in curve+[(-y,v) for y,v in reversed(curve[1:-1])]])
    p.loft(rows,m.black)
    for s in (-1,1):
        p.hose([(r[5][0],s*r[5][1],r[5][2]) for r in rows[5:32]],.006,m.accent)
        for i in range(4):
            p.loft([[(.999-.49*t-.051*i,s*(.259+.094*i+.177*t),.072+.035*v+.042*sin(pi*t)*v)
                     for v in (0,1)] for t in steps(8)],m.ink,caps=False,closed=False,flip=s<0)
    for i in range(-3,4):
        rows = []
        for t in steps(9):
            x = -1.623-.738*t
            y = .157*i*(.91+.13*t)
            h = .103+.172*t*t
            rows.append([(x,y+v,z) for v,z in ((-.005,.046),(-.005,h),(.005,h),(.005,.046))])
        p.loft(rows,m.ink)
    p.link(scene)


def _pods(scene,m):
    p = Part('Vela | Undercut sidepods')
    # Power-unit inlets narrow behind the cockpit and turn down to the floor.
    station = [(.56,.306,.653,.452,.568),(.479,.307,.727,.342,.61),
               (.302,.303,.784,.231,.601),(.01,.287,.801,.179,.566),
               (-.362,.247,.771,.138,.526),(-.805,.221,.659,.133,.398),
               (-1.197,.191,.488,.118,.32),(-1.461,.158,.332,.12,.258)]
    for s in (-1,1):
        rows = []
        for x,i,o,b,h in _loft(station,9):
            row = [(i,b+.013),(i,h-.038),(i+.041,h-.003),(i+(o-i)*.51,h+.017),
                   (o-.067,h+.012),(o-.021,h),(o,h-.024),(o+.008,h-.073),
                   (o-.015,h-.134),(o-(o-i)*.208,b+.035),(o-(o-i)*.437,b)]
            rows.append([(x,s*y,z) for y,z in row])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([row[5] for row in rows],.007,m.accent)
        p.box((.553,s*.484,.507),(.048,.389,.132),m.black,.014,radius=.049,n=4)
        p.box((.58,s*.484,.506),(.016,.35,.103),m.ink,.005,radius=.043,n=4)
        for i in range(15):
            y = s*(.34+.020*i)
            p.rod((.59,y,.474),(.59,y,.538),.0018,m.black,5)
        for i in range(7):
            j = 36+i*2
            a,b = rows[j][2],rows[j+1][4]
            p.rod((a[0],a[1],a[2]+.01),(b[0],b[1],b[2]+.011),.008,m.ink,7)
        # The wordmark follows the changing maximum width of the intake.
        def outside(u,v):
            x = -.019-s*.489*u
            j = next(j for j in range(1,len(rows)) if rows[j][7][0] <= x)
            a,b = rows[j-1][7],rows[j][7]
            f = (a[0]-x)/(a[0]-b[0])
            return x,a[1]+(b[1]-a[1])*f+.002*s,a[2]+(b[2]-a[2])*f+.091*v
        p.text('VELA',m.white,outside,1.19)
    p.link(scene)


def _foil(part,stations,mat,flip=False):
    """Cambered sections with a round leading edge and finite trailing edge."""
    rows = []
    for x,y,z,chord,thickness,rise in stations:
        def surface(t,side):
            s = (1-cos(pi*t))/2
            half = thickness*(.845*sqrt(s)*(1-s)+.043)
            arc = rise*(.21*s+.79*s*s)
            return x-chord*s,y,z+arc+side*half
        rows.append([surface(j/12,1) for j in range(13)]+
                    [surface(j/12,-1) for j in range(12,-1,-1)])
    part.loft(rows,mat,flip=not flip)


def _rear_hardware(scene,m):
    """Beam wing with a swan neck over the tailpipe and a sealed rain array."""
    p=Part('Vela | Beam wing and centre lamp')
    # The lower foil clears the complete exhaust cone even at its leading
    # edge. Keep its original camber and both outboard attachment heights.
    def beam(u):
        lift=.121*max(0.,1.-(u/.428)**2)**2
        return (-2.16-.029*u*u,.531*u,.486+.059*u**4+lift,.217,.048,.07)
    _foil(p,[beam(2*t-1) for t in steps(30)],m.black)

    # Carry the full array out past the diffuser exit. Keep each of the
    # five rows inside the central protected section of the crash box.
    p.loft([[(x,y,z+v) for y,v in _parts['rounded'](w,h,r,3)]
            for x,w,h,r,z in ((-2.156,.184,.131,.025,.306),
                              (-2.287,.157,.142,.019,.296),
                              (-2.364,.152,.151,.018,.29))],m.ink,flip=True)
    p.box((-2.363,0,.29),(.016,.14,.146),m.black,.005,radius=.014)
    for j in range(5):
        for k in range(4):
            centre=(-2.369,(k-1.5)*.026,.29+(j-2)*.026)
            p.turn(centre,(-1,0,0),[(0,.011),(.005,.011),(.008,.009),
                   (.01,.005)],m.stop,8)
    for s in (-1,1):
        for dz in (-.057,.057):
            p.rod((-2.362,s*.059,.29+dz),(-2.374,s*.059,.29+dz),.004,m.alloy,6)

        # The upright signal cassette is retained by the endplate. The
        # six emitting cells sit inside the swept trailing edge profile.
        p.box((-2.56,s*.523,.927),(.039,.071,.168),m.ink,.007,radius=.019)
        p.box((-2.577,s*.515,.927),(.019,.046,.16),m.black,.005,radius=.016)
        for i in range(6):
            p.box((-2.587,s*.515,.927+.02*(i-2.5)),(.013,.026,.016),m.stop,.003,n=1)
        for z in (.857,.997):
            p.rod((-2.582,s*.515,z),(-2.591,s*.515,z),.004,m.alloy,6)

        # Clevis pin and reinforcing plate on each wing support.
        p.box((-2.21,s*.115,.799),(.094,.057,.058),m.black,.008,axis=1,radius=.027)
        p.rod((-2.21,s*.082,.799),(-2.21,s*.154,.799),.013,m.alloy,8)
        p.box((-2.337,s*.523,.598),(.082,.042,.071),m.black,.007,axis=1,radius=.024)
        p.rod((-2.337,s*.493,.599),(-2.337,s*.557,.599),.013,m.alloy,8)

    # External clamp and rolled hot-side rim. The opening stays hollow.
    p.turn((-1.87,0,.442),(-1,0,.059),[(.306,.076),(.31,.084),(.331,.085),
           (.335,.079)],m.black,24,caps=False)
    p.turn((-1.87,0,.442),(-1,0,.059),[(.426,.089),(.429,.091),(.435,.091),
           (.438,.086),(.437,.082)],m.rim,32,caps=False)
    p.turn((-1.87,0,.442),(-1,0,.059),[(.301,.069),(.397,.071),(.412,.073),(.413,.079)],
           m.ink,40,caps=False)
    p.link(scene)


def _wings(scene,m):
    # The centre bib, each stack and each endplate have their own damage pivot.
    p = Part('Vela | Centre bib','Lip')
    _foil(p,[(2.618-.023*u*u,.232*u,.094+.011*u*u,.366,.069,.021)
             for u in (t*2-1 for t in steps(16))],m.black)
    for s in (-1,1):
        p.rod((2.44,s*.066,.211),(2.485,s*.076,.099),.031,m.black)
        p.rod((2.38,s*.072,.241),(2.369,s*.099,.102),.016,m.alloy)
    p.link(scene)
    for s in (-1,1):
        label = 'L' if s<0 else 'R'
        q = Part('Vela | Wing cascade '+label,'Corner'+label)
        for i,mat in enumerate((m.black,m.paint,m.black,m.accent)):
            rows = []
            for u in steps(20):
                y = .173+.779*u if not i else .117+.835*u
                x = 2.598-.097*i-.045*u+.035*sin(pi*u)
                z = .104+.044*i+(.016+i*.012)*u-.019*sin(pi*u)
                chord = .338-.034*u if not i else .194-.009*i
                rows.append((x,y*s,z,chord,.059 if not i else .033,.017 if not i else .063+.013*u))
            _foil(q,rows,mat,flip=s<0)
        for t in (.081,.435,.813):
            y = s*(.164+.773*t)
            q.rod((2.33,y,.108),(2.252,y,.238+.021*t),.007,m.black)
            q.rod((2.393,y,.121),(2.31,y,.211+.029*t),.006,m.black)
        q.rod((2.49,.088*s,.184),(2.47,.204*s,.112),.019,m.alloy)
        q.link(scene)
        p = Part('Vela | Front endplate '+label,'Lamp'+label)
        rows = []
        for x,z,b,y in _loft([(2.603,.138,.093,.939),(2.57,.196,.073,.948),
                               (2.425,.274,.072,.953),(2.216,.36,.078,.953),
                               (2.145,.386,.092,.949),(2.118,.388,.133,.945)]):
            rows.append([(x,s*(y+v),h) for v,h in ((-.013,b),(-.012,z-.008),
                         (-.006,z),(.009,z),(.014,z-.007),(.013,b))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([r[2] for r in rows],.006,m.accent)
        _foil(p,[(2.523,s*(.959+.038*u),.112+.015*u,.29-.057*u,.034,.031)
                 for u in steps(6)],m.black,flip=s<0)
        p.text('26',m.white,lambda u,v:(2.311-s*.147*u,s*.972,.214+.104*v))
        p.link(scene)

    p = Part('Vela | Rear aerofoil and actuators')
    for x,z,chord,thickness,rise,mat in ((-2.057,.81,.288,.079,.081,m.black),
                                          (-2.309,.896,.237,.071,.122,m.paint)):
        _foil(p,[(x-.029*u*u,.531*u,z+.059*u**4,chord,thickness,rise)
                 for u in (t*2-1 for t in steps(22))],mat)
    for s in (-1,1):
        rows = []
        for x,z,b,y in _loft([(-2.086,.824,.727,.512),(-2.129,.902,.614,.531),
                               (-2.31,1.04,.529,.541),(-2.51,1.099,.631,.544),
                               (-2.574,1.103,.769,.545)]):
            rows.append([(x,s*(y+v),h) for v,h in ((-.012,b),(-.013,z-.02),(-.008,z),
                         (.006,z),(.012,z-.017),(.011,b))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([r[2] for r in rows],.006,m.accent)
        for k in range(3):
            p.rod((-2.414-.049*k,s*.551,.727+.04*k),(-2.352-.049*k,s*.554,.803+.04*k),
                  .008,m.black,7)
        p.rod((-2.017,s*.084,.319),(-2.219,s*.116,.841),.026,m.black,12)
        p.rod((-2.126,s*.097,.369),(-2.231,s*.12,.839),.013,m.alloy)
    p.rod((-2.152,0,.834),(-2.306,0,1.035),.013,m.black)
    p.rod((-2.306,0,1.035),(-2.461,0,.996),.011,m.alloy)
    p.box((-2.548,0,.97),(.021,1.047,.113),m.ink,.009)
    p.text('TRACKLAB',m.white,lambda u,v:(-2.561,-.844*u,.969+.085*v),1.23)
    p.turn((-1.87,0,.442),(-1,0,.059),[(0,.066),(.267,.078),(.408,.089),
                                       (.432,.09),(.435,.083),(.336,.075)],m.alloy,40,caps=False)
    p.rod((-2.175,0,.459),(-2.185,0,.46),.076,m.ink,32)
    p.link(scene)
    _rear_hardware(scene,m)


def _fixed_driver(p,m):
    p.box((-.232,0,.557),(.18,.408,.414),m.ink,.065)
    p.box((.342,0,.592),(.126,.327,.105),m.black,.027)
    p.box((.186,0,.637),(.073,.261,.146),m.ink,.02,radius=.042)
    p.box((.204,0,.653),(.055,.122,.061),m.black,.011)
    for s in (-1,1):
        p.box((.182,s*.121,.64),(.086,.048,.163),m.black,.018)
        p.hose([(-.127,s*.129,.646),(.034,s*.19,.517),(.145,s*.134,.63)],.046,m.paint,12)
        p.rod((-.186,s*.091,.699),(.023,s*.098,.504),.02,m.accent)
        p.turn((.153,s*.126,.638),(1,0,0),[(-.052,.014),(-.039,.044),
                                          (.038,.046),(.054,.021)],m.black,16)
        for j in range(4):
            p.rod((.206,s*(j+.5)*.019,.708),(.206,s*(j+.5)*.019,.714),
                  .0056,m.amber if j>1 else m.accent,8)
    # Original helmet with a tapered chin guard, visor band and pivot covers.
    p.turn((-.109,0,0),(0,0,1),[(.629,.083),(.65,.142),(.707,.163),(.776,.163),
                                (.842,.149),(.889,.119),(.921,.071),(.933,.025)],m.accent,48)
    def band(low,high,rad,mat):
        p.loft([[(-.109+rad*cos(t),rad*sin(t),z+.025*(1-cos(t)))
                 for t in ((u*2-1)*1.8 for u in steps(44))]
                for z in (low,high)],mat,closed=False,caps=False)
    band(.734,.813,.166,m.ink)
    band(.747,.796,.169,m.black)
    band(.704,.714,.166,m.paint)
    p.turn((.033,0,.688),(1,0,.26),[(0,.064),(.028,.057),(.039,.039)],m.accent,24)
    p.rod((.071,-.025,.696),(.071,.025,.696),.007,m.ink)
    p.hose([(-.105+.116*cos(a),.123*sin(a),.894-.015*abs(sin(a)))
            for a in (tau*t for t in steps(36))],.006,m.paint)
    for s in (-1,1):
        p.rod((-.102,s*.161,.788),(-.102,s*.176,.788),.017,m.alloy,12)


def _driver(scene,m):
    p = Part('Vela | Safety hoop and cockpit')
    if scene.get('race_seated',False):
        run_path(str(Path(__file__).with_name('race_open.py')))['fit'](scene,m,'Vela')
    else:
        _fixed_driver(p,m)
    # Curved halo rail, rear anchor plates and front load post.
    rail = [(-.392,-.246,.723),(-.346,-.265,.782),(-.225,-.29,.892),(-.094,-.299,.926)]
    rail.extend([(.31*cos(t)+.019,.297*sin(t),.947+.015*cos(t))
                 for t in (pi*(u-.5) for u in steps(34))])
    rail.extend([(-.094,.299,.926),(-.225,.29,.892),(-.346,.265,.782),(-.392,.246,.723)])
    p.hose(rail,.029,m.black,14)
    p.hose([(.49,0,.645),(.456,0,.745),(.35,0,.929),(.329,0,.963)],.022,m.black,14)
    for s in (-1,1):
        p.rod((-.404,s*.243,.665),(-.382,s*.243,.768),.045,m.black)
        p.rod((-.386,s*.263,.704),(-.386,s*.309,.704),.009,m.rim,8)
    p.link(scene)


def _wheel(scene,m,key,pos):
    p = Part('Wheel'+key,'Wheel'+key)
    x,y,z = pos
    sign = -1 if y<0 else 1
    axis = (0,sign,0)
    d = .151 if key[0]=='F' else .159
    # Smooth slick shoulder, circumferential moulding seams and turned bead.
    def spin(profile,mat,n=80):
        p.turn(pos,axis,[(u*d,r) for u,r in profile],mat,n,caps=False)
    spin([(-.96,.233),(-.993,.284),(-.991,.318),(-.95,.342),(-.884,.353),
          (-.74,.358),(-.52,.36),(0,.36),(.52,.36),(.74,.358),(.884,.353),
          (.95,.342),(.988,.322),(.997,.31),(1,.292),(.996,.267),(.961,.246),
          (.95,.234)],m.rubber,96)
    spin([(.993,.314),(.999,.319),(.989,.323)],m.accent,96)
    spin([(.984,.254),(.993,.255),(.993,.257),(.985,.258)],m.rubber)
    spin([(-.954,.239),(-.967,.228),(-.862,.216),(.845,.214),(.921,.228),
          (.975,.231),(.979,.241),(.953,.245)],m.black)
    spin([(.958,.239),(.978,.236),(.976,.23)],m.alloy)
    spin([(.68,.21),(.844,.224),(.918,.214),(.943,.188),(.961,.124),
          (.945,.077),(.929,.063),(.835,.056)],m.black)
    spin([(.938,.189),(.949,.185),(.951,.182)],m.ink)
    for angle,label in ((pi/2,'TRACKLAB'),(3*pi/2,'SLICK  F26')):
        def place(u,v):
            t = angle+sign*1.216*u
            r = .287+.035*v
            return x+r*cos(t),y+sign*(d+.0012),z+r*sin(t)
        p.text(label,m.white,place,1.12)
    for j in range(12):
        a = tau*j/12
        p.loft([[(x+r*cos(a+u+r),y+sign*d*(.979-.144*r),z+r*sin(a+u+r))
                 for u in (-w,w)] for r,w in ((.079,.066),(.091,.085),(.155,.059),(.174,.044))],
               m.ink,closed=False,caps=False,flip=sign<0)
        p.turn((x+.116*cos(a),y+.96*sign*d,z+.116*sin(a)),axis,
               [(0,.005),(.002,.004)],m.alloy,6)
    p.turn((x,y+.72*sign*d,z),axis,[(0,.056),(.041,.061),(.047,.054)],m.ink,32)
    p.turn((x,y+.97*sign*d,z),axis,[(0,.048),(.016,.047),(.021,.039)],m.accent,12,smooth=False)
    p.turn((x,y+sign*(.97*d+.02),z),axis,[(0,.026),(.008,.024)],m.black,16)
    p.link(scene)
    carrier = Part('Brake'+key,'Brake'+key)
    carrier.turn((x,sign*.627,z),axis,[(0,.142),(.034,.189),(.064,.196),
                                         (.116,.201),(.216,.187),(.242,.146)],m.black,46)
    carrier.box((x+.053,sign*.624,.328),(.147,.078,.164),m.ink,.023,axis=1)
    carrier.box((x+.131,sign*.624,.328),(.019,.059,.14),m.black,.008)
    for j in range(4):
        carrier.rod((x+.143,sign*.604,.283+j*.03),(x+.143,sign*.644,.28+j*.03),
                    .003,m.alloy,5)
    carrier.link(scene)


def _links(scene,m,pivots):
    p = Part('Vela | Wishbones, pushrods, steering and driveshafts')
    for key in ('FL','FR','RL','RR'):
        s = -1 if key[1]=='L' else 1
        front = key[0]=='F'
        x = 1.725 if front else -1.725
        hub = (x,s*.84,.36)
        pivots['Wheel'+key] = hub
        _wheel(scene,m,key,hub)
        for high in (0,1):
            z = .241+.171*high
            for direction in (-1,1):
                # The outer pair of inboard pivots follows the falling nose
                # or gearbox rather than extrapolating the higher bulkhead.
                at_tip = (direction>0)==front
                inner_z = (.341 if high else .281) if at_tip else z+.03
                inner = Vector((x+direction*(.298+.04*high),s*(.092 if at_tip else .136),inner_z))
                outer = Vector((x+direction*.019,s*.659,z))
                # Fairing profile around the steel link. The joint stays exposed.
                path = []
                for t,r in ((0,.84),(.16,1),(.869,.80),(1,.62)):
                    at = inner.lerp(outer,t)
                    path.append([at+Vector((.039*r*cos(a),0,.012*r*sin(a)))
                                 for a in (tau*i/12 for i in range(12))])
                p.loft(path,m.black,flip=s>0)
                p.rod(outer-Vector((0,.019,0)),outer+Vector((0,.019,0)),.019,m.alloy)
                p.rod(inner,inner.lerp(outer,.156),.014,m.ink)
        p.rod((x+.012,s*.64,.231),(x+.095,s*.114,.402 if front else .455),.017,m.black)
        p.rod((x+.012,s*.64,.231),(x+.024,s*.577,.264),.021,m.alloy)
        p.rod((x-.174,s*.153,.345),(x-.047,s*.643,.314),.013,m.alloy)
        p.rod((x-.136,s*.294,.335),(x-.047,s*.634,.314),.016,m.black)
        p.hose([(x-.148,s*.162,.401),(x-.10,s*.358,.382),(x-.014,s*.549,.365),
                (x-.026,s*.629,.331)],.006,m.ink,6)
        if not front:
            p.rod((x,s*.121,.36),(x,s*.642,.36),.033,m.black,14)
            for j in range(5):
                p.rod((x,s*(.528+.017*j),.36),(x,s*(.54+.017*j),.36),.042,m.ink,12)
    p.link(scene)


def _deform(scene,crush,separated):
    """Twist the left cascade, fracture the outboard support and shorten the nose."""
    for obj in scene.objects:
        group = obj.get('race_part')
        if group not in ('Body','Lip','LampL','CornerL'):
            continue
        for vert in obj.data.vertices:
            x,y,z = vert.co
            if x<1.871:
                continue
            if group=='Body':
                w = min(1,(x-1.871)/.642)*min(1,max(.12,(.272-y)/.357))
                cut = max(0,1-abs(x-2.187+.42*y)/.096)
                vert.co.x -= crush*w
                vert.co.y += crush*w*(.292+.201*cut)
                vert.co.z += crush*w*(.316*cut-.153+.087*sin(17*x))
            else:
                w = min(1,max(0,(.199-y)/1.101))
                # Composite strips fold at their stays and peel upwards.
                angle = crush*(2.72*w+.847*max(0,(-y-.66)/.312))
                vert.co.x = 2.329+(x-2.329)*cos(angle)+(z-.177)*sin(angle)-.842*crush*w
                vert.co.z = max(.026,.177+(z-.177)*cos(angle)-(x-2.329)*sin(angle)+crush*w*w)
                vert.co.y += crush*w*(.163+.32*max(0,1-abs(y+.686)/.108))
                if group in ('CornerL','LampL') and y<-.531:
                    # Preserve the steering envelope of the 360 mm slick
                    # after the outer span has folded around the stay.
                    vert.co.x = max(vert.co.x,2.134+.061*(x-2.329))
        obj.data.update()


def build(scene):
    m = Finishes((.004,.243,.251),(.63,.939,.017))
    _chassis(scene,m)
    _floor(scene,m)
    _pods(scene,m)
    _wings(scene,m)
    _driver(scene,m)
    pivots = dict(CornerL=(2.344,-.548,.174),CornerR=(2.344,.548,.174),
                  LampL=(2.362,-.951,.221),LampR=(2.362,.951,.221),Lip=(2.442,0,.113))
    _links(scene,m,pivots)
    return {'pivots':pivots,'deform':_deform}

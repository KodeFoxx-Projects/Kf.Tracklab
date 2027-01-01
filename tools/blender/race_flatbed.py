"""TrackLab recovery carrier. Geometry in metres, +X forward, left -Y, Z up.

The tow rig uses the same rear roller, sockets and deployment travel as
Scenery/RecoveryRig.cs. Hydraulic members and straps stretch along local X.
"""
from math import cos, sin, pi, tau
from pathlib import Path
from runpy import run_path
from mathutils import Vector

lib = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish, rounded = (lib[k] for k in ('Part','finish','rounded'))
MAST = (2.678,0,2.284)
ROLLER = (-5.17,0,1.22)
AXLES = (('F',4.012),('M',-2.351),('R',-3.862))


def strip(p, mat, a, b, flip=False):
    p.loft([a,b],mat,closed=False,caps=False,flip=flip,smooth=False)


def cab(p,m):
    # Constant-width lower belt flows into a tapered, bowed panoramic screen.
    def shell(stations,mat):
        p.loft([[(x+(nose+3.156)/2,y,z) for x,y in rounded(nose-3.156,2*w,r,7)]
                for z,nose,w,r in stations],mat)
    shell([(1.132,5.334,1.302,.168),(1.15,5.374,1.335,.175),(1.213,5.393,1.347,.173),
           (1.63,5.393,1.347,.173),(1.68,5.379,1.34,.173),(1.722,5.351,1.325,.168)],m.paint)
    shell([(3.004,5.043,1.266,.173),(3.029,5.082,1.29,.176),(3.167,5.056,1.29,.182),
           (3.216,5.019,1.281,.209),(3.298,4.868,1.204,.244),(3.333,4.632,1.07,.293)],m.cream)
    p.box((3.218,0,2.343),(.134,2.543,1.434),m.paint,.039)
    p.box((4.28,0,1.737),(1.94,2.55,.082),m.black,.03)
    p.box((4.991,0,1.891),(.385,2.574,.282),m.ink,.066)
    def screen(u,v):
        return 5.401-.317*v-.084*u*u, (1.205-.028*v)*u,1.699+1.348*v
    p.loft([[screen(i/18,t) for i in range(-18,19)] for t in (0,1)],m.glass,closed=False,caps=False)
    for t in (0,1):
        p.hose([screen(i/18,t) for i in range(-18,19)],.032,m.ink)
    for s in (-1,1):
        for f,d in ((.035,.035),(.179,.015)):
            a=screen(.437*s-.27,-.002)
            b=screen(.46*s+.267,f+.114)
            p.rod((a[0]+.022,a[1],a[2]),(b[0]+d,b[1],b[2]),.012,m.ink)
        p.hose([(x+.028,y,z) for x,y,z in
                (screen(.456*s+i*.040,.153+i*.004) for i in range(-10,11))],.017,m.ink)
        # Angled A-post, seal, side-light and wind deflector.
        rails = [(1.697,5.318,1.335),(1.73,5.31,1.334),(3.017,5.022,1.277),(3.065,5.012,1.275)]
        p.loft([[(x-.065+a,(1.251+b-.026*(z-1.7))*s,z) for a,b in rounded(.203,.182,.061,4)]
                for z,x,w in rails],m.paint,flip=s<0)
        p.box((3.506,1.221*s,2.35),(.65,.155,1.47),m.paint,.063)
        a,b,c,d=(3.79,s*1.323,1.707),(5.16,s*1.323,1.707),(4.873,s*1.268,3.012),(3.79,s*1.268,3.012)
        strip(p,m.glass,[a,b],[d,c],s>0)
        p.hose([a,b,c,d,a],.041,m.ink)
        p.rod((4.795,s*1.323,1.703),(4.594,s*1.27,3.023),.022,m.ink)
        p.hose([(3.715,s*1.287,3.01),(3.715,s*1.349,1.65),(3.715,s*1.349,1.21),
                (5.147,s*1.349,1.21),(5.147,s*1.349,1.642)],.006,m.black)
        p.box((3.875,s*1.355,1.585),(.208,.04,.063),m.ink,.014)
        p.box((3.878,s*1.371,1.598),(.161,.021,.023),m.alloy,.006)
        p.box((4.29,s*1.351,1.257),(1.796,.012,.082),m.accent,.003)
        p.text('RECOVERY',m.ink,lambda u,v:(4.449-s*.92*u,s*1.352,1.462+.194*v))
        p.text('06',m.ink,lambda u,v:(3.514-s*.226*u,s*1.352,1.476+.192*v))
        # Black padded seats, steering, stalks and grab rails seen through glass.
        p.box((4.019,s*.735,2.025),(.63,.568,.16),m.black,.056)
        p.box((3.801,s*.735,2.269),(.17,.57,.642),m.ink,.058)
        p.box((3.80,s*.735,2.645),(.197,.366,.214),m.black,.046)
        p.rod((3.956,s*1.239,1.754),(3.956,s*1.197,2.368),.019,m.alloy)
        p.rod((3.703,s*.972,2.544),(4.24,s*.56,2.075),.027,m.accent)
        for z in (2.105,2.826):
            x=5.235-.225*(z-2.11)
            p.hose([(x,s*1.294,z),(x,s*1.419,z),(4.988,s*1.54,z),(4.842,s*1.548,z)],.025,m.black)
        p.rod((4.875,s*1.55,2.071),(4.875,s*1.55,2.845),.025,m.ink)
        for z,h in ((2.556,.51),(2.21,.16)):
            p.box((4.812,s*1.553,z),(.15,.239,h),m.black,.035,radius=.061)
            p.box((4.735,s*1.553,z),(.017,.218,h-.037),m.rim,.006,radius=.045)
        p.box((4.897,s*1.553,2.357),(.022,.196,.034),m.amber,.005)
    p.rod((4.937,.743,1.886),(4.596,.743,2.174),.048,m.black)
    p.hose([(4.596+.094*cos(i*tau/32),.743+.217*sin(i*tau/32),2.174+.191*cos(i*tau/32))
            for i in range(33)],.022,m.ink)
    p.box((5.054,0,3.067),(.274,2.515,.121),m.black,.032)
    p.text('TRACKLAB',m.cream,lambda u,v:(5.195,.984*u,3.07+.088*v))
    for y in (-1.077,-.874,.874,1.077):
        p.box((5.185,y,3.069),(.024,.121,.043),m.amber,.008)
    p.box((4.491,0,3.393),(.364,2.291,.128),m.black,.028,axis=2,radius=.087)
    p.box((4.491,0,3.485),(.317,1.53,.139),m.cream,.016)
    p.text('RESCUE',m.ink,lambda u,v:(4.655,.806*u,3.486+.099*v))
    nose(p,m)


def nose(p,m):
    p.box((5.069,0,.891),(.735,2.645,.888),m.paint,.088,radius=.134)
    p.box((5.186,0,.409),(.631,2.676,.294),m.black,.047,radius=.119)
    p.box((5.355,0,.321),(.315,2.558,.104),m.alloy,.029)
    p.box((5.419,0,.936),(.154,1.696,.846),m.ink,.036,radius=.152)
    p.box((5.407,0,1.472),(.144,2.297,.257),m.black,.021,radius=.106)
    p.text('TRACKLAB',m.cream,lambda u,v:(5.483,.922*u,1.483+.132*v))
    for j in range(-13,14):
        y=j*.058
        p.box((5.496,y,.913),(.024,.014,.657),m.black,.003,n=1)
    for j in range(6):
        w=1.386+.048*j
        p.box((5.504,0,.626+j*.124),(.053,w,.044),m.black,.01)
        p.box((5.529,0,.641+j*.124),(.012,w-.049,.009),m.alloy,.003,n=1)
    p.box((5.508,0,.417),(.044,.586,.172),m.ink,.012)
    p.box((5.536,0,.417),(.019,.547,.128),m.cream,.006)
    p.text('TL  06',m.ink,lambda u,v:(5.547,u*.422,.417+v*.097))
    for s in (-1,1):
        p.box((5.407,1.065*s,.952),(.147,.401,.548),m.black,.034,radius=.088)
        p.box((5.493,1.065*s,1.154),(.033,.324,.063),m.amber,.012)
        for y,z,r in ((1.063,.961,.124),(.981,.766,.061),(1.149,.766,.061)):
            p.turn((5.467,s*y,z),(1,0,0),[(0,r),(.041,r),(.05,r*.87)],m.rim,24)
            p.turn((5.516,s*y,z),(1,0,0),[(0,r*.84),(.017,r*.66)],m.ink,24)
            p.turn((5.533,s*y,z),(1,0,0),[(0,r*.62),(.012,r*.45)],m.led,22)
        p.box((5.518,s*1.056,.412),(.05,.178,.098),m.ink,.014)
        p.rod((5.541,s*1.056,.413),(5.557,s*1.056,.413),.036,m.led,16)
        p.box((4.87,s*1.267,.782),(.534,.166,.578),m.ink,.032)
        for z in (.475,.736,1.016):
            p.box((4.878,s*1.322,z),(.503,.166,.036),m.alloy,.011)
        p.box((3.305,s*1.177,.897),(.278,.285,.541),m.paint,.032)
        p.box((3.305,s*1.248,.537),(.267,.134,.231),m.black,.031)

def chassis(p,m):
    cab(p,m)
    for axle,x in AXLES:
        p.rod((x,-1.082,.527),(x,1.082,.527),.121,m.black,16)
        p.turn((x,-.44,.527),(0,1,0),[(0,.137),(.208,.169),(.325,.238),(.548,.238),(.687,.169),(.88,.137)],m.black,16)
        for s in (-1,1):
            p.rod((x,s*.774,.519),(x,s*.609,.942),.062,m.alloy)
            p.box((x,s*.651,.66),(1.296,.132,.063),m.black,.014)
            # Moulded arch with contrasting edge extrusion and flexible mud flap.
            profile = [(0,.557),(.54,.557),(.56,.569),(.555,.588),(.501,.601),(.461,.609),(.042,.609)]
            if axle!='F':
                profile = [(a,.541+(b-.557)*.34) for a,b in profile]
            rings=[]
            for j in range(41):
                t=-.019+3.18*j/40
                rings.append([(x+r*cos(t),s*(.821+dy),.527+r*sin(t)) for dy,r in profile])
            p.loft(rings,m.black,flip=s>0)
            lip = .565 if axle=='F' else .546
            p.hose([(x+lip*cos(i*pi/40),1.376*s,.527+lip*sin(i*pi/40)) for i in range(41)],.009,m.alloy)
            p.box((x-.608,s*1.142,.403),(.036,.4,.428),m.rubber,.008)
            p.box((x-.625,s*1.142,.529),(.019,.375,.047),m.alloy,.006)
    p.rod((-3.862,0,.527),(4.012,0,.527),.064,m.black,12)
    for s in (-1,1):
        p.box((.126,s*.541,.887),(10.328,.164,.293),m.black,.018)
        p.box((.08,s*.541,.763),(10.12,.196,.033),m.alloy,.005)
        for x in (1.48,.48,-.52):
            p.box((x,s*1.054,.688),(.984,.623,.649),m.black,.021)
            p.box((x,s*1.356,.688),(.912,.045,.58),m.paint,.012,axis=1,radius=.037)
            p.box((x,s*1.379,.856),(.179,.027,.118),m.black,.007)
            p.box((x,s*1.399,.851),(.117,.028,.052),m.rim,.009)
            p.box((x,s*1.385,.455),(.829,.022,.032),m.cream,.004)
            for dx in (-.278,.278):
                p.rod((x+dx-.076,s*1.39,.402),(x+dx+.076,s*1.39,.402),.019,m.alloy)
        p.rod((-1.69,s*1.086,.71),(-1.096,s*1.086,.71),.243,m.alloy,28)
        for dx in (-1.57,-1.22):
            p.rod((dx,s*1.086,.71),(dx+.049,s*1.086,.71),.251,m.black,28)
        p.box((.086,s*1.265,.279),(3.721,.102,.107),m.alloy,.015)
        p.box((2.434,s*1.009,.72),(.731,.657,.587),m.black,.048)
        for j in range(5):
            p.box((2.437,s*1.351,.55+j*.082),(.475,.047,.034),m.alloy,.008)
        p.box((-4.844,s*1.095,.774),(.603,.643,.45),m.black,.029)
        p.box((-5.125,s*.768,.656),(.203,1.192,.361),m.paint,.021)
        p.box((-5.23,s*1.008,.721),(.061,.624,.211),m.ink,.019)
        for i,col in enumerate((m.cream,m.stop,m.amber)):
            p.rod((-5.249,s*(.818+i*.187),.72),(-5.279,s*(.818+i*.187),.72),.074,col,22)
        p.box((-5.003,s*.59,.531),(.149,.114,.509),m.black,.023)
    p.box((-5.064,0,.335),(.166,2.526,.144),m.alloy,.023)
    p.box((-5.126,0,.665),(.232,.722,.312),m.black,.031)
    p.box((-5.25,0,.681),(.048,.562,.149),m.cream,.007)
    p.text('TL  06',m.ink,lambda u,v:(-5.276,-u*.432,.681+.108*v))
    for x in (-4.886,-3.14,-1.594,-.2,1.87,2.69):
        p.box((x,0,.955),(.143,2.217,.164),m.black,.013)
        p.rod((x,-.888,1.015),(x,.888,1.015),.078,m.alloy,16)
    p.box((2.683,0,1.237),(.79,2.448,.306),m.black,.027)
    p.turn((2.678,0,1.37),(0,0,1),[(0,.449),(.15,.449),(.16,.403),(.198,.403),(.206,.427),(.256,.427)],m.black,32)
    p.turn((2.678,0,1.616),(0,0,1),[(0,.347),(.073,.347),(.104,.305),(.638,.277),(.678,.265)],m.paint,24)
    p.rod((2.678,-.383,2.284),(2.678,.383,2.284),.214,m.black,32)
    for s in (-1,1):
        p.rod((2.678,s*.38,2.284),(2.678,s*.408,2.284),.139,m.alloy,18)
        p.box((2.72,.903*s,1.718),(.569,.433,.667),m.paint,.034)
        p.box((2.409,.904*s,1.844),(.074,.329,.218),m.black,.012)
        for j in range(3):
            y=(.818+j*.094)*s
            p.rod((2.38,y,1.857),(2.351,y,1.857),.031,m.stop if j==0 else m.cream,14)
            p.hose([(2.69,s*.755,1.93-j*.105),(2.467,s*.646,1.886-j*.105),
                    (2.379,s*.49,1.736-j*.075),(2.514,s*.213,1.775-j*.046)],.021,m.ink)


def bed(p,m):
    # Flush rails keep the transported car level. The cab-end edge clears
    # the fixed turntable even at the fully stowed position.
    p.box((-1.468,0,1.154),(7.404,2.864,.096),m.black,.012)
    p.box((-1.46,0,1.199),(7.361,1.054,.024),m.alloy,.005)
    for s in (-1,1):
        for j in range(5):
            p.box((-1.457,s*(.607+j*.17),1.207),(7.354,.164,.026),m.deck,.005,n=1)
        p.box((-1.474,s*1.394,1.156),(7.383,.084,.126),m.paint,.009)
        p.box((-1.461,s*1.439,1.151),(7.329,.017,.089),m.ink,.003)
        for j in range(12):
            x=-4.781+.59*j
            p.box((x,s*1.449,1.156),(.49,.011,.062),m.cream if j%2==0 else m.accent,.003,n=1)
            p.rod((x-.272,s*1.43,1.156),(x-.272,s*1.458,1.156),.028,m.amber if j%3==0 else m.rim,10)
            p.box((x,s*1.392,1.22),(.19,.049,.008),m.black,.002,n=1)
            p.rod((x-.068,s*1.395,1.222),(x+.068,s*1.395,1.222),.008,m.rim,8)
        # Recessed ramp grips along the inboard edge of each runway.
        for j in range(36):
            x=-5.046+j*.201
            strip(p,m.black,[(x-.044,s*.361,1.212),(x+.052,s*.361,1.212)],
                  [(x-.008,s*.465,1.212),(x+.088,s*.465,1.212)],s<0)
        for j in range(6):
            y=.074+.211*j
            strip(p,m.accent,[(-5.173,s*y,1.116),(-5.173,s*(y+.107),1.116)],
                  [(-5.173,s*(y+.059),1.198),(-5.173,s*(y+.166),1.198)],s>0)
        p.box((-5.089,s*.988,1.218),(.166,.736,.004),m.alloy,.001)
        p.rod((-5.17,s*.113,1.111),(-5.17,s*.479,1.111),.051,m.alloy,22)
        p.box((2.169,s*1.389,1.227),(.107,.086,.091),m.black,.011)

def lifting(m):
    # Constant cross-sections let runtime extend rigid links by X only.
    for name,w,h,col in (('Boom',.394,.443,m.paint),('BoomSleeve',.325,.36,m.paint),
                         ('Extension',.238,.256,m.black),('Sling',.051,.029,m.amber),
                         ('Spreader',.071,.082,m.paint),('Clamp',.128,.113,m.black),
                         ('RatchetStrap',.058,.024,m.paint)):
        p=Part(name)
        p.box((.5,0,0),(1,w,h),col,min(.017,w*.12))
        if name in ('Boom','BoomSleeve','Extension'):
            for x in (.064,.919):
                p.box((x,0,0),(.066,w+.023,h+.026),m.black,.009)
            for s in (-1,1):
                p.box((.502,s*(w/2+.004),0),(.654,.012,h*.28),m.ink,.004)
                for i in range(3):
                    x=.206+i*.064
                    strip(p,m.cream,[(x,s*(w/2+.011),-.091*h),(x+.035,s*(w/2+.011),-.091*h)],
                          [(x+.026,s*(w/2+.011),.091*h),(x+.061,s*(w/2+.011),.091*h)],s>0)
                p.rod((.09,s*w*.415,h*.533),(.88,s*w*.415,h*.533),.014,m.ink)
        elif name in ('Sling','RatchetStrap'):
            for s in (-1,1):
                p.box((.5,s*w*.326,0),(.97,w*.074,h+.003),m.ink,.001,n=1)
        elif name=='Clamp':
            p.box((.761,0,0),(.235,.159,.148),m.alloy,.013)
        yield p
    for name,r,col in (('Cylinder',.096,m.black),('Piston',.058,m.rim),('Hoist',.026,m.black)):
        p=Part(name)
        p.rod((0,0,0),(1,0,0),r,col,20)
        if name=='Cylinder':
            for x in (.072,.887):
                p.rod((x,0,0),(x+.067,0,0),r*1.12,m.alloy,20)
            p.rod((.108,0,.104),(.941,0,.104),.016,m.ink)
        yield p
    for name,r in (('Hinge',.264),('Tip',.181)):
        p=Part(name)
        p.rod((0,-r,0),(0,r,0),r,m.black,28)
        for s in (-1,1):
            p.turn((0,s*r,0),(0,s,0),[(0,r*.847),(.016,r*.847),(.028,r*.795)],m.paint,24)
            p.rod((0,s*r,0),(0,s*(r+.048),0),r*.441,m.alloy,18)
            p.rod((0,s*(r+.047),0),(0,s*(r+.061),0),r*.268,m.black,6)
        yield p
    p=Part('Hook')
    p.box((0,0,.067),(.232,.309,.269),m.paint,.039)
    p.box((0,0,.117),(.244,.319,.082),m.black,.013)
    p.rod((0,-.183,.049),(0,.183,.049),.084,m.alloy,20)
    p.rod((0,0,-.047),(0,0,-.126),.047,m.black,16)
    p.hose([(0,0,-.106),(-.055,0,-.134),(-.074,0,-.191),(-.052,0,-.246),
            (0,0,-.26),(.046,0,-.243),(.072,0,-.187)],.027,m.alloy,12)
    p.rod((.021,0,-.127),(.072,0,-.187),.012,m.ink)
    yield p


def build(scene):
    m=lib['Finishes']((1,.459,.006),(.872,.045,.02))
    m.cream=finish('Rescue ivory',(.93,.897,.776),.27,.28,.45)
    m.deck=finish('Galvanised runway',(.267,.288,.311),.78,.454)
    parts=[]
    def add(part,pivot=(0,0,0)):
        obj=part.link(scene)
        obj['race_pivot']=pivot
        parts.append(obj)
    frame=Part('Chassis')
    chassis(frame,m)
    add(frame)
    tray=Part('Bed')
    bed(tray,m)
    add(tray,ROLLER)
    for s,side in ((-1,'L'),(1,'R')):
        for axle,x in AXLES:
            hub=(x,s*1.153,.527)
            obj=lib['wheel'](scene,m,'Wheel'+axle+side,hub,.527,.384,truck=True)
            obj['race_pivot']=hub
            parts.append(obj)
        pivot=(4.491,s*.911,3.588)
        rotor=Part('Beacon'+side)
        rotor.turn(pivot,(0,0,1),[(-.132,.167),(-.09,.167),(-.083,.154),(.083,.136),(.105,.114)],m.amber)
        rotor.turn(pivot,(0,0,1),[(-.141,.177),(-.102,.177),(-.09,.17)],m.black)
        rotor.rod((4.611,s*.911,3.582),(4.653,s*.911,3.582),.064,m.led,24)
        rotor.rod((4.337,s*.911,3.582),(4.365,s*.911,3.582),.069,m.black,20)
        add(rotor,pivot)
    for link in lifting(m):
        add(link)
    return parts

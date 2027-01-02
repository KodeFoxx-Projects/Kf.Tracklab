"""Kessel T8 cab-over race truck. +X nose, driver left −Y, Z up, metres."""
from math import sin, cos, pi, tau
from pathlib import Path
from runpy import run_path

_rear_parts=run_path(str(Path(__file__).with_name("race_truck_rear.py")))


_truck=run_path(str(Path(__file__).with_name('race_truck.py')))
_parts=_truck['parts']
Part, Finishes, steps=(_parts[k] for k in ('Part','Finishes','steps'))


def _rear_window(p,m):
    """Press the cab wall around the original split screen and cage."""
    def shape(x,w,h,r,z=1.905):
        return [(x,y,z+v) for y,v in _parts['rounded'](w,h,r,5)]
    rim = [shape(*r) for r in (
        (.894,1.53,.492,.069),(.894,1.926,1.004,.095,1.8625),
        (.862,2.017,1.089,.115,1.8625),(.815,2.03,1.106,.12,1.8625),
        (.774,2.022,1.095,.108,1.8625),(.74,1.962,1.036,.084,1.8625),
        (.74,1.793,.723,.113),(.733,1.723,.66,.108),(.718,1.664,.612,.092),
        (.721,1.578,.55,.084),(.761,1.53,.492,.069))]
    p.loft(rim+[rim[0]],m.paint,caps=False,flip=True)
    seal = [shape(*r) for r in (
        (.747,1.63,.589,.1),(.712,1.631,.589,.1),(.697,1.612,.57,.084),
        (.689,1.564,.529,.067),(.69,1.545,.508,.059),
        (.699,1.523,.494,.057),(.748,1.513,.486,.056))]
    p.loft(seal+[seal[0]],m.black,caps=False,flip=True)
    # Centre mullion, upper rail retainers and pads for the lower stays.
    p.box((.69,0,1.904),(.029,.039,.553),m.black,.007)
    for y in (-.589,-.231,.231,.589):
        p.box((.69,y,2.161),(.032,.049,.066),m.black,.005)
        p.rod((.676,y,2.169),(.669,y,2.169),.011,m.alloy,6)
    for s in (-1,1):
        p.box((.737,s*.685,1.505),(.051,.388,.133),m.paint,.016,radius=.059)
        for z in (1.487,1.527):
            p.box((.711,s*.685,z),(.028,.265,.022),m.black,.004,radius=.01)


def _cab(scene,m):
    _truck['glass'](scene,m,2.733,2.426,.817,1.37,2.355,'KESSEL T8')
    p=Part('Cab hinges, door stays, mirrors and header')
    p.box((1.815,0,1.276),(2.173,2.269,.256),m.paint,.065,axis=2,radius=.148,n=4)
    if scene.get('race_seated',False):
        run_path(str(Path(__file__).with_name('race_driver.py')))['seat_well'](p,m,'Kessel')
    _rear_window(p,m)
    p.box((.699,0,1.905),(.014,1.573,.533),m.glass,.005,radius=.073,n=4)
    p.box((2.49,0,2.326),(.139,2.139,.119),m.accent,.031,axis=2,radius=.052)
    p.box((1.664,0,2.534),(1.236,1.015,.031),m.black,.013,axis=2,radius=.087)
    p.text('16',m.white,lambda u,v:(1.664-.802*v,.73*u,2.553))
    for j in range(-2,3):
        p.box((2.489,.354*j,2.422),(.134,.119,.052),m.black,.014)
        p.box((2.554,.354*j,2.422),(.018,.096,.035),m.amber,.008)
    for s in (-1,1):
        if scene.get('race_split_wipers',False):
            # Fixed spindle seal and tapered cowl pedestal behind the windscreen.
            p.turn((2.788,s*.078,1.450),(.985,0,.307),
                   [(-.030,.012),(-.026,.018),(-.007,.018),(-.003,.015)],m.ink,12)
            p.turn((2.775,s*.078,1.395),(-.006,0,.049),
                   [(0,.017),(.011,.017),(.017,.013),(.048,.011)],m.black,10)
        p.box((1.019,s*.933,.724),(.378,.43,.915),m.paint,.046,axis=1,radius=.069)
        p.box((1.038,s*1.122,.636),(.309,.083,.695),m.black,.019,axis=1,radius=.061)
        for i in range(3):
            z=.342+.209*i
            p.box((1.032,s*1.132,z),(.315,.131,.039),m.alloy,.007)
            for k in range(-3,4):
                p.rod((1.032+.041*k,s*1.079,z+.019),(1.032+.041*k,s*1.179,z+.019),.005,m.ink,6)
        for x in (1.277,2.401):
            p.rod((x,s*1.138,1.098),(x,s*1.138,1.368),.005,m.black,6)
            p.box((x,s*1.145,1.147),(.14,.031,.064),m.alloy,.011)
            p.rod((x-.09,s*1.165,1.147),(x+.09,s*1.165,1.147),.019,m.black)
        p.box((1.451,s*1.141,1.303),(.237,.034,.058),m.black,.017)
        p.box((1.44,s*1.156,1.306),(.18,.021,.029),m.alloy,.008)
        p.text('KESSEL T8',m.black,lambda u,v:(1.99-.691*s*u,s*1.14,1.256+.104*v))
        p.rod((.662,s*.817,2.103),(-.993,s*.679,.704),.048,m.accent)
        p.turn((.382,s*.911,.917),(0,0,1),[(-.21,.091),(-.166,.126),(.708,.126),
                                            (.761,.099),(1.143,.099),(1.154,.114),(1.17,.102),
                                            (1.17,.084),(1.101,.084)],m.alloy,28,caps=False)
        p.rod((.382,s*.911,2.005),(.382,s*.911,2.038),.083,m.ink,24)
        for z in (1.039,1.521):
            p.turn((.382,s*.911,z),(0,0,1),[(-.028,.136),(.028,.136)],m.black,24,caps=False)
            p.rod((.382,s*.911,z),(.817,s*.903,z),.026,m.alloy)
        p.box((-.197,s*1.091,.655),(1.944,.153,.873),m.paint,.038,axis=1,radius=.087,n=4)
        p.box((-.197,s*1.128,.221),(1.968,.141,.102),m.ink,.027)
        for i in range(3):
            x=-.99+i*.199
            p.loft([[(x+.301*t+u,s*1.176,.287+.711*t) for u in (0,.135)] for t in (0,1)],
                   (m.accent,m.black,m.white)[i],closed=False,caps=False,flip=s>0)
        p.box((.134,s*1.174,.674),(.777,.019,.69),m.black,.006,axis=1,radius=.072)
        p.text('16',m.white,lambda u,v:(.134-.582*s*u,s*1.189,.612+.446*v))
        p.text('TRACKLAB',m.accent,lambda u,v:(.134-.583*s*u,s*1.189,.933+.076*v))
        p.box((-.306,s*.884,.565),(1.689,.358,.671),m.alloy,.046,axis=1)
    p.link(scene)


def _corner(q,m,s):
    """Bolt-on cab cheek. Keep the lamp seat, duct and returns on the wing."""
    q.box((2.674,s*.934,.474),(.489,.457,.62),m.paint,.046,axis=2,radius=.087)
    q.box((2.668,s*.905,.776),(.393,.416,.049),m.black,.014,axis=2,radius=.069)
    # The upper moulding curls towards the door on its outboard side.
    # Roll the lip back inside the opening to expose the dark duct wall.
    def ring(x,w,h,z,r,sweep=0):
        return [(x-sweep*(u/(w*.5)+1)**2*.25,s*(.933+u),z+v)
                for u,v in _parts['rounded'](w,h,r,4)]
    rim=[ring(*spec) for spec in (
        (2.441,.381,.306,.963,.068),(2.464,.434,.359,.961,.079),
        (2.541,.455,.374,.961,.084),(2.729,.459,.37,.966,.083),
        (2.851,.455,.36,.971,.08,.019),(2.915,.445,.34,.977,.083,.061),
        (2.94,.426,.318,.977,.087,.064),(2.945,.389,.286,.974,.083,.061),
        (2.943,.351,.231,.957,.071,.058),(2.939,.32,.201,.949,.062,.054),
        (2.925,.307,.183,.947,.055,.049),(2.899,.31,.176,.947,.053,.04))]
    q.loft(rim,m.paint,caps=False,flip=s<0)
    q.loft([rim[-1],ring(2.84,.297,.165,.946,.05,.024),
            ring(2.692,.255,.143,.945,.044),ring(2.486,.214,.122,.941,.039),
            ring(2.443,.216,.121,.94,.037),rim[0]],m.black,caps=False,flip=s<0)
    # A recessed cooling screen behind two turned-down alloy blades.
    for i in range(-5,6):
        y=s*(.933+i*.021)
        q.rod((2.703,y,.869),(2.703,y,1.02),.004,m.black,5)
    for z in (.911,.978):
        def vane(u):
            x=2.921-.056*u*u
            return [(x+d,s*(.755+.356*u),z+h) for d,h in
                    ((-.073,.03),(-.024,.016),(-.005,.004),(0,-.013),
                     (-.008,-.015),(-.015,-.004),(-.031,.006),(-.073,.022))]
        q.loft([vane(t) for t in steps(8)],m.alloy,flip=s<0)
    # The two seats follow the curved cheek rather than a flat fascia.
    for y,x,k in ((.81,2.942,.07),(1.056,2.902,.29)):
        base=(x,y*s,1.085)
        axis=(1,k*s,0)
        q.turn(base,axis,[(-.021,.016),(.005,.017),(.007,.015)],m.black,12)
        q.turn(base,axis,[(.002,.01),(.011,.01)],m.rim,6,smooth=False)
    # The wheelhouse vents sit aft of the detachable projector housing.
    for j in range(3):
        z=.466+.094*j
        q.loft([[(x,s*(1.145+t*w),z+h) for t,h in
                 ((0,.034),(.027,.031),(.047,.004),(.048,-.009),
                  (.037,-.012),(.021,.017),(0,.018))]
                for x,w in ((2.499,.36),(2.528,1.),(2.68,1.),(2.719,.36))],
               m.black,flip=s>0)


def _front(scene,m):
    p=Part('Horizontal grille, cooling core and front support')
    p.box((2.824,0,.706),(.209,1.436,1.074),m.paint,.051,radius=.104,n=4)
    p.box((2.928,0,.694),(.097,1.352,.825),m.ink,.04,radius=.101,n=5)
    for i in range(-12,13):
        p.rod((2.982,.051*i,.348),(2.982,.051*i,1.04),.006,m.black,6)
    for i in range(5):
        z=.404+.139*i
        p.box((2.988,0,z),(.048,1.298,.062),m.black,.013)
        p.box((3.011,0,z+.022),(.021,1.28,.019),m.alloy,.006)
    p.box((3.011,0,.694),(.056,.444,.181),m.accent,.019,radius=.047)
    p.text('T8',m.black,lambda u,v:(3.044,.283*u,.694+.103*v))
    p.text('KESSEL',m.black,lambda u,v:(2.935,.816*u,1.166+.076*v))
    for s in (-1,1):
        corner='CornerL' if s<0 else 'CornerR'
        q=Part('Cab outlet '+corner,corner)
        _corner(q,m,s)
        q.link(scene)
        key='LampL' if s<0 else 'LampR'
        a=Part(key+' rectangular optics',key)
        a.box((2.932,s*.933,.526),(.127,.429,.362),m.ink,.032,radius=.087,n=5)
        for j in (-1,1):
            centre=(2.991,s*(.933+.088*j),.565)
            a.turn(centre,(1,0,0),[(0,.084),(.018,.081),(.024,.071),(.024,.059)],m.rim,32,caps=False)
            a.turn(centre,(1,0,0),[(.014,.063),(.028,.053),(.037,.038)],m.led,32)
        a.box((2.991,s*.933,.417),(.029,.338,.043),m.amber,.008)
        for j in range(-3,4):
            a.rod((3.008,s*.933+.044*j,.396),(3.008,s*.933+.044*j,.438),.004,m.black,6)
        a.link(scene)
    p.link(scene)
    p=Part('Apron, tow loops and splitter','Lip')
    p.box((2.85,0,.183),(.422,2.361,.137),m.black,.037,axis=2,radius=.179,n=5)
    p.box((3.056,0,.193),(.027,2.009,.041),m.accent,.011)
    for s in (-1,1):
        p.hose([(3.041,s*.742,.194),(3.103,s*.742,.193),(3.108,s*.82,.194),
                (3.041,s*.82,.196)],.013,m.rim)
    p.link(scene)


def _cooling(p,m):
    """Rear auxiliary cooler and service connections, raked between the stays."""
    def face(y,h,d=0):
        return (-.322+.6*h-.8*d,y,1.176+.8*h+.6*d)

    def casing(y,h,w,t,a,b,r,mat):
        rings=[]
        for d,j in ((a,.008),(a+.009,0),(b-.009,0),(b,.008)):
            rings.append([face(y+u,h+v,d) for u,v in _parts['rounded'](w-j*2,t-j*2,r-j,1)])
        p.loft(rings,mat,flip=True)

    # Recessed core with pressed fins behind the two axial fan guards.
    casing(0,0,1.083,.717,-.144,0,.033,m.ink)
    for j in range(-14,15):
        p.loft([[face(y,.021*j+h,d) for h,d in ((-.005,.001),(0,.006),(.003,.006))]
                for y in (-.533,.533)],m.alloy,closed=False,caps=False,smooth=False)
    for s in (-1,1):
        casing(.568*s,0,.093,.764,-.157,.034,.029,m.black)
        casing(0,s*.341,1.087,.053,-.14,.026,.018,m.alloy)
        p.rod((-.247,.553*s,.825),face(.553*s,.298,-.119),.031,m.black)
        for h in (-.32,.32):
            p.rod(face(.571*s,h,.032),face(.571*s,h,.045),.015,m.alloy,6)

        centre=.262*s
        def radial(r,a,d):
            return face(centre+r*cos(a),r*sin(a),d)
        axis=(-.8,0,.6)
        o=face(centre,0)
        p.turn(o,axis,[(0,.254),(.069,.254),(.078,.248),(.078,.237),(.073,.232),(.008,.232)],
               m.black,28,caps=False)
        for i in range(7):
            a=tau*i/7+.24*s
            p.loft([[radial(r,a+lag+t,d) for t,d in ((0,.051),(0,.056),(arc,.026),(arc,.021))]
                    for r,lag,arc in ((.05,0,.72),(.128,.16,.59),(.224,.39,.39))],m.black)
        p.turn(o,axis,[(.008,.065),(.074,.065),(.084,.057),(.084,.028),(.095,.023)],m.black,16)
        p.rod(radial(0,0,.09),radial(0,0,.103),.017,m.alloy,6)
        for i in range(3):
            a=tau*i/3+pi*.5
            p.rod(radial(.043,a,.075),radial(.245,a+.27,.075),.009,m.alloy,6)
        for r in (.128,.197):
            p.hose([radial(r,tau*t,.082) for t in steps(24)],.004,m.black,5)

        # Hose takeoffs and quick-release sleeves at the side tanks.
        y=s*.574
        p.hose([face(y,.372,-.065),(-.012,y,1.517),(.054,y,1.54),(.145,y,1.515),
                (.29,y,1.342),(.408,y,1.317),(.769,y,1.317)],.037,m.ink)
        for x in (.47,.592,.707):
            p.rod((x,y,1.317),(x+.032,y,1.317),.045,m.alloy,10)
        p.rod((.51,y,1.317),(.586,y,1.317),.04,m.accent,10)

        # Seat each brace on a reinforced shoe on the rear cab wall.
        p.box((.758,s*.82,2.1),(.215,.154,.212),m.black,.014,radius=.042)
        for z in (2.028,2.174):
            p.rod((.657,s*.772,z),(.631,s*.772,z),.015,m.alloy,6)
        p.box((-1.141,s*1.082,1.048),(.156,.127,.088),m.black,.009)
        for y in (.539,1.082):
            p.rod((-1.178,s*y,1.122),(-1.178,s*y,1.141),.022,m.black,6)

    # Lower retaining clips follow the base of the split windscreen.
    for y in (-.596,-.229,.229,.596):
        p.box((.689,y,1.652),(.029,.049,.063),m.black,.005)
        p.rod((.675,y,1.653),(.668,y,1.653),.01,m.alloy,6)

    # Short crimped supply and return lines sit behind the matrix. The lower
    # plug ends point up from the existing crossmember, clear of the saddle.
    for i in (-1,0,1):
        y=.264*i+.064
        mat=m.accent if i==0 else m.black
        p.hose([(.603,y,1.261),(.519,y,1.257),(.42,y,1.216),(.281,y,1.201),
                (.205,y,1.223),face(y,.184,-.136)],.016,mat)
        p.hose([(-1.119,y,.767),(-1.119,y,.907),(-1.09,y,.961),(-1.009,y,.995),
                (-.911,y,.963),(-.81,y,.943),face(y,-.329,.018)],.019,mat)
        p.rod((-1.119,y,.789),(-1.119,y,.826),.024,m.alloy,8)
        p.rod(face(y,-.329,.022),face(y,-.329,.062),.031,m.black,6)


def _plinth(p,m,s):
    # The bolt-on light pack shares its stamping with the narrow side
    # reflector. Each split optic sits inside a rolled metal bezel.
    def ring(x,w,h,r,y):
        return [(x,y+u,.507+v) for u,v in _parts['rounded'](w,h,r,2)]
    for i in range(3):
        y=s*(.722+.146*i)
        rim=[ring(x,w,h,r,y) for x,w,h,r in (
            (-3.011,.141,.184,.044),(-3.031,.137,.174,.043),
            (-3.032,.121,.147,.032),(-3.014,.116,.14,.029))]
        p.loft(rim+[rim[0]],m.black,caps=False,flip=True)
        for t in (-1,1):
            p.loft([[(x,y+u,.507+t*.039+v) for u,v in _parts['rounded'](w,h,.019,2)]
                    for x,w,h in ((-3.024,.121,.073),(-3.036,.12,.064),(-3.041,.103,.057))],
                   m.amber if i==2 else m.stop,flip=True)
    # Tie the number carrier to the lower crash rail with a recessed pin.
    y=s*.485
    p.box((-2.978,y,.333),(.058,.123,.062),m.black,.009,radius=.024)
    p.rod((-3.,y,.334),(-3.016,y,.334),.018,m.alloy,6)
    # The ribbed shoe bridges the step end and the lamp plinth.
    for sign in (-1,1):
        y=s*(.853+sign*.232)
        p.box((-2.848,y,.809),(.19,.059,.025),m.black,.008,axis=2,radius=.022)
        p.rod((-2.891,y,.821),(-2.891,y,.831),.013,m.alloy,6)
    for j in range(4):
        p.rod((-2.893+.032*j,s*.654,.81),(-2.893+.032*j,s*1.042,.81),.007,m.ink,6)


def _rear(scene,m):
    p=Part('Rear undersling and turntable')
    _rear_parts['coupling'](p,m,False)
    _rear_parts['underride'](p,m,False)
    for s in (-1,1):
        p.box((-1.43,s*.544,.754),(2.616,.159,.178),m.black,.027)
        p.box((-1.178,s*.763,1.094),(.128,.793,.065),m.alloy,.013)
        p.rod((-1.178,s*.539,.774),(-1.178,s*.539,1.089),.04,m.black)
        p.box((-2.516,s*.788,.616),(.121,.752,.078),m.alloy,.013)
        p.box((-2.691,s*.891,.489),(.44,.519,.564),m.paint,.034)
        p.box((-2.971,s*.868,.503),(.107,.466,.226),m.ink,.017)
        _plinth(p,m,s)
    p.box((-2.863,0,.522),(.209,2.296,.578),m.paint,.043)
    p.box((-2.913,0,.249),(.24,2.315,.096),m.alloy,.021)
    p.box((-2.972,0,.514),(.039,1.057,.248),m.black,.012)
    p.text('KESSEL T8',m.white,lambda u,v:(-2.998,-.883*u,.518+.126*v))
    _cooling(p,m)
    p.link(scene)


def build(scene):
    m=Finishes((.883,.318,.008),(.914,.675,.02))
    _cab(scene,m)
    _front(scene,m)
    _rear(scene,m)
    return _truck['assemble'](scene,m,False)

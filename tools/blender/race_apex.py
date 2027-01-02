"""Apex Runner short-course truck. +X nose, driver left −Y, Z up, metres."""
from math import cos, sin, sqrt, pi, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, Finishes, steps = (_parts[k] for k in ('Part','Finishes','steps'))


def _wheel(scene,m,key,pos):
    p = Part('Wheel'+key,'Wheel'+key)
    x,y,z = pos
    sign = -1 if y < 0 else 1
    axis = (0,sign,0)
    def at(a,d,r):
        return x+r*cos(a), y+sign*d, z+r*sin(a)
    # A 445 mm loaded radius at the leading cleats. The shoulder rows
    # have a half-pitch offset, the inset tread is split at the centre.
    arc = [(0,.421),(.054,.421),(.098,.417),(.129,.403),(.147,.379),
           (.156,.344),(.159,.321),(.157,.285),(.143,.244),(.133,.216)]
    p.turn(pos,axis,[(-u,r) for u,r in reversed(arc[1:])]+arc,m.rubber,80,caps=False)
    for row in (-1,1):
        for i in range(32):
            phase = tau*(i+(.21 if row>0 else 0))/32
            for block in ([(.004,.445),(.012,.445),(.065,.445),(.073,.442)],
                          [(.081,.44),(.103,.437),(.131,.429),(.151,.383)]):
                rows=[]
                for d,r in block:
                    a = phase+1.23*d+(.033 if d>.08 else 0)
                    rows.append([at(a+t,d*row,r+u) for t,u in
                                 ((-.073,-.044),(-.068,-.006),(-.057,0),
                                  (.053,0),(.068,-.006),(.071,-.044))])
                p.loft(rows,m.rubber,flip=sign*row>0)
    p.turn(pos,axis,[(.153,.361),(.158,.361),(.159,.354),(.154,.352)],m.ink,72,caps=False)
    for a,label in ((pi/2,'APEX'),(3*pi/2,'TRACKLAB')):
        p.text(label,m.white,lambda u,v:at(a+sign*(.78 if label=='APEX' else 1.33)*u,
                                           .161,.316+.042*v),1.22)
    p.turn(pos,axis,[(-.136,.222),(-.132,.193),(.105,.191),(.138,.201),(.142,.217)],
           m.black,64,caps=False)
    p.turn(pos,axis,[(.13,.221),(.152,.203),(.157,.208),(.157,.23),
                     (.15,.242),(.131,.242)],m.accent,72,caps=False)
    p.turn(pos,axis,[(-.066,.075),(-.066,.167),(-.041,.167),(-.041,.079)],m.alloy,52,caps=False)
    p.turn(pos,axis,[(-.022,.069),(.088,.09),(.114,.071),(.118,.05),(.14,.045)],m.black,36)
    for i in range(24):
        a = i*tau/24
        p.turn(at(a,.155,.224),axis,[(0,.008),(.008,.008)],m.rim,6,smooth=False)
        if i%3:
            continue
        p.turn(at(a,.109,.065),axis,[(0,.011),(.021,.011)],m.rim,6,smooth=False)
        rows=[]
        for r,v,k in ((.077,.091,.213),(.107,.098,.173),(.178,.128,.09),(.196,.13,.151)):
            rows.append([at(a+b*k,v+t,r) for b,t in
                         ((-1,-.027),(-1,.005),(-.63,.011),(.63,.011),(1,.005),(1,-.027))])
        p.loft(rows,m.alloy,flip=sign<0)
    p.turn(pos,axis,[(.136,.041),(.144,.041),(.15,.037)],m.accent,28)
    p.link(scene)
    b = Part('Brake'+key,'Brake'+key)
    b.turn(pos,axis,[(-.213,.057),(-.183,.075),(-.155,.109),(-.074,.095)],m.black,28)
    b.box((x-.133,y-.012*sign,z),(.076,.046,.183),m.accent,.014,axis=1)
    b.link(scene)


def _cab(scene,m):
    p = Part('Apex canopy and cab')
    p.box((0,0,.776),(1.6,1.815,.466),m.ink,.071)
    p.box((.603,0,1.348),(.36,1.68,.209),m.black,.041)
    p.box((-.684,0,1.199),(.11,1.804,.533),m.black,.039)
    p.box((-.067,0,2.073),(1.15,1.507,.101),m.paint,.037,axis=2,radius=.163,n=5)
    p.box((-.124,0,2.117),(.812,1.436,.034),m.black,.012,axis=2,radius=.11,n=4)
    p.text('83',m.white,lambda u,v:(-.117-.623*v,.624*u,2.137))
    for f in (-1,1):
        x0,x1 = (.846,.398) if f>0 else (-.765,-.575)
        def screen(u,t,h=0):
            curve=(1-u*u)*(.058-.03*t)
            return (x0+(x1-x0)*t+f*(curve+h),u*(.884-.169*t),1.457+.599*t)
        p.loft([[screen(2*u-1,t) for u in steps(24)] for t in steps(8)],
               m.glass,closed=False,caps=False,flip=f<0)
        for t in (.019,.956):
            p.hose([screen(2*u-1,t) for u in steps(24)],.021,m.ink)
        for s in (-1,1):
            p.rod(screen(s,0),screen(s,1),.049 if f>0 else .069,m.paint,14)
            p.rod(screen(.92*s,.008),screen(.92*s,.99),.018,m.black)
        if f>0:
            p.loft([[screen(1.904*u-.952,t,.009) for u in steps(24)] for t in (.764,.978)],
                   m.ink,closed=False,caps=False)
            p.text('APEX RUNNER',m.white,lambda u,v:screen(1.242*u,.865+.12*v,.013))
            for s in (-1,1):
                p.wipers().hose([screen(.836*s-.754*s*u,.077+.093*u,.027) for u in steps(10)],.011,m.ink)
    for s in (-1,1):
        def side(t,u):
            return (-.765+.19*t+u*(1.611-.638*t),s*(.884-.169*t),1.457+.599*t)
        p.loft([[side(t,u) for u in steps(5)] for t in steps(8)],
               m.glass,closed=False,caps=False,flip=s>0)
        p.rod(side(.026,0),side(.026,1),.027,m.black)
        p.rod(side(0,.27),side(1,.27),.045,m.ink)
        for t in range(1,7):
            p.rod(side(t/7,.308),side(t/7,.901),.007,m.ink,6)
        for j in range(9):
            p.rod(side(.038,.315+.073*j),side(.952,.315+.073*j),.008,m.ink,6)
        p.rod(side(.141,.921),(.628,s*1.011,1.616),.021,m.ink)
        p.box((.623,s*1.027,1.631),(.137,.171,.132),m.accent,.044,n=3)
        p.box((.551,s*1.027,1.631),(.011,.147,.106),m.black,.004,radius=.038)
        p.box((.544,s*1.027,1.631),(.005,.126,.091),m.rim,.002,radius=.037)
        p.hose([(.714,s*.764,1.244),(.646,s*.743,1.51),(.297,s*.644,1.966),
                (-.504,s*.636,1.966),(-.617,s*.774,1.384)],.037,m.alloy,10)
        p.rod((-.482,s*.611,1.966),(-.605,-s*.673,1.345),.032,m.alloy)
    p.box((-.18,-.358,1.473),(.214,.419,.791),m.ink,.086)
    for s in (-1,1):
        p.box((-.038,-.358+s*.17,1.754),(.245,.085,.195),m.ink,.027)
        p.box((-.064,-.358+s*.084,1.485),(.032,.077,.406),m.accent,.009)
    p.rod((.441,-.358,1.374),(.285,-.358,1.518),.047,m.black)
    p.hose([(.285-.071*sin(tau*t),-.358+.174*cos(tau*t),1.518+.164*sin(tau*t))
            for t in steps(36)],.019,m.ink)
    p.rod((.285,-.532,1.518),(.285,-.184,1.518),.019,m.black)
    p.link(scene)


def _belt(x):
    fall = .11 if x>0 else .05
    return 1.47-fall*(max(0,abs(x)-.7)/1.58)**1.45


def _flare(scene,m):
    # Removable glass-fibre wings have an inner return and a rolled arch lip.
    # The cab doors sit farther inboard than the widest part of either wing.
    for s in (-1,1):
        for f in (-1,1):
            group = ('CornerL' if s<0 else 'CornerR') if f>0 else 'Body'
            p = Part(('Front' if f>0 else 'Rear')+' wing '+str(s),group)
            rows,lip,edge = [],[],[]
            for t in steps(68):
                u=.726+1.51*t
                x=u*f
                a=max(0,1-abs((u-1.47)/.702)**2.85)**.55
                z0=.632+.611*a+.222*max(0,(u-1.92)/.316)
                w=1.008+.081*a+.012*sin(t*pi)
                z1=_belt(x)
                row=[(.678,z1-.005),(.758,z1+.009),(.857,z1+.022),
                     (w-.112,z1+.028),(w-.06,z1+.022),(w-.029,z1+.006),
                     (w-.011,z1-.021),(w-.005,z1-.046),
                     (w-.004,z0+.062),(w,z0+.038),(w+.007,z0+.018),
                     (w+.003,z0+.008),(w-.016,z0),(w-.108,z0-.006),
                     (w-.115,z0+.012),(w-.037,z0+.031),(w-.043,z1-.058),
                     (.707,z1-.036),(.678,z1-.019)]
                rows.append([(x,y*s,z) for y,z in row])
                lip.append((x,(w+.008)*s,z0+.021))
                edge.append((x,(w+.002)*s,z1-.058))
            p.loft(rows,m.paint,flip=f*s>0)
            p.hose(lip,.016,m.ink,8)
            p.hose(edge,.011,m.accent,7)
            for j in range(5,68,8):
                x,y,z = lip[j]
                p.rod((x,y,z+.031),(x,y+s*.006,z+.031),.008,m.alloy,8)
            p.link(scene)
        p = Part('Cab door, sill guard and numbers '+str(s))
        p.box((0,.948*s,1.04),(1.548,.128,.85),m.paint,.027,axis=1,radius=.053,n=4)
        p.box((0,.865*s,1.432),(1.555,.252,.077),m.paint,.028)
        p.box((0,.927*s,.627),(1.62,.144,.101),m.ink,.024)
        p.hose([(-.831,.87*s,.675),(-.713,.996*s,.59),(-.538,1.016*s,.571),
                (.598,1.016*s,.571),(.762,.987*s,.604),(.883,.855*s,.68)],.035,m.alloy,12)
        def wall(x,z,d=.006):
            return x,s*(1.012+d),z
        for x in (-.69,.693):
            p.rod(wall(x,.702),wall(x,1.404),.005,m.ink)
        p.box(wall(-.533,1.341),(.184,.029,.039),m.ink,.011,axis=1)
        p.box(wall(.037,1.073),(.69,.017,.577),m.ink,.005,axis=1,radius=.052)
        p.text('83',m.white,lambda u,v:wall(.037-.527*s*u,1.023+.343*v,.019))
        p.text('TRACKLAB',m.accent,lambda u,v:wall(.037-.466*s*u,1.291+.058*v,.019))
        p.text('APEX RUNNER',m.white,lambda u,v:wall(.012-.924*s*u,.727+.067*v,.016))
        for j in range(3):
            x=-.684+.083*j
            p.loft([[wall(x+.148*t+dx,.821+.471*t) for dx in (0,.056)] for t in (0,1)],
                   (m.white,m.ink,m.accent)[j],closed=False,caps=False,flip=s>0)
        for j in range(4):
            x=.48+.032*j
            p.box(wall(x,1.24-.064*j),(.169,.031,.038),m.black,.009,axis=1)
        p.link(scene)


def _suspension(scene,m):
    p = Part('Box frame, wishbones and twin dampers')
    p.box((0,0,.532),(1.691,.844,.22),m.black,.041)
    for side in (-1,1):
        p.hose([(x,side*y,z) for x,y,z in
                ((-2.214,.47,.853),(-1.718,.405,.426),(-1.39,.38,.392),
                 (-.886,.38,.452),(.886,.38,.452),(1.39,.38,.392),
                 (1.718,.405,.426),(2.214,.47,.853))],.049,m.black,12)
        p.rod((-.88,.777*side,.583),(.88,.777*side,.583),.043,m.black,12)
        for f in (-1,1):
            x = 1.47*f
            def at(u,y,z):
                return Vector((x+u*f,y*side,z))
            p.rod(at(0,0,.491),at(0,.747,.444),.035,m.alloy,12)
            p.rod(at(-.447,.495,1.312),at(.566,.483,1.113),.034,m.black)
            p.rod(at(.09,.49,1.219),at(.391,.399,.56),.031,m.black)
            p.rod(at(-.575,.403,.499),at(-.218,.487,1.236),.035,m.black)
            p.rod(at(.074,.704,.421),at(.12,.254,.556),.017,m.rim)
            for h in (.331,.578):
                pivot = at(0,.694,h)
                p.turn(pivot,(0,0,1),[(-.036,.051),(.028,.051),(.052,.031)],m.alloy,12)
                for j in (-1,1):
                    p.rod(at(.307*j,.286,h+.087),pivot,.03,m.black,12)
                    p.rod(at(.191*j,.461,h+.054),at(0,.467,h+.054),.019,m.alloy)
            p.rod(at(0,.694,.312),at(0,.694,.609),.039,m.black,12)
            for j in (-1,1):
                # Keep the trailing damper inside the steered tyre's
                # inboard shoulder at full articulation.
                foot,top = at(.059*j,.604 if j<0 else .679,.38),at(-.082+.077*j,.435,1.248)
                if j<0:
                    p.rod(at(0,.694,.373),foot,.022,m.alloy)
                axis = top-foot
                def point(t):
                    return foot+t*axis
                p.rod(foot,top,.023,m.rim,12)
                p.rod(point(.413),point(.949),.042,m.alloy,16)
                p.rod(point(.136),point(.251),.035,m.black)
                for t in (.096,.461,.849,.918):
                    p.rod(point(t),point(t+.032),.054,m.black,14)
                if j==1:
                    u=axis.orthogonal().normalized()
                    v=axis.normalized().cross(u)
                    p.hose([point(.109+.756*t)+.06*(u*cos(16*pi*t)+v*sin(16*pi*t))
                            for t in steps(83)],.009,m.accent,7)
                else:
                    p.rod(at(-.197,.528,1.201),at(-.146,.537,.919),.033,m.accent,14)
                    p.hose([point(.88),at(-.198,.51,1.238),at(-.197,.528,1.201)],.009,m.ink)
    for f in (-1,1):
        for x,z in ((.86,.467),(1.47,.485),(2.137,.838)):
            p.rod((x*f,-.482,z),(x*f,.482,z),.045,m.black)
        p.turn((1.47*f,0,.478),(0,1,0),[(-.177,.069),(-.074,.138),(.073,.138),
                                        (.159,.091)],m.alloy,18)
    p.link(scene)


def _nose(scene,m):
    p = Part('Front clamshell and grille')
    def hood(x,y,d=0):
        return x,y,_belt(x)+.037*(1-(abs(y)/.754)**2)+d
    p.loft([[hood(.743+1.53*t,(1-2*u)*.756) for u in steps(26)] for t in steps(32)],
           m.paint,caps=False,closed=False)
    p.loft([[(2.273+dx,y,_belt(2.273)+.037*(1-(abs(y)/.754)**2)+dz)
             for y in ((1-2*u)*.756 for u in steps(26))]
            for dx,dz in ((0,0),(.009,-.008),(.014,-.023),(.014,-.043))],
           m.paint,caps=False,closed=False)
    for s in (-1,1):
        for y,w,mat in ((.377,.166,m.ink),(.571,.044,m.accent)):
            p.loft([[hood(.743+1.53*i/32,s*(y+u*w+.062*i/32),.005) for u in steps(4)]
                    for i in range(4,32)],mat,closed=False,caps=False,flip=s>0)
        for i in range(5):
            p.box(hood(1.252+.089*i,s*.212,.003),(.06,.274,.043),m.black,.013)
        for x in (1.055,2.067):
            p.turn(hood(x,s*.655),(0,0,1),[(-.013,.028),(.014,.028),(.021,.014)],m.rim,16)
    p.box((2.192,0,1.144),(.167,1.407,.48),m.ink,.052,radius=.111,n=5)
    p.box((2.247,0,1.145),(.09,1.35,.383),m.black,.023,radius=.098,n=4)
    for i in range(-3,4):
        p.box((2.3,0,1.14+i*.046),(.033,1.295-.017*abs(i),.019),m.ink,.006)
    p.box((2.302,0,1.16),(.049,.631,.167),m.black,.018)
    p.text('APEX',m.white,lambda u,v:(2.33,.516*u,1.165+.103*v))
    p.hose([(2.214,-.971,.96),(2.28,-.632,.936),(2.28,0,.936),
            (2.28,.632,.936),(2.214,.971,.96)],.027,m.accent)
    p.link(scene)
    for s in (-1,1):
        key='LampL' if s<0 else 'LampR'
        p = Part(key,key)
        p.box((2.22,s*.849,1.17),(.112,.398,.333),m.paint,.035,radius=.081,n=3)
        p.box((2.27,s*.849,1.165),(.083,.379,.253),m.black,.029,radius=.074,n=4)
        for i in (0,1,2):
            pos=(2.303,s*(.727+.104*i),1.161+.014*i)
            p.turn(pos,(1,0,0),[(0,.054),(.016,.052),(.023,.042)],m.rim,24)
            p.turn(pos,(1,0,0),[(.023,.041),(.034,.033),(.037,.024)],m.led,24)
        p.hose([(2.314,.698*s,1.253),(2.314,.975*s,1.265),
                (2.314,1.011*s,1.233),(2.314,1.011*s,1.144)],.012,m.led,8)
        p.rod((2.314,.719*s,1.078),(2.314,.897*s,1.078),.012,m.amber)
        p.link(scene)
    p = Part('Tubular bumper and skid plate','Lip')
    for h in (.678,.871):
        p.hose([(2.08,-.864,h+.106),(2.232,-.781,h+.051),(2.292,-.506,h),
                (2.304,0,h),(2.292,.506,h),(2.232,.781,h+.051),(2.08,.864,h+.106)],
               .038,m.black,12)
    for s in (-1,1):
        p.rod((2.285,s*.411,.87),(2.285,s*.411,.682),.031,m.alloy)
        p.rod((1.794,s*.389,.51),(2.292,s*.447,.691),.035,m.black)
        p.hose([(2.289,s*.307,.818),(2.329,s*.307,.723),(2.326,s*.411,.719),
                (2.287,s*.411,.812)],.015,m.accent)
    p.loft([[(x,y*w,z+.025*y*y) for y in (-1,-.93,-.77,0,.77,.93,1)] for x,w,z in
            ((1.623,.43,.344),(1.953,.433,.409),(2.223,.472,.568),(2.281,.522,.701))],
           m.alloy,closed=False,caps=False)
    for i in (-2,-1,0,1,2):
        p.rod((2.063,.122*i,.476),(2.203,.122*i,.561),.017,m.ink,8)
    p.link(scene)


def _tail(scene,m):
    p = Part('Tube bed, rear lamps, spare and fuel tank')
    # Bolt-on differential cover, filler and deep sump inside the rails.
    p.turn((-1.47,0,.478),(-1,0,0),[(.066,.116),(.109,.129),(.118,.123),
           (.128,.103),(.148,.09),(.152,.065)],m.black,24)
    p.turn((-1.615,0,.497),(-1,0,0),[(0,.023),(.018,.021)],m.alloy,6)
    for i in range(10):
        a=tau*i/10
        p.turn((-1.581,.111*cos(a),.478+.111*sin(a)),(-1,0,0),[(0,.009),(.017,.009)],m.alloy,6)
    p.box((-1.524,0,1.049),(1.379,1.208,.261),m.black,.034)
    p.box((-2.192,0,1.191),(.166,2.024,.449),m.paint,.046,radius=.058)
    p.box((-2.272,0,1.203),(.042,1.489,.278),m.black,.018,radius=.044)
    p.text('APEX RUNNER',m.white,lambda u,v:(-2.297,-1.207*u,1.208+.141*v))
    p.rod((-2.241,-.936,.899),(-2.241,.936,.899),.048,m.black)
    for s in (-1,1):
        p.box((-2.268,s*.881,1.201),(.066,.199,.336),m.ink,.027)
        # Fresnel stop rings and gridded marker below the lamp buckets.
        y=s*.881
        for z in (1.19,1.295):
            face=(-2.294,y,z)
            p.turn(face,(-1,0,0),[(0,.05),(.012,.05),(.018,.045),(.018,.039)],
                   m.alloy,20,caps=False)
            p.turn(face,(-1,0,0),[(.009,.041),(.019,.04),(.023,.036),
                   (.023,.025),(.02,.022),(.02,.011)],m.stop,20,caps=False)
            p.turn(face,(-1,0,0),[(.007,.014),(.017,.013)],m.black,12)
        for j in (-1,0,1):
            p.box((-2.305,y+.041*j,1.095),(.019,.034,.033),m.stop,.006,n=1)
        for j in (-1,1):
            p.rod((-2.296,y+.074*j,1.199),(-2.307,y+.074*j,1.199),.008,m.rim,6)
        # Riveted plate frame and quick-release clips along the bed rail.
        for z in (1.106,1.302):
            p.rod((-2.29,.708*s,z),(-2.3,.708*s,z),.01,m.rim,6)
        p.box((-2.269,.65*s,1.372),(.041,.107,.041),m.black,.008)
        p.rod((-2.286,.65*s,1.372),(-2.301,.65*s,1.372),.013,m.alloy,8)
        p.hose([(-2.264,.81*s,.914),(-2.319,.729*s,.915),
                (-2.32,.68*s,.974),(-2.294,.524*s,.985),
                (-2.321,.342*s,.974),(-2.325,.289*s,.902)],.017,m.black,8)
        p.rod((-2.318,.291*s,.902),(-2.236,.262*s,.902),.021,m.alloy,8)
        p.rod((-.548,s*.655,1.956),(-2.213,s*.756,1.409),.035,m.black,12)
        p.rod((-.718,s*.699,1.459),(-1.184,s*.686,1.748),.026,m.alloy)
        p.rod((-1.391,s*.749,1.399),(-1.624,s*.725,1.591),.023,m.alloy)
        p.rod((-2.23,s*.808,.901),(-1.83,s*.443,.668),.039,m.black)
        pos=(-2.137,s*.517,.814)
        p.turn(pos,(-1,0,0),[(-.281,.069),(.159,.068),(.17,.057),(.106,.055)],m.alloy,28,caps=False)
        p.turn(pos,(-1,0,0),[(.164,.057),(.154,.053),(.105,.052)],m.ink,26,caps=False)
        p.rod((-2.24,s*.517,.814),(-2.249,s*.517,.814),.053,m.ink,24)
        p.turn(pos,(-1,0,0),[(.119,.068),(.123,.074),(.146,.074),(.15,.068)],
               m.black,26,caps=False)
    pos = (-1.481,0,1.387)
    p.turn(pos,(0,0,1),[(-.159,.216),(-.154,.327),(-.105,.409),(.104,.409),
                           (.15,.361),(.159,.307),(.136,.22)],m.rubber,64,caps=False)
    p.turn(pos,(0,0,1),[(-.117,.181),(.126,.196),(.143,.222),(.142,.236)],m.black,48)
    # Match the running tyres' pitch, lateral shoulder offset and sweep.
    # The upper row turns into the sidewall beneath the crossed straps.
    for sign in (-1,1):
        for j in range(32):
            a=tau*(j+(.21 if sign>0 else 0))/32
            rows=[]
            for d,r in ((.005,.445),(.067,.443),(.091,.437),(.142,.389)):
                b=a+1.23*d+(.033 if d>.08 else 0)
                rows.append([(-1.481+(r+u)*cos(b+t),(r+u)*sin(b+t),1.387+sign*d)
                             for t,u in ((-.071,-.043),(-.057,0),(.049,0),(.069,-.043))])
            p.loft(rows,m.rubber,flip=sign>0,smooth=False)
    p.turn(pos,(0,0,1),[(.141,.212),(.154,.211),(.158,.234),(.144,.248)],
           m.alloy,40,caps=False)
    for i in range(12):
        a=tau*i/12
        p.turn((-1.481+.223*cos(a),.223*sin(a),1.54),(0,0,1),[(0,.01),(.009,.009)],m.black,6)
    for s in (-1,1):
        # Broad tensioned webbing clears the staggered tread shoulder.
        half=[(.55,1.17),(.473,1.345),(.452,1.459),(.434,1.504),
              (.398,1.537),(.359,1.551),(.29,1.558),(.099,1.561),(.062,1.562)]
        rows=[]
        for r,z in [(-r,z) for r,z in half]+list(reversed(half)):
            overlap=.009 if s>0 and abs(r)<.10 else 0
            rows.append([(-1.481+.894*r+.447*s*v,-s*.447*r+.894*v,z+h+overlap)
                         for v,h in ((-.026,0),(.026,0),(.026,.008),(-.026,.008))])
        p.loft(rows,m.accent,smooth=False)
        for end in (-1,1):
            p.turn((-1.481+.492*end,-s*.246*end,1.15),(0,0,1),
                   [(0,.039),(.047,.031)],m.black,10)
    p.box((-1.481,0,1.578),(.121,.101,.022),m.black,.007,axis=2)
    p.rod((-1.481,0,1.584),(-1.481,0,1.599),.023,m.rim,6)
    p.link(scene)


def _deform(scene,crush,separated):
    """Fold the nose around the left stay, leaving the long-travel gear intact."""
    for obj in scene.objects:
        group = obj.get('race_part')
        if group not in ('Body','Lip','LampL','CornerL') or obj.name.startswith('Box frame'):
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
            for v in obj.data.vertices:
                x,y,z = v.co
                a = 1.68*crush
                v.co.x = 2.227-.921*crush+(x-2.227)*cos(a)-(z-1.17)*sin(a)
                v.co.y += .124*crush
                v.co.z = 1.17-.418*crush+(x-2.227)*sin(a)+(z-1.17)*cos(a)
        else:
            for v in obj.data.vertices:
                x,y,z = v.co
                if x<1.294 or y>.567:
                    continue
                q = min(1,(x-1.294)/.9)
                w = q*q*min(1,(.567-y)/1.211)
                if x>2.267 and abs(y)<.343 and 1.068<z<1.256:
                    w=(.567-y)/1.211
                ridge=max(0,1-abs(x-1.697+.222*y)/.143)
                fold=max(0,1-abs(x-1.914+.171*y)/.114)
                v.co.x -= crush*w*(.921-.144*ridge)
                v.co.y -= crush*w*(.032+.327*ridge-.217*fold)
                v.co.z += crush*w*(.885*ridge-.442*fold-.21)
                if group=='Lip':
                    v.co.z -= crush*w*.64
        obj.data.update()


def build(scene):
    m = Finishes((.006,.215,.286),(.641,.928,.018))
    _suspension(scene,m)
    _flare(scene,m)
    _cab(scene,m)
    _nose(scene,m)
    _tail(scene,m)
    pivots = dict(CornerL=(1.584,-.927,1.313),CornerR=(1.584,.927,1.313),
                  LampL=(2.229,-.849,1.17),LampR=(2.229,.849,1.17),Lip=(2.187,0,.734))
    for key in ('FL','FR','RL','RR'):
        pos = (1.47 if key[0]=='F' else -1.47,-.966 if key[1]=='L' else .966,.445)
        pivots['Wheel'+key] = pos
        _wheel(scene,m,key,pos)
    return {'pivots':pivots,'deform':_deform}

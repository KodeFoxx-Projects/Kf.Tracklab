"""M2 CS Racing. Original TrackLab coupé sections with removable front assemblies."""
from math import cos, sin, pi, tau
from pathlib import Path
from runpy import run_path


_cup = run_path(str(Path(__file__).with_name('race_cup.py')))
_parts = _cup['parts']
Part, Finishes, Shell, steps, band, line = (_cup[k] for k in ('Part','Finishes','Shell','steps','band','line'))


def _front(scene,m,car):
    p = Part('M2 | Twin cooling grilles and lower intake')
    for s in (-1,1):
        def surface(y,z,h=.006):
            return car.front(s*y,z,h)
        # Two flared inlets, individual vanes and a rolled outer frame.
        rim = [(.022,.494),(.028,.602),(.052,.628),(.247,.628),(.297,.622),
               (.369,.595),(.376,.573),(.331,.478),(.303,.452),(.263,.438),
               (.087,.435),(.039,.454),(.022,.494)]
        band(p,surface,[(.022,.494,.585),(.044,.452,.617),(.079,.435,.625),
                         (.255,.432,.625),(.31,.446,.62),(.344,.509,.604),
                         (.379,.573,.59)],m.ink,.013,s<0)
        line(p,surface,rim,m.black,.026,.015)
        for j in range(8):
            y=.058+.036*j
            line(p,surface,[(y,.449+.026*max(0,j-5)),(y+.009,.539),(y+.012,.618)],
                 m.alloy,.021,.005)
        band(p,surface,[(0,.172,.37),(.409,.171,.352),(.478,.182,.337),(.533,.194,.211)],
             m.ink,.014,s<0)
        for j in range(4):
            z=.196+.043*j
            line(p,surface,[(0,z),(.493-j*.014,z)],m.black,.022,.005)
        q = Part('M2 | Brake inlet '+str(s),'CornerL' if s<0 else 'CornerR')
        band(q,surface,[(.532,.299,.363),(.582,.214,.397),(.669,.167,.434),
                         (.787,.173,.435),(.842,.235,.358)],m.ink,.015,s<0)
        for j in range(3):
            line(q,surface,[(.577,.238+.046*j),(.696,.253+.047*j),(.787,.262+.047*j)],
                 m.black,.028,.011)
        line(q,surface,[(.575,.31),(.639,.244),(.704,.202),(.794,.169)],m.accent,.044,.016)
        q.link(scene)
        key='LampL' if s<0 else 'LampR'
        q = Part(key+' double rings',key)
        band(q,surface,[(.356,.54,.595),(.461,.482,.628),(.667,.495,.649),
                         (.79,.538,.663),(.837,.613,.68)],m.ink,.015,s<0)
        line(q,surface,[(.394,.601),(.524,.627),(.686,.638),(.797,.659)],m.alloy,.026,.006)
        for y,z in ((.487,.546),(.626,.557)):
            pivot=surface(y,z,.024)
            q.turn(pivot,(1,s*.096,.026),[(0,.042),(.009,.044),(.014,.036)],m.black,28)
            q.turn(pivot,(1,s*.096,.026),[(.013,.028),(.019,.024),(.025,.016)],m.led,24)
            q.hose([surface(y+.058*cos(a),z+.047*sin(a),.041)
                    for a in ((.317+.773*t)*tau for t in steps(24))],.007,m.led,8)
        q.link(scene)
    p.turn(car.front(0,.655,.012),(1,0,.2),[(0,.029),(.009,.027)],m.black,28)
    p.turn(car.front(0,.655,.019),(1,0,.2),[(0,.019),(.006,.018)],m.accent,24)
    p.link(scene)


def _hood(scene,m,car):
    p = Part('M2 | Bonnet vents, pressed shoulders and latches')
    for s in (-1,1):
        p.hose([car.bonnet(.867+1.175*t,s*(.659-.146*t),.003)
                for t in steps(31)],.003,m.black)
        p.loft([[car.bonnet(.881+t*1.107,s*(.425-.188*t+u*.047),.006)
                 for u in steps(4)] for t in steps(27)],m.accent,caps=False,closed=False,flip=s>0)
        p.loft([[car.bonnet(.881+t*1.104,s*(.495-.188*t+u*.013),.006)
                 for u in steps(3)] for t in steps(27)],m.black,caps=False,closed=False,flip=s>0)
        p.turn(car.bonnet(1.663,s*.519,.001),(0,0,1),[(0,.027),(.006,.024)],m.black,18)
        p.turn(car.bonnet(1.663,s*.519,.008),(0,0,1),[(0,.015),(.005,.014)],m.rim,16)
        p.box((.748,s*.899,.608),(.187,.021,.085),m.black,.008,axis=1,radius=.037,n=4)
        p.rod((.683,s*.917,.613),(.813,s*.917,.613),.006,m.alloy)
    p.loft([[car.bonnet(1.524+.231*u,.493*(t-.5),.004) for t in steps(16)]
            for u in steps(8)],m.ink,caps=False,closed=False,flip=True)
    for j in range(4):
        p.hose([car.bonnet(1.541+j*.056,.457*(t-.5),.011) for t in steps(10)],.009,m.black)
    p.link(scene)


def _rear(scene,m,car):
    p = Part('M2 | Boot, racing wing, diffuser and quad exhaust')
    rows = []
    for t in steps(24):
        u=2*t-1
        x,z=-1.935-.011*u*u,1.176+.012*u*u
        rows.append([(x+a,.824*u,z+b) for a,b in
                     ((.013,-.009),(.007,.009),(-.137,.023),(-.26,.051),
                      (-.274,.048),(-.267,.034),(-.125,-.014),(-.036,-.02))])
    p.loft(rows,m.black,flip=True)
    p.hose([r[4] for r in rows],.005,m.accent)
    # Pressed plate pocket and recessed boot release.
    sill = car.tail+car.shift
    p.box((sill+.005,0,.511),(.049,.631,.193),m.ink,.016,radius=.035,n=4)
    for h,z,mat,w,r in ((.002,.717,m.ink,.039,.037),(.008,.717,m.alloy,.031,.028),
                         (.011,.717,m.black,.023,.021)):
        p.turn(car.rear(0,z,h),(-1,0,0),[(-.013,w),(.004,r)],mat,24)
    p.box((car.tail+car.shift-.009,0,.511),(.042,.578,.17),m.black,.012)
    p.text('M2 CS',m.white,lambda u,v:(car.tail+car.shift-.036,-.427*u,.511+.098*v))
    for s in (-1,1):
        foot=(-1.925,s*.423,.949)
        p.box(foot,(.211,.105,.033),m.black,.012)
        p.rod(foot,(-2.01,s*.423,1.176),.019,m.black)
        p.rod(foot,(-2.158,s*.423,1.19),.019,m.black)
        p.rod((-1.939,s*.423,.98),(-2.052,s*.423,1.115),.012,m.alloy)
        p.box((-2.072,s*.823,1.198),(.313,.017,.127),m.accent,.007,axis=1,radius=.046,n=5)
        p.text('52',m.white,lambda u,v:(-2.073-s*.146*u,s*.834,1.196+.084*v))
        def back(y,z,h=.006):
            return car.rear(y*s,z,h)
        band(p,back,[(.33,.717,.759),(.454,.663,.777),(.575,.636,.798),
                     (.727,.64,.812),(.823,.68,.827),(.85,.762,.839)],m.ink,.012,s>0)
        line(p,back,[(.356,.739),(.617,.754),(.747,.771),(.836,.805)],m.stop,.024,.016)
        line(p,back,[(.452,.678),(.702,.666),(.739,.695),(.739,.753)],m.stop,.028,.014)
        # Moulded reflector shelf and louvred outer edge.
        line(p,back,[(.343,.717),(.452,.663),(.575,.636),(.725,.64),(.821,.68)],m.black,.014,.006)
        line(p,back,[(.408,.706),(.576,.705),(.658,.705)],m.alloy,.02,.008)
        for i in range(6):
            y = .442+.026*i
            line(p,back,[(y,.71),(y+.017,.71)],m.white,.024,.005)
        for i in range(3):
            y = .761+.021*i
            p.rod(back(y,.702+.013*i,.018),back(y+.009,.748+.006*i,.018),.005,m.alloy,7)
        # Wing saddle bolts, quarter-turn boot clips and captive plate nuts.
        for x in (-1.995,-1.855):
            p.turn((x,s*.423,.964),(0,0,1),[(0,.013),(.006,.012)],m.alloy,8)
        stud = back(.373,.582,.002)
        p.turn(stud,(-1,0,0),[(-.011,.025),(.007,.025),(.009,.021)],m.black,16)
        p.turn(stud,(-1,0,0),[(.009,.013),(.014,.012)],m.alloy,12)
        p.box((stud.x-.014,stud.y,.582),(.003,.018,.004),m.ink,.001,n=1)
        for z in (.455,.568):
            p.turn((sill-.027,s*.26,z),(-1,0,0),[(0,.008),(.006,.007)],m.alloy,8)
        # Side scallop with a bumper rub strip above a deepened diffuser.
        band(p,back,[(.565,.308,.355),(.652,.293,.375),(.773,.292,.377),(.817,.319,.365)],
             m.ink,.009,s>0)
        line(p,back,[(.584,.341),(.715,.341),(.799,.35)],m.accent,.014,.009)
        line(p,back,[(0,.255),(.309,.27),(.365,.31),(.59,.314),(.649,.276),(.796,.227)],
             m.black,.012,.009)
        for y in (.072,.133,.194,.255):
            p.rod(back(y,.161,.015),back(y+.029,.238,.015),.009,m.ink,6)
        line(p,back,[(.581,.599),(.521,.564),(.491,.416),(0,.412)],m.black,.011,.003)
        band(p,back,[(0,.138,.244),(.551,.143,.273),(.686,.151,.277),(.811,.158,.205)],
             m.black,.013,s>0)
        for u in (.16,.315,.668):
            p.box((car.tail+car.shift+.076,s*u,.154),(.217,.012,.123),m.ink,.005)
        for y in (.417,.531):
            pos=(car.tail+car.shift+.067,y*s,.184)
            p.turn(pos,(-1,0,0),[(0,.053),(.098,.052),(.118,.05),(.118,.043),(.074,.042)],
                   m.rim,32,caps=False)
            # Recessed soot sleeve keeps the polished rim thin.
            p.turn(pos,(-1,0,0),[(.114,.044),(.109,.041),(.077,.039)],m.ink,28,caps=False)
            p.rod((pos[0]-.077,pos[1],.184),(pos[0]-.079,pos[1],.184),.039,m.ink,28)
        heat = [(.027,0),(.033,.006),(.034,.013)]
        p.loft([[(sill-h,.474*s+u,.184+v) for u,v in _parts['rounded'](.252-j,.138-j,.068-j/2,5)]
                for h,j in heat],m.alloy,flip=True,caps=False)
        # The collar wraps both tailpipes and seats inside the diffuser.
        p.loft([[(sill-h,.474*s+u,.184+v) for u,v in _parts['rounded'](.252,.138,.068,5)]
                for h in (-.06,.027)],m.black,flip=True,caps=False)
    p.link(scene)


def build(scene):
    m = Finishes((.764,.821,.917),(.006,.133,.507))
    car = Shell(scene,m,False)
    _front(scene,m,car)
    _hood(scene,m,car)
    _rear(scene,m,car)
    rails = [((.602,1.263,-.062),(.771,.854,-.68)),((.62,1.309,.102),(.779,.858,-.266)),
             ((.632,1.322,.557),(.785,.879,.523)),((.623,1.284,.835),(.806,.882,.909)),
             ((.604,1.195,1.013),(.787,.901,1.132)),((.577,1.129,1.154),(.779,.94,1.557))]
    return _cup['complete'](scene,m,car,rails,'M2 CS RACING','52')

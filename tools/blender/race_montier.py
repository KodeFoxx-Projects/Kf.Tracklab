"""Montier 79. Lamp slots carry the two polished radiator bezels, no lamps."""
from math import cos, sin, tau, pi
from pathlib import Path
from runpy import run_path


_f=run_path(str(Path(__file__).with_name('race_formula.py')))
_parts=_f['parts']
Part,Finishes,steps,shell,loft,foil=(_f[k] for k in ('Part','Finishes','steps','shell','loft','foil'))


def _tub(scene,m):
    p=Part('Rolled alloy monocoque and cockpit')
    shell(p,[(2.231,.181,.11,.162),(1.835,.271,.096,.178),(.517,.392,.074,.184),
             (-.458,.398,.087,.194),(-1.541,.306,.122,.21)],m.ink)
    shell(p,[(1.891,.298,.117,.628),(1.715,.322,.111,.656),(1.276,.361,.104,.699),
             (.71,.391,.099,.731),(.513,.383,.098,.727),(.416,.38,.103,.694),
             (.339,.351,.104,.493),(.151,.344,.104,.423),(-.187,.345,.115,.423),
             (-.407,.374,.121,.597),(-.493,.35,.13,.674),(-.693,.266,.144,.588)],
          m.paint,roundness=.75,n=44)
    if scene.get('race_seated',False):
        # Drop the hidden shelf inside the tub to clear the elbow pockets.
        for i,(x,y,z) in enumerate(p.points):
            if -.35<x<.41 and abs(y)<.27 and z>.29:
                t = min(1.,(.41-x)/.12,(x+.35)/.09,(.27-abs(y))/.057)
                p.points[i] = (x,y,z-(z-.290)*t)
        p.box((-.043,0,.304),(.681,.475,.056),m.ink,.016)
    else:
        p.box((-.054,0,.423),(.783,.611,.113),m.ink,.043)
    for s in (-1,1):
        keys=[(.643,.348,.688),(.513,.36,.698),(.215,.378,.667),
              (-.186,.388,.648),(-.397,.374,.676),(-.551,.334,.671),(-.665,.264,.571)]
        rows=[]
        for x,w,z in loft(keys):
            rows.append([(x,s*y,h) for y,h in ((.215,.232),(.252,z-.008),(.271,z),
                         (w-.073,z+.006),(w-.034,z-.012),(w-.006,z-.077),
                         (w+.003,.395),(w-.017,.216),(w-.071,.163),(.225,.151))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([(x,s*.254,z-.005) for x,w,z in loft(keys)],.018,m.ink,10)
        p.hose([(.996,s*.31,.216),(.35,s*.379,.211),(-.419,s*.371,.214),
                (-.717,s*.309,.237)],.033,m.accent)
        p.box((.013,s*.385,.434),(.534,.019,.313),m.white,.007,axis=1,radius=.15,n=6)
        p.text('79',m.black,lambda u,v:(.013-s*.337*u,s*.401,.434+.222*v))
        p.text('MONTIER',m.white,lambda u,v:(.964-s*.506*u,s*(.384+.019*u*s),.399+.081*v))
        for i in range(9):
            x=.687+i*.083
            p.rod((x,s*(.389-.006*i),.334),(x,s*(.391-.006*i),.352),.008,m.rim,8)
        p.rod((.556,s*.296,.546),(.536,s*.532,.758),.016,m.alloy)
        p.turn((.541,s*.532,.766),(1,0,0),[(-.052,.066),(-.041,.079),(.015,.074),
                                                   (.051,.041),(.058,.024)],m.accent,32)
        p.turn((.541,s*.532,.766),(-1,0,0),[(.053,.066),(.058,.059)],m.rim,28)
    def screen(u,t):
        return (.534-.203*t-.114*u*u,(.193+.079*t)*u,.675+.053*(1-u*u)+(.02+.148*t)*t)
    p.loft([[screen(2*u-1,t) for u in steps(26)] for t in steps(12)],m.glass,closed=False,caps=False)
    for t in (.013,.993):
        p.hose([screen(2*u-1,t) for u in steps(26)],.011,m.alloy)
    p.hose([(-.361,-.253,.589),(-.407,-.127,1.015),(-.423,-.096,1.047),
            (-.423,.096,1.047),(-.407,.127,1.015),(-.361,.253,.589)],.026,m.rim,14)
    for s in (-1,1):
        p.rod((-.417,s*.108,1.03),(-.831,s*.146,.582),.018,m.rim,12)
    def roundel(x,y,h):
        radius=.35-.089*(x-1.411)
        crown=.686-.098*(x-1.411)
        z=.5*(crown-.105)*(1+(1-abs(y/radius)**(2/.75))**(.75/2))
        return x,y,.105+z+h
    p.loft([[roundel(1.411+r*cos(tau*j/56),r*sin(tau*j/56),.006)
             for j in range(56)] for r in (.204,.194,.164,.125,.089,.045,.009)],
           m.white,caps=False)
    p.text('79',m.ink,lambda u,v:roundel(1.411-.258*v,.256*u,.015))
    p.hose([(.548,0,.731),(.767,0,.734),(1.016,0,.722),(1.195,0,.704)],.013,m.accent)
    p.link(scene)


def _nose(scene,m):
    p=Part('Radiator frame and water pipes')
    p.box((2.252,0,.359),(.339,.264,.205),m.ink,.017,radius=.072)
    p.box((2.409,0,.361),(.043,.295,.242),m.black,.012,radius=.067)
    for j in range(-9,10):
        p.rod((2.437,.014*j,.277),(2.437,.014*j,.452),.003,m.alloy,5)
    for j in range(4):
        p.rod((2.438,-.134,.304+.037*j),(2.438,.134,.304+.037*j),.003,m.black,5)
    for s in (-1,1):
        p.rod((1.84,s*.094,.521),(2.36,s*.113,.441),.026,m.black)
        p.hose([(1.82,.153*s,.184),(2.197,s*.117,.207),(2.337,s*.121,.311)],.019,m.alloy)
        p.rod((2.006,s*.107,.481),(2.229,s*.126,.228),.015,m.alloy)
        p.rod((2.22,s*.132,.22),(2.399,s*.154,.262),.018,m.alloy)
        side='L' if s<0 else 'R'
        q=Part('Bonnet cheek '+side,'Corner'+side)
        rows=[]
        for x,w,b,h in loft([(2.417,.164,.229,.492),(2.387,.196,.211,.517),
                            (2.306,.249,.174,.575),(2.154,.271,.153,.601),
                            (1.951,.292,.126,.623),(1.89,.298,.117,.628)]):
            ring=[]
            for j in range(25):
                a=pi*j/24
                c=cos(a)
                ring.append((x,s*w*sin(a)**.75,(b+h)/2+(h-b)/2*abs(c)**.75*(1 if c>0 else -1)))
            rows.append(ring)
        q.loft(rows,m.paint,closed=False,caps=False,flip=s<0)
        q.hose([row[0] for row in rows],.009,m.accent)
        q.hose([row[19] for row in rows],.007,m.accent)
        for row in rows[3::4]:
            x,y,z=row[9]
            q.rod((x,y,z),(x,y+.006*s,z+.002),.008,m.alloy,8)
        q.link(scene)
        a=Part('Radiator bezel '+side,'Lamp'+side)
        a.hose([(2.454,s*y,z) for y,z in ((0,.483),(.079,.483),(.117,.477),(.143,.457),
                                          (.158,.413),(.159,.321),(.147,.272),(.109,.246),
                                          (.079,.239),(0,.239))],.018,m.rim,12)
        for z in (.274,.429):
            a.rod((2.389,s*.147,z),(2.447,s*.147,z),.015,m.black)
        a.link(scene)
    p.link(scene)
    q=Part('Aluminium air dam','Lip')
    foil(q,[(2.423-.065*t*t,.268*t,.157+.032*t*t,.289,.067,.007)
            for t in (2*u-1 for u in steps(24))],m.accent)
    for s in (-1,1):
        q.rod((2.207,s*.221,.181),(2.283,s*.133,.289),.012,m.alloy)
    q.link(scene)


def _transaxle(p,m):
    """Finned tail housing with a sealed rain light, joint boots and exhaust stays."""
    # The circular optic remains wholly inside the protected centreline band
    # when either wing end is damaged. The casting carries a separate retainer.
    origin=(-2.33,0,.333)
    axis=(-1,0,0)
    p.turn(origin,axis,[(-.012,.065),(.009,.064),(.014,.059)],m.ink,24)
    p.turn(origin,axis,[(.012,.059),(.022,.058),(.024,.054),(.024,.047),
                        (.018,.046)],m.rim,28,caps=False)
    p.turn(origin,axis,[(.015,.046),(.029,.046),(.036,.043),(.038,.037),
                        (.034,.036),(.038,.032),(.041,.025),(.038,.024),
                        (.041,.017),(.042,.008)],m.stop,28)
    for s in (-1,1):
        p.rod((-2.326,.074*s,.333),(-2.346,.074*s,.333),.008,m.alloy,6)
        # Webs rise out of the taper of the final drive rather than crossing
        # the gear case at one constant height.
        for i in range(3):
            y=(.141+.008*i)*s
            p.loft([[(x,y*v*v0,z+u) for v,u in ((0,0),(1,0),(1,.008),(0,.008))]
                    for x,v0,z in ((-2.31,.9,.311+i*.021),(-2.24,1.,.303+i*.028),
                                    (-2.109,1.,.281+i*.043),(-1.978,1.,.275+i*.051))],
                   m.black,flip=s<0)
        # The bolted carrier is concentric with the existing axle shaft.
        end=(-1.725,0,.36)
        p.turn(end,(0,s,0),[(.136,.113),(.18,.112),(.192,.096),(.208,.091),
                            (.212,.076)],m.black,16)
        p.turn(end,(0,s,0),[(.209,.09),(.22,.09),(.22,.057)],m.alloy,16,caps=False)
        p.turn(end,(0,s,0),[(.212,.063),(.232,.061),(.247,.047),(.26,.054),
                            (.274,.042),(.285,.046),(.304,.03),(.31,.024)],m.ink,14)
        for i in range(6):
            a=i*tau/6
            x,z=end[0]+.076*cos(a),end[2]+.076*sin(a)
            p.rod((x,s*.217,z),(x,s*.228,z),.008,m.rim,6)
        # The hangers tie the paired exhausts to the support struts.
        p.turn((-2.097,s*.325,.485),(-1,-s*.081,.25),
               [(-.016,.072),(-.012,.079),(.012,.079),(.016,.072)],m.alloy,20,caps=False)
        p.rod((-2.096,s*.252,.489),(-2.112,s*.172,.501),.009,m.alloy,8)
        p.rod((-2.112,s*.172,.501),(-2.119,s*.173,.515),.014,m.black,6)
        p.box((-2.037,s*.338,.765),(.097,.075,.046),m.alloy,.006,axis=1,radius=.016)
        for x in (-2.067,-2.011):
            p.rod((x,s*.368,.764),(x,s*.384,.764),.009,m.rim,6)

    # Breather head and braided return on top of the case.
    p.turn((-2.051,0,.417),(0,0,1),[(0,.033),(.038,.032),(.043,.021),
           (.058,.021),(.058,.034),(.068,.034),(.072,.029)],m.alloy,14)
    p.hose([(-2.049,.016,.468),(-2.025,.062,.463),(-1.971,.104,.457),
            (-1.889,.109,.463),(-1.751,.139,.504),(-1.593,.185,.516),
            (-1.465,.225,.533)],.008,m.ink,7)


def _engine(scene,m):
    p=Part('Induction trumpets, tubular headers and transaxle')
    bronze=_parts['finish']('Heat stained steel',(.37,.202,.084),.93,.305)
    blue=_parts['finish']('Tempered steel',(.152,.109,.281),.84,.337)
    shell(p,[(-.527,.193,.227,.539),(-.691,.238,.166,.585),(-1.372,.23,.198,.58),
             (-1.546,.197,.173,.513),(-1.895,.167,.206,.479),(-2.127,.146,.222,.429),
             (-2.333,.093,.267,.391)],m.black,roundness=.61)
    for s in (-1,1):
        p.box((-1.083,s*.211,.548),(.841,.195,.162),m.alloy,.036)
        p.box((-1.082,s*.216,.633),(.856,.141,.069),m.paint,.017)
        p.rod((-1.494,s*.302,.593),(-.692,s*.302,.593),.018,m.accent)
        for i in range(5):
            x=-.753-.164*i
            p.turn((x,s*.163,.584),(0,.35*s,1),
                   [(0,.048),(.152,.046),(.232,.058),(.245,.066),(.253,.064),
                    (.256,.058),(.241,.052),(.212,.045)],m.rim,28,caps=False)
            p.rod((x,s*.219,.743),(x,s*.226,.763),.046,m.ink,22)
            p.rod((x,s*.266,.624),(x,s*.277,.649),.011,m.rim,6)
            y=.479-.029*i
            p.hose([(x,s*.224,.474),(x,s*.328,.491),(x-.036,s*(y-.025),.454),
                    (x-.087,s*y,.387),(x-.161,s*y,.343),
                    (-1.548,s*(.388-.014*i),.321+.033*i)],.029,m.alloy,12)
            p.rod((x,s*.303,.498),(x,s*.336,.483),.034,bronze,12)
        p.hose([(-1.465,s*.365,.393),(-1.549,s*.355,.393),(-1.717,s*.348,.401),
                (-2.173,s*.319,.503),(-2.267,s*.309,.531)],.073,m.alloy,22)
        p.turn((-2.245,s*.311,.526),(-1,-s*.081,.25),
               [(-.141,.074),(-.088,.075),(-.033,.074)],bronze,32,caps=False)
        p.turn((-2.245,s*.311,.526),(-1,-s*.081,.25),
               [(-.039,.074),(.01,.075),(.028,.075)],blue,32,caps=False)
        p.turn((-2.245,s*.311,.526),(-1,-s*.081,.25),
               [(0,.075),(.061,.074),(.126,.076),(.136,.072),(.136,.062),(.082,.059)],
               m.rim,32,caps=False)
        p.rod((-2.282,s*.309,.535),(-2.318,s*.306,.546),.061,m.ink,24)
        p.rod((-1.798,s*.113,.316),(-2.039,s*.337,.792),.022,m.alloy)
        p.rod((-2.146,s*.118,.382),(-2.039,s*.337,.792),.017,m.black)
        p.box((-2.042,s*.558,.837),(.371,.024,.189),m.paint,.009,axis=1,radius=.072,n=3)
        p.text('79',m.white,lambda u,v:(-2.043-s*.182*u,s*.573,.836+.121*v))
    foil(p,[(-1.891,.554*t,.762+.006*t*t,.302,.084,.093)
            for t in (2*u-1 for u in steps(20))],m.paint)
    p.rod((-2.19,-.549,.871),(-2.19,.549,.871),.018,m.accent)
    p.link(scene)
    details=Part('Bolted gearbox cover, breather and rain light')
    _transaxle(details,m)
    details.link(scene)


def _deform(scene,crush,separated):
    for obj in scene.objects:
        group=obj.get('race_part')
        if group not in ('Lip','LampL','CornerL') and not obj.name.startswith('Radiator frame'):
            continue
        for v in obj.data.vertices:
            x,y,z=v.co
            w=max(0,min(1,(x-1.89)/.513))*max(0,min(1,(.19-y)/.311))
            bend=max(0,1-abs(x-2.119+.212*y)/.099)
            v.co.x-=crush*w*(.941-.207*bend)
            v.co.y-=crush*w*(.291+.546*bend)
            v.co.z+=crush*w*(.52*bend-.304)
            if group=='Lip':
                v.co.z=max(.023,v.co.z-.315*crush*w)
        obj.data.update()


def build(scene):
    m=Finishes((.009,.143,.078),(.885,.415,.018))
    _tub(scene,m)
    if scene.get('race_seated',False):
        run_path(str(Path(__file__).with_name('race_open.py')))['fit'](scene,m,'Montier')
    else:
        _f['driver'](scene,m,True)
    _nose(scene,m)
    _engine(scene,m)
    pivots=dict(LampL=(2.447,-.119,.36),LampR=(2.447,.119,.36),
                CornerL=(2.165,-.188,.38),CornerR=(2.165,.188,.38),Lip=(2.324,0,.164))
    _f['suspension'](scene,m,pivots,True)
    return {'pivots':pivots,'deform':_deform}

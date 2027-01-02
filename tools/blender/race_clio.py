"""Clio Cup. Bowed glass and removable hardware around the TrackLab ClioCup cage."""
from pathlib import Path
from runpy import run_path


_cup = run_path(str(Path(__file__).with_name('race_cup.py')))
_parts = _cup['parts']
Part, Finishes, Shell, steps, band, line = (_cup[k] for k in ('Part','Finishes','Shell','steps','band','line'))


def _front(scene,m,car):
    p = Part('Clio | Cooling inlets and badge')
    for s in (-1,1):
        def surface(y,z,h=.006):
            return car.front(s*y,z,h)
        band(p,surface,[(0,.456,.609),(.228,.466,.611),(.421,.521,.596),(.493,.55,.609)],
             m.ink,.009,s<0)
        band(p,surface,[(0,.165,.369),(.378,.167,.349),(.467,.186,.302),(.501,.212,.244)],
             m.ink,.011,s<0)
        for i in range(5):
            h=.189+.034*i
            line(p,surface,[(0,h),(.434-i*.016,h)],m.black,.018,.006)
        for i in range(11):
            y=.082+i*.032
            line(p,surface,[(y,.489+i*.006),(y+.012,.591)],m.black,.014,.003)
        line(p,surface,[(.076,.468),(.287,.489),(.416,.531),(.505,.539)],m.rim,.017,.007)
        q = Part('Clio | Outboard duct '+str(s),'CornerL' if s<0 else 'CornerR')
        band(q,surface,[(.531,.162,.211),(.594,.166,.354),(.733,.179,.415),(.784,.207,.403)],
             m.ink,.013,s<0)
        line(q,surface,[(.536,.186),(.71,.199),(.761,.266),(.774,.397)],m.black,.021,.011)
        for i in range(3):
            line(q,surface,[(.621,.221+i*.045),(.745,.241+i*.046)],m.black,.021,.006)
        q.link(scene)
        key='LampL' if s<0 else 'LampR'
        q = Part(key+' swept cluster',key)
        band(q,surface,[(.423,.528,.59),(.577,.503,.625),(.676,.485,.643),
                         (.764,.471,.654),(.811,.51,.671)],m.ink,.017,s<0)
        line(q,surface,[(.428,.587),(.574,.599),(.709,.628),(.809,.657)],m.led,.029,.009)
        line(q,surface,[(.662,.461),(.744,.457),(.784,.476),(.798,.521),(.805,.649)],
             m.led,.021,.0085)
        for y,z,r in ((.592,.554,.044),(.689,.555,.041)):
            pivot=surface(y,z,.023)
            axis=(1,s*(.064 if y<.6 else .214),.072)
            q.turn(pivot,axis,[(-.013,r),(.008,r),(.016,.86*r),(.009,.701*r)],m.rim,28,caps=False)
            q.turn(pivot,axis,[(0,.822*r),(.013,.677*r),(.018,.39*r)],m.led,24)
        q.link(scene)
    for s in (-1,1):
        p.hose([car.front(0,.614,.024),car.front(.058*s,.538,.024),
                car.front(0,.467,.024)],.009,m.rim,8)
    p.link(scene)


def _rear(scene,m,car):
    p = Part('Clio | Hatch, exhaust and diffuser')
    # Pressed plate recess, black rubber surround and hatch release.
    sill = car.tail+car.shift
    p.box((sill+.006,0,.396),(.047,.637,.213),m.black,.014,radius=.037,n=4)
    latch = car.rear(0,.747,.003)
    p.turn(latch,(-1,0,0),[(-.013,.044),(.007,.045),(.014,.04)],m.ink,24)
    p.turn(latch,(-1,0,0),[(.014,.035),(.021,.031),(.021,.017),(.016,.015)],m.alloy,24,caps=False)
    p.box((latch.x-.018,0,.747),(.012,.026,.008),m.black,.003)
    p.box((car.tail+car.shift-.009,0,.395),(.036,.58,.181),m.ink,.013)
    p.text('CLIO CUP',m.white,lambda u,v:(car.tail+car.shift-.03,-.491*u,.391+.094*v))
    line(p,car.rear,[(-.548,.536),(0,.513),(.548,.536)],m.black,.013,.008)
    for s in (-1,1):
        def back(y,z,h=.006):
            return car.rear(y*s,z,h)
        band(p,back,[(.132,.808,.853),(.393,.772,.855),(.657,.729,.907),(.821,.83,.917)],
             m.ink,.009,s>0)
        band(p,back,[(.139,.82,.842),(.411,.788,.818),(.65,.756,.793),(.822,.849,.902)],
             m.stop,.017,s>0)
        line(p,back,[(.425,.843),(.673,.878),(.776,.904)],m.stop,.023,.012)
        # Moulded lens edge and a stepped reversing reflector.
        line(p,back,[(.14,.809),(.39,.773),(.656,.728),(.819,.829)],m.black,.014,.006)
        line(p,back,[(.141,.855),(.392,.859),(.66,.911),(.808,.917)],m.black,.012,.005)
        line(p,back,[(.465,.812),(.651,.825),(.747,.861)],m.alloy,.017,.007)
        for i in range(6):
            y = .522+.022*i
            line(p,back,[(y,.819+.002*i),(y+.016,.821+.002*i)],m.white,.022,.005)
        # Molded quarter outlet. Let the louvres follow the return on the bumper.
        band(p,back,[(.532,.374,.433),(.57,.323,.467),(.698,.277,.486),(.771,.291,.49)],
             m.ink,.01,s>0)
        line(p,back,[(.54,.373),(.574,.326),(.703,.278),(.766,.291)],m.black,.014,.009)
        for i in range(3):
            y,z = .619-.025*i,.339+.044*i
            line(p,back,[(y,z),(.704,z-.019),(.746,z-.014)],m.black,.018,.009)
        # Flush safety pins with a recessed quarter-turn slot.
        stud = back(.474,.613,.002)
        p.turn(stud,(-1,0,0),[(-.009,.026),(.006,.026),(.009,.021)],m.black,16)
        p.turn(stud,(-1,0,0),[(.009,.014),(.013,.013)],m.alloy,12)
        p.box((stud.x-.014,stud.y,.613),(.003,.018,.004),m.ink,.001,n=1)
        for z in (.329,.462):
            p.turn((sill-.025,s*.265,z),(-1,0,0),[(0,.009),(.006,.008)],m.alloy,8)
        line(p,back,[(0,.272),(.416,.295),(.613,.241),(.747,.254)],m.black,.013,.008)
        line(p,back,[(.613,.928),(.602,.635),(.49,.53)],m.ink,.008,.003)
        band(p,back,[(0,.137,.261),(.416,.142,.286),(.601,.171,.23),(.741,.211,.242)],
             m.black,.011,s>0)
        for y in (.156,.319,.593):
            p.box((car.tail+car.shift+.076,s*y,.167),(.226,.016,.114),m.ink,.006)
    p.turn((car.tail+car.shift+.047,-.462,.191),(-1,0,0),[(0,.067),(.085,.069),
                                        (.104,.066),(.104,.055),(.062,.053)],m.rim,36,caps=False)
    # Turned-in lip and sooted pipe inside the stainless outlet.
    p.turn((sill,-.462,.191),(-1,0,0),[(.024,.083),(.032,.082),(.033,.068)],m.black,28,caps=False)
    p.turn((sill,-.462,.191),(-1,0,0),[(.055,.055),(.049,.049),(.014,.047)],m.ink,28,caps=False)
    p.rod((sill-.014,-.462,.191),(sill-.017,-.462,.191),.047,m.ink,28)
    # Opposite the exhaust, a removable shank and a flat towing loop.
    boss = car.rear(.432,.35,.002)
    p.turn(boss,(-1,0,0),[(-.011,.029),(.009,.029),(.011,.022)],m.black,16)
    p.turn(boss,(-1,0,0),[(.011,.014),(.046,.014)],m.alloy,14)
    p.turn((boss.x-.029,.432,.313),(-1,0,0),[(0,.044),(.004,.047),(.017,.047),
            (.021,.043),(.021,.033),(.017,.03),(.003,.03),(0,.033),(0,.044)],m.black,24,caps=False)
    rows = []
    for i in steps(26):
        u = 2*i-1
        x,z = -1.368+.054*u**4,1.403-.052*u*u
        rows.append([(x+a,.618*u,z+b) for a,b in
                     ((.013,-.012),(0,0),(-.114,-.01),(-.226,-.016),(-.239,-.023),
                      (-.235,-.05),(-.162,-.061),(-.032,-.043))])
    p.loft(rows,m.black,flip=True)
    p.box((-1.599,0,1.339),(.035,.383,.024),m.stop,.008)
    p.link(scene)


def _bonnet(scene,m,car):
    p = Part('Clio | Rally intake, safety latch and bonnet film')
    rows=[]
    for x,w,z in ((.117,.181,1.464),(.104,.194,1.47),(-.127,.202,1.467),
                  (-.282,.156,1.449),(-.369,.098,1.42)):
        rows.append([(x,w*u,z-(z-1.355)*u**6) for u in (t*2-1 for t in steps(16))])
    p.loft(rows,m.paint,closed=False,caps=False)
    p.box((.126,0,1.423),(.014,.308,.065),m.ink,.006,radius=.027,n=4)
    for s in (-1,1):
        p.loft([[car.bonnet(.89+.962*t,s*(.414+.049*u-.146*t)) for u in steps(3)]
                for t in steps(27)],m.black,caps=False,closed=False,flip=s>0)
        p.hose([car.bonnet(.858+.989*t,s*(.65-.128*t),.002) for t in steps(28)],.0035,m.ink)
        p.turn(car.bonnet(1.471,s*.513,.001),(0,0,1),[(0,.021),(.009,.018)],m.rim,16)
    p.link(scene)


def build(scene):
    m = Finishes((.929,.464,.003),(.01,.062,.157))
    car = Shell(scene,m,True)
    _front(scene,m,car)
    _rear(scene,m,car)
    _bonnet(scene,m,car)
    # Rail and sill stations in TrackLab's original lateral, height, aft axes.
    rails = [((.584,1.326,-.132),(.744,.83,-.781)),((.619,1.378,.13),(.749,.846,-.289)),
             ((.637,1.399,.577),(.762,.882,.393)),((.612,1.383,1.051),(.756,.933,1.013)),
             ((.571,1.34,1.316),(.744,1.025,1.462)),((.576,1.323,1.568),(.705,.99,1.925))]
    return _cup['complete'](scene,m,car,rails,'CLIO CUP','37')

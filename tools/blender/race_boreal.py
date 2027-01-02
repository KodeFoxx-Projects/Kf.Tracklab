"""Boreal HX streamliner, +X nose, driver left −Y, Z up, metres."""
from math import sin, cos, pi, tau
from pathlib import Path
from runpy import run_path

_rear_parts=run_path(str(Path(__file__).with_name("race_truck_rear.py")))


_truck=run_path(str(Path(__file__).with_name('race_truck.py')))
_parts=_truck['parts']
Part, Finishes, steps=(_parts[k] for k in ('Part','Finishes','steps'))


def _cab(scene,m):
    _truck['glass'](scene,m,2.528,1.357,.047,1.256,2.532,'BOREAL HX')
    p=Part('Boreal flowing shoulder and cooling ducts')
    profile=[(-2.836,1.081,1.14),(-2.776,1.147,1.176),(-2.441,1.175,1.228),
             (-1.882,1.176,1.327),(-.756,1.173,1.488),(-.08,1.17,1.497),
             (.712,1.165,1.461),(1.54,1.172,1.382),(2.268,1.172,1.309),
             (2.564,1.153,1.258),(2.784,1.115,1.111),(2.899,1.057,.981)]
    rows=[]
    for x,w,h in profile:
        bottom = max(.93,min(1.069,h-.108))
        if abs(abs(x)-1.85)<.592:
            bottom=1.144 if x>0 else 1.098
        if x>2.65:
            bottom=h-.131
        # Return the shoulder below the instrument binnacle between the
        # A pillars. Leave the driver's wheel and harness clear of the skin.
        pocket=1.147 if -.08<=x<=2.268 else h
        # Kick up only the hidden return across the tyre crown. This
        # underside shares the fixed chassis seam in all damage poses.
        arch_clearance=.024 if abs(x+1.85)<.592 else 0.
        rows.append([(x,y*w,pocket if v==0 else h+(bottom-h)*v+
                     (arch_clearance if v==.99 else 0.)) for y,v in
                     ((0,0),(.761,0),(.86,.011),(.916,.038),(.975,.145),
                      (.998,.292),(1,.805),(.987,.935),(.943,.99),
                      (0,1),(-.943,.99),(-.987,.935),(-1,.805),
                      (-.998,.292),(-.975,.145),(-.916,.038),(-.86,.011),(-.761,0))])
    p.loft(rows,m.paint,flip=True)
    for s in (-1,1):
        p.hose([(x,s*w,h-.066) for x,w,h in profile],.012,m.accent)
        p.box((0,s*1.043,.653),(2.49,.239,.995),m.paint,.039,axis=1,radius=.105,n=4)
        p.box((0,s*1.131,.184),(2.554,.144,.111),m.black,.021)
        p.box((0,s*1.199,.204),(2.431,.011,.036),m.accent,.003)
        def panel(x,z,d=.006):
            return x,s*(1.164+d),z
        p.loft([[panel(-1.134+.026*t,.26+.71*t),panel(.767-.962*t,.26+.71*t)]
                for t in (0,1)],m.black,closed=False,caps=False,flip=s>0)
        for j in range(4):
            x=-1.071+.176*j
            p.rod(panel(x,.309,.021),panel(x+.107,.892,.021),.026,m.alloy)
        p.hose([panel(-.188,.964,.014),panel(.019,.81,.014),
                panel(.713,.311,.014),panel(1.201,.311,.014)],.023,m.accent)
        p.text('BOREAL HX',m.white,lambda u,v:panel(-.053-.624*s*u,.444+.113*v,.021))
        p.box((.758,s*1.173,.814),(.70,.02,.537),m.accent,.008,axis=1,radius=.072)
        p.text('92',m.white,lambda u,v:panel(.758-.456*s*u,.769+.302*v,.025))
        p.text('TRACKLAB',m.white,lambda u,v:panel(.758-.472*s*u,1.006+.057*v,.025))
        p.box((.462,s*1.169,1.298),(.236,.027,.049),m.black,.012)
        p.rod((.249,s*1.17,1.123),(.249,s*1.17,1.395),.005,m.ink,6)
        p.rod((-2.277,s*1.016,1.146),(-.716,s*.832,2.394),.055,m.accent,14)
    # The inlet extends over the leading edge and tapers into the spine.
    p.loft([[(x,y*w,z+t*h) for y,t in
             ((0,0),(.81,0),(1,.14),(1,.775),(.94,.925),(.728,.99),
              (0,1),(-.728,.99),(-.94,.925),(-1,.775),(-1,.14),(-.81,0))]
            for x,w,z,h in ((-.956,.324,2.177,.221),(-.431,.388,2.574,.203),
                            (-.085,.414,2.727,.188),(.425,.437,2.726,.225),
                            (.822,.451,2.692,.248),(.907,.446,2.68,.243))],m.accent)
    p.box((.911,0,2.828),(.026,.789,.15),m.ink,.009,radius=.07,n=4)
    for j in range(-4,5):
        p.rod((.928,.078*j,2.764),(.928,.078*j,2.894),.007,m.alloy,6)
    p.link(scene)


def _nose(scene,m):
    p=Part('Blade grille and nose beam')
    # Keep the original nose beam envelope. Turn the painted outer skin
    # back behind the grille instead of closing the aperture with a slab.
    def ring(x,w,h,r,z=.547):
        return [(x,y,z+v) for y,v in _parts['rounded'](w,h,r,4)]
    body=[ring(*q) for q in (
        (2.7135,1.457,.739,.064,.563),(2.766,1.546,.826,.102,.563),
        (2.903,1.546,.826,.102,.563),(2.932,1.529,.802,.089,.563),
        (2.952,1.481,.752,.078,.563),(2.955,1.449,.636,.112,.55),
        (2.949,1.425,.567,.106),(2.917,1.418,.55,.102),
        (2.769,1.402,.546,.102))]
    p.loft(body+[body[0]],m.paint,caps=False)
    # A rolled lip seals the bumper to the recessed cooling core.
    # Open folds keep the fins light when the damage mesh is subdivided.
    seal=[ring(*q) for q in (
        (2.924,1.449,.549,.103),(2.946,1.475,.588,.123),
        (2.961,1.477,.589,.124),(2.981,1.465,.577,.117),
        (2.99,1.426,.544,.109),(2.988,1.395,.509,.097),
        (2.974,1.383,.488,.093),(2.939,1.378,.481,.091),
        (2.875,1.343,.441,.08),(2.839,1.324,.435,.076))]
    p.loft(seal,m.ink,caps=False)
    p.box((2.841,0,.547),(.025,1.368,.457),m.ink,.009,radius=.064,n=4)
    for i in range(-9,10):
        z=.547+.021*i
        p.loft([[(2.851,y,z-.004),(2.868,y,z+.001),(2.851,y,z+.004)]
                for y in (-.665,0,.665)],m.rim,closed=False,caps=False,flip=True)
    for s in (-1,1):
        p.box((2.879,s*.348,.547),(.062,.023,.446),m.black,.004)
        p.box((2.909,0,.547+s*.187),(.043,1.348,.028),m.black,.005)
    # Each bowed alloy blade hooks into both rails. Keep the nose of the
    # section in the shared tear mask, including its folded trailing lip.
    for i in range(-7,8):
        y=i*.094
        profile=((-.031,-.01),(.006,-.013),(.012,-.009),(.014,-.003),
                 (.014,.003),(.011,.009),(.005,.012),(-.031,.011))
        rows=[]
        for t in (-1.,-.75,-.38,0.,.38,.75,1.):
            x=3.003-.037*t*t-.004*(i/7)**2
            rows.append([(x+dx,y+dy+.008*t*i/7,.547+t*.26) for dx,dy in profile])
        p.loft(rows,m.alloy)
    # Captive hex sockets on the service strip. Existing front materials
    # carry the bracket and the separate failed-lamp components.
    for y in (-.547,-.322,.322,.547):
        for z in (.275,.819):
            p.turn((2.974,y,z),(1,0,0),[(0,.012),(.014,.012),(.019,.009)],m.rim,10)
            p.rod((2.991,y,z),(2.994,y,z),.005,m.ink,6)
    p.box((2.963,0,.883),(.045,1.378,.067),m.accent,.02)
    p.box((3.018,0,.557),(.042,.681,.191),m.black,.017,radius=.045)
    p.text('BOREAL',m.white,lambda u,v:(3.043,.527*u,.556+.104*v))
    p.link(scene)
    for s in (-1,1):
        key='LampL' if s<0 else 'LampR'
        a=Part(key+' swept DRL',key)
        a.box((2.914,.947*s,.572),(.148,.357,.511),m.black,.036,radius=.103,n=5)
        for j in (0,1):
            pos=(2.981,.901*s,.476+.122*j)
            a.turn(pos,(1,0,0),[(0,.063),(.023,.059),(.032,.049),(.034,.04)],m.rim,28,caps=False)
            a.turn(pos,(1,0,0),[(.023,.041),(.039,.036),(.044,.018)],m.led,24)
        a.hose([(2.993,.818*s,.745),(2.993,.986*s,.709),(2.993,1.044*s,.665),
                (2.993,1.048*s,.412),(2.993,1.018*s,.382)],.019,m.led,10)
        a.rod((2.989,.866*s,.389),(2.989,.964*s,.389),.011,m.amber)
        a.link(scene)
    q=Part('HX carbon chin','Lip')
    rows=[]
    for t in steps(48):
        u=2*t-1
        x=3.106-.231*u**6
        rows.append([(x+dx,u*1.199,.128+dz+.028*u**4) for dx,dz in
                     ((0,0),(-.015,.064),(-.196,.109),(-.464,.093),(-.42,-.036),(-.038,-.022))])
    q.loft(rows,m.black,flip=True)
    q.hose([r[0] for r in rows],.013,m.accent)
    for s in (-1,1):
        for i in range(2):
            q.box((2.867,1.112*s,.239+.071*i),(.21,.105,.017),m.alloy,.006)
    q.link(scene)


def _deck(p,m):
    """Flush service hatch and loaded stay feet on the sloping rear deck."""
    def panel(x,y,h):
        return x,y,1.176+.052*(x+2.776)/.335+h

    def pad(x,y,w,t,h,r,mat):
        p.loft([[panel(x+u,y+v,z) for u,v in _parts['rounded'](w-j,t-j,r-j/2,2)]
                for z,j in ((-.008,0),(h-.004,0),(h,.007))],mat)

    pad(-2.609,0,.316,1.109,.006,.054,m.ink)
    pad(-2.609,0,.304,1.096,.011,.05,m.paint)
    for s in (-1,1):
        # Paired exit grilles sit on opposite sides of the hatch centre rib.
        y=s*.251
        pad(-2.607,y,.242,.4,.016,.027,m.ink)
        for x in (-2.706,-2.628,-2.55):
            p.loft([[panel(x+u,y+v,h*w) for u,h in
                     ((-.009,.017),(-.012,.045),(-.006,.049),(.061,.021),
                      (.065,.01),(.052,.01),(-.003,.039),(-.003,.017))]
                    for v,w in ((-.192,.45),(-.175,.99),(.175,.99),(.192,.45))],m.black)
        # Recessed turn latch, with the lock bar across the centre.
        y=.495*s
        pad(-2.63,y,.125,.061,.017,.022,m.black)
        p.rod(panel(-2.653,y,.016),panel(-2.653,y,.025),.021,m.alloy,10)
        p.rod(panel(-2.653,y-.012,.025),panel(-2.653,y+.012,.025),.004,m.ink,5)

        # The aluminium stay intersects the deck at x=-2.676, y=±.700.
        y=.7*s
        pad(-2.67,y,.193,.181,.027,.049,m.black)
        p.turn(panel(-2.67,y,.019),(.133,.014*s,.633),
               [(0,.059),(.016,.052),(.043,.047),(.043,.032)],m.alloy,12,caps=False)
        for j in (-1,1):
            p.rod(panel(-2.67,y+.07*j,.023),panel(-2.67,y+.07*j,.036),.013,m.alloy,6)

    # Recessed carrier and bezel retain the existing full-width stop strip.
    p.box((-2.875,0,.971),(.049,2.035,.082),m.black,.009,radius=.035)


def _transom(p,m):
    """Split return grille, cooled tail lamps and spun exhaust collars."""
    # The upper vent follows the roll of the back panel. The welded lip
    # projects farther than the outlet and shadows the top of the number panel.
    p.loft([[(x,y,h+z*w) for x,z in (
        (-2.872,.028),(-2.908,.054),(-2.934,.054),(-2.939,.044),
        (-2.931,.038),(-2.892,.024),(-2.892,-.031),(-2.914,-.043),
        (-2.914,-.051),(-2.87,-.051))]
        for y,h,w in ((-.612,.868,.26),(-.594,.856,.83),(-.541,.851,.98),
                      (-.28,.851,1),(0,.851,1),(.28,.851,1),(.541,.851,.98),
                      (.594,.856,.83),(.612,.868,.26))],m.black,flip=True)
    p.box((-2.9,0,.852),(.015,1.139,.058),m.ink,.005,radius=.026)
    p.box((-2.916,0,.342),(.035,.024,.142),m.black,.005)
    # The centre lock has no light source. Each damaged half of the brake
    # strip must switch off without disturbing the opposite side.
    p.box((-2.906,0,.971),(.036,.226,.069),m.ink,.008,radius=.031)
    for i in (-1,0,1):
        y=i*.062
        p.rod((-2.925,y-.019,.955),(-2.925,y+.019,.987),.007,m.alloy,6)
    for s in (-1,1):
        for i in range(6):
            y=(.045+.09*i)*s
            p.loft([[(x,y+t+s*delta,z) for x,t in (
                (-2.898,-.009),(-2.898,.009),(-2.924,.005),(-2.924,-.005))]
                for z,delta in ((.812,0),(.875,.041))],m.black)

        # The lower opening tapers towards the diffuser strakes between pipes.
        p.loft([[(x,s*y,z) for y,z in (
            (.004,.276),(.496+q,.276),(.532+q,.386),(.526+q,.413),
            (.004,.413))] for x,q in ((-2.857,.022),(-2.905,.022),(-2.918,.006))],
            m.ink,flip=s>0)
        for i in (1,2):
            y=.239*i
            p.loft([[(x,s*y+t,z) for x,t in (
                (-2.908,-.012),(-2.908,.012),(-2.931,.008),(-2.931,-.008))]
                for z in (.271,.413)],m.black)
        # A floating shield retained at the top and the two lateral ears.
        origin=(-2.766,.773*s,.404)
        p.turn(origin,(-1,0,0),[(.142,.151),(.157,.151),(.165,.146),
               (.165,.136),(.153,.132),(.145,.132)],m.alloy,28,caps=False)
        p.turn(origin,(-1,0,0),[(.144,.101),(.17,.101),(.178,.104)],m.black,28,caps=False)
        for y in (.598,.948):
            p.rod((-2.9,y*s,.404),(-2.922,y*s,.404),.016,m.alloy,6)

        # One dark rib separates the twin strings in each lamp cassette.
        p.box((-2.919,.876*s,.7575),(.048,.411,.022),m.black,.006,radius=.01)
        for y in (.679,1.073):
            p.rod((-2.905,y*s,.758),(-2.945,y*s,.758),.012,m.alloy,6)
        for z in (.696,.819):
            p.box((-2.927,s*.876,z),(.031,.431,.078),m.black,.011,radius=.032)
            p.box((-2.929,s*.876,z),(.039,.398,.053),m.stop,.014)
        # Captive fasteners and washer on the outer corners of the service plate.
        for z in (.474,.729):
            p.rod((-2.89,.522*s,z),(-2.911,.522*s,z),.013,m.alloy,6)


def _tail(scene,m):
    p=Part('Tail louvres, wing pylons and diffuser')
    _rear_parts['duct'](p,m)
    _deck(p,m)
    _transom(p,m)
    for s in (-1,1):
        p.rod((-2.251,s*.694,1.123),(-2.585,s*.712,1.743),.063,m.black,14)
        p.rod((-2.694,s*.698,1.104),(-2.561,s*.712,1.737),.033,m.alloy,12)
        p.box((-2.521,s*1.101,1.716),(.602,.052,.418),m.accent,.016,axis=1,radius=.114,n=5)
        p.text('92',m.white,lambda u,v:(-2.521-.369*s*u,1.131*s,1.71+.228*v))
        p.box((-2.854,s*.873,.766),(.139,.501,.319),m.ink,.042,radius=.088,n=3)
        pos=(-2.766,s*.773,.404)
        p.turn(pos,(-1,0,0),[(-.21,.13),(.197,.129),(.217,.116),(.217,.104),(.135,.103)],
               m.rim,42,caps=False)
        p.rod((-2.891,s*.773,.404),(-2.912,s*.773,.404),.109,m.ink,28)
    p.box((-2.723,0,.644),(.316,2.24,.864),m.paint,.063,radius=.115,n=4)
    p.box((-2.884,0,.601),(.04,1.136,.349),m.black,.017,radius=.058)
    p.text('BOREAL HX',m.white,lambda u,v:(-2.91,-.928*u,.61+.143*v))
    for s in (-1,1):
        p.box((-2.905,s*.557,.971),(.025,.846,.042),m.stop,.009,radius=.019)
    p.box((-2.661,0,.224),(.501,2.242,.125),m.black,.037)
    for i in range(-4,5):
        p.box((-2.673,.239*i,.189),(.489,.03,.203),m.ink,.009,axis=1,radius=.059)
    p.loft([[(x,y*1.11,z+.052*y**2) for x,z in
             ((-2.296,1.76),(-2.352,1.785),(-2.641,1.792),(-2.788,1.817),(-2.763,1.762),
              (-2.658,1.718),(-2.464,1.702),(-2.334,1.722))] for y in (t*2-1 for t in steps(22))],
           m.paint)
    p.hose([(-2.773,y*1.11,1.836+.052*y**2) for y in (t*2-1 for t in steps(22))],.027,m.accent)
    p.link(scene)


def build(scene):
    m=Finishes((.606,.75,.859),(.003,.166,.375))
    _cab(scene,m)
    _nose(scene,m)
    _tail(scene,m)
    return _truck['assemble'](scene,m,True)

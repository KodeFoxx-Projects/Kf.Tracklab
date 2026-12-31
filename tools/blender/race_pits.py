"""Original modular pit buildings and pit wall. Local -Y faces the circuit.

Garage stations repeat every 8 metres. Place the origin on the apron at the
centre of the threshold. Wall stations repeat every 4 metres at road height.
"""
from math import cos, sin, tau
from pathlib import Path
from random import Random
from runpy import run_path


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
finish = _parts['finish']


class Station(_parts['Part']):
    def slab(self, x, y, z, width, depth, height, surface):
        """Crisp metal folds and small hardware without per-edge bevels."""
        self.loft([[(x+i*width/2,y+j*depth/2,z+k*height/2)
                    for i,j in ((-1,-1),(1,-1),(1,1),(-1,1))] for k in (-1,1)],
                  surface,smooth=False)

    def face(self, x, y, z, width, height, surface, shear=0):
        """Front-facing paint transfer or exposed section of one skin."""
        first = len(self.points)
        self.points.extend((x+(i*width+j*shear)/2,y,z+j*height/2)
                           for i,j in ((-1,-1),(1,-1),(1,1),(-1,1)))
        self._face(tuple(range(first,first+4)),surface,False)

    def sign(self, label, x, y, z, width, height, surface):
        self.text(label,surface,lambda u,v:(x+width*u,y,z+height*v))


class Palette:
    def __init__(self):
        self.cast = finish('Warm precast',(.39,.379,.337),0,.87)
        self.stain = finish('Aggregate stain',(.201,.194,.177),0,.92)
        self.white = finish('Porcelain cladding',(.66,.673,.654),.19,.41)
        self.ash = finish('Folded zinc',(.31,.336,.36),.66,.35)
        self.steel = finish('Weathered steel',(.077,.095,.114),.50,.51)
        self.dark = finish('Powder coated frame',(.016,.023,.032),.35,.35)
        self.black = finish('Door gasket',(.008,.010,.014),.02,.71)
        self.blue = finish('Solar control glass',(.037,.080,.118),.57,.14,.42)
        self.red = finish('Signal vermilion',(.76,.026,.008),.24,.28,.37)
        self.aqua = finish('Timing teal',(.012,.47,.44),.17,.25,.23)
        self.lamp = finish('Service strip',(.869,.919,1.),.04,.38,light=2.2)


def wall(m, stand):
    p = Station('PitStand' if stand else 'PitWall')
    # Canted Jersey base with chamfered toe and shadow gap at each joint.
    section = [(-.30,-.20),(.30,-.20),(.30,.14),(.19,.42),(.16,.97),
               (.13,1.),(-.13,1.),(-.16,.97),(-.19,.42),(-.30,.14)]
    p.loft([[(x,y,z) for y,z in section] for x in (-1.995,1.995)],m.cast,smooth=False)
    rng = Random(87)
    for i in range(52):
        w = rng.uniform(.006,.072)
        p.face(rng.uniform(-1.95,1.95),-.301,.07,w,rng.uniform(.004,.091),m.stain,w*.45)
    for x in (-1.77,-.73,.73,1.77):
        for z in (.54,.855):
            y = -.19+(z-.42)*.03/.55
            p.rod((x,y+.006,z),(x,y-.003,z),.023,m.stain,10)
            p.rod((x,y-.003,z),(x,y-.005,z),.011,m.steel,8)
    p.slab(0.,-.177,.83,3.988,.026,.15,m.red)
    p.face(0.,-.191,.785,3.98,.016,m.white)
    for x in (-1.90,1.90):
        p.slab(x,0.,1.02,.185,.24,.046,m.steel)
        for j in (-1,1):
            p.rod((x,.081*j,1.04),(x,.081*j,1.063),.023,m.ash,6)
    if stand:
        timing(p,m)
        return p
    for x in (-1.90,1.90):
        p.hose([(x,0,1.04),(x,0,2.52),(x,-.045,2.66),(x,-.25,2.94)],.045,m.steel)
    for z in (1.07,1.82,2.56,2.89):
        y = 0 if z<2.6 else -.216
        p.rod((-2,y,z),(2,y,z),.024,m.steel,8)
    # Wire strips remain readable at chase-camera distances without a bank
    # of thin solid rods casting excessive overlapping shadows.
    for k in range(50):
        p.face(-1.96+k*.08,.002,1.81,.0045,1.5,m.steel)
    for k in range(17):
        p.face(0.,.003,1.12+k*.086,4.,.0045,m.steel)
    return p


def timing(p,m):
    p.slab(0.,1.08,.14,3.87,1.64,.28,m.dark)
    p.slab(0.,.87,1.06,3.92,1.38,.075,m.ash)
    for x in (-1.90,1.90):
        p.slab(x,1.,1.31,.062,1.66,2.10,m.steel)
        p.slab(x,.09,1.79,.084,.085,1.61,m.dark)
        p.rod((x,.08,2.1),(x,1.43,2.64),.034,m.ash)
    p.box((0.,.91,2.57),(3.985,2.24,.14),m.dark,.024,axis=0)
    p.slab(0.,-.201,2.56,3.98,.029,.147,m.aqua)
    p.slab(0.,-.16,2.35,3.91,.068,.296,m.dark)
    p.sign('TRACKLAB',.0,-.196,2.35,1.55,.19,m.white)
    for x in (-1.24,0.,1.24):
        p.slab(x,.64,1.39,.075,.09,.578,m.ash)
        p.slab(x,.59,1.59,1.06,.076,.577,m.black)
        p.slab(x,.634,1.59,.976,.012,.50,m.blue)
        for j in range(5):
            p.slab(x,.537,1.68-.044*j,.56,.035,.012,m.steel)
        p.hose([(x+.1,.54,1.46),(x+.11,.54,1.38),(x,.59,1.26),(x,.6,1.05)],.013,m.black)
        p.slab(x,1.11,1.114,.53,.20,.035,m.black)
        p.box((x,1.56,.80),(.58,.47,.10),m.dark,.025,axis=2)
        p.box((x,1.78,1.06),(.56,.075,.50),m.black,.025,axis=1)
        p.rod((x,1.56,.28),(x,1.56,.78),.054,m.steel)
    for x in (-1.75,1.75):
        p.rod((x,1.53,2.61),(x,1.53,2.78),.072,m.black)
        p.rod((x,1.53,2.78),(x,1.53,3.69),.011,m.steel)


def workshop(p,m):
    # Service cabinets, mobile trolley, wheel rack and extinguisher.
    for side in (-1,1):
        x = side*3.505
        # Impact-resistant kick panel and a cable channel below the sign rail.
        p.slab(x-side*.026,6.12,.62,.053,11.44,1.24,m.steel)
        p.slab(x-side*.039,6.12,1.19,.084,11.44,.106,m.aqua)
        p.slab(x-side*.037,6.12,2.77,.077,11.44,.59,m.dark)
        p.slab(x-side*.058,6.12,3.126,.13,11.44,.075,m.ash)
        p.text('SERVICE' if side<0 else 'WHEEL BAY',m.white,
               lambda u,v:(x-side*.081,1.86-side*u*2.15,2.77+v*.328))
        for i in range(7):
            y = .72+i*1.745
            p.slab(x-side*.019,y,1.84,.041,.018,1.21,m.stain)
            p.slab(x-side*.061,y,.61,.022,.038,1.11,m.dark)
        # Power sockets and coiled airline at each entrance.
        p.slab(x-side*.077,.938,1.625,.134,.39,.45,m.ash)
        for j in range(2):
            y = .854+.161*j
            p.rod((x-side*.13,y,1.64),(x-side*.186,y,1.64),.069,m.red if j else m.black)
        for i in range(3):
            p.hose([(x-side*(.097+.031*i),1.92+.288*cos(tau*j/24),1.81+.38*sin(tau*j/24))
                    for j in range(25)],.016,m.black,6)
        p.slab(x-side*.09,1.92,2.18,.2,.29,.076,m.red)
        p.hose([(x-side*.156,2.19,1.98),(x-side*.14,2.28,1.45),(x-side*.18,2.22,1.08)],.017,m.black,6)
        for i in range(4):
            y = 4.65+i*1.07
            p.slab(x-side*.278,y,1.18,.55,1.053,2.36,m.steel)
            p.slab(x-side*.564,y,1.24,.058,1.028,2.17,m.white)
            p.slab(x-side*.604,y,1.90,.023,1.028,.116,m.aqua)
            p.slab(x-side*.609,y+.413,1.11,.037,.042,.31,m.dark)
            for j in range(4):
                p.slab(x-side*.597,y,.316+.052*j,.015,.645,.019,m.steel)
    for i in range(6):
        x = i*1.04-2.6
        p.slab(x,11.38,.54,1.026,.85,1.08,m.steel)
        p.slab(x,11.52,2.27,1.026,.58,.73,m.white)
        p.slab(x,10.94,.97,.94,.045,.089,m.dark)
        p.slab(x,11.19,1.96,.97,.036,.034,m.dark)
    p.slab(0.,11.37,1.10,6.40,.95,.07,m.ash)
    p.slab(0.,11.44,1.88,5.93,.048,.053,m.lamp)
    p.box((-2.38,1.43,.68),(1.24,.65,.95),m.red,.033,axis=2)
    p.box((-2.38,1.43,1.18),(1.28,.675,.075),m.black,.014)
    for i in range(6):
        z = .35+i*.134
        p.slab(-2.38,1.10,z,1.11,.03,.127,m.red)
        p.slab(-2.38,1.079,z+.055,1.11,.025,.024,m.ash)
    for x in (-2.85,-1.92):
        for y in (1.20,1.66):
            p.rod((x,y,.11),(x,y,.24),.029,m.steel)
            p.rod((x-.036,y,.105),(x+.036,y,.105),.095,m.black,16)
    for y in (2.12,3.52):
        for x in (2.43,3.05):
            p.slab(x,y,.945,.044,.044,1.89,m.ash)
        for z in (.21,1.04):
            p.slab(2.74,y,z,.67,.056,.075,m.red)
    for z in (.21,1.04):
        for x in (2.50,2.98):
            p.slab(x,2.82,z,.061,1.45,.07,m.steel)
        for i in range(4):
            y = 2.34+.316*i
            p.turn((2.74,y,z+.28),(0,1,0),
                   [(-.14,.20),(-.143,.286),(-.12,.327),(-.094,.334),
                    (.094,.334),(.12,.327),(.143,.286),(.14,.20),(-.14,.20)],
                   m.black,28,caps=False)
    p.turn((3.47,.05,.04),(0,0,1),[(0,.108),(.021,.116),(.49,.116),(.535,.096),(.55,.046)],
           m.red,18)
    p.slab(3.47,.05,.625,.234,.04,.05,m.black)
    p.hose([(3.52,.05,.591),(3.62,.05,.56),(3.637,.05,.4),(3.616,.05,.198)],.012,m.black)
    # Cable reels and open roof trusses are visible from the pit apron.
    for x in (-2.53,2.53):
        p.slab(x,5.91,3.94,.082,11.64,.19,m.steel)
        p.rod((x,1.31,3.6),(x,1.31,3.91),.023,m.steel)
        p.rod((x,1.23,3.54),(x,1.39,3.54),.185,m.red,18)
        p.rod((x-.11,1.33,3.47),(x-.11,1.33,2.25),.011,m.black)
        p.rod((x-.11,1.33,2.25),(x-.11,1.33,2.10),.027,m.ash)
    for y in (2.76,6.6,10.24):
        for z in (3.53,3.96):
            p.rod((-3.75,y,z),(3.75,y,z),.033,m.steel)
        for i in range(14):
            p.rod(((i-7)*.53,y,3.53+.43*(i%2)),((i-6)*.53,y,3.96-.43*(i%2)),.017,m.ash,6)
        p.slab(0.,y,3.48,4.87,.14,.048,m.lamp)


def gallery(p,m,accent):
    # Storey slab, exterior frame, recessed glass and a continuous spectator rail.
    p.slab(0.,5.74,4.10,7.994,12.5,.20,m.cast)
    p.slab(0.,6.38,5.67,7.92,11.14,2.96,m.white)
    p.slab(0.,.71,5.79,7.96,.25,2.55,m.dark)
    for i in range(8):
        x = -3.50+i
        p.slab(x,.563,5.73,.968,.035,2.25,m.blue)
        p.slab(x-.474,.51,5.84,.045,.15,2.56,m.ash)
        p.slab(x,.49,6.58,.99,.14,.052,m.steel)
        # Recessed horizontal sun shades above each window.
        for j in range(3):
            p.slab(x,.28,6.68+j*.108,.993,.48,.026,m.ash)
        p.slab(x,.02,6.78,.036,.12,.33,m.steel)
    p.slab(0.,.45,4.51,7.99,.24,.082,m.ash)
    p.slab(0.,-.47,4.29,7.995,.125,.23,m.dark)
    for i in range(6):
        p.slab(-3.34+1.336*i,-.41,4.78,.043,.045,1.12,m.steel)
    for i in range(5):
        p.rod((-4.,-.412,4.46+i*.20),(4.,-.412,4.46+i*.20),.026 if i==4 else .012,m.ash,8)
    p.slab(0.,5.66,7.19,7.999,12.655,.22,m.steel)
    p.slab(0.,-.628,7.37,7.998,.132,.49,m.white)
    p.slab(0.,-.69,7.60,7.999,.088,.068,m.ash)
    p.slab(0.,-.69,7.165,7.996,.088,.069,accent)
    for i in range(8):
        p.face(-3.5+i,-.696,7.38,.013,.353,m.ash)
    # Galvanised fascia returns, rainwater goods and rooftop condenser.
    for side in (-1,1):
        x = 3.80*side
        # End elevations share a recessed cladding seam at the module joint.
        for i in range(14):
            y = .94+.814*i
            p.slab(3.976*side,y,5.67,.032,.031,2.94,m.ash)
        p.slab(3.971*side,6.38,4.52,.053,11.14,.097,accent)
        for z in (.29,1.05,2.62,3.78):
            p.slab(3.996*side,6.,z,.004,11.99,.016,m.stain)
        for i in range(5):
            p.slab(3.996*side,1.2+2.4*i,2.,.004,.012,3.97,m.stain)
        p.hose([(x,11.93,7.23),(x,11.93,.43),(x,11.80,.21),(x,11.7,.16)],.062,m.ash)
        for z in (1.,3.,5.,7.):
            p.slab(x,11.90,z,.176,.141,.058,m.steel)
    p.box((1.76,7.98,7.643),(2.23,1.52,.651),m.ash,.018,axis=2)
    for i in (-1,1):
        x = 1.76+.55*i
        p.rod((x,7.98,7.959),(x,7.98,7.991),.486,m.dark,32)
        p.rod((x,7.98,7.981),(x,7.98,8.007),.091,m.steel,12)
        for j in range(8):
            angle = tau*j/8
            p.rod((x,7.98,8.),(x+.47*cos(angle),7.98+.47*sin(angle),8.),.011,m.ash,6)
    for j in range(9):
        p.slab(1.76,7.20,7.423+.055*j,2.11,.11,.029,m.steel)


def garage(m, opened):
    p = Station('GarageOpen' if opened else 'GarageClosed')
    accent = m.aqua if opened else m.red
    for side in (-1,1):
        x = 3.75*side
        p.slab(x,6.,1.93,.49,11.99,4.16,m.cast)
        p.slab(x,.061,1.87,.408,.19,3.83,m.white)
        p.slab(x,-.018,.42,.421,.084,.90,m.steel)
        p.slab(x,-.033,1.,.419,.061,.257,accent)
        p.slab(x,-.043,2.78,.175,.094,.395,m.dark)
        p.slab(x,-.101,2.77,.111,.038,.327,m.lamp)
        p.slab(side*3.415,.093,1.8,.21,.23,3.60,m.steel)
        p.slab(side*3.328,.198,1.81,.056,.24,3.62,m.black)
        p.slab(side*3.437,-.023,1.76,.04,.043,3.47,m.ash)
        for i in range(5):
            p.rod((side*3.444,-.056,.28+i*.735),(side*3.444,-.024,.28+i*.735),.019,m.dark,6)
    p.slab(0.,6.01,-.083,7.99,11.96,.17,m.stain)
    p.slab(0.,11.945,2.,7.13,.098,4.,m.cast)
    p.slab(0.,.028,3.74,7.975,.48,.54,m.dark)
    p.slab(0.,-.218,3.934,7.983,.04,.11,accent)
    p.sign('TRACKLAB',.0,-.224,3.69,2.04,.253,m.white)
    for side in (-1,1):
        for i in range(4):
            p.face(side*(2.92+i*.19),-.225,3.69,.097,.241,accent,.086)
    p.slab(0.,.17,3.625,6.62,.63,.367,m.ash)
    for i in range(3 if opened else 29):
        z = 3.42-i*.12
        p.slab(0.,.175,z,6.65,.085,.12,m.blue if i in (12,13,14) else m.ash)
        p.slab(0.,.121,z-.045,6.61,.045,.021,m.steel)
    p.slab(0.,.153,3.12 if opened else .035,6.626,.147,.076,m.black)
    if opened:
        workshop(p,m)
    else:
        for i in range(-4,5):
            p.slab(i*.718,.119,1.86,.049,.043,.352,m.dark)
        for x in (-2.42,2.42):
            p.box((x,.056,.31),(.311,.056,.076),m.black,.016,axis=1)
            p.rod((x-.12,.022,.31),(x+.12,.022,.31),.019,m.ash,8)
    gallery(p,m,accent)
    return p


def build(scene):
    palette = Palette()
    return [fn(palette,variant).link(scene) for fn in (garage,wall) for variant in (True,False)]

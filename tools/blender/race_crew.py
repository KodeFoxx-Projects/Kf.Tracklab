"""Wet-weather service worker. Metres, facing +X with an upright neutral rig.

Measurements, joint lengths, wheel-gun grips and panel layout follow TrackLab's
PitCrew/crew.py. Each named part keeps a local pivot for the player's two-link
solver. No Blender action, skinning, or authoring dependencies in the player.
"""
from math import cos, exp, pi, sin, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector


_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish, steps = (_parts[k] for k in ('Part', 'finish', 'steps'))


class Uniform:
    def __init__(self):
        self.red = finish('Crew waxed shell', (.54,.021,.027), .035,.43,.22)
        self.dark = finish('Crew reinforcement', (.012,.018,.032), .055,.57,.13)
        self.gold = finish('Crew piping', (.975,.418,.016), .16,.32,.27)
        self.white = finish('Crew reflective tape', (.79,.823,.859), .19,.35,.27)
        self.alloy = finish('Crew machine finish', (.447,.506,.54), .86,.29,.12)
        self.visor = finish('Crew iridium', (.026,.106,.157), .87,.103,.75)
        self.shell = finish('Crew helmet lacquer', (.624,.028,.012), .35,.187,.81)
        self.towel = finish('Crew wash mitt', (.028,.354,.479), 0,.74,.07)


def _section(profile, z):
    """Interpolate fitted widths, depths and centre offsets at a given height."""
    for a,b in zip(profile,profile[1:]):
        if z <= b[0]:
            t = max(0,(z-a[0])/(b[0]-a[0]))
            return tuple(x+t*(y-x) for x,y in zip(a[1:],b[1:]))
    return profile[-1][1:]


def _fabric(p, profile, finish_at, *, bands=24, folds=0, power=.94):
    # Section rows carry height, radius across, radius fore/aft, forward offset.
    # Continuous bias folds keep the elbows, waist and cuffs soft under light.
    def rounded(v):
        return abs(v)**power * (-1 if v<0 else 1)

    def at(z, a, extra=0):
        w,d,x = _section(profile,z)
        fold = folds*(.59*sin(z*147+2.7*sin(a+.7)+1.4*cos(z*31))
                      +.25*cos(3*a+z*98)+.16*sin(8*a+z*31))
        return (x+rounded(cos(a))*(d+fold+extra), rounded(sin(a))*(w+fold+extra), z)

    levels = [profile[0][0]]
    for lower,upper in zip(profile,profile[1:]):
        count = max(1,round((upper[0]-lower[0])/.013)) if folds else 1
        levels.extend(lower[0]+(upper[0]-lower[0])*(i+1)/count for i in range(count))
    for z in levels:
        ring = list(range(len(p.points),len(p.points)+bands))
        p.points.extend(at(z,tau*i/bands) for i in range(bands))
        if z == levels[0]:
            p._face(tuple(reversed(ring)),finish_at(z,0),False)
        else:
            for i in range(bands):
                j = (i+1)%bands
                p._face((prev[i],prev[j],ring[j],ring[i]),finish_at(z,tau*(i+.5)/bands))
        prev = ring
    p._face(ring,finish_at(z,0),False)
    return at


def _pelvis(p,m):
    _fabric(p,[(-.077,.078,.050,.009),(-.058,.126,.081,.006),
               (-.037,.157,.102,.004),(.015,.174,.116,0),
               (.064,.167,.119,0),(.103,.15,.105,0)],lambda *_:m.dark)


def _patch(p,m,at,a,z,width,height):
    """Keep woven patches in contact with the curved suit, including creases."""
    p.loft([[at(z+(v-.5)*height,a+(u-.5)*width,.003) for u in steps(16)]
            for v in steps(8)],m.dark,caps=False,closed=False)


def _jacket(p,m):
    def trim(z,a):
        if z>.443:
            return m.white
        if z>.428:
            return m.gold
        return m.dark if abs(sin(a))>.894 else m.red
    at = _fabric(p,[(.008,.166,.126,0),(.056,.17,.126,0),(.106,.157,.115,0),
                    (.127,.164,.119,0),(.146,.159,.114,0),(.164,.161,.117,0),
                    (.204,.154,.108,0),(.262,.161,.115,.002),(.311,.17,.124,.004),
                    (.34,.181,.134,.007),(.386,.197,.142,.009),(.416,.205,.141,.008),
                    (.436,.210,.136,.004),(.471,.216,.127,0),(.499,.208,.116,0),
                    (.521,.174,.106,0),(.542,.114,.092,0),(.551,.091,.084,0)],
                 trim,bands=40,folds=.0036,power=.91)
    _fabric(p,[(.049,.174,.134,0),(.062,.179,.137,0),(.104,.168,.126,0),
               (.113,.165,.124,0)],lambda *_:m.dark,power=.82)
    _fabric(p,[(.504,.106,.092,0),(.535,.11,.099,0),(.545,.105,.1,0),
               (.551,.094,.092,0),(.614,.087,.09,0)],lambda z,_:m.gold if .535<z<.55 else m.dark)
    p.box((.13,0,.082),(.018,.075,.033),m.white,.006)
    p.box((.14,0,.082),(.009,.051,.021),m.dark,.003)
    # Waterproof centre zip, tape edges and shoulder piping.
    for a in (-1.145,1.145,-.057,.057,-2.16,2.16):
        p.hose([at(.117+t*.396,a,.001) for t in steps(39)],
               .0021,m.dark if abs(a)<.1 else m.gold,6)
    for i in range(31):
        z=.118+i*.012
        p.rod(at(z,-.049,.003),at(z,.049,.003),.0014,m.dark,5)
    p.box(at(.463,0,.008),(.008,.015,.029),m.dark,.003)
    for s in (-1,1):
        p.hose([at(.165+.101*t,s*(.415+.312*t),.002) for t in steps(10)],.004,m.dark,7)
        p.hose([at(.167+.101*t,s*(.448+.312*t),.004) for t in steps(10)],.0014,m.white,5)
        _patch(p,m,at,s*.43,.39,.514,.041)
        p.text('TL' if s<0 else 'PIT',m.white,lambda u,v:at(.39+.022*v,s*.43+.361*u,.006))
        p.rod((.086,s*.175,.484),(.079,s*.088,.535),.011,m.red,10)
        # Quick release belt loops.
        p.box((.092,s*.142,.082),(.026,.019,.068),m.red,.007)
    _patch(p,m,at,pi,.371,1.37,.079)
    p.text('TRACKLAB',m.white,lambda u,v:at(.38+.035*v,pi+1.113*u,.007))
    p.text('SERVICE',m.gold,lambda u,v:at(.348+.013*v,pi+.625*u,.006))
    # Belt radio, speaker grille, antenna and the earpiece lead.
    p.box((-.108,-.112,.105),(.072,.059,.131),m.dark,.009)
    p.rod((-.12,-.125,.144),(-.161,-.138,.231),.005,m.dark,8)
    for k in range(4):
        p.rod((-.145,-.13,.098+.011*k),(-.145,-.094,.098+.011*k),.002,m.white,6)
    p.hose([(-.12,-.099,.159),(-.128,-.086,.242),(-.137,-.124,.341),
            (-.13,-.144,.423),(-.089,-.148,.496),(-.035,-.106,.546)],.004,m.dark)


def _helmet(p,m):
    _fabric(p,[(.001,.088,.097,.009),(.008,.118,.141,.016),(.025,.128,.159,.02),
               (.048,.132,.163,.02),(.072,.137,.157,.016),(.105,.138,.152,.012),
               (.144,.138,.154,.012),(.17,.137,.157,.016),(.191,.135,.157,.011),
               (.209,.131,.148,.005),(.229,.12,.136,0),(.246,.102,.115,-.004),
               (.259,.083,.09,-.006),(.269,.057,.061,-.008),(.275,.032,.034,-.008),
               (.277,.009,.009,-.008)],
            lambda z,a: m.dark if z<=.008 or .104<z<.169 else
            m.gold if z<=.025 or .18<abs(sin(a))<.32 else
            m.white if .17<=z<.21 else m.shell,bands=52)
    # Smoked curved shield in a raised rubber surround. A shallow crest clears
    # the chin guard so that the reflected strip stays continuous in profile.
    def shield(a,t,r=0):
        x=.014+(.163+.013*sin(pi*t)+r)*cos(a)
        y=(.144+.003*sin(pi*t)+r)*sin(a)
        z=.07+.023*sin(a)**2+t*(.112-.033*sin(a)**2)
        return x,y,z
    p.loft([[shield((u-.5)*2.995,t) for u in steps(46)] for t in steps(12)],
           m.visor,caps=False,closed=False)
    for t in (0,1):
        p.hose([shield((u-.5)*2.995,t,.001) for u in steps(36)],.005,m.dark,8)
    p.text('TRACKLAB',m.dark,lambda u,v:(.013+.161*cos(.82*u),.14*sin(.82*u),.195+.015*v))
    p.box((.183,0,.048),(.016,.09,.028),m.dark,.006,radius=.009)
    for i in range(-3,4):
        p.rod((.192,.01*i,.04),(.192,.01*i,.055),.0017,m.alloy,6)
    for s in (-1,1):
        pivot=(.013,s*.133,.132)
        axis=(0,s,0)
        p.turn(pivot,axis,[(0,.046),(.012,.046),(.019,.039)],m.dark,28)
        p.turn(pivot,axis,[(.018,.034),(.021,.031)],m.white,28)
        p.turn(pivot,axis,[(.021,.02),(.024,.017)],m.alloy,20)
        p.turn(pivot,axis,[(.024,.008),(.026,.007)],m.dark,6)
        p.hose([(-.004,s*.141,.095),(-.028,s*.135,.065),(-.065,s*.114,.028),
                (-.073,s*.092,.015)],.006,m.dark)
        p.hose([(.06,s*.044,.254),(.022,s*.051,.266),(-.037,s*.047,.262)],
               .008,m.dark,10)
        p.hose([shield(s*1.024,.31,.004),shield(s*1.019,.6,.004)],.003,m.white,6)
    p.box((-.146,0,.154),(.012,.104,.032),m.dark,.005)
    p.text('PIT',m.white,lambda u,v:(-.153,-.066*u,.154+.019*v))


def _arm(p,m,s):
    at = _fabric(p,[(-.375,.027,.027,0),(-.356,.054,.054,0),(-.326,.064,.066,0),
                    (-.295,.066,.07,0),(-.278,.062,.066,0),(-.261,.069,.073,0),
                    (-.231,.067,.071,0),(-.192,.076,.076,0),(-.158,.074,.078,0),
                    (-.128,.078,.081,0),(-.105,.079,.081,0),(-.063,.084,.088,0),
                    (-.018,.089,.092,0),(.022,.085,.084,0),(.047,.071,.072,0),
                    (.063,.052,.054,0),(.075,.025,.031,0)],
                 lambda z,_:m.dark if z<-.285 else m.red if z<-.123 else
                 m.gold if z<-.102 else m.white,folds=.0031)
    p.hose([at(-.285+.165*t,s*1.76,.001) for t in steps(16)],.002,m.dark,6)
    # Rubberised sleeve patch and reflective chevrons.
    _patch(p,m,at,s*pi/2,-.043,1.13,.079)
    p.text('TL',m.white,lambda u,v:at(-.042+.034*v,s*pi/2+.726*u,.007))
    for z in (-.182,-.203):
        p.hose([at(z+.028*abs(u-.5),s*(1.07+u),.003) for u in steps(8)],.004,m.white,6)


def _forearm(p,m,s):
    at = _fabric(p,[(-.339,.042,.044,0),(-.304,.048,.048,0),(-.267,.055,.054,0),
                    (-.242,.062,.061,0),(-.224,.063,.062,0),(-.206,.057,.058,0),
                    (-.178,.063,.064,0),(-.153,.063,.064,0),(-.136,.069,.069,0),
                    (-.098,.074,.074,0),(-.065,.07,.07,0),(-.046,.072,.072,0),
                    (-.009,.068,.068,0),(.036,.054,.055,0),(.058,.024,.027,0)],
                 lambda z,_:m.dark if z<-.231 or z>-.063 else
                 m.gold if z<-.22 else m.red,folds=.0026)
    p.hose([at(-.218+.153*t,s*1.56,.002) for t in steps(14)],.002,m.dark,6)
    for z in (-.252,-.264):
        p.hose([at(z,-pi+tau*t,.002) for t in steps(20)],.002,m.gold,6)
    p.box((0,s*.052,-.288),(.056,.013,.024),m.dark,.004,axis=1)
    p.text('PIT',m.gold,lambda u,v:(-s*.041*u,s*.061,-.288+.015*v))


def _hand(p,m,s):
    # Grip centre is the hand's pivot. Four tapered knuckles curl around the
    # handle, with a separate thumb closing the opposite side.
    _fabric(p,[(-.022,.023,.037,-.004),(.002,.037,.049,-.004),
               (.029,.041,.051,-.002),(.059,.038,.042,0),(.091,.036,.038,0)],
            lambda *_:m.dark,bands=18,power=.78)
    for i in range(4):
        x=.032-i*.022
        bend=.034-.005*abs(i-1)
        p.hose([(x,s*.031,.017),(x,s*.033,-.006),(x,s*.023,-bend),
                (x,s*.001,-bend-.009),(x,-s*.024,-bend+.002),(x,-s*.03,-.011)],
               .0118-.0005*i,m.dark,10)
        p.hose([(x,s*.038,.026),(x,s*.042,.005),(x,s*.037,-.013)],
               .0055,m.gold,7)
        p.rod((x,s*.038,.024),(x*.82,s*.038,.047),.003,m.white,6)
    p.hose([(.026,-s*.018,.047),(.041,-s*.031,.025),(.045,-s*.039,.004),
            (.031,-s*.044,-.016),(.008,-s*.041,-.021)],.016,m.dark,12)
    p.rod((.057,-s*.035,.015),(.049,-s*.044,-.011),.005,m.gold)
    p.box((0,s*.04,.052),(.043,.008,.019),m.white,.003,axis=1)


def _thigh(p,m,s):
    at = _fabric(p,[(-.481,.054,.058,0),(-.458,.071,.076,0),(-.418,.077,.081,0),
                    (-.397,.081,.088,0),(-.369,.084,.093,0),(-.349,.081,.089,0),
                    (-.302,.086,.099,0),(-.272,.093,.106,0),(-.24,.088,.103,0),
                    (-.182,.094,.108,0),(-.131,.094,.107,0),(-.069,.091,.103,0),
                    (-.008,.083,.093,0),(.032,.068,.072,0),(.056,.043,.047,0)],
                 lambda z,a:m.dark if z<-.391 or abs(sin(a))>.87 else m.red,folds=.0039)
    p.hose([at(-.387+.375*t,s*.993,.002) for t in steps(32)],.0028,m.gold,7)
    p.box((.013,s*.089,-.197),(.133,.041,.139),m.dark,.014,axis=1,radius=.019)
    p.box((.013,s*.104,-.158),(.13,.018,.042),m.red,.007,axis=1,radius=.013)
    p.rod((-.041,s*.113,-.171),(.069,s*.113,-.171),.004,m.gold,7)
    for x in (-.044,.07):
        p.rod((x,s*.106,-.151),(x,s*.114,-.151),.005,m.dark,8)
    # Rounded pivot under the kneepad prevents daylight at full flexion.
    _fabric(p,[(-.452+.089*sin((t-.5)*2.87),.082*cos((t-.5)*2.87),
                .094*cos((t-.5)*2.87),0) for t in steps(11)],lambda *_:m.dark,bands=20)


def _shin(p,m,s):
    at = _fabric(p,[(-.419,.048,.05,0),(-.381,.053,.054,0),(-.353,.061,.064,0),
                    (-.336,.057,.061,0),(-.321,.061,.063,0),(-.301,.059,.066,-.006),
                    (-.28,.062,.069,-.008),(-.256,.063,.071,-.01),(-.23,.066,.076,-.011),
                    (-.178,.076,.082,-.014),(-.141,.082,.085,-.014),(-.092,.08,.084,-.007),
                    (-.048,.077,.078,0),(-.004,.074,.074,0),(.031,.055,.054,0)],
                 lambda z,_:m.dark if z>-.111 else m.gold if -.286<z<-.268 else
                 m.white if -.263<z<-.23 else m.red,folds=.003)
    p.hose([at(-.295+.174*t,s*1.4,.001) for t in steps(17)],.002,m.dark,6)
    # Convex articulated knee shell, wrapped around the leg instead of a box.
    def pad(u,v,r=0):
        a = (u-.5)*2.21
        b = (v-.5)*2.01
        return (.026+(.072+r)*cos(a)*cos(b),.085*sin(a)*cos(b*.49),-.026+.11*sin(b))
    p.loft([[pad(u,v) for u in steps(15)] for v in steps(12)],m.dark,caps=False,closed=False)
    for v in (.25,.377,.50,.623,.75):
        p.hose([pad(.18+.64*t,v,.001) for t in steps(11)],.0026,m.gold if v==.50 else m.dark,7)


def _boot(p,m,s):
    _fabric(p,[(-.101,.061,.131,.062),(-.094,.064,.136,.063),(-.084,.065,.139,.063),
               (-.075,.064,.138,.063),(-.069,.063,.136,.063),(-.051,.063,.135,.063),
               (-.041,.061,.131,.061),(-.03,.06,.117,.048),(-.018,.059,.098,.032),
               (.002,.057,.086,.019),(.035,.056,.075,.009),(.049,.057,.073,.006),
               (.069,.06,.071,0),(.084,.062,.071,0),(.123,.063,.071,0),(.134,.058,.068,0)],
            lambda z,_:m.gold if -.084<z<-.069 else m.red if .033<z<.087 else m.dark,
            bands=28,power=.68)
    for a in (-1,1):
        p.hose([(-.033,a*.059,.038),(.014,a*.061,-.006),(.085,a*.061,-.052),
                (.134,a*.056,-.052)],.005,m.white,7)
    for j in range(5):
        x=.079+j*.015
        z=.037-j*.015
        for a in (-1,1):
            p.hose([(x,a*.031,z-.009),(x+.017,0,z-.003),(x+.015,-a*.026,z-.016)],
                   .0037,m.white,6)
    p.box((.068,0,.079),(.015,.081,.021),m.dark,.005)
    for i in range(7):
        p.box((-.044+.035*i,0,-.101),(.019,.087,.008),m.dark,.003)
    p.rod((-.056,s*.034,.089),(-.071,s*.034,.132),.007,m.gold,8)


def _gun(p,m):
    # Pneumatic impact wrench. Front socket plane is X=0. Grip locations
    # match the service reach pose with the operator's right hand on trigger.
    def lathe(profile,mat,n=32,**kwargs):
        p.turn((0,0,0),(1,0,0),profile,mat,n,**kwargs)
    lathe([(-.268,.038),(-.261,.055),(-.225,.063),(-.108,.066),
           (-.092,.061),(-.076,.046)],m.red)
    lathe([(-.241,.062),(-.234,.068),(-.204,.068),(-.197,.064)],m.dark)
    lathe([(-.141,.067),(-.121,.069),(-.101,.067),(-.091,.066)],m.alloy)
    lathe([(-.096,.066),(-.081,.067),(-.071,.052)],m.dark)
    lathe([(-.077,.036),(-.065,.033),(-.031,.033)],m.alloy)
    lathe([(-.049,.039),(-.037,.041)],m.gold)
    lathe([(-.037,.041),(-.003,.041),(0,.039),(0,.034),(-.022,.032)],m.dark,caps=False)
    lathe([(-.021,.031),(-.004,.032),(-.003,.026),(-.028,.026)],m.alloy,6,caps=False,smooth=False)
    for j in range(12):
        y,z=.067*cos(tau*j/12),.067*sin(tau*j/12)
        p.rod((-.233,y,z),(-.206,y,z),.003,m.alloy,7)
        p.rod((-.135,y,z),(-.105,y,z),.004,m.dark,7)
    p.hose([(-.19,0,-.045),(-.201,0,-.082),(-.216,0,-.157)],.025,m.dark,14)
    p.hose([(-.1,-.04,.012),(-.10,-.08,-.045),(-.10,-.104,-.079)],.019,m.dark,14)
    p.rod((-.1,-.097,-.069),(-.10,-.107,-.085),.022,m.gold,12)
    p.box((-.165,0,-.078),(.032,.025,.034),m.gold,.007)
    p.rod((-.214,0,-.149),(-.218,0,-.171),.033,m.gold,16)
    p.rod((-.218,0,-.17),(-.218,0,-.196),.012,m.alloy,10)
    p.turn((-.267,0,0),(-1,0,0),[(0,.043),(.006,.041)],m.alloy)
    p.turn((-.274,0,0),(-1,0,0),[(0,.019),(.006,.017)],m.dark,8)


def _rag(p,m):
    # Textured folded cloth around a firm palm pad. The cleaning face
    # touches the surface at X=0, avoiding a hovering glove in close views.
    p.box((-.024,0,0),(.04,.152,.108),m.towel,.015,radius=.027,n=5)
    def cloth(u,v):
        x=-.003+.0017*cos(38*u+2*sin(6*v))+.0012*sin(25*v+3*cos(5*u))
        y=.178*(u-.5)+.003*cos(13*v)
        z=.141*(v-.5)+.002*sin(17*u)
        if v<.19:
            x-=.036*(1-v/.19)**2
            z-=.023*(1-v/.19)
        return x,y,z
    p.loft([[cloth(u,v) for u in steps(29)] for v in steps(20)],m.towel,
           closed=False,caps=False)
    for u in (0,1):
        p.hose([cloth(u,v) for v in steps(20)],.002,m.white,6)
        p.hose([cloth(v,u) for v in steps(29)],.002,m.white,6)


def build(scene):
    """Return world-space pivots, with the gun and cloth parked off the rig."""
    m = Uniform()
    pivots = {}
    def make(name,pos,fn,*args):
        p = Part(name,name)
        fn(p,m,*args)
        p.points = [Vector(q)+Vector(pos) for q in p.points]
        p.link(scene)
        pivots[name] = pos

    make('Pelvis',(0,0,.990),_pelvis)
    make('Chest',(0,0,.990),_jacket)
    make('Head',(.026,0,1.552),_helmet)
    for key,s in (('L',-1),('R',1)):
        for label,z,fn in (('Arm',1.462,_arm),('Forearm',1.136,_forearm),('Hand',.746,_hand)):
            make(label+key,(0,s*.207,z),fn,s)
        for label,z,fn in (('Thigh',.990,_thigh),('Shin',.538,_shin),('Boot',.105,_boot)):
            make(label+key,(0,s*.112,z),fn,s)
    make('Gun',(.58,0,.24),_gun)
    make('Rag',(.58,0,.52),_rag)
    return {'pivots':pivots}

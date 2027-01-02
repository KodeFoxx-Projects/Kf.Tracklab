"""TrackLab off-road variants on the Ridgeback running gear. SI, +X nose.

The long wagon, blower special, marine body, rescue rig, desert buggy,
armoured truck, winged pickup, forestry rack and turbine exhibition chassis
use their original authoring stations. All are independent export assemblies.
"""
from math import cos, sin, sqrt, tau, pi
from pathlib import Path
from runpy import run_path


_here=Path(__file__).parent
_ridge=run_path(str(_here/'race_ridgeback.py'))
_parts=_ridge['_parts']
Part,Finishes,steps=(_parts[k] for k in ('Part','Finishes','steps'))
_geo=run_path(str(_here/'race_vela.py'))
loft,foil=(_geo[k] for k in ('_loft','_foil'))
_kits={row[0]:row[1:] for row in run_path(str(_here/'Trucks/offroad.py'))['KITS']}


# Paint, accent and the permanent exhibition number.
_liveries={
    'Nightjar':((.049,.021,.111),(.438,.086,.719),'31'),
    'Breakwater':((.017,.196,.413),(.155,.879,.799),'88'),
    'Firewatch':((.811,.036,.009),(.968,.741,.064),'12'),
    'Copperhead':((.526,.117,.038),(.913,.476,.152),'06'),
    'Icebreaker':((.783,.863,.918),(.008,.231,.518),'91'),
    'Sandcat':((.672,.47,.242),(.333,.135,.026),'63'),
    'Thunderhead':((.115,.154,.241),(.98,.532,.006),'74'),
    'Sawtooth':((.015,.187,.063),(.958,.286,.018),'53'),
    'WildComet':((.444,.016,.144),(.12,.619,.976),'09')
}


def _sides(scene,m,name,number,drop,lift):
    p=Part(name+' | Tub, rocker rails and tailgate')
    p.box((0,0,1.959),(1.593,2.218,.989),m.paint,.072,axis=1,radius=.112,n=5)
    if scene.get('race_seated',False):
        _ridge['_seat'](p,m)
    for s in (-1,1):
        for f in (-1,1):
            tag='L' if s<0 else 'R'
            q=Part(name+(' front ' if f>0 else ' bed ')+tag,'Corner'+tag if f>0 else 'Body')
            rows=[]
            for t in steps(76):
                x=.703+2.057*t
                fraction=min(1,abs((x-1.9)/1.15))
                arch=sqrt(max(0,1-fraction**3.8))
                z0=1.469+.761*arch
                z1=2.479+(lift if f<0 else -drop)*t**1.45
                z1=max(z1,z0+.118)
                w=1.099+.042*min(1,t*8)+.065*arch-.081*t**12
                inside=.52 if f>0 else .886
                roll=min(.102,.47*(z1-z0))
                row=[(inside,z1-.004),(.931,z1+.009),(w-.136,z1+.005),
                     (w-.073,z1-.006),(w-.03,z1-.023),(w-.008,z1-roll*.578),
                     (w,z1-roll),(w,z0+.052),(w-.014,z0+.022),
                     (w-.032,z0+.006),(w-.069,z0),(w-.081,z0+.019),
                     (w-.059,z1-roll-.026),(inside,z1-.077)]
                rows.append([(x*f,y*s,z) for y,z in row])
            q.loft(rows,m.paint,flip=f*s>0)
            q.hose([r[8] for r in rows],.019,m.ink,8)
            q.hose([r[5] for r in rows],.015,m.accent,8)
            for i in range(6,76,8):
                x,y,z=rows[i][7]
                q.rod((x,y,z),(x,y+.011*s,z),.012,m.alloy,6)
            if f<0:
                q.hose([(-.797-1.892*t,.949*s,2.489+lift*t**1.45)
                        for t in steps(22)],.023,m.black)
            q.link(scene)
        for x in (-.641,.642):
            p.rod((x,s*1.11,1.571),(x,s*1.11,2.376),.008,m.ink)
        p.box((-.486,s*1.118,2.313),(.18,.034,.054),m.black,.014)
        p.box((-.122,s*1.114,2.043),(.982,.033,.356),m.ink,.012,axis=1,radius=.056)
        label='WILD COMET' if name=='WildComet' else name.upper()
        p.text(label,m.white,lambda u,v:(-.122-s*.879*u,s*1.137,2.07+.146*v))
        p.text('TRACKLAB',m.accent,lambda u,v:(-.122-s*.493*u,s*1.137,1.926+.061*v))
        p.box((.505,s*1.119,2.043),(.252,.024,.346),m.white,.009,axis=1,radius=.056)
        p.text(number,m.black,lambda u,v:(.505-s*.202*u,s*1.137,2.043+.209*v))
        p.hose([(-.811,s*1.108,1.677),(-.651,s*1.127,1.558),(.671,s*1.127,1.558),
                (.803,s*1.108,1.677)],.031,m.black,12)
        for i in range(2):
            p.rod((-.594,s*1.115,1.693+.058*i),(.591,s*1.115,1.693+.058*i),
                  .019,m.accent if i else m.black)
        p.rod((-.613,s*1.132,1.51),(.613,s*1.132,1.51),.045,m.alloy,12)
    p.box((-1.749,0,2.261),(2.043,1.91,.123),m.black,.042)
    for j in range(-8,9):
        p.box((-1.721,.093*j,2.326),(1.947,.043,.027),m.ink,.009,n=1)
    p.box((-2.695,0,2.196+lift*.5),(.164,2.122,.567+lift),m.paint,.043)
    p.box((-2.771,0,2.138),(.039,1.363,.257),m.black,.014)
    p.text(label,m.white,lambda u,v:(-2.797,-1.192*u,2.142+.152*v))
    p.box((-2.746,0,1.89),(.18,2.131,.134),m.ink,.043)
    for s in (-1,1):
        p.box((-2.771,s*.875,2.153),(.089,.207,.341),m.black,.02,radius=.057)
        p.hose([(-2.684,s*.744,1.931),(-2.715,s*.721,1.633),(-2.716,s*.661,1.593),
                (-2.699,s*.481,1.593),(-2.683,s*.449,1.898)],.031,m.alloy)
    _ridge['_gate'](p,m,name,2.4795+lift)
    p.link(scene)


def _nose(scene,m,name,drop):
    p=Part(name+' | Shaped bonnet and intake')
    def land(t,u,h=0):
        return .723+2.04*t,.704*u,2.493-drop*t**1.45-.01*u*u+h
    p.loft([[land(t,2*u-1) for u in steps(18)] for t in steps(32)],
           m.paint,closed=False,caps=False,flip=True)
    if drop <= .14:
        # A folded return bridges the tall bonnet to the common bumper carrier.
        rows=[]
        for dx,t in ((0,0),(.009,.045),(.015,.132),(.017,.244),
                     (.017,.857),(.012,.947),(-.019,1)):
            row=[]
            for u in steps(18):
                x,y,z=land(1,2*u-1)
                row.append((x+dx,y,z+(2.267-z)*t))
            rows.append(row)
        p.loft(rows,m.paint,closed=False,caps=False,flip=True)
        p.hose([(x+.002,y,z) for x,y,z in rows[3]],.007,m.ink,8)
        for s in (-1,1):
            height=2.479-drop-2.262
            p.box((2.695,s*.861,2.251+height*.5),(.122,.417,height),m.paint,.012)
    p.box((1.59,0,2.299-.71*drop),(1.849,1.342,.153),m.black,.051)
    p.box((2.655,0,2.093),(.221,1.596,.423),m.paint,.037,radius=.093,n=4)
    p.box((2.751,0,2.109),(.102,1.486,.379),m.black,.026,radius=.085,n=4)
    p.box((2.801,0,2.11),(.017,1.389,.309),m.ink,.007,radius=.081)
    if name in ('Copperhead','Sawtooth'):
        for i in range(-6,7):
            p.box((2.827,i*.099,2.114),(.05,.037,.294),m.alloy,.013)
    else:
        for i in range(-2,3):
            p.box((2.827,0,2.114+.057*i),(.046,1.352-.044*abs(i),.028),
                  m.accent if not i else m.alloy,.009)
    p.box((2.851,0,2.119),(.028,.366,.154),m.black,.012)
    p.text('TL',m.white,lambda u,v:(2.87,.211*u,2.119+.093*v))
    for s in (-1,1):
        for u,w,mat in ((.224,.273,m.ink),(.571,.064,m.accent)):
            rows=[[land(t,s*(u+.155*t+v*w),.005) for v in steps(3)] for t in steps(32)]
            p.loft(rows,mat,closed=False,caps=False,flip=s>0)
        p.rod((2.245,s*.471,2.094),(2.681,s*.947,2.061),.036,m.black,12)
        p.rod((2.517,s*.414,2.221),(2.637,s*.962,2.115),.026,m.alloy)
        p.hose([(2.577,s*.536,2.209),(2.634,s*.657,2.114),(2.655,s*.937,2.052)],.013,m.ink)
        key='LampL' if s<0 else 'LampR'
        a=Part(name+' lamp '+key,key)
        a.box((2.713,s*.956,2.12),(.152,.46,.319),m.black,.035,radius=.094,n=4)
        if name in ('Nightjar','Copperhead','Sawtooth'):
            for j in (-1,1):
                pos=(2.778,s*(.959+.104*j),2.139)
                a.turn(pos,(1,0,0),[(0,.102),(.026,.102),(.043,.089),(.043,.08)],m.rim,32)
                a.turn(pos,(1,0,0),[(.044,.076),(.049,.073),(.055,.058)],m.led,32,caps=False)
                a.turn(pos,(1,0,0),[(.041,.057),(.048,.052),(.056,.045)],m.black,28)
                a.turn(pos,(1,0,0),[(.054,.039),(.067,.029)],m.led,24)
            a.box((2.797,s*.946,2.012),(.021,.291,.033),m.amber,.007)
        else:
            for j in range(4):
                pos=(2.778,s*(.817+.086*j),2.109+.015*j)
                a.turn(pos,(1,0,0),[(0,.051),(.028,.053),(.044,.045)],m.alloy,22)
                a.turn(pos,(1,0,0),[(.044,.034),(.056,.027)],m.led,18)
            a.hose([(2.812,s*.787,2.191),(2.812,s*1.094,2.237),
                    (2.812,s*1.132,2.192),(2.812,s*1.132,2.069)],.016,m.led,8)
            a.rod((2.809,s*.823,2.019),(2.809,s*.997,2.051),.015,m.amber)
        if name=='Sawtooth':
            # The rock guard is bolted to the lamp pod and leaves with it.
            for j in range(4):
                y=s*(.807+.101*j)
                a.rod((2.855,y,2.002),(2.855,y,2.268),.014,m.black,8)
            for z in (2.016,2.263):
                a.hose([(2.716,s*.74,z),(2.853,s*.787,z),(2.853,s*1.127,z),
                        (2.735,s*1.176,z)],.024,m.black,10)
        a.link(scene)
    p.link(scene)
    q=Part(name+' | Lower guard','Lip')
    q.box((2.732,0,1.884),(.183,2.243,.151),m.black,.037,axis=2,radius=.087)
    q.box((2.811,0,1.894),(.034,1.898,.046),m.accent,.008)
    for s in (-1,1):
        q.hose([(2.731,s*.663,1.878),(2.736,s*.683,1.645),(2.742,s*.592,1.593),
                (2.74,s*.451,1.595),(2.736,s*.422,1.668),(2.719,s*.411,1.899)],.035,m.alloy,10)
        for u in (.307,.794,1.043):
            q.rod((2.819,s*u,1.863),(2.846,s*u,1.863),.015,m.rim,6)
    if name=='Icebreaker':
        for s in (-1,1):
            # Roll the plough's lower return forward of the leading shoulder
            # as the 1.68 m tyre reaches full bump with steering applied.
            q.loft([[(2.932-.111*t+dx,s*1.153*t,1.864-.07*t+dz)
                     for dx,dz in ((-.113,.134),(0,.109),(.027,.047),(.017,-.136),(-.098,-.103))]
                    for t in steps(12)],m.accent,flip=s<0)
            for k in range(1,6):
                q.rod((2.886-.018*k,s*.18*k,1.821-.011*k),
                      (2.973-.018*k,s*.18*k,1.821-.011*k),.019,m.rim,6)
    q.link(scene)


def _cab(scene,m,name,front,rear,h,cap):
    p=Part(name+' | Bowed glazing, roof crown and cockpit')
    x0=-front
    x1=-rear
    z0,z1=2.437,h-.104
    rows=[]
    for x,w,z in loft([(x0+.079,cap*.91,h-.069),(x0+.018,cap*.991,h-.021),
                        (x0-.098,cap*1.019,h-.001),((x0+x1)/2,cap*1.031,h+.013),
                        (x1+.139,cap*1.018,h),(x1,cap,h-.021),(x1-.086,cap*.935,h-.064)]):
        half=[(0,z),(.686*w,z-.007),(.887*w,z-.019),(.964*w,z-.034),
              (w,z-.054),(.989*w,h-.116),(.937*w,h-.137),(0,h-.139)]
        rows.append([(x,y,v) for y,v in half+[(-y,v) for y,v in reversed(half[1:-1])]])
    p.loft(rows,m.paint)
    def wind(u,t,d=0):
        return .943+(x0-.943)*t+.055*(1-u*u)+d,u*(.981+(cap-.981)*t),z0+(z1-z0)*t
    p.loft([[wind(2*u-1,t) for u in steps(26)] for t in steps(14)],
           m.glass,closed=False,caps=False)
    for t in (.043,.952):
        p.hose([wind(2*u-1,t) for u in steps(24)],.029,m.ink,10)
    p.loft([[wind(1.953*u-.977,t,.009) for u in steps(26)] for t in (.716,.941)],
           m.ink,closed=False,caps=False)
    p.text('TRACKLAB',m.white,lambda u,v:wind(1.238*u,.823+.109*v,.016))
    back=max(-.739,x1-.011)
    p.box((back,0,(z1+z0)/2),(.104,1.769,z1-z0+.056),m.black,.031)
    p.box((back-.056,0,(z1+z0)/2),(.024,1.429,z1-z0-.124),m.ink,.01,radius=.064)
    seated=scene.get('race_seated',False)
    if seated:
        p.box((.722,0,2.466),(.258,1.702,.064),m.black,.019)
    else:
        p.box((0,0,2.426),(1.524,1.746,.093),m.ink,.036)
        p.box((-.177,0,2.673),(.191,.511,.487),m.black,.071)
        # Trim the hidden dash return on steeply raked windscreens so it
        # cannot pierce the glazing or foul the pressure rail at mid stroke.
        dash = .8535
        if scene.get('race_split_wipers',False):
            dash = min(dash,wind(1,(2.619-z0)/(z1-z0))[0]-.008)
        p.box(((dash+.3705)/2,0,2.55),(dash-.3705,1.713,.138),m.black,.034)
    for s in (-1,1):
        p.rod(wind(s,0),wind(s,1),.064,m.paint,14)
        p.wipers().hose([wind((.856-.799*u)*s,.118+.046*u,.026) for u in steps(10)],.011,m.black)
        def side(t,u):
            return back+(wind(s,t)[0]-back)*u,wind(s,t)[1],z0+(z1-z0)*t
        p.loft([[side(t,u) for u in steps(12)] for t in steps(9)],
               m.glass,closed=False,caps=False,flip=s>0)
        p.rod(side(.049,0),side(.049,1),.026,m.black)
        p.rod(side(0,.026),side(1,.026),.089,m.paint,14)
        p.rod(side(0,.183),side(1,.183),.029,m.ink)
        p.rod(side(.191,.856),(.767,s*1.231,2.678),.026,m.black)
        p.box((.776,s*1.236,2.682),(.143,.243,.162),m.accent,.032,radius=.068,n=4)
        p.box((.703,s*1.236,2.682),(.02,.208,.136),m.rim,.008,radius=.041)
        if not seated:
            p.box((-.067,s*.104,2.676),(.049,.079,.411),m.accent,.017)
        p.rod((back+.065,s*.776,z0),(back+.077,-s*(cap-.071),z1-.041),.037,m.alloy)
        p.rod((back+.077,s*(cap-.071),z1-.041),(x0-.041,s*(cap-.096),z1-.041),.032,m.alloy)
        p.rod((x0-.041,s*(cap-.096),z1-.041),(.819,s*.797,2.434),.031,m.alloy)
    if not seated:
        p.rod((.523,0,2.521),(.226,0,2.686),.041,m.black)
        p.hose([(.226+.062*sin(tau*t),.181*cos(tau*t),2.686+.162*sin(tau*t))
                for t in steps(32)],.019,m.ink,10)
    p.link(scene)


def _nightjar(p,m,h):
    p.box((-1.591,0,(h+2.291)/2),(1.794,1.926,h-2.446),m.black,.068,radius=.121,n=4)
    for s in (-1,1):
        p.loft([[(-x,s*y,z) for y,z in
                 ((.804,2.408),(.946,2.412),(.989,2.459),(1.018,2.567),
                  (.944,h-.184),(.886,h-.122),(.789,h-.11),(.714,2.489))]
                for x in (.65,.784,1.9,2.256,2.34)],m.ink,flip=s>0)
        for i in range(5):
            x=-.751-.281*i
            z=h-.36+.043*i
            p.loft([[(x-.24*t-.132*v*(1-.95*t),s*(1.027-.031*t),2.573+(z-2.573)*t)
                     for v in (0,1)] for t in steps(8)],m.accent if i%2 else m.alloy,
                   caps=False,closed=False,flip=s<0)
        p.box((-2.356,s*.694,h-.006),(.463,.227,.098),m.accent,.032)
        p.box((-2.496,s*.434,2.843),(.031,.807,.494),m.ink,.013,radius=.076)
        p.box((-2.512,s*.434,2.847),(.011,.745,.422),m.glass,.005,radius=.052)
        p.rod((-2.509,s*.072,2.496),(-2.509,s*.072,3.124),.014,m.black)
    p.rod((-2.514,-.865,3.166),(-2.514,.865,3.166),.021,m.stop)


def _breakwater(p,m,h):
    for s in (-1,1):
        rows=[]
        for x,w,z in loft([(.736,.099,2.494),(1.041,.133,2.591),(1.733,.166,h-.268),
                           (2.31,.102,h-.054),(2.565,.058,h+.066),(2.651,.034,h+.072)]):
            rows.append([(-x,s*(.839+y*w),v) for y,v in
                         ((-.72,2.352),(-1,z-.055),(-.56,z-.016),(.07,z),(.71,z-.019),
                          (1,z-.049),(.64,2.436),(.31,2.353))])
        p.loft(rows,m.accent,flip=s<0)
        p.hose([r[3] for r in rows],.032,m.white)
        p.hose([r[5] for r in rows],.016,m.black)
        for j in range(2):
            p.hose([(-.396-1.955*t,s*(1.103+.121*sin(pi*t)),2.34+.076*j+.133*t)
                    for t in steps(20)],.025,m.white if j==0 else m.accent)
        p.rod((-1.946,s*.817,2.463),(-2.411,s*.711,h-.013),.036,m.alloy)
    p.box((-1.792,0,2.433),(1.59,1.214,.139),m.black,.038)
    for i in range(8):
        p.box((-1.144-.171*i,0,2.509),(.076,1.093,.037),m.paint,.012)


def _firewatch(p,m,h):
    p.box((-1.989,0,2.792),(1.493,2.032,.841),m.paint,.067,radius=.096,n=4)
    p.box((-1.967,0,3.188),(1.553,2.047,.098),m.ink,.028)
    for s in (-1,1):
        p.box((-1.986,1.023*s,2.815),(1.332,.042,.611),m.black,.013,axis=1,radius=.047)
        for i in range(9):
            p.box((-1.989,s*1.048,2.573+.06*i),(1.244,.018,.052),m.alloy,.006)
        p.box((-1.988,s*1.066,2.619),(.352,.029,.048),m.black,.011)
        for x in (-1.354,-2.62):
            p.rod((x,s*1.058,2.558),(x,s*1.058,3.084),.014,m.rim)
        p.box((.273,s*.486,h+.038),(.198,.314,.078),m.black,.014)
        p.box((.276,s*.516,h+.128),(.207,.414,.119),m.amber,.034,radius=.05)
        for j in range(4):
            p.rod((.382,s*(.378+.082*j),h+.095),(.382,s*(.378+.082*j),h+.156),.014,m.led,8)
        p.rod((-2.771,s*.857,2.501),(-2.771,s*.857,3.154),.028,m.alloy)
        p.rod((-2.743,s*.733,2.836),(-2.743,s*.733,3.158),.021,m.rim)
    p.box((.274,0,h+.075),(.231,1.512,.036),m.ink,.017)
    p.box((-2.748,0,2.858),(.042,1.41,.551),m.black,.014)
    for i in range(8):
        p.box((-2.777,0,2.639+.062*i),(.022,1.354,.054),m.alloy,.006)



def build(scene,model):
    front,rear,h,drop,lift,cap=_kits[model]
    paint,accent,number=_liveries[model]
    m=Finishes(paint,accent)
    _ridge['_underframe'](scene,m)
    _sides(scene,m,model,number,drop,lift)
    _nose(scene,m,model,drop)
    _cab(scene,m,model,front,rear,h,cap)
    equipment=Part(model+' | Competition equipment')
    _equipment[model](equipment,m,h)
    equipment.link(scene)
    pivots=dict(CornerL=(1.859,-.927,2.284),CornerR=(1.859,.927,2.284),
                LampL=(2.709,-.956,2.132),LampR=(2.709,.956,2.132),Lip=(2.739,0,1.891))
    for key in ('FL','FR','RL','RR'):
        pos=(1.90 if key[0]=='F' else -1.90,-1.355 if key[1]=='L' else 1.355,.84)
        pivots['Wheel'+key]=pos
        _ridge['_wheel'](scene,m,key,pos,model.upper())
    return {'pivots':pivots,'deform':_ridge['_deform']}



def _copperhead(p,m,h):
    # Twin low-profile ram-air mouths. Keep the rear of the plenum
    # below the driver's sight line to the next braking marker.
    p.box((1.664,0,2.469),(.773,.608,.097),m.black,.021)
    for s in (-1,1):
        p.box((1.704,s*.14,2.531),(.692,.273,.094),m.alloy,.019,radius=.035,n=4)
        p.box((2.051,s*.14,2.537),(.031,.234,.068),m.ink,.007,radius=.025)
        for j in range(5):
            p.rod((2.067,s*(.064+.037*j),2.511),(2.067,s*(.064+.037*j),2.565),.006,m.rim,6)
        for i in range(6):
            p.rod((1.413+.092*i,s*.277,2.504),(1.428+.092*i,s*.277,2.558),.008,m.rim)
        p.hose([(-.69,s*.781,2.262),(-.921,s*.931,2.513),(-.921,s*.931,h+.216),
                (-.953,s*.931,h+.279),(-1.073,s*.931,h+.331)],.095,m.alloy,28)
        p.turn((-1.046,s*.931,h+.326),(-1,0,.243),[(0,.098),(.082,.106),(.097,.107),
               (.097,.082),(.054,.081)],m.rim,32,caps=False)
        p.rod((-1.088,s*.931,h+.333),(-1.108,s*.931,h+.338),.079,m.ink,24)
        p.turn((-.921,s*.931,2.551),(0,0,1),[(0,.109),(.064,.127),(.646,.127),
               (.691,.112)],m.rim,32,caps=False)
        for z in (2.647,3.126):
            p.turn((-.921,s*.931,z),(0,0,1),[(-.026,.139),(.026,.139)],m.black,24,caps=False)
            p.rod((-.921,s*.931,z),(-.618,s*.757,z),.021,m.alloy)
        for j in range(5):
            for i in range(7):
                a=tau*i/7
                p.rod((-.921+.124*cos(a),s*.931+.124*sin(a),2.738+j*.071),
                      (-.921+.13*cos(a),s*.931+.13*sin(a),2.738+j*.071),.019,m.ink,10)
    p.turn((-1.931,0,2.621),(0,1,0),[(-.671,.203),(-.602,.263),(.602,.263),(.671,.203)],
           m.alloy,28)
    for s in (-1,1):
        p.turn((-1.931,s*.412,2.621),(0,1,0),[(-.036,.271),(.036,.271)],m.black,24,caps=False)
        p.rod((-1.931,s*.412,2.437),(-1.931,s*.412,2.319),.055,m.ink)


def _icebreaker(p,m,h):
    for s in (-1,1):
        p.box((-1.063,s*.916,2.847),(1.095,.148,.657),m.black,.034,axis=1)
        for i in range(5):
            p.loft([[(x,s*y,z+.122*i) for y,z in
                     ((.98,2.532),(1.073,2.528),(1.076,2.581),(1.032,2.624),(.979,2.621))]
                    for x in (-.523,-.652,-1.461,-1.538)],m.alloy,flip=s>0)
        for x in (-.657,-1.412):
            for i in range(5):
                p.rod((x,s*1.065,2.564+i*.122),(x,s*1.096,2.564+i*.122),.013,m.black,6)
        p.hose([(-1.507,s*.897,2.526),(-1.448,s*.841,h+.018),
                (-1.396,s*.821,h+.049),(.076,s*.821,h+.049),(.312,s*.771,h-.017)],.047,m.black)
        p.rod((-1.427,s*.751,3.214),(-2.379,s*.778,2.507),.055,m.black)
        p.box((-2.239,s*.698,2.549),(.667,.368,.326),m.accent,.044)
        for z in (2.513,2.601):
            p.rod((-2.59,s*.533,z),(-2.59,s*.84,z),.014,m.alloy)
    p.box((-2.06,0,2.501),(.661,.806,.339),m.black,.048)
    for x in (-.862,.027):
        p.rod((x,-.826,h+.053),(x,.826,h+.053),.035,m.alloy)
    for j in range(-2,3):
        p.rod((1.278,.145*j,2.469),(2.413,.156*j,2.424),.031,m.alloy)


def _sandcat(p,m,h):
    for s in (-1,1):
        p.rod((-.462,s*.731,h-.066),(-2.536,s*.863,2.342),.047,m.black,12)
        p.rod((-.462,s*.731,h-.066),(-2.536,-s*.863,2.342),.038,m.accent,12)
        p.rod((-1.312,s*.793,2.873),(-1.367,s*.716,2.332),.037,m.alloy)
        p.hose([(-1.011,s*.841,2.336),(-1.094,s*.884,h-.326),(-1.095,s*.884,h-.23),
                (-1.049,s*.884,h-.172),(-.943,s*.884,h-.154)],.078,m.black,18)
        p.turn((-.975,s*.884,h-.154),(1,0,0),[(0,.079),(.055,.107),(.081,.109),
               (.089,.098),(.059,.086)],m.alloy,28,caps=False)
        p.rod((-.923,s*.884,h-.154),(-.909,s*.884,h-.154),.086,m.ink,22)
        p.rod((-1.087,s*.874,2.818),(-1.221,s*.774,2.913),.024,m.alloy)
        p.box((-2.213,s*.463,2.523),(.723,.616,.332),m.black,.053,axis=2)
        for x in (-2.424,-1.979):
            p.hose([(x,s*.178,2.366),(x,s*.178,2.683),(x,s*.251,2.709),
                    (x,s*.69,2.709),(x,s*.774,2.675),(x,s*.774,2.359)],.024,m.accent)
        p.rod((.154,s*.577,h+.017),(.154,s*.577,h+.137),.024,m.black)
        p.rod((.159,s*.552,h+.137),(.254,s*.552,h+.137),.081,m.black,22)
        p.rod((.254,s*.552,h+.137),(.267,s*.552,h+.137),.068,m.led,22)
    p.rod((-2.541,-.891,2.353),(-2.541,.891,2.353),.047,m.black,12)
    p.rod((-1.317,-.787,2.868),(-1.317,.787,2.868),.032,m.alloy)



def _thunderhead(p,m,h):
    for s in (-1,1):
        rows=[]
        for x,w,z in loft([(.751,.095,h-.141),(.971,.147,h-.061),(1.321,.205,h-.145),
                            (1.866,.229,2.857),(2.128,.184,2.801),(2.386,.105,2.681)]):
            rows.append([(-x,s*(.711+y*w),v) for y,v in
                         ((-.719,2.334),(-1,z-.14),(-.932,z-.07),(-.674,z-.027),
                          (-.301,z),(.315,z-.002),(.799,z-.041),(.98,z-.123),
                          (1,2.447),(.642,2.349))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([r[2] for r in rows],.019,m.accent)
        p.hose([r[7] for r in rows],.022,m.black)
        p.box((-2.401,s*.721,2.729),(.287,.092,.493),m.black,.031,axis=1,radius=.061)
        p.rod((-2.451,s*.721,2.629),(-2.506,s*.721,2.947),.026,m.alloy)
        p.box((-2.441,s*1.173,3.027),(.571,.051,.281),m.paint,.017,axis=1,radius=.094)
        p.text('74',m.white,lambda u,v:(-2.441-s*.282*u,s*1.203,3.027+.167*v))
    foil(p,[(-2.151-.092*t*t,t*1.174,2.956+.066*t*t,.512-.049*t*t,.134,.097)
            for t in (2*u-1 for u in steps(40))],m.accent)
    p.hose([(-2.659-.047*t*t,t*1.168,3.079+.066*t*t)
            for t in (2*u-1 for u in steps(36))],.025,m.black)
    for i in range(7):
        p.box((-1.119-.151*i,0,2.747-.031*i),(.125,.974,.052),m.black,.017)
        p.rod((-1.119-.151*i,-.601,2.747-.031*i),
              (-1.119-.151*i,.601,2.747-.031*i),.021,m.alloy)


def _sawtooth(p,m,h):
    for s in (-1,1):
        for j in range(4):
            x=-.831-.551*j
            z=h+.015-.109*j
            p.rod((x,s*.931,2.411),(x,s*.931,z),.052,m.accent,14)
            p.box((x,s*.931,2.491),(.211,.196,.137),m.black,.029)
            for k in (-1,1):
                p.rod((x+k*.075,s*.929,2.539),(x+k*.075,s*.929,2.573),.017,m.rim,6)
            p.turn((x,s*.931,z),(0,0,1),[(-.033,.059),(.016,.061),(.035,.047)],m.alloy,16)
        p.rod((-.796,s*.931,h-.103),(-2.546,s*.931,h-.449),.061,m.black,12)
        p.rod((-.976,s*.931,2.486),(-1.414,s*.931,h-.249),.037,m.alloy)
        for i in range(4):
            y=(.118+.219*i)*s
            p.rod((-.817,y,2.339),(-.817,y,h),.043,m.black,10)
        p.box((-.823,s*.489,h+.021),(.209,.98,.088),m.accent,.026)
    p.box((-1.803,0,2.358),(1.691,1.548,.085),m.alloy,.021)
    for j in range(-4,5):
        p.box((-1.807,.175*j,2.406),(1.623,.061,.033),m.ink,.009)
        p.loft([[(x,y+j*.19,z) for y,z in
                 ((-.075,h+.043),(-.035,h+.126),(.018,h+.126),(.081,h+.043))]
                for x in (-.871,-.771)],m.black,flip=True)


def _wildcomet(p,m,h):
    for s in (-1,1):
        rows=[]
        for x,w,b,z in loft([(.631,.176,2.358,2.688),(.984,.246,2.338,2.966),
                             (1.337,.331,2.337,h-.129),(1.694,.346,2.326,h-.101),
                             (2.303,.281,2.529,h-.049),(2.579,.244,2.731,h-.013)]):
            rows.append([(-x,s*(.601+w*cos(tau*j/28)),.5*(z+b)+.5*(z-b)*sin(tau*j/28))
                         for j in range(28)])
        p.loft(rows,m.paint,flip=s>0)
        p.hose([r[4] for r in rows],.023,m.accent)
        # Keep the entire nozzle above the raised tailgate, including its rim.
        pos=(-2.53,s*.601,h-.241)
        p.turn(pos,(-1,0,0),[(0,.223),(.077,.238),(.121,.237),(.206,.215),(.219,.186),
              (.199,.166),(.123,.159)],m.alloy,36,caps=False)
        p.turn(pos,(-1,0,0),[(.112,.161),(.148,.162)],m.ink,32)
        p.turn(pos,(-1,0,0),[(.114,.061),(.203,.039),(.232,.015)],m.accent,24)
        for j in range(12):
            a=tau*j/12
            p.loft([[(-2.704+u*.026,s*.601+r*cos(a+u*.212+r*2),
                      pos[2]+r*sin(a+u*.212+r*2)) for u in (0,1)]
                    for r in (.042,.101,.163)],m.rim,closed=False,caps=False,flip=s>0)
        foil(p,[(-1.537-.602*t,s*(.591+.643*t),h-.207+.294*t,.724-.283*t,.081,.036)
                for t in steps(18)],m.accent,flip=s<0)
        p.hose([(-1.827,s*.716,h-.136),(-2.032,s*.914,h+.004),
                (-2.362,s*1.178,h+.125)],.031,m.black)
        p.box((-2.353,s*1.231,h+.098),(.539,.05,.198),m.paint,.016,axis=1,radius=.069)
        p.text('09',m.white,lambda u,v:(-2.353-s*.214*u,s*1.26,h+.098+.122*v))
        p.turn((-.969,s*.603,2.712),(1,0,0),[(0,.174),(.095,.196),(.151,.178),
               (.167,.154),(.091,.147)],m.black,32,caps=False)
        for k in range(4):
            p.rod((-.82,s*.488,2.625+.057*k),(-.82,s*.714,2.625+.057*k),.011,m.alloy)


_equipment={
    'Nightjar':_nightjar, 'Breakwater':_breakwater, 'Firewatch':_firewatch,
    'Copperhead':_copperhead, 'Icebreaker':_icebreaker, 'Sandcat':_sandcat,
    'Thunderhead':_thunderhead, 'Sawtooth':_sawtooth, 'WildComet':_wildcomet
}

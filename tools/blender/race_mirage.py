"""Mirage LM endurance prototype. +X nose, Z up, metres."""
from math import cos, sin, tau, pi
from pathlib import Path
from runpy import run_path


_here=Path(__file__).parent
_g=run_path(str(_here/'race_grand.py'))
_parts=_g['parts']
Part,Finishes,steps,shell,loft,foil=(_g[k] for k in ('Part','Finishes','steps','shell','loft','foil'))
_profile=run_path(str(_here/'Mirage/pods.py'))['PROFILE']


def _body(scene,m):
    p=Part('Carbon safety cell, tapered prow and engine cover')
    shell(p,[(2.362,.371,.111,.237),(2.071,.443,.113,.397),(1.714,.469,.114,.449),
             (1.273,.497,.108,.501),(.831,.573,.097,.526),(.339,.61,.082,.515),
             (-.243,.606,.081,.529),(-.851,.567,.115,.56),(-1.352,.503,.122,.557),
             (-1.78,.537,.161,.534),(-2.223,.762,.202,.481)],m.paint,roundness=.44,n=40)
    shell(p,[(.239,.29,1.015,1.067),(.149,.376,1.01,1.093),(-.025,.411,1.021,1.107),
             (-.39,.403,.98,1.086),(-.527,.429,.65,1.063),(-.838,.434,.477,.889),
             (-1.571,.341,.401,.643),(-2.202,.302,.39,.501)],m.paint,roundness=.614)
    rows=[]
    for x,b,h in loft([(-.331,1.019,1.079),(-.591,.797,1.189),(-.844,.627,1.187),
                       (-1.872,.481,1.067),(-1.991,.473,.958),(-2.123,.463,.647)]):
        rows.append([(x,y,z) for y,z in ((-.019,b),(-.019,h-.013),(-.011,h),
                                         (.011,h),(.019,h-.013),(.019,b))])
    p.loft(rows,m.accent)
    p.hose([r[2] for r in rows],.009,m.black)
    p.box((-.123,0,1.104),(.389,.322,.09),m.accent,.032,radius=.042,n=4)
    p.box((.074,0,1.108),(.012,.258,.049),m.ink,.005,radius=.023)
    for s in (-1,1):
        p.hose([(2.357,s*.274,.229),(2.221,s*.304,.324),(2.151,s*.313,.365),
                (2.07,s*.326,.391),(1.714,s*.359,.446),
                (1.271,s*.371,.497),(1.122,s*.383,.505)],.013,m.accent)
        p.box((0,s*.939,.089),(1.922,.097,.055),m.ink,.019)
        p.rod((.698,s*.746,.532),(.949,s*.942,.824),.019,m.black)
        p.box((.931,s*.943,.829),(.174,.167,.085),m.accent,.023,radius=.038,n=3)
        p.box((.84,s*.943,.83),(.011,.131,.062),m.rim,.004,radius=.023)
        p.rod((.949,s*.942,.813),(.826,s*.751,.544),.011,m.alloy)
        p.box((-.107,s*.952,.282),(.738,.044,.297),m.ink,.018,axis=1,radius=.049)
        p.text('MIRAGE',m.white,lambda u,v:(-.107-.571*s*u,s*.982,.318+.101*v))
        p.text('TRACKLAB',m.accent,lambda u,v:(-.107-.402*s*u,s*.982,.208+.053*v))
        p.hose([(.898,s*.968,.247),(.635,s*.97,.128),(.207,s*.979,.116),
                (-.387,s*.983,.118),(-.718,s*.979,.552)],.017,m.accent)
        for i in range(3):
            p.rod((-.582-i*.064,s*.968,.184),(-.711-i*.067,s*.971,.517),.018,m.black)
        for i in range(4):
            x=-1.188-.12*i
            p.box((x,s*.697,.823+.009*i),(.043,.292,.039),m.black,.013)
        # Reuse the Godot authoring profile, centred on the physical wheelbase.
        front=[(-x,w,h,i,b) for x,w,h,i,b in _profile if x<=-.68]
        rear=[(-x,w,h,i,b) for x,w,h,i,b in _profile if x>=-.68]
        _g['pod'](scene,m,s,front,True,True)
        _g['pod'](scene,m,s,rear,False,True)
        a=Part('Cooling slots '+str(s),'CornerL' if s<0 else 'CornerR')
        for j,h in enumerate((.821,.813,.799,.778)):
            a.box((1.363-.082*j,s*.755,h),(.041,.276,.034),m.black,.01)
        def badge(u,v,h):
            x=1.638-.252*v
            return x,.742*s+.284*u,.821-.129*(x-1.56)-.33*(x-1.56)**2+h
        a.loft([[badge(u-.5,v-.5,.005) for u in steps(4)] for v in steps(14)],
               m.black,caps=False,closed=False)
        a.text('28',m.white,lambda u,v:badge(.71*u,.69*v,.012))
        a.link(scene)
    p.link(scene)


def _windows(scene,m):
    p=Part('Windscreen and teardrop side windows')
    rows=[]
    for x,w,b,h in loft([(1.186,.335,.481,.512),(1.061,.394,.477,.597),
                         (.799,.461,.483,.762),(.536,.512,.487,.934),
                         (.222,.551,.487,1.061),(.013,.562,.488,1.078),
                         (-.361,.559,.494,1.054),(-.596,.514,.489,.937),
                         (-.851,.435,.462,.706)],7):
        row=[]
        for t in steps(40):
            a=pi*(t-.5)
            v=sin(a)
            row.append((x,w*abs(v)**.71*(-1 if v<0 else 1),b+(h-b)*cos(a)**.57))
        rows.append(row)
    p.loft(rows,m.glass,closed=False,caps=False)
    for i in (0,-1):
        p.hose([r[i] for r in rows],.019,m.black)
        p.hose([r[8 if i==0 else 32] for r in rows[7:43]],.025,m.paint,12)
    p.hose(rows[41],.035,m.paint,12)
    p.hose(rows[42],.031,m.ink,12)
    p.hose(rows[3],.019,m.ink)
    blade=[(x+.009,y,z+.013) for x,y,z in rows[12][10:27]]
    p.wipers().hose(blade,.008,m.ink)
    p.wipers().rod((1.106,-.246,.531),blade[8],.009,m.black)
    p.link(scene)


def _lamps(scene,m):
    for s in (-1,1):
        key='LampL' if s<0 else 'LampR'
        p=Part(key+' swept cluster',key)
        def local(t,u,h=0):
            return 2.329-.224*t+h,s*(.743+u),.287+.304*t+.681*h
        rows=[]
        for t,w in ((0,.097),(.046,.124),(.124,.143),(.856,.149),(.966,.129),(1,.098)):
            rows.append([local(t,y*w,h) for y,h in
                         ((-1,-.078),(-1,.002),(-.93,.014),(.93,.014),(1,.002),(1,-.078))])
        p.loft(rows,m.ink,flip=s<0)
        for j in (-1,0,1):
            p.hose([local(.123,j*.079,.021),local(.863,j*.079,.021)],.014,m.led,10)
            for k in range(6):
                p.turn(local(.164+.134*k,j*.079,.016),(.823,0,.567),
                       [(0,.028),(.014,.025),(.02,.022)],m.rim,14)
                p.turn(local(.164+.134*k,j*.079,.034),(.823,0,.567),
                       [(0,.019),(.007,.017)],m.led,12)
        p.hose([local(.111,-.114,.022),local(.048,-.062,.022),
                local(.048,.066,.022),local(.097,.107,.022)],.008,m.amber,8)
        p.link(scene)
    p=Part('Prototype splitter and dive planes','Lip')
    shell(p,[(2.38,.891,.049,.097),(2.341,.933,.043,.108),
             (2.241,.959,.047,.118),(2.003,.971,.049,.117),
             (1.817,.959,.053,.104)],m.black,roundness=.286)
    for s in (-1,1):
        p.hose([(2.381,s*.381,.084),(2.376,s*.864,.084),
                (2.331,s*.936,.084),(2.236,s*.963,.084)],.011,m.accent,8)
        foil(p,[(2.356-.096*t,s*(.394+.573*t),.188-.027*t,
                 .123,.041,.039) for t in steps(14)],m.accent,flip=s<0)
        p.rod((2.251,s*.476,.095),(2.307,s*.476,.198),.009,m.alloy)
        p.rod((2.137,s*.951,.086),(2.217,s*.951,.201),.009,m.alloy)
    p.link(scene)


def _outlets(scene,m):
    """Body-mounted rear signals, exhaust shields and louvred cooler exits."""
    p=Part('LM | Rear service panel')
    p.box((-2.287,0,.331),(.04,.104,.143),m.ink,.009,radius=.017)
    for i in range(-1,2):
        for j in range(4):
            p.turn((-2.305,.025*i,.331+(j-1.5)*.026),(-1,0,0),
                   [(0,.011),(.005,.011),(.009,.007)],m.stop,8)

    for s in (-1,1):
        # Taper the slats toward the diffuser and keep the outlet behind
        # the quarter-light cassette. The lower lip shields the vanes.
        p.loft([[(x,s*y,z) for y,z in (
            (.429,.257),(.741,.257),(.785,.277),(.797,.308),
            (.797,.382),(.771,.398),(.426,.398),(.406,.378),(.406,.28))]
            for x in (-2.268,-2.288)],m.ink,flip=s>0)
        for j in range(3):
            z=.279+.043*j
            p.loft([[(x,s*y,z+u*w) for x,u in ((-2.283,-.012),(-2.307,.009),
                     (-2.309,.014),(-2.304,.017),(-2.281,.003))]
                    for y,w in ((.414,.2),(.428,1.),(.742,1.),(.767+.008*j,.36))],
                   m.black,flip=s<0)
        # Spun heat shield with a dark gap around the floating tailpipe.
        pos=(-2.199,s*.282,.354)
        axis=(-1,0,.063)
        p.turn(pos,axis,[(.071,.103),(.088,.103),(.098,.097),
               (.098,.086),(.083,.084)],m.alloy,28,caps=False)
        p.turn(pos,axis,[(.087,.089),(.1,.085),(.1,.081)],m.ink,28,caps=False)
        p.turn(pos,axis,[(.107,.083),(.111,.086),(.116,.086),(.118,.083)],
               m.black,28,caps=False)
        for u in (-1,1):
            y=(.282+.11*u)*s
            p.rod((-2.273,y,.351),(-2.288,y,.351),.009,m.alloy,6)

        # The stepped optical guide has a black return between the cells.
        p.box((-2.283,.72*s,.469),(.027,.451,.069),m.black,.008,radius=.029)
        for i in range(8):
            p.box((-2.294,(.54+.051*i)*s,.47),(.021,.047,.034),m.stop,
                  .005,radius=.01,n=1)
        p.box((-2.282,s*.462,.454),(.021,.047,.083),m.black,.004,radius=.014)
        for z in (.434,.478):
            p.rod((-2.289,s*.462,z),(-2.297,s*.462,z),.006,m.alloy,6)

        # The stay enters a flanged foot through the tail skin. Pair the
        # fasteners so the mounting load reads from above in chase view.
        p.box((-2.067,s*.363,.503),(.199,.161,.041),m.black,.008,axis=2,radius=.042)
        p.turn((-2.064,s*.363,.521),(.12,0,1),[(0,.066),(.013,.06),
               (.027,.049),(.029,.046)],m.alloy,14,caps=False)
        for dy in (-.058,.058):
            p.rod((-2.119,s*(.363+dy),.518),(-2.119,s*(.363+dy),.531),.011,m.alloy,6)
        p.box((-2.029,s*.363,1.005),(.211,.075,.05),m.ink,.011,axis=1,radius=.023)
        p.rod((-2.095,s*.317,1.002),(-2.095,s*.408,1.002),.012,m.alloy,8)

        # Pair of small pitch pins where the blade meets each end fence.
        for x,z in ((-1.935,1.039),(-2.224,1.086)):
            p.rod((x,s*.963,z),(x,s*.98,z),.011,m.alloy,8)
    p.link(scene)


def _tail(scene,m):
    p=Part('Endurance wing, diffuser vanes and tail')
    p.box((-2.22,0,.345),(.123,1.644,.248),m.black,.037,radius=.067)
    for s in (-1,1):
        p.box((-2.242,s*.684,.456),(.079,.531,.106),m.ink,.014)
        p.turn((-2.199,s*.282,.354),(-1,0,.063),[(0,.084),(.116,.083),(.127,.078),
               (.127,.063),(.073,.062)],m.rim,32,caps=False)
        p.rod((-2.267,s*.282,.359),(-2.287,s*.282,.361),.066,m.ink,28)
        p.rod((-2.073,s*.363,.441),(-1.953,s*.362,1.036),.046,m.black,14)
        p.rod((-2.059,s*.363,.519),(-2.103,s*.363,1.052),.026,m.alloy)
        p.box((-2.063,s*.957,1.013),(.539,.038,.339),m.paint,.014,axis=1,radius=.081,n=5)
        p.text('28',m.black,lambda u,v:(-2.063-.304*s*u,.98*s,1.013+.217*v))
    foil(p,[(-1.858,.943*t,1.017+.017*t*t,.428,.079,.072)
            for t in (2*u-1 for u in steps(26))],m.black)
    p.rod((-2.273,-.949,1.114),(-2.273,.949,1.114),.023,m.accent,12)
    p.box((-2.021,0,.21),(.523,1.833,.106),m.ink,.031)
    for j in range(-4,5):
        p.loft([[(x,j*.178+y,z) for y,z in ((-.008,b),(-.008,h),(.008,h),(.008,b))]
                for x,b,h in ((-1.827,.114,.177),(-2.144,.071,.188),(-2.309,.119,.23))],m.black)
    p.link(scene)
    _outlets(scene,m)


def build(scene):
    m=Finishes((.89,.835,.647),(.746,.021,.011))
    _body(scene,m)
    _windows(scene,m)
    _lamps(scene,m)
    _tail(scene,m)
    return _g['complete'](scene,m,True)

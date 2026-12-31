"""Aster X1 delta. Lamp slots carry the swept endplates, no lamps."""
from math import cos, sin, tau, pi
from pathlib import Path
from runpy import run_path


_f=run_path(str(Path(__file__).with_name('race_formula.py')))
_parts=_f['parts']
Part,Finishes,steps,shell,loft,foil=(_f[k] for k in ('Part','Finishes','steps','shell','loft','foil'))


def _cell(scene,m):
    p=Part('Carbon delta floor and monocoque')
    shell(p,[(2.665,.041,.107,.194),(2.624,.058,.103,.224),(2.214,.139,.174,.379),
             (1.747,.192,.172,.434),(1.016,.317,.147,.513),(.565,.374,.101,.528),
             (.422,.39,.084,.473),(-.556,.424,.069,.481),(-1.598,.267,.137,.415),
             (-2.337,.231,.186,.317)],m.paint,roundness=.736,n=40)
    shell(p,[(1.158,.315,.074,.154),(.722,.698,.064,.103),(-.182,.867,.066,.102),
             (-.957,.907,.071,.149),(-1.158,.793,.078,.164),(-1.413,.567,.099,.183),
             (-1.809,.524,.105,.211),(-2.436,.546,.194,.259)],m.black,roundness=.26)
    shell(p,[(-.332,.229,.449,.86),(-.415,.285,.443,.927),(-.542,.299,.4,.917),
             (-.842,.237,.363,.824),(-1.501,.183,.273,.59),(-2.284,.116,.242,.4)],m.paint)
    p.loft([[(x,y,h) for y,h in ((-.019,b),(-.015,z-.012),(-.009,z),
                                  (.009,z),(.015,z-.012),(.019,b))] for x,b,z in
            loft([(-.383,.852,.936),(-.618,.831,.958),(-1.064,.567,.911),
                  (-1.862,.401,.687),(-2.132,.298,.442)])],m.accent)
    for s in (-1,1):
        p.hose([(2.619,s*.046,.201),(2.336,s*.089,.314),(2.067,s*.123,.357),
                (1.796,s*.166,.382),(1.271,s*.246,.439),(1.03,s*.281,.442)],.012,m.accent)
        p.rod((.882,s*.212,.467),(.707,s*.495,.617),.021,m.black)
        p.box((.691,s*.511,.629),(.136,.17,.078),m.accent,.023,radius=.035,n=4)
        p.box((.621,s*.511,.628),(.008,.139,.055),m.rim,.003,radius=.025)
        for j in range(3):
            y=(.19+.151*j)*s
            p.loft([[(x,y+v,z) for v,z in ((-.011,b),(-.011,h),(.011,h),(.011,b))]
                    for x,b,h in ((-1.691,.114,.172),(-2.114,.088,.215),
                                  (-2.417,.121,.257))],m.ink)
    p.turn((1.383,0,.481),(.117,0,1),[(-.036,.159),(.006,.159)],m.ink,52)
    p.text('08',m.white,lambda u,v:(1.383-.184*v,.209*u,.495+.022*v))
    p.box((-2.34,0,.312),(.073,.406,.077),m.ink,.015)
    for j in range(-5,6):
        p.rod((-2.371,.032*j,.315),(-2.383,.032*j,.315),.012,m.stop,10)
    p.turn((-1.876,0,.391),(-1,0,.156),[(0,.073),(.49,.073),(.526,.082),(.54,.075),
                                       (.54,.061),(.487,.06)],m.rim,32,caps=False)
    p.rod((-2.309,0,.459),(-2.358,0,.466),.061,m.ink,26)
    p.link(scene)


def _canopy(scene,m):
    p=Part('Polycarbonate bubble, latches and seals')
    rows=[]
    for x,w,b,h in loft([(1.099,.185,.446,.51),(.977,.215,.452,.537),
                         (.479,.291,.465,.803),(.113,.31,.464,.923),(-.076,.311,.465,.948),
                         (-.357,.298,.479,.936),(-.572,.283,.452,.901),(-.749,.264,.436,.834)],8):
        rows.append([(x,w*sin(a),b+(h-b)*cos(a)**.74)
                     for a in ((u-.5)*pi for u in steps(40))])
    p.loft(rows,m.glass,closed=False,caps=False)
    for row in (rows[0],rows[39],rows[-1]):
        p.hose(row,.013,m.black)
    for j in (0,-1):
        p.hose([row[j] for row in rows],.019,m.ink)
        for k in range(12,39,7):
            x,y,z=rows[k][j]
            p.box((x,y,z+.016),(.046,.036,.022),m.alloy,.006)
    p.link(scene)


def _pods(scene,m):
    p=Part('Raised sidepod vanes and louvres')
    for s in (-1,1):
        rows=[]
        for x,i,o,b,h in loft([(.834,.386,.682,.177,.419),(.771,.369,.73,.147,.469),
                               (.402,.325,.801,.118,.582),(.095,.307,.829,.104,.605),
                               (-.297,.309,.851,.112,.581),(-.612,.297,.867,.119,.539),
                               (-.934,.261,.844,.129,.421),(-1.224,.225,.766,.134,.272),
                               (-1.363,.204,.624,.152,.213)],7):
            rows.append([(x,s*y,z) for y,z in
                         ((i,b),(i,h-.045),(i+.048,h-.008),((o+i)/2,h),(o-.069,h-.006),
                          (o-.024,h-.024),(o-.006,h-.055),(o,h-.079),(o,b+.041),
                          (o-.057,b),(i+.29*(o-i),b-.014))])
        p.loft(rows,m.paint,flip=s<0)
        p.hose([row[5] for row in rows],.018,m.accent)
        p.hose([row[8] for row in rows],.014,m.black)
        p.box((.822,s*.537,.304),(.061,.296,.235),m.ink,.023,radius=.085,n=4)
        for j in range(-3,4):
            p.rod((.856,s*.537+j*.032,.226),(.856,s*.537+j*.032,.379),.005,m.alloy,5)
        for j,h in enumerate((.598,.592,.582,.565,.549)):
            p.box((-.089-.114*j,s*.556,h),(.062,.319,.035),m.black,.014)
        p.text('ASTER X1',m.white,lambda u,v:(-.064-.741*s*u,s*(.844+.032*s*u),
                                              .36+.104*v))
        p.box((-.686,s*.859,.304),(.286,.017,.19),m.ink,.006,axis=1,radius=.066)
        p.text('08',m.accent,lambda u,v:(-.686-s*.173*u,s*.871,.303+.108*v))
        p.rod((.128,s*.629,.614),(.333,s*.629,.596),.007,m.ink)
    p.link(scene)


def _wings(scene,m):
    p=Part('Central blade','Lip')
    foil(p,[(2.619,.174*t,.093,.379,.059,.031) for t in (2*u-1 for u in steps(12))],m.black)
    for s in (-1,1):
        p.rod((2.44,s*.057,.184),(2.465,s*.124,.096),.018,m.alloy)
    p.link(scene)
    for s in (-1,1):
        side='L' if s<0 else 'R'
        p=Part('Delta planes '+side,'Corner'+side)
        for j,mat in enumerate((m.black,m.paint,m.accent)):
            rows=[]
            for t in steps(24):
                y=s*(.11+.847*t)
                x=2.61-.056*j-.101*t-.04*t*t
                z=.092+.079*j+(.045+.017*j)*t
                rows.append((x,y,z,.348-.109*t-.068*j,.048-.008*j,.042+.024*j))
            foil(p,rows,mat,flip=s<0)
        for t in (.11,.589,.873):
            p.rod((2.4-.07*t,s*(.11+.847*t),.112+.049*t),
                  (2.371-.066*t,s*(.11+.847*t),.295+.072*t),.009,m.alloy)
        p.link(scene)
        q=Part('Swept tip '+side,'Lamp'+side)
        rows=[]
        for x,h,b in loft([(2.332,.167,.112),(2.287,.244,.114),(2.15,.387,.124),
                           (2.073,.441,.125),(2.039,.435,.169),(2.037,.389,.24)]):
            rows.append([(x+.183,s*(.948+y),z) for y,z in
                         ((-.013,b),(-.014,h-.009),(-.008,h),(.009,h),(.017,h-.007),(.015,b))])
        q.loft(rows,m.paint,flip=s<0)
        q.hose([r[2] for r in rows],.008,m.accent)
        q.text('08',m.white,lambda u,v:(2.334-s*.126*u,.971*s,.237+.093*v))
        q.link(scene)
    p=Part('Twin pylons and gull wing')
    for s in (-1,1):
        p.hose([(-1.652,s*.179,.362),(-1.885,s*.263,.604),(-2.234,s*.414,.87)],.047,m.black,12)
        p.rod((-2.239,s*.116,.326),(-2.215,s*.414,.868),.026,m.alloy)
        p.box((-2.396,s*.777,.951),(.412,.032,.285),m.paint,.012,axis=1,radius=.084,n=5)
        p.text('08',m.white,lambda u,v:(-2.396-s*.193*u,.798*s,.942+.153*v))
    for j,mat in enumerate((m.paint,m.accent)):
        foil(p,[(-2.021-.158*j-.184*t*t,.777*t,.714+.093*j+.219*abs(t)**1.39,
                 .336-.128*j,.086-.031*j,.091) for t in (2*u-1 for u in steps(42))],mat)
    p.link(scene)


def _deform(scene,crush,separated):
    for obj in scene.objects:
        group=obj.get('race_part')
        if group not in ('Lip','LampL','CornerL') and not obj.name.startswith('Carbon delta'):
            continue
        for v in obj.data.vertices:
            x,y,z=v.co
            if x<1.793 or y>.266:
                continue
            t=min(1,(x-1.793)/.685)
            w=t*max(0,min(1,(.266-y)/.519))
            tip=max(0,(-y-.207)/.742)
            bend=max(0,1-abs(y+.491)/.212)
            v.co.x-=crush*w*(.83-.373*tip)
            v.co.y-=crush*w*(.293+.374*bend)
            v.co.z=max(.021,z+crush*w*(.751*bend-.249)+crush*tip*1.12)
        obj.data.update()


def build(scene):
    m=Finishes((.212,.016,.336),(.018,.783,.657))
    _cell(scene,m)
    _canopy(scene,m)
    _pods(scene,m)
    _wings(scene,m)
    _f['driver'](scene,m,False)
    pivots=dict(LampL=(2.352,-.948,.231),LampR=(2.352,.948,.231),
                CornerL=(2.391,-.567,.19),CornerR=(2.391,.567,.19),Lip=(2.432,0,.108))
    _f['suspension'](scene,m,pivots,False)
    return {'pivots':pivots,'deform':_deform}

"""Original single-seat cockpit fittings. +X nose, Z up, metres."""

from math import cos, sin, tau, radians
from pathlib import Path
from runpy import run_path

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part = _parts['Part']
HUB = {'Vela':(.261,0,.616), 'Montier':(.249,0,.655)}


def fit(scene,m,model):
    classic = model=='Montier'
    x,_,z = HUB[model]
    tilt = radians(14.)
    c,s = cos(tilt),sin(tilt)
    axis = (c,0,-s)
    def mount(u,v,d=0.):
        return x+s*v+c*d,u,z+c*v-s*d

    seat = Part(model+' bucket and steering spindle')
    seat.box((-.281,0,z-.12),(.08,.361,.275),m.ink,.027)
    seat.box((-.304,0,z+.086),(.027,.229,.152),m.ink,.011,radius=.042)
    seat.rod(mount(0,0,.017),mount(0,0,.198),.022,m.black,16)
    seat.turn((x,0,z),axis,[(.034,.036),(.051,.036),(.056,.026),(.078,.026)],m.alloy,16)
    if classic:
        # Soft anti-glare shroud with an alloy return and ventilation slots.
        seat.loft([[(a+.16*v,u,z+.01+v) for u,v in _parts['rounded'](w,h,.019)]
                   for a,w,h in ((.346,.275,.117),(.352,.283,.125),(.415,.29,.118))],m.ink)
        for side in (-1,1):
            for i in range(4):
                v=.029-.013*i
                seat.rod((.346+.16*v,side*.048,z+.01+v),(.346+.16*v,side*.109,z+.01+v),
                         .0035,m.black,8)
            for v in (-.032,.05):
                seat.turn((.346+.16*v,side*.124,z+.01+v),axis,[(-.003,.004),(.002,.004)],m.alloy,6)
    seat.link(scene)
    p = Part(model+' steering wheel','Steering')
    if classic:
        # Turned suede rim and three lightweight aluminium spokes.
        def rim(a):
            return mount(.136*sin(a),.136*cos(a))
        p.hose([rim(tau*j/60) for j in range(61)],.014,m.ink,12)
        p.hose([rim(a) for a in (-.054,-.02,.02,.054)],.0146,m.accent,12)
        for a in (-1.99,1.99,tau*.5):
            def spoke(t,w,d):
                return mount(t*sin(a)+w*cos(a),t*cos(a)-w*sin(a),d)
            # Skin the radiused edges around open lightening holes. The
            # diagonal spokes remain continuous through the three stations.
            for j,(a0,a1,w0,w1,r) in enumerate((
                    (.021,.066,.022,.015,.009),(.066,.090,.015,.013,.007),
                    (.090,.136,.013,.018,.0065))):
                t = (.050,.078,.104)[j]
                phase = [tau*i/16 for i in range(16)]
                def outer(i,d):
                    u,v = cos(i),sin(i)
                    k = max(abs(u),abs(v))
                    f = .5+.5*u/k
                    return spoke(a0+(a1-a0)*f,(w0+(w1-w0)*f)*v/k,d)
                edge = [[outer(i,d) for i in phase] for d in (-.002,.002)]
                p.loft([edge[0]]+[
                    [spoke(t+radius*cos(i),radius*sin(i),d) for i in phase]
                    for radius,d in ((r+.0008,-.002),(r,-.0012),(r,.002))]+[edge[1]],
                    m.alloy,caps=False,smooth=False)
                for b,e in ((2,6),(10,14)):
                    p.loft([row[b:e+1] for row in edge],m.alloy,
                           closed=False,caps=False,smooth=False)
    else:
        # Contoured grip openings and a chamfered centre plate for switches.
        p.loft([[mount(u,v,d) for u,v in _parts['rounded'](w,h,r,4)]
                for d,w,h,r in [(-.017,.167,.117,.020),(-.014,.175,.125,.024),
                                (.014,.175,.125,.024),(.022,.162,.109,.016)]],m.ink)
        for side in (-1,1):
            p.hose([mount(side*u,v) for u,v in
                    ((.061,-.045),(.093,-.064),(.11,-.063),(.121,-.047),
                     (.125,-.024),(.125,.021),(.121,.045),(.11,.062),
                     (.084,.069),(.066,.055))],.0145,m.black,12)
            for v,mat in ((.04,m.accent),(.013,m.alloy),(-.014,m.paint)):
                p.turn(mount(.067*side,v),axis,[(-.022,.010),(-.021,.011),(-.016,.011)],m.black,16)
                p.turn(mount(.067*side,v),axis,[(-.027,.006),(-.026,.0076),(-.020,.008)],mat,16)
                p.rod(mount(.067*side-.003,v,-.027),mount(.067*side+.003,v,-.027),
                      .0008,m.ink,6)
            for i in range(3):
                u=side*(.015+.015*i)
                p.turn(mount(u,.049),axis,[(-.018,.006),(-.016,.006)],m.alloy,10)
            p.rod(mount(side*.04,-.026,-.018),mount(side*.04,.025,-.018),.0014,m.black,6)
            for i in range(3):
                p.rod(mount(side*(.015+.015*i),.049,-.019),
                      mount(side*(.015+.015*i),.049,-.016),.004,m.black,8)
            p.hose([mount(side*u,v,.038) for u,v in
                    ((.043,-.021),(.086,-.043),(.092,-.008),(.092,.034))],.006,m.alloy,8)
    p.turn((x,0,z),axis,[(-.025,.027),(-.023,.033),(.011,.033),(.019,.028)],m.black,24)
    p.turn((x,0,z),axis,[(-.029,.015),(-.028,.018),(-.024,.018)],m.accent,18)
    if not classic:
        for i in range(12):
            a=tau*i/12
            p.rod(mount(.015*sin(a),.015*cos(a),-.029),
                  mount(.017*sin(a),.017*cos(a),-.026),.0014,m.black,6)
    p.rod(mount(0,0,-.029),mount(0,.011,-.029),.0016,m.ink,6)
    for i in range(6):
        a=tau*i/6
        p.turn(mount(.025*sin(a),.025*cos(a)),axis,[(-.026,.0031),(-.022,.0031)],m.alloy,6)
    p.link(scene)

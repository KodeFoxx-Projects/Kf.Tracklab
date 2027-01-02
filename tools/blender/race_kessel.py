"""Kessel T8 cab-over race truck. +X nose, driver left −Y, Z up, metres."""
from math import sin, cos, pi, tau
from pathlib import Path
from runpy import run_path

_rear_parts=run_path(str(Path(__file__).with_name("race_truck_rear.py")))


_truck=run_path(str(Path(__file__).with_name('race_truck.py')))
_parts=_truck['parts']
Part, Finishes, steps=(_parts[k] for k in ('Part','Finishes','steps'))


def _cab(scene,m):
    _truck['glass'](scene,m,2.733,2.426,.817,1.37,2.355,'KESSEL T8')
    p=Part('Cab hinges, door stays, mirrors and header')
    p.box((1.815,0,1.276),(2.173,2.269,.256),m.paint,.065,axis=2,radius=.148,n=4)
    if scene.get('race_seated',False):
        run_path(str(Path(__file__).with_name('race_driver.py')))['seat_well'](p,m,'Kessel')
    p.box((.737,0,1.904),(.074,1.618,.576),m.black,.022,radius=.096,n=4)
    p.box((.699,0,1.905),(.014,1.573,.533),m.glass,.005,radius=.073,n=4)
    p.box((2.49,0,2.326),(.139,2.139,.119),m.accent,.031,axis=2,radius=.052)
    p.box((1.664,0,2.534),(1.236,1.015,.031),m.black,.013,axis=2,radius=.087)
    p.text('16',m.white,lambda u,v:(1.664-.802*v,.73*u,2.553))
    for j in range(-2,3):
        p.box((2.489,.354*j,2.422),(.134,.119,.052),m.black,.014)
        p.box((2.554,.354*j,2.422),(.018,.096,.035),m.amber,.008)
    for s in (-1,1):
        if scene.get('race_split_wipers',False):
            # Fixed spindle seal and tapered cowl pedestal behind the windscreen.
            p.turn((2.788,s*.078,1.450),(.985,0,.307),
                   [(-.030,.012),(-.026,.018),(-.007,.018),(-.003,.015)],m.ink,12)
            p.turn((2.775,s*.078,1.395),(-.006,0,.049),
                   [(0,.017),(.011,.017),(.017,.013),(.048,.011)],m.black,10)
        p.box((1.019,s*.933,.724),(.378,.43,.915),m.paint,.046,axis=1,radius=.069)
        p.box((1.038,s*1.122,.636),(.309,.083,.695),m.black,.019,axis=1,radius=.061)
        for i in range(3):
            z=.342+.209*i
            p.box((1.032,s*1.132,z),(.315,.131,.039),m.alloy,.007)
            for k in range(-3,4):
                p.rod((1.032+.041*k,s*1.079,z+.019),(1.032+.041*k,s*1.179,z+.019),.005,m.ink,6)
        for x in (1.277,2.401):
            p.rod((x,s*1.138,1.098),(x,s*1.138,1.368),.005,m.black,6)
            p.box((x,s*1.145,1.147),(.14,.031,.064),m.alloy,.011)
            p.rod((x-.09,s*1.165,1.147),(x+.09,s*1.165,1.147),.019,m.black)
        p.box((1.451,s*1.141,1.303),(.237,.034,.058),m.black,.017)
        p.box((1.44,s*1.156,1.306),(.18,.021,.029),m.alloy,.008)
        p.text('KESSEL T8',m.black,lambda u,v:(1.99-.691*s*u,s*1.14,1.256+.104*v))
        p.rod((.662,s*.817,2.103),(-.993,s*.679,.704),.048,m.accent)
        p.turn((.382,s*.911,.917),(0,0,1),[(-.21,.091),(-.166,.126),(.708,.126),
                                            (.761,.099),(1.143,.099),(1.154,.114),(1.17,.102),
                                            (1.17,.084),(1.101,.084)],m.alloy,28,caps=False)
        p.rod((.382,s*.911,2.005),(.382,s*.911,2.038),.083,m.ink,24)
        for z in (1.039,1.521):
            p.turn((.382,s*.911,z),(0,0,1),[(-.028,.136),(.028,.136)],m.black,24,caps=False)
            p.rod((.382,s*.911,z),(.817,s*.903,z),.026,m.alloy)
        p.box((-.197,s*1.091,.655),(1.944,.153,.873),m.paint,.038,axis=1,radius=.087,n=4)
        p.box((-.197,s*1.128,.221),(1.968,.141,.102),m.ink,.027)
        for i in range(3):
            x=-.99+i*.199
            p.loft([[(x+.301*t+u,s*1.176,.287+.711*t) for u in (0,.135)] for t in (0,1)],
                   (m.accent,m.black,m.white)[i],closed=False,caps=False,flip=s>0)
        p.box((.134,s*1.174,.674),(.777,.019,.69),m.black,.006,axis=1,radius=.072)
        p.text('16',m.white,lambda u,v:(.134-.582*s*u,s*1.189,.612+.446*v))
        p.text('TRACKLAB',m.accent,lambda u,v:(.134-.583*s*u,s*1.189,.933+.076*v))
        p.box((-.306,s*.884,.565),(1.689,.358,.671),m.alloy,.046,axis=1)
    p.link(scene)


def _front(scene,m):
    p=Part('Horizontal grille, cooling core and front support')
    p.box((2.824,0,.706),(.209,1.436,1.074),m.paint,.051,radius=.104,n=4)
    p.box((2.928,0,.694),(.097,1.352,.825),m.ink,.04,radius=.101,n=5)
    for i in range(-12,13):
        p.rod((2.982,.051*i,.348),(2.982,.051*i,1.04),.006,m.black,6)
    for i in range(5):
        z=.404+.139*i
        p.box((2.988,0,z),(.048,1.298,.062),m.black,.013)
        p.box((3.011,0,z+.022),(.021,1.28,.019),m.alloy,.006)
    p.box((3.011,0,.694),(.056,.444,.181),m.accent,.019,radius=.047)
    p.text('T8',m.black,lambda u,v:(3.044,.283*u,.694+.103*v))
    p.text('KESSEL',m.black,lambda u,v:(2.935,.816*u,1.166+.076*v))
    for s in (-1,1):
        corner='CornerL' if s<0 else 'CornerR'
        q=Part('Cab outlet '+corner,corner)
        q.box((2.932,s*.934,.882),(.038,.332,.136),m.black,.015,radius=.045)
        for j in (-1,0,1):
            q.rod((2.953,s*.808,.884+.036*j),(2.953,s*1.06,.884+.036*j),.007,m.alloy,6)
        q.link(scene)
        key='LampL' if s<0 else 'LampR'
        a=Part(key+' rectangular optics',key)
        a.box((2.932,s*.933,.526),(.127,.429,.362),m.ink,.032,radius=.087,n=5)
        for j in (-1,1):
            centre=(2.991,s*(.933+.088*j),.565)
            a.turn(centre,(1,0,0),[(0,.084),(.018,.081),(.024,.071),(.024,.059)],m.rim,32,caps=False)
            a.turn(centre,(1,0,0),[(.014,.063),(.028,.053),(.037,.038)],m.led,32)
        a.box((2.991,s*.933,.417),(.029,.338,.043),m.amber,.008)
        for j in range(-3,4):
            a.rod((3.008,s*.933+.044*j,.396),(3.008,s*.933+.044*j,.438),.004,m.black,6)
        a.link(scene)
    p.link(scene)
    p=Part('Apron, tow loops and splitter','Lip')
    p.box((2.85,0,.183),(.422,2.361,.137),m.black,.037,axis=2,radius=.179,n=5)
    p.box((3.056,0,.193),(.027,2.009,.041),m.accent,.011)
    for s in (-1,1):
        p.hose([(3.041,s*.742,.194),(3.103,s*.742,.193),(3.108,s*.82,.194),
                (3.041,s*.82,.196)],.013,m.rim)
    p.link(scene)


def _rear(scene,m):
    p=Part('Rear undersling and turntable')
    _rear_parts['coupling'](p,m,False)
    _rear_parts['underride'](p,m,False)
    for s in (-1,1):
        p.box((-1.43,s*.544,.754),(2.616,.159,.178),m.black,.027)
        p.box((-1.178,s*.763,1.094),(.128,.793,.065),m.alloy,.013)
        p.rod((-1.178,s*.539,.774),(-1.178,s*.539,1.089),.04,m.black)
        p.box((-2.516,s*.788,.616),(.121,.752,.078),m.alloy,.013)
        p.box((-2.691,s*.891,.489),(.44,.519,.564),m.paint,.034)
        p.box((-2.971,s*.868,.503),(.107,.466,.226),m.ink,.017)
        for i in range(3):
            p.box((-3.022,s*(.722+.146*i),.507),(.038,.128,.153),
                  (m.stop,m.stop,m.amber)[i],.014,radius=.039)
    p.box((-2.863,0,.522),(.209,2.296,.578),m.paint,.043)
    p.box((-2.913,0,.249),(.24,2.315,.096),m.alloy,.021)
    p.box((-2.972,0,.514),(.039,1.057,.248),m.black,.012)
    p.text('KESSEL T8',m.white,lambda u,v:(-2.998,-.883*u,.518+.126*v))
    for i in (-1,0,1):
        p.hose([(.623-1.742*t,.264*i+.064*cos(t*tau*17),
                 1.261-.511*t+.06*sin(t*tau*17)-.292*sin(t*pi))
                for t in steps(136)],.012,m.accent if i==0 else m.black,6)
    p.link(scene)


def build(scene):
    m=Finishes((.883,.318,.008),(.914,.675,.02))
    _cab(scene,m)
    _front(scene,m)
    _rear(scene,m)
    return _truck['assemble'](scene,m,False)

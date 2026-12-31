"""Shared open-wheel suspension, brakes and helmet. SI, +X nose, Z up."""
from math import cos, sin, tau, pi
from pathlib import Path
from runpy import run_path

from mathutils import Vector


_vela=run_path(str(Path(__file__).with_name('race_vela.py')))
parts=_vela['_parts']
Part, Finishes, steps=(parts[k] for k in ('Part','Finishes','steps'))
shell,loft,foil=(_vela[k] for k in ('_shell','_loft','_foil'))


def _wheel(scene,m,key,pos,classic):
    x,y,z=pos
    d=.151 if key[0]=='F' else .159
    s=-1 if y<0 else 1
    axis=(0,s,0)
    p=Part('Wheel'+key,'Wheel'+key)
    def at(a,r,u):
        return x+r*cos(a),y+s*u*d,z+r*sin(a)
    def spin(profile,mat,n=72):
        p.turn(pos,axis,[(u*d,v) for u,v in profile],mat,n,caps=False)
    r=.173 if classic else .229
    arc=[(0,.36),(.444,.36),(.725,.358),(.856,.351),(.928,.339),(.983,.319),
         (1,.294),(.995,.267),(.96,.248),(.943,r+.01),(.914,r)]
    spin([(-u,z) for u,z in reversed(arc[1:])]+arc,m.rubber,96)
    spin([(.972,.317),(.987,.318),(.991,.321),(.977,.322)],m.white if classic else m.accent)
    spin([(-.94,r+.004),(-.932,r-.014),(-.827,r-.019),(.746,r-.02),(.912,r-.013),
          (.979,r),(.989,r+.012),(.968,r+.017),(.94,r+.017)],m.rim)
    spin([(-.36,.055),(-.36,r-.033),(-.21,r-.033),(-.21,.055)],m.alloy,56)
    for angle,label in ((pi/2,'TRACKLAB'),(3*pi/2,'HISTORIC' if classic else 'X1 SLICK')):
        p.text(label,m.white,lambda u,v:at(angle+s*1.204*u,.286+.036*v,1.012),1.19)
    for j in range(10 if classic else 16):
        a=tau*j/(10 if classic else 16)
        rows=[]
        for t in (0,.26,.74,1):
            radius=.051+(r-.061)*t
            centre=a+(.116 if classic else .246)*t
            span=(.23-.139*t) if classic else (.17-.066*t)
            offset=(.62+.101*t) if classic else (.824+.117*t)
            rows.append([at(centre+u*span,radius,offset+v) for u,v in
                         ((-1,-.169),(-1,.022),(-.798,.046),(.802,.046),(1,.022),(1,-.169))])
        p.loft(rows,m.accent if classic else m.black,flip=s<0)
        if not classic:
            p.rod(at(a+.201,r-.063,.976),at(a+.261,r-.028,.996),.005,m.accent,7)
        p.turn(at(a,r-.023,.896),axis,[(0,.006),(.008,.006)],m.alloy,6)
    p.turn(pos,axis,[(-.07,.043),(.074,.073),(.113,.066),(.138,.047)],m.black,36)
    p.turn(pos,axis,[(.134,.043),(.152,.042)],m.accent,10,smooth=False)
    p.turn(pos,axis,[(.152,.027),(.161,.024)],m.rim,18)
    p.link(scene)
    b=Part('Brake'+key,'Brake'+key)
    b.turn(pos,axis,[(-.225,.097),(-.183,.132),(-.115,.131),(-.073,.107)],m.black,28)
    b.box((x+.087,s*.743,z),(.078,.063,.134),m.accent,.014,axis=1)
    b.turn((x,s*.713,z),axis,[(-.009,.095),(.009,.1)],m.alloy,28)
    b.link(scene)


def suspension(scene,m,pivots,classic):
    p=Part('Double wishbones, steering and coilovers')
    for key in ('FL','FR','RL','RR'):
        s=-1 if key.endswith('L') else 1
        f=1 if key.startswith('F') else -1
        x=1.725*f
        pos=x,.84*s,.36
        pivots['Wheel'+key]=pos
        _wheel(scene,m,key,pos,classic)
        def at(u,y,z):
            return Vector((x+u*f,y*s,z))
        for high in (0,1):
            for j in (-1,1):
                h=.238+.164*high
                base=at(.308*j,.131,.288+.155*high if classic else .251+.069*high)
                pivot=at(.012*j,.632,h)
                p.rod(base,pivot,.014 if classic else .019,m.alloy if classic else m.black,12)
                for end,other in ((base,pivot),(pivot,base)):
                    p.rod(end,end.lerp(other,.11),.021,m.black)
                    p.rod(end-Vector((.025,0,0)),end+Vector((.025,0,0)),.011,m.rim,6)
        start=at(.038,.609,.228)
        end=at(.167,.112,.569 if classic else .353)
        p.rod(start,end,.014,m.rim)
        p.rod(start.lerp(end,.338),end,.025,m.black)
        if classic:
            axis=(end-start).normalized()
            u=axis.orthogonal().normalized()
            v=axis.cross(u)
            p.hose([start.lerp(end,.236+.598*t)+.042*(cos(14*pi*t)*u+sin(14*pi*t)*v)
                    for t in steps(72)],.006,m.accent,7)
        p.rod(at(-.165,.103,.313),at(-.045,.633,.336),.01,m.rim)
        p.rod(at(-.165,.103,.313),at(-.096,.409,.326),.014,m.black)
        if f<0:
            p.rod(at(0,.164,.361),at(0,.621,.36),.022,m.alloy)
        p.rod(at(.006,.627,.227),at(.006,.627,.454),.024,m.black)
        p.hose([at(-.139,.165,.351),at(-.12,.315,.374),at(-.1,.571,.377),at(.015,.634,.39)],
               .005,m.rubber,6)
    p.link(scene)


def driver(scene,m,classic):
    p=Part('Bucket seat, restraints and driver')
    h=.824 if classic else .71
    x=-.094
    p.box((-.192,0,h-.172),(.234,.387,.381),m.ink,.071)
    p.box((-.126,0,h-.061),(.314,.374,.194),m.black,.064)
    for s in (-1,1):
        p.hose([(-.139,s*.139,h-.132),(.059,s*.183,h-.247),(.177,s*.133,h-.167)],
               .038,m.paint,12)
        p.rod((-.182,s*.094,h-.116),(.052,s*.088,h-.311),.022,m.accent)
        p.turn((.182,s*.126,h-.166),(1,0,0),[(-.052,.014),(-.037,.041),(.042,.041)],m.ink,14)
    p.hose([(.189-.052*sin(t*tau),.154*cos(t*tau),h-.162+.136*sin(t*tau))
            for t in steps(32)],.013,m.black)
    p.rod((.189,-.151,h-.161),(.189,.151,h-.161),.013,m.alloy)
    p.rod((.189,0,h-.161),(.429,0,h-.215),.026,m.black)
    p.turn((x,0,h),(0,0,1),[(-.153,.103),(-.12,.142),(-.067,.158),(.018,.155),
                             (.071,.143),(.108,.118),(.141,.065),(.148,.021)],m.white,40)
    for offset,span,radius,mat in ((-.041,.081,.162,m.ink),(-.026,.052,.165,m.black),
                                   (.048,.017,.155,m.accent),(-.072,.014,.158,m.paint)):
        p.loft([[(x+radius*cos(a),radius*sin(a),h+offset+z+.019*(1-cos(a)))
                 for a in ((2*u-1)*1.57 for u in steps(40))]
                for z in (0,span)],mat,closed=False,caps=False)
    p.turn((.038,0,h-.082),(1,0,.24),[(0,.047),(.028,.039)],m.white,24)
    for s in (-1,1):
        p.rod((x,s*.152,h+.014),(x,s*.167,h+.014),.018,m.alloy,16)
    p.link(scene)

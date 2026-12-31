"""Shared mechanics and wheel openings for Volante RS and Mirage LM."""
from math import cos, sin, sqrt, tau, pi
from pathlib import Path
from runpy import run_path


_here=Path(__file__).parent
_geo=run_path(str(_here/'race_vela.py'))
parts=_geo['_parts']
Part, Finishes, steps, wheel=(parts[k] for k in ('Part','Finishes','steps','wheel'))
shell,loft,foil=(_geo[k] for k in ('_shell','_loft','_foil'))


def _frame(scene,m,low):
    p=Part('Undertray, cradles and inner arches')
    p.box((0,0,.115),(4.396,1.05,.043),m.ink,.015,axis=2,radius=.173,n=4)
    for f in (-1,1):
        x=f*1.38
        p.rod((x,-.763,.34),(x,.763,.34),.043,m.black,16)
        p.box((x,0,.271),(.375,.872,.147),m.black,.041)
        p.box((x+.611*f,0,.235),(.198,1.276,.116),m.black,.027)
        for s in (-1,1):
            p.box((x,s*.459,.373),(.919,.056,.523 if low else .646),
                  m.black,.024,axis=1,radius=.164,n=4)
            p.rod((x-.378,s*.468,.233),(x+.561,s*.468,.233),.036,m.alloy)
            p.rod((x,s*.524,.206),(x,s*.442,.536),.032,m.alloy)
            for k in (-1,1):
                p.rod((x+.26*k,s*.406,.18),(x,s*.652,.211),.017,m.black)
                p.rod((x+.185*k,s*.41,.38),(x,s*.59,.422),.014,m.alloy)
            p.hose([(x+.046*cos(10*pi*t),s*(.519-.062*t+.046*sin(10*pi*t)),.337+.194*t)
                    for t in steps(48)],.006,m.accent,7)
            p.hose([(x-.392,s*.472,.33),(x-.208,s*.472,.524),(x-.127,s*.474,.574),
                    (x+.182,s*.473,.581),(x+.349,s*.466,.469)],.019,m.alloy)
            p.hose([(x+.067*f,s*.479,.353),(x+.249*f,s*.464,.415),
                    (x+.371*f,s*.479,.351),(x+.472*f,s*.588,.274),
                    (x+.583*f,s*(.441 if low else .629),.361 if low else .43)],.009,m.accent,7)
    p.link(scene)


def _arches(scene,m):
    for x in (-1.38,1.38):
        for s in (-1,1):
            group=('CornerL' if s<0 else 'CornerR') if x>0 else 'Body'
            p=Part('Rolled arch lip '+str(x)+' '+str(s),group)
            rows=[]
            for t in steps(52):
                a=-.21+t*(pi+.42)
                rows.append([(x+r*cos(a),s*y,.34+r*sin(a)+.044*max(0.,sin(a))) for y,r in
                             ((.569,.388),(.943,.388),(.972,.39),(.983,.4),
                              (.983,.408),(.974,.412),(.948,.411),(.564,.411))])
            p.loft(rows,m.ink,flip=s>0)
            p.hose([r[4] for r in rows],.006,m.accent)
            for row in rows[3::6]:
                xx,y,z=row[4]
                p.rod((xx,y,z),(xx,y+.009*s,z),.006,m.alloy,8)
            p.link(scene)


def pod(scene,m,s,stations,front,low):
    """Sweep a rolled fender. Return along the inner tyre house above the tread."""
    group=('CornerL' if s<0 else 'CornerR') if front else 'Body'
    p=Part('Shaped wing '+str(s)+' '+str(front),group)
    rows=[]
    for x,w,h,inside,floor in loft(stations,9):
        d=abs(abs(x)-1.38)
        # Carry the throat into the vertical side of the opening before
        # returning to the sill so the folded lip still clears the tread.
        b=.34+.437*sqrt(max(0.,1.-(d/.393)**2)) if d<.424 else floor
        h=max(h,b+.048)
        q=min(.112,.52*(h-b))
        row=[(inside,floor),(inside,h-min(.077,.71*(h-floor))),
             (inside+.019,h-.019),(inside+.059,h-.003),
             (w-.159,h),(w-.081,h-.004),(w-.032,h-.019),(w-.008,h-q*.66),
             (w,h-q),(w,b+.019),(w-.008,b+.006),(w-.045,b),
             (w-.082,b+.009),(.561 if low else .575,b+.012)]
        rows.append([(x,s*y,z) for y,z in row])
    p.loft(rows,m.paint,flip=s<0)
    p.link(scene)


def _cabin(scene,m,low):
    p=Part('Safety cage, seat and controls')
    h=1.011 if low else 1.219
    y=-.177 if low else -.324
    w=.392 if low else .618
    p.box((0,0,h-.524),(1.218,w*2,.141),m.black,.047)
    p.box((.498,0,h-.437),(.311,w*1.911,.168),m.ink,.044)
    p.box((-.192,y,h-.274),(.222,.309 if low else .42,.374),m.ink,.057)
    for s in (-1,1):
        p.box((-.096,y+.068*s,h-.246),(.044,.045,.244),m.accent,.014)
        p.hose([(.629,s*w,h-.456),(.164,s*w*.891,h-.079),(-.388,s*w*.858,h-.071),
                (-.632,s*w,h-.499)],.021,m.alloy)
        p.rod((-.615,w*s,h-.434),(-.44,-s*w*.86,h-.088),.021,m.alloy)
    p.rod((.469,y,h-.442),(.236,y,h-.326),.041,m.black)
    p.hose([(.236-.052*sin(t*tau),y+.128*cos(t*tau),h-.326+.112*sin(t*tau))
            for t in steps(28)],.016,m.ink)
    p.rod((.236,y-.133,h-.326),(.236,y+.133,h-.326),.016,m.black)
    p.link(scene)


def complete(scene,m,low):
    _frame(scene,m,low)
    _arches(scene,m)
    _cabin(scene,m,low)
    x,y,z=(2.226,.746,.45) if low else (2.332,.622,.541)
    pivots=dict(CornerL=(1.61,-.763,.56),CornerR=(1.61,.763,.56),
                LampL=(x,-y,z),LampR=(x,y,z),Lip=(2.138,0,.085))
    for key in ('FL','FR','RL','RR'):
        pos=(1.38 if key[0]=='F' else -1.38,-.84 if key[1]=='L' else .84,.34)
        pivots['Wheel'+key]=pos
        wheel(scene,m,'Wheel'+key,pos,.34,.305)
    return {'pivots':pivots,'deform':run_path(str(_here/'race_cup.py'))['_deform']}

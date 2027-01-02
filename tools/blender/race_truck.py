"""Shared hardpoints for TrackLab's European circuit trucks. SI, +X nose."""
from math import cos, sin, tau, pi, sqrt
from pathlib import Path
from runpy import run_path


_here = Path(__file__).parent
parts = run_path(str(_here/'race_parts.py'))
Part, Finishes, steps, wheel = (parts[k] for k in ('Part','Finishes','steps','wheel'))
kits = run_path(str(_here/'Trucks/cabs.py'))['KITS']


def crown(scene,m,model):
    """Reuse the compound curves of the approved crown and rear fairing."""
    p = Part(model+' formed roof')
    rows = []
    for depth,w,b,h in kits[model][0][1]:
        half = [(0,1),(.48,.993),(.76,.963),(.914,.878),(.986,.693),
                (1,.417),(.995,.112),(.954,.015),(.772,0),(0,0)]
        ring = half+[(-y,t) for y,t in reversed(half[1:-1])]
        rows.append([(-depth,y*w/2,b+t*(h-b)) for y,t in ring])
    p.loft(rows,m.paint)
    if model=='Boreal':
        # The HX fairing curls into the service deck. Carry the curved
        # shading over the end cap through subdivision, past the deck line.
        p.smooth[-1] = True
    mod = p.link(scene).modifiers.new('Rolled seams','SUBSURF')
    mod.levels = mod.render_levels = 2


def chassis(scene,m,streamlined):
    p = Part('Riveted frame, drivetrain and steering')
    for s in (-1,1):
        p.box((0,s*.479,.546),(5.618,.148,.306),m.black,.014)
        for i in range(-10,11):
            p.rod((i*.258,s*.547,.604),(i*.258,s*.572,.604),.015,m.alloy,6)
    for x in (-2.718,-2.16,-1.312,-.444,.441,1.311,2.184,2.719):
        p.box((x,0,.554),(.152,.984,.208),m.black,.019)
    p.turn((-1.85,0,.508),(0,1,0),[(-.232,.105),(-.116,.194),(0,.213),
                                   (.116,.194),(.232,.105)],m.black,24)
    p.rod((-1.85,0,.51),(1.541,0,.626),.087,m.alloy,16)
    for x in (-1.85,1.85):
        p.rod((x,-.835,.50),(x,.835,.50),.073,m.black,18)
        for s in (-1,1):
            p.rod((x,s*.759,.50),(x+.213,s*.521,.859),.036,m.alloy)
            p.rod((x-.061,s*.704,.46),(x-.166,s*.514,.69),.022,m.rim)
            for i in range(3):
                p.hose([(x+.61*(2*t-1),s*.55,.457+i*.028+.186*(2*t-1)**2)
                        for t in steps(16)],.018,m.black)
            p.rod((x-.62,s*.55,.71),(x+.62,s*.55,.71),.029,m.alloy)
    p.box((1.574,0,.878),(1.712,1.078,.549),m.black,.05)
    for s in (-1,1):
        p.rod((1.461,s*.461,1.067),(2.744,s*.576,.441),.034,m.alloy)
        p.rod((2.413,s*.562,.759),(2.759,s*.926,.733),.039,m.black)
        p.rod((2.744,s*.652,.699),(2.811,s*1.082,.441),.037,m.alloy)
        p.hose([(2.673,s*.601,.898),(2.799,s*.688,.68),
                (2.841,s*.845,.627),(2.812,s*.958,.533)],.013,m.rubber)
        p.box((2.718,s*.486,.538),(.221,.227,.259),m.alloy,.027)
    p.box((2.667,0,.795 if streamlined else .839),(.143,1.322,.674),m.ink,.023)
    for j in range(14):
        p.rod((2.748,-.641,.562+.037*j),(2.748,.641,.562+.037*j),.008,m.alloy,5)
    p.link(scene)
    for s in (-1,1):
        for x in (-1.85,1.85):
            group = ('CornerL' if s<0 else 'CornerR') if x>0 else 'Body'
            a = Part('Wheel brow '+str(x)+' '+str(s),group)
            def point(t,r,u):
                phase=-.234+(pi+.468)*t
                # Lift the rolled lip, trim and rivets together. Keep
                # both ends at the original mudguard mounting points.
                rise = (.046 if streamlined else .062)*max(0.,sin(phase))**2
                if x>0:
                    # Follow the full front bump arc and roll the crown under the cab.
                    rise = .098-.24*max(0.,r-.56)
                return x+r*cos(phase),u*s,.5+r*sin(phase)+rise
            a.loft([[point(t,r,u) for u,r in
                     ((.741,.555),(.747,.592),(.77,.612),(1.15,.612),
                      (1.183,.604),(1.195,.584),(1.195,.551),(1.18,.552),
                      (1.164,.588),(.775,.588),(.762,.558))] for t in steps(52)],
                   m.paint,flip=s<0)
            a.hose([point(t,.576,1.193) for t in steps(48)],.013,m.accent)
            for i in range(1,11):
                a.rod(point(i/11,.562,1.194),point(i/11,.562,1.203),.008,m.rim,6)
            a.box((x-.578,s*.98,.304),(.027,.43,.306),m.rubber,.008)
            if x>0 and streamlined:
                # The HX sweeps the skin towards its lower projector pods.
                a.loft([[(x0,y*s,z) for y,z in
                         ((.649,.153),(1.105,.153),(1.154,.18),(1.172,.271),
                          (1.162,h-.111),(1.106,h-.021),(1.001,h),(.642,h-.006))]
                        for x0,h in ((2.422,1.176),(2.488,1.211),(2.637,1.159),
                                     (2.841,1.018),(2.918,.893))],m.paint,flip=s<0)
                for j in range(4):
                    a.box((2.554,s*1.164,.417+.092*j),(.181,.032,.054),m.black,.014)
            elif x>0:
                a.box((2.674,s*.934,.66),(.489,.457,.992),m.paint,.046,axis=2,radius=.087)
                a.box((2.793,s*.854,1.007),(.23,.619,.209),m.paint,.037)
                for j in range(3):
                    a.box((2.534,s*1.163,.495+.091*j),(.127,.023,.042),m.black,.008)
            elif streamlined:
                a.box((-2.66,s*.922,.597),(.461,.487,.851),m.paint,.046)
            a.link(scene)


def glass(scene,m,front,top,back,belt,height,model):
    p=Part('Cab cell, windscreen and restraints')
    def wind(u,t,d=0):
        return front+(top-front)*t+.081*(1-u*u)+d,u*(1.039-.087*t),belt+(height-belt)*t
    p.loft([[wind(2*u-1,t) for u in steps(32)] for t in steps(14)],
           m.glass,closed=False,caps=False)
    for t in (.018,.969):
        p.hose([wind(2*u-1,t) for u in steps(32)],.024,m.ink)
    p.loft([[wind((2*u-1)*.971,t,.008) for u in steps(32)] for t in (.765,.98)],
           m.black,closed=False,caps=False)
    p.text(model,m.white,lambda u,v:wind(1.12*u,.84+.093*v,.015))
    for s in (-1,1):
        p.wipers().hose([wind(.854*s-.802*s*t,.122+.062*t,.037) for t in steps(16)],.011,m.ink)
        p.rod(wind(s,0),wind(s,1),.072,m.paint,14)
        p.rod(wind(.936*s,0),wind(.936*s,1),.021,m.black)
        def side(u,t):
            return back+(front-back+(top-front)*t)*u,s*(1.044-.087*t),belt+(height-belt)*t
        p.loft([[side(u,t) for u in steps(12)] for t in steps(12)],
               m.glass,closed=False,caps=False,flip=s>0)
        for t in (.024,.965):
            p.rod(side(0,t),side(1,t),.031,m.ink)
        for u in (0,.231):
            p.rod(side(u,0),side(u,1),.072 if u==0 else .039,m.paint if u==0 else m.black)
        p.rod(side(.052,.98),side(.813,.009),.03,m.alloy)
        mirror_x = (front+top)/2
        for t in (.192,.598):
            p.rod(wind(s,t),(mirror_x,s*1.249,belt+.424+(t-.345)*.637),.022,m.black)
        p.box((mirror_x,s*1.247,belt+.425),(.135,.182,.419),m.accent,.044,radius=.07,n=4)
        p.box((mirror_x-.068,s*1.247,belt+.425),(.012,.155,.38),m.black,.005,radius=.057)
        for dz,h in ((.055,.248),(-.127,.081)):
            p.box((mirror_x-.077,s*1.247,belt+.425+dz),(.008,.137,h),m.rim,.003,radius=.027)
        p.rod((back+.137,s*.814,belt-.031),(back+.152,-s*.816,height-.059),.041,m.alloy)
        p.rod((back+.149,s*.816,height-.061),(top-.126,s*.812,height-.061),.036,m.alloy)
    if model=='BOREAL HX':
        # The HX has a closed fairing. Kessel has its own window surround.
        p.box((back,0,(height+belt)/2),(.155,2.03,height-belt+.121),m.paint,.051)
        p.box((front-.532,0,belt+.038),(.475,1.88,.159),m.black,.063)
    else:
        p.box((front-.437,0,belt-.038),(.636,1.98,.159),m.black,.063)
    if scene.get('race_seated',False):
        run_path(str(_here/'race_driver.py'))['truck_seat'](p,m,'Boreal' if model=='BOREAL HX' else 'Kessel')
    else:
        p.box((back+.349,-.479,belt+.199),(.21,.536,.703),m.ink,.081)
        for j in (-1,1):
            p.box((back+.48,-.479+j*.204,belt+.398),(.218,.091,.18),m.ink,.038)
            p.box((back+.46,-.479+j*.091,belt+.159),(.034,.079,.394),m.accent,.014)
        p.rod((front-.392,-.479,belt),(front-.82,-.479,belt+.118),.044,m.black)
        p.hose([(front-.82-.083*sin(t*tau),-.479+.198*cos(t*tau),
                 belt+.118+.182*sin(t*tau)) for t in steps(28)],.018,m.ink)
        p.rod((front-.82,-.677,belt+.118),(front-.82,-.281,belt+.118),.018,m.black)
    p.link(scene)


def _deform(scene,crush,separated):
    """Kink the rail at the forward mount while keeping the arch clear."""
    for obj in scene.objects:
        group=obj.get('race_part')
        if group not in ('Body','Lip','LampL','CornerL'):
            continue
        if group=='Body' and not obj.name.startswith(('Riveted','Horizontal','Blade')):
            continue
        if group=='LampL':
            for slot in obj.material_slots:
                light=slot.material.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']
                if light.default_value>0:
                    failed=slot.material.copy()
                    bs=failed.node_tree.nodes['Principled BSDF'].inputs
                    bs['Emission Strength'].default_value=0
                    bs['Base Color'].default_value=(.014,.019,.022,1)
                    slot.material=failed
            for v in obj.data.vertices:
                x,y,z=v.co
                a=1.86*crush
                v.co.x=2.956-.974*crush+(x-2.956)*cos(a)+(y+.938)*sin(a)
                v.co.y=-.938-.287*crush+(y+.938)*cos(a)-(x-2.956)*sin(a)
                v.co.z-=.224*crush
        else:
            for v in obj.data.vertices:
                x,y,z=v.co
                if x<2.24 or y>.594 or z>1.47:
                    continue
                if obj.name.startswith(('Horizontal','Blade')):
                    # The grille slats share their carrier. Rotate them together
                    # around the good end instead of slicing through their core.
                    w=max(0,(.594-y)/1.31)
                    v.co.x-=crush*w*.89
                    v.co.y+=crush*w*.147
                    v.co.z-=crush*w*.28
                    continue
                q=min(1,(x-2.24)/.662)
                w=q*q*min(1,(.594-y)/1.17)*min(1,(1.47-z)/.461)
                ridge=max(0,1-abs(x-2.592+.206*y)/.128)
                fold=max(0,1-abs(x-2.327-.086*y)/.116)
                v.co.x-=crush*w*(.941-.103*ridge)
                v.co.y-=crush*w*(.161+.331*ridge-.153*fold)
                v.co.z=max(.021,z+crush*w*(.663*ridge-.382*fold-.21))
                if group=='Lip':
                    v.co.z=max(.015,v.co.z-.311*crush*w)
                if v.co.y<-.74:
                    v.co.x=max(v.co.x,1.85+sqrt(max(0,.532**2-(v.co.z-.5)**2)))
        obj.data.update()


def assemble(scene,m,streamlined):
    chassis(scene,m,streamlined)
    crown(scene,m,'Boreal' if streamlined else 'Kessel')
    h=.572 if streamlined else .489
    pivots=dict(CornerL=(2.314,-.958,.695),CornerR=(2.314,.958,.695),
                LampL=(2.956,-.938,h),LampR=(2.956,.938,h),Lip=(2.968,0,.158))
    for key in ('FL','FR','RL','RR'):
        pos=(1.85 if key[0]=='F' else -1.85,-1.008 if key[1]=='L' else 1.008,.5)
        pivots['Wheel'+key]=pos
        wheel(scene,m,'Wheel'+key,pos,.50,.367,truck=True)
    return {'pivots':pivots,'deform':_deform}

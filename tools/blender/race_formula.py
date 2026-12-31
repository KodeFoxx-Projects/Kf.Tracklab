"""Shared open-wheel suspension, brakes and helmet. SI, +X nose, Z up."""
from math import cos, sin, tau, pi, sqrt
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


def _take_section(obj,select):
    """Remove one load-bearing mesh island, keeping its ordered loft stations."""
    import bmesh
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    try:
        sections=[]
        visited=set()
        for v in bm.verts:
            if v in visited:
                continue
            group={v}
            queue=[v]
            while queue:
                a=queue.pop()
                for edge in a.link_edges:
                    b=edge.other_vert(a)
                    if b not in group:
                        group.add(b)
                        queue.append(b)
            visited.update(group)
            if select(group):
                sections.append(sorted(group,key=lambda p:p.index))
        if len(sections)!=1:
            raise ValueError(f'{obj.name} has {len(sections)} matching sections')
        result=[v.co.copy() for v in sections[0]]
        bmesh.ops.delete(bm,geom=sections[0],context='VERTS')
        bm.to_mesh(obj.data)
    finally:
        bm.free()
    obj.data.update()
    return result


def _link_failure(scene,m,model,lost):
    """Open the forward upper arm between its original chassis and upright joints."""
    classic=model=='Montier'
    vela=model=='Vela'
    def arm(group):
        x,y,z=zip(*(v.co for v in group))
        return min(x)>1.65 and max(x)>1.94 and max(y)<-.04 and min(y)<-.59 and (
            max(y)-min(y)>.41 and min(z)>.279)
    obj,=[o for o in scene.objects if 'wishbones' in o.name.lower()]
    raw=_take_section(obj,arm)
    width=12
    start=sum(raw[:width],Vector())/width
    end=sum(raw[-width:],Vector())/width
    if start.y<end.y:
        start,end=end,start
    p=Part('Fractured upper wishbone and safety tether')
    if classic:
        # The cheek can leave the car, the clevis stays on the steel hoop.
        p.rod((1.881,-.216,.468),start,.026,m.black)
        p.rod((1.883,-.193,.271),start,.017,m.alloy)
        p.rod(start,(2.034,-.131,.288),.017,m.black)
    for dx in (-.032,.032):
        p.box(start+Vector((dx,-.024,0)),(.008,.102,.049),m.black,.003)
    p.rod(start+Vector((-.043,-.043,0)),start+Vector((.043,-.043,0)),.011,m.alloy,8)
    p.rod(start+Vector((.042,-.043,0)),start+Vector((.05,-.043,0)),.016,m.rim,6)
    axis=(end-start).normalized()
    u=Vector((1.,0.,0.))
    u=(u-axis*u.dot(axis)).normalized()
    v=axis.cross(u)
    waist=start.lerp(end,.53)
    if lost:
        a=waist+u*.073+v*.143-axis*.047
        b=waist-u*.061-v*.033+axis*.022
    else:
        a=waist+u*.038+v*.058-axis*.02
        b=waist+u*.006+v*.013+axis*.011
    # Keep the pultruded section at both anchors. The torn carbon edge
    # delaminates into a few thin bundles. The older metal tube necks in.
    for sign,root,break_at in ((1,start,a),(-1,end,b)):
        line=(break_at-root).normalized()
        ra,rb=(.014,.014) if classic else ((.036,.012) if vela else (.019,.019))
        lip=[]
        for i in range(20):
            angle=tau*i/20
            offset=u*ra*cos(angle)+v*rb*sin(angle)
            jag=.013*cos(3*angle+sign)+.006*sin(7*angle+.7)
            lip.append((offset,jag*(.48 if classic else 1.)))
        rows=[]
        for f,scale in ((0.,.86),(.145,1.),(.78,.93),(.9,.89),(.96,.76),(1.,.89)):
            turn=max(0.,f-.78)/.22
            centre=root.lerp(break_at,f)+v*(sign*.011*turn*(1.-turn))
            rows.append([centre+scale*d+line*j*turn*turn for d,j in lip])
        p.loft(rows,m.alloy if classic else m.black,caps=False,flip=sign<0)
        inner=[[r-d*.167 for r,(d,j) in zip(row,lip)] for row in rows[-3:]]
        p.loft(inner,m.ink,flip=sign>0,caps=False)
        p.loft([rows[-1],inner[-1]],m.rim if classic else m.ply,caps=False,flip=sign<0)
        p.loft([inner[0],rows[-3]],m.ink,caps=False,flip=sign<0)
        p.rod(root,root.lerp(break_at,.18),.018,m.black)
        p.rod(root.lerp(break_at,.113),root.lerp(break_at,.148),.019,m.alloy)
        if not classic:
            for i in (0,2,4,5,9,12,17):
                base=rows[-1][i]
                drift=.023+.017*sin(17*i+sign)
                p.loft([[base+t*line*drift+v*(.012*t*t*sin(12*i))+u*w*(1.-t*.87)
                         for w in (-.0016,.0016)] for t in (0.,.58,1.)],
                       m.ply if i%2 else m.tow,caps=False,closed=False)
    # A separate retained safety strap continues past the parted fairing.
    p.hose([start.lerp(end,t)+u*.022-v*((.078 if lost else .049)*sin(pi*t))
            for t in steps(16)],.006,m.ink,8)
    for t in (.1,.902):
        anchor=start.lerp(end,t)+u*.022-v*((.078 if lost else .049)*sin(pi*t))
        p.rod(anchor-axis*.011,anchor+axis*.011,.0085,m.alloy)
    p.link(scene)
    return 40


def _broken_flap(scene,m,wing,vela):
    """Unzip the top incidence flap inboard of the outer stay. Both halves
    keep the actual pressure/suction curves, with webs between the skins."""
    def upper(group):
        return len(group)>=26*20 and all(wing.data.materials[f.material_index]==m.accent
            for v in group for f in v.link_faces)
    raw=_take_section(wing,upper)
    if len(raw)%26:
        raise ValueError('Unexpected front wing airfoil section')
    rows=[raw[k:k+26] for k in range(0,len(raw),26)]
    k=13 if vela else 15
    p=Part('Split upper flap and spar','CornerL')
    for s,half in ((1,rows[:k+1]),(-1,rows[k+1:])):
        paths=[]
        for j,row in enumerate(half):
            d=(len(half)-j-1 if s>0 else j)
            twist=max(0.,1.-d/(5 if vela else 4))**1.5
            changed=[]
            for i,pnt in enumerate(row):
                t=min(i,25-i)/12
                dy=.019*sin(9*t)+.006*sin(26*t)+(.017 if vela else -.051)*(t-.5)
                rise=(.054+.069*t) if vela else (.035+.054*(1.-t))
                shift=Vector((-.024*s*t,dy+s*.009,rise if s>0 else -.028*t))
                changed.append(pnt+twist*shift)
            paths.append(changed)
        rim=paths[-1] if s>0 else paths[0]
        start=len(p.points)+(len(paths)-1)*26*(s<0)
        p.loft(paths,m.accent,caps=False)
        p._face(tuple(range(start,start+26))[::-s],m.accent,False)
        depth=Vector((0,s*.012,0))
        centre=[(rim[i]+rim[25-i])*.5 for i in range(13)]
        inset=[v.lerp(centre[min(i,25-i)],.27) for i,v in enumerate(rim)]
        p.loft([rim,inset],m.ply,caps=False,flip=s<0)
        inside=[v+depth for v in inset]
        p.loft([inset,inside],m.tow,caps=False,flip=s<0)
        p.loft([[inside[i],inside[25-i]] for i in range(13)],m.ink,
               closed=False,caps=False,flip=s<0)
        for i in (2,4,5,7,9):
            p.loft([[row[i],row[25-i]] for row in (inset,inside)],m.ply,
                   closed=False,caps=False)
        for i in (2,6,9,10,15,21):
            p.loft([[rim[i]+Vector((dx*(1.-.86*t),-s*t*(.014+.009*sin(2*i)),.007*t*t*sin(5*i)))
                     for dx in (-.0012,.0012)] for t in (0.,.5,1.)],
                   m.ply,closed=False,caps=False)
    p.link(scene)
    return 52


def _wing_root(scene,m,vela):
    """The central fastener rips out. Part of the inboard spar and a folded
    blade are still trapped under the second anchor in the carbon prow."""
    p=Part('Sheared wing root and box spar')
    x=2.394 if vela else 2.44
    end=.48 if vela else .407
    fore=x+.146
    # Captive mounts on the lower face of the cone.
    for j in (0,1):
        a=(x-.062*j,-.071,.216+.012*j)
        b=(x+.051-.132*j,-.17,.109+.041*j)
        p.rod(a,b,.021,m.black)
        p.rod(a,Vector(a).lerp(Vector(b),.39),.025,m.alloy)
    rows=[]
    for t in steps(26):
        fold=max(0.,(t-.43)/.57)
        y=-.069-(end-.069)*t
        z=.098+.026*t+(.093 if vela else .035)*fold-.073*fold**4
        line=[]
        for i in range(34):
            a=pi*min(i,33-i)/16
            u=.5-.5*cos(a)
            ripple=.025*sin(u*11)+.008*cos(u*47)+.067*u
            depth=.073*(.88*sqrt(u)*(1-u)+.043)
            line.append(Vector((fore-.267*u-(.018 if vela else .102)*fold,
                                y+fold**5*ripple,z+.036*u+(1 if i<17 else -1)*depth+
                                fold*(u-.5)*(.18 if vela else .115))))
        rows.append(line)
    p.loft(rows,m.black,caps=False)
    p._face(tuple(range(34))[::-1],m.black,False)
    edge=rows[-1]
    core=[v.lerp(edge[33-i],.168) for i,v in enumerate(edge)]
    p.loft([edge,core],m.ply,caps=False)
    p.loft([core,rows[-3]],m.tow,caps=False)
    p.loft([[rows[-3][i],rows[-3][33-i]] for i in range(17)],m.ink,closed=False,caps=False)
    for i in (3,6,9,13):
        p.loft([[r[i],r[33-i]] for r in (rows[-3],core)],m.ply,caps=False,closed=False)
    p.hose([r[2] for r in rows[:23]],.0029,m.accent)
    p.hose([rows[-4][8],core[8],core[8]+Vector((.037,-.051,.019)),
            core[8]+Vector((.047,-.067,.061))],.006,m.alloy,8)
    # A severed stay still follows the main spar.
    p.hose([rows[9][7],rows[9][7]+Vector((-.006,0,.057)),
            rows[9][7]+Vector((-.021,-.042,.092))],.007,m.alloy)
    for i in (1,4,7,9,11,12,16,19,23,26,29):
        d=Vector((.008*sin(i*3),-.021-.014*cos(i*4),.012*sin(i)))
        p.loft([[edge[i]+t*d+Vector((w*(1.-t*.86),0,.007*t*t))
                 for w in (-.0016,.0016)] for t in (0.,.61,1.)],
               m.ply,closed=False,caps=False)
    return p.link(scene)


def _waterbox(scene,m):
    """The rolled aluminium nose panels release around the water pipes."""
    p=Part('Montier | Crushed radiator side tank')
    rows=[]
    for t in steps(22):
        rib=max(0.,1.-abs(t-.56)*6.)
        x=2.264-.044*rib
        z=.216+.238*t
        rows.append([(x+u,-.117-d,z) for u,d in
                     ((-.071,.016),(-.045,.056),(.022,.058),(.039,.039),(.04,0.),(-.06,0.))])
    p.loft(rows,m.black)
    for j in range(17):
        t=j/16
        p.hose([(2.254,-.112,.233+t*.211),(2.218-max(0.,1.-abs(t-.56)*6)*.038,
                -.168,.229+t*.208),(2.149,-.167,.241+t*.212)],.003,m.alloy,5)
    for z in (.248,.403):
        p.box((2.179,-.152,z),(.096,.081,.017),m.black,.003)
        p.rod((2.164,-.187,z),(2.164,-.201,z),.008,m.rim,6)
    p.hose([(1.89,-.214,.427),(2.04,-.238,.446),(2.113,-.217,.416),
            (2.169,-.161,.409),(2.193,-.16,.393)],.021,m.ink,12)
    p.rod((2.145,-.179,.413),(2.158,-.169,.411),.023,m.rim,12)
    p.hose([(2.207,-.134,.236),(2.179,-.179,.193),(2.134,-.198,.161),
            (2.074,-.241,.132),(2.018,-.226,.164)],.016,m.alloy)
    p.rod((2.018,-.226,.164),(1.916,-.186,.292),.014,m.black)
    return p.link(scene)


def damage(scene,model,lost,split,rub,materials):
    """Original open-wheel damage poses. The front lamp slots are endplates
    or a radiator surround. There are no glass fragments or light emitters."""
    import bpy
    from types import SimpleNamespace
    m=SimpleNamespace(**{key:bpy.data.materials[name] for key,name in (
        ('paint','Body paint'),('accent','Team accents'),('black','Gunmetal'),
        ('ink','Fibre and seals'),('rim','Machined lip'),('alloy','Brushed alloy'))})
    m.ply,m.tow=materials[:2]
    vela=model=='Vela'
    classic=model=='Montier'
    wing,=[o for o in scene.objects if o.get('race_part')=='CornerL']
    end,=[o for o in scene.objects if o.get('race_part')=='LampL']
    def mark(obj,mat,p,n,d,length,width,seed):
        slots={i for i,f in enumerate(obj.data.materials) if f in mat}
        return rub(scene,[(obj,slots)],Vector(p),Vector(n),Vector(d),
                   length,width,obj['race_part'],seed,chips=True)
    cuts=_link_failure(scene,m,model,lost)
    streaks=0
    if classic:
        if lost:
            _waterbox(scene,m)
            body=scene.objects['Rolled alloy monocoque and cockpit']
            streaks+=mark(body,(m.paint,),(1.762,-.302,.479),(0,-1,.18),(1,0,-.243),.276,.124,171)
        else:
            slots={i for i,f in enumerate(wing.data.materials) if f==m.paint}
            cuts+=split(wing,slots,Vector((2.145,-.287,.42)),Vector((.27,-1,.36)),
                        Vector((1,0,-.25)),.166,.084,.5,173,lined=True,group='CornerL')
            streaks+=mark(wing,(m.paint,),(2.111,-.323,.333),(.38,-1,.04),(1,0,-.244),.347,.109,129)
            streaks+=mark(end,(m.rim,),(2.328,-.19,.347),(.98,-.27,.12),(0,0,1),.124,.016,55)
    elif lost:
        remnant=_wing_root(scene,m,vela)
        body=scene.objects['Vela | Survival cell and prow' if vela else 'Carbon delta floor and monocoque']
        streaks+=mark(body,(m.paint,),(2.255,-.117,.273),(.11,-1,.33),(1,0,-.26),.441,.072,163)
        streaks+=mark(remnant,(m.black,),(2.388,-.247,.137),(.63,-.44,1),(.26,1,0),.244,.087,74)
        cuts+=34
    else:
        cuts+=_broken_flap(scene,m,wing,vela)
        centre=(2.18,-.909,.372) if vela else (2.305,-.971,.364)
        streaks+=mark(end,(m.paint,),centre,(.043,-1,.065),(1,0,-.43),.247,.067,153)
        centre=(2.405,-.572,.165) if vela else (2.37,-.599,.219)
        streaks+=mark(wing,(m.black,m.paint),centre,(.61,-.27,1),(.16,1,.05),.349,.109,133)
    return cuts,streaks

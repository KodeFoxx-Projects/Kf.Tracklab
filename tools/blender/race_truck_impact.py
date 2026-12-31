"""Front coolers, unsprung gear and torn fixings for the three circuit trucks."""
from math import cos, sin, tau
from pathlib import Path
from runpy import run_path

import bpy
import numpy as np
from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']


def remnants(scene):
    """Fixed axle ends. These attach at the wheel pivots but never spin or steer."""
    steel = finish('Forged links',(.109,.126,.142),.71,.47)
    raw = finish('Spalled alloy',(.42,.427,.401),.79,.37)
    rubber = finish('Stripped conduit',(.013,.014,.017),.09,.69)
    brass = finish('Hose ferrule',(.42,.201,.06),.76,.47)
    parts = {}
    for corner in ('FL','FR','RL','RR'):
        p = Part('Remnant'+corner)
        s = -1 if corner[1]=='L' else 1
        x = 1.85 if corner[0]=='F' else -1.85
        axle = Vector((x,s*.795,.50))
        axis = Vector((.109 if x>0 else -.072,s,-.147)).normalized()
        # The axle tube on each frame terminates at the same .835 m station.
        p.turn(axle,axis,[(0,.089),(.067,.093),(.082,.117),(.129,.124),
                           (.144,.104),(.152,.091)],steel,24)
        p.turn(axle,axis,[(.136,.119),(.142,.147),(.164,.148),(.169,.14),
                           (.169,.096),(.171,.086)],raw,24)
        p.turn(axle,axis,[(.167,.088),(.181,.087),(.187,.075),(.185,.047)],rubber,24)
        p.turn(axle,axis,[(.177,.045),(.219,.043),(.225,.038)],steel,20)
        p.turn(axle,axis,[(.218,.041),(.224,.041),(.227,.033),(.226,.016)],raw,12)
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        # Recessed bores, two remaining studs and broken stud tips.
        for i in range(10):
            a = tau*i/10
            vec = u*cos(a)+v*sin(a)
            bolt = axle+vec*.119
            p.turn(bolt,axis,[(.166,.017),(.171,.016),(.173,.011)],rubber,10)
            if i in (0,2,3,7,9):
                p.turn(bolt,axis,[(.17,.010),(.215 if i in (0,7) else .178,.009)],steel,8)
        # The lower shoe has torn away. A curved pressed dust shield stays
        # on the housing with its return and a single ragged break.
        rows = []
        for i in range(25):
            a = -.63+3.99*i/24
            n = Vector((cos(a),0,sin(a)))
            d = max(0.,(i-18)/6)
            rows.append([axle+n*r+axis*(t+d*d*.064) for t,r in
                         ((.064,.091),(.097,.184),(.098,.226),(.124,.231),
                          (.128,.226),(.116,.221),(.106,.182),(.07,.091))])
        p.loft(rows,steel,flip=s<0)
        p.rod((x-.249,s*.706,.54),(x-.093,s*.898,.495),.029,steel)
        if x>0:
            p.rod((x-.32,s*.518,.473),(x-.249,s*.711,.539),.023,raw)
            p.rod((x+.05,s*.88,.373),(x+.038,s*.86,.628),.028,raw,16)
        else:
            for j in range(14):
                off = (.046*u*cos(tau*j/14)+.046*v*sin(tau*j/14))
                p.rod(axle+axis*.187+off,axle+axis*.22+off,.004,raw,5)
        # Air actuator and severed flexible supply at the brake backplate.
        p.turn((x-.221,s*.673,.53),(0,s,0),[(0,.043),(.015,.071),(.064,.074),
                                           (.068,.079),(.105,.078),(.126,.044)],steel,16)
        p.turn((x-.221,s*.673,.53),(0,s,0),[(.064,.08),(.072,.08)],raw,16)
        p.hose([(x-.22,s*.763,.501),(x-.268,s*.792,.443),(x-.276,s*.852,.369),
                (x-.261,s*.877,.313),(x-.219,s*.881,.268)],.011,rubber,8)
        p.rod((x-.231,s*.881,.281),(x-.209,s*.883,.257),.015,brass,6)
        parts[corner] = p.link(scene)
    return parts


def _stations(tris,axis,stops,halves):
    # Always clip each interval against the source triangles. Repeatedly
    # clipping a long radiator rod would carry its diagonals into every row.
    lo,hi = tris[:,:,axis].min(axis=1),tris[:,:,axis].max(axis=1)
    out = []
    for a,b in zip((-np.inf,*stops),(*stops,np.inf)):
        section = tris[(hi>=a)&(lo<b)]
        if len(section) and np.isfinite(a):
            section[:,:,axis] -= a
            _,section = halves(section,axis)
            section[:,:,axis] += a
        if len(section) and np.isfinite(b):
            section[:,:,axis] -= b
            section,_ = halves(section,axis)
            section[:,:,axis] += b
        out.append(section)
    return np.concatenate(out)


def fold(faces,model,mat,severe,right,halves):
    """Buckle full-width bars only after restoring the centre seam triangles."""
    iron = model=='Ironvale'
    threshold = 2.765 if iron else 2.708
    selected = (faces[:,:,0].min(axis=1)>threshold)&(faces[:,:,1].max(axis=1)<1.555)
    if not iron:
        width,height = (.72,1.244) if model=='Kessel' else (.774,.98)
        selected &= (abs(faces[:,:,2]).max(axis=1)<=width)&(faces[:,:,1].max(axis=1)<height)
    if not selected.any():
        return faces
    outer = faces[selected].copy()
    outward = 1 if right else -1
    outer[:,:,2] *= outward
    panel = _stations(outer,2,(.151,.208,.27,.325,.372,.423,.466,.504,.552,
                             .619,.672,.727,.816,.911,.956,1.076),halves)
    # The outer grille bars split above the shoulder. Keep the end of the
    # torn blade kicked forward and the root on its original mounting strip.
    vertical = (model=='Ironvale' and mat=='Machined_lip') or (
        model=='Boreal' and mat=='Brushed_alloy')
    if vertical:
        outer = panel[:,:,2].min(axis=1)>.201
        bars = panel[outer]
        if len(bars):
            mid = .912 if iron else .534
            bars = _stations(bars,1,[mid+d for d in (-.148,-.078,-.027,.018,.079,.13)],halves)
            x,z,y = bars[:,:,:3].transpose(2,0,1).copy()
            mask = (y.mean(axis=1)>(.302 if iron else .398))&(x.mean(axis=1)>2.948)
            cut = (z.mean(axis=1)>mid-.026)&(z.mean(axis=1)<mid+.018)
            free = np.clip(1.-abs(z-mid)/.141,0,1)*mask[:,None]
            bars[:,:,0] += free*(.139 if severe else .067)
            bars[:,:,2] += free*np.sin(y*24+1.5)*(.057 if severe else .028)
            if severe:
                bars = bars[~(mask&cut)]
            panel = np.concatenate([panel[~outer],bars])
    x,z,y = panel[:,:,:3].transpose(2,0,1).copy()
    ymean = y.mean(axis=1)
    if model=='Kessel' and mat in ('Brushed_alloy','Gunmetal'):
        # Horizontal slats leave torn tabs on alternating rows.
        louvre = (x>2.96)&(y>.27)&(z<1.064)&(z>.351)
        row = np.rint((z-.404)/.139)
        hinge = .468+.085*np.sin(3.+row*1.77)
        tab = np.maximum(0,1.-abs(y-hinge)/.172)*louvre
        panel[:,:,0] += tab*(.113 if severe else .046)
        panel[:,:,1] -= tab*(.06 if severe else .024)
        if severe:
            broken = louvre.all(axis=1)&(abs(ymean-hinge.mean(axis=1))<.021)
            panel = panel[~broken]
            x,z,y = panel[:,:,:3].transpose(2,0,1).copy()
    amount = 1. if severe else .53
    y0 = .153 if iron else .181
    k = np.clip((y-y0)/(.868 if iron else .59),0,1)
    crush = k*(.302 if iron else .237)
    # A narrower local crease where the crush box meets the wrap-around.
    crease = np.maximum(0.,1.-abs(y-.486)/.146)
    corner = np.maximum(0.,1.-abs(y-.823)/.147)
    if not iron:
        # Keep the header and label attached to the fixed upper cab.
        amount *= np.clip(((1.183 if model=='Kessel' else .973)-z)/.232,0,1)
    panel[:,:,0] -= amount*(crush+.083*crease+.069*corner)
    panel[:,:,1] += amount*(.039*crease-.096*corner-.08*k)
    panel[:,:,2] += amount*(.09*corner-.031*k+.017*crease)
    panel[:,:,2] *= outward
    # Preserve the Ironvale rail's original ground-contact plane.
    if iron:
        panel[:,:,1] = np.maximum(panel[:,:,1],.112)
    else:
        panel[:,:,1] = np.maximum(panel[:,:,1],.119)
    a,b,c = panel[:,:,:3].astype(float).transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    lengths = np.linalg.norm(cross,axis=1)
    normals = cross/np.maximum(lengths[:,None],1.e-12)
    # Blend back the rolled edges away from the sheared crease.
    original = panel[:,:,3:]
    weight = np.where((corner+crease)>.15,.83,.44)
    bent = original*(1-weight[:,:,None])+normals[:,None,:]*weight[:,:,None]
    bent /= np.maximum(np.linalg.norm(bent,axis=2,keepdims=True),1.e-7)
    panel[:,:,3:] = np.where((y>y0)[:,:,None],bent,original)
    return np.concatenate([faces[~selected],panel[lengths>1.e-12]])


def damage(scene,model,severe,rub,materials):
    """Exposed crush can, bent lamp carrier and still-fastened brake duct."""
    iron = model=='Ironvale'
    nose = next(obj for obj in scene.objects if obj.name.startswith(('Plated','Horizontal','Blade')))
    skins = [(nose,set(range(len(nose.data.materials))))]
    x,y,z = (3.045,-.878,.376) if iron else (2.976,-.531,.487)
    streaks = rub(scene,skins,Vector((x,y,z)),Vector((1,-.005,0)),
                  Vector((0,-1,-.21)),.568,.126,'Body',18,chips=True)
    # Keep black transfer on the fixed edge, clear of the torn slats.
    if iron:
        streaks += rub(scene,skins,Vector((2.954,-.502,.857)),
                       Vector((1,0,.001)),Vector((0,-.06,-1)),.283,.048,'Body',101,chips=True)
    if not severe:
        brow = [(obj,{i for i,m in enumerate(obj.data.materials) if m.name=='Body paint'})
                for obj in scene.objects if obj.get('race_part')=='CornerL']
        streaks += rub(scene,brow,Vector((2.503,-1.136,.804)),Vector((.225,-1,.16)),
                       Vector((1,0,.37)),.46,.17,'CornerL',45,chips=True)
    p = Part('Splayed lamp carrier and rail ends')
    steel = bpy.data.materials['Gunmetal']
    raw = bpy.data.materials['Brushed alloy']
    dark = bpy.data.materials['Fibre and seals']
    # Pair of folded U sections bolted to the longitudinal rail. The far
    # flange tears near the last bolt rather than stretching into a sheet.
    strength = 1. if severe else .54
    height = .57 if iron else .491
    for j in (-1,1):
        rows = []
        for y,x,d in ((.475,2.573,0),(.635,2.632,.043),(.729,2.612,.079),
                      (.847,2.65,.037),(.915,2.633,.019),(1.004,2.67,.054)):
            cx,cz = x-.072*strength, height+j*.064-strength*d
            rows.append([(cx+dx,-y,cz+dz*j) for dx,dz in
                         ((-.078,0),(.011,0),(.011,.064),(-.016,.064),
                          (-.016,.058),(.003,.058),(.003,.008),(-.078,.008))])
        p.loft(rows,steel,flip=j<0,smooth=False)
        for u in (.634,.846):
            p.rod((2.56,-u,height+j*.088-.04),(2.67,-u,height+j*.088-.04),.019,raw,6)
    if severe:
        # A broken finned oil cooler, its stay and the upper lamp fixing.
        p.rod((2.492,-.496,.746),(2.579,-.633,.947),.024,steel,10)
        p.rod((2.573,-.606,.935),(2.573,-.644,.935),.033,raw,8)
        p.rod((2.573,-.637,.932),(2.573,-.657,.932),.016,steel,6)
        p.box((2.524,-.747,.783),(.116,.238,.224),dark,.018)
        for i in range(10):
            z = .694+.019*i
            p.hose([(2.585,-.649,z),(2.598,-.719,z+.011),
                    (2.587,-.771,z-.017),(2.586,-.846,z-.009)],
                   .0045,raw if i%4==0 else steel,6)
        p.hose([(2.492,-.749,.704),(2.476,-.861,.737),(2.49,-.927,.742),
                (2.514,-.988,.719),(2.526,-1.045,.591)],.018,dark)
        p.rod((2.526,-1.045,.591),(2.539,-1.065,.549),.025,materials[2],8)
        # One folded retainer remains on its upper screw. The lower tab
        # has torn through the fastener hole and peeled over the side rail.
        rows = []
        for x,y,z,d in ((2.612,.79,.854,.043),(2.622,.786,.813,.042),
                        (2.624,.788,.738,.043),(2.673,.808,.666,.041),
                        (2.709,.797,.585,.031),(2.693,.821,.553,.027)):
            rows.append([(x+a,-y+j*d,z+j*(.853-z)*.063)
                         for a,j in ((0,-1),(.009,-1),(.009,1),(0,1))])
        p.loft(rows,raw,smooth=False)
        p.rod((2.542,-.788,.828),(2.638,-.788,.828),.018,steel,6)
        # The detachable pod leaves a split socket and torn wire braid.
        p.hose([(2.563,-.498,.761),(2.59,-.613,.796),(2.619,-.767,.735),
                (2.639,-.883,.608),(2.675,-.945,.456),(2.66,-1.014,.378)],.012,dark)
        p.rod((2.66,-1.014,.38),(2.639,-1.042,.349),.021,steel,8)
        for j in (-1,1):
            p.hose([(2.64,-1.041,.349),(2.637+.009*j,-1.06,.323),
                    (2.63+.021*j,-1.058+.013*j,.292)],.003,materials[2],6)
    p.link(scene)
    return streaks

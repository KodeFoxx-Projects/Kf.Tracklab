"""Broken portal drives, radiator stays and bonded clips for the Ridgeback family."""
from math import cos, sin, tau
from pathlib import Path
from runpy import run_path

import bpy
import numpy as np
from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']
_stations = run_path(str(Path(__file__).with_name('race_truck_impact.py')))['_stations']


def remnants(scene):
    steel = finish('Forged links',(.109,.126,.142),.71,.47)
    raw = finish('Spalled alloy',(.42,.427,.401),.79,.37)
    rubber = finish('Stripped conduit',(.013,.014,.017),.09,.69)
    brass = finish('Pinion bronze',(.425,.223,.059),.69,.41)
    parts = {}
    for corner in ('FL','FR','RL','RR'):
        p = Part('Remnant'+corner)
        s = -1 if corner[1]=='L' else 1
        e = 1 if corner[0]=='F' else -1
        x = e*1.90
        axis = (0,s,0)
        def at(y,dx=0,dz=0):
            return Vector((x+e*dx,s*y,.84+dz))
        # The split reduction case hangs on the end of the fixed axle.
        p.turn(at(.60),axis,[(0,.056),(.055,.082),(.093,.113),(.174,.132),
                              (.204,.146),(.23,.155),(.248,.141),(.251,.116)],steel,32)
        p.turn(at(.679),axis,[(0,.106),(.011,.118),(.022,.118)],raw,26)
        p.turn(at(.806),axis,[(0,.137),(.006,.148),(.016,.148),(.019,.129)],raw,32)
        p.turn(at(.844),axis,[(0,.119),(.011,.114),(.012,.093)],rubber,30)
        for i in range(10):
            a = tau*(i+.22)/10
            pos = at(.808,.127*cos(a),.127*sin(a))
            p.rod(pos,pos+Vector((0,.042*s,0)),.013,steel,6)
            if i in (0,3,7):
                p.rod(pos,pos+Vector((0,.064*s,0)),.008,raw,8)
        # Broken teeth and the sheared sun shaft remain inside the ring gear.
        p.turn(at(.852),axis,[(0,.086),(.023,.084),(.028,.073),(.028,.057)],brass,24)
        for i in range(22):
            if i in (3,4,5,11,17,18):
                continue
            a = tau*i/22
            p.rod(at(.856,.086*cos(a),.086*sin(a)),at(.883,.086*cos(a),.086*sin(a)),
                  .009,brass,5)
        p.turn(at(.877),axis,[(0,.063),(.088,.064),(.108,.047),(.169,.047),
                              (.184,.037)],steel,24)
        for i in range(14):
            a = tau*i/14
            p.rod(at(.986,.046*cos(a),.046*sin(a)),at(1.047,.046*cos(a),.046*sin(a)),
                  .004,raw,5)
        p.turn(at(1.055),axis,[(0,.043),(.006,.036),(.003,.019)],raw,12)
        # Bent steering lug remains on its clevis. The vent and supply
        # run above the pivot so the housing takes the road strike.
        p.hose([at(.483,-.117,-.047),at(.614,-.142,.016),at(.738,-.165,.046),
                at(.773,-.083,.079)],.022,steel,10)
        p.rod(at(.743,-.163,.006),at(.731,-.166,.088),.037,raw,14)
        p.rod(at(.731,-.166,.082),at(.727,-.167,.106),.021,steel,6)
        p.hose([at(.473,.086,.151),at(.586,.155,.249),at(.665,.168,.321),
                at(.758,.169,.299),at(.859,.164,.219),at(.9,.166,.136)],.012,rubber,8)
        p.rod(at(.896,.166,.144),at(.916,.169,.107),.018,brass,6)
        p.rod(at(.916,.169,.107),at(.929,.18,.09),.008,raw,8)
        parts[corner] = p.link(scene)
    return parts


def damage(scene,model,amount,severe,split,rub,materials):
    hood = next(o for o in scene.objects if o.name.endswith(('Bonnet and cooling stack',
                                                              'Shaped bonnet and intake')))
    paint = {i for i,m in enumerate(hood.data.materials) if m.name=='Body paint'}
    top = max((v.co for v in hood.data.vertices if 2.12<v.co.x<2.31 and -.64<v.co.y<-.42),
              key=lambda v:v.z).copy()
    top.y = -.478
    cuts = split(hood,paint,top,Vector((.09,-.13,1)),Vector((1,-.28,.01)),
                 .306,.193,amount,61,lined=True)
    streaks = rub(scene,[(hood,paint)],top,Vector((.14,0,1)),Vector((1,-.31,0)),
                  .48,.129,'Body',99,chips=True)
    if not severe:
        brow = [(obj,{i for i,m in enumerate(obj.data.materials) if m.name=='Body paint'})
                for obj in scene.objects if obj.get('race_part')=='CornerL']
        fender = brow[0][0]
        aim = Vector((2.467,-1.152,2.247))
        spot = min(fender.data.vertices,key=lambda v:(v.co-aim).length_squared).co.copy()
        cuts += split(*brow[0],spot,Vector((.14,-1,.27)),Vector((1,0,.03)),
                      .296,.148,amount,46,lined=True,group='CornerL')
        streaks += rub(scene,brow,spot,Vector((.09,-1,.12)),Vector((1,.1,-.14)),
                       .448,.124,'CornerL',95,chips=True)
    else:
        p = Part('Crushed lamp frame and torn latch')
        raw = bpy.data.materials['Brushed alloy']
        steel = bpy.data.materials['Gunmetal']
        black = bpy.data.materials['Fibre and seals']
        p.hose([(2.17,-.431,2.065),(2.338,-.629,2.114),(2.412,-.747,2.132),
                (2.477,-.83,2.159),(2.456,-.989,2.044)],.026,raw,10)
        p.hose([(2.298,-.425,2.054),(2.38,-.672,1.98),(2.426,-.805,1.968),
                (2.452,-.989,2.045)],.033,steel,10)
        # Duct vanes behind the lamp stay. A few rows remain bent inwards.
        p.box((2.368,-.715,2.083),(.185,.174,.209),black,.015)
        for j in range(8):
            z = 2.003+.022*j
            p.hose([(2.409,-.799,z),(2.398,-.828,z+.011*sin(j*.81)),
                    (2.317,-.837,z-.022),(2.29,-.818,z-.021)],.006,raw,5)
        p.hose([(2.432,-.659,2.18),(2.414,-.846,2.183),(2.448,-.95,2.114),
                (2.492,-1.012,2.043),(2.501,-1.041,1.931)],.012,black)
        p.rod((2.499,-1.04,1.944),(2.515,-1.053,1.906),.022,steel,6)
        for i in (-1,1):
            p.rod((2.513,-1.05,1.907),(2.543+.01*i,-1.057+.008*i,1.881),
                  .003,materials[2],6)
        for x,y,z in ((2.438,-.748,2.135),(2.458,-.988,2.035)):
            p.rod((x-.04,y,z),(x+.011,y,z),.027,steel,12)
            p.rod((x+.005,y,z),(x+.032,y,z),.014,raw,6)
        p.link(scene)
    return cuts,streaks


def fold(faces,model,mat,severe,right,halves):
    """Fold the inner lattice at the same stations as the grille surround."""
    vertical = model in ('Ridgeback','Copperhead','Sawtooth')
    xyz = faces[:,:,:3]
    active = ((xyz[:,:,0].min(axis=1)>2.53)&(xyz[:,:,1].min(axis=1)>1.851)
              &(xyz[:,:,1].max(axis=1)<2.462)&(abs(xyz[:,:,2]).max(axis=1)<.808))
    if not active.any():
        return faces
    outer = faces[active].copy()
    sign = 1 if right else -1
    outer[:,:,2] *= sign
    panel = _stations(outer,2,(.19,.281,.369,.406,.442,.492,.544,.616,.674,.722),halves)
    if mat=='Brushed_alloy' and vertical:
        bars = panel[:,:,2].min(axis=1)>.316
        rail = _stations(panel[bars],1,(1.998,2.037,2.089,2.136,2.175,2.249),halves)
        z,y = rail[:,:,1],rail[:,:,2]
        tip = np.maximum(0.,1.-abs(z-2.112)/.099)
        rail[:,:,0] += (.149 if severe else .072)*tip
        rail[:,:,2] += np.sin(17*y)*.045*tip
        if severe:
            rail = rail[(abs(z.mean(axis=1)-2.112)>.023)|(y.mean(axis=1)<.411)]
        panel = np.concatenate([panel[~bars],rail])
    x,z,y = panel[:,:,:3].transpose(2,0,1).copy()
    if mat in ('Brushed_alloy','Team_accents') and not vertical:
        hinge = .461+.1*np.sin(1.64*np.rint((z-2.114)/.057)+1.2)
        strip = (x>2.78)&(z>1.952)&(z<2.28)
        a = np.maximum(0.,1.-abs(y-hinge)/.147)*strip
        panel[:,:,0] += (.135 if severe else .057)*a
        panel[:,:,1] -= .042*a
        if severe:
            keep = (abs(y.mean(axis=1)-hinge.mean(axis=1))>.022)|~strip.all(axis=1)
            panel,y = panel[keep],y[keep]
    amount = 1. if severe else .48
    w = np.clip((y-.20)/.571,0.,1.)
    crease = np.maximum(0.,1.-abs(y-.526)/.131)
    panel[:,:,0] -= amount*(.237*w+.102*crease)
    panel[:,:,1] += amount*(.035*crease-.092*w)
    panel[:,:,2] += amount*(.043*w+.044*crease)
    panel[:,:,2] *= sign
    a,b,c = panel[:,:,:3].astype(float).transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    lengths = np.linalg.norm(cross,axis=1)
    n = cross / np.maximum(lengths[:,None],1.e-12)
    panel[:,:,3:] = np.where((y>.201)[:,:,None],n[:,None,:],panel[:,:,3:])
    return np.concatenate([faces[~active],panel[lengths>1.e-12]])

"""Missing-wheel remains anchored to the retained arms, in body metres."""
from math import cos, sin, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']


def build(scene,model,hubs):
    steel = finish('Forged links',(.109,.126,.142),.71,.47)
    raw = finish('Spalled alloy',(.42,.427,.401),.79,.37)
    rubber = finish('Stripped conduit',(.013,.014,.017),.09,.69)
    brass = finish('Hose ferrule',(.42,.201,.06),.76,.47)
    formula = model in ('Vela','Montier','Aster')
    apex = model=='Apex'
    # Actual retained lower and upper pickup points (lateral distance,
    # height) and free shaft end. Never create a second strut or wishbone.
    if model in ('Clio','M2'):
        low,high,stub = (.568,.212),(.553,.289),.725
    elif model=='FunCup':
        low,high,stub = (.592,.194),(.592,.379),.708
    elif model in ('Mirage','Volante'):
        low,high,stub = (.652,.211),(.59,.422),.763
    elif apex:
        low,high,stub = (.694,.312),(.694,.578),.792
    elif model=='Vela':
        low,high,stub = (.659,.241),(.659,.412),.642
    else:
        low,high,stub = (.632,.238),(.632,.402),.621

    result = {}
    for corner,(x,y,z) in hubs.items():
        s,f = (-1 if y<0 else 1), (1 if x>0 else -1)
        p = Part('Remnant'+corner)
        size = 1.24 if apex else .78 if formula else .93 if model=='FunCup' else 1.
        driven = (x>0)==(model=='Clio')

        def at(out,dx=0,height=z):
            return Vector((x+f*dx,s*out,height))

        # Yoked lower clamp and a cracked bearing carrier, sprung away
        # from its upper bolt. Its inboard face still cups the shaft.
        end = stub+(.078 if apex else .059 if formula else .023)
        axis = Vector((-.31*f,s,-.21)).normalized()
        up = Vector((0,0,1))
        u = (up-axis*axis.z).normalized()
        v = axis.cross(u)
        eye = at(end,-.017*size,z-(.007 if apex else .026)*size)
        root = at(low[0],0,low[1]+(.037 if apex else 0))
        top = at(.537 if model=='FunCup' and f>0 else high[0],0,high[1])
        for sign in (-1,1):
            base = root+Vector((.02*sign,0,.015 if apex else 0))
            p.hose([base,base.lerp(eye,.56)+sign*.025*size*v,
                    eye+size*(sign*.035*v-.043*u)],.017*size,steel,10)
        p.turn(root,(1,0,0),[(-.036,.013),(.036,.013),(.038,.009)],raw,8)
        p.rod(top,eye-.041*size*axis+.026*size*u,.018*size,steel)
        p.turn(top,(1,0,0),[(-.026,.018),(.026,.018),(.034,.012)],steel,8)
        rows,races = [],[]
        for i in range(25):
            a = tau*(.095+i*.842/24)
            radial = u*cos(a)+v*sin(a)
            def profile(shape):
                return [eye+size*(radial*r+axis*d) for d,r in shape]
            rows.append(profile([(-.049,.039),(-.048,.053),(-.024,.066),(.011,.064),
                                 (.027,.054),(.028,.039)]))
            races.append(profile([(-.036,.033),(-.036,.04),(.028,.04),(.03,.033)]))
        p.loft(rows,steel,flip=True)
        p.loft(races,raw,flip=True)
        for row in (rows[0],rows[-1]):
            p.rod(row[2],row[4],.005*size,raw,6)
        for i in range(5):
            a = tau*(i+.48)/5
            lug = eye+size*.055*(u*cos(a)+v*sin(a))
            p.turn(lug,axis,[(0,.009),(.017,.01),(.021,.008)],steel,8)
            p.rod(lug+.019*axis,lug+(.026+.004*(i%3))*axis,.005,raw,6)

        if not formula:
            # Thin stamped backing plate. One side buckles back into
            # the well and the irregular torn return exposes bare metal.
            shield = []
            for i in range(22):
                a = tau*(.325+i*.493/21)
                rad = u*cos(a)+v*sin(a)
                lip = .124+.004*sin(i*3)-.021*max(0,(i-17)/4)
                dent = -.043*max(0,(i-12)/9)+.005*sin(i)
                shield.append([eye+size*(rad*r*(.712 if apex else 1.)+axis*d) for r,d in
                               [(.056,-.03),(.084,-.034),(.088,-.03),(lip,-.028+dent),
                                (lip+.001,-.017+dent),(lip-.002,-.016+dent),
                                (lip-.003,-.026+dent),(.087,-.027),(.084,-.031),(.056,-.027)]])
            p.loft(shield,steel,flip=True)
            p.hose([row[4] for row in shield[-10:]],.0016,raw,5)

        if model=='Montier':
            # A deformed lower fork trails below the steering arm. Its
            # outboard boss bears the load after the wheel separates.
            pin = at(.69,0,.098)
            for sign in (-1,1):
                p.hose([root+Vector((.021*sign,0,0)),
                        at(.653,sign*.028,.172),pin+Vector((.014*sign,0,0))],
                       .012,steel,10)
            p.turn(pin,(0,s,0),[(-.019,.018),(-.012,.023),(.012,.023),(.016,.017)],steel,16)
            p.turn(pin,(0,s,0),[(-.023,.01),(.021,.01)],raw,6)
        if driven:
            cv = at(stub-.014)
            normal = (eye-cv).normalized()
            p.turn(cv,(0,s,0),[(-.091+i*.011,.033+.012*(i%2)) for i in range(9)],
                   rubber,16)
            p.turn(cv,normal,[(-.013,.039),(.007,.041),(.025,.027),(.034,.022)],steel,16)
            tip = eye+axis*.049
            p.rod(cv,tip,.021*size,steel,14)
            for i in range(10):
                a = tau*i/10
                off = .021*size*(u*cos(a)+v*sin(a))
                p.rod(tip+off-.036*axis,tip+off,.0028,raw,4)
        else:
            # On the long-travel chassis the separated spindle uncovers
            # the full inner sleeve, formerly hidden inside the rim.
            inner = -.061 if apex else -.019
            p.turn(at(stub),(0,s,0),[(inner,.033),(.004,.034),(.011,.021)],steel,14)
        # Flexible line retained by the inboard hardpoint. Formula
        # carriers have a severed tether, road cars have a torn brake hose.
        cap = at(end+.079,.097,max(.357 if apex else .145,z-.135))
        via = at(end+.028,.098,max(high[1]+.034,z+.104))
        path = [top,top.lerp(via,.43)+.036*up,via,via.lerp(cap,.32)+.024*v,
                via.lerp(cap,.71)+.011*axis,cap]
        p.hose(path,.007 if formula else .0054,rubber,8)
        tangent = (path[-1]-path[-2]).normalized()
        p.turn(cap,tangent,[(-.024,.008),(-.012,.011),(-.005,.008),(.004,.008)],brass,8)
        for i in range(5):
            far = cap+.015*tangent+.005*(i-2)*v+.01*sin(i*3.7)*axis
            p.rod(cap,far,.0013,raw,5)
        if formula:
            # Torn composite track-rod shank with a detached rose joint.
            start = top.lerp(root,.39)
            tip = eye+.085*v-.003*u
            p.rod(start,tip,.012,rubber,10)
            p.turn(tip,axis,[(-.013,.016),(.013,.016)],steel,12)
            p.rod(tip,tip+.018*axis,.007,raw,8)
        result[corner] = p.link(scene)
    return result


def broken_mount(scene,model,lamp):
    """Buckled channel behind a separated lamp and its torn harness."""
    import bpy
    p = Part('Headlamp mounting return')
    steel = bpy.data.materials['Gunmetal']
    raw = bpy.data.materials['Brushed alloy']
    black = bpy.data.materials['Fibre and seals']
    wire = bpy.data.materials['Team accents']
    x,y,z = lamp
    if model=='Apex':
        x,y,z = x-.25,y+.16,z-.079
    elif model=='Mirage':
        x,y,z = x-.30,y+.14,z-.087
    elif model=='Volante':
        x,y,z = x-.31,y-.058,z-.043
    else:
        x,y,z = x-.26,y,z-.087
    # Inboard leg passes through the rail. The latch end twists down and
    # away from the aperture, exposing bright metal at the shear.
    rows = []
    for dx,dy,dz,angle in [(-.019,.233,.021,0),(.026,.11,.015,.11),
                            (.043,.025,.004,.25),(.026,-.036,-.018,.26),
                            (.005,-.098,-.021,.18),(.016,-.124,-.054,-.51)]:
        row = []
        for u,w in [(-.034,-.042),(.009,-.042),(.009,.042),(-.035,.042),
                    (-.035,.038),(.005,.038),(.005,-.038),(-.034,-.038)]:
            row.append(Vector((x+dx+u*cos(angle)-w*sin(angle),y+dy,z+dz+u*sin(angle)+w*cos(angle))))
        rows.append(row)
    p.loft(rows,steel,smooth=False)
    for a,b in zip(rows[-1][:3],rows[-1][1:4]):
        p.rod(a,b,.0022,raw,5)
    for i in (1,2,4):
        centre = rows[i][1].lerp(rows[i][2],.54)
        p.turn(centre,(1,0,0),[(-.009,.013),(.003,.013),(.006,.009)],steel,12)
        p.rod(centre,centre+Vector((.012,0,0)),.006,raw,6)
    path = [rows[1][0],Vector((x+.005,y+.049,z-.068)),Vector((x+.038,y-.021,z-.095)),
            Vector((x+.043,y-.069,z-.136)),Vector((x+.034,y-.073,z-.191))]
    p.hose(path,.007,black,8)
    end = path[-1]
    p.box(end,(.026,.018,.034),steel,.003)
    p.box(end+Vector((.013,0,.003)),(.004,.014,.017),wire,.001)
    for sign in (-1,1):
        p.rod(end,end+Vector((sign*.008,.006,-.03)),.0018,wire,5)
    p.link(scene)

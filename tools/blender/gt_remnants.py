"""Body-side GT suspension remains after hub loss. Never combine with a wheel."""

from math import cos, sin, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']


def build(scene):
    steel = finish('Forged links', (.109,.126,.142), .71, .47)
    raw = finish('Spalled alloy', (.42,.427,.401), .79, .37)
    rubber = finish('Stripped conduit', (.013,.014,.017), .09, .69)
    brass = finish('Hose ferrule', (.42,.201,.06), .76, .47)
    ochre = finish('Damper coil', (.485,.17,.019), .36, .34)
    output = {}
    for corner in ('FL', 'FR', 'RL', 'RR'):
        p = Part('Remnant'+corner)
        side = -1 if corner[1]=='L' else 1
        front = 1 if corner[0]=='F' else -1

        def at(x,y,z):
            return Vector((front*(1.38+x), side*y, z))

        # Two shim packs clamped to the subframe. The bent lower fork still
        # carries the inboard part of the upright. The upper joint has pulled out.
        for sign in (-1,1):
            root = at(sign*.164,.526,.195)
            p.box(root,(.060,.127,.067),steel,.006)
            p.turn(root,(1,0,0),[(-.036,.013),(.036,.013)],raw,8)
            p.hose([root,at(sign*.091-.028,.659,.185),
                    at(sign*.032-.052,.738,.199),at(-.048,.805,.184)],.015,steel,10)
            root = at(sign*.133,.522,.433)
            p.box(root,(.049,.135,.061),steel,.005)
            p.hose([root,at(sign*.077+.013,.69,.434),
                    at(.035,.787,.414)],.011,steel,10)
        p.turn(at(.035,.787,.414),(.12,side*.26,1),
               [(-.022,.015),(-.016,.025),(.011,.026),(.017,.018)],steel,16)
        p.rod(at(.035,.787,.413),at(.031,.778,.377),.008,raw)
        # Raked coil-over on its original top mount and the bent lower link.
        base,top = at(-.041,.707,.192),at(.012,.563,.625)
        axis = (top-base).normalized()
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        p.rod(base,top,.013,raw,14)
        p.turn(base,axis,[(0,.018),(.021,.027),(.147,.027),(.154,.021)],steel,16)
        for t in (.125,.39):
            p.turn(base,axis,[(t-.009,.03),(t-.004,.056),(t+.008,.055)],brass,18)
        p.turn(top,axis,[(-.037,.041),(-.022,.055),(.018,.056)],rubber,16)
        p.hose([base+axis*(.136+i*.242/84)
                +.045*(u*cos(tau*i/14)+v*sin(tau*i/14)) for i in range(85)],.0067,ochre,6)
        # The hub has left a split bearing seat with two broken fixing ears.
        eye = at(-.048,.8,.268)
        normal = Vector((front*.16,side,-.23)).normalized()
        up = Vector((0,0,1))
        u = (up-normal*up.dot(normal)).normalized()
        v = normal.cross(u)
        p.rod(at(-.048,.805,.184),eye-.051*u,.021,steel)
        rows, races = [], []
        for i in range(23):
            angle = tau*(.08+i*.81/22)
            radial = u*cos(angle)+v*sin(angle)
            races.append([eye+radial*r+normal*d for d,r in
                          [(-.022,.035),(-.022,.040),(.021,.040),(.022,.035)]])
            rows.append([eye+radial*r+normal*d for d,r in
                         [(-.033,.041),(-.033,.055),(-.022,.063),(.012,.063),
                          (.028,.053),(.028,.042),(.019,.039),(-.026,.039)]])
        p.loft(rows,steel,flip=True)
        for row in (rows[0],rows[-1]):
            p.rod(row[1],row[4],.006,raw,6)
        p.loft(races,raw,flip=True)
        for sign in (-1,1):
            tab = eye+sign*.067*v-.013*u
            p.rod(eye+sign*.047*v,tab,.019,steel)
            p.turn(tab,normal,[(-.019,.015),(.017,.015),(.022,.011)],steel,12)
            p.rod(tab,tab+normal*.026,.007,raw,6)
        # The hose remains secured at the chassis end. A short torn liner
        # and bare braid hang out of the outboard crimp.
        path = [at(.149,.512,.48),at(.158,.681,.488),at(.132,.789,.444),
                at(.105,.85,.39),at(.102,.884,.335),at(.116,.892,.259),
                at(.143,.878,.185),at(.152,.865,.162)]
        p.hose(path,.006,rubber)
        end = path[-1]
        tangent = (end-path[-2]).normalized()
        p.turn(end,tangent,[(-.029,.008),(-.012,.01),(-.005,.008),(.003,.008)],brass,8)
        p.rod(end,end+.015*tangent,.003,raw,6)
        for i in (-1,0,1):
            p.rod(end,end+.013*tangent+Vector((.004*i,.008*side,.003*i)),.0009,raw,4)
        if front > 0:
            # Bent steering toe link and sheared track rod end.
            p.hose([at(-.192,.499,.319),at(-.183,.671,.306),
                    at(-.159,.744,.287),at(-.13,.804,.25)],.01,steel)
            p.rod(at(-.169,.723,.294),at(-.141,.786,.264),.013,raw,6)
        else:
            # A torn CV gaiter and a short splined stub on the driven axle.
            cv = at(-.009,.692,.326)
            axis = Vector((.064,side,-.218)).normalized()
            p.rod(at(-.021,.441,.381),cv,.022,steel,12)
            p.turn(cv,axis,[(-.048+i*.011,.036+.014*(i%2)) for i in range(10)],
                   rubber,16)
            p.turn(cv,axis,[(.043,.044),(.049,.044),(.064,.037),(.078,.021),
                            (.133,.021)],steel,16)
            for i in range(12):
                vec = Vector((.021*cos(tau*i/12),0,.021*sin(tau*i/12)))
                p.rod(cv+axis*.099+vec,cv+axis*.134+vec,.0024,raw,4)
        output[corner] = p.link(scene)
    return output

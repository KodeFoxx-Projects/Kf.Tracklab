"""Body-side GT suspension remains after hub loss. Never combine with a wheel."""

from math import cos, sin, tau
from pathlib import Path
from runpy import run_path

from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']


def build(scene):
    steel = finish('Forged links', (.28,.306,.321), .56, .52)
    raw = finish('Spalled alloy', (.61,.623,.601), .74, .36)
    rubber = finish('Stripped conduit', (.032,.035,.038), .09, .69)
    brass = finish('Hose ferrule', (.329,.197,.09), .62, .55)
    ochre = finish('Damper coil', (.68,.214,.018), .08, .36)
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
            p.hose([root,at(sign*.091-.044,.674,.193),
                    at(sign*.032-.084,.788,.191),at(-.123,.926,.174)],.015,steel,10)
            root = at(sign*.133,.522,.433)
            p.box(root,(.049,.135,.061),steel,.005)
            p.hose([root,at(sign*.077+.013,.69,.434),
                    at(-.023,.843,.414)],.011,steel,10)
        p.turn(at(-.023,.843,.414),(.12,side*.26,1),
               [(-.022,.015),(-.016,.025),(.011,.026),(.017,.018)],steel,16)
        p.rod(at(.035,.787,.413),at(-.019,.847,.372),.008,raw)
        # Raked coil-over on its original top mount and the bent lower link.
        base,top = at(-.084,.787,.192),at(-.042,.599,.625)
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
        eye = at(-.123,.932,.259)
        normal = Vector((front*.39,side,-.13)).normalized()
        up = Vector((0,0,1))
        u = (up-normal*up.dot(normal)).normalized()
        v = normal.cross(u)
        p.rod(at(-.123,.926,.174),eye-.051*u,.021,steel)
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
        # The brake duct backing is caught on the inboard bosses. A crease
        # through two ribs leaves one torn lip proud of the bearing face.
        shield = []
        for i in range(31):
            a = tau*(.331+.553*i/30)
            rad = u*cos(a)+v*(side*front*sin(a))
            kink = max(0.,1.-abs(i-20)/4.)
            buckle = .031*kink+.004*cos(1.775*i)
            flap = max(0.,(i-23)/7.)
            r = .124+.015*cos(i*.43)+.038*flap-.005*sin(i*1.72)
            def point(t,d):
                return eye+rad*t+normal*(d+buckle*(t/.13)+.074*flap*flap)
            shield.append([point(.05,-.027),point(.082,-.032),
                           point(.087,-.026),point(.093,-.025),point(r,-.031),
                           point(r+.003,-.017),point(r,-.016),point(r-.003,-.028),
                           point(.093,-.022),point(.086,-.023),point(.082,-.029),
                           point(.05,-.024)])
        p.loft(shield,brass,flip=side*front>0)
        for start,end in ((1,9),(16,30)):
            p.hose([row[5] for row in shield[start:end+1]],.0019,raw,5)
        for i in (4,13,22):
            foot = shield[i][2]
            p.turn(foot,normal,[(-.008,.009),(.007,.009),(.013,.006)],raw,8)
        # Remnants of the braided speed sensor lead and crimp still loop
        # from the clamp to the broken aluminium bracket on the upright.
        path = [at(-.135,.518,.448),at(-.166,.661,.495),at(-.181,.781,.443),
                at(-.207,.872,.349),at(-.235,.938,.261),at(-.242,.966,.208),
                at(-.215,.971,.169),at(-.184,.968,.193),at(-.162,.943,.256)]
        p.hose(path,.0057,rubber,8)
        for i in (2,4,7):
            p.turn(path[i],path[i+1]-path[i-1],[(-.006,.007),(.006,.007)],brass,8)
        p.rod(path[-1],eye-.037*normal,.009,steel,8)
        p.turn(path[-1],normal,[(-.012,.013),(.014,.012)],raw,8)
        # The hose remains secured at the chassis end. A short torn liner
        # and bare braid hang out of the outboard crimp.
        path = [at(.149,.512,.48),at(.158,.681,.488),at(.144,.842,.444),
                at(.116,.923,.39),at(.098,.954,.335),at(.069,.962,.259),
                at(.073,.956,.191),at(.087,.941,.171)]
        p.hose(path,.006,rubber)
        end = path[-1]
        tangent = (end-path[-2]).normalized()
        p.turn(end,tangent,[(-.029,.008),(-.012,.01),(-.005,.008),(.003,.008)],brass,8)
        p.rod(end,end+.015*tangent,.003,raw,6)
        for i in (-1,0,1):
            p.rod(end,end+.013*tangent+Vector((.004*i,.008*side,.003*i)),.0009,raw,4)
        if front > 0:
            # Lower wishbone mounting boss exposed below the broken strut.
            # The car bears on this pad when the hub has left the wheel well.
            pad = at(.295,.714,.0883)
            p.rod(at(.164,.526,.195),at(.264,.595,.132),.026,steel,10)
            p.rod(at(.264,.595,.132),pad,.015,steel,10)
            p.turn(pad,(0,0,1),[(-.016,.014),(-.012,.024),(.011,.023),(.016,.017)],raw,10)
            # Bent steering toe link and sheared track rod end.
            p.hose([at(-.192,.499,.319),at(-.183,.671,.306),
                    at(-.159,.744,.287),at(-.156,.871,.236)],.01,steel)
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

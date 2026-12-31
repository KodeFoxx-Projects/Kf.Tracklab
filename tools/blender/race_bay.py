"""Broken front bay details retained by the shell after the outer wing tears away."""
from math import sin
from pathlib import Path
from runpy import run_path

import bpy
from mathutils import Vector

_parts = run_path(str(Path(__file__).with_name('race_parts.py')))
Part, finish = _parts['Part'], _parts['finish']


def build(scene,model,pivots):
    p = Part('Front bay | Exposed structure')
    steel = finish('Pressed steel',(.111,.129,.143),.61,.55)
    zinc = finish('Galvanised return',(.254,.245,.224),.68,.46)
    raw = bpy.data.materials['Brushed alloy']
    dark = bpy.data.materials['Gunmetal']
    paint = bpy.data.materials['Body paint']
    seal = bpy.data.materials['Fibre and seals']
    trim = bpy.data.materials['Team accents']

    def fixing(centre,normal=(0,-1,0),r=.012):
        # Captive flange washer with a separate hex head.
        p.turn(centre,normal,[(-.63*r,r),(.12*r,r),(.27*r,.86*r)],dark,10)
        p.turn(centre,normal,[(.17*r,.63*r),(.77*r,.63*r)],zinc,6,smooth=False)

    def fold(path,width,side,mat):
        # Bent C channels. Opposite lips buckle at different stations.
        side = Vector(side).normalized()
        rows = []
        for i,point in enumerate(path):
            tangent = Vector(path[min(len(path)-1,i+1)])-Vector(path[max(0,i-1)])
            out = tangent.cross(side).normalized()
            u = out.cross(tangent.normalized())
            kink = max(0.,1.-(len(path)-1-i)*.54)
            row = []
            for v,w in ((-1,-.38),(-1,.38),(1,.38),(1,-.38),(.898,-.38),
                        (.898,.27),(-.898,.27),(-.898,-.38)):
                torn = kink*(.284*v+.107*w) * tangent.normalized()
                row.append(Vector(point)+width*(u*v+out*(w+.31*kink*v)+torn))
            rows.append(row)
        p.loft(rows,mat,flip=True,smooth=False)
        for a,b in zip(rows[-1],rows[-1][1:4]):
            p.rod(a,b,.0017,raw,5)

    if model in ('Clio','M2'):
        x = pivots['WheelFL'][0]
        # Draw the inner rail inboard where the outer stamping has come
        # away. Keep all steering and damper hard points unchanged.
        body = next(o for o in scene.objects if o.name.startswith('Undertray, anti-intrusion'))
        for v in body.data.vertices:
            u,y,z = v.co
            if x-.50<u<x+.46 and -.53<y<-.385 and .155<z<.74:
                v.co.y += .083*min(1.,abs(x-u)/.28+.57)
            if x-.36<u<x+.36 and -.59<y<-.51 and .65<z<.722:
                d = max(0.,(u-x-.058)/.295)
                v.co.z += .041*d
                v.co.y += .106*d
        body.data.update()

        # Embossed wheelhouse. Each row wraps back into the bulkhead at
        # one end and pinches into the crushed crash rail at the other.
        profile = [(-.528,.29),(-.501,.408),(-.458,.453),(-.4,.46),
                   (-.352,.426),(-.324,.421),(-.311,.439),(-.302,.443),
                   (-.249,.443),(-.234,.423),(-.116,.424),(-.087,.463),
                   (-.062,.474),(.079,.476),(.119,.437),(.164,.436),
                   (.184,.452),(.211,.454),(.228,.44),(.307,.439),
                   (.331,.413),(.347,.422),(.351,.341)]
        rows = []
        for z,press,crown in ((.126,.344,.86),(.166,.435,.91),(.182,.448,.93),
                              (.196,.432,.95),(.267,.428,1.),(.472,.423,1.),
                              (.59,.443,.94),(.625,.451,.907),(.722,.442,.874)):
            row = [(x+u*crown,-press-(w-.427),z+.036*sin(5*u)) for u,w in profile]
            rows.append(row+[(a,b+.009,c) for a,b,c in reversed(row)])
        p.loft(rows,steel)
        p.hose(rows[2][:len(profile)],.005,zinc)
        # A bolted hat-section for the strut and a bent tab pointing
        # towards the lost headlight. The spring still bears on its cup.
        p.turn((x,-.55,.636),(0,0,1),[(-.013,.064),(.001,.076),(.012,.076),
                                       (.019,.055),(.048,.046)],steel,20)
        p.turn((x,-.55,.619),(0,0,1),[(0,.047),(.017,.048)],seal,18)
        fold([(x-.416,-.423,.497),(x-.31,-.553,.64),(x-.17,-.582,.686),
              (x+.023,-.586,.684),(x+.16,-.549,.681),(x+.244,-.514,.66),
              (x+.327,-.597,.672),(x+.388,-.651,.63)],.046,(0,0,-1),steel)
        for u,w,z in ((-.29,.563,.641),(-.171,.599,.686),(.016,.604,.684),
                      (.159,.567,.683),(.318,.605,.668)):
            fixing((x+u,-w,z))
        p.hose([(x-.335,-.457,.515),(x-.23,-.472,.504),(x-.157,-.479,.428),
                (x-.101,-.485,.34),(x-.083,-.517,.303),(x-.013,-.558,.275)],.009,seal)
        p.hose([(x-.335,-.459,.539),(x-.235,-.493,.531),(x-.154,-.488,.479),
                (x-.111,-.499,.397),(x-.082,-.509,.343)],.004,zinc,6)
        # Door jamb continues into the remains of the folded wing.
        lip = []
        for z,dx,w,depth in ((.127,-.414,.863,.069),(.227,-.428,.844,.062),
                              (.337,-.455,.797,.064),(.394,-.445,.75,.062),
                              (.564,-.419,.755,.062),(.618,-.379,.775,.066),
                              (.71,-.319,.785,.066),(.737,-.303,.818,.069)):
            if model=='M2':
                depth += .155
            lip.append([(x+dx+u,-y,z) for u,y in
                        ((-depth,.37),(.002,.37),(.022,.55),(.028,w-.075),(.018,w),
                         (-.006,w+.017),(-depth,w+.006),(-depth,w-.014),(-.009,w-.006),
                         (.011,w-.054),(.003,.533),(-depth,.455))])
        p.loft(lip,steel,flip=True)
        p.hose([r[4] for r in lip],.007,paint)
        for k in (1,3,5,6):
            fixing(lip[k][4],(.63,-.78,0))
        fold([(x-.407,-.466,.409),(x-.393,-.529,.443),(x-.417,-.638,.482),
              (x-.411,-.679,.537),(x-.371,-.71,.557)],.034,(0,0,1),zinc)
        fold([(x+.221,-.434,.339),(x+.356,-.46,.332),(x+.411,-.507,.363),
              (x+.447,-.601,.329),(x+.459,-.667,.299),(x+.5,-.683,.331)],
             .045,(0,0,-1),zinc)
        fixing((x+.434,-.596,.327),(.94,-.34,0),.017)
    else:
        rescue = model=='Firewatch'
        # Aluminium bulkhead welded to the cabin. The stamping has a wide
        # footwell and narrows around the wheel's steering envelope.
        base,scale = (1.446,1.22) if rescue else (.536,1.)
        def at(w,z,d=0.):
            return Vector((.809+d,-w*scale,base+z*scale))
        profile = [(0.,-.061),(.167,-.037),(.267,.009),(.329,.009),
                   (.349,.032),(.418,.032),(.439,.008),(.493,.008),
                   (.517,.031),(.541,.031),(.558,.009),(.68,.012),
                   (.71,.041),(.782,.041),(.82,.019),(.869,.019),
                   (.904,-.016),(.906,-.062)]
        rows = []
        for z,press,taper in ((.01,-.076,.98),(.059,.013,.997),(.123,.027,1.),
                              (.143,.004,1.),(.176,.003,1.),(.476,.024,1.),
                              (.651,.007,1.),(.681,.022,1.),(.756,.022,.979),
                              (.817,-.075,.963)):
            row = [at(max(.033,w*taper),z,d+press) for w,d in profile]
            rows.append(row+[(a-.014,b,c) for a,b,c in reversed(row)])
        p.loft(rows,steel,flip=True)
        for k in (3,7):
            p.hose(rows[k][1:len(profile)],.005,zinc)
        # Hydraulic lines, a pair of swaged fittings and a damper reservoir.
        for j in (0,1):
            w = .635-.042*j
            line = [at(w,.081,.013),at(w,.143,.05),at(w,.489,.071),
                    at(w-.045,.511,.073),at(.391,.542+.026*j,.076),
                    at(.334,.583+.026*j,.078),at(.336,.71,.021)]
            p.hose(line,.007,seal if j else zinc)
            p.turn(line[1],(0,0,1),[(-.013,.014),(.011,.014)],raw,6,smooth=False)
        fix = at(.743,.409,.094)
        p.turn(fix,(0,0,1),[(-.177,.039),(-.17,.048),(.147,.048),(.168,.04),
                              (.173,.015),(.206,.015)],steel,16)
        for k in (-1,1):
            v = fix+Vector((0.,0.,k*.103))
            p.turn(v,(0,0,1),[(-.012,.052),(.012,.052)],zinc,16)
            fixing(v+Vector((.052,0,0)),(1,0,0))
        p.hose([fix+Vector((0.,0.,.20)),at(.73,.661,.101),
                at(.593,.699,.109),at(.533,.677,.209),at(.432,.676,.386)],.014,seal)
        # A flange breaks away from the door edge at the upper pinch weld.
        fold([at(.85,.093,.027),at(.85,.265,.054),at(.852,.543,.051),
              at(.867,.645,.043),at(.834,.703,.097),at(.813,.736,.116)],
             .034,(0,-1,0),paint)
        for z in (.182,.432,.621):
            fixing(at(.851,z,.067),(1,0,0))
        if rescue:
            # Fold the projecting end of the body-colour bonnet flange
            # around the remaining headlight support.
            hood = next(o for o in scene.objects if o.name.endswith('Shaped bonnet and intake'))
            for v in hood.data.vertices:
                x,y,z = v.co
                if x>2.16 and y<-.88 and z>2.17:
                    v.co.x -= .168+.24*(z-2.23)
                    v.co.y += .335+.34*(x-2.41)
                    v.co.z += .026+.44*(x-2.41)
            fold([(2.487,-.597,2.251),(2.44,-.719,2.227),(2.417,-.808,2.181),
                  (2.43,-.849,2.158),(2.403,-.926,2.13),(2.345,-.984,2.151)],
                 .041,(0,0,1),paint)
            hood.data.update()
            # Backing stay and folded bonnet return under the light pod.
            fold([(1.007,-.571,2.185),(1.799,-.603,2.213),(2.08,-.684,2.187),
                  (2.209,-.823,2.166),(2.37,-.928,2.204),(2.388,-1.038,2.119)],
                 .068,(0,0,-1),steel)
            for x,y,z in ((1.19,-.604,2.19),(1.807,-.631,2.213),(2.186,-.831,2.166)):
                fixing((x,y,z),r=.019)
            p.hose([(.807,-.495,1.827),(1.272,-.637,2.022),(1.476,-.631,2.173),
                    (1.529,-.642,2.198)],.037,steel)
        else:
            # Split the outer end of the tubular bumper. The seam leaves
            # a slanted hollow pipe with a narrow polished fracture lip.
            nose = next(o for o in scene.objects if o.name=='Front clamshell and grille')
            ends = [v.co for v in nose.data.vertices if v.co.x>1.91 and v.co.y<-.909 and v.co.z<1.135]
            centre = sum(ends,Vector())/len(ends)
            direction = Vector((-.46,-1,.29)).normalized()
            eye = centre+direction*.108
            p.hose([centre,centre+Vector((-.069,-.038,.017)),eye],.027,trim,12)
            p.turn(eye,direction,[(0,.027),(.011,.027),(.015,.024),(.014,.019)],raw,12,caps=False)
            p.turn(eye,direction,[(.008,.021),(.014,.02)],seal,12)
            fold([(1.996,-.42,1.189),(2.013,-.567,1.177),(1.987,-.704,1.201),
                  (1.933,-.763,1.213),(1.966,-.85,1.153),(2.046,-.916,1.133)],
                 .052,(0,0,1),steel)
            p.hose([(.832,-.47,.65),(1.142,-.378,.613),(1.386,-.355,.812),
                    (1.785,-.372,1.126),(1.961,-.507,1.154)],.039,steel)
            # Kinked vertical grille duct with cooling vanes pressed in
            # at the lower fixing instead of an unbroken flat box.
            p.hose([(1.955,-.727,.898),(1.942,-.73,1.126),(1.954,-.697,1.194)],.017,steel)
            for j in range(9):
                z = .956+j*.028
                tip = .044*sin(j*.91)
                p.hose([(2.067,-.628,z),(2.027,-.732,z),
                        (1.998,-.743+tip,z-.013),(1.952,-.733,z-.031)],.006,zinc,5)
            fold([(.881,-.371,1.341),(1.207,-.467,1.288),(1.553,-.462,1.217),
                  (1.709,-.529,1.236),(1.907,-.637,1.164)],.061,(0,0,-1),steel)
            for x,y,z in ((1.221,-.493,1.282),(1.52,-.484,1.221),(1.914,-.642,1.157)):
                fixing((x,y,z),r=.017)
    p.link(scene)

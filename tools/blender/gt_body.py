"""TrackLab endurance coupe. Metres, +X nose, Z up. Run inside Blender."""
import math
import bpy
from mathutils import Vector


def _gt_material(name, colour, metal=0, rough=.35, coat=0, emit=0, transparency=0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get('Principled BSDF')
    m.diffuse_color = (*colour, 1-transparency)
    p.inputs['Base Color'].default_value = (*colour, 1)
    p.inputs['Metallic'].default_value = metal
    p.inputs['Roughness'].default_value = rough
    p.inputs['Coat Weight'].default_value = coat
    p.inputs['Coat Roughness'].default_value = .105
    if emit:
        p.inputs['Emission Color'].default_value = (*colour, 1)
        p.inputs['Emission Strength'].default_value = emit
    if transparency:
        p.inputs['Alpha'].default_value = 1-transparency
        m.surface_render_method = 'DITHERED'
    return m


gt_paint = _gt_material('TrackLab | Midnight indigo pearl', (.009,.013,.039), .72, .22, 1)


def _gt_step(t):
    t = max(0, min(1, t))
    return t*t*(3-2*t)


def _gt_spline(x, table):
    """Cubic Hermite interpolation with a shared derivative across stations."""
    i = 0
    while i < len(table)-2 and x > table[i+1][0]:
        i += 1
    a, b = table[i], table[i+1]
    prev, nxt = table[max(0,i-1)], table[min(i+2,len(table)-1)]
    d = b[0]-a[0]
    t = min(1,max(0,(x-a[0])/d))
    return (a[1] + (b[1]-a[1])*t*t*(3-2*t)
            + d*t*(1-t)*((1-t)*(b[1]-prev[1])/(b[0]-prev[0])
                         - t*(nxt[1]-a[1])/(nxt[0]-a[0])))


def gt_tail(y, z):
    """Rear closure in metres, shared by the shell, optics and cooling duct."""
    shoulder = min(1., abs(y)/.92)
    roll = .028*shoulder**2 + .131*shoulder**7
    # Return the valance behind the trailing edge and tuck the lamp pocket
    # under the deck. Carry the shoulder curvature out to the quarter panels.
    recess = .070*(1.-_gt_step((z-.32)/.115))
    recess += .032*_gt_step((z-.425)/.065)*(1.-_gt_step((z-.557)/.082))
    return -2.30 + roll + recess


def _gt_width(x):
    return _gt_spline(x, ((-2.3,.915),(-2.04,.982),(-1.55,1.022),(-1.13,1.016),
                          (-.87,.98),(-.39,.902),(.13,.888),(.62,.918),
                          (1.1,1.011),(1.54,1.02),(1.86,1.009),(2.18,.96),(2.4,.903)))


def gt_z(x, y):
    """Painted upper skin height for placing hood fixtures, in metres."""
    y = abs(y)
    center = _gt_spline(x, ((-2.3,.65),(-2,.74),(-1.65,.79),(-1,.789),(0,.776),
                            (.85,.76),(1.38,.67),(1.90,.56),(2.18,.48),(2.40,.38)))
    ridge = _gt_spline(x, ((-2.3,.636),(-2,.758),(-1.50,.847),(-1,.815),(-.5,.74),
                           (.15,.727),(.69,.768),(1.26,.831),(1.53,.81),(1.84,.706),
                           (2.03,.55),(2.18,.484),(2.4,.38)))
    w = _gt_width(x)
    u = min(1,y/w)
    # Centre crown blends into the raised haunch. A rolled shoulder returns to vertical.
    # Carry the front haunch over the inboard shoulder at maximum bump.
    shoulder = .052*_gt_step((.40-abs(x-1.42))/.25)
    m = _gt_step((u+shoulder-.425)/.415)
    h = (1-m)*(center-.024*u*u)+m*ridge
    depth = .078 + .108*_gt_step((-x-1.82)/.45)
    a = max(0,(u-.836)/.164)
    h -= depth*(1-math.sqrt(max(0,1-a*a)))
    # Nose leading line is level with the front bumper surround.
    front_x = 2.40-.22*(y/.96)**3
    return h + (.38+.01*(y/.96)**4-h)*_gt_step((x-front_x+.145)/.145)


def gt_extractor(x):
    """Bonnet extractor centre and half-width, shared with the rolled cassette."""
    u = (x-1.14)/.62
    return .307+.045*u, .088-.028*u


def _gt_extract_field(x,y):
    # Rounded rectangular throat with the curved corners inset from its trim.
    axis, radius = gt_extractor(x)
    return 1-((x-1.45)/.31)**4-((abs(y)-axis)/radius)**4


def gt_side(x, z):
    """Outside half-width for mounting flush details to the doors and sills."""
    top = gt_z(x,_gt_width(x))
    q = max(0,(top-z)/max(.1,top-.14))
    door = _gt_step((1.09-abs(x))/.48)
    return (_gt_width(x) - (.035-.012*door)*q*q
            - door*(.039*math.exp(-((z-.31)/.089)**2)
                    - .014*math.exp(-((z-.552+.053*x)/.044)**2))
            * _gt_step((top-z)/.105))


def _gt_build_body():
    pi, sin, cos, step, spline = math.pi, math.sin, math.cos, _gt_step, _gt_spline
    paint = gt_paint
    shadow = _gt_material('GT | Recess and panel gap', (.002,.0023,.003), .08, .51)
    rubber = _gt_material('GT | Flush window seal', (.005,.005,.006), .05, .32)
    carbon = _gt_material('GT | Smoked graphite', (.011,.014,.018), .64, .29, .32)
    alloy = _gt_material('GT | Satin machined edge', (.29,.31,.33), .89, .22)
    ice = _gt_material('GT | Glacier blue lacquer', (.32,.689,.84), .42, .19, 1)
    glass = _gt_material('GT | Tinted polycarbonate', (.013,.019,.023), .23, .075, .78, transparency=.67)
    lens = _gt_material('GT | Smoked headlamp surround', (.004,.007,.012), .64, .14, .8)
    lamp = _gt_material('GT | Matrix LED', (.82,.95,1), .2, .14, .6, 4)
    reflector = _gt_material('GT | Reflector', (.117,.164,.206), .86, .125, .75)

    def mesh(name, verts, faces, mat, flip=False):
        if name.startswith(('GT | Rear fascia','GT | Tail panel','GT | Crown',
                            'GT | Rolled fenders','GT | Sculpted flank')):
            verts = [(x + (gt_tail(y,z)+2.30)*_gt_step((-x-1.855)/.445),y,z) if x < -1.855
                     else (x,y,z) for x,y,z in verts]
        if name=='GT | Sculpted flank':
            faces = cut_duct(verts,faces,[distance_to_duct(x,z) for x,y,z in verts])
        elif name=='GT | Crown' and verts[0][0]>0:
            faces = cut_duct(verts,faces,[_gt_extract_field(x,y) for x,y,z in verts])
        data = bpy.data.meshes.new(name)
        data.from_pydata(verts, [], [f[::-1] for f in faces] if flip else faces)
        data.update()
        data.materials.append(mat)
        data.polygons.foreach_set('use_smooth', [True]*len(faces))
        obj = bpy.data.objects.new(name, data)
        bpy.context.collection.objects.link(obj)
        return obj

    def grid(name, rows, mat, flip=False):
        n = len(rows[0])
        return mesh(name, [p for row in rows for p in row],
                    [(i,i+n,i+n+1,i+1) for i in range(len(rows)*n-n) if i%n<n-1], mat, flip)

    def line(name, pts, width, mat, close=False):
        # Mesh tubes keep the seams and optical details visible in GLB exports.
        ps = [Vector(p) for p in pts]
        frames = []
        last = Vector((0,0,1))
        for i,p in enumerate(ps):
            t = (ps[(i+1)%len(ps) if close else min(i+1,len(ps)-1)]
                 - ps[i-1 if close or i else 0]).normalized()
            if abs(t.dot(last))>.998:
                last = t.orthogonal()
            b = t.cross(last).normalized()
            last = b.cross(t).normalized()
            frames.append([p+width*(cos(k*pi/4)*last+sin(k*pi/4)*b) for k in range(9)])
        grid(name, frames+[frames[0]] if close else frames, mat, True)

    def seq(n):
        return [i/n for i in range(n+1)]

    def route(knots, steps=9, cycle=False):
        pts = [Vector(p) for p in knots]
        p = ([pts[-1]]+pts+pts[:2] if cycle else [pts[0]]+pts+[pts[-1]])
        out = []
        for i in range(len(p)-3):
            a,b,c,d = p[i:i+4]
            for j in range(steps):
                t = j/steps
                out.append(b+.5*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a))))
        return out if cycle else out+[pts[-1]]

    # Cut a shallow side duct into the flank. The same rail locates
    # the rolled mouth and clips every vane to the actual opening.
    inlet = route([(-.89,.529),(-.834,.587),(-.668,.596),(-.508,.562),
                   (-.515,.478),(-.556,.326),(-.64,.315),(-.798,.38)],10,True)
    rim = inlet+[inlet[0]]
    center = Vector((-.68,.46))
    def distance_to_duct(x,z):
        if not (-.93<x<-.47 and .27<z<.64):
            return -.1
        inside = False
        nearest = 1.
        for (u,v),(q,h) in zip(rim,rim[1:]):
            dx,dz = q-u,h-v
            f = min(1.,max(0.,((x-u)*dx+(z-v)*dz)/(dx*dx+dz*dz)))
            nearest = min(nearest,(x-u-f*dx)**2+(z-v-f*dz)**2)
            if (v>z)!=(h>z) and x<u+(z-v)*dx/dz:
                inside = not inside
        return math.sqrt(nearest)*(1 if inside else -1)

    def cut_duct(verts,faces,D):
        # Share each cut vertex between adjacent faces. Rolling the whole
        # body grid inward would crease the paint outside the mouth.
        cuts,skin = {},[]
        for face in faces:
            if all(D[i]<0 for i in face):
                skin.append(face)
                continue
            polygon = []
            for a,b in zip(face,face[1:]+face[:1]):
                if D[a]<0:
                    polygon.append(a)
                if (D[a]<0)!=(D[b]<0):
                    key = min(a,b),max(a,b)
                    if key not in cuts:
                        cuts[key] = len(verts)
                        verts.append(Vector(verts[a]).lerp(Vector(verts[b]),D[a]/(D[a]-D[b])))
                    polygon.append(cuts[key])
            if len(polygon)>=3:
                skin.append(polygon)
        return skin

    # Stations follow each arch around its crown, then turn down towards the sill.
    radius = .378
    def stations():
        x0 = -2.30
        for axle in (-1.38,1.38):
            yield from ((x0+t*(axle-radius-.011-x0),.14) for t in seq(104 if axle>0 else 41)[:-1])
            yield from ((axle-radius-.011*(1-t)**2,.14+t*.20) for t in seq(12)[:-1])
            yield from ((axle-radius*cos(t*pi),.34+.397*sin(t*pi)) for t in seq(92)[:-1])
            yield from ((axle+radius+.011*t*t,.34-t*.20) for t in seq(12)[:-1])
            x0 = axle+radius+.011
        yield from ((x0+(2.18-x0)*t,.14) for t in seq(42))

    # Side and top are separate tangent strips. The open centre receives the tub.
    xs = sorted(set([x for x,z in stations()] + [-1.25,.677]))
    for side in (-1,1):
        def top(x,y,d=0):
            return (x,side*y,gt_z(x,y)+d)

        def flank(x,z,d=0):
            return (x,side*(gt_side(x,z)+d),z)

        upper, lower, edges = [], [], []
        for x in xs:
            w = _gt_width(x)
            ys = [.672+t*(w*.836-.672) for t in seq(19)[:-1]]
            ys.extend(w*(.836+.164*sin(t*pi/2)) for t in seq(26))
            upper.append([top(x,y) for y in ys])
        grid('GT | Rolled fenders and beltline',upper,paint,side<0)
        for x0,x1 in ((-2.30,-1.25),(.677,2.18)):
            grid('GT | Crown', [[top(x,.672*t) for t in seq(58)] for x in xs if x0<=x<=x1],paint,side<0)
        for x,bot in stations():
            z = gt_z(x,_gt_width(x))
            # At the outer arch ends, interpolate vertically only below the belt.
            lower.append([flank(x,z-(z-bot)*t) for t in seq(58)])
            edges.append(lower[-1][-1])
        grid('GT | Sculpted flank',lower,paint,side<0)
        for axle in (-1.38,1.38):
            arch = [(x,y,z) for x,y,z in edges if abs(x-axle)<=radius+.01101]
            line('GT | Rolled arch edge', arch,.0045,paint)
            grid('GT | Arch return', [[(x,y,z),(x,y-side*.018,z)] for x,y,z in arch],paint,side<0)
            # Recess the well behind the rolled lip. Follow the tyre at
            # full bump without driving the tunnel through the bonnet.
            lining = []
            for x,y,z in arch:
                row = []
                for t in (0.,.04,.10,.16,.29,.71,.90,1.):
                    relief = step(t/(.104 if axle<0 else .052))
                    width = (abs(y)-.018)*(1.-t)+.648*t
                    X = x+.059*(x-axle)*relief
                    Z = z+(.105 if axle<0 else .161)*max(0.,z-.34)*relief
                    row.append((X,side*width,min(Z,gt_z(X,width)-.007)))
                lining.append(row)
            grid('GT | Inner wheelhouse',lining,shadow,side<0)
            if axle>0:
                # Close the inboard daylight path exposed at full droop.
                # Roll the liner under the bonnet, beyond the steering sweep.
                tub = []
                for row in lining:
                    x,_,z = row[-1]
                    section = [row[-1]]
                    for y in (.60,.54,.49):
                        section.append((x,side*y,min(z,gt_z(x,y)-.009)))
                    crown = section[-1][2]
                    for t,inset in ((.04,.008),(.15,.012),(.85,.012),(1.,0.)):
                        section.append((x,side*(.49-inset),crown+(.12-crown)*t))
                    tub.append(section)
                grid('GT | Front wheel tub',tub,shadow,side<0)
        grid('GT | Front sweep', [[top(2.18+t*.22*(1-(y/.96)**3),y)
                                  for y in [.96*i/115 for i in range(116)]] for t in seq(43)],paint,side<0)
        edge = gt_z(-2.30,_gt_width(-2.30))
        grid('GT | Rear fascia', [[(-2.30,side*gt_side(-2.30,z)*u,z)
                                    for u in seq(72)] for z in [.14+(edge-.14)*v for v in seq(36)]],
             paint,side<0)
        grid('GT | Tail panel', [[(-2.30,side*y,edge+(gt_z(-2.30,y)-edge)*v)
                                   for y in [.915*sin(u*pi/2) for u in seq(112)]] for v in seq(14)],
             paint,side<0)
        # Flush door, parting line above the sculpted sill and recessed air inlet.
        door = route([(-.515,.64),(-.459,.555),(-.471,.309),(-.39,.208),(.004,.19),
                      (.59,.194),(.718,.236),(.767,.351),(.764,.526),(.746,.644)],12)
        line('GT | Door shut', [flank(x,z,.001) for x,z in door], .0024, shadow)
        for x in (-.515,.746):
            w = _gt_width(x)
            pts = [flank(x,.64+(gt_z(x,w)-.64)*t,.001) for t in seq(12)]
            pts.extend(top(x,w*(1-.164*(1-cos(t*pi/2))),.001) for t in seq(30))
            pts.extend(top(x,w*.836-(w*.836-.726)*t,.001) for t in seq(15))
            line('GT | Upper door shut',pts,.0022,shadow)
        def aperture(name, knots, center, offset, mat, trim):
            border = route(knots,10,True)
            border.append(border[0])
            grid(name, [[flank(*(Vector(center).lerp(p,t)),offset) for p in border] for t in seq(14)], mat)
            line(name+' | Rolled edge',[flank(x,z,offset) for x,z in border[:-1]],trim,carbon,True)
        def ring(r,d):
            return [flank(*center.lerp(q,r),d) for q in rim]

        grid('GT | Intake return',[ring(r,d) for r,d in (
            (1.072,.0005),(1.045,.004),(1.003,.009),(.976,.009),
            (.95,.006),(.91,-.007),(.836,-.027),(.78,-.038),(.77,-.054))],carbon,side>0)
        grid('GT | Intake throat',[ring(.77*t,-.054) for t in reversed(seq(5))],shadow,side>0)
        line('GT | Intake bead',ring(1.014,.009)[:-1],.0016,carbon,True)
        # Shadowed horizontal ribs inside the cooling core.
        core = [center.lerp(q,.782) for q in rim]
        for j in range(19):
            rows = []
            for k,d in ((-.002,-.053),(.001,-.043),(.003,-.047)):
                z = .363+j*.011+k
                a,b = sorted(x+(q-x)*(z-v)/(h-v) for (x,v),(q,h)
                             in zip(core,core[1:]) if (v>z)!=(h>z))
                rows.append([flank(a+(b-a)*t,z,d) for t in seq(9)])
            grid('GT | Intake core',rows,shadow,side<0)
        # Intersect the raked blade axis with both sides of the rolled
        # mouth. Bury each end in the wall and turn the vane into the flow.
        boundary = [center.lerp(q,.945) for q in rim]
        for j in range(9):
            axis = -.829+.032*j
            ends = []
            for (x,z),(q,h) in zip(boundary,boundary[1:]):
                a,b = x-.14*(z-.46),q-.14*(h-.46)
                if (a>axis)!=(b>axis):
                    ends.append(z+(h-z)*(axis-a)/(b-a))
            lo,hi = sorted(ends)
            profile = ((-.015,-.034),(-.005,-.009),(-.001,-.003),
                       (.002,-.002),(.004,-.004),(.002,-.016),
                       (-.008,-.034),(-.015,-.034))
            rows = []
            for t in seq(14):
                z = lo+t*(hi-lo)
                x = axis+.14*(z-.46)
                rows.append([flank(x+u,z,d) for u,d in profile])
            grid('GT | Intake vane',rows,carbon,side<0)
        aperture('GT | Recessed latch',[(-.407,.606),(-.38,.635),(-.27,.63),(-.258,.607),
                  (-.29,.594),(-.387,.594)],(-.336,.613),.004,carbon,.002)
        line('GT | Latch blade',[flank(-.39+.114*t,.616,.009) for t in seq(10)],.004,alloy)

        # One set of rails defines all edges shared by glass, headers and pillars.
        def rail(front, v, t):
            # v runs from the scuttle to the roof, t from the centre to each pillar.
            if front:
                xb,xt,wb = .936-.243*t*t,.19-.098*t*t,.741
            else:
                xb,xt,wb = -1.589+.294*t*t,-.615+.067*t*t,.741
            x = xb*(1-v)+xt*v
            y = t*(wb*(1-v)+.565*v+.026*sin(pi*v))
            z = (gt_z(xb,t*wb)-.008)*(1-v)+(1.197-.041*t*t)*v
            z += (.041 if front else .054)*sin(pi*v)
            return Vector((x,side*y,z))

        def roof(u,t):
            p = rail(False,1,t).lerp(rail(True,1,t),u)
            p.z += .024*sin(pi*u)
            p.y += side*.012*sin(pi*u)*t
            return p

        def side_glass(u,v):
            p = rail(False,v,1).lerp(rail(True,v,1),u)
            p.z += (.024*v-.007*(1-v))*sin(pi*u)
            p.y += side*(.012*v+.049*(1-v))*sin(pi*u)
            if v<.29:
                p.z += (1-step(v/.29))*(gt_z(p.x,abs(p.y))-.032-side_bottom(u))
            return p

        def side_bottom(u):
            return rail(False,0,1).lerp(rail(True,0,1),u).z-.007*sin(pi*u)

        def glazing(name, fn, um, vm, flip):
            us, vs = seq(88), seq(56)
            o = grid(name, [[fn(u,v) for v in vs] for u in us], glass, flip)
            for m in (paint,rubber):
                o.data.materials.append(m)
            indices = []
            for i in range(len(us)-1):
                for j in range(len(vs)-1):
                    u,v = (us[i]+us[i+1])/2,(vs[j]+vs[j+1])/2
                    gap = min((u-um[0])/(um[1]-um[0]),(um[1]-u)/(um[1]-um[0]))
                    cross = min((v-vm[0])/(vm[1]-vm[0]),(vm[1]-v)/(vm[1]-vm[0]))
                    d = min(gap,cross)
                    if gap<.065 and cross<.065:
                        d = .065-math.hypot(.065-gap,.065-cross)
                    indices.append(1 if d<-.024 else 2 if d<.013 else 0)
            o.data.polygons.foreach_set('material_index',indices)

        grid('GT | Double crown roof', [[roof(u,t) for t in seq(56)] for u in seq(48)],paint,side<0)
        for front in (False,True):
            glazing('GT | Front screen' if front else 'GT | Rear screen',
                    lambda v,t:rail(front,v,t),(.059,.92),(-1,.933 if front else .851),
                    side>0 if front else side<0)
        glazing('GT | Quarterlight and door glass',side_glass,(.149,.93),(.098,.886),side>0)
        for u,w in ((.332,.011),(.845,.006)):
            line('GT | Window division',[side_glass(u,v) for v in seq(47)],w,rubber)
        line('GT | Lower window reveal',[side_glass(u,.092) for u in seq(88)],.007,rubber)
        line('GT | Drip rail',[roof(u,.99) for u in seq(48)],.0035,carbon)
        grid('GT | Ice blue roof accent',[[roof(u,t*.0225)+Vector((0,0,.0013))
                                          for t in seq(3)] for u in seq(49)],ice,side<0)
        for a,b in ((-2.30,-1.56),(.91,2.4)):
            grid('GT | Ice blue spine',[[top(a+(b-a)*t,.013*u,.0014) for u in seq(3)]
                                         for t in seq(139)],ice,side<0)
        if side<0:
            def pane(v):
                p = rail(True,v,abs(.15-.436*v))
                p.y = (.15-.436*v)*(.741-.176*v+.026*sin(pi*v))
                return p
            line('GT | Wiper edge',[pane(.078+.834*v)+Vector((.003,0,.006)) for v in seq(42)],.006,rubber)
            line('GT | Wiper bow',[pane(.078+.834*v)+Vector((.006,0,.009+.019*sin(pi*v)))
                                     for v in seq(37)],.005,carbon)
            line('GT | Wiper arm',[pane(v*.497)+Vector((.012,.013*(1-v),.038)) for v in seq(38)],.008,carbon)

        # The dark optical pocket follows the curvature of the nose below the LED blades.
        def optic(t,v,h=.004):
            y = .482+.419*t
            x = 2.291-.263*t**1.03
            spread = (.013+.111*sin(pi*t)**.56+.092*t)*(1-.91*t**24)
            return top(x+(v-.50)*spread,y,h)
        grid('GT | Headlamp bezel',[[optic(t,v) for v in seq(26)] for t in seq(88)],lens,side>0)
        for v in (0,1):
            line('GT | Headlight gasket',[optic(t,v,.005) for t in seq(88)],.003,rubber)
        for a,b,v in ((.135,.505,.262),(.54,.91,.26),(.218,.865,.79)):
            lamps = [a+(b-a)*t for t in seq(38)]
            line('GT | Reflector channel',[optic(t,v,.007) for t in lamps],.009,reflector)
            line('GT | LED blade',[optic(t,v,.012) for t in lamps],.0053,lamp)
        for j in range(7):
            t = .328+j*.076
            line('GT | Projector ring',[optic(t+.027*cos(2*pi*q),.519+.111*sin(2*pi*q),.012)
                                        for q in seq(22)[:-1]],.0033,alloy,True)
            line('GT | Projector element',[optic(t+q,.512,.013) for q in (-.009,.009)],.005,lamp)
        # Bolted lower rear quarterlight and its turned-over seal.
        def reveal(u,v,d):
            return side_glass(u,v)+Vector((0.,side*d,0.))
        grid('GT | Window retainer',[[reveal(.144+.79*t,v,d) for v,d in
             ((.075,.001),(.085,.007),(.121,.007),(.131,.002))]
             for t in seq(48)],carbon,side>0)
        line('GT | Upper window edge',[reveal(.169+.74*t,.882,.002)
             for t in seq(52)],.004,rubber)
        for u in (.187,.251,.303,.368,.517,.717,.807,.871):
            at = reveal(u,.107,.006)
            grid('GT | Flush retainer stud',[[at+Vector((r*cos(2*pi*q),side*h,r*sin(2*pi*q)))
                 for q in seq(8)] for h,r in ((-.002,.005),(.002,.005),(.0028,.0032),(.003,.0001))],
                 alloy,side<0)

        # A cast socket is seated on the shoulder. The elliptical stanchion
        # and the swivel are in the same flex group as the pod on impact.
        def mount(x,y,z,rx,ry):
            return [(x+rx*cos(q*2*pi),side*(y+ry*sin(q*2*pi)),z) for q in seq(24)]
        grid('GT | Mirror stanchion base',[mount(*r) for r in (
            (.506,.792,.708,.062,.047),(.506,.792,.738,.058,.043),
            (.506,.792,.749,.049,.034),(.506,.792,.753,.037,.025))],rubber,side>0)
        grid('GT | Mirror stanchion',[mount(*r) for r in route([
            (.506,.792,.747,.037,.025),(.505,.802,.758,.033,.024),
            (.501,.843,.778,.024,.021),(.485,.902,.797,.022,.024),
            (.47,.942,.813,.023,.022),(.466,.943,.829,.021,.022)],5)],carbon,side>0)
        grid('GT | Mirror stanchion pivot',[mount(.466,.943,z,r,r) for z,r in
            ((.814,.022),(.817,.024),(.822,.024),(.825,.022))],alloy,side>0)
        grid('GT | Mirror stanchion seat',[mount(.466,.943,z,r,r) for z,r in
            ((.822,.022),(.826,.032),(.837,.037),(.851,.03))],rubber,side>0)
        def mirror_ring(x,y,z,w,h,rake):
            ring=[]
            for q in seq(40):
                u,v = cos(q*2*pi),sin(q*2*pi)
                a = w*u*(1.+.14*v*v)
                b = h*v*(1.+.23*u*u)*(1.-.086*u)
                ring.append((x-rake*a,side*(y+a),z+b+.061*a))
            return ring
        rings = route([(.411,.986,.88,.089,.045,.36),(.416,.986,.88,.098,.052,.34),
                       (.437,.986,.881,.102,.056,.285),(.468,.983,.882,.099,.056,.199),
                       (.509,.98,.882,.084,.044,.126),(.55,.965,.879,.048,.025,.052),
                       (.562,.961,.878,.007,.004,.0),(.5622,.961,.878,.0002,.0002,.0)],5)
        grid('GT | Aerodynamic mirror pod',[mirror_ring(*r) for r in rings],paint,side>0)
        # Scale the cant with radial distance so the centre of the convex
        # insert converges to a point without a vertical ridge.
        def inset(d,w,h):
            return mirror_ring(.411+d,.986,.88,w,h,.36)
        grid('GT | Mirror trim',[inset(*r) for r in (
            (.002,.09,.046),(-.003,.094,.049),(-.009,.092,.047),
            (-.011,.088,.044),(-.008,.085,.042),(.001,.084,.041))],rubber,side<0)
        radii = (.12,.28,.46,.64,.78,.9,1.)
        cap = [(.4,side*.986,.88)]
        faces = [(0,i+1,(i+1)%40+1) for i in range(40)]
        for t in radii:
            start = len(cap)
            cap.extend(inset(-.011+.006*t*t,.086*t,.043*t)[:-1])
            if start>1:
                for i in range(40):
                    a,b = start+i,start+(i+1)%40
                    faces.append((a-40,a,b,b-40))
        mesh('GT | Convex mirror',cap,faces,alloy,side>0)
        # Continue the ice-blue accent round the top of the outer cheek.
        line('GT | Mirror ribbon',[Vector(mirror_ring(*r)[3])+Vector((0,side*.0006,.0004))
                                    for r in rings[1:25]],.0022,ice)
        line('GT | Front parting seam',[top(2.242-.245*t**2,.913*t,.0015)
                                         for t in seq(64)],.0019,shadow)


_gt_build_body()

"""TrackLab race suit, helmet, harness and grips fitted to each cockpit in metres."""


# Seat offset from the GT pattern, steering centre X/Z, radius, rake,
# column base X/Z and helmet piping. All coordinates in metres.
TRUCK_SEATS = {
    'Ironvale': ((.390,-.134,1.222), .578,1.910,.192,27, .826,1.696, (.81,.401,.052)),
    'Kessel': ((1.770,-.136,.967), 1.955,1.652,.193,28, 2.329,1.362, (.20,.425,.791)),
    # All ten off-road cabs share a centre seat and the same column.
    'Ridgeback': ((.211,.343,1.888), .396,2.573,.193,28, .656,2.434, (.86,.397,.042)),
    'Boreal': ((1.440,-.136,.962), 1.675,1.643,.191,32, 1.984,1.356, (.045,.595,.604)),
}


# Chassis-local X/Y/Z and half-extents in metres, as projected by the HUD.
TRUCK_DASH = {
    'Ironvale': (.880,-.477,1.893,.086,.027),
    'Kessel': (2.225,-.479,1.645,.086,.027),
    'Ridgeback': (.615,0.,2.591,.086,.027),
    'Boreal': (1.895,-.479,1.651,.086,.027),
}


def seat_well(p, m, model):
    # The unoccupied cab box sealed over the seat. Replace its planar
    # upper face with a lined depression, retaining every outside vertex.
    (dx,dy,dz), *_ = TRUCK_SEATS[model]
    top = max(v[2] for v in p.points)
    i, = [i for i,f in enumerate(p.faces) if all(abs(p.points[j][2]-top)<1.e-6 for j in f)]
    rim = [p.points[j] for j in p.faces.pop(i)]
    p.indices.pop(i)
    p.smooth.pop(i)
    cx,cy = [(min(values)+max(values))*.5 for values in list(zip(*rim))[:2]]
    rx,ry = [(.5*(max(values)-min(values))) for values in list(zip(*rim))[:2]]
    # Give a central driver room to open both elbows at full lock.
    half_width = .455 if model=='Ridgeback' else .335
    def seat(z,t):
        return [(dx-.125+t*.515*(x-cx)/rx,-.343+dy+t*half_width*(y-cy)/ry,z) for x,y,_ in rim]
    lip = seat(top,1.)
    p.loft([rim,lip],m.ink if model=='Ridgeback' else m.paint,caps=False,smooth=False)
    base = seat(dz+.171,.944)
    p.loft([lip,seat(top-.01,.987),base],m.ink,caps=False,smooth=False)
    p._face(tuple(range(len(p.points)-len(base),len(p.points))),m.ink,False)


def truck_hub(model):
    (_,dy,_),x,z,*_ = TRUCK_SEATS[model]
    return x,-.343+dy,z


def truck_seat(p, m, model):
    """Cab-specific fixed bucket, shoulder slots, anchors and steering column."""
    import bpy
    from math import cos, sin, tau, radians
    (dx,dy,dz),x,z,r,tilt,base_x,base_z,_ = TRUCK_SEATS[model]
    y = -.343+dy
    c,s = cos(radians(tilt)),sin(radians(tilt))
    p.box((dx+.244,y,dz+.191),(.225,.345,.034),m.ink,.01)
    p.box((dx-.124,y,dz+.268),(.516,.433,.117),m.ink,.042,radius=.07)
    p.box((dx-.114,y,dz+.190),(.441,.356,.072),m.black,.018)
    p.box((dx-.431,y,dz+.735),(.114,.434,.721),m.ink,.047,radius=.109,n=4)
    p.box((dx-.376,y,dz+.564),(.088,.373,.317),m.black,.040,radius=.085)
    p.box((dx-.375,y,dz+.943),(.037,.278,.210),m.black,.016,radius=.060)
    p.rod((dx-.615,y-.241,dz+.721),(dx-.615,y+.241,dz+.721),.016,m.alloy,12)
    for sign in (-1,1):
        # Shell return and two bolted brackets link the back to the pan.
        p.box((dx-.377,y+sign*.173,dz+.378),(.161,.074,.204),m.ink,.031,radius=.053)
        p.rod((dx-.411,y+sign*.206,dz+.416),(dx-.308,y+sign*.206,dz+.304),.018,m.black)
        for x0,z0 in ((-.411,.416),(-.308,.304)):
            p.rod((dx+x0,y+sign*.22,dz+z0),(dx+x0,y+sign*.23,dz+z0),.011,m.alloy,6)
        p.box((dx-.125,y+sign*.186,dz+.356),(.448,.062,.14),m.black,.02,radius=.04)
        p.box((dx-.327,y+sign*.181,dz+.949),(.194,.05,.143),m.ink,.021,radius=.051)
        p.box((dx-.363,y+sign*.084,dz+.797),(.026,.086,.041),m.black,.008)
        p.box((dx-.348,y+sign*.084,dz+.797),(.009,.068,.024),m.ink,.004)
        p.rod((dx-.615,y+sign*.217,dz+.721),(dx-.442,y+sign*.201,dz+.506),.015,m.alloy)
        p.box((dx-.322,y+sign*.189,dz+.693),(.099,.045,.173),m.ink,.019)
    # The wheel and individually curled fingertips share this tilted plane.
    def rim(a):
        return (x+s*r*cos(a),y+r*sin(a),z+c*r*cos(a))
    p.rod((base_x,y,base_z),(x,y,z),.035,m.black,16)
    scene = bpy.context.scene
    moving = scene.get('race_moving_hands',False)
    if moving:
        p = type(p)('Truck steering rim','Steering')
    p.hose([rim(tau*i/64) for i in range(65)],.016,m.ink,12)
    p.hose([rim(.031*i) for i in range(-2,3)],.017,m.accent,14)
    p.turn((x,y,z),(c,0,-s),[(-.033,.035),(-.030,.049),(-.016,.055),(.019,.052),(.034,.036)],m.black,24)
    p.turn((x,y,z),(c,0,-s),[(-.036,.022),(-.032,.024)],m.alloy,20)
    for j in range(6):
        a=tau*j/6
        p.rod((x-.035*c+s*.033*cos(a),y+.033*sin(a),z+.035*s+c*.033*cos(a)),
              (x-.028*c+s*.033*cos(a),y+.033*sin(a),z+.028*s+c*.033*cos(a)),.004,m.alloy,6)
    # Open the upper sector so the instruments stay visible at full lock.
    spoke = 2.065 if moving else 1.72
    for a in (-spoke,spoke,3.14159):
        p.rod((x,y,z),rim(a),.013,m.black,10)
    if moving:
        p.link(scene)


def build(model,articulated=False):
    formula = model in ('Vela','Montier')
    if not formula and model not in ('GT', 'FunCup', *TRUCK_SEATS):
        raise ValueError(f'No fitted driver for {model}')
    compact = model == 'FunCup'
    import bpy
    import bmesh
    from math import cos, sin, tau, copysign
    from mathutils import Vector

    truck = model in TRUCK_SEATS
    if formula:
        from math import radians
        from pathlib import Path
        from runpy import run_path
        wx,_,wz = run_path(str(Path(__file__).with_name('race_open.py')))['HUB'][model]
        classic = model=='Montier'
        head_z = -.118 if classic else -.158
        c,s = cos(radians(14.)),sin(radians(14.))
    if truck:
        from math import radians
        (dx,dy,dz),wx,wz,wheel_r,tilt,_,_,trim = TRUCK_SEATS[model]
        c,s = cos(radians(tilt)),sin(radians(tilt))

    def finish(label, color, metal, rough):
        existing = bpy.data.materials.get("Cockpit " + label)
        if existing:
            return existing
        mat = bpy.data.materials.new("Cockpit " + label)
        if not mat.node_tree:
            mat.use_nodes = True
        mat.diffuse_color = (*color, 1)
        shader = mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = (*color, 1)
        shader.inputs['Metallic'].default_value = metal
        shader.inputs['Roughness'].default_value = rough
        return mat

    metal = finish("brushed alloy", (.54, .58, .62), .84, .28)
    graphite = finish("graphite", (.044, .049, .061), .55, .28)
    shell = finish("composite", (.018, .022, .032), .36, .34)
    suede = finish("microsuede", (.023, .027, .036), .02, .87)
    rubber = finish("rubber", (.008, .010, .013), .04, .69)
    belts = finish("slate webbing", (.040, .080, .115), .07, .61)
    ice = finish("helmet trim", trim, .22,.38) if truck else finish("ice blue", (.29, .59, .76), .22, .38)
    if formula:
        ice = finish("piping", (.83,.37,.025) if classic else (.53,.82,.018), .22, .36)
    red = finish("safety red", (.65, .025, .009), .24, .33)
    lens = finish("display", (.003, .010, .018), .25, .16)
    parts = {}

    # Accumulate closed sweeps by assembly and finish, including the small fasteners.
    def sweep(material, rows, close=False):
        if formula and group in ("helmet", "suit", "restraint"):
            def position(x,y,z):
                if group == "helmet":
                    return x+.066,y+.343,z+head_z+.005
                # Compress the seated pattern below the sternum. Feed the
                # shoulder belts behind the bucket instead of into the engine.
                h = .74-z
                width = .77-.165*max(0.,min(1.,h/.15))
                return (.066+max(-.267,x),width*(y+.343),z+head_z+.48*max(0.,h))
            rows = [[position(*p) for p in row] for row in rows]
        if compact and group in ("helmet", "suit", "restraint"):
            # Preserve the measured helmet profile. Seat the restraint with the
            # driver and draw the rear straps to the crossbar behind the bucket.
            def seat(x,y,z):
                return x+.166+.096*max(0.,-.34-x),y+.075,z+.186
            rows = [[seat(*p) for p in row] for row in rows]
        if truck and group in ("helmet", "suit", "restraint"):
            rows = [[(x+dx,y+dy,z+dz) for x,y,z in row] for row in rows]
        verts, faces = parts.setdefault((group, material), ([], []))
        start = len(verts)
        n = len(rows[0])
        for row in rows:
            verts.extend(row)
        for i in range(len(rows) if close else len(rows)-1):
            a, b = start + i*n, start + ((i+1) % len(rows))*n
            for j in range(n):
                k = (j+1) % n
                faces.append((a+j, a+k, b+k, b+j))
        if not close:
            faces.extend((tuple(range(start+n-1, start-1, -1)), tuple(range(len(verts)-n, len(verts)))))

    def tube(material, points, radius, sides=14, closed=False):
        p = list(map(Vector, points))
        axis = (p[1]-p[0]).orthogonal().normalized()
        rings = []
        for i, point in enumerate(p):
            prev = p[i-1] if i or closed else point
            after = p[(i+1) % len(p)] if i+1 < len(p) or closed else point
            tangent = (after-prev).normalized()
            normal = tangent.cross(axis).normalized()
            axis = normal.cross(tangent).normalized()
            rings.append([point + radius*(axis*cos(j*tau/sides)+normal*sin(j*tau/sides))
                          for j in range(sides)])
        sweep(material, rings, closed)

    def oval(t, exponent):
        return (copysign(abs(cos(t))**exponent, cos(t)), copysign(abs(sin(t))**exponent, sin(t)))

    # Z, centre X, centre Y, half-depth and half-width.
    def loft(material, levels, exponent=.54, count=32):
        curve = [oval(i*tau/count, exponent) for i in range(count)]
        sweep(material, [[(x+a*dx, y+b*dy, z) for a,b in curve] for z,x,y,dx,dy in levels])

    def pad(material, x, y, z, dx, dy, dz):
        loft(material, [(z+h*dz,x,y,dx*w,dy*w) for h,w in
                        [(-1,.72),(-.83,.94),(-.5,1),(.48,1),(.86,.95),(1,.76)]], .38, 24)

    def strap(material, line, width):
        sweep(material, [[(x+d, y+b, z) for d,b in
                         [(-.002,-width),(.002,-width),(.002,width),(-.002,width)]]
                         for x,y,z in line])

    # Reclined static endurance driver. Fit the visor and harness into the
    # actual head surround before posing the fingers around the tilted rim.
    cy = -.343
    def wheel(u,v,d=0.):
        if formula:
            return wx+s*v+c*d,u-copysign(.013 if classic else .024,u),wz+c*v-s*d
        if truck:
            return (wx+s*v+c*d,cy+dy+u+copysign(wheel_r-.149-v*v/(2*wheel_r),u),wz+c*v-s*d)
        if compact:
            # .142 x .131 m ellipse tipped forwards by the steering rake.
            return (.294+.381*v+.925*d,-.268+.953*u,.926+.925*v-.381*d)
        return (.115+.219*v+.976*d,cy+u,.699+.976*v-.219*d)
    pearl = finish("porcelain lacquer", (.81,.845,.87), .13, .22)
    group = "helmet"
    # Asymmetric front chin bar. The profile
    # records back and front X separately so the visor follows the brow.
    profile = [
        (.806,-.299,-.093,.080),(.814,-.311,-.061,.094),(.832,-.322,-.031,.109),
        (.862,-.337,-.026,.117),(.889,-.347,-.040,.122),(.912,-.354,-.052,.124),
        (.938,-.356,-.052,.125),(.972,-.354,-.056,.124),(1.004,-.346,-.065,.121),
        (1.026,-.337,-.078,.115),(1.052,-.316,-.102,.098),(1.071,-.289,-.126,.077),
        (1.084,-.254,-.162,.046),(1.089,-.227,-.191,.020),(1.090,-.211,-.206,.003)]
    def lid(a,z,depth=0.):
        for low,high in zip(profile,profile[1:]):
            if z<=high[0]:
                t = (z-low[0])/(high[0]-low[0])
                back,front,width = (u+t*(v-u) for u,v in zip(low[1:],high[1:]))
                x,y = oval(a,.91)
                return (.021+(front+back)*.5+x*((front-back)*.5+depth),cy+y*(width+depth),z)
        raise ValueError("Helmet height")
    sweep(pearl,[[lid(tau*i/52,z) for i in range(52)] for z,*_ in profile])
    # Thin, lipped strips follow the changing curvature, with turned edges.
    def strip(mat,begin,end,low,high,depth,steps=34):
        sweep(mat,[[lid(a,lo,depth-.0015),lid(a,lo,depth),lid(a,(lo+hi)*.5,depth),
                    lid(a,hi,depth),lid(a,hi,depth-.0015),lid(a,(lo+hi)*.5,depth-.0015)]
                   for a in [begin+(end-begin)*j/steps for j in range(steps+int(end!=tau))]
                   for lo,hi in [(low(a),high(a))]],end==tau)
    strip(rubber,0,tau,lambda a:.809,lambda a:.820,.002,44)
    # Pinlock screen with rounded corners, dark seal, ice blue brow and
    # a raised, hinged visor. Its side plates sit outside the seal.
    def bottom(a):
        return .917+.007*a*a+.015*(abs(a)/1.44)**12
    def top(a):
        return 1.004-.011*a*a-.009*(abs(a)/1.44)**12
    strip(rubber,-1.44,1.44,lambda a:bottom(a)-.004,lambda a:top(a)+.004,.003)
    strip(lens,-1.40,1.40,bottom,top,.005)
    strip(ice,-1.32,1.32,lambda a:top(a)-.009,top,.0065)
    strip(shell,0,tau,lambda a: .849+.022*(1-cos(a)),lambda a:.858+.047*(1-cos(a)),.0025,48)
    strip(ice,0,tau,lambda a:.845+.022*(1-cos(a)),lambda a:.849+.022*(1-cos(a)),.003,48)
    for sign in (-1,1):
        for mat,base,radius in ((rubber,.121,.023),(graphite,.128,.018),(metal,.131,.010),(shell,.133,.005)):
            tube(mat,[(-.176,cy+sign*base,.959),(-.176,cy+sign*(base+.004),.959)],radius,16)
        # Brow inlet and cheek vent slashes.
        for j in range(2):
            strip(graphite,(.28+j*.15)*sign,(.38+j*.15)*sign,lambda a:1.027,lambda a:1.036,.002,4)
        for j in range(3):
            strip(shell,(.65+j*.13)*sign,(.72+j*.13)*sign,
                  lambda a:.886+.01*abs(a),lambda a:.896+.01*abs(a),.0025,3)
        tube(metal,[lid(.88*sign,.961,.005),lid(.88*sign,.961,.009)],.005,10)
        # A tapered crown ribbon shares the pale blue of the GT pinstripe.
        strip(shell,.65*sign,2.38*sign,lambda a:1.021-.010*(abs(a)-.65)**2,
              lambda a:1.023+.019*sin((abs(a)-.65)*1.8)-.01*(abs(a)-.65)**2,.002,26)
        strip(ice,.7*sign,2.34*sign,lambda a:1.015-.01*(abs(a)-.65)**2,
              lambda a:1.019-.01*(abs(a)-.65)**2,.002,26)
    for slot in (.872,.884,.896):
        strip(rubber,-.29,.29,lambda a:slot,lambda a:slot+.006,.003,10)

    group = "suit"
    loft(belts,[(z,x,cy,dx,dy) for z,x,dx,dy in [
        (.301,-.137,.085,.118),(.326,-.132,.124,.155),(.390,-.140,.130,.157),
        (.450,-.155,.111,.145),(.495,-.16,.111,.146),(.508,-.161,.117,.148),
        (.534,-.171,.108,.142),(.579,-.17,.113,.148),(.618,-.18,.117,.151),
        (.694,-.191,.122,.163),(.739,-.199,.114,.174),(.765,-.202,.098,.165),
        (.786,-.209,.083,.125),(.798,-.216,.071,.089),(.802,-.221,.066,.070)]],.79,22)
    loft(suede,[(z,-.225,cy,r,r) for z,r in [(.773,.086),(.797,.088),(.802,.085),(.837,.069)]])
    tube(ice,[(-.102,cy,.765),(-.083,cy,.739),(-.067,cy,.694),(-.061,cy,.618),
              (-.055,cy,.579),(-.061,cy,.534),(-.042,cy,.508),(-.047,cy,.495),
              (-.042,cy,.450)],.0024,7)
    group = "restraint"
    for sign in (-1,1):
        def p(x,y,z):
            return (x,cy+sign*y,z)
        harness = [(-.615,.08,.721),(-.445,.074,.794),(-.298,.091,.802),
                   (-.218,.106,.804),(-.173,.107,.801),(-.134,.109,.786),
                   (-.110,.104,.764),(-.091,.103,.739),(-.075,.098,.694),
                   (-.074,.095,.658),(-.072,.09,.618),(-.065,.077,.579),
                   (-.064,.066,.542),(-.044,.051,.508),(-.038,.046,.482),(-.023,.024,.434)]
        # Turn the webbing over the shoulder, then drape across the convex chest.
        def belt_point(i,s,d):
            x,y,z = harness[i]
            turn = max(0.,min(1.,(i-3)*.25))
            return p(x+turn*(d-.48*s),y+s,z+(1-turn)*d)
        sweep(red,[[belt_point(i,s,d) for s,d in [(-.025,-.002),(-.025,.001),
                   (-.023,.003),(.023,.003),(.025,.001),(.025,-.002)]]
                   for i in range(len(harness))])
        for edge in (-1,1):
            tube(shell,[belt_point(i,edge*.022,.003) for i in range(len(harness))],.00145,6)
        # Short contrasting weave bars on the shoulder pull tabs.
        for i in (6,7):
            tube(ice,[belt_point(i,s,.004) for s in (-.014,.014)],.0024,6)
        pad(graphite,-.065,cy+sign*.095,.67,.011,.029,.029)
        for z in (.646,.687):
            pad(metal,-.054,cy+sign*.096,z,.004,.028,.004)
        strap(suede,[p(-.224,.13 if formula else .168,.346),p(-.085,.104 if formula else .152,.404),p(-.044,.101,.426),p(-.026,.024,.433)],.020)
    tube(metal,[(-.043,cy,.434),(-.014,cy,.434)],.036,20)
    tube(red,[(-.014,cy,.434),(-.006,cy,.434)],.024,20)

    # Varied section sweeps follow the elbows and bent wrists without
    # rigid capsule joints. Rings are ordered from shoulder to knuckles.
    def sleeve(mat,rows,count=14):
        axis = Vector((0,1,0))
        rings = []
        for j,(centre,r,w) in enumerate(rows):
            prev,following = rows[max(0,j-1)][0],rows[min(len(rows)-1,j+1)][0]
            tangent = (Vector(following)-Vector(prev)).normalized()
            up = tangent.cross(axis).normalized()
            axis = up.cross(tangent).normalized()
            rings.append([Vector(centre)+axis*(r*cos(tau*i/count))+up*(w*sin(tau*i/count)) for i in range(count)])
        sweep(mat,rings)
        return rings

    def gauntlet(b,g):
        """Soft overlapping wrist seal and angled elastic hem on the suit."""
        f = (g-b).normalized()
        up = f.cross(Vector((0,1,0))).normalized()
        out = up.cross(f)
        def band(mat,profile,slant=0.):
            rings = []
            for t,r in profile:
                ring = []
                for i in range(24):
                    a = tau*i/24
                    u,v = cos(a),sin(a)
                    wrinkle = .00085*sin(5*a+11*t)+.00045*cos(8*a-7*t)
                    side = (u*.94 if compact else u)*out
                    high = (.93 if compact else 1.019)*v*up
                    ring.append(b.lerp(g,t)+slant*u*f+(r+wrinkle)*(side+high))
                rings.append(ring)
            sweep(mat,rings)
        # Loose cloth gathers behind the cuff. Tuck each hem into its lining.
        band(belts,[(-.21,.020),(-.13,.042),(.006,.049),(.14,.051),(.31,.048),
                    (.43,.044),(.495,.046),(.53,.0437),(.572,.0458),(.61,.046),(.626,.044),
                    (.661,.0455),(.689,.041),(.75,.041),(.81,.039),(.87,.037),
                    (.91,.033),(.948,.029),(1.005,.027),(1.038,.017)])
        band(pearl,[(.662,.041),(.683,.0475),(.697,.0477),(.723,.043)],.005)
        band(belts,[(.693,.043),(.707,.0471),(.737,.0464),(.774,.043),(.808,.042),
                    (.834,.0426),(.85,.040),(.879,.0405),(.895,.039),(.918,.0375),(.928,.028)],.004)
        band(ice,[(.813,.041),(.819,.043),(.831,.0432),(.84,.041)],.004)

    def gloves(w):
        """Fitted palm over the individual finger roots, in the wheel plane."""
        # Shape the suede under the wrist. The outer knuckles sit farther
        # forward than the palm, where the fingers wrap around the rim.
        profile = [
            (.180,-.066,-.043,.014,.013),(.179,-.059,-.042,.027,.025),
            (.177,-.049,-.041,.032,.030),(.176,-.041,-.040,.033,.031),
            (.174,-.034,-.039,.032,.031),(.173,-.027,-.038,.033,.032),
            (.170,-.018,-.036,.034,.033),(.168,-.009,-.035,.035,.034),
            (.165,.001,-.034,.035,.033),(.163,.010,-.033,.035,.032),
            (.161,.020,-.031,.034,.031),(.158,.029,-.028,.031,.029),
            (.154,.038,-.023,.028,.026),(.151,.045,-.017,.022,.021),
            (.149,.050,-.012,.013,.012),(.148,.052,-.010,.006,.005)]
        def cloth(i,j,h=0.):
            u,v,d,r,a=profile[i]
            co,si=oval(tau*j/24,.86)
            return Vector(w(u+(r+h)*si,v,d-(a+h)*co))
        sweep(suede,[[cloth(i,j) for j in range(24)] for i in range(len(profile))])

        # Rolled side seam and a shaped reinforcement over each knuckle.
        # All panel borders follow sampled stations of the actual glove.
        tube(shell,[cloth(i,-4,.0002) for i in range(2,14)],.00114,5)
        for i in (4,7,10,12):
            rows=[]
            for t,h in ((.05,-.001),(.21,.00095),(.85,.0016),(1.54,.00095),(1.79,-.001)):
                def patch(j,r):
                    # Round off each end over the knuckle without stacking
                    # adjacent panels in the valley between the fingers.
                    x=.85+(t-.85)*(1-.073*(j-3.5)**2)
                    k=i+int(x)
                    return cloth(k,j,r).lerp(cloth(k+1,j,r),x-int(x))
                rows.append([patch(j,z) for j,z in ((1,-.002),(1,-.0005),(2,h*.75),(3,h),
                            (4,h*.86),(5,h*.65),(6,-.0005),(6,-.003),(2,-.003))])
            sweep(shell,rows)
        # Thin flexible transfers rise less than a millimetre. Sink the
        # underside into the fabric and ease the ends over each seam.
        for start,end,mat in ((4,10,ice),(6,11,belts)):
            line=[]
            for i in range(start,end+1):
                t=(i-start)/(end-start)
                x=-3.8+3.99*t**.68
                width=.065+.16*sin(.5*tau*t)
                row=[]
                for u,h in ((-1,-.0012),(-1,.0005),(0,.00081),(1,.0005),(1,-.0012)):
                    j=x+u*width
                    k=int(j//1)
                    row.append(cloth(i,k,h).lerp(cloth(i,k+1,h),j-k))
                line.append(row)
            sweep(mat,line)
        for i in (3,5,7,9,11):
            a=cloth(i,-3,.0004)
            tube(ice,[a,a.lerp(cloth(i+1,-3,.0004),.51)],.00058,5)
        for j,(v,scale) in enumerate(((.034,1.),(.013,1.02),(-.008,.965),(-.027,.87))):
            # Curl each padded fingertip, easing the projection of the pinky.
            path=[(.173,-.03,.010),(.176,-.017,.0108),(.176,-.005,.011),
                  (.174,.008,.0105),(.167,.019,.010),(.157,.026,.0098),
                  (.151,.028,.0094),(.139,.025,.009),(.130,.018,.0084),
                  (.127,.012,.0061),(.126,.009,.0024)]
            pts=[(w(.156+(u-.156)*scale-(.006 if compact else 0.),v+(j-1)*.0004*k,d*scale),r*scale,r*.92*scale)
                 for k,(u,d,r) in enumerate(path)]
            if (compact and j in (1,2)) or (not compact and j==0):
                pts=pts[:6]+[(w(.147,v,.029),.008,.007),(w(.139,v,.030),.003,.003)]
            finger=sleeve(shell,pts,9)
            tube(belts,[row[1] for row in finger[2:9]],.0012,5)
            tube(ice,[row[2] for row in finger[2:5]],.0011,5)
        thumb=sleeve(suede,[(w(u+(0. if compact else .013),v,d),r,r*.96) for u,v,d,r in [
            (.158,-.037,-.039,.012),(.146,-.031,-.04,.016),(.133,-.022,-.038,.017),
            (.120,-.011,-.033,.016),(.113,-.001,-.028,.0145),(.110,.010,-.024,.013),
            (.111,.019,-.020,.0118),(.113,.025,-.017,.0084),(.115,.029,-.014,.0038)]],12)
        tube(belts,[row[3] for row in thumb[1:8]],.0012,6)

    joints = {}
    for sign in (-1,1):
        def w(u,v,d=0.):
            return wheel(sign*u,v,d)
        group = "sleeves"
        if articulated:
            # The gloves travel with the rim. Each tailored sleeve is split at
            # its rounded elbow, with pivot centres measured on the sitting pose.
            hand = 'L' if sign < 0 else 'R'
            if formula:
                a = Vector((-.109,sign*.150,.737+head_z))
                b = Vector((.026,sign*.168,.577+head_z))
            elif truck:
                a = Vector((dx-.170,cy+dy+sign*.178,dz+.737))
                b = Vector((dx-.190+.22*(wx-dx),cy+dy+sign*.233,dz+.539))
            elif compact:
                a = Vector((-.025,-.268+sign*.183,.931))
                b = Vector((.102,-.268+sign*.219,.789))
            else:
                a = Vector(p(-.165,.177,.737))
                b = Vector(p(-.062,.224,.563))
            g = Vector(w(.177,-.045,-.054 if formula else -.040))
            group = 'Upper'+hand
            joints[group] = a
            def limb(mat, start, end, rows):
                if formula:
                    rows = [(t,r*.9) for t,r in rows]
                sleeve(mat,[(start.lerp(end,t),r*(.94 if compact else 1.),r*(.93 if compact else 1.019)) for t,r in rows],12)
            limb(belts,a,b,[(-.20,.029),(-.13,.052),(.02,.060),(.20,.062),
                            (.46,.055),(.63,.054),(.79,.055),(.89,.053),
                            (1.,.049),(1.12,.04),(1.2,.018)])
            for color,t in ((belts,.36),(ice,.42)):
                limb(color,a,b,[(t,.060),(t+.06,.059)])
            group = 'Fore'+hand
            joints[group] = b
            if not truck:
                gauntlet(b,g)
            else:
                limb(belts,b,g,[(-.21,.02),(-.13,.042),(.006,.049),(.14,.051),
                                (.31,.048),(.47,.044),(.61,.046),(.65,.044),
                                (.85,.037),(.96,.033),(1.029,.026)])
                for color,t0,t1,r in ((pearl,.69,.76,.048),(belts,.76,.87,.043),(ice,.87,.9,.041)):
                    limb(color,b,g,[(t0,r),(t1,r)])
        elif truck:
            # Offsets come from the actual bucket, elbow cup and rim. Keep
            # glove dimensions at 1:1 across the different wheel diameters.
            def arm(x,y,z):
                return Vector((x,cy+dy+sign*y,z))
            a=arm(dx-.197,.166,dz+.740)
            b=arm(dx-.206+.22*(wx-dx),.243,dz+.539)
            g=Vector(w(.177,-.045,-.040))
            def elbow(t):
                return a.lerp(b,t)
            def cuff(t):
                return b.lerp(g,t)
            sleeve(belts,[(arm(dx-.233,.133,dz+.751),.047,.048),
                          (a,.067,.067),(elbow(.23),.069,.070),(elbow(.46),.062,.062),
                          (elbow(.68),.058,.060),(elbow(.81),.061,.062),
                          (elbow(.91),.057,.059),(b,.053,.054),(cuff(.12),.054,.054),
                          (cuff(.25),.049,.051),(cuff(.46),.046,.048),
                          (cuff(.68),.048,.050),(cuff(.83),.045,.046),(g,.034,.036)])
            for color,t in ((shell,.36),(ice,.42)):
                sleeve(color,[(elbow(u),.067,.068) for u in (t,t+.061)])
            for color,t0,t1,r in ((pearl,.69,.76,.050),(shell,.76,.87,.049),(ice,.87,.90,.045)):
                sleeve(color,[(cuff(u),r,r) for u in (t0,t1)])
        elif compact:
            # Raised elbows above the Cup's enclosed sill, bent to reach the
            # short column. Cuff rings follow the change of sleeve section.
            def arm(x,y,z):
                return (x,-.268+sign*y,z)
            sleeve(belts,[(arm(x,y,z),r,r*1.02) for x,y,z,r in [
                (-.071,.124,.945,.041),(-.035,.162,.926,.058),(-.012,.179,.911,.063),
                (.014,.186,.882,.057),(.03,.192,.862,.055),(.048,.196,.85,.051),
                (.068,.198,.849,.049),(.086,.2,.857,.048),(.107,.197,.875,.046),
                (.124,.19,.885,.046),(.136,.185,.891,.049),(.149,.181,.897,.042),
                (.168,.178,.902,.038)]])
            for mat,edge in ((shell,-.012),(ice,0.)):
                sleeve(mat,[(arm(.007+t*.73,.184+t*.3,.891-t),.061,.063)
                             for t in (edge,edge+.012)])
            for mat,low,hi,r in ((pearl,.112,.129,.048),(shell,.129,.151,.049),(ice,.150,.157,.045)):
                sleeve(mat,[(arm(x,.194-(x-.112)*.36,.878+(x-.112)*.50),r,r) for x in (low,hi)])
        else:
            sleeve(belts,[(p(x,y,z),r,r*1.04) for x,y,z,r in [
                (-.232,.127,.755,.046),(-.198,.161,.743,.064),(-.172,.174,.724,.068),
                (-.146,.193,.686,.060),(-.130,.205,.640,.058),(-.120,.207,.623,.060),
                (-.116,.209,.609,.056),(-.086,.209,.567,.052),(-.056,.208,.558,.052),
                (-.028,.208,.567,.051),(.013,.199,.591,.049),(.034,.191,.611,.047),
                (.041,.188,.618,.050),(.049,.186,.623,.045),(.073,.176,.647,.040)]])
            # A short, close-fitting two-colour band above the elbow.
            for mat,edge in ((shell,-.012),(ice,0.)):
                sleeve(mat,[(p(-.132+t*.3,.204+t*.2,.644-t),.063,.068)
                             for t in (edge,edge+.012)])
            for material,low,hi,r in ((pearl,.040,.055,.05),(shell,.055,.08,.048),(ice,.079,.084,.042)):
                sleeve(material,[(p(x,.19-(x-.04)*.35,.618+(x-.04)*.84),r,r) for x in (low,hi)])
        group = "driving gloves"
        tailored = articulated and not truck
        if tailored:
            gloves(w)
        elif articulated:
            # Rounded suede return under the cuff, raised knuckle seam and two
            # matching marks that follow the swept fabric over the back of the hand.
            rings = sleeve(suede,[(w(u,v,d),r,h) for u,v,d,r,h in [
                (.185,-.068,-.046,.011,.014),(.181,-.060,-.043,.026,.027),
                (.177,-.049,-.040,.033,.031),(.173,-.033,-.037,.033,.034),
                (.168,-.012,-.034,.033,.036),(.164,.008,-.033,.033,.036),
                (.161,.027,-.029,.029,.033),(.157,.038,-.023,.024,.027),
                (.154,.045,-.017,.017,.024),(.152,.051,-.012,.011,.012),
                (.150,.053,-.009,.004,.006)]],16)
            def stitch(row,column):
                return rings[row][(4+column*sign)%16]
            for j in (-2,2):
                tube(shell,[stitch(i,j) for i in range(2,9)],.0019,6)
            for i,mat in ((4,belts),(5,ice)):
                tube(mat,[stitch(i,side).lerp(stitch(i+1,side),.31*(2-abs(side)))
                          for side in range(-2,3)],.0026,7)
        else:
            sleeve(suede,[(w(u,v,d),r,h) for u,v,d,r,h in [
                (.182,-.056,-.039,.039,.037),(.17,-.034,-.037,.035,.036),
                (.164,.008,-.033,.033,.040),(.161,.035,-.027,.025,.032),
                (.154,.045,-.017,.017,.024)]])
        if not tailored:
            for j in range(4):
                v = .036-.021*j
                # Individual fingertips curl forward and around the rim.
                line=[w(.164,v,-.021),w(.174,v,-.009),w(.174,v,.006),
                      w(.163,v,.021),w(.149,v,.027),w(.133,v,.023),w(.127,v,.012)]
                tube(shell,line,.0108,9)
                tube(belts,line[1:4],.0112,9)
                tube(ice,line[1:3],.0116,9)
            tube(suede,[w(.156,-.026,-.037),w(.128,-.012,-.033),
                        w(.115,.006,-.022),w(.116,.018,-.015)],.014,12)
            tube(ice,[w(.190,-.028,-.030),w(.196,.001,-.034),w(.186,.029,-.028)],.003,7)
        if truck:
            group = "suit"
            sleeve(belts,[(p(x,y,z),r,r) for x,y,z,r in [
                (-.184,.077,.376,.064),(-.115,.079,.394,.071),(.010,.09,.401,.071),
                (.095,.093,.405,.067),(.150,.093,.390,.065),(.182,.095,.349,.054),
                (.211,.097,.285,.047),(.226,.101,.238,.037)]])
            loft(suede,[(h,x,cy+sign*.101,a,b) for h,x,a,b in [
                (.208,.259,.069,.043),(.226,.254,.067,.041),(.265,.235,.047,.038)]],.65,14)
            continue
        if compact or formula:
            continue  # The enclosed tub conceals legs and pedals.
        group = "suit"
        sleeve(belts,[(p(*pos),r,r) for pos,r in [
            ((-.190,.076,.368),.059),((-.093,.075,.380),.077),((.038,.073,.408),.072),
            ((.143,.081,.423),.068),((.219,.086,.434),.062),((.26,.083,.434),.059),
            ((.306,.084,.403),.055),((.387,.088,.321),.050),((.429,.088,.277),.039)]])
        loft(suede,[(.206,.45,cy+sign*.089,.045,.041),(.229,.452,cy+sign*.089,.063,.042),
                    (.260,.451,cy+sign*.089,.061,.042),(.286,.468,cy+sign*.089,.048,.041),
                    (.327,.489,cy+sign*.089,.017,.032)],.72,12)

    if articulated and not formula:
        # Fixed data logger. The cockpit HUD projects its live values onto
        # this face. Keep it independent of the wheel and all damage poses.
        group = "instrument pack"
        if truck:
            x,y,z,w,h = TRUCK_DASH[model]
        elif compact:
            x,y,z,w,h = .365,-.268,.967,.0465,.0155
        else:
            x,y,z,w,h = .365,-.343,.848,.090,.023
        def face(u,v,d=0.):
            return (x+.22*v+d,y+u,z+v-.22*d)

        def case(mat,levels,offset=0.,height=0.):
            n = 8 if offset else 24
            rim = [oval(j*tau/n,.27) for j in range(n)]
            sweep(mat,[[face(offset+a*u,height+b*v,d) for u,v in rim] for a,b,d in levels])

        # Two-piece die-cast housing, dark screen and inset neutral lenses.
        # The moulded surround seats into the shelf on the Cup. The GT
        # uses the crown of the stitched binnacle and a pair of cradles.
        depth = .035 if compact else .053
        side = w+.012
        top = h+.008
        case(graphite,[(side-.003,top-.003,.002),(side,top,.005),
                       (side,top,.014),(side-.006,top-.004,depth)])
        case(shell,[(side-.004,top-.003,.001),(side-.002,top-.001,.002),
                    (side-.002,top-.001,.004)])
        case(suede,[(w+.001,h+.001,0.),(w+.002,h+.002,.0016)])
        for i in range(10):
            # One independent recess per LED. Never bake in a shift point.
            u = (i-4.5)*.2*w
            case(shell,[(.079*w,.107*h,-.00028),(.085*w,.12*h,.00024)],u,.76*h)
            case(graphite,[(.062*w,.075*h,-.00063),(.069*w,.088*h,-.00022)],u,.76*h)
        for sign in (-1,1):
            u = sign*(w+.006)
            for v in (-h*.74,h*.74):
                tube(metal,[face(u,v,.0014),face(u,v,-.0002)],.00285,10)
                tube(shell,[face(u,v,.0002),face(u,v,-.0004)],.00155,6)
            if model == "GT":
                pad(graphite,.385,y+sign*.066,.807,.026,.014,.017)
                tube(metal,[(.358,y+sign*.066,.811),(.365,y+sign*.066,.811)],.0037,8)
        if truck:
            # Glass-fibre pedestal rising from each cab's dash shelf.
            base = {'Ironvale':1.764, 'Kessel':1.4115, 'Boreal':1.3735, 'Ridgeback':2.498}[model]
            loft(suede,[(base-.022,x+.033,y,.076,.173),
                        (base+.014,x+.034,y,.072,.161),
                        (z-.063,x+.028,y,.044,.116),
                        (z-.035,x+.026,y,.037,.106),
                        (z-.018,x+.032,y,.029,.085)],.46,24)
            for sign in (-1,1):
                edge = y+sign*.076
                tube(graphite,[(x-.012,edge,z-.030),(x-.016,edge,z-.049),
                               (x+.006,edge,z-.062)],.011,8)
                tube(metal,[(x-.028,edge,z-.046),(x-.022,edge,z-.046)],.0046,8)
                tube(shell,[(x-.029,edge,z-.046),(x-.027,edge,z-.046)],.0024,6)
            # Moulded slots below the logger, above the column.
            for j in range(3):
                a = x-.017-.0016*j
                b = z-.046-.008*j
                tube(shell,[(a,y-.049,b),(a,y+.049,b)],.0029,8)
        elif not compact:
            # The GT harness is sealed into the base between the brackets.
            loft(shell,[(.782,.407,y,.033,.066),(.797,.402,y,.037,.063),
                        (.817,.394,y,.026,.049),(.826,.39,y,.018,.041)],.39,16)
        # A bonded sun lip across the top of the case.
        sweep(shell,[[face(u,v,d) for v,d in (
            (top-.003,.008),(top-.003,-.009),(top-.002,-.010),
            (top,-.009),(top+.001,.005),(top,.011))]
            for u in (-side+.004,side-.004)])

    for (name,mat),(vertices,faces) in parts.items():
        part = 'DriverHead' if name == 'helmet' else 'Driver'
        if articulated and name=='driving gloves':
            part = 'Steering'
        elif name in joints:
            part = name
        name = model+' '+name
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices,[],faces)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        for face in bm.faces:
            face.smooth = len(face.verts) == 4
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(mat)
        mesh.update()
        obj = bpy.data.objects.new(name + " " + mat.name,mesh)
        obj['race_driver'] = part
        if part in joints:
            obj['race_pivot'] = tuple(joints[part])
        bpy.context.scene.collection.objects.link(obj)

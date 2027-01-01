"""TrackLab race suit, helmet, harness and grips fitted to each cockpit in metres."""


def build(model):
    if model not in ('GT', 'FunCup'):
        raise ValueError(f'No fitted driver for {model}')
    compact = model == 'FunCup'
    import bpy
    import bmesh
    from math import cos, sin, tau, copysign
    from mathutils import Vector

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
    ice = finish("ice blue", (.29, .59, .76), .22, .38)
    red = finish("safety red", (.65, .025, .009), .24, .33)
    lens = finish("display", (.003, .010, .018), .25, .16)
    parts = {}

    # Accumulate closed sweeps by assembly and finish, including the small fasteners.
    def sweep(material, rows, close=False):
        if compact and group in ("helmet", "suit", "restraint"):
            # Preserve the measured helmet profile. Seat the restraint with the
            # driver and draw the rear straps to the crossbar behind the bucket.
            def seat(x,y,z):
                return x+.166+.096*max(0.,-.34-x),y+.075,z+.186
            rows = [[seat(*p) for p in row] for row in rows]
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
        if compact:
            # .142 x .131 m ellipse tipped forwards by the steering rake.
            return (.233+.381*v+.925*d,-.268+.953*u,.938+.925*v-.381*d)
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
        strap(suede,[p(-.224,.168,.346),p(-.085,.152,.404),p(-.044,.101,.426),p(-.026,.024,.433)],.020)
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

    for sign in (-1,1):
        def w(u,v,d=0.):
            return wheel(sign*u,v,d)
        group = "sleeves"
        if compact:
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
        sleeve(suede,[(w(u,v,d),r,h) for u,v,d,r,h in [
            (.182,-.056,-.039,.039,.037),(.17,-.034,-.037,.035,.036),
            (.164,.008,-.033,.033,.040),(.161,.035,-.027,.025,.032),
            (.154,.045,-.017,.017,.024)]])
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
        if compact:
            continue  # The enclosed tub conceals legs and pedals.
        group = "suit"
        sleeve(belts,[(p(*pos),r,r) for pos,r in [
            ((-.190,.076,.368),.059),((-.093,.075,.380),.077),((.038,.073,.408),.072),
            ((.143,.081,.423),.068),((.219,.086,.434),.062),((.26,.083,.434),.059),
            ((.306,.084,.403),.055),((.387,.088,.321),.050),((.429,.088,.277),.039)]])
        loft(suede,[(.206,.45,cy+sign*.089,.045,.041),(.229,.452,cy+sign*.089,.063,.042),
                    (.260,.451,cy+sign*.089,.061,.042),(.286,.468,cy+sign*.089,.048,.041),
                    (.327,.489,cy+sign*.089,.017,.032)],.72,12)

    for (name,mat),(vertices,faces) in parts.items():
        part = 'DriverHead' if name == 'helmet' else 'Driver'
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
        bpy.context.scene.collection.objects.link(obj)

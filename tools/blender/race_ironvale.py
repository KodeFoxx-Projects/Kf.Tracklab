"""Ironvale RT. Original cab sections and truck hardware, +X nose, Z up, metres."""
from math import cos, sin, pi, tau
from pathlib import Path
from runpy import run_path

_rear_parts=run_path(str(Path(__file__).with_name("race_truck_rear.py")))


_here = Path(__file__).parent
_parts = run_path(str(_here/'race_parts.py'))
Part, Finishes, wheel = (_parts[k] for k in ('Part','Finishes','wheel'))
_kit = run_path(str(_here/'Trucks/cabs.py'))['KITS']['Ironvale']


def _panels(scene, m):
    """Split the cab kit into four editable shells. Align the arches with ±1.85 m."""
    for (offset,stations),name in zip(_kit,('Cab crown','Bonnet','Wheel brow')):
        for side in (-1,1) if offset else (0,):
            part = Part(name + (' L' if side<0 else ' R' if side else ''),
                        'CornerL' if side<0 else 'CornerR' if side>0 else 'Body')
            rows = []
            for d,w,b,h in stations:
                # The original game kit had its front arch centred at 1.76 m.
                x = -d + (.09 if side else 0)
                if name=='Wheel brow' and b>1.:
                    # Recess the underside of the pressed brow for the
                    # full bump stop stroke, keeping the outer crown.
                    b += .042
                half = [(0,1),(.48,.993),(.76,.963),(.914,.878),(.986,.693),
                        (1,.417),(.995,.112),(.954,.015),(.772,0),(0,0)]
                ring = half+[(-y,t) for y,t in reversed(half[1:-1])]
                # The inside shoulder sweeps below the shoulder crease at
                # full steering lock. Tuck just the lower bonnet return in.
                def section(y,t):
                    z=b+t*(h-b)
                    clearance=min(1,max(0,(1.32-z)/.41)) if name=='Bonnet' else 0
                    return x,side*offset+y*min(w/2,w/2*(1-clearance)+.52*clearance),z
                rows.append([section(y,t) for y,t in ring])
            part.loft(rows,m.paint)
            obj = part.link(scene)
            mod = obj.modifiers.new('Continuous rolled shell','SUBSURF')
            mod.levels = mod.render_levels = 2
            if name=='Cab crown' and scene.get('race_seated',False):
                # Recess only the inner headlining over the two seat wells.
                import bpy
                bpy.context.view_layer.update()
                mesh=bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
                obj.modifiers.clear()
                obj.data=mesh
                for v in mesh.vertices:
                    x,y,z=v.co
                    if z<2.31 and -.399<x<.778 and abs(y)<.869:
                        v.co.z+=.066*min(1.,(.869-abs(y))/.158,(.778-x)/.257,(x+.399)/.235)
                mesh.update()


def _backlight(p,m):
    """Pressed rear wall and continuous gasket around the existing cab glass."""
    def frame(x,w,h,r,z=2.025):
        return [(x,y,z+t) for y,t in _parts['rounded'](w,h,r,5)]
    # Walk from the inside of the aperture out to the door returns and
    # back into the rebate. Nothing spans the opening except the pane.
    rim = [frame(*row) for row in (
        (-.584,1.204,.414,.057),(-.584,1.822,.681,.064,1.978),
        (-.618,1.919,.754,.092,1.978),(-.699,1.92,.76,.093,1.978),
        (-.739,1.892,.737,.088,1.978),(-.755,1.832,.702,.074,1.978),
        (-.755,1.388,.551,.097),(-.762,1.354,.526,.089),
        (-.767,1.298,.497,.08),(-.762,1.245,.456,.063),
        (-.744,1.204,.414,.057))]
    p.loft(rim+[rim[0]],m.paint,caps=False,flip=True)
    seal = [frame(*row) for row in (
        (-.761,1.291,.494,.079),(-.779,1.284,.487,.078),
        (-.788,1.256,.465,.067),(-.787,1.205,.424,.06),
        (-.781,1.187,.408,.055),(-.766,1.185,.403,.054),
        (-.753,1.202,.42,.056))]
    p.loft(seal+[seal[0]],m.ink,caps=False,flip=True)
    # The retaining tabs straddle the gasket, clear of the driver aperture.
    for y in (-.489,-.205,.205,.489):
        p.box((-.784,y,1.783),(.024,.043,.061),m.black,.005,radius=.016)
        p.rod((-.796,y,1.775),(-.8,y,1.775),.008,m.alloy,6)
    for s in (-1,1):
        # Folded shoulders transfer the vertical exhaust bracket loads.
        p.loft([[(-x,s*(.727+off*amp),z) for x,off in
                 ((.742,-.054),(.765,-.035),(.781,-.019),
                  (.781,.019),(.765,.035),(.742,.054))]
                for z,amp in ((1.687,.42),(1.72,.88),(1.805,1.),(2.149,1.),
                              (2.189,.79),(2.21,.34))],m.paint,flip=s>0)
        # Recessed pressure relief duct below the belt line. Its vanes
        # are open underneath and sit behind a turned perimeter lip.
        y=s*.53
        p.box((-.762,y,1.473),(.058,.366,.269),m.black,.016,radius=.055,n=3)
        p.box((-.78,y,1.473),(.034,.32,.227),m.ink,.009,radius=.037,n=3)
        for z in (1.411,1.47,1.529):
            p.loft([[(-x,y+t,z+h*w) for x,h in
                     ((.786,.035),(.812,.033),(.848,.004),(.849,-.008),
                      (.841,-.009),(.809,.023),(.786,.025))]
                    for t,w in ((-.145,.47),(-.125,1.),(.125,1.),(.145,.47))],m.black,flip=True)
        # A pressed rib either side of the umbilical sockets.
        p.loft([[(-x,s*.233+off*w,z) for x,off in
                 ((.758,-.049),(.78,-.032),(.786,-.02),
                  (.786,.02),(.78,.032),(.758,.049))]
                for z,w in ((1.372,.33),(1.398,.87),(1.424,1.),
                            (1.555,1.),(1.587,.87),(1.609,.33))],m.paint,flip=True)
    p.box((-.77,0,1.66),(.04,1.645,.021),m.ink,.006,radius=.009)


def _cab(scene, m):
    cab = Part('Cab skin, screens and mirrors')
    cab.box((.158,0,1.103),(1.85,1.984,1.167),m.paint,.046,axis=1,radius=.098,n=5)
    if scene.get('race_seated',False):
        run_path(str(_here/'race_driver.py'))['seat_well'](cab,m,'Ironvale')
    _backlight(cab,m)
    cab.box((-.778,0,2.025),(.008,1.217,.439),m.glass,.002,radius=.06,n=5)
    # Bowed windscreen and side glazing meet the compound radius of the header.
    def screen(u,v):
        return (1.09-.276*v+.048*(1-u*u),u*(.939-.067*v),1.659+.706*v+.021*(1-u*u))
    cab.loft([[screen(i/16-1,j/12) for i in range(33)] for j in range(13)],
             m.glass,closed=False,caps=False)
    for h in (0,1):
        cab.hose([screen(i/16-1,h) for i in range(33)],.022,m.ink)
    cab.rod(screen(0,0),screen(0,1),.027,m.alloy)
    for j in range(-2,3):
        cab.box((.858,j*.352,2.478),(.123,.149,.066),m.ink,.014)
        cab.box((.921,j*.352,2.478),(.023,.128,.045),m.amber,.009)
    for s in (-1,1):
        def flank(x,v):
            return (x,s*(.949-.061*v),1.665+.70*v)
        cab.loft([[flank(-.607,v),flank(1.073-.276*v,v)] for v in (0,1)],
                 m.glass,closed=False,caps=False,flip=s>0)
        for x in (-.579,-.359):
            cab.rod(flank(x,0),flank(x,1),.042,m.paint)
        cab.rod(screen(s,0),screen(s,1),.052,m.paint,16)
        cab.rod(flank(-.6,.02),flank(1.062,.02),.019,m.ink)
        cab.rod((.93,s*.943,1.82),(.98,s*1.22,1.855),.022,m.alloy)
        cab.rod((.842,s*.902,2.249),(.98,s*1.22,2.157),.021,m.alloy)
        cab.box((.98,s*1.22,2.005),(.126,.172,.434),m.black,.026,radius=.055,n=4)
        cab.box((.914,s*1.22,2.005),(.012,.139,.393),m.rim,.004,radius=.048,n=4)
        # Door shuts and vinyl remain on the cab when a wheel brow departs.
        for x in (-.362,.896):
            cab.rod((x,s*.994,.613),(x,s*.994,1.618),.0045,m.ink,6)
        cab.box((-.251,s*.998,1.525),(.156,.021,.04),m.black,.008,axis=1)
        cab.box((.315,s*.997,1.30),(.50,.009,.517),m.white,.003,axis=1,radius=.024)
        cab.text('41',m.black,lambda u,v:(.315-s*.363*u,s*1.005,1.304+.406*v))
        cab.text('TRACKLAB',m.white,lambda u,v:(.288-s*.803*u,s*.998,.944+.106*v))
        cab.box((.112,s*.998,.799),(1.567,.009,.072),m.accent,.003,axis=1)
        # Fine wiper arms keyed to the curved screen rather than the bonnet.
        def blade(u,v):
            x,y,z = screen(s*u,v)
            return x+.023,y,z
        cab.wipers().rod(blade(.804,.014),blade(.427,.101),.008,m.black)
        cab.wipers().hose([blade(.095+i*.043,.081+.003*i) for i in range(18)],.009,m.ink)
    cab.link(scene)

    cockpit = Part('Harness, frame and instrument binnacle')
    cockpit.box((.846,0,1.687),(.395,1.79,.154),m.black,.053)
    for side in (-1,1):
        cockpit.rod((-.443,side*.762,1.47),(-.443,side*.762,2.312),.032,m.alloy)
        cockpit.rod((-.443,side*.762,1.59),(-.443,-side*.762,2.289),.026,m.alloy)
        cockpit.rod((-.443,side*.762,2.312),(.663,side*.762,2.312),.026,m.alloy)
        cockpit.rod((.663,side*.762,2.312),(.957,side*.798,1.667),.026,m.alloy)
    if scene.get('race_seated',False):
        run_path(str(_here/'race_driver.py'))['truck_seat'](cockpit,m,'Ironvale')
    else:
        cockpit.box((-.091,-.477,1.926),(.182,.508,.827),m.ink,.064,radius=.114,n=5)
        for s in (-1,1):
            cockpit.box((.034,-.477+s*.225,2.19),(.285,.084,.173),m.ink,.028)
            cockpit.box((.011,-.477+s*.093,1.911),(.031,.063,.527),m.paint,.009)
        cockpit.rod((.84,-.477,1.66),(.489,-.477,1.86),.045,m.black)
        cockpit.hose([(.489+.075*sin(tau*i/40),-.477+.211*cos(tau*i/40),
                        1.86+.194*sin(tau*i/40)) for i in range(41)],.017,m.ink,10)
        cockpit.rod((.489,-.687,1.86),(.489,-.267,1.86),.012,m.alloy)
    cockpit.link(scene)


def _front(scene, m):
    nose = Part('Plated grille and bumper')
    nose.box((2.903,0,1.003),(.105,1.082,1.088),m.alloy,.04,radius=.102,n=6)
    nose.box((2.955,0,1.012),(.021,.966,.97),m.ink,.007,radius=.072,n=6)
    for i in range(-31,32):
        nose.rod((2.967,-.457,1.012+i*.0149),(2.967,.457,1.012+i*.0149),.0025,m.black,5)
    for i in range(-5,6):
        nose.box((2.979,i*.081,1.011),(.032,.026,.909),m.rim,.008,n=2)
    nose.box((3.004,0,1.337),(.033,.368,.12),m.paint,.012,radius=.025)
    nose.text('IRONVALE',m.white,lambda u,v:(3.022,.291*u,1.337+.065*v))
    nose.box((2.924,0,.343),(.242,2.398,.304),m.alloy,.047,axis=2,radius=.121,n=5)
    nose.box((3.046,0,.344),(.036,1.102,.157),m.ink,.014,radius=.039)
    for i in range(-2,3):
        nose.box((3.065,0,.344+.026*i),(.015,1.072,.009),m.black,.002,n=1)
    lip = Part('Lower bumper blade','Lip')
    lip.box((2.985,0,.17),(.324,2.398,.109),m.black,.02,axis=2,radius=.116,n=6)
    lip.box((3.14,0,.185),(.018,2.163,.031),m.accent,.006)
    lip.link(scene)
    for s,key in ((-1,'LampL'),(1,'LampR')):
        lamp = Part(key+' twin reflectors',key)
        lamp.box((2.836,s*.875,.729),(.108,.477,.294),m.ink,.025,radius=.066,n=6)
        for j in (-1,1):
            centre = (2.88,s*(.876+j*.114),.73)
            lamp.turn(centre,(1,0,0),[(0,.106),(.029,.11),(.038,.106),(.04,.095),
                                      (.035,.090),(.020,.087)],m.rim,48,caps=False)
            lamp.turn(centre,(1,0,0),[(.017,.089),(.022,.086),(.024,.068),
                                      (.029,.04),(.032,.018)],m.alloy,40)
            lamp.turn(centre,(1,0,0),[(.023,.085),(.026,.085),(.026,.074)],m.led,48,caps=False)
            lamp.turn(centre,(1,0,0),[(.026,.041),(.034,.04),(.041,.032),(.044,.014)],m.led,36)
            for i in range(8):
                a = tau*i/8
                lamp.rod((2.905,centre[1]+.045*cos(a),.73+.045*sin(a)),
                         (2.905,centre[1]+.068*cos(a),.73+.068*sin(a)),.002,m.rim,5)
        lamp.box((2.891,s*.879,.604),(.014,.229,.017),m.amber,.005)
        lamp.link(scene)
        # Stay and terminal remain with the chassis after loss of the lamp pod.
        nose.box((2.699,s*.849,.604),(.085,.503,.081),m.alloy,.009)
        nose.rod((2.239,s*.616,.742),(2.685,s*.937,.601),.024,m.black)
        nose.rod((2.572,s*.623,.939),(2.705,s*1.05,.637),.016,m.alloy)
        nose.hose([(2.56,s*.617,.91),(2.61,s*.685,.754),(2.704,s*.870,.718),
                   (2.714,s*.96,.67),(2.72,s*.974,.604)],.008,m.rubber)
        for j in (-1,1):
            nose.rod((2.733,s*(.846+.169*j),.604),(2.754,s*(.846+.169*j),.604),.019,m.black,6)
            nose.rod((3.044,s*(.891+.157*j),.343),(3.063,s*(.891+.157*j),.343),.017,m.black,6)
        nose.box((3.048,s*.899,.257),(.024,.358,.033),m.amber,.009)
    nose.link(scene)


def _induction(scene,m):
    """Twin air cleaners with clamped supports and pressed bonnet outlets."""
    import bpy
    bpy.context.view_layer.update()
    shell=scene.objects['Bonnet'].evaluated_get(bpy.context.evaluated_depsgraph_get())
    p=Part('Cab air cleaners and engine bay outlets')
    for s in (-1,1):
        # The can is cab-mounted. Lift its drain bowl clear of the separate
        # wheel brow so the complete duct stays with the truck after a hit.
        x,y=1.269,s*.936
        def can(profile,mat,n=24):
            p.turn((x,y,0),(0,0,1),profile,mat,n,caps=False)
        can([(1.218,.026),(1.224,.075),(1.235,.097),(1.249,.108),
             (1.266,.11),(1.669,.11),(1.686,.116),(1.694,.114),
             (1.701,.097)],m.alloy,32)
        p.rod((x,y,1.204),(x,y,1.228),.028,m.black,10)
        # Rubber neck and ferrule entering the side of the bonnet.
        p.rod((x,s*.695,1.362),(x,s*.861,1.362),.064,m.ink,16)
        p.rod((x,s*.768,1.362),(x,s*.799,1.362),.069,m.alloy,16)
        for z in (1.284,1.595):
            p.box((1.117,s*.906,z),(.149,.111,.056),m.black,.008)
            can([(z-.022,.109),(z-.019,.115),(z+.019,.115),(z+.022,.109)],m.ink)
            can([(z-.014,.115),(z-.012,.119),(z+.012,.119),(z+.014,.115)],m.rim)
            p.box((x,y+s*.117,z),(.048,.019,.036),m.black,.004)
            p.rod((x,y+s*.124,z),(x,y+s*.134,z),.01,m.alloy,6)
        # Screen under a rolled rain cap. Each bridge spans the lower bead
        # and the underside of the overhang, leaving the air slots open.
        p.rod((x,y,1.694),(x,y,1.834),.092,m.ink,24)
        can([(1.695,.096),(1.706,.117),(1.719,.117),(1.725,.108)],m.black)
        for j in range(18):
            def arc(r,z):
                return [(x+r*cos(a),y+r*sin(a),z) for a in
                        (tau*j/18-.052,tau*j/18,tau*j/18+.052)]
            p.loft([arc(.113,1.714),arc(.108,1.732),arc(.108,1.806),arc(.116,1.831)],
                   m.alloy,closed=False,caps=False)
        can([(1.827,.087),(1.814,.122),(1.814,.129),(1.831,.131),
             (1.855,.124),(1.875,.101),(1.885,.057),(1.886,.012)],m.black,32)
        p.rod((x,y,1.881),(x,y,1.894),.016,m.rim,8)

        # Form a rearward opening over each slit using the evaluated bonnet
        # as the datum. A 6.5 mm return keeps the edges seated as the side
        # deflects with the front corner in either impact pose.
        def skin(a,z,offset):
            ok,hit,_,_=shell.ray_cast((a,s*1.52,z),(0,-s,0))
            if not ok:
                raise ValueError('Ironvale bonnet outlet outside the moulding')
            return a,hit.y+s*offset,z
        for j in range(7):
            base=1.466+.069*j
            rows=[]
            for t,h in ((0,0),(.04,.44),(.10,.82),(.18,1.),(.5,1.),
                        (.82,1.),(.90,.82),(.96,.44),(1.,0)):
                a=base-.038*t
                z=1.305+.157*t-.018*j/6
                rows.append([skin(a+dx,z,h*lift-.0065*(1.-h)) for dx,lift in
                             ((-.004,-.0065),(0,.018),(.004,.022),(.018,.021),
                              (.042,.012),(.053,.003),(.057,-.0065))])
            p.loft([row[:2] for row in rows],m.ink,closed=False,caps=False,flip=s>0)
            p.loft([row[1:] for row in rows],m.paint,closed=False,caps=False,flip=s>0)
    p.link(scene)


def _running_gear(scene, m):
    p = Part('Ladder frame and differential')
    for s in (-1,1):
        y = s*.534
        p.box((.013,y,.66),(5.707,.093,.259),m.black,.014)
        p.box((.013,y,.79),(5.714,.146,.039),m.alloy,.006)
        p.box((-1.805,y,.886),(2.105,.157,.162),m.ink,.015)
        for i in range(-9,10):
            p.rod((i*.301,y,.707),(i*.301,y+s*.067,.707),.018,m.alloy,6)
    for x in (-2.707,-2.131,-1.257,-.41,.63,1.336,2.218,2.721):
        p.box((x,0,.643),(.136,1.061,.174),m.black,.012)
    for x in (-1.85,1.85):
        p.rod((x,-.835,.50),(x,.835,.50),.085,m.black,18)
        for side in (-1,1):
            p.rod((x,side*.764,.50),(x+.219,side*.539,.781),.039,m.alloy)
    p.rod((1.28,0,.641),(-1.85,0,.5),.084,m.alloy,20)
    p.turn((-1.85,0,.50),(0,1,0),[(-.245,.10),(-.116,.201),(0,.224),
                                    (.116,.201),(.245,.10)],m.black,28)
    p.box((.62,0,.919),(2.443,1.142,.428),m.black,.032)
    _rear_parts['coupling'](p,m,True)
    # Trunk lines, brake reservoirs, and spring-wound connectors behind the cab.
    for i, mat in enumerate((m.black,m.accent,m.paint)):
        y = (i-1)*.233
        p.hose([(-.803-.68*j/108,y+.057*cos(tau*j/9),
                 1.225-.156*j/108+.057*sin(tau*j/9)-.117*sin(pi*j/108))
                for j in range(109)],.009,mat,6)
        p.rod((-1.501,y+.057,.805),(-1.501,y+.057,1.08),.018,m.black)
    for s in (-1,1):
        y=s*.312
        p.turn((-1.013,y,.699),(1,0,0),[(-.479,.026),(-.446,.088),(-.409,.113),
                                         (.093,.113),(.127,.083),(.143,.023)],m.alloy,24)
        for u in (-.312,-.003):
            p.turn((-1.013+u,y,.699),(1,0,0),[(-.017,.115),(.017,.115)],m.black,24,caps=False)
        for x in (-2.67,-2.548,-2.417,-2.229,-2.101,-1.806,-1.49,-1.167,-.968):
            p.rod((x,s*.534,.963),(x,s*.534,.988),.022,m.alloy,6)
    p.link(scene)
    q = Part('Steps, tanks and stacks')
    for s in (-1,1):
        q.box((1.149,s*.902,.742),(.247,.534,.754),m.paint,.049,axis=1)
        q.box((.635,s*.932,.50),(.742,.296,.566),m.black,.036)
        for i in range(3):
            y,z = s*(1.105-i*.037),.253+i*.18
            q.box((.623,y,z),(.729,.177,.054),m.alloy,.009,axis=2)
            for j in range(-7,8):
                q.rod((.623+j*.044,y-.062,z+.026),(.623+j*.044,y+.062,z+.026),.004,m.black,5)
        q.turn((0,s*.899,.525),(1,0,0),[(-1.12,.224),(-1.107,.249),(-1.084,.261),
                                              (.144,.261),(.169,.251),(.18,.22)],m.alloy,42)
        for x in (-.978,.061):
            q.turn((x,s*.899,.525),(1,0,0),[(-.041,.261),(-.036,.27),
                                             (.036,.27),(.041,.261)],m.black,36,caps=False)
        # Filler necks follow the outside of the barrel and clear both cab sills.
        q.turn((-.422,s*1.092,.670),(0,s*.8,.6),
               [(0,.061),(.04,.061),(.053,.056)],m.rim,18)
        # The downpipe bends over the tank strap. Seat the muffler on the
        # swept elbow, with a clamped, slotted heat guard on the outboard arc.
        y=s*.901
        elbow=[(-.735,y,.917)]
        elbow.extend((-.826-.15*sin(a),y,1.067-.15*cos(a)) for a in (pi*j/12 for j in range(7)))
        q.hose(elbow,.068,m.alloy,14)
        q.turn((-.976,y,1.067),(0,0,1),
               [(-.011,.075),(.004,.086),(.033,.127),(.613,.127),(.641,.113),(.655,.098)],m.black,24)
        for j in range(9):
            def strip(z,r):
                return [(-.976+r*cos(a),y+s*r*sin(a),z)
                        for a in (.42+.355*j-.138,.42+.355*j,.42+.355*j+.138)]
            q.loft([strip(z,r) for z,r in ((1.141,.124),(1.167,.137),(1.527,.137),(1.552,.124))],
                   m.alloy,closed=False,caps=False,flip=s<0)
        q.rod((-.976,y,1.706),(-.976,y,2.48),.098,m.alloy,28)
        path = [(-.976-.179*(1-cos(.87*i/9)),y,2.48+.179*sin(.87*i/9)) for i in range(10)]
        q.hose(path,.098,m.alloy,28)
        q.turn(path[-1],(-.7643,0,.6448),[(-.004,.098),(.094,.101),(.111,.105),
                                          (.111,.089),(.042,.084)],m.rim,28,caps=False)
        q.rod((-1.066,y,2.639),(-1.083,y,2.653),.089,m.ink,24)
        for z,r in ((1.126,.133),(1.571,.133),(2.093,.104)):
            q.rod((-.718,s*.889,z),(-.974,s*.889,z),.029,m.alloy)
            q.turn((-.976,y,z),(0,0,1),
                   [(-.028,r-.009),(-.025,r),(.025,r),(.028,r-.009)],m.rim,24,caps=False)
            q.box((-.756,s*.869,z),(.078,.132,.102),m.black,.014)
            for x in (-.783,-.747):
                q.rod((x,s*.918,z),(x,s*.949,z),.012,m.rim,6)
    q.link(scene)
    arches = Part('Ironvale rear wheel guards')
    rear = Part('Rear guards, lamps and towing eyes')
    for s in (-1,1):
        # Half-shells have a rolled rim, a dark lining and clearance under bump travel.
        rows = []
        for i in range(45):
            a = -.19+(pi+.38)*i/44
            # Shallow leading lip clears the loaded tyre when the other side drops.
            rise = .061*max(0.,sin(a))**2
            rows.append([(-1.85+r*cos(a),s*u,.5+r*sin(a)+rise) for u,r in
                         ((.747,.574),(.747,.592),(.77,.612),(1.15,.612),
                          (1.183,.604),(1.195,.584),(1.195,.575),(1.18,.576),
                          (1.164,.588),(.775,.588),(.762,.574))])
        arches.loft(rows,m.paint,flip=s<0)
        # Shallow pressed beads follow the load-bearing hoop. Leave
        # the lining and the original bump and droop envelope untouched.
        for centre in (.837,1.084):
            bead = []
            for i in range(25):
                a = .102+(pi-.204)*i/24
                lift = min(1.,i/2,(24-i)/2)
                bead.append([(-1.85+(.608+h*lift)*cos(a),s*(centre+t),
                              .5+(.608+h*lift)*sin(a)+.061*sin(a)**2)
                             for t,h in ((-.029,0.),(-.014,.014),(-.009,.016),
                                         (.009,.016),(.014,.014),(.029,0.))])
            arches.loft(bead,m.paint,closed=False,caps=False,flip=s<0)
        # Both ends of the stay engage the frame rail and inner return.
        for x in (-2.396,-1.304):
            arches.rod((x,s*.552,.698),(x,s*.763,.714),.019,m.alloy)
        rear.box((-2.434,s*.977,.338),(.039,.44,.454),m.rubber,.01)
        for j in range(3):
            y=s*(.646+j*.17)
            # Separate polished bezel, dark seat, annular lens and
            # stepped centre. Both optics use the existing failure channel.
            origin,axis=(-3.07,y,.577),(-1,0,0)
            light=m.amber if j==2 else m.stop
            rear.turn(origin,axis,[(-.037,.077),(-.005,.077),(.005,.074),
                     (.009,.07),(.009,.065),(.002,.063)],m.rim,24,caps=False)
            rear.turn(origin,axis,[(0,.068),(.011,.064),(.012,.061)],m.black,24)
            rear.turn(origin,axis,[(.008,.06),(.016,.061),(.022,.055),
                     (.023,.038),(.018,.034),(.01,.033)],light,24,caps=False)
            rear.turn(origin,axis,[(.011,.032),(.02,.031),(.025,.024),
                     (.027,.016)],light,20)
            for i in range(8):
                t = tau*i/8
                rear.rod((-3.092,y+.038*cos(t),.577+.038*sin(t)),
                         (-3.091,y+.056*cos(t),.577+.056*sin(t)),.002,m.black,5)
        rear.box((-3.079,s*.804,.355),(.014,.416,.046),m.white,.006)
    rear.box((-2.929,0,.49),(.265,2.327,.446),m.paint,.042)
    rear.box((-2.93,0,.265),(.305,2.366,.091),m.alloy,.022)
    rear.box((-3.073,0,.501),(.036,.693,.20),m.black,.011)
    rear.text('IRONVALE',m.white,lambda u,v:(-3.094,-.533*u,.50+.119*v))
    _rear_parts['underride'](rear,m,True)
    arches.link(scene)
    rear.link(scene)


def _deform(scene, crush, separated):
    """Illustrative left-front buckle. Detached components move in the player."""
    for obj in scene.objects:
        group = obj.get('race_part')
        if not group or group.startswith('Wheel') or group=='LampR':
            continue
        if group=='LampL':
            for slot in obj.material_slots:
                light = slot.material.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']
                if light.default_value > 0:
                    failed = slot.material.copy()
                    failed.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = 0
                    failed.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.02,.024,.03,1)
                    slot.material = failed
            # The carrier pivots on the lower bracket. Keep the two optics round.
            for v in obj.data.vertices:
                x,y,z = v.co
                a = 1.42*crush
                v.co.x = 2.84-.935*crush+(x-2.84)*cos(a)+(y+.875)*sin(a)
                v.co.y = -.875-.203*crush+(y+.875)*cos(a)-(x-2.84)*sin(a)
                v.co.z -= .34*crush
            obj.data.update()
            continue
        for v in obj.data.vertices:
            x,y,z = v.co
            if x < 1.96 or y > .655:
                continue
            w = min(1,(x-1.96)/1.01)*min(1,(.655-y)/1.315)
            ridge = max(0,1-abs(x-2.565+.199*y)/.118)
            fold = max(0,1-abs(x-2.38-.086*y)/.144)
            v.co.x -= crush*w*(.94+.04*sin(y*12+z*4))
            v.co.y -= crush*w*(.14+.32*ridge-.125*fold)
            v.co.z += crush*w*(.47*ridge-.29*fold+.086*sin(17*y)-.214)
            if group=='Lip':
                v.co.z = max(.017,v.co.z-.294*crush*w)
        obj.data.update()


def build(scene):
    m = Finishes((.37,.012,.007),(.99,.33,.021))
    _panels(scene,m)
    _cab(scene,m)
    _running_gear(scene,m)
    _induction(scene,m)
    _front(scene,m)
    pivots = dict(CornerL=(1.926,-.897,.882), CornerR=(1.926,.897,.882), LampL=(2.84,-.875,.729),
                  LampR=(2.84,.875,.729), Lip=(2.985,0,.17))
    for key in ('FL','FR','RL','RR'):
        pos = (1.85 if key[0]=='F' else -1.85, -1.008 if key[1]=='L' else 1.008,.5)
        pivots['Wheel'+key] = pos
        wheel(scene,m,'Wheel'+key,pos,.50,.367,truck=True)
    return {'pivots':pivots,'deform':_deform}

"""Run blender --background --factory-startup --python-exit-code 1 --python tools/blender/PitCrew/garage.py"""
from math import cos, exp, pi, sin, sqrt, tau
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import crew
from crew import ACCENT, ALLOY, DARK, HAIR, PRIMARY, SECONDARY, SKIN, V, X, Y, Z, frame


def sweep(m, path, radii, material, sides=8):
    """Transport a tapered circular section around a bent lead or hair lock."""
    n = 5 if m.low else sides
    points = [V(p) for p in path]
    axis = X
    last = None
    for i, centre in enumerate(points):
        tangent = (points[min(i+1, len(points)-1)]-points[max(0, i-1)]).normalized()
        if abs(axis.dot(tangent)) > .995:
            axis = Z if abs(tangent.z)<.99 else Y
        across = tangent.cross(axis).normalized()
        axis = across.cross(tangent)
        ring = [m.point(centre+radii[i]*(cos(j*tau/n)*axis+sin(j*tau/n)*across))
                for j in range(n)]
        if last:
            m.bridge(last,ring,material)
        else:
            m.face(tuple(reversed(ring)),material,False)
        last=ring
    m.face(tuple(last),material,False)


def garage_head(m, style):
    # Local +Y is the gaze direction. Height starts at the neck joint.
    m.expression = {}
    jaw = (.056,.050,.059,.052)[style]
    width = (1,.946,1.036,.972)[style]
    # Height, half width, back-to-front centre, half depth.
    sections = [
        (.022,.010,.058,.013),(.025,.025,.048,.036),(.031,.039,.037,.053),
        (.046,jaw,.016,.076),(.059,jaw+.007,.006,.087),(.071,jaw+.011,0,.094),
        (.085,.073,-.003,.095),(.103,.078,-.007,.102),(.112,.080,-.008,.102),
        (.126,.079,-.010,.102),(.144,.079,-.010,.106),(.165,.079,-.012,.107),
        (.187,.076,-.013,.102),(.208,.068,-.014,.092),(.226,.055,-.014,.074),
        (.237,.039,-.014,.054),(.244,.019,-.014,.028),(.246,.002,-.014,.003)
    ]

    def section(z):
        for i,(a,b) in enumerate(zip(sections,sections[1:])):
            if z<=b[0]:
                # Smooth the jaw, temples and rear cranium between the
                # unevenly spaced contours used by both levels of detail.
                length=b[0]-a[0]
                t=max(0,(z-a[0])/length)
                previous=sections[max(0,i-1)]
                following=sections[min(len(sections)-1,i+2)]
                def interpolate(k):
                    start=(b[k]-previous[k])*length/(b[0]-previous[0])
                    end=(following[k]-a[k])*length/(following[0]-a[0])
                    return (a[k]+(b[k]-a[k])*t*t*(3-2*t)+
                            t*(1-t)*((1-t)*start-t*end))
                w,y,r=map(interpolate,(1,2,3))
                return w*width,y,r
        return sections[-1][1:]

    def skin(x,z):
        w,y,r=section(z)
        front=max(0,1-(x/w)**2)
        def contour(u,v,a,b):
            return exp(-((abs(x)-u)/a)**2-((z-v)/b)**2)
        nose=(.016,.013,.017,.014)[style]
        relief=(.009*contour(0,.115,.011,.030)+nose*contour(0,.095,.012,.011)
                +.008*contour(.011,.091,.007,.006)-.004*contour(.033,.126,.024,.011)
                +.007*contour(.042,.105,.023,.016)+.004*contour(.034,.144,.028,.011)
                +.002*contour(.014,.070,.025,.015))
        return y+r*sqrt(front)+front*relief

    m.loft([(-.028,.060,.060,-.017),(.016,.054,.052,-.015),
            (.050,.052,.054,-.012),(.093,.054,.056,-.011)],SKIN,20)
    levels=sorted([row[0] for row in sections]+[.090,.095,.099,.136,.153])
    if not m.low:
        levels+= [.039,.053,.065,.077,.088,.092,.097,.107,.120,.130,.141,.174,.198,.218]
        levels.sort()
    n=24 if m.low else 44
    last=None
    for z in levels:
        w,y,r=section(z)
        ring=[]
        for j in range(n):
            angle=j*tau/n
            # Concentrate vertices in the nose and around the mouth.
            t=angle-.55*sin(angle)
            x=-w*sin(t)
            ring.append(m.point((x,skin(x,z) if cos(t)>0 else y+r*cos(t),z)))
        if last:
            m.bridge(last,ring,SKIN)
        else:
            m.face(tuple(reversed(ring)),SKIN)
        last=ring
    m.face(tuple(last),SKIN)

    def feature(x,z,offset=0,dx=0,dz=0):
        i=m.point((x,skin(x,z)+offset+.001,z))
        if dx or dz:
            dy=skin(x+dx,z+dz)-skin(x,z)
            m.expression[i]=m.base.to_3x3()@V((dx,dy,dz))
        return i

    crew.eyes(m,style,feature)
    for s in (-1,1):
        m.pad((s*.078*width,.012,.123),(.012,.017,.031),SKIN,12)
        m.pad((s*.082*width,.022,.105),(.007,.009,.018),SKIN,10)
        m.pad((s*.010,skin(.010,.090)+.0001,.090),(.0032,.0014,.0012),DARK,8)
    # Both lips follow the underlying curved face. Shape their seam around
    # a shallow smile so the expression remains legible from the garage.
    previous=None
    steps=10 if m.low else 18
    for j in range(steps+1):
        t=2*j/steps-1
        x=t*(.024,.022,.026,.023)[style]
        z=.067+(.002,.003,.001,.004)[style]*t*t
        arc=1.05-t*t
        row=[feature(x,z+dz*arc,depth*arc) for dz,depth in
             [(-.006,0),(-.003,.0016),(-.0008,.001),(.0007,.001),(.003,.0016),(.005,0)]]
        if previous:
            for k in range(5):
                m.face((previous[k],previous[k+1],row[k+1],row[k]),DARK if k==2 else SKIN)
        previous=row
    hair(m,style,section)
    headset(m)


def hair(m,style,section):
    # A swept side part, gathered ponytail, close curls and a waved bob.
    def scalp(t,u):
        front=cos(t)
        start=.137+.048*front+.004*sin(3*t)
        if style==0:
            start+=.006*sin(2*t)-.008*max(0,front)*sin(t)
        if style==1:
            start+=.006*front
        if style==2:
            start+=.003*sin(17*t)
        if style==3:
            start-=.016*max(0,sin(2*t))
        z=start+(.246-start)*sin(u*pi/2)
        w,y,r=section(z)
        ridge=.0015*cos(24*t+(6 if style==0 else 2)*u)
        lift=(.014,.008,.009,.012)[style]
        if style==2:
            # Interlocked, uneven coils alter the silhouette of the crop.
            # Apply displacement to one continuous surface, including the back.
            ridge=(.004*cos(18*t+sin(20*u))+.003*cos(28*t+sin(3*t)+35*u)
                   +.002*cos(14*t-32*u+.8*cos(10*t)))
            t+=.024*sin(15*t+5*u)
            lift+=ridge*(1-u)
        if style==3:
            t+=.095*sin(4*pi*u)
            ridge+=.003*sin(12*t)
        padding=.004+(.006+ridge)*sin(pi*u)
        if style==2:
            padding+=.005+ridge*(1-u)
        if style==0:
            padding+=.009*max(0,front)*sin(pi*u)*max(0,cos(t+.8))
        return V((-(w+padding)*sin(t),y+(r+padding)*cos(t),z+u*lift))

    sides=(36 if m.low else 84) if style==2 else (24 if m.low else 60)
    layers=(10 if m.low else 21) if style==2 else (7 if m.low else 12)
    last=None
    for i in range(-1,layers+1):
        ring=[]
        for j in range(sides):
            p=scalp(j*tau/sides,max(i,0)/layers)
            if i<0:
                p.x*=.88
                p.y*=.88
                p.z-=.002
            ring.append(m.point(p))
        if last:
            m.bridge(last,ring,HAIR)
        last=ring
    m.face(tuple(last),HAIR)

    if style==2:
        if not m.low:
            for j in range(14):
                t=(j/13-.5)*2.42
                curl=[scalp(t+.085*sin(i),.085+.059*cos(i)+.026*sin(9*t))
                      for i in range(6)]
                sweep(m,curl,[.002,.004,.006,.006,.004,.001],HAIR,6)
        return
    # Distinct swept ribs supply the texture even when the player chooses
    # a very dark colour. Keep a gap beside the part on the short cut.
    count=8 if m.low else 16
    for j in range(count):
        t=(j/(count-1)-.5)*2.36
        path=[]
        for i in range(8):
            u=i/7
            bend=.19*sin(pi*u)
            if style==0:
                bend=min(.53,.32*(.47-t))*sin(u*pi*.75) if t<.47 else -.06*u
            path.append(scalp(t-bend,u*.91))
        r=(.005,.003,.001,.007)[style]
        sweep(m,path,[.0007+r*sin(pi*i/7)**.7 for i in range(8)],HAIR,6)
    if style==1:
        m.pad((0,-.116,.180),(.036,.030,.034),HAIR,14)
        m.tube((0,-.135,.174),(0,-.145,.170),.029,ACCENT,16)
        for i in range(5 if m.low else 9):
            a=i*tau/(5 if m.low else 9)
            x,y=.018*cos(a),.014*sin(a)
            sweep(m,[(x,-.139,.172+y),(x,-.163,.169+y),(x,-.183+y,.146),
                     (x-.009,-.190+y,.105),(x+.006,-.184+y,.061),
                     (x+.023+.014*sin(3*a),-.163+y,.029+.012*sin(3*a))],
                  [.009,.014,.017,.016,.014,.002],HAIR)
    if style==3:
        for side in (-1,1):
            for j in range(3 if m.low else 6):
                d=j*.014
                sweep(m,[(side*.050,-.038-d,.198),(side*.071,-.036-d,.161),
                         (side*.064,-.051-d,.123),(side*.073,-.044-d,.100),
                         (side*.077,-.036-d,.082),(side*.070,-.030-d,.066),
                         (side*.055,-.032-d,.059),(side*.052,-.044-d,.040+.008*sin(j))],
                      [.008,.015,.016,.016,.014,.013,.010,.001],HAIR)
            sweep(m,[(side*.054,.063,.193),(side*.065,.059,.165),
                     (side*.070,.042,.148),(side*.068,.048,.119)],
                  [.009,.010,.006,.001],HAIR)


def headset(m):
    # Elliptical spring band with a padded underside. Its centre sits just
    # behind the hairline, with a telescoping slide on each ear cup.
    previous=None
    steps=12 if m.low else 24
    for i in range(steps+1):
        t=pi*i/steps
        axis=V((cos(t),0,sin(t)))
        centre=V((.106*cos(t),.007-.017*sin(t),.158+.107*sin(t)))
        points=[(.005,-.014),(.006,.014),(.003,.018),(-.003,.018),
                (-.009,.013),(-.009,-.013),(-.003,-.018),(.003,-.018)]
        ring=[m.point(centre+axis*d+Y*y) for d,y in points]
        if previous:
            m.bridge(previous,ring,DARK)
        previous=ring
    for side in (-1,1):
        axis=X*side
        centre=V((side*.075,.008,.132))
        m.loft([(0,.026,.035),(.008,.037,.046),(.016,.037,.047),
                (.021,.033,.043),(.022,.035,.044),(.028,.036,.044),
                (.033,.036,.044),(.043,.032,.039),(.047,.026,.034),
                (.049,.024,.031),(.051,.021,.027)],
               [DARK]*5+[PRIMARY,ACCENT,PRIMARY,DARK,DARK,DARK],20,
               frame(centre,axis,Y),.84)
        m.block((side*.108,.008,.183),(.014,.024,.033),DARK)
        m.block((side*.116,.008,.183),(.004,.015,.018),ALLOY)
        m.tube(centre+.051*axis,centre+.052*axis,.015,ALLOY,14)
        m.tube(centre+.052*axis,centre+.053*axis,.011,DARK,14)
        m.block((side*.129,.008,.132),(.003,.012,.004),ACCENT)
        if not m.low:
            for sign in (-1,1):
                m.tube((side*.109,.008,.192),(side*.113,.008+sign*.032,.137),.0025,ALLOY,7)
    # The left-side boom bends under the cheek, ending beside the mouth.
    m.tube((-.109,.032,.115),(-.121,.032,.115),.012,DARK)
    sweep(m,[(-.117,.032,.115),(-.113,.065,.106),(-.097,.099,.083),
             (-.068,.119,.071),(-.036,.126,.068)],[.005,.0045,.004,.004,.004],DARK)
    m.pad((-.028,.126,.068),(.019,.011,.011),DARK,12)
    m.tube((-.047,.125,.068),(-.042,.125,.068),.008,ACCENT)



def polo(m, waist, chest, hips):
    # The loose hem overlaps the waistband. Raglan panels and piping follow
    # the same rings as the shirt, including the chest blend shapes.
    def side_panel(t):
        edge=abs(cos(t))
        return SECONDARY if edge>.96 else ACCENT if edge>.90 else PRIMARY

    shirt=[(.025,.193*hips,.132),(.037,.193*hips,.131),(.053,.188*hips,.129),
           (.074,.182*hips,.124),(.092,.178*hips,.122),(.106,.179*hips,.124),
           (.125,.170*hips,.120),(.159,.177*waist,.118),(.202,.171*waist,.116),
           (.234,.173*waist,.117),(.255,.171*waist,.116),(.280,.174*chest,.119),
           (.310,.179*chest,.123),(.330,.184*chest,.128),(.350,.188*chest,.132),
           (.370,.193*chest,.136),(.390,.197*chest,.137),(.410,.202*chest,.136),
           (.430,.205*chest,.133),(.450,.210*chest,.129),(.470,.214*chest,.123),
           (.490,.209*chest,.115),(.507,.193*chest,.107),(.519,.173*chest,.101),
           (.535,.132*chest,.091),(.549,.093,.076)]
    m.loft(shirt,[side_panel if z<.5 else PRIMARY for z,*_ in shirt],32,exponent=.94)

    def front(x,z,depth=.003):
        for a,b in zip(shirt,shirt[1:]):
            if z<=b[0]:
                u=(z-a[0])/(b[0]-a[0])
                w,r=(p+(q-p)*u for p,q in zip(a[1:],b[1:]))
                return V((x,r*max(0,1-abs(x/w)**(2/.94))**(.94/2)+depth,z))
        return V((x,.074+depth,z))

    # Ribbed button placket with two polished snaps.
    m.loft([(z,.013,.003,r+.002) for z,_,r in shirt if z>=.430],DARK,10,exponent=.4)
    for z in (.447,.482):
        p=front(0,z,.006)
        m.tube(p,p+.002*Y,.004,ALLOY,10)
    m.loft([(.542,.080,.079),(.557,.074,.075),(.572,.071,.071)],DARK,22)
    for side in (-1,1):
        # The collar fans out over the shoulder, then folds to a point.
        corners=[(.009,.542),(.029,.493),(.077,.523),(.080,.540),(.048,.552)]
        row=[m.point(front(side*x,z,.011)) for x,z in corners]
        centre=m.point(front(side*.042,.529,.015))
        for a,b in zip(row,row[1:]+row[:1]):
            m.face((centre,b,a) if side>0 else (centre,a,b),SECONDARY)
        sweep(m,[front(side*x,z,.012) for x,z in corners[:3]],[.002,.002,.002],ACCENT,6)

    # A narrow zipped pocket runs across the left chest.
    lip=[front(-x,.402) for x in (.051,.073,.095,.117,.139)]
    sweep(m,lip,[.003]*5,SECONDARY)
    if not m.low:
        sweep(m,[lip[0],front(-.060,.391,.005)],[.002,.003],ALLOY,6)


def limb_span(m,part,lower,above,below,colour=SKIN):
    # Share the elbow and knee surfaces across the bone change, so the outside
    # of each bend stretches with the joint.
    n=8 if m.low else 16
    last=None
    for joint,rows in ((None,above),(lower,below)):
        if joint:
            part(joint)
        for z,rx,ry,*offset in rows:
            ring=[m.point((rx*cos(j*tau/n),ry*sin(j*tau/n)+sum(offset),z)) for j in range(n)]
            if last:
                m.bridge(last,ring,colour)
            last=ring


def arm(m,side,part):
    part("UpperArm")
    # Rounded sleeve with a contrast knit cuff. The arm is continuous
    # underneath the opening when the engineer raises a hand to the radio.
    m.loft([(-.064,.026,.030),(-.052,.049,.051),(-.035,.068,.071),
            (-.012,.077,.082),(.022,.079,.084),(.070,.076,.079),
            (.110,.072,.076),(.140,.071,.074),(.162,.073,.076),
            (.172,.072,.075),(.180,.072,.075),(.191,.073,.075)],
           [SECONDARY]*4+[PRIMARY]*6+[ACCENT,SECONDARY],20)
    limb_span(m,part,"Forearm",
        [(.155,.052,.054),(.185,.055,.057),(.224,.055,.056),(.259,.049,.049),
         (.290,.044,.046),(.319,.042,.044)],
        [(.029,.045,.047),(.066,.048,.050),(.105,.046,.048),(.151,.040,.044),
         (.190,.034,.039),(.244,.028,.034),(.270,.025,.032),(.310,.025,.033)])
    if side<0:
        m.loft([(.229,.031,.038),(.234,.032,.039),(.254,.030,.038),(.259,.029,.036)],DARK,16)
        m.tube((-.027,0,.243),(-.036,0,.243),.021,ALLOY,16)
        m.tube((-.036,0,.243),(-.037,0,.243),.017,DARK,16)
        if not m.low:
            m.tube((-.038,0,.243),(-.038,.009,.252),.0015,ACCENT,6)
    part("Hand")
    # The palm centre stays at the grip joint. Relax the fingertips inwards,
    # gradually increasing the curl toward the little finger.
    m.loft([(-.107,.023,.029),(-.085,.025,.032),(-.061,.026,.036),
            (-.041,.025,.041),(-.018,.021,.043),(.006,.020,.041),
            (.018,.016,.034)],SKIN,16,exponent=.81)
    for i,length in enumerate((.080,.087,.080,.069)):
        y=(i-1.5)*.020
        sweep(m,[(0,y,-.007),(.003*side,y,.016),(.001*side,y*1.05,.043),
                 (-side*(.009+.002*i),y*1.08,length-.008),(-side*(.014+.002*i),y*1.08,length)],
              [.012,.011,.010,.009,.005],SKIN)
    sweep(m,[(-side*.005,-.023,-.067),(-side*.013,-.039,-.042),
             (-side*.023,-.048,-.019),(-side*.027,-.058,.003),(-side*.029,-.059,.011)],
          [.017,.019,.014,.012,.006],SKIN)


def legwear(m,side,part,shorts):
    part("Thigh")
    # Straight utility trousers or loose knee-length shorts with a sewn hem.
    profile=[(-.061,.041,.046),(-.028,.061,.077),(.012,.083,.093),
             (.064,.091,.100),(.117,.094,.102),(.176,.090,.098),
             (.222,.085,.092),(.264,.082,.087),(.302,.080,.083)]
    if shorts:
        profile+=[(.318,.081,.085),(.327,.081,.085),(.334,.080,.084)]
        m.loft(profile,DARK,20)
    if not m.low:
        m.tube((side*.093,0,.086),(side*.078,.009,.262),.003,ALLOY,6)
        m.block((side*.085,0,.199),(.016,.109,.089),DARK)
        m.block((side*.093,0,.164),(.010,.116,.023),DARK)
        m.block((side*.099,.021,.164),(.005,.028,.005),ACCENT)
    if shorts:
        limb_span(m,part,"Shin",
            [(.301,.066,.072),(.363,.061,.064),(.406,.054,.058),(.441,.053,.056)],
            [(.023,.050,.054),(.054,.051,.056),(.096,.054,.061,.008),(.140,.055,.062,.010),
             (.180,.052,.058,.008),(.218,.045,.051,.008),(.259,.039,.043,.005),
             (.310,.033,.038),(.365,.031,.035),(.407,.030,.032)])
        m.loft([(.335,.035,.041),(.343,.035,.042),(.348,.035,.042),
                (.356,.035,.042),(.378,.034,.041),(.422,.032,.040)],
               [SECONDARY,SECONDARY,ACCENT,SECONDARY,SECONDARY,SECONDARY],16)
    else:
        profile+=[(.351,.070,.075),(.393,.068,.071),(.420,.069,.072),(.441,.068,.069)]
        limb_span(m,part,"Shin",profile,
            [(.016,.066,.069),(.046,.066,.070),(.069,.065,.067),(.098,.066,.071,.006),
             (.147,.064,.071,.006),(.226,.057,.063),(.320,.051,.055),
             (.354,.053,.054),(.373,.050,.054),(.395,.052,.056),(.413,.050,.055)],DARK)


def sneaker(m):
    # A thin rubber outsole, contrasting foam midsole and flexible upper.
    m.loft([(-.105,.050,.119,.060),(-.102,.058,.131,.061),(-.097,.061,.137,.062),
            (-.090,.061,.137,.062),(-.076,.061,.135,.062),(-.071,.058,.133,.061),
            (-.063,.059,.131,.061),(-.049,.057,.124,.057),(-.038,.055,.107,.041),
            (-.023,.053,.082,.021),(-.005,.051,.070,.012),(.011,.048,.060,.006),
            (.022,.043,.050,.002),(.030,.040,.046,.002)],
           [DARK]*4+[SECONDARY,SECONDARY]+[DARK]*6+[PRIMARY,DARK],22,exponent=.75)
    for sign in (-1,1):
        sweep(m,[(sign*.052,-.023,-.019),(sign*.057,.052,-.052),
                 (sign*.057,.089,-.057)],[.005,.007,.003],ACCENT,6)
    if not m.low:
        for i in range(4):
            y=.074+.019*i
            z=-.006-.012*i
            m.tube((-.024,y,z),(.024,y,z),.003,SECONDARY,6)
        m.block((0,-.061,-.008),(.022,.013,.035),PRIMARY)


def garage_uniform(m,rest,style):
    _,waist,chest,hips,sleeve,leg,shoe,_=crew.CUTS[style]
    def pose(name,width=1,depth=1):
        m.base=rest[name][1]@crew.Matrix.Diagonal((width,depth,1,1))
        m.joint=name
    pose("Pelvis")
    m.loft([(-.086,.072,.047),(-.064,.124,.075),(-.042,.149*hips,.093),
            (-.011,.168*hips,.107),(.021,.172*hips,.110),(.047,.169*hips,.106),
            (.073,.161*waist,.104)],DARK,22)
    pose("Chest")
    polo(m,waist,chest,hips)
    pose("Head")
    garage_head(m,style)
    for suffix,side in (("L",-1),("R",1)):
        def part(name):
            if name in ("Thigh","Shin"):
                pose(name+suffix,leg,1 if name=="Shin" else leg)
            else:
                scale=1+(sleeve-1)*.52 if name=="Hand" else sleeve
                pose(name+suffix,scale,scale)
        arm(m,side,part)
        legwear(m,side,part,style in (2,3))
        pose("Boot"+suffix,shoe)
        sneaker(m)


if __name__ == '__main__':
    for low in (False,True):
        crew.crew(low,crew.reset(),garage_uniform)
        crew.export('GarageLow' if low else 'Garage',True)

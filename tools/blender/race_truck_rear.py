"""Rear hardware on the existing quarter panels, in metres in chassis coordinates."""
from math import cos, sin, pi


def coupling(p, m, ironvale):
    """Split cast saddle with a flared pin entry, worn lands and mounting shoes."""
    x, top = (-1.94,1.079) if ironvale else (-1.923,1.012)
    rail = .968 if ironvale else .843
    p.box((x,0,top-.187),(.942,1.06,.104),m.alloy,.021,axis=2,radius=.054)
    for s in (-1,1):
        p.box((x,.249*s,top-.104),(.558,.109,.162),m.black,.014,axis=1,radius=.067)
        p.rod((x,.289*s,top-.1),(x,.336*s,top-.1),.049,m.rim,12)
        p.rod((x,.334*s,top-.1),(x,.351*s,top-.1),.031,m.ink,6)
    rows=[]
    for i in range(-22,23):
        a=(pi-.49)*i/22
        flare=max(0.,(abs(i)-18)/4)**2
        outer=.445+.097*flare
        rows.append([(x+r*cos(a),r*sin(a),top+h) for r,h in
                     ((.07,-.066),(.07,-.01),(.08,0),(outer-.012,0),(outer,-.011),
                      (outer,-.037),(outer-.018,-.042),(outer-.051,-.071),(.084,-.077))])
    p.loft(rows,m.black)
    for radius in (.16,.35):
        p.hose([(x+radius*cos(a),radius*sin(a),top-.002)
                for a in ((pi-.515)*j/21 for j in range(-21,22))],.005,m.alloy,6)
    p.hose([(x+.14,-.342,top-.049),(x+.14,-.554,top-.049),
            (x+.157,-.59,top-.049),(x+.263,-.59,top-.049),(x+.277,-.536,top-.049)],
           .012,m.accent)
    # Serrated inspection step between the open chassis rails.
    p.box((-2.607,0,rail-.091),(.293,1.121,.122),m.black,.012)
    for j in range(8):
        p.rod((-2.722+j*.033,-.453,rail-.027),(-2.722+j*.033,.453,rail-.027),.009,m.alloy,6)
    for s in (-1,1):
        p.box((-2.612,.532*s,rail),(.311,.177,.034),m.alloy,.007,axis=2,radius=.031)
        for u in (-2.706,-2.523):
            p.rod((u,.534*s,rail+.016),(u,.534*s,rail+.03),.023,m.ink,6)
        p.rod((-2.758,.534*s,rail-.085),(-2.811,.534*s,rail-.085),.058,m.alloy,12)
        p.rod((-2.808,.534*s,rail-.085),(-2.82,.534*s,rail-.085),.033,m.black,6)
        p.rod((-2.72,.534*s,rail-.083),(-2.858,.534*s,.614),.038,m.black,12)
    if ironvale:
        # Split manifolds seat all three coils on the bulkhead and feed the tanks.
        p.box((-.781,0,1.222),(.079,.864,.239),m.black,.019,radius=.066)
        for s in (-1,1):
            for z in (1.157,1.297):
                p.rod((-.81,.376*s,z),(-.831,.376*s,z),.014,m.rim,6)
        for j in (-1,0,1):
            y=.233*j+.057
            p.rod((-.786,y,1.225),(-.842,y,1.225),.043,m.alloy,6)
            p.rod((-.842,y,1.225),(-.865,y,1.225),.028,m.black)
            p.rod((-1.501,y,1.034),(-1.501,y,1.092),.03,m.rim,6)
    else:
        p.box((.693,0,1.261),(.13,.915,.186),m.black,.015,radius=.061)
        for j in (-1,0,1):
            y=.264*j+.064
            p.rod((.65,y,1.261),(.609,y,1.261),.043,m.alloy,6)
            p.rod((.612,y,1.261),(.591,y,1.261),.025,m.black)
        p.box((-1.118,0,.693),(.16,1.097,.103),m.alloy,.013)
        for j in (-1,0,1):
            p.rod((-1.119,.264*j+.064,.727),(-1.119,.264*j+.064,.78),.037,m.black,6)


def underride(p, m, ironvale):
    """Recessed lamp carriers and tether points on the two ladder chassis."""
    for s in (-1,1):
        if ironvale:
            p.box((-3.05,s*.817,.577),(.041,.59,.22),m.ink,.006,radius=.081,n=4)
            p.box((-3.063,s*.804,.355),(.025,.493,.079),m.black,.007,radius=.036)
            for y in (.553,1.081):
                p.rod((-3.07,y*s,.577),(-3.08,y*s,.577),.012,m.rim,6)
            p.box((-3.06,s*.441,.49),(.041,.116,.275),m.black,.009,radius=.044)
            p.rod((-3.07,s*.441,.545),(-3.093,s*.441,.545),.023,m.rim,6)
            p.hose([(-3.083,s*(.441+.035*cos(a)),.416+.048*sin(a))
                    for a in (pi*i/7 for i in range(15))],.011,m.accent)
        else:
            p.box((-2.963,s*.872,.52),(.068,.542,.309),m.black,.015,radius=.079,n=4)
            p.box((-2.976,s*.861,.699),(.028,.509,.063),m.ink,.005,radius=.028)
            p.box((-2.992,s*.861,.698),(.012,.417,.027),m.white,.003)
            for j in range(3):
                y=s*(.722+.146*j)
                p.box((-3.039,y,.507),(.004,.125,.013),m.ink,.001)
            for y in (.645,1.087):
                p.rod((-2.995,y*s,.626),(-3.006,y*s,.626),.013,m.rim,6)
    if not ironvale:
        p.box((-2.964,0,.716),(.033,1.056,.089),m.ink,.009,radius=.038)
        for j in range(-6,7):
            p.rod((-2.981,.071*j,.679),(-2.982,.071*j+.038,.75),.007,m.alloy,6)


def duct(p,m):
    """Tapered plenum follows the Boreal spine. Each slat has a rolled trailing edge."""
    def bed(t):
        return -.789-1.11*t,.66-.213*t,2.57-.964*t
    rows=[]
    for t in (0,.05,.91,1):
        x,w,z=bed(t)
        rows.append([(x,y*w,z+h) for y,h in
                     ((-.95,0),(.95,0),(1,-.027),(1,-.153),(-1,-.153),(-1,-.027))])
    p.loft(rows,m.ink)
    for s in (-1,1):
        p.hose([(x,s*w,z-.014) for x,w,z in (bed(t) for t in (0,.05,.91,1))],.026,m.accent)
        for t in (.033,.49,.966):
            x,w,z=bed(t)
            p.rod((x,w*s,z-.02),(x-.014,w*s,z+.014),.015,m.alloy,6)
        p.box((-2.587,s*.712,1.722),(.196,.104,.115),m.black,.012,axis=1,radius=.046)
        for x in (-2.645,-2.534):
            p.rod((x,s*.759,1.717),(x,s*.779,1.717),.019,m.alloy,6)
        p.box((-2.267,s*.694,1.251),(.244,.166,.057),m.black,.009,axis=2,radius=.038)
        for x in (-2.352,-2.187):
            p.rod((x,s*.694,1.265),(x,s*.694,1.287),.021,m.alloy,6)
        p.box((-2.881,s*.771,.404),(.065,.427,.286),m.ink,.01,radius=.125,n=5)
        for h in (.696,.819):
            for j in range(-2,3):
                p.box((-2.948,s*(.876+j*.077),h),(.005,.009,.05),m.ink,.001)
    for j in range(6):
        x,w,z=bed(.086+j*.15)
        p.loft([[(x+dx,u*w,z+dz+.029*(1-u*u)) for dx,dz in
                 ((.061,-.075),(.061,.053),(.039,.079),(-.105,.058),
                  (-.116,.047),(-.103,.028),(.021,.036),(.021,-.078))]
                for u in (-.98,-.88,-.5,0,.5,.88,.98)],m.black,flip=True)
        p.hose([(x-.11,u*w,z+.056+.029*(1-u*u)) for u in (-.96,-.5,0,.5,.96)],.006,m.alloy,6)

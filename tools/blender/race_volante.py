"""Volante RS touring fastback. SI metres, +X nose, driver left −Y."""
from math import sin, cos, pi, tau
from pathlib import Path
from runpy import run_path


_g=run_path(str(Path(__file__).with_name('race_grand.py')))
_parts=_g['parts']
Part,Finishes,steps,shell,loft,foil=(_g[k] for k in ('Part','Finishes','steps','shell','loft','foil'))


def _body(scene,m):
    p=Part('Long bonnet, door skins and side pipes')
    shell(p,[(2.307,.541,.169,.711),(2.251,.554,.123,.736),(2.075,.569,.112,.786),
             (1.85,.524,.118,.818),(1.618,.506,.126,.831),(.717,.537,.131,.852),
             (-.381,.563,.123,.859),(-1.025,.552,.125,.876),(-1.799,.547,.156,.878),
             (-2.009,.579,.117,.863),(-2.218,.62,.173,.816)],m.paint,roundness=.292,n=40)
    shell(p,[(1.616,.342,.783,.929),(1.583,.346,.788,.939),(1.409,.34,.808,.931),
             (.847,.293,.828,.874),(.754,.279,.829,.852)],m.black,roundness=.349)
    p.box((1.619,0,.879),(.021,.575,.073),m.ink,.009,radius=.026,n=4)
    for i in range(-9,10):
        p.rod((1.631,i*.028,.853),(1.631,i*.028,.903),.003,m.alloy,5)
    for s in (-1,1):
        p.box((0,s*.724,.502),(1.909,.36,.698),m.paint,.042,axis=1,radius=.063,n=4)
        p.box((0,s*.897,.263),(1.953,.024,.094),m.ink,.009)
        p.box((0,s*.909,.268),(1.949,.013,.046),m.accent,.005)
        for x in (-.664,.586):
            p.hose([(x+.008,s*.909,.804),(x,s*.909,.696),(x+.012,s*.909,.318),
                    (x+.051,s*.909,.213)],.004,m.black)
        p.box((-.448,s*.907,.745),(.221,.032,.039),m.rim,.011,axis=1)
        p.box((-.44,s*.921,.738),(.154,.018,.024),m.black,.007)
        for j in range(3):
            x=.661+.073*j
            p.rod((x-.043,s*.909,.484),(x+.008,s*.909,.693),.024,m.ink,10)
            p.rod((x-.021,s*.93,.486),(x+.023,s*.93,.684),.006,m.alloy,8)
        p.turn((-.01,s*.902,.553),(0,s,0),[(0,.223),(.012,.223)],m.white,64)
        p.text('45',m.ink,lambda u,v:(-.01-s*.273*u,s*.918,.551+.221*v))
        p.text('VOLANTE RS',m.white,lambda u,v:(-.025-s*.657*u,s*.92,.266+.039*v))
        p.hose([(.81,s*.759,.175),(.734,s*.877,.133),(.619,s*.924,.132),
                (-.544,s*.924,.132),(-.658,s*.937,.137),(-.774,s*.982,.149)],.052,m.alloy,16)
        p.turn((-.734,s*.968,.145),(-1,s*.466,.072),
               [(0,.054),(.083,.057),(.099,.055),(.099,.045),(.073,.044)],m.rim,28,caps=False)
        p.rod((-.788,s*.991,.149),(-.814,s*1.001,.151),.045,m.ink,24)
        for x in (-.525,.489):
            p.turn((x,s*.924,.132),(1,0,0),[(-.013,.057),(.013,.057)],m.black,18,caps=False)
            p.rod((x,s*.916,.132),(x,s*.884,.234),.015,m.alloy)
        p.rod((.523,s*.771,.845),(.671,s*.948,.961),.022,m.alloy)
        p.turn((.669,s*.952,.955),(1,0,0),[(-.053,.066),(-.046,.078),(.032,.077),
                                             (.063,.048),(.067,.029)],m.accent,28)
        p.turn((.669,s*.952,.955),(-1,0,0),[(.053,.067),(.058,.063)],m.rim,22)
        p.hose([(.829,s*.387,.853),(1.263,s*.387,.838),(1.622,s*.387,.829),
                (1.849,s*.387,.811),(2.081,s*.387,.778),(2.286,s*.387,.717)],.009,m.accent)
        p.turn((-1.986,s*.652,.872),(0,0,1),[(-.037,.028),(.011,.026),(.017,.014)],m.rim,16)
        corner='CornerL' if s<0 else 'CornerR'
        q=Part('Hood latch '+corner,corner)
        q.turn((1.893,s*.652,.827),(0,0,1),[(-.037,.028),(.011,.026),(.017,.014)],m.rim,16)
        q.link(scene)
        p.box((1.371,s*.531,.619),(.727,.053,.226),m.ink,.019,axis=1,radius=.082)
        p.hose([(1.011,s*.545,.522),(1.087,s*.568,.681),(1.172,s*.566,.72),
                (1.607,s*.564,.72),(1.809,s*.54,.563)],.021,m.alloy)
        for i in range(-2,3):
            x=1.376+i*.119
            p.rod((x,s*.546,.705),(x,s*.593,.705),.011,m.black,6)
        p.hose([(1.123,s*.565,.613),(1.555,s*.565,.626),
                (1.791,s*.531,.49),(1.85,s*.59,.427)],.008,m.accent)
        _g['pod'](scene,m,s,[(2.297,.846,.702,.475,.149),(2.169,.91,.763,.456,.136),
                  (1.971,.958,.809,.45,.135),(1.818,.972,.852,.449,.126),
                  (1.442,.977,.872,.441,.112),(1.108,.974,.879,.458,.101),
                  (.944,.961,.859,.469,.12),(.813,.904,.847,.492,.156)],True,False)
        _g['pod'](scene,m,s,[(-.81,.901,.851,.498,.156),(-.949,.939,.867,.486,.119),
                  (-1.077,.98,.902,.468,.108),(-1.466,.98,.918,.446,.113),
                  (-1.743,.979,.911,.452,.128),(-2.045,.926,.867,.468,.141),
                  (-2.221,.855,.828,.479,.173)],False,False)
    p.link(scene)


def _screen(scene,m):
    p=Part('Fastback roof, rear louvres and weatherstrips')
    shell(p,[(.29,.571,1.235,1.278),(.16,.631,1.244,1.318),(-.051,.632,1.248,1.328),
             (-.596,.634,1.235,1.319),(-.851,.659,1.162,1.249)],m.paint,roundness=.478)
    p.box((-.218,0,1.325),(.649,.702,.017),m.white,.007,axis=2,radius=.067)
    p.text('45',m.black,lambda u,v:(-.218-.406*v,.487*u,1.336))
    def glass(f,u,t,d=0):
        x=.782-.542*t if f>0 else -1.802+1.089*t
        return x+f*((1-u*u)*.068+d),u*(.763-.153*t),.831+(.443 if f>0 else .427)*t
    for f in (-1,1):
        p.loft([[glass(f,2*u-1,t) for u in steps(26)] for t in steps(14)],
               m.glass,closed=False,caps=False,flip=f<0)
        for t in (.021,.974 if f>0 else .927):
            p.hose([glass(f,2*u-1,t) for u in steps(26)],.021,m.ink)
    for j in range(6):
        t=.104+.131*j
        p.box((-1.871+1.089*t,0,.872+.427*t),(.118,1.44-.219*t,.034),m.black,.012)
    for s in (-1,1):
        def side(t,u):
            x=-(1-u)*(1.802-1.089*t)+u*(.782-.542*t)
            return x,s*(.764-.154*t),.831+(.427+.016*u)*t
        p.loft([[side(t,u) for u in steps(23)] for t in steps(12)],m.glass,closed=False,caps=False,flip=s>0)
        p.rod(side(.016,0),side(.016,1),.027,m.black)
        p.rod(side(0,1),side(1,1),.047,m.paint,14)
        p.rod(side(0,0),side(1,0),.074,m.paint,14)
        p.rod((-.643,s*.766,.827),(-.516,s*.607,1.267),.043,m.black,12)
        p.loft([[(x,s*(y+.013),z) for x,y,z in
                 ((-1.799+1.089*t,.771-.155*t,.836+.427*t),
                  (-.859+.22*t,.771-.155*t,.836+.427*t))] for t in steps(12)],
               m.paint,closed=False,caps=False,flip=s>0)
        p.wipers().hose([glass(1,s*(.893-.882*t),.112+.049*t,.022) for t in steps(12)],.009,m.ink)
    p.loft([[glass(1,1.89*u-.945,t,.011) for u in steps(26)] for t in (.744,.981)],
           m.black,closed=False,caps=False)
    p.text('VOLANTE RS',m.white,lambda u,v:glass(1,u*1.194,.855+.131*v,.019))
    p.link(scene)


def _nose(scene,m):
    p=Part('Inset grille, chrome rails and lower oil cooler')
    p.box((2.29,0,.539),(.091,1.634,.282),m.alloy,.036,radius=.091,n=5)
    p.box((2.334,0,.539),(.025,1.591,.247),m.ink,.011,radius=.087,n=5)
    for j in range(-2,3):
        p.box((2.355,0,.539+.044*j),(.026,.941,.018),m.alloy,.006)
    p.box((2.367,0,.541),(.028,.172,.078),m.accent,.011)
    p.text('RS',m.white,lambda u,v:(2.385,.114*u,.541+.047*v))
    p.box((2.301,0,.348),(.121,1.744,.078),m.rim,.026,axis=2,radius=.052)
    p.box((2.293,0,.239),(.074,.978,.116),m.ink,.014)
    for j in range(3):
        p.rod((2.335,-.465,.21+.027*j),(2.335,.465,.21+.027*j),.005,m.alloy,6)
    p.link(scene)
    for s in (-1,1):
        key='LampL' if s<0 else 'LampR'
        a=Part(key+' recessed reflector',key)
        pos=(2.327,s*.627,.541)
        p.turn(pos,(1,0,0),[(.012,.119),(.029,.119),(.033,.107),(.024,.068)],m.black,36)
        p.turn(pos,(1,0,0),[(.027,.041),(.034,.033)],m.alloy,16)
        a.turn(pos,(1,0,0),[(0,.127),(.031,.123),(.046,.114),(.046,.101),(.034,.096)],
               m.rim,48,caps=False)
        a.turn(pos,(1,0,0),[(.021,.096),(.033,.091),(.039,.071),(.045,.033)],m.led,48)
        for j in range(-4,5):
            a.rod((2.368,s*.627+j*.018,.486),(2.368,s*.627+j*.018,.596),.002,m.alloy,5)
        a.box((2.295,s*.653,.237),(.061,.191,.072),m.amber,.013)
        a.link(scene)
    p=Part('Lower air dam','Lip')
    p.box((2.147,0,.114),(.431,1.822,.076),m.black,.02,axis=2,radius=.176,n=6)
    p.box((2.359,0,.111),(.019,1.547,.024),m.accent,.006)
    p.link(scene)


def _back_panel(p,m):
    """Frame the six cast lenses and carry the bumper off the rear beam."""
    def trim(y,z,w,h,r,mat):
        # The polished lip rolls back into the black seal. It is an open
        # ring so the lens remains fully visible from the pursuit camera.
        p.loft([[(x,y+u,z+v) for u,v in _parts['rounded'](w-j,h-j,r-j/2,2)]
                for x,j in ((-2.286,0),(-2.307,0),(-2.317,.007),
                            (-2.317,.015),(-2.311,.022),(-2.303,.022))],
               mat,caps=False,flip=True)

    p.box((-2.26,0,.607),(.061,1.574,.274),m.black,.014,radius=.061,n=3)
    p.box((-2.298,0,.564),(.035,.519,.157),m.ink,.009,radius=.02)
    p.text('VOLANTE',m.white,lambda u,v:(-2.32,-.428*u,.562+.083*v))
    # Recessed lock with an exposed blade slot above the plate.
    p.turn((-2.289,0,.692),(-1,0,0),[(0,.036),(.015,.036),(.019,.032)],m.rim,18)
    p.rod((-2.309,0,.681),(-2.309,0,.703),.003,m.ink,6)
    for s in (-1,1):
        for j in range(3):
            y=s*(.448+.129*j)
            z=.608
            trim(y,z,.11,.222,.028,m.alloy)
            p.box((-2.294,y,z),(.028,.093,.203),m.ink,.004,radius=.022)
            p.box((-2.316,y,z),(.034,.076,.187),m.stop,.011,radius=.016)
            for k in (-1,1):
                p.box((-2.332,y,z+k*.033),(.002,.067,.004),m.ink,.0007,n=1)
        for z in (.506,.702):
            p.rod((-2.281,s*.349,z),(-2.297,s*.349,z),.008,m.rim,6)
        for z in (.509,.619):
            p.rod((-2.31,s*.234,z),(-2.32,s*.234,z),.005,m.alloy,6)

        # The rubber-faced over-riders wrap the stainless beam and tuck
        # under the valance. Side pipes already vent ahead of the wheels.
        y=s*.659
        p.box((-2.271,y,.347),(.091,.077,.124),m.ink,.012,axis=1,radius=.033,n=3)
        p.box((-2.313,y,.345),(.018,.058,.103),m.black,.006,radius=.012)
        for v in (.318,.374):
            p.rod((-2.315,y,v),(-2.326,y,v),.006,m.alloy,6)
        p.box((-2.288,s*.3,.341),(.052,.6,.018),m.ink,.004)
        p.box((-2.287,s*.757,.341),(.049,.109,.018),m.ink,.004)

    # A folded lower return with two shallow reliefs and a fixed tow eye.
    p.box((-2.216,0,.233),(.062,1.544,.142),m.paint,.014,radius=.061,n=4)
    for s in (-1,1):
        p.box((-2.245,s*.451,.235),(.021,.479,.071),m.ink,.007,radius=.034,n=3)
        for z in (.224,.246):
            p.box((-2.25,s*.451,z),(.027,.415,.009),m.black,.002,n=1)
    p.box((-2.259,0,.237),(.034,.159,.079),m.black,.009,radius=.023)
    p.rod((-2.242,0,.24),(-2.277,0,.24),.025,m.alloy,10)
    p.turn((-2.277,0,.201),(-1,0,0),[(-.009,.042),(-.003,.045),(.006,.045),
           (.011,.041),(.011,.029),(.006,.026),(-.005,.026),(-.009,.029),
           (-.009,.042)],m.accent,20,caps=False)


def _tail(scene,m):
    p=Part('Ducktail and triple rear lamps')
    p.box((-2.214,0,.577),(.107,1.679,.391),m.paint,.037,radius=.096,n=4)
    _back_panel(p,m)
    p.box((-2.265,0,.341),(.081,1.726,.078),m.alloy,.021)
    foil(p,[(-2.034,.878*t,.817+.025*t*t,.285,.109,.137)
            for t in (2*u-1 for u in steps(28))],m.paint)
    p.hose([(-2.315,.886*t,.971+.025*t*t) for t in (2*u-1 for u in steps(20))],.018,m.accent)
    p.link(scene)


def build(scene):
    m=Finishes((.017,.046,.138),(.81,.125,.014))
    _body(scene,m)
    _screen(scene,m)
    _nose(scene,m)
    _tail(scene,m)
    return _g['complete'](scene,m,False)

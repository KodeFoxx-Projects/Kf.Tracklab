"""Original TrackLab race graphics. All outlines follow the GT body in metres."""
from functools import lru_cache
from math import cos, sin, pi, ceil
from pathlib import Path

import bpy


@lru_cache(maxsize=256)
def _lettering(label, spacing):
    """Keep the bundled Barlow outlines, including counters, independent of OS fonts."""
    path = Path(__file__).resolve().parents[2] / "Assets/BarlowCondensed-SemiBoldItalic.ttf"
    curve = bpy.data.curves.new("GT vinyl master", "FONT")
    curve.font = bpy.data.fonts.load(str(path), check_existing=True)
    curve.body = label
    curve.space_character = spacing
    curve.resolution_u = 4
    curve.fill_mode = 'FRONT'
    obj = bpy.data.objects.new("GT type master", curve)
    bpy.context.collection.objects.link(obj)
    graph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(graph)
    mesh = evaluated.to_mesh()
    try:
        coords = [(v.co.x, v.co.y) for v in mesh.vertices]
        x, y = zip(*coords)
        left, low = min(x), min(y)
        w, h = max(x)-left, max(y)-low
        uv = [((a-left)/w-.5, (b-low)/h-.5) for a,b in coords]
        return [tuple(uv[i] for i in tri.vertices) for tri in mesh.loop_triangles]
    finally:
        evaluated.to_mesh_clear()
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.curves.remove(curve)


def apply_decals(body, index, palette=None):
    """Place a readable team identity over any of the procedural paint schemes."""
    teams = ("VOLTIX", "SIROCCO", "ORBITEC", "AURALIS", "CROSSJET", "CRESTO",
             "MISTRAL", "TEMPEST", "PYLON", "ALPINAUT", "REVERB", "QUANTA")
    inks = ("CAFF27","FFB935","FFAB31","6CEAEF","FF5744","89D7FF",
            "B2EAFF","F1EC28","FF8330","BCECFF","FF6193","FF54A8")
    team = teams[index % len(teams)]
    digits = f"{(27+index*17) % 90+10:02d}"
    hex_color = (palette or {}).get("accent", inks[index % len(inks)]).lstrip("#")
    highlight = tuple((int(hex_color[k:k+2],16)/255)**2.2 for k in (0,2,4))
    if max(highlight) < .33:
        highlight = (.90,.52,.042)
    finish = body["_gt_material"]
    black = finish("GT | Decal deep ink",(.005,.008,.016),.06,.36,.19)
    white = finish("GT | Decal porcelain",(.93,.944,.92),.06,.31,.23)
    accent = finish("GT | Decal signal",highlight,.15,.29,.26)
    warm = finish("GT | Decal class badge",(.99,.181,.024),.08,.32,.23)
    z_at, side_at = body["gt_z"], body["gt_side"]
    printing = {}

    def triangle(mat, a, b, c, lift):
        area = (b[0]-a[0])*(c[1]-a[1])-(c[0]-a[0])*(b[1]-a[1])
        if abs(area) < 1e-12:
            return
        if area < 0:
            b,c = c,b
        verts, faces, cache = printing.setdefault((panel,mat),([],[],{}))
        stack = [(a,b,c)]
        while stack:
            p,q,r = stack.pop()
            # Split the longest edge in decal space before wrapping it. In
            # particular, straight stems must clear the concave door pressing.
            lengths = [((v[0]-u[0])/span)**2+((v[1]-u[1])/rise)**2 for u,v in ((p,q),(q,r),(r,p))]
            largest = max(lengths)
            if largest > 1:
                if lengths[1] == largest:
                    p,q,r = q,r,p
                elif lengths[2] == largest:
                    p,q,r = r,p,q
                mid = ((p[0]+q[0])*.5,(p[1]+q[1])*.5)
                stack.extend(((p,mid,r),(mid,q,r)))
                continue
            tri = []
            for u,v in (p,q,r):
                key = (u,v,lift)
                if key not in cache:
                    cache[key] = len(verts)
                    verts.append(wrap(u,v,lift))
                tri.append(cache[key])
            faces.append(tuple(tri))

    def shape(mat, xy, lift):
        for i in range(1,len(xy)-1):
            triangle(mat,xy[0],xy[i],xy[i+1],lift)

    def plaque(mat, x, y, w, h, lift, slant=.0, radius=.0):
        # A strip mesh avoids radiating skinny triangles across long lettering bands.
        n,m = ceil(1.5*w/span),ceil(1.5*h/rise)
        def corner(i,j):
            v = h*(j/m-.5)
            trim = max(0,abs(v)+radius-h*.5)
            return x+slant*v+(w-2*trim)*(i/n-.5),y+v
        for j in range(m):
            for i in range(n):
                shape(mat,[corner(i,j),corner(i+1,j),corner(i+1,j+1),corner(i,j+1)],lift)

    def text(mat, label, x, y, w, h, lift, spacing=1.0):
        for tri in _lettering(label,spacing):
            a,b,c = [(x+u*w,y+v*h) for u,v in tri]
            triangle(mat,a,b,c,lift)

    def crest(x,y,size,lift):
        # Three staggered vanes echo the bonnet extractor fins.
        for i in range(3):
            u,v = x+(i-1)*size*.258,y+(i-1)*size*.095
            d = size*(.36-.04*i)
            shape(white if i==2 else accent,
                  [(u-.218*size,v-d),(u-.045*size,v-d),(u+.232*size,v+d),
                   (u+.06*size,v+d)],lift)

    for side in (-1,1):
        # u runs left to right as seen from outside each door.
        panel = "Left door" if side < 0 else "Right door"
        # Door curvature is predominantly vertical across the pressed rib.
        span, rise = .048, .016
        def wrap(u,v,lift):
            x = -side*u
            return x,side*(side_at(x,v)+lift),v

        cx = -side*.513
        plaque(black,cx,.446,.379,.371,.0026,.06,.014)
        plaque(white,cx-.001,.430,.356,.309,.0032,.06,.008)
        text(black,digits,cx-.001,.431,.287,.253,.0039,.96)
        text(white,"TRACKLAB",cx-.04,.606,.210,.027,.0034,1.14)
        plaque(warm,cx+.130,.606,.104,.035,.0033,.10)
        text(black,"GT",cx+.130,.606,.060,.025,.0040,1.14)
        plaque(accent,cx-.009,.269,.324,.008,.0033,.15)

        center = side*.06
        plaque(black,center,.470,.672,.171,.0027,.31,.015)
        crest(center-.255,.467,.134,.0036)
        text(white,team,center+.063,.484,.485,.094,.0037)
        text(accent,"COMPETITION",center+.045,.413,.363,.022,.0036,1.43)
        plaque(accent,center+.262,.413,.044,.006,.0037,.36)
        # Technical partners are kept on one baseline above the door cut.
        for n,partner in enumerate(("KERVO","TRACEL","HEXFORGE")):
            x = center+(n-1)*.201
            plaque(black,x,.286,.185,.054,.0026,.20,.004)
            text(white,partner,x+.011,.286,.126,.027,.0034,1.08)
            plaque(accent,x-.069,.286,.012,.030,.0035,.31)
        badge = -side*.879
        plaque(white,badge,.538,.156,.068,.0027,.17,.008)
        text(black,"KODEFOXX",badge,.539,.138,.033,.0035)
        plaque(black,badge,.461,.154,.06,.0027,.17,.006)
        text(accent,"GT  PRO",badge,.461,.124,.028,.0035,1.12)

    panel = "Bonnet"
    span, rise = .035, .044
    def wrap(u,v,lift):
        return -v,u,z_at(-v,u)+lift

    for radius, ink, height in ((.190,black,.003),(.179,white,.0037)):
        # Sweep horizontal chords across the roundel to keep the printed disc light.
        for i in range(40):
            p,q = i*pi/40,(i+1)*pi/40
            n = max(1,ceil(2*radius*max(sin(p),sin(q))/.028))
            def on_disc(angle, j):
                return radius*sin(angle)*(2*j/n-1),-1.383+radius*cos(angle)
            for j in range(n):
                shape(ink,[on_disc(p,j),on_disc(p,j+1),on_disc(q,j+1),on_disc(q,j)],height)
    text(black,digits,0,-1.382,.268,.206,.0045,.98)
    plaque(black,0,-1.948,.828,.251,.003,.27,.030)
    crest(-.319,-1.946,.19,.004)
    text(white,team,.085,-1.931,.602,.164,.0042)
    text(accent,"MOTORSPORT",.066,-2.044,.44,.03,.0042,1.58)

    panel = "Windscreen"
    span, rise = .037, .034
    def wrap(u,v,lift):
        # Same rail interpolation as gt_body, with a tiny external film offset.
        t = abs(u)/.58
        v = .837+v/.804
        xb,xt = .936-.243*t*t,.19-.098*t*t
        x = xb*(1-v)+xt*v
        width = .741*(1-v)+.565*v+.026*sin(pi*v)
        z = (z_at(xb,t*.741)-.008)*(1-v)+(1.197-.041*t*t)*v+.041*sin(pi*v)
        return x+.56*lift,u/.58*width,z+.83*lift

    plaque(black,0,0,1.058,.135,.0017)
    plaque(accent,0,-.064,1.055,.006,.0025)
    text(white,"TRACKLAB",0,.004,.603,.081,.0027,1.24)
    crest(-.425,.003,.11,.0027)
    text(accent,digits,.431,.004,.113,.077,.0027)

    objects = []
    for (name,mat),(verts,faces,_) in printing.items():
        mesh = bpy.data.meshes.new("GT | "+name)
        mesh.from_pydata(verts,[],faces)
        mesh.materials.append(mat)
        mesh.polygons.foreach_set('use_smooth',[True]*len(faces))
        mesh.update()
        obj = bpy.data.objects.new(name+" | "+mat.name,mesh)
        bpy.context.collection.objects.link(obj)
        objects.append(obj)
    return objects

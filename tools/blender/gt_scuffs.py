"""Directional transfer and broken clear coat on GT bodywork, in metres."""
from math import ceil, pi, sin
from random import Random

import bpy


def apply_scuff(body):
    """Apply the artwork before deforming the panel and its decals together."""
    finish = body["_gt_material"]
    side = body["gt_side"]
    rubbed = finish("Scuff | Disturbed clear coat", (.062,.068,.077), .28,.62)
    dark = finish("Scuff | Graphite drag", (.011,.013,.017), .06,.76)
    grey = finish("Scuff | Ground primer", (.256,.257,.244), .08,.69)
    pale = finish("Scuff | Barrier paint", (.707,.671,.567), .02,.72)
    silver = finish("Scuff | Cut edge", (.668,.701,.714), .73,.36)
    rng = Random(39514)
    rand = rng.uniform
    geometry = {}
    # Clear the raised number films when the study uses a racing livery.
    offset = .0046 if any(o.name.startswith("Left door | GT | Decal")
                          for o in bpy.context.scene.objects) else .00075

    def path(x):
        return .464 + .076*x + .009*sin(5.4*x-.5) - .014*(x-.3)**2

    def ribbon(mat, start, end, dz, width, layer, rake=.0, tooth=.27):
        # The coating feathers out towards the tail. Unequal edge wear keeps
        # adjacent paths distinct even on a continuous scrape.
        vertices, faces = geometry.setdefault(mat, ([], []))
        count = max(4, ceil((end-start)/.007))
        shift = offset + layer*.000115
        phase = rand(0,2*pi)
        for i in range(count+1):
            t = i/count
            x = start + t*(end-start)
            center = path(x) + dz + rake*(x-.14) + width*.075*sin(30*x+phase)
            taper = (.5+.5*t)*min(1, t*3.6, (1-t)*8)**.63
            half = .5*width*max(.018,taper)*(.86+.14*sin(x*67+phase))
            a = len(vertices)
            for edge in (-1,1):
                z = center + edge*half*rand(1-tooth,1+tooth)
                vertices.append((x, -side(x,z)-shift, z))
            if i:
                faces.append((a-2,a,a+1,a-1))

    # Three broad contacts interrupted by a change in pressure near the rib.
    for start,end,dz,width,rake in (
        (-.401,.672,.013,.033,.008), (-.34,.51,-.029,.025,-.014),
        (-.238,.613,.052,.014,-.011)):
        ribbon(rubbed,start,end,dz,width,0,rake,.46)
        ribbon(dark,start+.032,end-.008,dz-.002,width*.49,1,rake,.39)
        ribbon(grey,start+.044,end-.035,dz+.003,width*.40,2,rake,.50)
        for _ in range(10):
            x = rand(start,end-.064)
            ribbon(rng.choice((grey,pale,pale,dark)),x,min(end,x+rand(.031,.297)),
                   dz+rand(-.48,.48)*width,rand(.0021,.0085),rng.uniform(3,5),rake,.62)

    # Long paired cuts across the transfer. Break selected strokes into islands.
    for _ in range(23):
        dz = rand(-.079,.089)
        rake = rand(-.023,.018)
        start, end = rand(-.404,.014),rand(.238,.702)
        width = rand(.00065,.0022)
        ink = rng.choice((silver,pale,grey))
        while end-start > .022:
            stop = min(end,start+rand(.056,.427))
            ribbon(dark,start,stop,dz-.001,width*1.72,6,rake,.18)
            ribbon(ink,start,stop,dz,width,7,rake,.19)
            start = stop+rand(.009,.098)

    # Small broken flecks concentrated at the leading ends of the contact.
    for _ in range(95):
        x = rng.triangular(-.24,.654,.48)
        z = rng.choice((-.031,.017,.05)) + rand(-.024,.024)
        ribbon(rng.choice((dark,pale,grey)),x,x+rand(.003,.026),z,
               rand(.0008,.0042),rand(8,9),rand(-.016,.016),.63)

    return _scuff_meshes(geometry)


def impact_scuffs(body, amount):
    """Lay the left front contact marks on the undeformed skin. Amount is crush / .30."""
    if amount <= 0:
        return []
    amount = min(amount, 1.0)
    finish = body["_gt_material"]
    rubber = finish("Impact scuff | Rubber drag", (.006,.006,.005), .01,.89)
    primer = finish("Impact scuff | Fractured primer", (.071,.061,.049), .03,.84)
    paint = finish("Impact scuff | Barrier transfer", (.103,.087,.063), .025,.86)
    geometry = {}
    filmed = any(o.name.startswith("Left door | GT | Decal") for o in bpy.context.scene.objects)
    width, top, side = body["_gt_width"], body["gt_z"], body["gt_side"]

    def patch(crown, head, length, severity, seed):
        rng = Random(seed+(607 if bpy.context.scene.get('race_right_impact') else 0))
        rand = rng.uniform
        scale = .32 + .68*severity
        span = length*scale
        lift = .0046 if filmed and not crown else .0011

        def drag(mat, start, end, offset, gauge, layer):
            verts, faces = geometry.setdefault(mat, ([], []))
            count = max(3, ceil((end-start)*span/.004))
            depth = lift + .00010*layer
            rake = rand(-.033,.033)
            for i in range(count+1):
                t = i/count
                d = span*(1-start-(end-start)*t)
                x = head-d
                p = (offset + rand(-.18,.18)*gauge)*scale + rake*d
                half = gauge*scale*(.04+sin(pi*t)**.65)*rand(.23,.72)
                k = len(verts)
                for v in (p-half,p+half):
                    if crown:
                        y = -width(x)+.101+.138*d+v
                        verts.append((x,y,top(x,y)+depth))
                    else:
                        z = .514-.24*d+v
                        verts.append((x,-side(x,z)-depth,z))
                if i:
                    faces.append((k-2,k,k+1,k-1))

        # Painted composite exposes primer, not polished metal. Keep the
        # broken coating inside the tyre drag instead of scoring clean paint.
        for lane in (rand(-.032,-.011),rand(-.006,.010),rand(.013,.029)):
            drag(rubber,rand(0,.35),rand(.76,1),lane,rand(.011,.022),1)
            for _ in range(rng.randint(1,3)):
                a = rand(.17,.79)
                drag(rng.choice((paint,primer)),a,min(1,a+rand(.038,.19)),
                     lane+rand(-.004,.004),rand(.0006,.0023),rand(2,4))
        for _ in range(8):
            drag(rubber,rand(0,.52),rand(.58,1),
                 rand(-.052,.052),rand(.00048,.00155),rand(5,7))
        for _ in range(22):
            a = rng.triangular(.12,.95,.79)
            drag(rng.choice((rubber,primer,paint)),a,a+rand(.006,.045),
                 rand(-.046,.044),rand(.00075,.0026),rand(8,10))

    patch(True,1.763,.625,amount,8501)
    # Secondary contact behind the wheel follows deeper impacts only.
    if amount > .32:
        patch(False,.989,.222,(amount-.32)/.68,8502)
    return _scuff_meshes(geometry)


def _scuff_meshes(geometry):
    objects = []
    for mat,(vertices,faces) in geometry.items():
        mesh = bpy.data.meshes.new(mat.name)
        mesh.from_pydata(vertices,[],faces)
        mesh.materials.append(mat)
        mesh.polygons.foreach_set("use_smooth",[True]*len(faces))
        mesh.update()
        obj = bpy.data.objects.new("GT | "+mat.name,mesh)
        obj.visible_shadow = False
        bpy.context.collection.objects.link(obj)
        objects.append(obj)
    return objects

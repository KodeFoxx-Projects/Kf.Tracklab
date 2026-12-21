"""Generate two original subdivision bodies for TrackLab, in metres."""
import json
from math import cos, exp, pi, sqrt
from pathlib import Path
import struct

import bmesh
import bpy

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets" / "CupCars"

# Nose to tail. Half-width and centreline height in the game's local frame.
HATCH = [
    (-2.016,.583,.624), (-2.009,.677,.627), (-1.953,.778,.654),
    (-1.875,.836,.693), (-1.73,.869,.725), (-1.554,.889,.751),
    (-1.195,.9,.796), (-.94,.887,.826), (-.772,.867,.844),
    (-.406,.861,.859), (.12,.865,.877), (.663,.862,.896),
    (.948,.866,.927), (1.17,.889,.956), (1.384,.9,.988),
    (1.657,.884,1.022), (1.835,.85,1.025), (1.921,.811,1.008),
    (1.988,.757,.978), (2.01,.689,.961), (2.014,.612,.957)
]
COUPE = [
    (-2.218,.622,.682), (-2.21,.721,.692), (-2.154,.821,.715),
    (-2.064,.855,.739), (-1.885,.884,.773), (-1.636,.917,.804),
    (-1.385,.928,.832), (-1.151,.917,.845), (-.982,.899,.856),
    (-.835,.887,.868), (-.665,.887,.875), (-.198,.882,.881),
    (.524,.883,.895), (.729,.887,.902), (.928,.905,.91),
    (1.15,.924,.928), (1.308,.927,.948), (1.497,.924,.959),
    (1.844,.892,.958), (2.006,.874,.941), (2.12,.845,.92),
    (2.191,.794,.904), (2.206,.738,.899), (2.208,.68,.899)
]

# Lid rail positions and roof centre heights. A short, arched cap on the BMW
# leaves room for the sloped backlight, flat boot and removable racing wing.
HATCH_LID = [
    (-.16,.562,1.351),(-.132,.596,1.369),(.13,.637,1.415),
    (.577,.651,1.441),(1.051,.637,1.428),(1.316,.593,1.393),
    (1.547,.589,1.368),(1.585,.579,1.36)
]
COUPE_LID = [
    (-.081,.594,1.284),(-.062,.615,1.305),(.102,.638,1.344),
    (.45,.651,1.362),(.557,.645,1.358),(.835,.639,1.321),
    (1.013,.628,1.233),(1.154,.604,1.165),(1.176,.58,1.147)
]


def profile(rows, z):
    for (a, x, y), (b, u, v) in zip(rows, rows[1:]):
        if z <= b:
            t = (z - a) / (b - a)
            return x + (u - x)*t, y + (v - y)*t
    return rows[-1][1:]


def make(name, hatch):
    sections = HATCH if hatch else COUPE
    roof = HATCH_LID if hatch else COUPE_LID
    axles = (-1.195, 1.384) if hatch else (-1.385, 1.308)
    radius = .309 if hatch else .325
    arch = radius + .037
    floor = .135 if hatch else .108
    z0, z1 = sections[0][0], sections[-1][0]
    points, faces, index = [], [], {}

    def add(x, y, z):
        # Blender +Y becomes Godot -Z at export.
        key = tuple(round(v, 6) for v in (x, -z, y))
        if key not in index:
            index[key] = len(points)
            points.append(key)
        return index[key]

    def join(a, b):
        for j in range(len(a)-1):
            faces.append((a[j], b[j], b[j+1], a[j+1]))

    def station(z, side):
        w, top = profile(sections,z)
        dz = min(abs(z-a) for a in axles)
        foot = radius + sqrt(max(0, arch**2-dz**2)) if dz<arch+.000001 else floor
        h = top - foot
        # The shoulder catches a ribbon of light around each arch. Door
        # centres remain nearly flat for lettering, with a tucked sill below.
        crown = exp(-(dz/.395)**2)
        taper = max(0,1-min(z-z0,z1-z)/.51)
        belt = top-min(.143, h*.49)
        scallop = .008 if hatch else .013
        shoulder = .018 if hatch else .024
        def v(x,y):
            # Sweep the lower valances and high bonnet lip into the main face.
            low = max(0, (.246-y)/.18)
            high = max(0, .18-(top-y))/.18
            depth = (.047*low**2+.023*high**3)*taper**2
            return add(side*x,y,z+depth*(1 if z<0 else -1))
        return [
            v(0,top),
            v(.405*w,top-.003),
            v(.68*w,top-.013+crown*.006),
            v(.811*w,top-.021+crown*shoulder),
            v(w-.072,top-.032+crown*shoulder),
            v(w-.025,top-.068+crown*.015),
            v(w-.003,belt+.023),
            v(w,belt),
            v(w-.003,belt-.023),
            v(w-scallop*(1-crown),foot+.53*(belt-foot)),
            v(w-.003,foot+.22*(belt-foot)),
            v(w,foot+.014),
            v(w-.018,foot),
            v(w-.195,foot-.007)
        ]

    zs = {row[0] for row in sections}
    for center in axles:
        zs.update(center+arch*cos(pi*j/12) for j in range(13))
        for sign in (-1, 1):
            zs.update(center+sign*(arch+extra) for extra in (.008,.021))
    # Snap redundant stations before constructing the control cage.
    zs = sorted({round(z,6) for z in zs})
    for side in (-1,1):
        rings = [station(z,side) for z in zs]
        for a,b in zip(rings,rings[1:]):
            join(a,b)
        # Shaped bumper caps use the same end rails as the flanks. Four
        # longitudinal support edges retain the grille and light clearances.
        for ring in (rings[0],rings[-1]):
            last = ring[:5]
            for j in range(5,13):
                x,y,z = points[ring[j]]
                row = [add(x*k,z,-y) for k in (0,.4,.72,.91)] + [ring[j]]
                join(last,row)
                last=row
        last = None
        for z,w,h in roof:
            row = [add(side*w*k,h-drop,z) for k,drop in
                   [(0,0),(.49,.008),(.81,.021),(.954,.034),(1,.052),(.999,.063)]]
            if last:
                join(last,row)
            last=row

    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(points,[],faces)
    assert not mesh.validate(), 'Invalid control cage'
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for polygon in mesh.polygons:
        polygon.use_smooth=True
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    sub=obj.modifiers.new('Rounded metal and roof crown','SUBSURF')
    sub.levels=sub.render_levels=1
    sub.boundary_smooth='PRESERVE_CORNERS'
    dec=obj.modifiers.new('Trackside triangle budget','DECIMATE')
    dec.ratio=.50
    dec.use_collapse_triangulate=True
    paint=bpy.data.materials.new(name+' paint')
    paint.diffuse_color=(.93,.55,.033,1) if hatch else (.86,.91,.98,1)
    mesh.materials.append(paint)
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/(name+'.blend')),compress=True)
    file=DEST/(name+'.glb')
    bpy.ops.export_scene.gltf(filepath=str(file),export_format='GLB',use_selection=True,
                              export_yup=True,export_animations=False,export_apply=True,
                              export_materials='NONE',export_normals=True)
    data=file.read_bytes()
    length,=struct.unpack_from('<I',data,12)
    model=json.loads(data[20:20+length])
    part,=model['meshes'][0]['primitives']
    count=model['accessors'][part['indices']]['count']//3
    assert 2200<count<8000 and 'NORMAL' in part['attributes']
    assert len(model['meshes'])==1 and not model.get('images')
    print(f'{name} exported: {count} triangles, {len(data)} bytes')


if __name__=='__main__':
    DEST.mkdir(parents=True,exist_ok=True)
    for name in ('ClioCup','M2CS'):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version=0
        make(name,name=='ClioCup')

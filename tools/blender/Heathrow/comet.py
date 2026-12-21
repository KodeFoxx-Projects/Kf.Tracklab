"""Generate TrackLab's Comet, a fictional retired twinjet for the Heathrow apron."""
from math import cos, sin, tau
from pathlib import Path
import json
import struct
import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
GLB = HERE.parents[2] / "Assets" / "Heathrow" / "Comet.glb"
IVORY, SILVER, ALLOY = "FFF7E9", "D4DFE4", "8798A7"
NAVY, CRIMSON, AMBER = "152952", "D72846", "FFB228"
GLASS, RUBBER, INT = "13253A", "1A222C", "090E17"
SCALE = 1.5
vertices, faces, colours = [], [], []


def row(points):
    start = len(vertices)
    vertices.extend(tuple(v*SCALE for v in xyz) for xyz in points)
    return list(range(start, len(vertices)))


def panel(indices, paint, flip=False):
    faces.append(indices[::-1] if flip else indices)
    colours.append(paint)


def loft(sections, paint, *, flip=False, caps=None):
    """Stitch successive closed rings, allowing different paint at each facet."""
    rings = [row(ring) for ring in sections]
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(len(a)):
            k = (j+1) % len(a)
            panel([a[j], b[j], b[k], a[k]], paint(i, j) if callable(paint) else paint, flip)
    if caps:
        panel(rings[0], caps[0], flip)
        panel(rings[-1], caps[1], not flip)


def shell(x, sections, paint, caps=None, count=16, angles=None):
    angles = angles or [j*tau/count for j in range(count)]
    rings = [[(x+rx*cos(angle), y, z+rz*sin(angle)) for angle in angles]
             for y, z, rx, rz in sections]
    loft(rings, paint, caps=caps)


def fuselage():
    # Stations run from the auxiliary exhaust to the nose radome.
    sections = [(-21.5,4.52,.23,.22), (-20,4.54,.48,.5), (-17,4.45,1.08,1.11),
                (-14,4.18,1.74,1.82), (-11,4,2.1,2.17), (15,4,2.1,2.17),
                (16.6,3.98,2.04,2.12), (17.65,3.86,1.95,2), (19.1,3.56,1.68,1.53),
                (20.36,3.4,1.24,1.08), (21.15,3.38,.73,.68), (21.5,3.35,.2,.17)]

    # Leave narrow mullions between windshield panes.
    angles = [j*tau/24 for j in range(24)]
    for j in (3,6,9):
        angles.extend([angles[j]-.024, angles[j]+.024])
    angles.sort()

    def hull(i, index):
        j = int((angles[index]+.00001)*24/tau)
        if i == 7 and 1 <= j <= 10:
            return ALLOY if angles[index+1]-angles[index] < .05 else GLASS
        if i < 2:
            return NAVY
        if j in (13,22):
            return AMBER
        if j in (14,21):
            return CRIMSON
        return NAVY if 15 <= j <= 20 else IVORY

    shell(0, sections, hull, (INT, IVORY), angles=angles)
    for side in (-1, 1):
        # Cabin windows and doors follow the two flat facets at the shoulder.
        def placard(y, z, w, h, offset, paint):
            def half_width(height):
                # Project the window onto the side of the faceted hull.
                a = abs(height-4)/2.17
                return 2.1*min((cos(tau/48)-a*sin(t))/cos(t) for t in (tau/48,3*tau/48))
            strips = [(-.50,.32),(-.35,.5),(.35,.5),(.50,.32)]
            if h>1:
                strips[2:2] = [((height-z)/h,.5) for height in (3.44,4,4.56)]
            rows = [row([(side*(half_width(z+t*h)+offset), y+w*half*u, z+t*h) for u in (-1,1)])
                    for t,half in strips]
            for a,b in zip(rows,rows[1:]):
                panel(a+b[::-1], paint, flip=side<0)

        for i in range(36):
            y = -10.6 + i*.70
            if min(abs(y-door) for door in (-9.45, 1.65, 14.45)) > .82:
                placard(y, 4.31, .37, .44, .025, GLASS)
        for door in (-9.45, 1.65, 14.45):
            placard(door, 4.04, 1.12, 1.86, .02, ALLOY)
            placard(door, 4.04, .98, 1.72, .04, SILVER)
            placard(door, 4.31, .32, .40, .06, GLASS)


def surfaces(side):
    # A swept wing with a cranked trailing edge, flap seam and turned-up tip.
    def wing(stations, palette):
        profile = [(0,.12), (.24,.65), (.28,.69), (.66,1), (1,.08), (.96,-.3), (.3,-.56), (0,-.08)]
        loft([[(side*x, aft+t*(lead-aft), z+d*h) for t,d in profile]
              for x, aft, lead, z, h in stations], palette, flip=side<0, caps=(ALLOY, CRIMSON))

    wing([(1.35,-5.5,4.8,2.91,.73), (7.4,-5.25,1.92,3.18,.54),
          (17.9,-8.6,-6.32,4.52,.17), (18.7,-8.99,-7.12,4.72,.13),
          (19.12,-9.38,-7.73,5.25,.1), (19.44,-9.92,-8.61,6.51,.08),
          (19.5,-10.03,-8.92,6.85,.06)],
         lambda i,j: [SILVER,ALLOY,IVORY,IVORY,ALLOY,SILVER,SILVER,ALLOY][j]
         if i<3 else [NAVY, CRIMSON, AMBER][i-3])
    wing([(.32,-19.55,-14.13,4.6,.24), (7.21,-21.24,-19.46,5.28,.13),
          (7.55,-21.32,-19.71,5.34,.08)],
         lambda i,j: CRIMSON if i else (ALLOY if j==1 else SILVER))


def tail():
    # Offset sunset flashes on the fin. Keep everything in the same mesh.
    sections = [(4.73,-19.43,-10.89,.32), (6.14,-19.78,-14.16,.27), (8.2,-20.3,-15.58,.22),
                (9.94,-20.68,-16.77,.16), (10.45,-20.78,-17.07,.15),
                (11.18,-20.92,-17.6,.12), (12.50,-21.2,-18.48,.08)]
    loft([[(x, aft,z), (x, lead,z), (-x,lead,z), (-x,aft,z)] for z,aft,lead,x in sections],
         lambda i,j: [NAVY,NAVY,CRIMSON,IVORY,AMBER,NAVY][i], flip=True, caps=(NAVY, NAVY))


def engine(side):
    x, z = 6.62*side, 2.01
    # Wing pylon and a rolled inlet with a recessed fan.
    loft([[(x-r,a,h),(x+r,a,h),(x+r,b,h),(x-r,b,h)]
          for h,r,a,b in [(2.32,.36,-1,3.2),(3.28,.16,-2.14,1.38)]],
         SILVER, flip=True, caps=(SILVER,SILVER))
    rings = [(-1.04,.56),(-.45,.65),(-.4,.95),(.41,1.14),(.48,1.19),
             (2.76,1.36),(3.35,1.33),(3.55,1.23),(3.56,1.08),(3.27,1),(3.08,.94)]
    shell(x, [(y,z,r,r) for y,r in rings],
          lambda i,j: [ALLOY,INT,ALLOY,SILVER,NAVY,CRIMSON,SILVER,SILVER,ALLOY,INT][i],
          (INT, INT))
    for j in range(12):
        def blade(rad, t):
            angle = tau*(j+t)/12
            return x+rad*cos(angle), 3.09, z+rad*sin(angle)
        panel(row([blade(.2,0),blade(.2,.6),blade(.93,.26),blade(.93,-.2)]), "394453")
    shell(x, [(3.07,z,.24,.24),(3.45,z,.07,.07)], ALLOY, (ALLOY, SILVER), 10)


def axle(a, b, radius, paint, cap=None, count=8):
    axis = (Vector(b)-Vector(a)).normalized()
    u = axis.orthogonal().normalized()*radius
    v = u.cross(axis)
    loft([[Vector(p)+cos(tau*j/count)*u+sin(tau*j/count)*v for j in range(count)] for p in (a,b)],
         paint, caps=(cap or paint, cap or paint))


def gear(x, y, radius, main):
    axle((x,y,radius), (x,y,3.2), .16, ALLOY)
    axle((x,y,1.05), (x*.75,y+1.23,2.54), .095, SILVER)
    for dy in ([-.58,.58] if main else [0]):
        for side in (-1,1):
            axle((x+side*.08,y+dy,radius), (x+side*.48,y+dy,radius), radius, RUBBER, count=12)
        axle((x-.51,y+dy,radius), (x+.51,y+dy,radius), radius*.51, ALLOY, SILVER)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    fuselage()
    tail()
    gear(0,15,.37,False)
    for side in (-1,1):
        surfaces(side)
        engine(side)
        gear(3.43*side,-2.82,.54,True)
    mesh = bpy.data.meshes.new("Comet")
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), "Geometry needed repair"
    paint = mesh.color_attributes.new(name="Livery", type='BYTE_COLOR', domain='CORNER')
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel / 255 for channel in bytes.fromhex(colour)) + (1,)
        for i in face.loop_indices:
            paint.data[i].color_srgb = rgba
    material = bpy.data.materials.new("Apron paint")
    material.use_backface_culling = True
    nodes = material.node_tree.nodes
    livery = nodes.new("ShaderNodeVertexColor")
    livery.layer_name = paint.name
    livery.location = (-530,280)
    shader = nodes.get("Principled BSDF")
    shader.inputs['Roughness'].default_value = .66
    material.node_tree.links.new(livery.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)
    obj = bpy.data.objects.new("Comet", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Comet.blend"), compress=True)
    GLB.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(GLB), export_format='GLB', use_selection=True,
                              export_yup=True, export_animations=False, export_vertex_color='ACTIVE')
    data = GLB.read_bytes()
    (length,) = struct.unpack_from('<I',data,12)
    doc = json.loads(data[20:20+length])
    [model] = doc["meshes"]
    [part] = model["primitives"]
    assert 'COLOR_0' in part['attributes'] and not doc.get('images')
    count = doc['accessors'][part['indices']]['count']//3
    assert count < 4000
    print(f"Comet exported, {count} triangles, {len(data)} bytes")


if __name__ == "__main__":
    build()

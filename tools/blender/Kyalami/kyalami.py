"""Blender 5.3 --background --factory-startup --python tools/blender/Kyalami/kyalami.py

Metres. Blender -Y faces the lane (+Z in Godot). The centre stands at +X.
Pit lengths and John Love suite dimensions from the venue's published plans
https://www.kyalamigrandprixcircuit.com/convention-centre-venues/pit-garages/
https://www.kyalamigrandprixcircuit.com/convention-centre-venues/john-love-launch-area/
The facade, heights and tree silhouette are visual approximations.
"""
import json
from math import cos, sin, pi
from pathlib import Path
from random import Random
from struct import unpack_from

import bpy
from mathutils import Vector


DEST = Path(__file__).resolve().parents[3] / "Assets/Kyalami"
SILVER, STEEL, GRAPHITE, BLACK = "CDD1D1", "8A979E", "303A40", "121C23"
vertices, faces, paints = [], [], []


def face(points, colour, surface=0):
    start = len(vertices)
    vertices.extend(points)
    faces.append(tuple(range(start, len(vertices))))
    paints.append((colour, surface))


def wall(a, b, low, high, colour, surface=0):
    face([(*a, low), (*b, low), (*b, high), (*a, high)], colour, surface)


def box(x, y, z, width, depth, height, colour):
    base = [(x+u*width/2, y+v*depth/2) for u, v in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    for i, b in enumerate(base):
        wall(base[i-1], b, z, z+height, colour)
    face([(*p, z+height) for p in base], colour)
    face([(*p, z) for p in reversed(base)], colour)


def material(name, roughness, metallic=0, glow=None):
    mat = bpy.data.materials.new(name)
    nodes = mat.node_tree.nodes
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    if glow:
        shader.inputs["Emission Color"].default_value = (*glow, 1)
        shader.inputs["Emission Strength"].default_value = 1
    paint = nodes.new("ShaderNodeVertexColor")
    paint.layer_name = "Paint"
    mat.node_tree.links.new(paint.outputs["Color"], shader.inputs["Base Color"])
    return mat


def export(name, materials, budget):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), name
    for mat in materials:
        mesh.materials.append(mat)
    tint = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for polygon, (colour, surface) in zip(mesh.polygons, paints, strict=True):
        polygon.material_index = surface
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for loop in polygon.loop_indices:
            tint.data[loop].color_srgb = rgba
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    path = DEST / (name+".glb")
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", export_yup=True,
                              export_animations=False, export_vertex_color="ACTIVE")
    data = path.read_bytes()
    doc = json.loads(data[20:20+unpack_from("<I", data, 12)[0]])
    model, = doc["meshes"]
    parts = model["primitives"]
    assert not doc.get("images") and len(parts) == len(materials)
    assert all("COLOR_0" in p["attributes"] for p in parts)
    triangles = sum(doc["accessors"][p["indices"]]["count"]//3 for p in parts)
    print(name, tuple(round(d, 2) for d in obj.dimensions), len(parts), "surfaces", triangles, "triangles")
    assert triangles <= budget
    bpy.data.objects.remove(obj, do_unlink=True)
    vertices.clear()
    faces.clear()
    paints.clear()


def garages():
    # Keep a double bay centred for the returning crew when the circuit
    # scales the 228 m building to the usable apron length.
    box(-14, 4.5, -1.6, 200, 12, 5.5, GRAPHITE)
    box(-60.225, -5, -1.6, 107.55, 7, 5.5, GRAPHITE)
    box(46, -5, -1.6, 80, 7, 5.5, GRAPHITE)
    box(0, -5, 3.53, 12, 9.5, .25, STEEL)
    wall((-5.9,-1.55), (5.9,-1.55), 1.7, 2.03, "F0C455", 2)
    box(-14, 0, 3.78, 200, 21, .5, BLACK)
    for i in range(40):
        x = -111.5 + (107.55/22 if i<=22 else 5)*i
        if i != 23:
            box(x-2.27, -9.49, -1.5, .45, 2, 5.3, GRAPHITE)
        wall((x-1.83, -10.52), (x+2.25, -10.52), 3.83, 3.94, "FFDC94", 2)
        if i in (22,23):
            continue
        box(x+.23, -8.57, -.8, 4.45, .11, 4.25, BLACK if i%5 == 2 else "6E7D83")
        for z in (.52, 1.06, 1.6, 2.14, 2.68):
            wall((x-1.99, -8.65), (x+2.42, -8.65), z, z+.04, GRAPHITE)
        wall((x-1.95, -8.68), (x+2.4, -8.68), 1.61, 2.09, "31434A", 1)
    # Upper galleries. Dark mullions, finely jointed aluminium and cool reflections.
    for side in (-1, 1):
        y = 10.46*side
        for i in range(40):
            x = -114+5*i
            a, b = (x, y), (x+5, y)
            if side > 0:
                a, b = b, a
            for low, high in ((4,4.52), (6.7,8.52), (10.72,12), (12,13.13)):
                wall(a, b, low, high, STEEL)
                wall((a[0]-.02*side,y+.04*side), (b[0]+.02*side,y+.04*side),
                     low+.022, high, ("C5CBCD", SILVER, "C8CED0")[i%3])
            for low, high in ((4.52,6.7), (8.52,10.72)):
                wall(a, b, low, high, BLACK)
                for j in range(3):
                    u, v = (j+.025)/3, (j+.975)/3
                    paint = ("384E5B", "475E6A", "273D48", "4C6470", "324958")[(i*3+j)%5]
                    wall((a[0]-5*u*side, y+.05*side), (a[0]-5*v*side,y+.05*side),
                         low+.08, high-.08, paint, 1)
    wall((-114,10.46), (-114,-10.46), 4, 13.13, STEEL)
    box(-14, 0, 13.12, 200, 21.12, .19, SILVER)
    for x in (-102, -74, -46, -18, 10, 38, 66):
        box(x, 2.4, 13.31, 8, 3.1, .6, STEEL)
        box(x, 2.4, 13.91, 8.18, 3.24, .08, SILVER)


def centre():
    # The folded curtain wall wraps around two different radii on the end elevation.
    outline = [(86+1.55*i, -11) for i in range(16)]
    outline.extend((110+4*sin(i*pi/24),-7-4*cos(i*pi/24)) for i in range(13))
    outline.extend((114, -7+13*i/10) for i in range(1,10))
    outline.extend((109+5*cos(i*pi/24),6+5*sin(i*pi/24)) for i in range(13))
    outline += [(109-23*i/15, 11) for i in range(1,16)]
    face([(*p, 14) for p in outline], "ABB5B8")
    face([(*p, 3.82) for p in reversed(outline)], GRAPHITE)
    box(86, 0, -.75, .48, 21.98, 14.74, SILVER)
    for i, (a, b) in enumerate(zip(outline, outline[1:])):
        # Half of the end face has the black spandrel. The other half has a silver return.
        silver = a[1] >= -1
        c = SILVER if silver else BLACK
        wall(a, b, 3.82, 4.38, STEEL)
        wall(a, b, 6.93, 9.18, c)
        wall(a, b, 11.7, 13.32, c)
        wall(a, b, 13.32, 14, SILVER)
        dx, dy = b[0]-a[0], b[1]-a[1]
        length = (dx*dx+dy*dy)**.5
        def point(offset, u):
            return (a[0]+dx*u+dy*offset/length, a[1]+dy*u-dx*offset/length)
        for low, high in ((4.38,6.93), (9.18,11.7)):
            wall(a,b,low,high,BLACK)
            colour = ("314D5E","243846","445F69","597583")[i%4]
            wall(point(.036,.024),point(.036,.976),low+.045,high-.045,colour,1)
        wall(point(-1,0),point(-1,1),-.9,3.83,BLACK)
        wall(point(-.98,.05),point(-.98,.95),.11,3.39,"717469" if i%4==0 else "384D54",1)
    for x in (90, 95, 100, 105, 110):
        box(x, -10.13, -1.2, .38, .38, 5.04, GRAPHITE)
    # Freestanding red letterforms on the silver end of the building.
    strokes = {
        "K": ["02","87","85"], "Y": ["03","53","39"], "A": ["21","17","46"],
        "L": ["02","27"], "M": ["20","03","35","57"], "I": ["19"]
    }
    points = [(0,1),(.5,1),(0,0),(.5,.5),(.25,.5),(1,1),(.75,.5),(1,0),(0,.5),(.5,0)]
    for i, letter in enumerate("KYALAMI"):
        for p, q in strokes[letter]:
            a, b = points[int(p)], points[int(q)]
            y = -.24+i*.875
            u, v = Vector((y+a[0]*.64, 12.08+a[1]*1.18)), Vector((y+b[0]*.64, 12.08+b[1]*1.18))
            normal = Vector((u.y-v.y, v.x-u.x)).normalized()*.077
            face([(114.06,*p) for p in (u-normal,v-normal,v+normal,u+normal)],"F43224",2)


def eucalyptus():
    rng = Random(31)

    def limb(a, b, start, end, sides):
        axis = (b-a).normalized()
        u = axis.cross(Vector((1,0,0))).normalized()
        v = axis.cross(u)
        ring = [u*cos(i*2*pi/sides)+v*sin(i*2*pi/sides) for i in range(sides)]
        for i, p in enumerate(ring):
            q = ring[i-1]
            face([a+q*start,a+p*start,b+p*end,b+q*end],("87715A","705D48","AD9B81")[i%3])

    def foliage(centre, r):
        # Irregular separated sprays leave sky gaps above the long bare trunk.
        top = centre+Vector((.12,.08,r*.78))
        base = centre-Vector((.24,0,r*.58))
        angle = rng.uniform(0,2*pi)
        edge = [centre+Vector((cos(angle+i*pi/3)*r, sin(angle+i*pi/3)*r, rng.uniform(-.44,.44)))
                *rng.uniform(.68,1.24) for i in range(6)]
        for i, p in enumerate(edge):
            face([edge[i-1],p,top],rng.choice(("627342","49674A","607952","758250")))
            face([p,edge[i-1],base],rng.choice(("415A40","3C5748","475C40")))

    fork = Vector((.44,-.2,5.6))
    limb(Vector((0,0,-.8)),fork,.45,.28,8)
    for i in range(7):
        theta = i*2.4
        radial = Vector((cos(theta),sin(theta),0))
        elbow = fork + radial*(1.9-.18*i)+Vector((.26,0,2.1+i*.7))
        limb(fork,elbow,.18,.12,5)
        for j in (-1,1):
            tip = elbow + radial*rng.uniform(.9,2.25) + Vector((-radial.y*j,radial.x*j,2.6+i*.16))
            limb(elbow,tip,.12,.038,4)
            for k in range(6):
                spray = Vector((cos(k*2.4+theta),sin(k*2.4+theta),rng.uniform(-.6,1.0)))
                foliage(tip+spray, rng.uniform(.44,1.19))


bpy.ops.wm.read_factory_settings(use_empty=True)
DEST.mkdir(exist_ok=True, parents=True)
garages()
centre()
export("Convention", [material("Cladding",.47,.16), material("SunsetGlass",.2,.42,(.018,.012,.006)),
                      material("Lamps",.36,0,(.58,.073,.02))], 9000)
eucalyptus()
export("Eucalyptus", [material("Highveld",.92)], 1250)

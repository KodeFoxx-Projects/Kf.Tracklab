"""Original British landmarks. Run in a separate factory-startup Blender process.

Metres, local -Y faces the observer. UV0 preserves quads for CircuitWorld.ReadPanels.
"""
from pathlib import Path
from math import cos, sin, pi
import bpy
import json
import struct

DEST = Path(__file__).resolve().parents[3] / "Assets/TrackEdge/BritishCircuits.glb"
WHITE, RED, SLATE, GLASS, FRAME = "F2F1EE", "BC2735", "3A4655", "305469", "BBC6CB"
STONE, CAP, DARK = "A59479", "D6C6AC", "76695C"
faces = []


def panel(paint, *points):
    faces.append((paint, points))


def part(name):
    assert 0 < len(faces) <= 1024, (name, len(faces))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([p for _, points in faces for p in points], [],
                     [tuple(range(i, i+4)) for i in range(0, len(faces)*4, 4)])
    assert not mesh.validate(), name
    uv = mesh.uv_layers.new(name="Panel")
    tint = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for face, (colour, _) in zip(mesh.polygons, faces, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for i, loop in enumerate(face.loop_indices):
            uv.data[loop].uv = (face.index/1024, 1-i/4)
            tint.data[loop].color_srgb = rgba
    mesh.materials.append(material)
    bpy.context.collection.objects.link(bpy.data.objects.new(name, mesh))
    faces.clear()


def slab(x, y, z, width, depth, height, paint):
    a, b = width/2, depth/2
    bottom = [(x+u, y+v, z) for u, v in ((-a,-b), (a,-b), (a,b), (-a,b))]
    top = [(u, v, z+height) for u, v, _ in bottom]
    for i, t in enumerate(top):
        panel(paint, bottom[i-1], bottom[i], t, top[i-1])
    panel(paint, *top)
    panel(paint, *reversed(bottom))


def control():
    # Projecting semicircular observation room, wraparound glazing and roof gallery.
    def drum(z, radius, height, paint):
        ring = [(radius*cos(pi*i/24), -radius*sin(pi*i/24)) for i in range(25)]
        ring.extend([(-radius, 4.8), (radius, 4.8)])
        for i, (x, y) in enumerate(ring):
            a, b = ring[i-1]
            panel(paint, (x,y,z), (a,b,z), (a,b,z+height), (x,y,z+height))
        for i in range(0, 24, 2):
            panel(paint, (0,0,z+height), *((x,y,z+height) for x,y in reversed(ring[i:i+3])))
        panel(paint, (-radius,0,z+height), (radius,0,z+height),
              (radius,4.8,z+height), (-radius,4.8,z+height))

    drum(-3, 4.85, 6.6, WHITE)
    drum(3.6, 5.2, .45, SLATE)
    for z in (4.05, 7.7, 11.35):
        drum(z, 5.15, .95, WHITE)
        drum(z+.95, 5.04, 2.32, GLASS)
        drum(z+3.27, 5.55, .38, RED)
    drum(15, 5.75, .32, WHITE)
    slab(0, 2, 15.32, 5, 3.8, 1.65, FRAME)
    slab(0, 2, 16.97, 5.3, 4, .2, SLATE)
    slab(0, 2, 17.17, .14, .14, 5, FRAME)
    slab(-3, -4.18, -.4, 1.7, .14, 3.2, GLASS)
    part("RaceControl")

    for z in (5, 8.65, 12.30):
        for i in range(0, 25, 2):
            a = pi*i/24
            slab(5.065*cos(a), -5.065*sin(a), z, .13, .13, 2.32, WHITE)
        for side in (-1, 1):
            for y in (1.55, 3.1, 4.7):
                slab(side*5.065, y, z, .13, .13, 2.32, WHITE)
    for i in range(13):
        a = pi*i/12
        slab(5.5*cos(a), -5.5*sin(a), 15.32, .085, .085, 1, SLATE)
        if i:
            b = pi*(i-1)/12
            for z in (15.8, 16.26):
                panel(SLATE, (5.5*cos(a),-5.5*sin(a),z), (5.5*cos(b),-5.5*sin(b),z),
                      (5.5*cos(b),-5.5*sin(b),z+.07), (5.5*cos(a),-5.5*sin(a),z+.07))
    part("ControlFrames")


def bridge():
    # Surviving triple arcade. The intrados, spandrels and ashlar voussoirs
    # follow concentric arcs and leave each opening clear through the depth.
    slab(0, 0, 6.6, 30, 3.2, .84, STONE)
    slab(0, 0, 7.44, 30.4, 3.56, .26, CAP)
    for x in (-13.5, -4.5, 4.5, 13.5):
        slab(x, 0, -7, 2, 3.2, 13.6, STONE)
        slab(x, 0, -7, 1.1, 4, 13.45, STONE)
        slab(x, 0, 2.35, 2.28, 4.18, .24, CAP)
        slab(x, 0, 6.45, 1.34, 4.22, .30, CAP)

    def arch(x, i, side, radius, depth=1.6):
        a = pi*i/25
        return (x+radius*cos(a), depth*side, 2.58+radius*sin(a))

    for x in (-9, 0, 9):
        for i in range(25):
            panel(DARK, arch(x,i,1,3.5), arch(x,i+1,1,3.5),
                  arch(x,i+1,-1,3.5), arch(x,i,-1,3.5))
            for side in (-1,1):
                a, b = arch(x,i,side,3.5), arch(x,i+1,side,3.5)
                panel(STONE, a, b, (b[0], b[1], 6.6), (a[0], a[1], 6.6))
    part("StarkeysBridge")

    for x in (-9, 0, 9):
        for i in range(25):
            for side in (-1,1):
                colour = CAP if i==12 else ("BDAC90", "C7B79E", "B7A58A")[i%3]
                outer = 4.16 if i==12 else 3.96
                panel(colour, arch(x,i+.03,side,3.5,1.66), arch(x,i+.97,side,3.5,1.66),
                      arch(x,i+.97,side,outer,1.66), arch(x,i+.03,side,outer,1.66))
    for side in (-1,1):
        for i in range(-9, 10):
            slab(1.55*i, side*1.63, 6.93, 1.49, .12, .23, CAP)
    part("Masonry")


bpy.ops.wm.read_factory_settings(use_empty=True)
material = bpy.data.materials.new("TrackLab British circuits")
nodes = material.node_tree.nodes
vertex_colour = nodes.new("ShaderNodeVertexColor")
vertex_colour.layer_name = "Paint"
shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
material.node_tree.links.new(vertex_colour.outputs["Color"], shader.inputs["Base Color"])
control()
bridge()
bpy.ops.export_scene.gltf(filepath=str(DEST), export_format="GLB",
                          export_yup=True, export_animations=False, export_vertex_color="ACTIVE")
data = DEST.read_bytes()
length, = struct.unpack_from("<I", data, 12)
doc = json.loads(data[20:20+length])
assert not doc.get("images") and len(doc["meshes"]) == 4
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert {"COLOR_0", "TEXCOORD_0"} <= primitive["attributes"].keys()
    count = doc["accessors"][primitive["indices"]]["count"]//3
    assert doc["accessors"][primitive["attributes"]["POSITION"]]["count"] == 2*count <= 4096
    print(f"{mesh['name']} {count} triangles")

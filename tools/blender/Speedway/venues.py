"""Original TrackLab modules. Run with blender --background --factory-startup --python venues.py.

Metres, local -Y faces the circuit. As in Snetterton, each GLB quad has a
stable UV address for the wet-weather circuit batch. No texture dependencies.
"""
import json
import struct
from pathlib import Path
import bpy

DEST = Path(__file__).resolve().parents[3] / "Assets/TrackEdge/Speedway.glb"
WHITE, ICE, GLASS, INK = "FAF7ED", "C5D4D4", "32627E", "182E42"
ZINC, STEEL, BLUE, RED, YELLOW = "A8B1B6", "536578", "2862AA", "CC3336", "FFBE24"
faces = []


def quad(colour, a, b, c, d):
    faces.append((colour, (a, b, c, d)))


def slab(x, y, z, width, depth, height, paint, cut=0):
    # Chamfer four corners of an overhanging floor plate.
    a, b = width/2, depth/2
    corners = [(-a,-b), (a,-b), (a,b), (-a,b)]
    if cut:
        corners = [(-a+cut,-b), (a-cut,-b), (a,-b+cut), (a,b-cut),
                   (a-cut,b), (-a+cut,b), (-a,b-cut), (-a,-b+cut)]
    bottom = [(x+u,y+v,z) for u,v in corners]
    top = [(x+u,y+v,z+height) for u,v in corners]
    for i, t in enumerate(top):
        quad(paint, bottom[i-1], bottom[i], t, top[i-1])
    for i in range(1,len(top)-2,2):
        quad(paint, top[0], top[i], top[i+1], top[i+2])
        quad(paint, bottom[0], bottom[i+2], bottom[i+1], bottom[i])


def part(name):
    assert 0 < len(faces) <= 1024, (name,len(faces))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([p for _,points in faces for p in points], [],
                     [tuple(range(i,i+4)) for i in range(0,len(faces)*4,4)])
    assert not mesh.validate(), name
    code = mesh.uv_layers.new(name="Panel")
    tint = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for face, (colour, _) in zip(mesh.polygons, faces, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for i, loop in enumerate(face.loop_indices):
            code.data[loop].uv = (face.index/1024,1-i/4)
            tint.data[loop].color_srgb = rgba
    mesh.materials.append(material)
    bpy.context.collection.objects.link(bpy.data.objects.new(name,mesh))
    faces.clear()


def pagoda():
    # A stepped viewing tower with wraparound glazing and cantilevered decks.
    slab(0,0,-2,40,18,8,STEEL,2)
    slab(0,-9,1,29,1,4,INK)
    levels = (42,42,38,38,32,28,24,20,16)
    for floor,width in enumerate(levels):
        z = 6+floor*4.25
        slab(0,0,z,width+3,22,.58,WHITE,2.4)
        slab(0,0,z+.58,width,18,3.67,GLASS if floor%2 else INK,2.2)
        slab(0,0,z+3.46,width+.7,18.75,.79,ICE,2.25)
    slab(0,0,44.25,22,22,.95,WHITE,3)
    slab(0,1,45.2,12,10,2.2,STEEL,1)
    slab(0,1,47.4,.28,.28,13.25,ICE)
    # The game attaches its wind-driven fabric at the flagpole.
    part("Pagoda")
    for floor,width in enumerate(levels):
        z = 6+floor*4.25
        for i in range(-4,5):
            slab(i*(width-5)/8,-9.065,z+.58,.18,.16,2.88,ZINC)
        for side in (-1,1):
            for i in range(-2,3):
                x = side*(width/2+.065)
                y = i*3
                quad(ICE,(x,y-.1,z+.58),(x,y+.1,z+.58),(x,y+.1,z+3.46),(x,y-.1,z+3.46))
    for i in range(-4,5):
        slab(i*3.5,-9.65,0,.37,.35,6,WHITE)
    part("Mullions")


def terrace():
    # Deck fronts and stair gaps match the runtime's five seating blocks.
    for level in range(3):
        z = level*11
        y = level*17
        for row in range(9):
            front = y+row*1.6-.8-7
            top = z+row*.86+1
            quad(ICE,(-24,front,top),(24,front,top),(24,front+1.6,top),(-24,front+1.6,top))
            quad(STEEL,(-24,front,top-1),(24,front,top-1),(24,front,top),(-24,front,top))
            for block in range(5):
                x = (block-2)*9.4
                colour = (BLUE,RED,WHITE,BLUE,YELLOW,RED,ICE)[(row*5+block*2+level)%7]
                quad(colour,(x-4.2,front+.18,top+.13),(x+4.2,front+.18,top+.13),
                     (x+4.2,front+1.4,top+.13),(x-4.2,front+1.4,top+.13))
        slab(0,y,-2,47.8,15.7,z+2,STEEL)
        for side in (-24,24):
            quad(ZINC,(side,y-7.8,z-.1),(side,y+6.6,z-.1),
                 (side,y+6.6,z+8),(side,y-7.8,z+1))
        slab(0,y+7.5,z+7.86,48,2.4,1.1,WHITE)
        slab(0,y+7.5,z+8.96,48,2.5,1.45,GLASS)
        slab(0,y+7.5,z+10.41,48,2.62,.35,RED if level==0 else WHITE)
    part("Terrace")
    slab(0,46,-2,47.7,7,37.2,ICE)
    slab(0,45,32.9,48,10,2.4,GLASS)
    slab(0,45,35.3,48,11,.96,WHITE)
    part("Club")
    for x in range(-22,23,4):
        slab(x,39.9,32.9,.26,.23,2.4,WHITE)
        for level in range(3):
            slab(x,level*17+6.19,level*11+8.96,.14,.2,1.45,ZINC)
    for x in (-21,-12,0,12,21):
        slab(x,49.8,-1,.46,.74,36,STEEL)
    part("Balcony")


def cabinet():
    # Twin extinguishers, steel drawers, safety stripe and roof beacon.
    slab(0,0,-.55,2.55,1.34,.72,INK)
    slab(0,0,.17,2.35,1.15,1.35,STEEL,.13)
    slab(0,0,1.52,2.56,1.36,.18,YELLOW)
    for i in range(3):
        slab(-.33,-.59,.3+i*.37,1.38,.06,.33,ICE)
        slab(-.33,-.66,.48+i*.37,.47,.12,.07,INK)
    for x in (.6,.93):
        slab(x,-.64,.24,.29,.29,.97,RED,.07)
        slab(x,-.64,1.21,.17,.17,.14,INK)
    slab(-.89,0,1.7,.32,.32,.32,RED,.09)
    part("Cabinet")


bpy.ops.wm.read_factory_settings(use_empty=True)
material = bpy.data.materials.new("TrackLab speedway")
nodes = material.node_tree.nodes
vertex_colour = nodes.new("ShaderNodeVertexColor")
vertex_colour.layer_name = "Paint"
shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
material.node_tree.links.new(vertex_colour.outputs["Color"],shader.inputs["Base Color"])
pagoda()
terrace()
cabinet()
DEST.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.export_scene.gltf(filepath=str(DEST),export_format="GLB",
                          export_yup=True,export_animations=False,export_vertex_color="ACTIVE")
data = DEST.read_bytes()
length, = struct.unpack_from("<I",data,12)
doc = json.loads(data[20:20+length])
assert not doc.get("images") and len(doc["meshes"])==6
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert {"COLOR_0","TEXCOORD_0"} <= primitive["attributes"].keys()
    triangles = doc["accessors"][primitive["indices"]]["count"]//3
    assert triangles<=2048
    print(f"{mesh['name']} {triangles} triangles")

"""Original Snetterton buildings. Local -Y faces the lane or picnic lawn."""
from math import cos, sin, pi
from pathlib import Path
import json
import struct
import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets/Snetterton/Paddock.glb"
BRICK, PLINTH, EAVE, ZINC = "A35036", "55352B", "444849", "BBC58F"
IVORY, STEEL, INK, SLATE = "EFEDE1", "8A9796", "202933", "4F5962"
GLASS, SKY, RED, MAROON = "2E495B", "537087", "C51E28", "831C25"
WOOD, CEDAR, LEAF = "49352D", "765740", "839259"
vertices, colours = [], []


def panel(a, b, c, d, colour):
    vertices.extend((a, b, c, d))
    colours.append(colour)


def front(x, y, z, width, height, paint):
    left, right = x-width/2, x+width/2
    panel((left,y,z), (right,y,z), (right,y,z+height), (left,y,z+height), paint)


def bar(a, b, width, depth, colour):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    ref = Vector((1,0,0) if abs(axis.x)<.98 else (0,1,0))
    u = (ref-axis*ref.dot(axis)).normalized()
    v = axis.cross(u)*depth*.5
    u *= width*.5
    outline = (-u-v, u-v, u+v, -u+v)
    for i, t in enumerate(outline):
        s = outline[i-1]
        panel(a+s, a+t, b+t, b+s, colour)
    panel(*(a+t for t in reversed(outline)), colour)
    panel(*(b+t for t in outline), colour)


def box(x, y, z, width, depth, height, paint):
    bar((x,y,z), (x,y,z+height), width, depth, paint)


def part(name):
    # Unique panel and corner indices survive GLB triangulation and Godot
    # vertex reordering. Keep the codes exact in half precision UV streams.
    assert 0 < len(colours) <= 1024, (name,len(colours))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], [tuple(range(i,i+4)) for i in range(0,len(vertices),4)])
    assert not mesh.validate(), name
    labels = mesh.uv_layers.new(name="Panel")
    tint = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for i, loop in enumerate(face.loop_indices):
            labels.data[loop].uv = (face.index/1024,1-i/4)
            tint.data[loop].color_srgb = rgba
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    vertices.clear()
    colours.clear()


def restaurant():
    box(0,0,-1.7,26,12,4.9,BRICK)
    box(0,0,-1.8,26.06,12.06,2.02,PLINTH)
    box(0,0,3.2,26.55,12.46,.46,EAVE)
    # A shallow barrel with a sharply rolled eave along both facades.
    profile = [(-6.31,3.59),(-6.3,3.83),(-6.23,4.11),(-6.11,4.36),
               (-5.93,4.56),(-5.71,4.72),(-5.39,4.82),(-3.2,5.04),(0,5.14)]
    profile += [(-y,z) for y,z in reversed(profile[:-1])]
    for i, ((a,b),(c,d)) in enumerate(zip(profile,profile[1:])):
        panel((-13.36,a,b),(13.36,a,b),(13.36,c,d),(-13.36,c,d),
              LEAF if i in (0,1,14,15) else ZINC)
        for end in (-13.33,13.33):
            panel((end,a,3.5),(end,c,3.5),(end,c,d),(end,a,b),LEAF)
    for x in (-7.55,-3.9,0,3.9,7.55,11.44):
        tall = x in (-7.55,0,7.55)
        z = -.16 if tall else .91
        width = 2.2 if tall else 2.6
        box(x,-6.047,z,width,.14,2.79-z,IVORY)
        for side in (-1,1):
            front(x+side*width*.235,-6.125,max(.81,z+.1),width*.404,
                  2.63-max(.81,z+.1),GLASS)
            if tall:
                front(x+side*width*.235,-6.126,.21,width*.404,.52,SLATE)
    box(0,-6.17,2.82,5.4,.31,.73,MAROON)
    front(0,-6.34,2.86,5.32,.64,RED)
    for x in (-6.25,4.4):
        box(x,-1,4.95,.76,.76,.45,STEEL)
        box(x,-1,5.4,1,1,.09,IVORY)
    part("Tyrrells")

    for i in range(-39,40):
        x = i/3
        for (a,b),(c,d) in zip(profile,profile[1:]):
            if a>=0:
                break
            panel((x-.033,a-.039,b+.034),(x+.033,a-.039,b+.034),
                  (x+.033,c-.039,d+.034),(x-.033,c-.039,d+.034),IVORY)
    for x in (-9.1,-1.9,2.1,10.03):
        box(x,-6.05,-.2,.11,.14,3.48,EAVE)
    for x in (-5.83,5.72):
        front(x,-6.08,.44,1.1,2.32,IVORY)
        front(x,-6.095,.51,1.02,2.2,GLASS)
        front(x,-6.12,2.44,1.02,.16,RED)
    for x in (-11.81,-2.16,8.98):
        box(x,-6.55,-.4,.48,.48,1.26,RED)
        box(x,-6.55,.86,.51,.51,.16,INK)
    part("Ribs")

    for x in (-10.9,-6.8,-3.4,3.2,7.4,11.1):
        y = -8.7 if abs(x)>5 else -9.48
        box(x,y,.75,2.12,.84,.105,WOOD)
        for side in (-1,1):
            box(x,y+.73*side,.42,2.12,.32,.1,CEDAR)
            box(x+.71*side,y,.32,.1,1.68,.1,WOOD)
            for s in (-1,1):
                bar((x+.71*side,y+.79*s,-.41),(x+.71*side,y+.19*s,.77),.115,.115,WOOD)
    for side in (-1,1):
        box(side*7.52,-12.3,.67,12.76,.14,.12,WOOD)
        for i in range(5):
            box(side*(1.17+i*3.17),-12.3,-.48,.13,.13,1.33,WOOD)
    part("Garden")


def race_control():
    # Projecting glazed observation room, wraparound red fascia and radio deck.
    box(0,0,-1.2,10.35,14.4,5.03,BRICK)
    box(0,0,3.67,10.58,14.67,.43,IVORY)
    box(0,0,4.1,10.37,14.42,3.37,RED)
    box(0,-2.9,7.42,11.72,12.1,.5,MAROON)
    box(0,-2.9,7.92,11.78,12.17,.45,IVORY)
    box(0,-2.9,8.37,11.38,11.85,2.42,GLASS)
    box(0,-2.9,10.79,11.92,12.27,.23,IVORY)
    box(0,-2.9,11.02,11.88,12.21,1.51,RED)
    box(0,-2.9,12.53,11.94,12.26,.17,SLATE)
    box(0,4.83,7.46,7,5.14,3.47,RED)
    box(0,4.83,10.91,7.4,5.49,.18,IVORY)
    for i in range(-2,3):
        box(i*1.93,-7.21,1.19,1.57,.14,1.52,IVORY)
        front(i*1.93,-7.298,1.31,1.36,1.31,GLASS)
        box(i*1.93,-7.21,4.65,1.54,.12,2.04,IVORY)
        front(i*1.93,-7.288,4.75,1.35,1.84,SKY)
        box(i*1.93,7.22,-.4,1.46,.16,3.17,IVORY)
        box(i*1.93,7.3,.18,1.27,.08,2.49,GLASS)
    part("Control")
    for s in (-1,1):
        for i in range(-4,5):
            box(i*1.413,-2.9+s*5.96,8.31,.1,.12,2.53,IVORY)
        for i in range(-4,5):
            box(s*5.72,-2.9+i*1.48,8.31,.12,.1,2.53,IVORY)
        for i in range(-2,3):
            box(s*5.21,i*2.7,4.66,.16,2.07,1.98,IVORY)
            box(s*5.31,i*2.7,4.79,.11,1.87,1.74,GLASS)
        box(s*4.82,-7.23,4.13,.14,.26,3.3,IVORY)
        bar((s*4.87,-7.23,6.17),(s*4.87,-8.84,7.46),.13,.17,STEEL)
        box(s*3.93,-2.11,12.64,.12,.12,3.23,SLATE)
        for z in (14.33,14.98,15.63):
            box(s*3.93,-2.11,z,.91,.09,.07,SLATE)
    box(0,-8.91,9.97,11.42,.09,.094,IVORY)
    box(0,-2.91,12.71,3.65,2.8,.72,STEEL)
    part("Radio")


def garage():
    # One repeating double bay. Open centre bay and service equipment are
    # provided by the simulation. Separate shutters for all other modules.
    box(0,7.87,-.92,12,.43,5.24,SLATE)
    for s in (-1,1):
        box(s*5.68,0,-.96,.6,16.56,5.28,STEEL)
    box(0,0,3.8,12,16.91,.54,SLATE)
    box(0,-1.2,4.34,12,16.86,.34,IVORY)
    box(0,.37,4.68,12,9.2,2.73,GLASS)
    box(0,-.1,7.41,12,10.64,.25,IVORY)
    box(0,-8.4,4.68,12,.15,.41,STEEL)
    box(0,-8.45,5.89,12,.12,.12,SLATE)
    for i in range(-2,3):
        box(i*2.95,-8.44,5.08,.09,.1,.82,SLATE)
    part("Gallery")
    box(0,-8.12,-.75,10.78,.17,4.55,SLATE)
    box(0,-8.24,-.75,.34,.19,4.56,STEEL)
    for s in (-1,1):
        front(s*2.79,-8.24,1.77,4.92,.59,GLASS)
    part("Doors")
    for i in range(-3,4):
        box(i*1.95,-4.27,4.66,.098,.14,2.81,IVORY)
        box(i*1.95,-8.42,4.75,.08,.08,1.2,SLATE)
    for z in (5.31,5.58):
        box(0,-8.41,z,12,.07,.07,STEEL)
    for s in (-1,1):
        bar((s*5.46,-8.4,4.72),(s*5.46,-5.24,7.51),.144,.148,STEEL)
        box(s*5.47,-5.22,4.68,.14,.16,2.77,SLATE)
    part("Rails")


bpy.ops.wm.read_factory_settings(use_empty=True)
material = bpy.data.materials.new("Snetterton paddock")
nodes = material.node_tree.nodes
vertex_colour = nodes.new("ShaderNodeVertexColor")
vertex_colour.layer_name = "Paint"
shader = nodes.get("Principled BSDF")
material.node_tree.links.new(vertex_colour.outputs["Color"], shader.inputs["Base Color"])
restaurant()
race_control()
garage()
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Paddock.blend"), compress=True)
DEST.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.export_scene.gltf(filepath=str(DEST), export_format="GLB",
                          export_yup=True, export_animations=False, export_vertex_color="ACTIVE")
data = DEST.read_bytes()
length, = struct.unpack_from("<I",data,12)
doc = json.loads(data[20:20+length])
assert not doc.get("images") and len(doc["meshes"])==8
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert "COLOR_0" in primitive["attributes"] and "TEXCOORD_0" in primitive["attributes"]
    triangles = doc["accessors"][primitive["indices"]]["count"]//3
    assert triangles<=2048
    print(f"{mesh['name']} {triangles} triangles")

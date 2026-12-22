"""TrackLab service bays and shearable board shells. Metres, -Y faces the road."""
from pathlib import Path
import json
import struct
import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets/TrackEdge/References.glb"
POST, STEEL, INK, SLATE = "EFEDE1", "9FAFBB", "1E272E", "4F5962"
AMBER, TOMATO, TEAL = "FFB622", "F04318", "039CA2"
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
    assert 0 < len(colours) <= 1024, (name,len(colours))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], [tuple(range(i,i+4)) for i in range(0,len(vertices),4)])
    assert not mesh.validate(), name
    tint = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for loop in face.loop_indices:
            tint.data[loop].color_srgb = rgba
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    vertices.clear()
    colours.clear()


def board(name, width, foot):
    # The two pieces meet at full height, inset the top and lower seams.
    # Ink remains on the two outer faces of each individual shell.
    w, d = width/2, .085
    points = ((-d,-.656),(-.048,-.73),(.048,-.73),(d,-.656),
              (d,.656),(.048,.73),(-.048,.73),(-d,.656))
    for j, (y,z) in enumerate(points):
        v,h = points[j-1]
        panel((-w,v,h), (w,v,h), (w,y,z), (-w,y,z), INK)
    for x in (-w,w):
        panel((x,-d,-.656),(x,d,-.656),(x,d,.656),(x,-d,.656),INK)
        for k in (-1,1):
            panel((x,-d,k*.656),(x,d,k*.656),(x,.048,k*.73),(x,-.048,k*.73),INK)
    box(foot,0,-1.39,.12,.13,.69,POST)
    box(foot,0,-1.39,.21,.17,.18,INK)
    box(foot,0,-.84,.26,.15,.13,SLATE)
    part(name)


def service(name, paint):
    # Removable rail modules terminate at each jamb of the closed access.
    for side in (-1,1):
        x=side*1.52
        box(x,-.57,-.8,.26,.3,4.58,SLATE)
        box(x,-.57,2.24,.281,.314,1.56,paint)
        bar((x,-.57,3.72),(x,-.89,4.32),.15,.16,SLATE)
        box(side*2.52,-.72,-.63,1.68,.64,1.8,INK)
        for z in (.14,.53,.92):
            box(side*2.52,-1,z,1.57,.14,.18,STEEL)
        box(side*1.83,-.78,.07,.37,.73,1.07,paint)
        for z in (.31,.74):
            box(side*1.83,-.78,z,.392,.77,.17,POST)
        # Pad eyes fasten each gate to the jamb.
        for z in (.75,2.42):
            box(side*1.33,-.72,z,.27,.12,.19,INK)
        box(side*.69,-.54,-.34,1.36,.18,1.71,paint)
        box(side*.69,-.54,1.36,1.36,.18,.21,POST)
        box(side*.08,-.54,1.47,.12,.17,1.25,SLATE)
        box(side*.69,-.54,2.69,1.36,.18,.13,STEEL)
        bar((side*1.32,-.54,1.53),(side*.09,-.54,2.69),.081,.1,STEEL)
    # Marshal observation shelter. Roof overhang, open front and dark interior.
    box(2.56,.34,-.81,1.83,1.50,3.13,SLATE)
    box(2.56,.34,2.25,1.9,1.54,.21,paint)
    box(2.56,.34,2.46,1.9,1.54,.14,POST)
    box(2.56,1.01,2.56,1.84,.1,1.25,INK)
    for x in (1.71,3.42):
        box(x,-.31,2.57,.113,.11,1.22,POST)
    box(2.56,.25,3.73,2.14,2.01,.17,paint)
    box(2.56,.25,3.90,2.17,2.04,.086,SLATE)
    part(name)


def details():
    for side in (-1,1):
        for x in (.46,.84,1.17):
            box(side*x,-.5,1.53,.042,.08,1.17,STEEL)
        box(side*.66,-.648,1.01,1.21,.06,.24,SLATE)
    box(0,-.58,3.57,2.81,.071,.071,STEEL)
    box(0,-.88,4.25,3.17,.071,.071,STEEL)
    # Ladder, rescue kit, signal lamp and whip aerial.
    for x in (2.24,2.84):
        box(x,-.53,.32,.052,.053,2.28,STEEL)
    for step in range(7):
        box(2.54,-.53,.55+step*.31,.61,.062,.047,STEEL)
    box(2.12,.33,2.59,.48,.54,.42,TOMATO)
    box(2.12,.33,2.96,.21,.36,.15,INK)
    box(2.16,-.19,3.97,.23,.23,.13,INK)
    box(2.16,-.19,4.1,.19,.19,.18,AMBER)
    box(3.41,.84,3.97,.052,.052,1.12,SLATE)
    part("Hardware")


bpy.ops.wm.read_factory_settings(use_empty=True)
material = bpy.data.materials.new("Trackside equipment")
nodes = material.node_tree.nodes
vertex_colour = nodes.new("ShaderNodeVertexColor")
vertex_colour.layer_name = "Paint"
shader = nodes.get("Principled BSDF")
material.node_tree.links.new(vertex_colour.outputs["Color"], shader.inputs["Base Color"])
board("Equal",1.36,0)
board("Narrow",.96,0)
board("Wide",1.76,.4)
service("Ardennes",AMBER)
service("Quay",TEAL)
details()
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"References.blend"), compress=True)
DEST.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.export_scene.gltf(filepath=str(DEST), export_format="GLB",
                          export_yup=True, export_animations=False, export_vertex_color="ACTIVE")
data = DEST.read_bytes()
length, = struct.unpack_from("<I",data,12)
doc = json.loads(data[20:20+length])
assert not doc.get("images") and len(doc["meshes"])==6
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert "COLOR_0" in primitive["attributes"]
    triangles = doc["accessors"][primitive["indices"]]["count"]//3
    assert triangles<=2048
    print(f"{mesh['name']} {triangles} triangles")

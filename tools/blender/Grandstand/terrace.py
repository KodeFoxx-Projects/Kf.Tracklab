"""TrackLab terraces and audience modules. Metres, facing the track along -Y."""
from math import cos, sin, tau
import json
from pathlib import Path
import struct
import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets/Grandstand/Terrace.glb"
STEEL, LIGHT, DARK = "47535F", "E7E4D9", "202933"
SHIRTS = ["C73134", "E9E8D9", "225D93", "DF9943", "325665", "26958C"]
SKIN = ["D69570", "BE7959", "EAB18E", "85523A", "633C2A"]
HAIR = ["251E1A", "3E3025", "BD8659", "A8A086"]
vertices, faces, colours = [], [], []


def bar(a, b, diameter, colour, depth=None, sides=4):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    horizontal = Vector((1,0,0) if abs(axis.x)<.98 else (0,1,0))
    u = (horizontal-axis*horizontal.dot(axis)).normalized()
    v = axis.cross(u)
    rings = []
    for centre in (a, b):
        rings.append(list(range(len(vertices), len(vertices)+sides)))
        for j in range(sides):
            angle = (j+.5)*tau/sides
            vertices.append(centre + (u * (diameter*cos(angle)) +
                            v * ((depth or diameter)*sin(angle))) / (2*cos(tau/(2*sides))))
    for j in range(sides):
        faces.append((rings[0][j-1], rings[0][j], rings[1][j], rings[1][j-1]))
    faces.extend((rings[0][::-1], rings[1]))
    colours.extend([colour]*(sides+2))


def box(x, y, z, width, depth, height, paint):
    bar((x,y,z), (x,y,z+height), width, paint, depth)


def part(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), name
    # Export positions, normals and one colour layer only. All the building
    # modules and all four people in each group share one surface per mesh.
    paint = mesh.color_attributes.new(name="Kit", type='BYTE_COLOR', domain='CORNER')
    paint_uv = mesh.uv_layers.new(name="Paint")
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for i in face.loop_indices:
            paint.data[i].color_srgb = rgba
            # Keep an explicit shader palette beside the preview paint. One
            # channel holds red/green, the other blue and a shirt selector.
            rgb = bytes.fromhex(colour)
            marker = int(name.startswith("Group") and colour in SHIRTS)
            paint_uv.data[i].uv = ((rgb[0]//4*16+rgb[1]//16)/1024,1-(rgb[2]+marker*256)/512)
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    vertices.clear()
    faces.clear()
    colours.clear()


def terrace():
    # A two-bay, eight-row grandstand. The primary stands use their own
    # footings and roof families, with the same four-seat units in front.
    for j in range(8):
        y = -5.6+j*1.6
        top = 1.0+.86*j
        box(0,y,-.4,19.92,1.6,top+.4,"ACB2AD")
        box(0,y-.76,top-.13,19.9,.08,.13,"718083")
    box(0,-6.7,-.3,19.95,.22,1.8,"34554B")
    box(0,-6.7,1.5,19.96,.28,.09,LIGHT)
    for x in (-9.8, 9.8):
        bar((x,-6.2,2),(x,6.1,8.65),.075,LIGHT)
        for j in range(8):
            box(x,-5.6+j*1.6,1+j*.86,.06,.06,1.17,LIGHT)
    box(0,6.35,6.98,19.95,.13,1.4,STEEL)
    part("Terrace")
    for x in (-9.65,0,9.65):
        box(x,6,6,.22,.24,6.7,STEEL)
        bar((x,6,12.53),(x,-7.2,11.38),.25,STEEL)
        bar((x,6,10.05),(x,.3,12.05),.16,STEEL)
    for j in range(10):
        x = j*2-9
        bar((x,-7.2,11.6),(x,6.8,12.8),1.99,LIGHT if j%2==0 else "D7DBD9",.22)
    box(0,-7.15,10.92,20,.26,.81,STEEL)
    box(0,-7.15,11.5,20,.28,.23,LIGHT)
    part("Canopy")
    for j in range(4):
        box(j*.75-1.125,.05,.33,.62,.48,.105,"494F58")
        box(j*.75-1.125,.27,.39,.61,.09,.38,"586782")
    box(0,.08,.15,2.88,.18,.19,DARK)
    for x in (-1.04,1.04):
        box(x,.08,0,.1,.2,.17,STEEL)
    part("Bench")
    # Four intermediate steps cover one 860 mm rise without blocking
    # either adjoining seating bay. Local origin is the lower nosing.
    for k in range(4):
        box(0,-.6+k*.4,0,.86,.4,(k+1)*.215,"D6CFB9")
        box(0,-.79+k*.4,.195+k*.215,.86,.04,.031,"ECA841")
    bar((0,-.8,.93),(0,.8,1.79),.042,LIGHT)
    box(0,-.7,.15,.054,.054,.84,STEEL)
    part("Stair")


def fan(i, group):
    x = (i-1.5)*.75
    standing = group==2 and i!=2
    lean = [-.07,.04,-.015,.057][(group+i)%4]
    rise = [.06,0,-.06,.02][(i+group*2)%4]
    skin = SKIN[(i*3+group)%len(SKIN)]
    hair = HAIR[(i+2*group)%4]
    colour = SHIRTS[(i*2+group)%len(SHIRTS)]
    hip = .91 if standing else .50
    y = -.38 if standing else -.04
    neck = hip+.52+rise
    bar((x,y,hip-.06),(x+lean,y-.08,neck),.39,colour,.25,6)
    bar((x+lean,y-.08,neck-.035),(x+lean,y-.13,neck+.24),.2,skin,.225,7)
    bar((x+lean,y-.13,neck+.18),(x+lean,y-.12,neck+.26),.216,hair,.236,7)
    if i%2==0:
        box(x+lean,y-.23,neck+.195,.245,.224,.036,colour)
    for side in (-1,1):
        knee = (x+.13*side, y-(.03 if standing else .39),.46)
        foot = (x+.12*side, y-(.07 if standing else .43),.10)
        bar((x+.094*side,y,hip),knee,.154,DARK,.163)
        bar(knee,foot,.12,STEEL,.13)
        box(foot[0],foot[1]-.052,0,.133,.236,.11,LIGHT)
        shoulder = (x+lean+side*.19,y-.074,neck-.093)
        cheering = (i+group)%4==2 and side==1 or (group==2 and i==1)
        if cheering:
            elbow = (x+side*.28,y-.20,neck+.08)
            hand = (x+side*.23,y-.21,neck+.394)
        else:
            elbow = (x+side*.236,y-.17,neck-.36)
            hand = (x+side*.123,y-.38,neck-(.49 if standing else .36))
        bar(shoulder,elbow,.116,colour,.13)
        bar(elbow,hand,.087,skin,.089)


bpy.ops.wm.read_factory_settings(use_empty=True)
material = bpy.data.materials.new("TrackLab terrace")
nodes = material.node_tree.nodes
vertex_colour = nodes.new("ShaderNodeVertexColor")
vertex_colour.layer_name = "Kit"
shader = nodes.get("Principled BSDF")
material.node_tree.links.new(vertex_colour.outputs["Color"], shader.inputs["Base Color"])
terrace()
for group in range(3):
    for seat in range(4):
        fan(seat,group)
    part("Group"+str(group))
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Terrace.blend"), compress=True)
DEST.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.export_scene.gltf(filepath=str(DEST), export_format="GLB",
                          export_yup=True, export_animations=False, export_vertex_color="ACTIVE")
data = DEST.read_bytes()
length, = struct.unpack_from("<I",data,12)
doc = json.loads(data[20:20+length])
assert not doc.get("images") and len(doc["meshes"])==7
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert "COLOR_0" in primitive["attributes"] and "TEXCOORD_0" in primitive["attributes"]
    triangles = doc["accessors"][primitive["indices"]]["count"]//3
    assert triangles<1150
    print(f"{mesh['name']} {triangles} triangles")

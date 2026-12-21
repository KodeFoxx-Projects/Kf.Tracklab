"""Rebuild TrackLab's original river crane from primitives in Blender, in metres."""
import bpy
import json
import struct
from math import sin, cos, tau
from mathutils import Vector
from pathlib import Path

HERE = Path(__file__).resolve().parent
GLB = HERE.parents[2] / "Assets" / "Antwerp" / "Rijnkaai.glb"
STEEL, PAINT, RUST, IVORY = "334C50", "56786D", "A05132", "D6CDB8"
BRASS, GLASS, CABLE = "DB9D3A", "1D3645", "232A30"
vertices, faces, colours = [], [], []


def bar(a, b, diameter, colour=STEEL, count=4, depth=None):
    """Beam or cable with a local cross-section perpendicular to its axis."""
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    u = axis.cross(Vector((0,1,0) if abs(axis.y)<.98 else (1,0,0))).normalized()
    v = axis.cross(u)
    rings = []
    for centre in (a,b):
        rings.append(list(range(len(vertices),len(vertices)+count)))
        for j in range(count):
            angle = (j+.5)*tau/count
            vertices.append(centre + (u * (diameter*cos(angle)) +
                                     v * ((depth or diameter)*sin(angle))) / (2*cos(tau/(2*count))))
    p, q = rings
    faces.extend((p[::-1],q))
    colours.extend((colour,colour))
    for j in range(count):
        k=(j+1)%count
        faces.append([p[j],p[k],q[k],q[j]])
        colours.append(colour)


def build():
    if not bpy.app.background:
        raise RuntimeError("Run as a background build using --factory-startup")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for x in (-1,1):
        for y in (-1,1):
            foot=(x*5.2,y*4.8,1.4)
            bar((x*5.2,y*4.8,.12),foot,1.9,STEEL)
            bar(foot,(x*2.35,y*2.2,11),1,PAINT)
            bar((x*5.2,y*4.8,2.1),(x*2.35,-y*2.2,10.8),.28,RUST)
            bar((x*5.2,y*4.8,1.95),(-x*2.35,y*2.2,10.8),.26,STEEL)
            bar((x*4.23,y*4.8,.61),(x*6.14,y*4.8,.61),1.22,CABLE,10)
        bar((x*4.5,-4.25,4),(x*4.5,4.25,4),.6,PAINT)
        bar((-4.5,x*4.25,4),(4.5,x*4.25,4),.6,PAINT)
    bar((0,0,10),(0,0,11.4),9,STEEL,12)
    bar((0,0,11.4),(0,0,12.3),7.4,RUST,12)
    bar((0,0,12.3),(0,0,13),10,PAINT,depth=12)
    bar((1.2,0,13),(1.2,0,17),7.2,IVORY,depth=8.5)
    bar((1.2,0,14.2),(1.2,0,16.3),7.3,GLASS,depth=8.6)
    bar((1.2,0,17),(1.2,0,17.4),7.75,RUST,depth=9)
    for y in [-3.6,3.6]:
        for x in range(-3,6,2):
            bar((x,y,13),(x,y,17),.16,PAINT)
        bar((-4.8,y,13),(-4.8,y,14.6),.2,BRASS)
        bar((-4.8,y,14.6),(5.5,y,14.6),.14,BRASS)
    # Hinged raised jib with longitudinal chords and alternating web members.
    for sign in (-1,1):
        a,b=Vector((-3,sign*1.6,16)), Vector((-28,sign*.67,34))
        top=Vector((2.2,sign*2,27))
        bar(a,top,.49,PAINT)
        bar(top,(6,sign*2,14),.54,PAINT)
        bar(top,b,.11,CABLE)
        bar(top,(-12,sign,24.5),.09,CABLE)
        bar(top,(8,sign*1.3,18),.35,RUST)
        offset=Vector((1.25,0,1.7))
        bar(a,b,.42,STEEL)
        bar(a+offset,b+offset,.39,PAINT)
        for k in range(13):
            p=a.lerp(b,k/13)
            q=a.lerp(b,(k+1)/13)
            bar(p+(offset if k%2 else Vector()),q+(Vector() if k%2 else offset),.25,PAINT)
            if sign>0 and k%2==0:
                bar(p,(p.x,-p.y,p.z),.22,STEEL)
        bar(b,b+offset,.37,RUST)
        bar(b,(-28,0,9),.088,CABLE)
    bar((-28,-1.2,34),(-28,1.2,34),2.3,RUST,10)
    bar((-28,0,9),(-28,0,7.3),1.2,BRASS,8)
    bar((-28,0,7.3),(-28,0,6.1),.29,STEEL)
    bar((-28,0,6.1),(-27.3,0,6.8),.29,STEEL)
    bar((8,0,17),(8,0,20.5),5.4,RUST,depth=3)
    bar((2,-2.5,27),(2,2.5,27),.7,STEEL)
    for k in range(17):
        bar((3.45,-4,4+k*.43),(4.56,-4,4+k*.43),.12,BRASS)
    for x in [3.45,4.56]:
        bar((x,-4,3.5),(x,-4,12.5),.13,BRASS)
    mesh = bpy.data.meshes.new("Rijnkaai")
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), "Geometry needed repair"
    paint = mesh.color_attributes.new(name="Enamel", type='BYTE_COLOR', domain='CORNER')
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel / 255 for channel in bytes.fromhex(colour)) + (1,)
        for i in face.loop_indices:
            paint.data[i].color_srgb = rgba
    material = bpy.data.materials.new("Quayside enamel")
    material.use_backface_culling = True
    nodes = material.node_tree.nodes
    livery = nodes.new("ShaderNodeVertexColor")
    livery.layer_name = paint.name
    livery.location = (-530,280)
    shader = nodes.get("Principled BSDF")
    shader.inputs['Roughness'].default_value = .66
    material.node_tree.links.new(livery.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)
    obj = bpy.data.objects.new("Rijnkaai", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Rijnkaai.blend"), compress=True)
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
    print(f"Rijnkaai exported, {count} triangles, {len(data)} bytes")


if __name__ == "__main__":
    build()

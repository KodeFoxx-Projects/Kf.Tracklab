"""Rebuild TrackLab's Endurance Tower in metres. Blender 5, no add-ons."""
import json
import struct
from math import cos, sin, tau
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
GLB = HERE.parents[2] / "Assets" / "Spa" / "Endurance.glb"
RED, DARK_RED, STONE, GRAPHITE = "D53835", "9C262B", "BABDBB", "263740"
ALUMINIUM, SLATE, WHITE = "BACED3", "354551", "E4EBE9"
GLASS = ["36566C", "41657B", "537991", "334F65", "46627C", "3D5872"]
vertices, faces, colours = [], [], []


def prism(points, bottom, top, colour):
    """Extrude a counter-clockwise footprint with a single painted finish."""
    i, n = len(vertices), len(points)
    for z in [bottom, top]:
        vertices.extend((p.x, p.y, z) for p in points)
    faces.append(tuple(reversed(range(i, i + n))))
    faces.append(tuple(range(i + n, i + 2 * n)))
    for j in range(n):
        a, b = i + j, i + (j + 1) % n
        faces.append((a, b, b + n, a + n))
    colours.extend([colour] * (n + 2))


def beam(mid, axis, length, width, base, top, paint):
    along = axis * (length / 2)
    across = Vector((-axis.y, axis.x)) * (width / 2)
    prism([mid-along-across, mid+along-across, mid+along+across, mid-along+across],
          base, top, paint)


def ring(radius, sides=6, centre=Vector((0, 0))):
    return [centre + Vector((cos(i*tau/sides), sin(i*tau/sides))) * radius
            for i in range(sides)]


def tower():
    # Solid head and foot slabs share the vertical red steel frame.
    prism(ring(7.5), 0, 3.78, STONE)
    prism(ring(7.85), .1, .52, GRAPHITE)
    prism(ring(8.42), 3.52, 3.9, RED)
    corners = ring(7.58)
    for floor in range(5):
        z = 3.9 + floor*3.4
        prism(ring(8.02), z, z+.26, GRAPHITE)
        prism(ring(8.16), z+.26, z+.58, WHITE)
        prism(ring(7.72), z+.58, z+.78, RED)
        for i, a in enumerate(corners):
            b = corners[(i+1) % 6]
            axis = (b-a).normalized()
            mid = (a+b)/2
            outside = mid.normalized()
            beam(mid, axis, 7.59, .08, z+.78, z+3.4, GLASS[(i+floor//3) % 6])
            # Recessed upper glass with a projecting band above each floor.
            beam(mid+outside*.055, axis, 7.58, .08, z+2.92, z+3.35, SLATE)
            for bay in range(-1, 2):
                beam(mid+outside*.085+axis*(bay*1.89), axis, .108, .17,
                     z+.78, z+3.39, ALUMINIUM)
            if floor in (1, 4):
                beam(mid+outside*.46, axis, 8.04, .09, z+1.33, z+1.42, WHITE)
    for a in corners:
        beam(a, a.normalized(), .93, .48, .1, 21.6, RED)
        beam(a*1.062, a.normalized(), .12, .23, .6, 21.5, DARK_RED)
    for i, a in enumerate(corners):
        b = corners[(i+1) % 6]
        mid, axis = (a+b)/2, (b-a).normalized()
        face = mid.normalized()
        beam(mid, axis, 6.7, .18, .52, 3.16, SLATE)
        for side in (-1, 1):
            beam(mid+axis*side*1.36+face*.12, axis, 2.45, .16, .6, 2.81, GLASS[i])
        beam(mid+face*.2, axis, 4.9, .88, 2.82, 3.08, RED)
        # A Belgian tricolour inset replaces advertising on the parapet.
        for stripe, colour in enumerate(("1A2026", "F5BE35", "CC292B")):
            beam(mid*1.127+axis*(stripe-1)*1.24, axis, 1.24, .12, 21.05, 21.64, colour)
    prism(ring(8.43), 20.9, 21.76, GRAPHITE)
    prism(ring(8.77), 21.76, 22.09, RED)
    prism(ring(8.39), 22.09, 22.26, ALUMINIUM)
    prism(ring(3.92), 22.26, 23.27, SLATE)
    prism(ring(4.09), 23.27, 23.43, WHITE)
    for x, height in [(-1.3, 26.4), (.95, 25.2)]:
        p = Vector((x, .16))
        prism(ring(.095, centre=p), 23.43, height, GRAPHITE)
        prism(ring(.15, centre=p), height, height+.23, RED)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tower()
    mesh = bpy.data.meshes.new("Endurance")
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), "Geometry needed repair"
    paint = mesh.color_attributes.new(name="Finish", type="BYTE_COLOR", domain="CORNER")
    for face, colour in zip(mesh.polygons, colours, strict=True):
        rgba = tuple(channel/255 for channel in bytes.fromhex(colour)) + (1,)
        for index in face.loop_indices:
            paint.data[index].color_srgb = rgba
    material = bpy.data.materials.new("Tower finish")
    material.use_backface_culling = True
    nodes = material.node_tree.nodes
    finish = nodes.new("ShaderNodeVertexColor")
    finish.layer_name = paint.name
    finish.location = (-500, 300)
    shader = nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = .54
    material.node_tree.links.new(finish.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(material)
    obj = bpy.data.objects.new("Endurance", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Endurance.blend"), compress=True)
    GLB.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(GLB), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False, export_vertex_color="ACTIVE")
    data = GLB.read_bytes()
    (length,) = struct.unpack_from("<I", data, 12)
    doc = json.loads(data[20:20+length])
    [model] = doc["meshes"]
    [part] = model["primitives"]
    assert "COLOR_0" in part["attributes"] and not doc.get("images")
    triangles = doc["accessors"][part["indices"]]["count"] // 3
    assert triangles < 4000
    print(f"Endurance exported, {triangles} triangles, {len(data)} bytes")


if __name__ == "__main__":
    build()

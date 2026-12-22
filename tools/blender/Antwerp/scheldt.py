"""Rebuild TrackLab's original river hull, bow +Y, in metres."""
import bpy
import json
import struct
from pathlib import Path

HERE = Path(__file__).resolve().parent
GLB = HERE.parents[2] / "Assets" / "Antwerp" / "Scheldt.glb"

# Half breadth at the deck edge on a reference 100 × 16 m ship.
# The transom is almost square to leave space for the aft wheelhouse.
STATIONS = [
    (-50, 5.84), (-49.87, 6.46), (-49.42, 7.19), (-48.6, 7.61),
    (-47.25, 7.91), (-45, 8), (26, 8), (31, 7.97), (35, 7.81),
    (38, 7.53), (41, 6.98), (44, 5.92), (46, 4.7), (47.5, 3.46),
    (48.6, 2.28), (49.41, 1.24), (49.86, .51), (50, .16),
]
# Waterline, hull enamel, ivory cove, gunwale and teak deck.
PALETTE = ("9D422C", "2E4759", "EAD8B8", "202C34", "AA8D6F")


def build():
    if not bpy.app.background:
        raise RuntimeError("Run as a background build using --factory-startup")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    vertices, faces, paints = [], [], []

    def face(p, q, r, s, paint):
        faces.append((p, q, r, s))
        paints.append(paint)

    # A raked stem, a narrow waterline, and a rising sheer towards the bow.
    # Join straight runs with densely spaced stations only where the hull turns.
    sides = []
    for side in (-1, 1):
        rows = []
        for y, half in STATIONS:
            bow = max(0, (y - 36) / 14) ** 2
            stern = max(0, (-y - 45) / 5) ** 2
            rise = .69 * bow
            shift = 2.95 * bow - 1.35 * stern
            row = []
            for height, inset, rake in [
                (-.56, .87, 1), (.21, .947, .71), (2.03 + rise, .995, .08),
                (2.29 + rise, 1, .018), (2.45 + rise, 1, 0)
            ]:
                row.append(len(vertices))
                vertices.append((side * half * inset, y - rake * shift, height))
            if rows:
                a = rows[-1]
                for h in range(4):
                    quad = (a[h], row[h], row[h+1], a[h+1])
                    face(*(quad if side == 1 else quad[::-1]), h)
            rows.append(row)
        sides.append(rows)
    port, starboard = sides
    for i in range(len(STATIONS)-1):
        face(port[i][-1], starboard[i][-1], starboard[i+1][-1], port[i+1][-1], 4)
        face(port[i+1][0], starboard[i+1][0], starboard[i][0], port[i][0], 3)
    for h in range(4):
        face(port[0][h], starboard[0][h], starboard[0][h+1], port[0][h+1], h)
        face(starboard[-1][h], port[-1][h], port[-1][h+1], starboard[-1][h+1], h)

    mesh = bpy.data.meshes.new("Scheldt")
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), "Geometry needed repair"
    assert all(p.area > .0001 for p in mesh.polygons)
    uv = mesh.uv_layers.new(name="Hull paint")
    colour = mesh.color_attributes.new(name="Enamel", type="BYTE_COLOR", domain="CORNER")
    for polygon, paint in zip(mesh.polygons, paints, strict=True):
        rgba = tuple(channel / 255 for channel in bytes.fromhex(PALETTE[paint])) + (1,)
        for i in polygon.loop_indices:
            # Recover the quad corner after glTF triangulation with a half-safe
            # U coordinate. V labels the five paint regions independently.
            assert i < 1024
            uv.data[i].uv = (i / 1024, paint / 8)
            colour.data[i].color_srgb = rgba
    material = bpy.data.materials.new("Scheldt enamel")
    material.use_backface_culling = True
    nodes = material.node_tree.nodes
    enamel = nodes.new("ShaderNodeVertexColor")
    enamel.layer_name = colour.name
    enamel.location = (-530, 280)
    shader = nodes.get("Principled BSDF")
    shader.inputs['Roughness'].default_value = .64
    material.node_tree.links.new(enamel.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)
    obj = bpy.data.objects.new("Scheldt", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Scheldt.blend"), compress=True)
    GLB.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(GLB), export_format='GLB', use_selection=True,
                              export_yup=True, export_animations=False, export_vertex_color='ACTIVE')
    data = GLB.read_bytes()
    size = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20+size])
    [model] = doc["meshes"]
    [part] = model["primitives"]
    assert {'POSITION', 'TEXCOORD_0', 'COLOR_0'} <= part['attributes'].keys() and not doc.get('images')
    count = doc['accessors'][part['indices']]['count']//3
    assert count <= 400
    print(f"Scheldt exported, {count} triangles, {len(data)} bytes")


if __name__ == "__main__":
    build()

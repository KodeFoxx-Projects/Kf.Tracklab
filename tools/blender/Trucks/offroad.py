"""Rebuild original off-road truck shells, Blender --background --factory-startup --python offroad.py."""
import json
from pathlib import Path
import struct
import bpy
import bmesh

DEST = Path(__file__).resolve().parents[3] / "Assets" / "Trucks"

# Wheel centres, cab pillars and glazing use the same metre stations in OffRoadModels.cs.
# name, roof front, roof rear, height, nose drop, rear shoulder lift, roof half-width
KITS = [
    ("Ridgeback",   -.56, .64, 3.36, .055,  .02, .87),
    ("Nightjar",    -.35, 2.30, 3.31, .18,  .01, .80),
    ("Breakwater",  -.44, .86, 3.20, .14,  .22, .77),
    ("Firewatch",   -.67, 1.17, 3.42, .04,  .07, .91),
    ("Copperhead",  -.29, .59, 3.24, .12, -.04, .74),
    ("Icebreaker",  -.64, 1.45, 3.38, .08,  .12, .89),
    ("Sandcat",     -.40, .53, 3.29, .21, -.02, .76),
    ("Thunderhead", -.30, 1.06, 3.19, .18,  .14, .79),
    ("Sawtooth",    -.72, .62, 3.43, .04,  .05, .86),
    ("WildComet",   -.36, .76, 3.22, .16,  .25, .75),
    ("ApexRunner",  -.38, .59, 2.12, .11, -.05, .72),
]


def build(name, front, rear, height, fall, lift, cap):
    stadium = name == "ApexRunner"
    axle, length, belt, half = (1.47, 2.28, 1.47, 1.10) if stadium else (1.9, 2.76, 2.48, 1.15)
    points, faces = [], []

    def skin(rows):
        # Rolled shoulder, near-vertical door and tucked sill. Y-up game coordinates
        # map to Blender's Z-up with the nose along positive Y.
        cross = [(0, 1), (.59, 1), (.87, .983), (.966, .92), (.998, .81),
                 (1, .63), (1, .24), (.986, .12), (.91, .015), (.75, 0), (0, 0)]
        ring = cross + [(-x, y) for x, y in reversed(cross[1:-1])]
        last = None
        for z, width, bottom, top in rows:
            assert bottom < top
            start = len(points)
            points.extend((x * width, -z, bottom + (top - bottom) * y) for x, y in ring)
            loop = list(range(start, len(points)))
            if last:
                for i in range(len(loop)):
                    faces.append((last[i-1], last[i], loop[i], loop[i-1]))
            else:
                faces.append(loop[::-1])
            last = loop
        faces.append(last)

    sill, clearance, span = (.62, 1.335, .72) if stadium else (1.46, 2.265, 1.16)
    rows = []
    for z in sorted({-length, -length+.055, -.53, .53, length-.055, length} |
                    {s*(axle+t*span) for s in (-1, 1) for t in
                     (-1, -.96, -.86, -.68, -.42, -.14, .14, .42, .68, .86, .98)
                     if axle+t*span < length-.08}):
        fraction = min(1, abs(abs(z)-axle)/span)
        arch = (1-fraction**3.8)**.5
        shoulder = max(0, (abs(z)-.7)/(length-.7))
        top = belt + (lift if z > 0 else -fall)*shoulder**1.45
        end = max(0, (abs(z)-length+.16)/.16)
        width = half + (.019 if stadium else .065)*arch - .075*end
        rows.append((z, width, min(top-.09, sill+(clearance-sill)*arch), top))
    skin(rows)
    skin([(front-.074, cap*.89, height-.109, height-.055),
          (front, cap, height-.121, height-.018),
          (front+.15, cap*1.024, height-.126, height),
          ((front+rear)/2, cap*1.032, height-.115, height+.01),
          (rear-.14, cap*1.016, height-.116, height),
          (rear, cap, height-.125, height-.026),
          (rear+.086, cap*.94, height-.15, height-.071)])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    assert not mesh.validate()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    assert all(e.is_manifold for e in bm.edges)
    bm.to_mesh(mesh)
    bm.free()
    for face in mesh.polygons:
        face.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    smooth = obj.modifiers.new("Rolled body edges", "SUBSURF")
    smooth.levels = smooth.render_levels = 1
    simplify = obj.modifiers.new("Trackside detail", "DECIMATE")
    simplify.ratio = .50
    simplify.use_collapse_triangulate = True
    path = DEST / (name+".glb")
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False, export_apply=True,
                              export_materials="NONE", export_normals=True)
    data = path.read_bytes()
    size, = struct.unpack_from("<I", data, 12)
    doc = json.loads(data[20:20+size])
    part, = doc["meshes"][0]["primitives"]
    triangles = doc["accessors"][part["indices"]]["count"] // 3
    assert len(doc["meshes"]) == 1 and not doc.get("images") and "NORMAL" in part["attributes"]
    assert 900 < triangles < 3300
    print(f"{name} exported {triangles} triangles")


if __name__ == "__main__":
    for kit in KITS:
        build(*kit)

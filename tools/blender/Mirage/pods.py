"""TrackLab Mirage LM, a single pair of contoured painted wheel pods."""
import json
from math import cos, pi, sqrt
from pathlib import Path
import struct

import bmesh
import bpy

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets" / "Mirage"

# Godot Z, outside half-width, crest, inner half-width, lower edge (metres).
# Keep the shoulders below the lamp strips, vents and decal mount.
PROFILE = [
    (-2.309, .889, .310, .512, .121), (-2.295, .921, .332, .489, .115),
    (-2.133, .955, .567, .477, .109), (-2.047, .968, .659, .474, .106),
    (-1.84, .977, .759, .467, .101), (-1.56, .977, .821, .467, .097),
    (-1.38, .977, .824, .466, .095), (-1.158, .977, .792, .475, .091),
    (-1.00, .977, .741, .482, .087), (-.68, .960, .524, .493, .080),
    (-.40, .944, .448, .491, .080), (.05, .936, .422, .473, .080),
    (.344, .947, .469, .454, .083), (.695, .966, .685, .444, .094),
    (1.01, .978, .785, .439, .103), (1.369, .978, .854, .442, .121),
    (1.74, .978, .796, .440, .137), (2.03, .973, .674, .441, .168),
    (2.218, .951, .552, .458, .224), (2.249, .923, .522, .466, .235)
]
AXLES = (-1.410, 1.380)
RIM = .380


def section(z):
    for a, b in zip(PROFILE, PROFILE[1:]):
        if z <= b[0]:
            t = (z - a[0]) / (b[0] - a[0])
            return [x + t * (y - x) for x, y in zip(a[1:], b[1:])]
    raise ValueError(z)


def make():
    points, faces = [], []
    zs = {p[0] for p in PROFILE}
    for center in AXLES:
        # Match the 16-segment arch and support the vertical lip at each foot.
        zs.update(center + RIM*cos(pi*j/16) for j in range(17))
        zs.update(center + side*(RIM+.012) for side in (-1, 1))

    for side in (-1, 1):
        previous = None
        for z in sorted(zs):
            w, h, inside, floor = section(z)
            d = min(abs(z-c) for c in AXLES)
            foot = .335 + sqrt(max(0, RIM**2 - d**2)) if d <= RIM + 1e-6 else floor
            gap = h - foot
            assert gap > .066
            shoulder = min(.126, .68*gap)
            width = w-inside
            start = len(points)
            # Blender +Y becomes Godot -Z at export. Each pod is an open
            # wheel well, with an inner blade leading air past the cockpit.
            for x, y in [
                (w, foot), (w, h - shoulder), (w-.016, h - shoulder*.38),
                (w-.069, h-.013), (w-.133, h), (inside+width*.34, h),
                (inside+.074, h-.014), (inside+.012, h-.063),
                (inside, h-.125), (inside, floor)
            ]:
                points.append((side*x, -z, y))
            row = list(range(start, len(points)))
            if previous is None:
                faces.append(tuple(reversed(row)))
            else:
                for i in range(len(row)-1):
                    faces.append((previous[i], row[i], row[i+1], previous[i+1]))
            previous = row
        faces.append(tuple(row))

    mesh = bpy.data.meshes.new("Mirage LM wheel pods")
    mesh.from_pydata(points, [], faces)
    assert not mesh.validate(), 'Invalid control cage'
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    for island in (-1, 1):
        panels = [f for f in bm.faces if f.calc_center_median().x*island > 0]
        if sum(f.normal.z*f.calc_area() for f in panels) < 0:
            bmesh.ops.reverse_faces(bm, faces=panels)
    bm.to_mesh(mesh)
    bm.free()
    for polygon in mesh.polygons:
        polygon.use_smooth = True

    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    smooth = obj.modifiers.new("Fender shoulders", 'SUBSURF')
    smooth.levels = smooth.render_levels = 1
    smooth.boundary_smooth = 'PRESERVE_CORNERS'
    budget = obj.modifiers.new("Trackside budget", 'DECIMATE')
    budget.ratio = .24
    budget.use_collapse_triangulate = True
    paint = bpy.data.materials.new("Mirage blue")
    paint.diffuse_color = (.067, .12, .91, 1)
    mesh.materials.append(paint)
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"MirageLM.blend"), compress=True)
    file = DEST/"MirageLM.glb"
    bpy.ops.export_scene.gltf(filepath=str(file), export_format='GLB', use_selection=True,
                              export_yup=True, export_animations=False, export_apply=True,
                              export_materials='NONE', export_normals=True)
    data = file.read_bytes()
    length, = struct.unpack_from('<I', data, 12)
    model = json.loads(data[20:20+length])
    part, = model['meshes'][0]['primitives']
    count = model['accessors'][part['indices']]['count']//3
    assert 900 < count < 2200 and 'NORMAL' in part['attributes']
    assert len(model['meshes']) == 1 and not model.get('images')
    print(f'Mirage LM exported: {count} triangles, {len(data)} bytes')


if __name__ == '__main__':
    DEST.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    make()

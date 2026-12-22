"""Rebuild from the repository root with Blender 5.3 in background mode."""

import json
import struct
from math import cos, sin, tau
from pathlib import Path

import bpy


GLB = Path(__file__).resolve().parents[3] / "Assets/Barriers/Caps.glb"


def section(name, profile, outline):
    """Loft horizontal rings. The surrounding belt hides the bottom."""
    points, faces, shades = [], [], []
    for radius, height, shade in profile:
        start = len(points)
        points.extend((x, y, height) for x, y in outline(radius))
        if start:
            count = len(points) - start
            for i in range(count):
                a, b = start + i, start + (i + 1) % count
                faces.append((a - count, b - count, b, a))
                shades.append(shade)
    if name.startswith("Module"):
        faces.append(tuple(range(start, len(points))))
        shades.append(.78)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    assert not mesh.validate(), name
    paint = mesh.color_attributes.new(name="Shade", type='BYTE_COLOR', domain='CORNER')
    for face, shade in zip(mesh.polygons, shades, strict=True):
        for i in face.loop_indices:
            paint.data[i].color = (shade, shade, shade, 1)
    bpy.context.collection.objects.link(bpy.data.objects.new(name, mesh))


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for low in (False, True):
        suffix = "Low" if low else ""
        sides = 8 if low else 14

        def circle(r):
            for i in range(sides):
                yield r * cos(tau * i / sides), r * sin(tau * i / sides)

        def rounded(r):
            cuts = 1 if low else 2
            for q, (x, y) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
                for i in range(cuts + 1):
                    angle = tau / 4 * (q + i / cuts)
                    yield .36 * x + r * cos(angle), .36 * y + r * sin(angle)

        tyre = [(.495, -.04, 0), (.448, .09, .16), (.265, .08, .27), (.236, -.04, .075)]
        if not low:
            tyre.insert(2, (.407, .102, .36))
        section("Tyre" + suffix, tyre, circle)
        cap = [(.132, -.045, 0), (.109, .084, .57)]
        if not low:
            cap += [(.087, .108, 1), (.063, .108, .91), (.048, .084, .44)]
        section("Module" + suffix, cap, rounded)

    GLB.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(GLB), export_format='GLB', export_yup=True,
                              export_animations=False, export_vertex_color='ACTIVE')
    data = GLB.read_bytes()
    length, = struct.unpack_from('<I', data, 12)
    doc = json.loads(data[20:20 + length])
    assert not doc.get('images') and len(doc['meshes']) == 4
    triangles = {}
    for mesh in doc['meshes']:
        part, = mesh['primitives']
        assert 'COLOR_0' in part['attributes']
        vertices = doc['accessors'][part['attributes']['POSITION']]
        for bounds in (vertices['min'], vertices['max']):
            x, y, z = bounds
            assert abs(x) <= .5 and abs(z) <= .5 and -.05 <= y <= .11
        triangles[mesh['name']] = doc['accessors'][part['indices']]['count'] // 3
    for family in ("Tyre", "Module"):
        assert 0 < triangles[family + "Low"] < triangles[family] / 2 <= 64
    print(f"Barrier export passed {triangles}")


if __name__ == "__main__":
    build()

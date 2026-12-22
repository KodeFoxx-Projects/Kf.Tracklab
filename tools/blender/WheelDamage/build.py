"""Blender 5.3 --background --factory-startup --python tools/blender/WheelDamage/build.py"""
from math import cos, sin, tau
from pathlib import Path

import bpy


if not bpy.app.background:
    raise RuntimeError("Run in a dedicated background process")
bpy.ops.wm.read_factory_settings(use_empty=True)
output = Path(__file__).resolve().parents[3] / "Assets" / "WheelDamage.glb"


def finish(name, rgb, metal):
    material = bpy.data.materials.new(name)
    if not material.node_tree:
        material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = .43 if metal else .8
    return material


alloy = finish("Scored alloy", (.32, .36, .41), .65)
cut = finish("Fresh fracture", (.73, .78, .83), .46)
rubber = finish("Carcass", (.013, .014, .018), 0)
cord = finish("Exposed bead", (.18, .137, .085), .2)


class Wheel:
    # Unit radius, unit axial width. The car supplies class and axle dimensions.
    def __init__(self):
        self.verts, self.faces, self.materials, self.paint = [], [], [], []

    def face(self, ids, material, smooth=False):
        if material not in self.materials:
            self.materials.append(material)
        self.faces.append(ids[::-1])
        self.paint.append((self.materials.index(material), smooth))

    def section(self, profile, start, end, steps, coat, edge, dent=False):
        """Sweep a closed radial cross-section about X. Cap both cut ends."""
        first = len(self.verts)
        count = len(profile)
        for i in range(steps + 1):
            angle = start + (end - start) * i / steps
            for j, (x, r) in enumerate(profile):
                local = angle
                if dent:
                    kink = max(0, 1 - min(i, steps - i) / 5)
                    r -= kink * (.054 + .05 * abs(x))
                    x *= 1 - .24 * kink
                    local += kink * .035 * sin(7 * j)
                self.verts.append((x, -r * sin(local), r * cos(local)))
            if not i:
                continue
            for j in range(count):
                a = first + (i - 1) * count + j
                b = first + (i - 1) * count + (j + 1) % count
                self.face([a, b, b + count, a + count], coat, steps > 9)
        self.face(list(range(first, first + count))[::-1], edge)
        self.face(list(range(first + steps * count, first + (steps + 1) * count)), edge)

    def install(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        for mat in self.materials:
            mesh.materials.append(mat)
        for polygon, (slot, smooth) in zip(mesh.polygons, self.paint):
            polygon.material_index, polygon.use_smooth = slot, smooth
        mesh.update()
        mesh.calc_loop_triangles()
        print(name, len(mesh.loop_triangles), "triangles")
        bpy.context.scene.collection.objects.link(bpy.data.objects.new(name, mesh))


rim = Wheel()
lip = [(-.48, .624), (-.48, .699), (-.417, .699), (-.405, .663),
       (.405, .663), (.417, .699), (.48, .699), (.48, .624)]
rim.section(lip, .37, tau - .29, 48, alloy, cut, True)
for side in [-1, 1]:
    for i in range(9):
        angle = i * tau / 9
        root, tip = .15, .635 if i else .36
        x = .45 * side
        spoke = [(x - .046, root), (x - .025, tip), (x + .025, tip), (x + .046, root)]
        rim.section(spoke, angle - .065, angle + .065, 2, alloy, cut if i == 0 else alloy)
rim.section([(-.49, .08), (-.49, .211), (.49, .211), (.49, .08)], 0, tau, 24, alloy, alloy)
rim.install("CrackedRim")

chip = Wheel()
chip.section(lip[:4] + [(-.405, .624)], -.28, .27, 6, alloy, cut)
chip.verts = [(x + .44, y, z - .65) for x, y, z in chip.verts]
chip.install("RimChip")

tyre = Wheel()
profile = [(-.445, .705), (-.495, .78), (-.51, .91), (-.46, .976), (-.36, .997),
           (0, 1), (.36, .997), (.46, .976), (.51, .91), (.495, .78), (.445, .705),
           (.388, .726), (.41, .896), (.337, .92), (-.337, .92), (-.41, .896), (-.388, .726)]
tyre.section(profile, .057, tau - .036, 48, rubber, cord)
for i in range(7):
    x = -.4 + i * .12
    tyre.section([(x, .965), (x, 1.03 + .055 * sin(i * 5)), (x + .053, .982)], -.084, .02, 2, rubber, cord)
tyre.install("LooseTyre")

bpy.ops.export_scene.gltf(filepath=str(output), export_format="GLB",
                          export_animations=False, export_cameras=False, export_lights=False)

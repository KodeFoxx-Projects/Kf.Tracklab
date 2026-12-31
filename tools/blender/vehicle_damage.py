"""Corner-specific failure studies on a fresh Blender vehicle copy.

Each group maps emitters, housings and panels to exact object names. Use an
empty tuple for absent equipment. A combined lamp belongs to emitters only.
Detach shows the remaining vehicle after loss, without simulating debris.
"""
from mathutils import Vector


_ROLES = ("emitters", "housings", "panels")


def gt_groups(scene):
    """Resolve Blender's numbered copies by position on the intact GT."""
    pairs = {
        "emitters": {"GT | LED blade": 3, "GT | Projector element": 7},
        "housings": {"GT | Headlamp bezel": 1, "GT | Headlight gasket": 2,
                     "GT | Reflector channel": 3, "GT | Projector ring": 7},
        "panels": {"Curved cheek": 1, "Mouth return": 1, "Bumper return": 1,
                   "Brake duct": 1, "Carbon dive plane": 2},
    }
    corners = {"FL": {}, "FR": {}}
    for obj in scene.objects:
        stem, _, suffix = obj.name.rpartition(".")
        base = stem if len(suffix) >= 3 and suffix.isdecimal() else obj.name
        if not any(base in counts for counts in pairs.values()):
            continue
        ys = [(obj.matrix_world @ Vector(p)).y for p in obj.bound_box]
        if min(ys) <= 0 <= max(ys):
            raise ValueError(f"{obj.name} crosses the GT centreline")
        corner = "FL" if ys[0] < 0 else "FR"
        corners[corner].setdefault(base, []).append(obj.name)

    groups = {}
    for corner, members in corners.items():
        groups[corner] = {}
        for role, counts in pairs.items():
            names = []
            for base, expected in counts.items():
                found = members.get(base, ())
                if len(found) != expected:
                    raise ValueError(f"{corner} expected {expected} {base}, found {len(found)}")
                names.extend(found)
            groups[corner][role] = tuple(names)
    for corner, name in (("RL", "GT | Tail lamp L"), ("RR", "GT | Tail lamp R"),
                         ("RC", "GT | Rain lamp")):
        groups[corner] = dict(emitters=(name,), housings=(), panels=())
    groups["FC"] = dict(emitters=(), housings=(), panels=("Front splitter",))
    return groups


def ironvale_groups(scene, *, optics=False):
    """Map Trucks/Ironvale.blend after Separate by Loose Parts on a copy.

    The cab kit points along +Y. Lamps live in TruckModels.cs, so the bare
    Blender kit has empty optics. An assembled preview can opt into them.
    """
    groups = {}
    for obj in scene.objects:
        if obj.type != 'MESH' or obj.name.split('.')[0] != "Ironvale":
            continue
        points = [Vector(p) for p in obj.bound_box]
        # Local control cage bounds survive a later turntable rotation.
        if max(p.x for p in points) < 0:
            corner = "FL"
        elif min(p.x for p in points) > 0:
            corner = "FR"
        elif min(p.z for p in points) > 2:
            corner = "roof"
        else:
            corner = "FC"
        if corner in groups:
            raise ValueError(f"Duplicate Ironvale shell at {corner}")
        groups[corner] = dict(emitters=(), housings=(), panels=(obj.name,))
    if set(groups) != {"FL", "FR", "FC", "roof"}:
        raise ValueError("Expected separate Ironvale brows, bonnet and roof")
    if optics:
        for corner in ("FL", "FR"):
            groups[corner].update(
                emitters=(f"{corner} low beam", f"{corner} high beam"),
                housings=(f"{corner} lamp backplate", f"{corner} low bezel", f"{corner} high bezel"))
    _validate(scene, groups)
    return groups


def _validate(scene, groups):
    # Validate the opposite side too, before any mutation.
    seen = set()
    for corner, group in groups.items():
        if set(group) != set(_ROLES):
            raise ValueError(f"{corner} must declare {_ROLES}, even if empty")
        for role, names in group.items():
            if not isinstance(names, (list, tuple)):
                raise ValueError(f"{corner} {role} requires a list or tuple of mesh names")
            for name in names:
                if name in seen:
                    raise ValueError(f"Duplicate damage mapping for {name}")
                obj = scene.objects.get(name)
                if obj is None or obj.type != 'MESH':
                    raise ValueError(f"Missing mesh {name} in {corner} {role}")
                seen.add(name)


def _emission(material):
    if not material or not material.node_tree:
        return []
    sockets = []
    for node in material.node_tree.nodes:
        if node.type not in ('BSDF_PRINCIPLED', 'EMISSION'):
            continue
        power = node.inputs['Strength' if node.type == 'EMISSION' else 'Emission Strength']
        if power.is_linked or power.default_value > 0:
            sockets.append(power)
    return sockets


def apply_damage(scene, groups, corner, *, fail=False, detach=()):
    """Fail lit slots and remove selected roles from the review view.

    Resolve groups before posing the vehicle. Object-linked overrides preserve
    the shared mesh, original materials and non-emitting lens or housing slots.
    """
    _validate(scene, groups)
    if corner not in groups:
        raise ValueError(f"Unmapped corner {corner}")
    group = groups[corner]
    if len(set(detach)) != len(detach) or any(not group.get(role) for role in detach):
        raise ValueError(f"Unknown, empty or repeated detachment group in {corner}: {detach}")
    slots = []
    if fail:
        if not group["emitters"]:
            raise ValueError(f"No emitters fitted at {corner}")
        for name in group["emitters"]:
            lit = [s for s in scene.objects[name].material_slots if _emission(s.material)]
            if not lit:
                raise ValueError(f"No active emission in {name}")
            slots.extend(lit)

    dark = {}
    for slot in slots:
        source = slot.material
        if source not in dark:
            copy = source.copy()
            copy.name = f"{corner} | Failed | {source.name}"
            for power in _emission(copy):
                for link in list(power.links):
                    copy.node_tree.links.remove(link)
                power.default_value = 0.0
                # The white optical diffuser otherwise reads as illuminated in daylight.
                if power.node.type == 'BSDF_PRINCIPLED':
                    base = power.node.inputs['Base Color']
                    if not base.is_linked:
                        base.default_value = (.019,.021,.022,1)
                    power.node.inputs['Roughness'].default_value = .51
            dark[source] = copy
        slot.link = 'OBJECT'
        slot.material = dark[source]

    detached = 0
    for role in detach:
        for name in group[role]:
            obj = scene.objects[name]
            obj.hide_render = obj.hide_viewport = True
            detached += 1
    return dict(corner=corner, **{k: len(v) for k, v in group.items()},
                failed_slots=len(slots), material_copies=len(dark), detached=detached)

extends SceneTree

# Exercise the compiled game's paint code and both imported detail levels.
func _initialize():
    call_deferred("inspect")


func inspect():
    var script = load("res://Scenery/Mechanic.cs")
    if not script or not script.can_instantiate():
        return fail("Build the .NET game before running this check")
    var worker = script.new()
    var team_mate = script.new()
    var previous = script.new()
    for member in [worker, team_mate, previous]:
        root.add_child(member)
    var first = [Color.RED, Color.WHITE, Color.YELLOW]
    var palettes = [
        first,
        [Color.WHITE, Color.WHITE, Color.WHITE],
        [Color.BLACK, Color.BLACK, Color.BLACK],
        [Color("888888"), Color("898989"), Color("8a8a8a")],
        [Color("002144"), Color.YELLOW, Color.WHITE],
        first
    ]
    var count = 0
    var roster = {}
    var faces = {}
    var portraits = {}
    for low in [false, true, false]:
        var tools = load("res://Assets/PitCrew/Tools" + ("Low" if low else "") + ".glb").instantiate()
        root.add_child(tools)
        var gun = tools.find_child("WheelGun", true, false)
        var jack = tools.find_child("Jack", true, false)
        var spare = tools.find_child("Spare", true, false)
        previous.Setup(low, first[0], first[1], first[2])
        var original = previous.find_child("Uniform", true, false)
        var cuts = {}
        var heights = {}
        for id in range(14):
            worker.SetMember(id)
            worker.Setup(low, first[0], first[1], first[2])
            var uniforms = worker.find_children("Uniform*", "MeshInstance3D", true, false)
            if uniforms.size() != 1:
                return fail("expected one fitted uniform for member " + str(id))
            var mesh = uniforms[0]
            var key = mesh.find_blend_shape_by_name("Portrait")
            if key < 0 or mesh.find_blend_shape_by_name("Flat") < 0 or mesh.find_blend_shape_by_name("Full") < 0:
                return fail("missing garment or portrait key")
            var face = mesh.get_blend_shape_value(key)
            if not is_equal_approx(portraits.get(id, face), face) or not is_equal_approx(face, float((id * 3) % 14) / 13):
                return fail("inconsistent portrait for member " + str(id))
            portraits[id] = face
            var height = roundi(mesh.get_aabb().size.y * mesh.global_basis.y.length() * 100)
            var size_key = [mesh.name, height]
            if roster.get(id, size_key) != size_key or height < 160 or height > 190:
                return fail("inconsistent fit for member " + str(id))
            roster[id] = size_key
            cuts[mesh.name] = true
            heights[height] = true
            for i in mesh.mesh.get_surface_count():
                var name = mesh.mesh.surface_get_material(i).resource_name
                if name == "Skin":
                    var colour = mesh.get_active_material(i).albedo_color
                    if faces.get(id, colour) != colour:
                        return fail("appearance changed at reduced detail")
                    faces[id] = colour
                elif name == "Visor" and mesh.get_active_material(i).albedo_color.a >= 1:
                    return fail("opaque visor")
        if faces.size() != 14:
            return fail("missing crew faces")
        if cuts.size() != 4 or heights.size() != 14:
            return fail("incomplete crew variation")
        for colours in palettes:
            worker.SetMember(count % 14)
            # Keep one existing uniform while the other mechanic changes.
            team_mate.SetMember(2)
            for member in [worker, team_mate]:
                member.Setup(low, colours[0], colours[1], colours[2])
            worker.DressTool(gun)
            worker.DressTool(jack)
            var compound = Color.BLUE if count % 2 == 0 else Color.YELLOW
            worker.DressTool(spare, compound)
            var shared = {}
            for part in [worker.find_child("Uniform*", true, false),
                         team_mate.find_child("Uniform*", true, false), gun, jack, spare]:
                var slots = {}
                for i in part.mesh.get_surface_count():
                    var slot = part.mesh.surface_get_material(i).resource_name
                    var paint = part.get_surface_override_material(i)
                    slots[slot] = true
                    if slot in ["Primary", "Secondary", "Accent"]:
                        if not paint or shared.get(slot, paint) != paint:
                            return fail("unshared " + slot)
                        shared[slot] = paint
                        var index = ["Primary", "Secondary", "Accent"].find(slot)
                        if index == 0 or colours == first or colours[0] == Color("002144"):
                            if not paint.albedo_color.is_equal_approx(colours[index]):
                                return fail("incorrect team " + slot)
                        elif contrast(paint.albedo_color, colours[0]) < 0.24:
                            return fail("unreadable " + slot)
                    elif slot == "Compound":
                        if not paint or not paint.albedo_color.is_equal_approx(compound):
                            return fail("spare compound")
                    elif slot in ["Skin", "Hair"]:
                        if not paint:
                            return fail("missing individual " + slot)
                        if slot == "Skin" and paint.albedo_color != faces[count % 14 if part == worker.find_child("Uniform*", true, false) else 2]:
                            return fail("team repaint changed complexion")
                    elif paint:
                        return fail("overwritten " + slot)
                if part == spare:
                    if not slots.has("Compound"):
                        return fail("missing spare stripe")
                elif not slots.has_all(["Primary", "Secondary", "Accent"]):
                    return fail("missing paint slots on " + part.name)
                if part.name.begins_with("Uniform") and not slots.has_all(["Visor", "Graphite", "Alloy"]):
                    return fail("missing fixed finishes")
            for i in original.mesh.get_surface_count():
                if original.mesh.surface_get_material(i).resource_name == "Primary":
                    if original.get_active_material(i).albedo_color != first[0]:
                        return fail("new paint leaked into another team")
            count += 1
        tools.free()
    print("Pit crew livery passed ", count, " repaints, 14 members across full, reduced and restored detail")
    quit()


func contrast(a: Color, b: Color):
    return abs(a.srgb_to_linear().get_luminance() - b.srgb_to_linear().get_luminance())


func fail(reason):
    printerr("Pit crew livery failed: ", reason)
    quit(1)

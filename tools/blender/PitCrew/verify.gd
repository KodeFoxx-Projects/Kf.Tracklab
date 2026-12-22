extends SceneTree

# Independent check of the actual Godot importer, including bone remapping.
func _initialize():
    call_deferred("inspect")


func inspect():
    for suffix in ["", "Low"]:
        var rig = load("res://Assets/PitCrew/Crew" + suffix + ".glb").instantiate()
        var tools = load("res://Assets/PitCrew/Tools" + suffix + ".glb").instantiate()
        root.add_child(rig)
        root.add_child(tools)
        var player = rig.find_children("*", "AnimationPlayer", true, false)[0]
        var skeleton = rig.find_children("*", "Skeleton3D", true, false)[0]
        if skeleton.get_bone_count() != 15:
            return fail("bone count")
        for key in ["WheelGun", "Jack", "Spare"]:
            if not tools.find_child(key, true, false) is MeshInstance3D:
                return fail("tool " + key)
        for key in ["clear", "kneel", "reach", "lift", "carry", "brace", "retreat"]:
            if not player.has_animation(key) or not is_equal_approx(player.get_animation(key).length, 1.0):
                return fail("clip " + key)
            player.play(key)
            player.advance(0.0)
            var hands = []
            for name in ["HandL", "HandR"]:
                var index = skeleton.find_bone(name)
                if index < 0:
                    return fail("missing " + name)
                var point = (skeleton.global_transform * skeleton.get_bone_global_pose(index)).origin
                if not point.is_finite():
                    return fail("invalid grip " + key)
                hands.append(point)
            if key == "reach":
                var drive = Vector3(0, .36, -.90)
                if hands[0].distance_to(drive + Vector3(-.08, -.045, .1)) > .002 or \
                        hands[1].distance_to(drive + Vector3(0, -.10, .205)) > .002:
                    return fail("wheel gun grips")
            if key == "brace":
                var saddle = Vector3(0, .125, -1.68)
                for i in [0, 1]:
                    if hands[i].distance_to(saddle + Vector3((2*i-1)*.185, .625, 1)) > .002:
                        return fail("jack grip")
        rig.free()
        tools.free()
    print("Pit crew imports passed at both detail levels, 14 poses and 8 tool grips")
    quit()


func fail(reason):
    printerr("Pit crew import failed: ", reason)
    quit(1)

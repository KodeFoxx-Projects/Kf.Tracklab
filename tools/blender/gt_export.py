"""Static clean GT export. The source assembly keeps its editable modifier stacks."""
import bpy
import numpy as np


def _read(items, field, width, dtype):
    values = np.empty(len(items)*width,dtype=dtype)
    items.foreach_get(field,values)
    return values.reshape(-1,width)


def _filtered(mesh, temporary):
    # Use Blender's own tessellation so the surviving triangles keep the exact
    # winding, material slots and corner shading of the evaluated render mesh.
    xyz = _read(mesh.vertices,"co",3,np.float32)
    triangles = mesh.loop_triangles
    indices = _read(triangles,"vertices",3,np.int32)
    a,b,c = xyz.astype(np.float64)[indices].transpose(1,0,2)
    doubled_area = np.linalg.norm(np.cross(b-a,c-a),axis=1)
    if not np.isfinite(doubled_area).all():
        raise ValueError(f"Nonfinite position on {mesh.name}")
    valid = doubled_area > 1e-12  # m². Also cull floating-point slivers.
    removed = len(indices)-int(valid.sum())
    if not removed:
        return None,0
    if not valid.any() or mesh.color_attributes or mesh.shape_keys:
        raise ValueError(f"Unsupported static GT mesh {mesh.name}")
    loops = _read(triangles,"loops",3,np.int32)[valid].reshape(-1)
    normals = _read(mesh.corner_normals,"vector",3,np.float32)[loops]
    materials = _read(triangles,"material_index",1,np.int32)[valid].reshape(-1)
    clean = bpy.data.meshes.new(mesh.name+" | GLB")
    temporary.append(clean)
    clean.from_pydata(xyz.tolist(),[],indices[valid].tolist())
    for slot in mesh.materials:
        clean.materials.append(slot.original if slot else None)
    clean.polygons.foreach_set('material_index',materials)
    clean.polygons.foreach_set('use_smooth',np.ones(len(materials),dtype=bool))
    clean.update()
    clean.normals_split_custom_set(normals.tolist())
    for uv in mesh.uv_layers:
        layer = clean.uv_layers.new(name=uv.name,do_init=False)
        layer.uv.foreach_set("vector",_read(uv.uv,"vector",2,np.float32)[loops].reshape(-1))
    return clean,removed


def export_clean(filepath):
    """Export the current GT scene to GLB and restore even on cancelled export."""
    context = bpy.context
    context.view_layer.update()
    deps = context.evaluated_depsgraph_get()
    cached, temporary, replacements = {}, [], []
    total = 0
    try:
        # Prepare before swapping any datablocks. Evaluate modified objects
        # separately and share unchanged wheel instances via their source mesh.
        for obj in context.scene.objects:
            if obj.type != 'MESH':
                continue
            key = obj if obj.modifiers else obj.data
            if key not in cached:
                mesh = obj.evaluated_get(deps).data
                clean,count = _filtered(mesh,temporary)
                if obj.modifiers and clean is None:
                    clean = bpy.data.meshes.new_from_object(obj.evaluated_get(deps),depsgraph=deps)
                    temporary.append(clean)
                cached[key] = clean,count
            clean,count = cached[key]
            if clean is not None:
                replacements.append((obj,obj.data,clean))
                total += count
        for obj,source,clean in replacements:
            obj.data = clean
        # Modifier output is already evaluated. Applying again doubles
        # solidification and bevels on the temporary render surfaces.
        result = bpy.ops.export_scene.gltf(filepath=filepath,export_format='GLB',
                                           export_apply=False,export_animations=False)
        if 'FINISHED' not in result:
            raise RuntimeError(f"GT export failed: {result}")
        unique = sum(count for clean,count in cached.values())
        print("GT export culled",unique,"unique triangles,",total,"including instances",flush=True)
        return unique
    finally:
        for obj,source,clean in replacements:
            if obj.data == clean:
                obj.data = source
        for mesh in temporary:
            if not mesh.users:
                bpy.data.meshes.remove(mesh)
        context.view_layer.update()

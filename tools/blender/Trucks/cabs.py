"""Generate three original curved TrackLab truck body kits, in metres."""
import json
from pathlib import Path
import struct
import bmesh
import bpy

HERE = Path(__file__).resolve().parent
DEST = HERE.parents[2] / "Assets" / "Trucks"

# Each part consists of an X offset and a succession of cross sections.
# Each station is (Z, width, lower edge, upper edge) in the game frame.
KITS = {
    "Kessel": [
        (0,[(-2.569,1.99,2.303,2.41),(-2.498,2.19,2.287,2.466),
            (-2.309,2.275,2.293,2.534),(-1.64,2.271,2.299,2.542),
            (-.923,2.261,2.295,2.542),(-.711,2.205,2.193,2.467),
            (-.65,2.099,2.18,2.368)]),
        (0,[(-2.916,2.125,.144,1.161),(-2.863,2.272,.137,1.246),
            (-2.748,2.337,.135,1.327),(-2.431,2.35,.136,1.345),
            (-2.318,2.333,.16,1.298),(-2.307,2.331,.16,1.294),
            (-2.304,2.329,.16,1.294)])
    ],
    "Ironvale": [
        (0,[(-.962,1.869,2.306,2.423),(-.853,1.939,2.291,2.493),
            (-.669,1.978,2.286,2.526),(-.085,1.999,2.288,2.537),
            (.557,1.991,2.302,2.532),(.708,1.972,2.205,2.505),(.775,1.925,2.198,2.408)]),
        (0,[(-2.892,1.185,.431,1.561),(-2.81,1.28,.431,1.604),
            (-2.394,1.382,.49,1.633),(-1.481,1.505,.651,1.672),
            (-1.082,1.565,.717,1.699),(-.852,1.606,.838,1.713)]),
        (.895,[(-2.745,.496,.446,.924),(-2.629,.573,.448,1.014),
            (-2.317,.587,.449,1.14),(-2.308,.592,1.04,1.155),
            (-2.164,.611,1.071,1.206),(-1.761,.619,1.071,1.281),
            (-1.341,.603,1.072,1.203),(-1.162,.579,1.042,1.139)])
    ],
    "Boreal": [
        (0,[(-1.447,1.948,2.414,2.496),(-1.311,2.043,2.466,2.609),
            (-.887,2.164,2.558,2.773),(-.36,2.24,2.535,2.845),
            (-.06,2.284,2.534,2.848),(.061,2.301,2.462,2.831),
            (.127,2.286,1.336,2.804),(.491,2.266,1.339,2.695),
            (.818,2.202,1.332,2.47),(1.752,1.91,1.151,1.625),
            (2.461,1.221,1.006,1.24)]),
        (0,[(-2.946,2.154,.139,.904),(-2.887,2.309,.13,1.026),
            (-2.623,2.364,.124,1.164),(-2.364,2.364,.153,1.311),
            (-2.312,2.361,.153,1.316),(-2.305,2.358,.153,1.316),
            (-2.304,2.354,.153,1.316)])
    ]
}


def body(name, parts):
    points, faces = [], []
    for offset, rows in parts:
        for mid in ([offset,-offset] if offset else [0]):
            prior = None
            for z,width,low,high in rows:
                # Broad flat centre for the existing roof number. Roll the
                # cross section tightly underneath the rails of the glass.
                half = [(0,1),(.48,.993),(.76,.963),(.914,.878),(.986,.693),
                        (1,.417),(.995,.112),(.954,.015),(.772,0),(0,0)]
                ring = half + [(-x,t) for x,t in reversed(half[1:-1])]
                first = len(points)
                for x,t in ring:
                    points.append((mid+x*width*.5,-z,low+t*(high-low)))
                loop = list(range(first,len(points)))
                if prior:
                    for j in range(len(loop)):
                        faces.append((prior[j-1],prior[j],loop[j],loop[j-1]))
                else:
                    faces.append(loop[::-1])
                prior=loop
            faces.append(loop)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points,[],faces)
    assert not mesh.validate(), 'Invalid control cage'
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    sub = obj.modifiers.new('Cab radius','SUBSURF')
    sub.levels = sub.render_levels = 1
    dec = obj.modifiers.new('Trackside budget','DECIMATE')
    dec.ratio = .41
    dec.use_collapse_triangulate = True
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/(name+'.blend')),compress=True)
    file = DEST/(name+'.glb')
    bpy.ops.export_scene.gltf(filepath=str(file), export_format='GLB', use_selection=True,
                              export_yup=True, export_animations=False, export_apply=True,
                              export_materials='NONE', export_normals=True)
    data = file.read_bytes()
    length, = struct.unpack_from('<I',data,12)
    model = json.loads(data[20:20+length])
    part, = model['meshes'][0]['primitives']
    count = model['accessors'][part['indices']]['count']//3
    assert 400 < count < 2250 and 'NORMAL' in part['attributes']
    assert len(model['meshes']) == 1 and not model.get('images')
    print(f'{name} exported: {count} triangles, {len(data)} bytes')


if __name__ == '__main__':
    DEST.mkdir(parents=True,exist_ok=True)
    for model, sections in KITS.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version = 0
        body(model,sections)

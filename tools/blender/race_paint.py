"""Bake TLPS v1 body paint profiles from TrackLab quarter GLBs, offline in Blender.

blender --background --factory-startup --disable-autoexec --python-exit-code 1 \
    --python tools/blender/race_paint.py -- .tools/racers-quarters
Pass one .glb instead of the directory to refresh a single model.
"""
from pathlib import Path
import json
import struct
import sys

import numpy as np
from mathutils.bvhtree import BVHTree


PITCH = 15  # millimetres
VOID = -32768
PAINT = {'Body_paint', 'Team_accents', 'TrackLab_Midnight_indigo_pearl',
         'GT_Glacier_blue_lacquer', 'Glacier_blue', 'Aero_lacquered_graphite'}


def profile(doc, binary, mesh):
    """Use all surfaces as occluders, retaining only the outer paint hit."""
    def read(index, vector=False):
        a = doc['accessors'][index]
        view = doc['bufferViews'][a['bufferView']]
        n = 3 if vector else 1
        if a['componentType'] != (5126 if vector else 5125) or 'byteStride' in view:
            raise ValueError('Expected tightly packed race_export data')
        return np.frombuffer(binary, '<f4' if vector else '<u4', a['count']*n,
                             view.get('byteOffset', 0)+a.get('byteOffset', 0)).reshape(-1, 3)

    vertices, triangles, painted = [], [], []
    offset = 0
    for part in mesh['primitives']:
        # Reflect the exported X,Z,Y axes back into vehicle X,Y,Z, in mm.
        xyz = read(part['attributes']['POSITION'], True)[:, [0,2,1]]*1000
        faces = read(part['indices'])[:, ::-1]+offset
        vertices.append(xyz)
        triangles.append(faces)
        painted.extend([doc['materials'][part['material']]['name'] in PAINT]*len(faces))
        offset += len(xyz)
    xyz = np.concatenate(vertices)
    tree = BVHTree.FromPolygons(xyz.tolist(), np.concatenate(triangles).tolist(), all_triangles=True)
    return tree, painted, xyz.min(axis=0), xyz.max(axis=0)


def grid(surface, corner, pose, face):
    tree, painted, low, high = surface
    axis = face//2
    sign = (1,-1,-1,1)[face]
    u = 1-axis
    # Fixed origin across poses for reproducible contact and seam placement.
    u0 = int(np.ceil(low[u]/PITCH))*PITCH
    z0 = int(np.ceil(low[2]/PITCH))*PITCH
    columns = range(u0, int(np.floor(high[u]))+1, PITCH)
    rows = range(z0, int(np.floor(high[2]))+1, PITCH)
    ray, origin = [0.]*3, [0.]*3
    ray[axis] = -sign
    origin[axis] = (high[axis] if sign>0 else low[axis])+50
    cells = np.zeros((len(rows), len(columns)), dtype=[('depth','<i2'),('u','i1'),('z','i1')])
    cells['depth'] = VOID
    for j,z in enumerate(rows):
        origin[2] = z
        for i,s in enumerate(columns):
            origin[u] = s
            hit, normal, index, _ = tree.ray_cast(origin,ray)
            if index is None or not painted[index] or normal[axis]*sign < .32:
                continue
            cells[j,i] = round(hit[axis]),round(127*normal[u]),round(127*normal[2])
    jj,ii = np.nonzero(cells['depth'] != VOID)
    if len(jj):
        u0 += int(ii.min())*PITCH
        z0 += int(jj.min())*PITCH
        cells = cells[jj.min():jj.max()+1,ii.min():ii.max()+1]
    else:
        cells = cells[:0,:0]
    height,width = cells.shape
    header = struct.pack('<BBBBhhHH',corner,pose,face,PITCH,u0,z0,width,height)
    return header+cells.tobytes(), len(jj)


def bake(path, destination=None):
    """Reread the exact emitted geometry so a standalone rebake is identical."""
    data = path.read_bytes()
    magic, version, size, length, kind = struct.unpack_from('<4sIII4s',data)
    if (magic,version,size,kind) != (b'glTF',2,len(data),b'JSON'):
        raise ValueError('Expected a TrackLab GLB')
    doc = json.loads(data[20:20+length])
    binary = memoryview(data)[28+length:]
    meshes = {m['name']:m for m in doc['meshes']}
    records = bytearray(struct.pack('<4sHH',b'TLPS',1,24))
    samples = 0
    for corner,code in enumerate(('FL','FR','RL','RR')):
        for pose,prefix in enumerate(('','Hurt','Wreck')):
            surface = profile(doc, binary, meshes[prefix+'Body'+code])
            for face in (corner//2, 2+corner%2):
                block, count = grid(surface, corner, pose, face)
                records.extend(block)
                samples += count
            del surface
    if not samples:
        raise ValueError('No exterior paint detected on '+path.stem)
    target = destination or path.with_suffix('.skin')
    temp = target.with_suffix('.skin.tmp')
    temp.write_bytes(records)
    temp.replace(target)
    print('RACE_PAINT', path.stem, samples, len(records), flush=True)


if __name__ == '__main__':
    source = Path(sys.argv[sys.argv.index('--')+1])
    paths = sorted(source.glob('*.glb')) if source.is_dir() else [source]
    if not paths:
        raise FileNotFoundError('No race assemblies in '+str(source))
    for path in paths:
        bake(path)

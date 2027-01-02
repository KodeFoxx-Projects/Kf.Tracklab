"""Localise damage in an impact-side frame, then partition triangles in GLB space.

The right-hand study starts with the actual right panels facing the damage rig.
Returning to car coordinates restores the original lettering, driver, fasteners
and asymmetric silhouette. Both studies use the same local origin in metres.
"""
from collections import defaultdict
from pathlib import Path
from runpy import run_path

import bpy
import numpy as np
from mathutils import Matrix, Vector


def points(mesh):
    p = np.empty((len(mesh.vertices),3),dtype=np.float32)
    mesh.vertices.foreach_get('co',p.ravel())
    return p


def reverse_jig(scene):
    scene['race_right_impact'] = True
    flip = Matrix.Diagonal((1.,-1.,1.,1.))
    for obj in list(scene.objects):
        if obj.type!='MESH' or obj.name[:3] in {'FL_', 'FR_', 'RL_', 'RR_'}:
            continue
        group = obj.get('race_part','Body')
        if group.startswith(('Wheel','Brake')):
            continue
        if group in ('LampL','LampR','CornerL','CornerR'):
            obj['race_part'] = group[:-1]+('R' if group.endswith('L') else 'L')
        if obj.data.users>1:
            obj.data = obj.data.copy()
        matrix = obj.matrix_world
        obj.data.transform(matrix.inverted() @ flip @ matrix)
        obj.data.flip_normals()
        obj.data.update()
    bpy.context.view_layer.update()


def seam(mesh,xyz):
    """Keep the original polygons crossing either shared plane, including normals."""
    weight = np.clip((-xyz[:,1]-.042)/.28,0.,1.)
    weight = weight*weight*(3.-2.*weight)
    if weight.min()==1. and (xyz[:,0].min()>0. or xyz[:,0].max()<0.):
        return weight
    corners = np.empty((len(mesh.loop_triangles),3),np.int32)
    mesh.loop_triangles.foreach_get('vertices',corners.ravel())
    for axis in (0,1):
        coord = xyz[corners,axis]
        crossing = (coord.min(axis=1)<=1e-5)&(coord.max(axis=1)>=-1e-5)
        # Freeze the adjacent bevel loop too so its triangulation cannot
        # drift when the opposite panel is swapped separately.
        frozen = np.zeros(len(xyz),dtype=bool)
        frozen[corners[crossing].ravel()] = True
        weight[corners[frozen[corners].any(axis=1)].ravel()] = 0.
    return weight


def apply_front(scene,result,crush):
    untouched = {obj:points(obj.data) for obj in scene.objects
                 if obj.get('race_part')=='Body' and obj.type=='MESH' and len(obj.data.vertices)}
    result['deform'](scene,crush,crush==.30)
    for obj,p in untouched.items():
        mesh = obj.data
        if obj.name.startswith(('Plated grille','Horizontal grille','Blade grille')):
            # These full-width cooler bars are folded after the centre seam
            # is locked. Keeping the original stations avoids a double offset.
            mesh.vertices.foreach_set('co',p.ravel())
            mesh.update()
            continue
        deformed = points(mesh)
        if obj.name.endswith(('Bonnet and cooling stack','Shaped bonnet and intake')):
            # Move the full-width lattice as one piece after partition.
            front = (p[:,0]>2.53)&(abs(p[:,1])<.808)&(p[:,2]>1.851)&(p[:,2]<2.462)
            deformed[front] = p[front]
        if np.array_equal(p,deformed):
            continue
        v = p+(deformed-p)*seam(mesh,p)[:,None]
        mesh.vertices.foreach_set('co',np.ascontiguousarray(v,np.float32).ravel())
        mesh.update()


def _gt_wheelhouse(scene):
    """Roll the torn arch around the kicked-forward rear hub. Metres."""
    def ramp(v):
        t = np.clip(v,0.,1.)
        return t*t*(3.-2.*t)

    for obj in scene.objects:
        pad = obj.name.startswith('GT floor and bulkheads Cockpit microsuede')
        if not pad and not obj.name.startswith(('GT | Sculpted flank','GT | Rolled fenders',
                'GT | Rolled arch edge','GT | Arch return','GT | Inner wheelhouse')):
            continue
        matrix = np.array(obj.matrix_world)
        mesh = obj.data
        p = points(mesh)
        world = p@matrix[:3,:3].T+matrix[:3,3]
        x,y,z = world.T.copy()
        if pad:
            # Fold the soft edge of the rear shelf inboard of the cambered tyre.
            world[:,1] += .041*ramp((-y-.48)/.156)
        else:
            dx,dz = x+1.38,z-.34
            r = np.hypot(dx,dz)
            # Let the fold die out at the sill, untouched deck and rear edge
            # of the arch. The painted lip and liner share the same strain.
            rim = ramp((.52-r)/.108)*ramp((dx+.2)/.31)*ramp((z-.157)/.255)
            rim *= ramp((-y-.674)/.084)
            lift = .044*rim / np.maximum(r,.345)
            world[:,0] += dx*lift
            world[:,2] += dz*lift
        inverse = np.linalg.inv(matrix)
        local = world@inverse[:3,:3].T+inverse[:3,3]
        mesh.vertices.foreach_set('co',np.ascontiguousarray(local,np.float32).ravel())
        mesh.update()


def apply_rear(scene,model,pivots,crush):
    """Fold the rear impact beam and bumper around the axle. Leave the tub fixed."""
    hub = np.array(pivots['WheelRL'])
    radius = hub[2]
    reach = max(.41,radius*.92)
    aft = hub[0]-reach
    # Body height varies between the open-wheel prototypes and monster trucks.
    target = np.array([aft-.22,.79*hub[1],1.3*radius+.065])
    if model=='GT':
        if crush==.30:
            _gt_wheelhouse(scene)
        target = np.array([-2.29,-.703,.456])
    elif model in ('Vela','Montier','Aster'):
        target = np.array([aft-.18,-.34,.73])
    elif radius>.72:
        target = np.array([-2.78,-.933,2.184])
    patches = []
    for obj in list(scene.objects):
        if obj.type!='MESH' or obj.get('race_part','Body')!='Body' or obj.hide_render:
            continue
        # The GT's wing and diffuser are independently supported. A rear tap
        # can shear the fascia away without turning the wing into a rubber strip.
        if model=='GT' and obj.name.startswith(('GT | Wing','GT | Rear aerofoil',
                'GT | Rear cooling exit','GT | Venturi floor','GT | Rain lamp','GT | Diffuser vane',
                'GT | Inner wheelhouse')):
            continue
        matrix = np.array(obj.matrix_world)
        mesh = obj.data
        if not len(mesh.vertices):
            continue
        corners = np.array(obj.bound_box)@matrix[:3,:3].T+matrix[:3,3]
        if corners[:,0].min()>hub[0] or corners[:,1].min()>-.035:
            continue
        if mesh.users>1:
            mesh = obj.data = mesh.copy()
        coords = points(mesh)
        world = coords@matrix[:3,:3].T+matrix[:3,3]
        x,y,z = world.T.copy()
        t = np.clip((hub[0]-x-.08)/(reach+.41),0.,1.)
        w = t*t*(3.-2.*t)*seam(mesh,world)
        w *= np.clip((-y-.025)/max(.26,-.77*hub[1]),0.,1.)
        if radius>.72:
            w *= np.clip((z-1.42)/.49,0.,1.)
        if not w.any():
            continue
        ridge = np.maximum(0.,1.-abs(x-aft+.12*y-.23*(z-target[2]))/.124)
        valley = np.maximum(0.,1.-abs(x-aft+.205-.15*y-.18*(z-target[2]))/.095)
        shift = crush*w
        world[:,0] += shift*(.95-.17*ridge)
        world[:,1] -= shift*(.045+.233*ridge-.096*valley)
        world[:,2] += shift*(.074+.493*ridge-.343*valley-.20*np.cos(8.*y))
        if model=='GT':
            # The lamp housing turns as a unit about its remaining inboard
            # mount. Follow that mounting plane through the end of the deck.
            angle = crush*.87
            lever = np.maximum(0.,-y-.086)
            blend = np.clip((-x-1.742)/.52,0.,1.)
            blend *= np.clip((.84-z)/.16,0.,1.)
            blend *= np.clip((z-.27)/.151,0.,1.)
            blend *= np.clip((-y-.06)/.065,0.,1.)
            blend *= np.clip((.95+y)/.101,0.,1.)
            turn = np.column_stack((x+lever*np.sin(angle),y+lever*(1.-np.cos(angle)),
                                    z+lever*np.sin(angle*.23)))
            if obj.name.startswith('GT | Tail lamp'):
                world = turn
                w = np.ones_like(w)
            elif obj.name.startswith('GT | Exhaust'):
                # The exhaust stays on the rail. Offset its tip from the lip.
                world = np.column_stack((x+(z-.305)*crush*.31,y-.104*crush+0.*x,z-.047*crush))
            else:
                world = world*(1.-blend[:,None])+turn*blend[:,None]
            # The loaded valance rolls down against the rear stop.
            world[:,2] -= .00236*np.clip((.074-world[:,2])/.031,0.,1.)*(crush/.30)
        if obj.name.endswith(('Tub and open bed','Tub, rocker rails and tailgate')):
            # Keep the nameplate with the rigid tailgate. The raised light
            # bucket kinks out on the inner stud as the bedside folds.
            rear = (x< -2.596)&(z>1.91)
            world[rear] = np.column_stack((x,y,z))[rear]
            lamp = rear&(x< -2.72)&(y<-.74)&(y> -1.019)&(z>1.958)
            world[lamp,0] -= .063*crush
            world[lamp,1] -= .12*crush
            world[lamp,2] += (y[lamp]+.704)*crush*1.03
        if model=='Ironvale' and obj.name=='Ironvale rear wheel guards':
            # The full hoop bows up on its stays as the retained axle moves
            # forward. The lamp bar and lower flap fold on separate mounts.
            lift = np.clip((z-.41)/.57,0.,1.)
            world[:,0] = x
            world[:,1] = y - crush*.035*lift
            world[:,2] = z + crush*(.125+.170*lift)
            w[y<0.] = 1.
        if model=='Ironvale' and obj.name.startswith('Rear guards'):
            # On the truck the lamp buckets sit in an independent bolted
            # transverse bar. Retain the centre plate and kink the outer stay.
            guard = x< -2.72
            world[guard] = np.column_stack((x,y,z))[guard]
            lamps = guard&(y<-.49)&(y>-1.11)&(x< -3.031)&(z>.454)
            world[lamps,0] -= .034*crush
            world[lamps,2] += (y[lamps]+.49)*crush*.43
        if model in ('Ironvale','Kessel','Boreal'):
            # Fold the rubber guard rearward from the upper fixing strap.
            flap = (x< -2.37)&(x> -2.48)&(y<-.72)&(z<.38)
            curl = np.clip((.38-z[flap])/.26,0.,1.)*(crush/.30)
            world[flap,0] -= .195*curl
            world[flap,2] += .119*curl
        # A crushed diffuser can drag at ground level. Do not bend it through the floor.
        floor = .058 if model in ('M2','Mirage') else .008
        world[:,2] = np.maximum(world[:,2],np.minimum(z,floor))
        # Keep the compressed valance out of the swept rear tyre section.
        close = (w>0)&(abs(y-hub[1])<.58*radius)&(abs(z-hub[2])<radius+.02)
        limit = hub[0]-np.sqrt(np.maximum(0.,(radius+.018)**2-(world[:,2]-hub[2])**2))
        if model=='FunCup' and crush==.30 and obj.name.startswith('Engine bay shoulder '):
            # Leave room for a retained, straight wheel at full jounce.
            # The liner spans the tread with one chord between inner and
            # outer returns. Limit the fold at both ends of that chord.
            band = (w>0)&(x<hub[0]-.21)&(z>hub[2])&(z<hub[2]+.22)
            close |= band
            limit[band] -= .004
        world[close,0] = np.minimum(world[close,0],np.maximum(x[close],limit[close]))
        if model in ('Clio','M2','FunCup'):
            # A wheel can hang below ride height after clearing a crest.
            # Keep the compressed rear lip clear along its full lower edge.
            edge = (x<hub[0]-.218)&(y<-.49)&(z<hub[2]+.051)
            if model=='FunCup' and obj.name=='Aerofoil, wing stays and engine bay':
                edge &= z>.18  # preserve the load-bearing diffuser vanes
            lower = hub[0]-radius-.019
            world[edge,0] = np.minimum(world[edge,0],lower+.092*(x[edge]-lower))
        if model in ('Kessel','Boreal'):
            # Long vertical returns can bridge the tyre between their two
            # clear endpoints. Keep the whole forward edge behind the tread.
            edge = (x< -2.35)&(y<-.60)&(z>.15)&(z<1.10)
            world[edge,0] = np.minimum(world[edge,0],-2.36+.19*(x[edge]+2.35))
        if model in ('Volante','Mirage'):
            # Keep the long return of each rear wheel house outside the
            # tyre, including the edge spanning both sides of axle height.
            edge = (x< -1.72)&(y<-.51)&(z>.145)&(z<.59)
            world[edge,0] = np.minimum(world[edge,0],-1.742+.15*(x[edge]+1.72))
        if obj.name in ('ClioCup Body','M2CS Body'):
            # Resist the fold along the trailing return where a straight
            # tyre can still rise to full bump under a damaged quarter.
            trailing = (x>hub[0]-.48)&(x<hub[0]-.145)&(y<-.56)&(z>.28)&(z<.74)
            bend = np.clip((z[trailing]-.28)/.123,0.,1.)*np.clip((.74-z[trailing])/.148,0.,1.)
            bend *= np.clip((x[trailing]-hub[0]+.48)/.115,0.,1.)
            bend *= np.clip((hub[0]-.145-x[trailing])/.092,0.,1.)
            world[trailing,0] -= (.025 if model=='Clio' else .014)*bend*(crush/.30)
        if crush==.30 and obj.name in ('ClioCup Body','M2CS Body'):
            # The retained rear wheel travels forward on the bent link.
            # Fold the leading arch return into the sill, easing the bend
            # out before the arch crown and the undisturbed door panel.
            dx = x-hub[0]
            lip = (dx>.095)&(dx<.52)&(y<-.56)&(z>.094)&(z<.778)
            fade = np.clip((dx[lip]-.095)/.11,0.,1.)*np.clip((.52-dx[lip])/.135,0.,1.)
            fade *= np.clip((z[lip]-.094)/.092,0.,1.)*np.clip((.778-z[lip])/.116,0.,1.)
            world[lip,0] += (.039 if model=='Clio' else .043)*fade
            w[lip] = 1.
        if model in ('Volante','Mirage') and crush==.30 and obj.name.startswith(('Rolled arch lip ','Shaped wing ')):
            # The retained rear hub toes forward as its trailing link folds.
            # Carry the front lip, liner and rivets together into the sill,
            # tapering to zero before the outer wing's crown and foot.
            lip = (x>hub[0]+.221)&(x<-.878)&(y<-.56)&(z>.173)&(z<.706)
            fade = np.clip((x[lip]-hub[0]-.221)/.096,0.,1.)
            fade *= np.clip((-.878-x[lip])/.075,0.,1.)
            fade *= np.clip((z[lip]-.173)/.092,0.,1.)*np.clip((.706-z[lip])/.148,0.,1.)
            world[lip,0] += .026*fade
            w[lip] = 1.
            # The folded return must also clear the top of a straight
            # wheel on full bump, behind the trailing edge of the tread.
            return_band = (x>hub[0]-.46)&(x<hub[0]-.22)&(y<-.56)
            rise = np.clip((z[return_band]-.40)/.12,0.,1.)*np.clip((.755-z[return_band])/.13,0.,1.)
            rise *= np.clip((x[return_band]-hub[0]+.46)/.055,0.,1.)
            rise *= np.clip((hub[0]-.22-x[return_band])/.052,0.,1.)
            world[return_band,2] += .017*rise
        if model in ('Kessel','Boreal'):
            # The rolled hoop is tied to the chassis stays. The bent beam
            # can shear the trailing corner but cannot push the full hoop
            # through a loaded tyre. Allow the front fixing to lift and
            # slide forward with the toed-in retained axle.
            if obj.name.startswith('Wheel brow '):
                hoop = (x>hub[0]-.615)&(y<-.69)&(z>.46)
                lift = np.clip((z[hoop]-.46)/.34,0.,1.)*(crush/.30)
                fore = np.clip((x[hoop]-hub[0])/.31,0.,1.)
                world[hoop,0] = x[hoop]+.034*fore*lift
                world[hoop,2] = z[hoop]+.045*lift
                w[hoop] = 1.
        inverse = np.linalg.inv(matrix)
        local = world@inverse[:3,:3].T+inverse[:3,3]
        coords[w>0] = local[w>0]
        mesh.vertices.foreach_set('co',coords.ravel())
        mesh.update()
        slots = {i for i,mat in enumerate(mesh.materials) if mat and mat.name in
                 ('Body paint','Team accents','Gunmetal','Fibre and seals','TrackLab | Midnight indigo pearl')}
        if slots:
            patches.append((obj,slots))
    if not patches:
        raise ValueError(f'No rear surface on {model}')
    tear = run_path(str(Path(__file__).with_name('race_tear.py')))
    out = Vector((-1.,-.37,.21)).normalized()
    best = None
    focus = Vector(target)+(Vector((crush*.71,0.,0.)))
    for obj,slots in patches:
        for face in obj.data.polygons:
            if face.material_index not in slots or face.area<.000012:
                continue
            p = obj.matrix_world @ face.center
            if p.y>-.14 or p.x>hub[0]:
                continue
            n = (obj.matrix_world.to_3x3()@face.normal).normalized()
            score = (p-focus).length-.13*abs(n.dot(out))
            if best is None or score<best[0]:
                best = (score,obj,slots,p,n if n.dot(out)>0 else -n)
    if not best:
        raise ValueError(f'Missing rear impact location on {model}')
    _,obj,slots,p,n = best
    direction = Vector((.1,-.95,.31)) if abs(n.y)<.8 else Vector((-1.,0.,.28))
    size = crush/.30
    edges = tear['_split'](obj,slots,p,n,direction,.14+.14*size,.09+.053*size,size,92)
    count = tear['_rub'](scene,patches,p,out,direction,.34+.21*size,.061+.068*size,'Body',128)
    print('RACE_REAR',model,crush,obj.name,'split',edges,'rubber',count,flush=True)


def halves(faces,axis):
    """Clip each crossing triangle once, sharing interpolated positions and normals."""
    d = faces[:,:,axis]
    lo,hi = d.min(axis=1),d.max(axis=1)
    # Coplanar faces belong to the positive half just once.
    cuts = faces[(lo<0)&(hi>0)]
    negative,positive = [faces[(hi<=0)&(lo<0)]],[faces[lo>=0]]
    for sign,one,two in ((1,positive,negative),(-1,negative,positive)):
        if not len(cuts):
            break
        inside = cuts[:,:,axis]*sign>0
        # Assign vertices lying on the cut to the second half in the 1+1 case.
        single = inside.sum(axis=1)==1
        if sign==-1:
            single &= ~(cuts[:,:,axis]==0).any(axis=1)
        region = cuts[single]
        if not len(region):
            continue
        first = inside[single].argmax(axis=1)
        a,b,c = [region[np.arange(len(first)),(first+k)%3].astype(float) for k in range(3)]
        def cross(v):
            t = a[:,axis]/(a[:,axis]-v[:,axis])
            q = a+t[:,None]*(v-a)
            q[:,axis] = 0.
            n = np.linalg.norm(q[:,3:],axis=1,keepdims=True)
            q[:,3:] = np.where(n>1.e-6,q[:,3:]/np.maximum(n,1.e-6),a[:,3:])
            return q
        u,v = cross(b),cross(c)
        one.append(np.stack((a,u,v),axis=1).astype(np.float32))
        two.append(np.stack((u,b,c),axis=1).astype(np.float32))
        two.append(np.stack((u,c,v),axis=1).astype(np.float32))
    def combine(chunks):
        if len(chunks)==1:
            return chunks[0]
        clipped = np.concatenate(chunks[1:])
        a,b,c = clipped[:,:,:3].astype(float).transpose(1,0,2)
        good = np.linalg.norm(np.cross(b-a,c-a),axis=1)>1.e-12
        return np.concatenate([chunks[0],clipped[good]])
    return combine(negative),combine(positive)


def divide(groups,sides):
    parts = {axle+side:defaultdict(list) for axle in 'FR' for side in sides}
    for material,chunks in groups.items():
        for axle,section in zip('RF',halves(np.concatenate(chunks),0)):
            if not len(section):
                continue
            for side,piece in zip('LR',halves(section,2)):
                if side in sides and len(piece):
                    parts[axle+side][material].append(piece)
    return parts


def register_border(store,part,pieces,damaged):
    """Reuse the actual cut strip at every interface, with its split normals.

    The artist may have used subdivision or a bevel. Its final triangulation
    can depend on the neighbouring pose or winding even on a locked boundary.
    Cache only triangles that touch a cut and leave the rest of the skin local.
    """
    base = store.setdefault(part,{})
    for key,chunks in list(pieces.items()):
        faces = np.concatenate(chunks)
        edge = ((abs(faces[:,:,0])<1e-6)|(abs(faces[:,:,2])<1e-6)).any(axis=1)
        if not damaged:
            if edge.any():
                base[key] = faces[edge].copy()
        elif edge.any():
            if edge.all():
                del pieces[key]
            else:
                pieces[key] = [faces[~edge]]
    if damaged:
        for key,border in base.items():
            pieces[key].append(border)

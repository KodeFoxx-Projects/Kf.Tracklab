"""Fitted competition wipers. Model dimensions and pressure rails in metres."""
from pathlib import Path
import numpy as np

# Mount references on front glazing (base and header x/z), spindle y/station,
# inner/outer rubber radii and sweep in degrees. Split butterfly arms keep
# independent left and right rails off centre posts and header strips.
SPECS = {
    'Ironvale': (1.138,1.680,.862,2.386, .070,.070,.075,.485,3,83),
    'FunCup': (.754,.857,.355,1.361, .053,.064,.067,.361,3,84),
    'Ridgeback': (.987,2.415,.607,3.259, .052,.100,.080,.704,3,89),
    'Clio': (.968,.835,.291,1.359, .071,.064,.074,.535,3,84),
    'M2': (.733,.859,.089,1.296, .071,.065,.070,.500,3,84),
    'Apex': (.904,1.457,.426,2.056, .064,.074,.074,.481,3,82),
    'Kessel': (2.814,1.370,2.507,2.355, .078,.084,.085,.670,4,83),
    'Boreal': (2.609,1.256,1.438,2.532, .072,.120,.09,.799,6,84),
    'Volante': (.850,.831,.308,1.274, .065,.063,.071,.427,4,84),
    'Aster': (1.099,.510,.113,.923, 0,.108,.216,.675,78,102),
    'Mirage': (1.186,.512,.222,1.061, 0,.129,.124,.794,67,113),
}
OFFROAD = {
    'Nightjar':(.405,3.206), 'Breakwater':(.495,3.096), 'Firewatch':(.725,3.316),
    'Copperhead':(.345,3.136), 'Icebreaker':(.695,3.276), 'Sandcat':(.455,3.186),
    'Thunderhead':(.355,3.086), 'Sawtooth':(.775,3.326), 'WildComet':(.415,3.116),
}
for name,(x,z) in OFFROAD.items():
    height = np.hypot(.998-x,z-2.437)
    SPECS[name] = (.998,2.437,x,z, .044,.087,.069,height*.695-.095,3,89)


class Screen:
    """Frontmost actual glass triangle in a windshield-aligned projection."""
    def __init__(self, triangles, spec):
        x,z,xt,zt = spec[:4]
        self.origin = np.array([x,0,z])
        up = np.array([xt-x,0,zt-z])
        up /= np.linalg.norm(up)
        self.axes = np.array([[0,1,0],up,np.cross([0,1,0],up)])
        tri = (triangles-self.origin) @ self.axes.T
        tri = tri[(tri[:,:,2].max(axis=1)>-.18) & (tri[:,:,1].min(axis=1)<spec[5]+spec[7]+.05)]
        a,b,c = tri.transpose(1,0,2)
        b,c = b-a,c-a
        det = b[:,0]*c[:,1]-b[:,1]*c[:,0]
        ok = abs(det)>1e-10
        self.a,self.b,self.c,self.det = a[ok],b[ok],c[ok],det[ok]

    def height(self, points):
        a,b,c,det = self.a,self.b,self.c,self.det
        uv = points[...,:2].reshape(-1,2)
        h = np.empty(len(uv))
        for i in range(0,len(uv),128):
            delta = uv[i:i+128,None,:]-a[:,:2]
            x,y = delta[...,0],delta[...,1]
            u = (x*c[:,1]-y*c[:,0])/det
            v = (y*b[:,0]-x*b[:,1])/det
            inside = (u>=-1e-7)&(v>=-1e-7)&(u+v<=1.0000001)
            h[i:i+128] = np.where(inside,a[:,2]+u*b[:,2]+v*c[:,2],-np.inf).max(axis=1)
        if not np.all(np.isfinite(h)):
            raise ValueError('Blade outside the front glazing')
        return h.reshape(points.shape[:-1])


def fit(screen, spec, sign):
    """Fit a single curved rail, pivoted at a fixed spindle, to all poses."""
    offset,station,inner,outer,park,stop = spec[4:]
    base = np.array([sign*offset,station,0.])
    base[2] = screen.height(base)
    phase = np.deg2rad(np.linspace(park,stop,17))
    direction = np.stack((np.cos(phase)*sign,np.sin(phase),np.zeros_like(phase)),axis=1)
    r = np.linspace(inner,outer,17)
    surface = screen.height(base+direction[:,None,:]*r[None,:,None])-base[2]
    # The spring spine is curved, but the assembly stays rigid through the stroke.
    bow = surface.mean(axis=0)
    bow -= r*(bow@r)/(r@r)
    slope = (surface-bow)@(r-r.mean())/np.sum((r-r.mean())**2)
    lift = (surface-bow-slope[:,None]*r).mean(axis=1)
    for _ in range(5):
        length = np.hypot(1.,slope)
        radial = (direction+slope[:,None]*[0,0,1])/length[:,None]
        side = np.cross([0,0,1],direction)
        normal = np.cross(radial,side)
        edge = base+lift[:,None,None]*[0,0,1]+radial[:,None,:]*r[None,:,None]+normal[:,None,:]*bow[None,:,None]
        error = screen.height(edge)-edge[:,:,2]
        adjust = (error[:,-1]-error[:,0])/(outer-inner)
        slope += adjust
        lift += (error-adjust[:,None]*r).max(axis=1)+.00085
        if _==0:
            bow += .5*(error.min(axis=0)+error.max(axis=0))
    frames = np.stack((radial,side,normal),axis=2)
    bases = screen.origin+(base+lift[:,None]*[0,0,1])@screen.axes
    return bases,screen.axes.T@frames, r,bow

def glass(scene):
    for obj in scene.objects:
        if obj.type!='MESH' or obj.get('race_part','Body')!='Body':
            continue
        mesh = obj.data
        slots = {i for i,m in enumerate(mesh.materials) if m and m.name=='Solar glazing'}
        if slots:
            for t in mesh.loop_triangles:
                if t.material_index in slots:
                    yield [tuple(obj.matrix_world @ mesh.vertices[j].co) for j in t.vertices]


def assembly(scene, name, pose):
    from runpy import run_path
    import bpy
    Part = run_path(str(Path(__file__).with_name('race_parts.py')))['Part']
    p = Part('Swept pressure arm | '+name,name)
    black = bpy.data.materials['Fibre and seals']
    metal = bpy.data.materials['Gunmetal']
    bases,frames,r,bow = pose
    spindle = bases[0]
    axis,cross,normal = frames[0].T
    def point(d,y,z):
        return spindle+d*axis+y*cross+z*normal

    # Moulded contact lip and a separate, tapered metal spring cap.
    lip = [(-.00075,0),(.00075,0),(.0038,.005),(.0038,.0068),(-.0038,.0068),(-.0038,.005)]
    cap = [(-.006,.006),(.006,.006),(.006,.009),(.002,.013),(-.004,.012),(-.006,.010)]
    for profile,finish in ((lip,black),(cap,metal)):
        p.loft([[point(d,y,b+z) for y,z in profile] for d,b in zip(r,bow)],finish,smooth=False)
    # A sprung socket, retaining nut, two-stage stamped arm and cantilever clip.
    p.turn(spindle,normal,[(-.015,.009),(.010,.012),(.011,.013),(.017,.013),(.019,.011)],black,16)
    p.turn(spindle,normal,[(.018,.007),(.022,.007),(.023,.005)],metal,6,smooth=False)
    mid = r[8]
    def rail(rows,height,finish):
        section = [(-1.,0),(1.,0),(1.,.72),(.72,1.),(-.72,1.),(-1.,.72)]
        p.loft([[point(d,w*y,h+z*height) for y,z in section] for d,w,h in rows],finish,smooth=False)
    rail([(.005,.010,.012),(.046,.010,.019),(.09,.007,.023),
          (.65*mid,.005,.025+bow[6]),(mid,.005,.018+bow[8])],.007,metal)
    rail([(r[j],.004,bow[j]+.010+.006*(1-abs(j-8)/5)) for j in (3,6,8,10,13)],.004,metal)
    rail([(mid+t,.008,bow[8]+.010) for t in (-.016,.016)],.015,black)
    p.rod(point(mid,-.009,bow[8]+.018),point(mid,.009,bow[8]+.018),.003,metal,8)
    p.link(scene)


def record(model,name,pose):
    from mathutils import Matrix
    bases,frames,r,bow = pose
    def vec(v):
        return 'FVector('+','.join(f'{x*100:.6f}' for x in v)+')'
    lines = [f'    {{TEXT("{model}"),TEXT("{name}"),{{']
    for pos,m in zip(bases,frames):
        q = Matrix(m @ frames[0].T).to_quaternion().normalized()
        quat = ','.join(f'{v:.9f}' for v in (q.x,q.y,q.z,q.w))
        lines.append('        {FQuat('+quat+'),'+vec(pos)+'},')
    lines.append('    },{')
    for d,b in zip(r[::2],bow[::2]):
        lines.append('        '+vec(frames[0] @ [d,0,b])+',')
    return '\n'.join(lines+['    }},'])


def build(scene,model,rows=None):
    spec = SPECS[model]
    screen = Screen(np.array(list(glass(scene))),spec)
    pivots = {}
    for sign,name in ((-1,'Wiper'),(1,'WiperR')):
        if sign>0 and not spec[4]:
            break
        pose = fit(screen,spec,sign)
        assembly(scene,name,pose)
        pivots[name] = tuple(pose[0][0])
        if rows is not None:
            rows.append(record(model,name,pose))
    return pivots


def table(rows):
    return """// Generated by tools/blender/race_wipers.py. Do not edit by hand.
// Spindle keys are chassis-space cm. Edge samples are relative to the park spindle.
#pragma once
namespace TrackLab::FleetWipers
{
struct FKey { FQuat Rotation; FVector Position; };
struct FBlade { const TCHAR* Car; const TCHAR* Part; FKey Keys[17]; FVector Edge[9]; };
inline const FBlade Blades[] = {
"""+'\n'.join(rows)+"\n};\n}\n"


if __name__=='__main__':
    # blender -b --factory-startup --disable-autoexec --python-exit-code 1
    #    -P tools/blender/race_wipers.py -- Unreal/Source/TrackLab/FleetWipers.inl
    import bpy,sys
    from runpy import run_path
    if not bpy.app.background:
        raise RuntimeError('Only run in a fresh background session')
    output = Path(sys.argv[sys.argv.index('--')+1])
    components = run_path(str(Path(__file__).with_name('race_export.py')))['components']
    rows = []
    for model in SPECS:
        components(model,0,quadrants=True,blade_rows=rows)
    output.write_text(table(rows),encoding='utf-8',newline='\n')

"""Load offline race meshes through an isolated Unreal Editor commandlet.

Set UE_ROOT, build TrackLabEditor, then run python -B tools/unreal/import_racer.py GT.
Only generated content in /Game/Inspection/Racers is targeted.
"""
import argparse
from contextlib import ExitStack, contextmanager
import csv
import json
import os
import re
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / 'Unreal' / 'TrackLab.uproject'
QUARTERS = os.environ.get('TRACKLAB_IMPORT_QUARTERS')=='1'
STAGE = ROOT / '.tools' / ('racers-quarters' if QUARTERS else 'racers')
MODELS = ('GT','Ironvale','FunCup','Vela','Ridgeback','Clio','M2','Apex','Kessel','Boreal',
          'Montier','Aster','Volante','Mirage','Nightjar','Breakwater','Firewatch','Copperhead',
          'Icebreaker','Sandcat','Thunderhead','Sawtooth','WildComet','Brands','Pits','Wildlife','Crew','Flatbed')


def paint_skin(path):
    """Check every TLPS grid before the commandlet replaces a working import."""
    data = path.read_bytes()
    if data[:8] != struct.pack('<4sHH',b'TLPS',1,24):
        raise ValueError(f'Invalid race paint header in {path.name}')
    offset = 8
    for corner in range(4):
        for pose in range(3):
            for face in (corner//2,2+corner%2):
                if offset+12 > len(data):
                    raise ValueError('Truncated race paint grid')
                c,p,f,pitch,u,z,width,height = struct.unpack_from('<BBBBhhHH',data,offset)
                if ((c,p,f,pitch) != (corner,pose,face,15) or bool(width)!=bool(height)
                        or width>512 or height>512 or u%pitch or z%pitch):
                    raise ValueError('Invalid race paint grid')
                offset += 12+width*height*4
    if offset != len(data):
        raise ValueError('Race paint length mismatch')
    return data


def verify_skins(racers):
    """Validate the actual files staged as UFS, including stray profiles."""
    expected = set()
    for pivots in racers.rglob('pivots.csv'):
        with pivots.open(encoding='utf-8-sig', newline='') as stream:
            parts = {row[0] for row in csv.reader(stream) if row}
        if 'BodyFL' not in parts:
            continue
        if pivots.parent.parent != racers or pivots.parent.name not in MODELS[:23]:
            raise ValueError('Unexpected vehicle directory')
        # Legacy imports can have valid paint grids but an immovable blade
        # baked into the body. A second cockpit blade would show over it.
        car = pivots.parent.name
        expected_blades = set()
        if car not in ('Vela', 'Montier'):
            expected_blades.add('Wiper')
            if car not in ('GT', 'Aster', 'Mirage'):
                expected_blades.add('WiperR')
        if parts.intersection({'ParkedWipers', 'Wiper', 'WiperR'}) != expected_blades:
            raise ValueError(f'Re-export and import the physical wipers for {car}.')
        # A previous export can have valid paint and blades but an empty
        # cockpit, or a helmet baked into the body that blocks the driver view.
        required = expected_blades.copy()
        if car in ('GT', 'FunCup', 'Kessel', 'Ironvale', 'Boreal', 'Vela', 'Montier',
                   'Ridgeback', 'Nightjar', 'Breakwater', 'Firewatch', 'Copperhead',
                   'Icebreaker', 'Sandcat', 'Thunderhead', 'Sawtooth', 'WildComet'):
            required.update(('Driver', 'DriverHead', 'Steering', 'UpperL', 'UpperR', 'ForeL', 'ForeR'))
        for part in sorted(required):
            if part not in parts or not (pivots.parent / 'StaticMeshes' / (part + '.uasset')).is_file():
                raise ValueError(f'Missing {part} on {car}. Re-export and import the vehicle.')
        expected.add(pivots.with_name('paint.skin'))
    actual = set(racers.rglob('*.skin'))
    if expected != actual:
        raise ValueError('Missing or stray vehicle paint profiles. Reimport the affected models.')
    for path in expected:
        if path.resolve() != path:
            raise ValueError('Unexpected paint profile location')
        paint_skin(path)
    print(f'Checked {len(expected)} packaged paint profiles')


def rename_generated(source,destination):
    """Wait for Windows to release commandlet package handles after exit."""
    for attempt in range(11):
        try:
            return source.rename(destination)
        except PermissionError:
            if attempt==10:
                raise
            time.sleep(.5)


@contextmanager
def fresh_import(model):
    """Interchange preserves obsolete material slots across in-place reimports.

    Stage only this tool's disposable content on the same volume. Keep the
    last working import available until the new commandlet has fully exited.
    """
    folder = PROJECT.parent/'Content/Inspection/Racers'/model
    if model not in MODELS or folder.resolve()!=folder or STAGE.resolve()!=STAGE:
        raise ValueError('Unexpected import location')
    if not (STAGE/(model+'.glb')).is_file() or not (STAGE/(model+'.json')).is_file():
        raise FileNotFoundError('Run the Blender race exporter first')
    skin = paint_skin(STAGE/(model+'.skin')) if QUARTERS else None
    if folder.exists():
        if not (folder/'pivots.csv').is_file():
            raise RuntimeError(f'Unrecognised or partial import at {folder}')
        for item in folder.rglob('*'):
            if item.resolve()!=item or (item.is_file() and item not in (folder/'pivots.csv',folder/'paint.skin') and
                   (item.parent.name not in ('Materials','StaticMeshes','Textures') or item.suffix!='.uasset')):
                raise RuntimeError(f'Unexpected file in generated directory: {item}')
    staging = Path(tempfile.mkdtemp(prefix=model+'-stage-',dir=STAGE))
    backup = staging/'previous'
    if folder.exists():
        rename_generated(folder,backup)
    try:
        yield
        if not (folder/'pivots.csv').is_file():
            raise RuntimeError('No verified pivot manifest')
        if skin is not None and (folder/'paint.skin').read_bytes()!=skin:
            raise RuntimeError('Unverified race paint import')
    except BaseException:
        # If a file is locked, preserve both copies for inspection.
        if folder.exists():
            rename_generated(folder,staging/'partial')
        if backup.exists():
            rename_generated(backup,folder)
        raise
    if staging.resolve().parent == STAGE and staging.name.startswith(model+'-stage-'):
        shutil.rmtree(staging)


def mesh_detail(u,mesh):
    """Keep fine vehicle components and grass blades. Preserve the canopy on SM5."""
    # Mutating a nested live struct rebuilds the entire canopy on every field.
    nanite = mesh.get_editor_property('nanite_settings').copy()
    if not nanite.get_editor_property('enabled'):
        return
    nanite.set_editor_property('enabled',False)
    print('RACE_DETAIL',mesh.get_name(),flush=True)
    mesh.set_editor_property('nanite_settings',nanite)
    if mesh.get_editor_property('nanite_settings').get_editor_property('enabled'):
        raise RuntimeError('Unexpected simplification on '+mesh.get_name())
    if not u.EditorAssetLibrary.save_loaded_asset(mesh,False):
        raise RuntimeError('Could not save '+mesh.get_path_name())


def instance_materials(u,model,meshes):
    """Compile ISM permutations on local instances without touching engine parents."""
    if model not in ('Brands','Pits'):
        return
    usage = u.MaterialUsage
    editing = u.MaterialEditingLibrary
    flags = {}
    for mesh in meshes:
        nanite = mesh.get_editor_property('nanite_settings').get_editor_property('enabled')
        for i in range(len(mesh.get_editor_property('static_materials'))):
            material = mesh.get_material(i)
            if not isinstance(material,u.MaterialInstanceConstant) or not material.get_path_name().startswith(
                    '/Game/Inspection/Racers/'+model+'/Materials/'):
                raise RuntimeError('Expected generated material on '+mesh.get_name())
            required = flags.setdefault(material,{usage.MATUSAGE_INSTANCED_STATIC_MESHES})
            if nanite:
                required.add(usage.MATUSAGE_NANITE)
    for material,required in flags.items():
        for flag in required:
            editing.set_material_usage_override(material,flag,True,True)
            if not editing.has_material_usage(material,flag):
                raise RuntimeError(f'Cannot use {material.get_name()} with {flag}')
        if not u.EditorAssetLibrary.save_loaded_asset(material,False):
            raise RuntimeError('Could not save '+material.get_path_name())
        print('RACE_USAGE',material.get_name(),len(required),flush=True)


def canopy_material(u,meshes):
    """Keep the original CC0 Poly Haven Tree Small 02 atlas and the sprig card UVs."""
    root = '/Game/Inspection/Racers/Brands'
    assets = u.EditorAssetLibrary
    edit = u.MaterialEditingLibrary
    props = u.MaterialProperty
    tree = next(m for m in meshes if m.get_name()=='Tree')
    slot, = [i for i in range(len(tree.get_editor_property('static_materials')))
             if tree.get_material(i).get_name()=='tree_small_02_leaves']
    tex = assets.load_asset(root+'/Textures/tree_small_02_leaves_diff-tree_small_02_leaves_alpha')
    clip = .41
    tex.set_editor_property('srgb',True)
    tex.set_editor_property('mip_gen_settings',u.TextureMipGenSettings.TMGS_SIMPLE_AVERAGE)
    tex.set_editor_property('alpha_coverage_thresholds',u.Vector4(0.,0.,0.,clip))
    tex.set_editor_property('do_scale_mips_for_alpha_coverage',True)
    if not assets.save_loaded_asset(tex,False):
        raise RuntimeError('Cannot save canopy coverage settings')
    material = u.AssetToolsHelpers.get_asset_tools().create_asset(
        'Canopy',root+'/Materials',u.Material,u.MaterialFactoryNew())
    material.set_editor_property('two_sided',True)
    material.set_editor_property('blend_mode',u.BlendMode.BLEND_MASKED)
    material.set_editor_property('opacity_mask_clip_value',clip)
    material.set_editor_property('shading_model',u.MaterialShadingModel.MSM_TWO_SIDED_FOLIAGE)
    material.set_editor_property('max_world_position_offset_displacement',3.)

    def node(kind,x,y,**parameters):
        expr = edit.create_material_expression(material,kind,x,y)
        for field,value in parameters.items():
            expr.set_editor_property(field,value)
        return expr

    def output(expr,prop,port=''):
        if not edit.connect_material_property(expr,port,prop):
            raise RuntimeError(f'Cannot connect canopy {prop}')

    def custom(code,y,**sources):
        pins = []
        for key in sources:
            pin = u.CustomInput()
            pin.set_editor_property('input_name',key)
            pins.append(pin)
        result = node(u.MaterialExpressionCustom,-530,y,code=code,inputs=pins,
                      output_type=u.CustomMaterialOutputType.CMOT_FLOAT3)
        for key,source in sources.items():
            if not edit.connect_material_expressions(source,'',result,key):
                raise RuntimeError(f'Cannot connect canopy input {key}')
        return result

    atlas = node(u.MaterialExpressionTextureSample,-940,-510,texture=tex)
    output(atlas,props.MP_OPACITY_MASK,'A')
    # Keep veins visible. Restrict achromatic highlights and the flash of
    # flat cards seen from above when the sun is behind the chase camera.
    tint = custom("""
float3 src = Sprig.rgb;
float lum = dot(src,float3(.21,.72,.07));
float3 green = lerp(float3(.55,.74,.5),float3(.97,1.04,.82),Seed);
return clamp(lerp(src,lum*float3(.60,1.08,.29),.56)*green,
             float3(.006,.017,.003),float3(.113,.218,.065));
""",-480,Sprig=atlas,Seed=node(u.MaterialExpressionPerInstanceRandom,-940,-180))
    output(tint,props.MP_BASE_COLOR)
    transmission = node(u.MaterialExpressionMultiply,-290,-300,const_b=.32)
    if not edit.connect_material_expressions(tint,'',transmission,'A'):
        raise RuntimeError('Cannot connect leaf transmission')
    output(transmission,props.MP_SUBSURFACE_COLOR)
    output(node(u.MaterialExpressionConstant,-320,-100,r=.86),props.MP_ROUGHNESS)
    output(node(u.MaterialExpressionConstant,-320,20,r=.09),props.MP_SPECULAR)
    # Use the dry gust frequencies and direction from TrackLabEffects. Spatial
    # phase keeps adjacent sprig vertices together. Units returned are cm.
    wind = custom("""
float3 delta = BranchXYZ - EyeXYZ;
float d2 = dot(delta,delta);
[branch] if (d2 >= 9500.*9500.) return float3(0,0,0);
float3 p = .01*BranchXYZ;
float2 gust = float2(1.31+.64*sin(.73*ClockS),2.12+.78*sin(1.14*ClockS));
float wave = .60*sin(1.55*ClockS-dot(p.xy,float2(.46,.61)))
           + .18*sin(4.4*ClockS-dot(p,float3(1.6,2.,-.8)));
return (1.-smoothstep(4200.,9500.,sqrt(d2)))*float3(gust,.31)*wave;
""",250,BranchXYZ=node(u.MaterialExpressionWorldPosition,-940,130),
                  EyeXYZ=node(u.MaterialExpressionCameraPositionWS,-940,300),
                  ClockS=node(u.MaterialExpressionTime,-940,470))
    output(wind,props.MP_WORLD_POSITION_OFFSET)
    usage = u.MaterialUsage.MATUSAGE_INSTANCED_STATIC_MESHES
    edit.set_base_material_usage(material,usage,True)
    edit.recompile_material(material)
    if not edit.has_material_usage(material,usage) or not assets.save_loaded_asset(material,False):
        raise RuntimeError('Cannot save instanced canopy')
    tree.set_material(slot,material)
    if tree.get_material(slot)!=material or not assets.save_loaded_asset(tree,False):
        raise RuntimeError('Cannot attach canopy')
    print('RACE_CANOPY',slot,material.get_path_name(),tex.get_editor_property('alpha_coverage_thresholds'),flush=True)


def load_vehicle(u, model):
    if model not in MODELS:
        raise ValueError(model)
    directory = '/Game/Inspection/Racers'
    source = STAGE / (model+'.glb')
    if not source.is_file():
        raise FileNotFoundError(source)
    parts = json.loads(source.with_suffix('.json').read_text(encoding='utf-8'))
    if QUARTERS:
        panels = {prefix+'Body'+corner for prefix in ('','Hurt','Wreck')
                  for corner in ('FL','FR','RL','RR')}
        extra = {'HurtCornerR','HurtLampR','HurtLipR'}
        if not (panels|extra).issubset(parts) or {'Body','HurtBody','WreckBody'}.intersection(parts):
            raise RuntimeError(f'Incomplete quarter export for {model}')
        if any(parts[n]['pivot'] != [0,0,0] for n in panels):
            raise RuntimeError(f'Nonzero quarter pivot in {model}')
    task = u.AssetImportTask()
    task.filename = str(source)
    task.destination_path = directory
    task.automated = True
    task.save = True
    task.replace_existing = False
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    meshes = [m for m in task.get_objects() if isinstance(m,u.StaticMesh)]
    expected = {f'{directory}/{model}/StaticMeshes/{n}.{n}' for n in parts}
    actual = {mesh.get_path_name() for mesh in meshes}
    if actual != expected:
        raise RuntimeError(f'Part mismatch {expected-actual} unexpected {actual-expected}')
    for mesh in meshes:
        if not mesh.get_name().startswith('Rock'):
            mesh_detail(u,mesh)
        box = mesh.get_bounding_box()
        spec = parts[mesh.get_name()]
        for bound in ('min','max'):
            vertex = getattr(box,bound)
            error = max(abs(a-b) for a,b in zip(spec[bound],(vertex.x,vertex.y,vertex.z)))
            if error>.05:
                raise RuntimeError(f'{mesh.get_name()} {bound} offset by {error} cm')
        slots = mesh.get_editor_property('static_materials')
        if len(slots) != spec['slots'] or any(not mesh.get_material(i) for i in range(len(slots))):
            raise RuntimeError(f'Missing materials on {mesh.get_path_name()}')
        print('RACE_MESH',mesh.get_name(),len(slots),'materials',flush=True)
    instance_materials(u,model,meshes)
    if model=='Brands':
        canopy_material(u,meshes)
    out = PROJECT.parent/'Content/Inspection/Racers'/model/'pivots.csv'
    with out.with_suffix('.tmp').open('w',encoding='utf-8',newline='') as stream:
        writer = csv.writer(stream,lineterminator='\n')
        for name,spec in parts.items():
            writer.writerow([name,*spec['pivot']])
    out.with_suffix('.tmp').replace(out)
    if QUARTERS:
        (out.parent/'paint.skin').write_bytes(paint_skin(source.with_suffix('.skin')))
    print('RACE_READY', model, len(meshes),flush=True)


def launch():
    global STAGE, QUARTERS
    parser = argparse.ArgumentParser(description=__doc__)
    if sys.argv[1:] == ['--verify-skins']:
        verify_skins(PROJECT.parent/'Content/Inspection/Racers')
        return
    parser.add_argument('models',choices=MODELS,nargs='+')
    parser.add_argument('--quarters',action='store_true',help='Use the independent damage study GLBs')
    args = parser.parse_args()
    models = list(dict.fromkeys(args.models))
    QUARTERS = args.quarters
    if QUARTERS and set(models).intersection(('Brands','Pits','Wildlife','Crew','Flatbed')):
        parser.error('Only race vehicles have body quarters')
    STAGE = ROOT/'.tools'/('racers-quarters' if QUARTERS else 'racers')
    if not os.environ.get('UE_ROOT'):
        parser.error('Set UE_ROOT to the installation containing Engine')
    binaries = Path(os.environ['UE_ROOT']) / 'Engine/Binaries'
    if sys.platform == 'win32':
        editor = binaries / 'Win64/UnrealEditor-Cmd.exe'
    elif sys.platform == 'darwin':
        editor = binaries / 'Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor'
    else:
        parser.error('Use the Windows or macOS Unreal build')
    # Vehicle quarters use one null-RHI commandlet. Scenery and legacy
    # imports keep their individual rendering and recovery boundaries.
    if QUARTERS:
        import_batch(editor,models)
    else:
        for model in models:
            import_batch(editor,[model])


def import_batch(editor,models):
    racers = PROJECT.parent/'Content/Inspection/Racers'
    with ExitStack() as backups:
        for model in models:
            backups.enter_context(fresh_import(model))
        specs = {m:json.loads((STAGE/(m+'.json')).read_text(encoding='utf-8')) for m in models}
        deadline = time.monotonic()+420+30*(len(models)-1)
        for attempt in range(2):
            code,lines = run_commandlet(editor,models,deadline)
            # Zen can race a preceding process on Windows. Retry only the
            # startup assertion, never a partial or failed asset operation.
            if (attempt or not zen_startup_failure(code,lines) or
                    any((racers/m).exists() for m in models)):
                break
            print('Zen startup failed before import. Retrying once in a new profile.',flush=True)
            time.sleep(3)
        ready = [match.groups() for line in lines
                 if (match:=re.search(r'\bRACE_READY\s+(\w+)\s+(\d+)\s*$',line))]
        if (code or any('LogPython: Error:' in line for line in lines) or
                ready!=[(m,str(len(specs[m]))) for m in models]):
            raise SystemExit('Import failed or incomplete. See isolated log.')
        if 'Brands' in models and (not any('RACE_CANOPY' in line for line in lines) or
                                 any('Failed to compile Material' in line and 'Canopy' in line for line in lines)):
            raise SystemExit('Canopy generation failed. See isolated log.')
        # Validate the entire batch before retiring even the first backup.
        if QUARTERS:
            for model,parts in specs.items():
                folder = racers/model
                with (folder/'pivots.csv').open(encoding='utf-8-sig',newline='') as stream:
                    rows = [[key,*map(float,xyz)] for key,*xyz in csv.reader(stream)]
                names = {path.stem for path in (folder/'StaticMeshes').glob('*.uasset')}
                if (rows!=[[k,*v['pivot']] for k,v in parts.items()] or names!=set(parts) or
                        (folder/'paint.skin').read_bytes()!=paint_skin(STAGE/(model+'.skin'))):
                    raise RuntimeError(f'Incomplete staged vehicle: {model}')


def zen_startup_failure(code,lines):
    return (code==3 and not any('RACE_' in line or 'LogPython: Error:' in line for line in lines)
            and any(re.search(r'Assertion failed: !m_IsReadOnly\s+\[File:[^\]]*[\\/]ZenServerState\.cpp\]',line)
                    for line in lines))


def run_commandlet(editor,models,deadline):
    model = ','.join(models)
    profile = Path(tempfile.mkdtemp(prefix='Tracklab-Racer-'))
    log = profile / 'Import.log'
    print('Isolated import', model, profile, flush=True)
    render = ['-RenderOffScreen','-AllowCommandletRendering'] if model=='Brands' else ['-nullrhi']
    command = [editor,PROJECT,f'-UserDir={profile}',f'-abslog={log}','-NoAnalytics',
               '-NoLiveCoding','-nop4','-nosplash','-unattended',*render,'-nosound',
               '-Multiprocess','-ModelContextProtocolPort=8194',
               '-EnablePlugins=PythonScriptPlugin','-run=pythonscript',f'-script={Path(__file__).resolve()}']
    flags = subprocess.CREATE_NO_WINDOW if sys.platform=='win32' else 0
    with (profile/'console.log').open('wb') as stream, subprocess.Popen(
            command,stdout=stream,stderr=subprocess.STDOUT,creationflags=flags,
            env={**os.environ,'TRACKLAB_IMPORT_RACER':model,'TRACKLAB_IMPORT_QUARTERS':str(int(QUARTERS))}) as proc:
        print('PID',proc.pid,editor,flush=True)
        try:
            code = proc.wait(timeout=max(0.,deadline-time.monotonic()))
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
        print('Exit',code,flush=True)
    lines = log.read_text(encoding='utf-8-sig',errors='replace').splitlines() if log.exists() else []
    for line in lines:
        if 'RACE_' in line or 'LogPython: Error:' in line:
            print(line)
    return code,lines


if os.environ.get('TRACKLAB_IMPORT_RACER'):
    import unreal
    for vehicle in os.environ['TRACKLAB_IMPORT_RACER'].split(','):
        print('RACE_BEGIN',vehicle,flush=True)
        load_vehicle(unreal,vehicle)
elif __name__ == '__main__':
    launch()

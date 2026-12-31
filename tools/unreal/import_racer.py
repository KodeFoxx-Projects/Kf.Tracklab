"""Load offline race meshes through an isolated Unreal Editor commandlet.

Set UE_ROOT, build TrackLabEditor, then run python -B tools/unreal/import_racer.py GT.
Only generated content in /Game/Inspection/Racers is targeted.
"""
import argparse
from contextlib import contextmanager
import csv
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / 'Unreal' / 'TrackLab.uproject'
STAGE = ROOT / '.tools' / 'racers'
MODELS = ('GT','Ironvale','FunCup','Vela','Ridgeback','Clio','M2','Apex','Brands','Pits')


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
    if folder.exists():
        if not (folder/'pivots.csv').is_file():
            raise RuntimeError(f'Unrecognised or partial import at {folder}')
        for item in folder.rglob('*'):
            if item.resolve()!=item or (item.is_file() and item.name!='pivots.csv' and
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


def load_vehicle(u, model):
    if model not in MODELS:
        raise ValueError(model)
    directory = '/Game/Inspection/Racers'
    source = STAGE / (model+'.glb')
    if not source.is_file():
        raise FileNotFoundError(source)
    parts = json.loads(source.with_suffix('.json').read_text(encoding='utf-8'))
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
        if not mesh.get_name().startswith(('Rock','Barrier')):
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
    out = PROJECT.parent/'Content/Inspection/Racers'/model/'pivots.csv'
    with out.with_suffix('.tmp').open('w',encoding='utf-8',newline='') as stream:
        writer = csv.writer(stream,lineterminator='\n')
        for name,spec in parts.items():
            writer.writerow([name,*spec['pivot']])
    out.with_suffix('.tmp').replace(out)
    print('RACE_READY', model, len(meshes),flush=True)


def launch():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('models',choices=MODELS,nargs='+')
    models = parser.parse_args().models
    if not os.environ.get('UE_ROOT'):
        parser.error('Set UE_ROOT to the installation containing Engine')
    binaries = Path(os.environ['UE_ROOT']) / 'Engine/Binaries'
    if sys.platform == 'win32':
        editor = binaries / 'Win64/UnrealEditor-Cmd.exe'
    elif sys.platform == 'darwin':
        editor = binaries / 'Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor'
    else:
        parser.error('Use the Windows or macOS Unreal build')
    for model in models:
        with fresh_import(model):
            run_commandlet(editor,model)


def run_commandlet(editor,model):
    profile = Path(tempfile.mkdtemp(prefix='Tracklab-Racer-'))
    log = profile / 'Import.log'
    print('Isolated import', model, profile, flush=True)
    command = [editor,PROJECT,f'-UserDir={profile}',f'-abslog={log}','-NoAnalytics',
               '-NoLiveCoding','-nop4','-nosplash','-unattended','-nullrhi','-nosound',
               '-Multiprocess','-ModelContextProtocolPort=8194',
               '-EnablePlugins=PythonScriptPlugin','-run=pythonscript',f'-script={Path(__file__).resolve()}']
    flags = subprocess.CREATE_NO_WINDOW if sys.platform=='win32' else 0
    with (profile/'console.log').open('wb') as stream, subprocess.Popen(
            command,stdout=stream,stderr=subprocess.STDOUT,creationflags=flags,
            env={**os.environ,'TRACKLAB_IMPORT_RACER':model}) as proc:
        print('PID',proc.pid,editor,flush=True)
        try:
            code = proc.wait(timeout=420)
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
        print('Exit',code,flush=True)
    lines = log.read_text(encoding='utf-8-sig',errors='replace').splitlines() if log.exists() else []
    for line in lines:
        if 'RACE_' in line or 'LogPython: Error:' in line:
            print(line)
    if code or not any('RACE_READY' in line for line in lines):
        raise SystemExit('Import failed. See isolated log.')


if os.environ.get('TRACKLAB_IMPORT_RACER'):
    import unreal
    load_vehicle(unreal,os.environ['TRACKLAB_IMPORT_RACER'])
elif __name__ == '__main__':
    launch()

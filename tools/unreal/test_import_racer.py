"""Run with python -B -m unittest discover -s tools/unreal -p test_import_racer.py."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import import_racer as importer


class VehicleImportTest(unittest.TestCase):
    def test_only_retry_before_any_vehicle_has_started(self):
        failure = 'Assertion failed: !m_IsReadOnly [File:Engine/Zen/ZenServerState.cpp] [Line: 345]'
        self.assertTrue(importer.zen_startup_failure(3, [failure]))
        self.assertFalse(importer.zen_startup_failure(3, ['RACE_BEGIN GT', failure]))
        self.assertFalse(importer.zen_startup_failure(3, [failure.replace('ZenServerState', 'Other')]))
        self.assertFalse(importer.zen_startup_failure(1, [failure]))

    def test_old_cockpit_cannot_silently_ship(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp).resolve()
            car = root / 'FunCup'
            meshes = car / 'StaticMeshes'
            meshes.mkdir(parents=True)
            parts = ('Wiper', 'WiperR', 'Driver', 'DriverHead', 'Steering', 'UpperL', 'UpperR', 'ForeL', 'ForeR')
            for part in parts:
                (meshes / (part + '.uasset')).touch()
            # A stale head asset on disk can't replace its missing pivot.
            (car / 'pivots.csv').write_text('BodyFL\nWiper\nWiperR\nDriver\n')
            with self.assertRaisesRegex(ValueError, 'Missing DriverHead on FunCup'):
                importer.verify_skins(root)
            (car / 'pivots.csv').write_text('BodyFL\n' + '\n'.join(parts))
            (meshes / 'ForeR.uasset').unlink()
            with self.assertRaisesRegex(ValueError, 'Missing ForeR on FunCup'):
                importer.verify_skins(root)

    def test_late_missing_mesh_restores_entire_batch(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp).resolve()
            models = ['GT', 'FunCup']
            racers = root / 'Content/Inspection/Racers'
            for car in models:
                (root / (car+'.glb')).touch()
                (root / (car+'.json')).write_text('{"Body":{"pivot":[0,0,0]}}')
                (racers / car).mkdir(parents=True)
                (racers / car / 'pivots.csv').write_text(car)

            def partial_import(editor, batch, deadline):
                for car in batch:
                    folder = racers / car
                    (folder / 'StaticMeshes').mkdir(parents=True)
                    (folder / 'pivots.csv').write_text('Body,0,0,0')
                    (folder / 'paint.skin').write_bytes(b'skin')
                (racers / 'GT/StaticMeshes/Body.uasset').touch()
                return 0, ['RACE_READY '+car+' 1' for car in batch]

            with patch.multiple(importer, PROJECT=root/'fixture.uproject', STAGE=root, QUARTERS=True,
                                run_commandlet=partial_import, paint_skin=lambda path: b'skin'):
                with self.assertRaisesRegex(RuntimeError, 'Incomplete staged vehicle: FunCup'):
                    importer.import_batch(None, models)
            for car in models:
                self.assertEqual((racers / car / 'pivots.csv').read_text(), car)

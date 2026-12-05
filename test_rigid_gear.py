import sys,tempfile,json,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent/'test-app/jibbers-hub'))
from rigid_gear import read_obj,prepare_rigid
class RigidGearTests(unittest.TestCase):
    def test_obj_uv_and_negative_indices(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'x.obj';p.write_text('v 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 0 1\nf -3/1 -2/2 -1/3\n')
            m=read_obj(p);self.assertEqual(m['indices'],[0,2,1]);self.assertEqual(len(m['positions']),3)
    def test_reject_invalid_indices_and_nonfinite(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'x.obj'
            for raw in ('v nan 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3','v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 4'):
                p.write_text(raw)
                with self.assertRaises(ValueError):read_obj(p)
    def test_prepare_model_refuses_external_paths(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'config.json';p.write_text(json.dumps({'id':'12345678-1234-1234-1234-123456789abc','slot':'hat','attach-point':'head','parts-count':1,'parts':{'item-0':{'file':'../x.obj'}}}))
            with self.assertRaises(ValueError):prepare_rigid(p)

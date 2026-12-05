import json, pathlib,sys,tempfile,unittest,uuid
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/'jibbers-hub'))
import moveset_library as m
class MoveTests(unittest.TestCase):
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.root=pathlib.Path(self.tmp.name);self.id=str(uuid.uuid4());self.ref=str(uuid.uuid4());self.file=self.root/'x.jbrset';self.x={'id':self.id,'name':'test','version':'0.5.1','type':0}
  for g in m.GROUPS:self.x[g+'-count']=0;self.x[g]={}
  self.x['poses-count']=1;self.x['poses']={'value-0':{'reference':{'pose-id':self.ref,'mirrored':False,'mask':0,'weight':1.0}}}
 def tearDown(self):self.tmp.cleanup()
 def run_inspect(self):self.file.write_text(json.dumps(self.x));return m.inspect(self.root)
 def test_valid(self):self.assertEqual(self.run_inspect()[0]['external_count'],1)
 def test_invalid_count(self):
  self.x['poses-count']=2
  with self.assertRaises(ValueError):self.run_inspect()
 def test_nonfinite(self):
  self.x['poses']['value-0']['reference']['weight']=float('nan')
  with self.assertRaises(ValueError):self.run_inspect()
 def test_invalid_reference(self):
  self.x['poses']['value-0']['reference']['pose-id']='../../a'
  with self.assertRaises(ValueError):self.run_inspect()
 def test_duplicate_json(self):
  self.file.write_text('{"id":1,"id":2}')
  with self.assertRaises(ValueError):m.inspect(self.root)
 def test_wrong_version(self):
  self.x['version']='8.0'
  with self.assertRaises(ValueError):self.run_inspect()
 def test_empty_special(self):
  self.x['special-actions-count']=1;self.x['special-actions']={'value-0':{'reference':{'pose-id':'none','mirrored':False,'mask':0,'weight':1}}};self.assertEqual(self.run_inspect()[0]['external_count'],1)
 def test_legacy_pose_missing_optional(self):
  x={'id':self.ref,'name':'legacy','version':'0.2','data-count':57,'data':{f'value-{i}':0.5 for i in range(57)}}
  y=m.normalize_pose(x);self.assertEqual(y['enter-pose-data-count'],0);self.assertEqual(y['left-tweak-data-count'],0);self.assertEqual(y['exit-duration'],0)
 def test_current_pose_requires_optional_fields(self):
  x={'id':self.ref,'name':'modern','version':'0.5.1','data-count':57,'data':{f'value-{i}':0.5 for i in range(57)}}
  with self.assertRaises(KeyError):m.normalize_pose(x)
 def test_legacy_pose_wrong_size(self):
  x={'id':self.ref,'name':'legacy','version':'0.2','data-count':1,'data':{'value-0':0.5}}
  with self.assertRaises(ValueError):m.normalize_pose(x)
 def test_modern_moveset_version(self):
  self.x['version']='0.5.2';self.assertEqual(self.run_inspect()[0]['version'],'0.5.2')
 def test_invalid_mask(self):
  self.x['poses']['value-0']['reference']['mask']=9
  with self.assertRaises(ValueError):self.run_inspect()
if __name__=='__main__':unittest.main()

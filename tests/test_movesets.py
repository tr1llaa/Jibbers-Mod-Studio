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
if __name__=='__main__':unittest.main()

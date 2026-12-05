import sys,json,tempfile,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent/'test-app/jibbers-hub'))
from native_cloth import validate_piece
class NativeClothTests(unittest.TestCase):
 def test_valid_top_and_bad_layer(self):
  with tempfile.TemporaryDirectory() as d:
   p=Path(d)/'piece.json';data={'layer':1,'size-x':1.2,'size-y':1.4,'mask-step':.015}
   for k in ('panels','seams','pins','angle-pins'):
    data[k+'-count']=1 if k=='panels' else 0;data[k]={'item-0':{'name':'Front'}} if k=='panels' else {}
   p.write_text(json.dumps(data));self.assertEqual(validate_piece(p,'top'),data)
   with self.assertRaises(ValueError):validate_piece(p,'pants')
   data['panels-count']=17;p.write_text(json.dumps(data))
   with self.assertRaises(ValueError):validate_piece(p,'top')
 def test_nonfinite_and_wrong_geometry(self):
  with tempfile.TemporaryDirectory() as d:
   p=Path(d)/'piece.json';p.write_text('{"layer":1,"size-x":NaN}')
   with self.assertRaises(ValueError):validate_piece(p,'top')

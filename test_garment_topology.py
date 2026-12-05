import sys,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent/'test-app/jibbers-hub'))
from garment_topology import triangulate,area,cross,topology
class GarmentTopologyTests(unittest.TestCase):
 def test_concave_panel_and_reversed_winding(self):
  points=[(0,0),(1,0),(1,1),(.5,.5),(0,1)]
  for ring in (points,list(reversed(points))):
   idx=triangulate(ring)
   self.assertEqual(len(idx),9)
   self.assertTrue(all(0<=i<len(ring) for i in idx))
   self.assertAlmostEqual(sum(cross(*(ring[i] for i in idx[j:j+3]))/2 for j in range(0,len(idx),3)),abs(area(ring)))
 def test_degenerate_panel(self):
  with self.assertRaises(ValueError):triangulate([(0,0),(.5,0),(1,0)])
 def test_metadata_and_uv_bounds(self):
  panel={'name':'Front','points-count':3,'points':{f'item-{i}':{'id':10+i,'uv-x':x,'uv-y':y} for i,(x,y) in enumerate([(0,0),(1,0),(0,1)])}}
  data={'layer':1,'size-x':1.2,'size-y':1.4,'panels-count':1,'panels':{'item-0':panel},'seams':{},'pins':{},'angle-pins':{}}
  d=topology(data);self.assertEqual(d['panels'][0]['point_ids'],[10,11,12]);self.assertEqual(d['triangles'],1)
  panel['points']['item-0']['uv-x']=2
  with self.assertRaises(ValueError):topology(data)

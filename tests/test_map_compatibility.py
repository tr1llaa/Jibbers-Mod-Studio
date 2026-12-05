import base64,gzip,io,json,sys,tempfile,unittest
from pathlib import Path
from PIL import Image
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'jibbers-hub'))
import launcher_maps as maps
from support_codes import classify

class MapCompatibility(unittest.TestCase):
    def fixture(self):
        height=bytes(range(256))*2+bytes(range(66))
        mask=bytes([1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16])
        chunk=dict(zip([f'{prefix}-{axis}' for prefix in ('position','size') for axis in 'xyz'],[0,0,0,100,100,100]))
        chunk.update({'heightmap-resolution':17,'terrain-data':base64.b64encode(height).decode(),'snow-mask':{'format':4,'width':2,'height':2,'data':base64.b64encode(mask).decode()},'objects-count':1,'objects':{'value-0':{'id':'rail_short',**{f'{prefix}-{a}':1 if prefix=='scale' else 0 for prefix in ('position','rotation','scale') for a in 'xyz'}}}})
        return {'id':'legacy','name':'legacy','version':'0.2','chunks-count':1,'chunks':{'value-0':chunk},'spawnpoints-count':0,'spawnpoints':{},**{f'cam-start-position-{a}':0 for a in 'xyz'}},height,mask
    def inspect(self,doc):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'test.jbrmap'; p.write_text(json.dumps(doc),encoding='utf8')
            before=p.read_bytes(); result=maps.inspect_map(p)
            self.assertEqual(before,p.read_bytes())
            return result
    def test_legacy_roundtrip(self):
        doc,heights,mask=self.fixture()
        self.assertTrue(self.inspect(doc)['ok'])
        original=doc['chunks']['value-0']['objects'].copy()
        out=maps._legacy_document(doc,convert=True)
        c=out['chunks']['value-0']; self.assertEqual(out['version'],'0.5')
        self.assertEqual(gzip.decompress(base64.b64decode(c['terrain-data'])),heights)
        image=Image.open(io.BytesIO(gzip.decompress(base64.b64decode(c['snow-mask']['data']))))
        self.assertEqual(image.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes(),mask)
        self.assertEqual(c['objects'],original);self.assertTrue(self.inspect(out)['ok'])
    def test_bad_raw_data(self):
        doc,_,_=self.fixture()
        doc['chunks']['value-0']['terrain-data']='AAAA'
        result=self.inspect(doc);self.assertEqual(result['error'],'legacy-schema')
        self.assertEqual(classify(RuntimeError(result['message']))[0],'JMS-MAP-03')
    def test_bad_mask(self):
        doc,_,_=self.fixture();doc['chunks']['value-0']['snow-mask']['data']='AAAA'
        self.assertEqual(self.inspect(doc)['error'],'legacy-schema')
    def test_missing_mesh(self):
        doc,_,_=self.fixture(); doc=maps._legacy_document(doc,convert=True)
        c=doc['chunks']['value-0']
        c['custom-objects']={'value-0':{'parts':{'value-0':{'mesh':'Models/missing/mesh','materials':{}}},'colliders':{'value-0':{'shape':3,'mesh-ref':'Models/missing/c0'},'value-1':{'shape':2,'mesh-ref':'studio-rail'}}}}
        result=self.inspect(doc);self.assertEqual(result['error'],'missing-mesh')
        self.assertEqual([r['kind'] for r in result['missing_meshes']],['render','collision'])
        self.assertIn('Models/missing/c0',result['message'])
        self.assertEqual(classify(RuntimeError(result['message']))[0],'JMS-MAP-04')
        doc['mesh-library']={'Models/missing/mesh':{},'Models/missing/c0':{}}
        self.assertTrue(self.inspect(doc)['ok'])
    def test_modern_versions(self):
        for version in ('0.4','0.5','0.5.1'):
            doc,_,_=self.fixture(); doc=maps._legacy_document(doc,convert=True)
            doc['version']=version
            if version=='0.5.1':doc['material-library']={}
            result=self.inspect(doc)
            self.assertTrue(result['ok'],result)
            self.assertEqual(result['version'],version)
    def test_existing_v05_preflight_unchanged(self):
        doc,_,_=self.fixture();doc=maps._legacy_document(doc,convert=True)
        doc['chunks']['value-0']['snow-mask']={}
        self.assertTrue(self.inspect(doc)['ok'])
    def test_unknown_material_reference(self):
        doc,_,_=self.fixture();doc=maps._legacy_document(doc,convert=True)
        doc['version']='0.5.1'
        doc['material-library']={'x':{}}
        doc['chunks']['value-0']['custom-objects']={'value-0':{'parts':{'value-0':{'mesh':'m','materials':{'value-0':'x'}}}}}
        self.assertFalse(self.inspect(doc)['ok'])
    def test_unsupported_version(self):
        doc,_,_=self.fixture();doc['version']='0.9'
        result=self.inspect(doc);self.assertEqual(result['error'],'unsupported-version')
        code,title,help=classify(RuntimeError(result['message']))
        self.assertEqual(code,'JMS-MAP-03');self.assertNotIn('session',help.lower())
        self.assertEqual(classify(RuntimeError('Map version differs'))[0],'JMS-MAP-02')
if __name__=='__main__':unittest.main(verbosity=2)

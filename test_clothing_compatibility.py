import json,os,sys,tempfile,unittest,uuid
from pathlib import Path
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parent/'jibbers-hub'))
with tempfile.TemporaryDirectory() as d:
    with patch.dict(os.environ,{'JIBBERS_STUDIO_HOME':d,'JIBBERS_LAUNCHER_LIBRARY':str(Path(d)/'library')}):
        import ingame_menu_bridge as bridge
        import rigid_gear as rigid
from PIL import Image

class ClothingCompatibilityTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root=Path(self.temp.name)
        self.parent='12345678-1234-1234-1234-123456789abc'
    def config(self,folder,values):
        folder.mkdir(parents=True,exist_ok=True)
        p=folder/'config.json'
        p.write_text(json.dumps(values))
        return p
    def model(self,attach='chest',slot='',name='Pack',**extra):
        p=self.config(self.root/'model',dict(id=self.parent,slot=slot,name=name,
            **{'attach-point':attach,'parts-count':1,'parts':{'item-0':{'file':'mesh.obj'}}},**extra))
        (p.parent/'mesh.obj').write_text('v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n')
        return p
    def rows(self,roots):
        return bridge.gear_rows(roots,self.root/'cache'/'rigid-models')
    def test_native_attachment_allowlist(self):
        for anchor in ('head','chest','left hand','right hand'):
            self.assertEqual(rigid.prepare_rigid(self.model(anchor))['attach'],anchor)
        for anchor,slot in (('chest','hat'),('left hand','goggles'),('unknown',''),('head','boots')):
            with self.assertRaises(ValueError):rigid.prepare_rigid(self.model(anchor,slot))
    def test_equipment_anchor_allowlist(self):
        for slot,anchor in [('poles','left forearm'),('poles','right hand'),('bindings','left binding'),('','right shoulder')]:
            self.assertEqual(rigid.prepare_rigid(self.model(anchor,slot))['attach'],anchor)
        for slot,anchor in [('bindings','head'),('bindings','right shoulder'),('poles','head')]:
            with self.assertRaises(ValueError):rigid.prepare_rigid(self.model(anchor,slot))
    def test_small_model_backward_compatible(self):
        m=rigid.prepare_rigid(self.model('head','hat'))
        self.assertEqual((m['slot'],m['attach'],m['vertices'],m['triangles']),('helmet','head',3,1))
        self.assertEqual(m['parts'][0]['indices'],[0,2,1])
    def test_large_exact_welding_keeps_triangles_uv_and_normals(self):
        p=self.root/'large.obj'
        p.write_text('v 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 0\n'+ 'v 0 0 0\n'*60000+
                     'vt 0 0\nvt 1 1\nvn 0 0 1\nvn 0 0 -1\n'
                     'f 1/1/1 2/1/1 3/1/1\nf 4/1/1 2/1/1 3/1/1\nf 4/2/1 2/1/1 3/1/1\nf 4/1/2 2/1/1 3/1/1\n')
        a=rigid.read_obj(p);b=rigid.read_obj(p)
        self.assertEqual(a,b)
        self.assertEqual(len(a['positions']),5)
        self.assertEqual(len(a['indices']),12)
        self.assertEqual(a['indices'][:3],a['indices'][3:6])
        self.assertNotEqual(a['indices'][0],a['indices'][6])
        self.assertNotEqual(a['indices'][0],a['indices'][9])
        with patch.object(rigid,'MAX_VERTICES',4):
            with self.assertRaises(rigid.MeshBudgetExceeded):rigid.read_obj(p)
    def test_nonfinite_and_path_escape_refused(self):
        p=self.model();(p.parent/'mesh.obj').write_text('v nan 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3')
        with self.assertRaises(ValueError):rigid.prepare_rigid(p)
        data=json.loads(p.read_text());data['parts']['item-0']['file']='../outside.obj';p.write_text(json.dumps(data))
        with self.assertRaises(ValueError):rigid.prepare_rigid(p)
    def test_skin_parent_and_color_only(self):
        p=self.config(self.root/'skin',{'parent':self.parent,'name':'Color','color':'#FFFFFF'})
        rows=self.rows([(2,p.parent,['Skin','Hat'],'Skin')])
        self.assertEqual(rows[0]['compatibility'],'unsupported')
        self.assertIn('Parent model not available',rows[0]['reason'])
        m=self.model()
        rows=self.rows([(1,m.parent,['Model'],'Pack'),(2,p.parent,['Skin','Hat'],'Skin')])
        self.assertEqual(next(r for r in rows if r['id']==2)['compatibility'],'rigid')
        self.assertEqual(next(r for r in rows if r['id']==2)['path'],'')
    def test_stock_color_and_invalid_texture(self):
        p=self.config(self.root/'stock',{'parent':'TShirt','name':'Color','color':'#FF0000'})
        roots=[(2,p.parent,['Skin','Top'],'Skin')]
        self.assertEqual(self.rows(roots)[0]['compatibility'],'cloth-skin')
        (p.parent/'base.png').write_bytes(b'invalid')
        row=self.rows(roots)[0]
        self.assertEqual(row['compatibility'],'unsupported');self.assertIn('Invalid',row['reason'])
        Image.new('RGBA',(2,2),'white').save(p.parent/'base.png')
        self.assertEqual(self.rows(roots)[0]['compatibility'],'cloth-skin')
    def test_actual_failure_reason_is_retained(self):
        m=self.model('head','boots')
        row=self.rows([(1,m.parent,['Model','Boots'],'Boots')])[0]
        self.assertEqual(row['compatibility'],'unsupported')
        self.assertIn('boots',row['reason'])

if __name__=='__main__':unittest.main()

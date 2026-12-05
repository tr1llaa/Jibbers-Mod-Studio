import os,sys,json,tempfile,unittest
from pathlib import Path
from PIL import Image
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parent/'test-app/jibbers-hub'))
with tempfile.TemporaryDirectory() as d:
    with patch.dict(os.environ,{'JIBBERS_STUDIO_HOME':d,'JIBBERS_LAUNCHER_LIBRARY':str(Path(d)/'library')}):
        import ingame_menu_bridge as bridge
        import launcher_gear as gear
class CatalogTests(unittest.TestCase):
    def test_variants_and_unresolved_dependencies(self):
        with tempfile.TemporaryDirectory() as d:
            r=Path(d);model='12345678-1234-1234-1234-123456789abc'
            def config(path,data,png=False):
                path.mkdir(parents=True);(path/'config.json').write_text(json.dumps(data))
                if png:Image.new('RGBA',(2,2),'white').save(path/'Base.png')
            config(r/'m'/'model',{'id':model,'slot':'hat','name':'Helmet'})
            config(r/'s'/'a',{'parent':model,'name':'Default'},True)
            config(r/'s'/'b',{'parent':'12345678-1234-1234-1234-123456789abd','name':'Default'},True)
            config(r/'s'/'c',{'parent':'LongSleeve','name':'Sweater'},True)
            config(r/'s'/'d',{'parent':'Boots','name':'Boots'},True)
            rows=bridge.gear_rows([(1,r/'m',['Model','Hat'],'Model'),(2,r/'s',['Skin','Hat'],'Skins')])
            self.assertEqual(len(rows),5)
            self.assertEqual(sum(x['name']=='Default' for x in rows),2)
            self.assertTrue(any(x['kind']=='model' and x['slot']=='helmet' for x in rows))
            self.assertTrue(any(x['name']=='Sweater' and x['slot']=='top' for x in rows))
            self.assertTrue(any(x['name']=='Boots' and x['compatibility']=='live' for x in rows))
            self.assertTrue(any('Parent model not available' in x['reason'] for x in rows))
    def test_missing_base_and_stock_goggles(self):
        with tempfile.TemporaryDirectory() as d:
            r=Path(d);(r/'config.json').write_text(json.dumps({'parent':'Goggles','name':'Goggles'}))
            self.assertEqual(bridge.gear_rows([(1,r,['Skin','Glasses'],'Goggles')])[0]['compatibility'],'unsupported')
            Image.new('RGBA',(2,2),'white').save(r/'base.png')
            self.assertEqual(bridge.gear_rows([(1,r,['Skin','Glasses'],'Goggles')])[0]['compatibility'],'live')
if __name__=='__main__':unittest.main()

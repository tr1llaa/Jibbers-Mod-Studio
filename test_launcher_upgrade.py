"""Local installer/adoption and signed feed regression. Never publishes."""
import json, runpy, hashlib, shutil, tempfile, zipfile
from pathlib import Path
root=Path(__file__).resolve().parent
b=runpy.run_path(str(root/'bootstrap.pyw'),run_name='test')
release=root.parent/'multiplayer-network-work/release-0.4.19'
key=json.loads((release/'payload/release-config.json').read_text())['public_key']
raw=(release/'latest.json').read_bytes()
m=b['verify_envelope'](raw,key)
assert m['version']=='0.4.19'
archive=(release/'JibbersModStudio-0.4.19-Public-Update.zip').read_bytes()
assert len(archive)==m['size'] and hashlib.sha256(archive).hexdigest()==m['sha256']
print('PASS production signature and archive')
with tempfile.TemporaryDirectory() as tmp:
    base=Path(tmp)/'app';home=Path(tmp)/'home';base.mkdir();home.mkdir()
    state=base/'beta-active.json';b['atomic'](state,{'version':'0.4.18'})
    seen=[]
    def validate(app,home,base):seen.append(json.loads((app/'version.json').read_text())['version'])
    assert b['update'](base,home,raw,archive,key,validate)
    assert json.loads(state.read_text())=={'version':'0.4.19','previous':'0.4.18'} and seen==['0.4.19']
    assert not b['update'](base,home,raw,archive,key,validate)
    print('PASS signed update activation and no downgrade')
    app=base/'versions/0.4.20';app.mkdir();b['atomic'](app/'version.json',{'version':'0.4.20'})
    def fail(*args):raise RuntimeError('simulated validation failure')
    try:b['adopt_bundled'](base,home,{'initial_version':'0.4.20'},fail)
    except RuntimeError:pass
    else:raise AssertionError('invalid app activated')
    assert json.loads(state.read_text())['version']=='0.4.19'
    print('PASS failed bundled validation preserves previous version')
    assert b['adopt_bundled'](base,home,{'initial_version':'0.4.20'},validate)
    assert json.loads(state.read_text())=={'version':'0.4.20','previous':'0.4.19'}
    assert not b['adopt_bundled'](base,home,{'initial_version':'0.4.19'},validate)
    print('PASS bundled upgrade and no downgrade')

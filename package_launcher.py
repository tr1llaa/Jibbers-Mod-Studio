"""Stage a local candidate from the verified published 0.4.19 payload. No publishing."""
from pathlib import Path
import json,shutil,zipfile,hashlib
root=Path(__file__).resolve().parent
base=root.parent/'multiplayer-network-work/release-0.4.19/payload'
out=root.parent/'launcher-redesign-0.4.20-tested'
stage=out/'payload'
assert not stage.exists(), 'Use a fresh staging folder'
out.mkdir(exist_ok=True)
shutil.copytree(base,stage,ignore=shutil.ignore_patterns('__pycache__','*.pyc'))
shutil.copy2(root/'bootstrap.pyw',stage/'bootstrap.pyw')
app=stage/'versions/0.4.20'
(stage/'versions/0.4.19').rename(app)
for name in ('launcher.pyw','launcher_layout.py'):
    shutil.copy2(root/'jibbers-hub'/name,app/'jibbers-hub'/name)
shutil.copytree(root/'jibbers-hub/launcher-art',app/'jibbers-hub/launcher-art')
for dest in (root/'version.json',app/'version.json'):
    dest.write_text(json.dumps({'version':'0.4.20'})+'\n',encoding='utf8')
cfg=json.loads((stage/'release-config.json').read_text())
cfg['initial_version']='0.4.20'
(stage/'release-config.json').write_text(json.dumps(cfg,indent=2),encoding='utf8')
(stage/'READ ME.txt').write_text('JIBBERS MOD STUDIO 0.4.20 - LOCAL TEST CANDIDATE\n\nExtract the full ZIP to a writable folder and run Start Mod Studio.cmd.\nOr use the setup EXE. Both use the same application and shared user profile.\nInstall the compatible Jibbers Demo through Steam first. Close other Jibbers instances before launching.\nF8 opens the in-game menu. The existing signed auto-update channel is retained.\nThis candidate has not been published. No game files or private credentials are included.\n',encoding='utf8')
banned={'jibbers.exe','gameassembly.dll','global-metadata.dat','loadout.json','store.json','catalog.json','unityplayer.dll','winhttp.dll','beta-active.json','active.json'}
files=[p for p in stage.rglob('*') if p.is_file()]
for p in files:
    assert p.name.lower() not in banned and p.suffix.lower() not in ('.assets','.ress','.jbrmap','.jbrconf','.dpapi','.pem','.pfx'),p
    assert not p.is_symlink(),p
archive=out/'JibbersModStudio-0.4.20-Portable.zip'
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as z:
    for p in sorted(files):z.write(p,p.relative_to(stage).as_posix())
with zipfile.ZipFile(archive) as z:assert z.testzip() is None
print('PORTABLE_ZIP_OK',len(files),archive.stat().st_size,hashlib.sha256(archive.read_bytes()).hexdigest(),flush=True)

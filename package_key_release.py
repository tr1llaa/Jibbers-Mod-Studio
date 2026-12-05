from pathlib import Path
import hashlib,json,zipfile,shutil,runpy
root=Path(__file__).resolve().parent;r=root.parent;old=r/'potato-release-0.4.22';out=r/'key-release-0.4.23';stage=out/'payload';stage.mkdir(parents=True)
with zipfile.ZipFile(old/'JibbersModStudio-0.4.22-Portable.zip') as z:
    assert z.testzip() is None
    z.extractall(stage)
app=stage/'versions/0.4.23';(stage/'versions/0.4.22').rename(app)
for name in ('launcher.pyw','key_setup.py','portable_profile.py','support_codes.py'):
    shutil.copy2(root/'jibbers-hub'/name,app/'jibbers-hub'/name)
shutil.copy2(root/'version.json',app/'version.json')
cfg=json.loads((stage/'release-config.json').read_text());cfg['initial_version']='0.4.23';(stage/'release-config.json').write_text(json.dumps(cfg,indent=2),encoding='utf8')
p=stage/'READ ME.txt';p.write_text(p.read_text(encoding='utf8').replace('0.4.22','0.4.23')+'\nA personal mod.io API key is required. Open https://mod.io/me/access, sign in, copy your key and verify it in the launcher. Never share it with support.\n',encoding='utf8')
banned={'jibbers.exe','gameassembly.dll','global-metadata.dat','loadout.json','store.json','catalog.json','unityplayer.dll','winhttp.dll','beta-active.json','active.json'}
for p in stage.rglob('*'):
    if p.is_file():assert p.name.lower() not in banned and p.suffix.lower() not in ('.assets','.ress','.jbrmap','.jbrconf','.dpapi','.pem','.pfx') and not p.is_symlink(),p
for base,name in [(stage,'JibbersModStudio-0.4.23-Portable.zip'),(app,'JibbersModStudio-0.4.23-Public-Update.zip')]:
    with zipfile.ZipFile(out/name,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as z:
        for p in sorted(base.rglob('*')):
            if p.is_file():z.write(p,p.relative_to(base).as_posix())
    with zipfile.ZipFile(out/name) as z:
        assert z.testzip() is None
        assert all(z.read(n)==(base/n).read_bytes() for n in z.namelist())
    print(name,hashlib.sha256((out/name).read_bytes()).hexdigest(),flush=True)
update=out/'JibbersModStudio-0.4.23-Public-Update.zip'
signer=runpy.run_path(str(r/'sign_release.py'));signer['sign'](update,'0.4.23','https://github.com/tr1llaa/Jibbers-Mod-Studio/releases/download/v0.4.23/'+update.name,out/'latest.json');shutil.copy2(out/'latest.json',out/'latest-beta.json')
boot=runpy.run_path(str(stage/'bootstrap.pyw'));m=boot['verify_envelope']((out/'latest.json').read_bytes(),cfg['public_key']);assert m['sha256']==hashlib.sha256(update.read_bytes()).hexdigest() and m['version']=='0.4.23'
print('SIGNED_MANIFEST_OK',flush=True)
(out/'setup.iss').write_text((old/'setup.iss').read_text().replace('0.4.22','0.4.23'),encoding='utf8')

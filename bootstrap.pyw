"""Stable bootstrapper: authenticate releases and activate only validated versions."""
import base64, hashlib, json, os, re, shutil, stat, subprocess, sys, tempfile, urllib.request, urllib.parse, zipfile, msvcrt
from pathlib import Path
BASE=Path(__file__).resolve().parent
MAX_ARCHIVE=800*1024*1024
MAX_EXPANDED=2*1024*1024*1024
def version(s):
    if not re.fullmatch(r'(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)',s):raise ValueError('Invalid version')
    return tuple(map(int,s.split('.')))
def atomic(path,value):
    p=path.with_suffix('.new');p.write_text(json.dumps(value),encoding='utf8');os.replace(p,path)
def verify_envelope(raw,key):
    if len(raw)>100000:raise ValueError('Oversized release manifest')
    e=json.loads(raw);body=base64.b64decode(e['payload'],validate=True);sig=base64.b64decode(e['signature'],validate=True)
    n=int(key['n'],16);ex=int(key['e']);size=(n.bit_length()+7)//8
    if size<256 or len(sig)!=size or int.from_bytes(sig,'big')>=n:raise ValueError('Invalid signature')
    actual=pow(int.from_bytes(sig,'big'),ex,n).to_bytes(size,'big')
    digest=bytes.fromhex('3031300d060960864801650304020105000420')+hashlib.sha256(body).digest()
    expected=b'\0\1'+b'\xff'*(size-len(digest)-3)+b'\0'+digest
    if actual!=expected:raise ValueError('Release signature verification failed')
    m=json.loads(body);version(m['version'])
    if not re.fullmatch('[a-f0-9]{64}',m['sha256']):raise ValueError('Bad release hash')
    if not isinstance(m['size'],int) or not 0<m['size']<=MAX_ARCHIVE:raise ValueError('Invalid release size')
    return m
def get(url,limit):
    if urllib.parse.urlsplit(url).scheme!='https':raise ValueError('Only HTTPS update feeds are supported')
    with urllib.request.urlopen(url,timeout=12) as r:
        if urllib.parse.urlsplit(r.geturl()).scheme!='https':raise ValueError('Insecure redirect')
        b=r.read(limit+1)
    if len(b)>limit:raise ValueError('Download exceeded size limit')
    return b
def safe_unpack(z,dst):
    seen=set();total=0
    with zipfile.ZipFile(z) as f:
        if len(f.infolist())>60000:raise ValueError('Too many files')
        for info in f.infolist():
            parts=info.filename.rstrip('/').split('/')
            if any(not p or p in ('.','..') or re.search(r'[\\:<>"|?*\x00-\x1f]',p) or p.endswith(('.', ' ')) or re.fullmatch(r'(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])',p.split('.')[0]) for p in parts):raise ValueError('Unsafe release path')
            key='/'.join(parts).casefold()
            if key in seen or stat.S_ISLNK(info.external_attr>>16):raise ValueError('Duplicate or symlink')
            seen.add(key);total+=info.file_size
            if total>MAX_EXPANDED:raise ValueError('Release expansion limit')
            target=dst.joinpath(*parts)
            if info.is_dir():target.mkdir(parents=True,exist_ok=True);continue
            target.parent.mkdir(parents=True,exist_ok=True)
            with f.open(info) as src,target.open('xb') as out:shutil.copyfileobj(src,out,1024*1024)
def app_env(app,home,base=BASE):
    env=os.environ.copy()
    for k in list(env):
        if k.upper().startswith('DOORSTOP_') or k.upper() in ('PYTHONHOME','PYTHONPATH','MODIO_KEY','MODIO_API_KEY','JIBBERS_MODIO_KEY'):env.pop(k)
    env.update(JIBBERS_STUDIO_APP=str(app),JIBBERS_STUDIO_HOME=str(home),JIBBERS_STUDIO_PYTHON=str(base/'python/pythonw.exe'),
               JIBBERS_LAUNCHER_LIBRARY=str(home/'library'),JIBBERS_HUB_DATA=str(home/'legacy'),KW_SCRIPTS_DIR=str(app),KW_PYLIBS=str(app/'pylibs'),PYTHONPATH=str(app/'pylibs'),PYTHONNOUSERSITE='1',PYTHONDONTWRITEBYTECODE='1')
    return env
def ensure_dependencies(app,home):
    manifest=app/'dependencies.json'
    if not manifest.is_file():return
    identity=hashlib.sha256(manifest.read_bytes()).hexdigest()
    dest=app/'pylibs';marker=dest/'.dependencies-ready'
    if marker.is_file() and marker.read_text()==identity:return
    cache=home/'dependency-cache';cache.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(dir=app,prefix='.dependencies-') as temp:
        stage=Path(temp)/'pylibs';stage.mkdir()
        for name in ('tpk_ar','tpk_ar-0.2.4.dist-info'):
            shutil.copytree(dest/name,stage/name)
        for dep in json.loads(manifest.read_bytes()):
            name=dep['filename'];size=dep['size'];sha=dep['sha256']
            if not re.fullmatch(r'[A-Za-z0-9_.+-]+\.whl',name) or not 0<size<=100*1024*1024 or not re.fullmatch('[a-f0-9]{64}',sha):
                raise ValueError('Invalid dependency record')
            if urllib.parse.urlsplit(dep['url']).hostname!='files.pythonhosted.org':raise ValueError('Unexpected dependency host')
            wheel=cache/name
            if not wheel.is_file() or wheel.stat().st_size!=size or hashlib.sha256(wheel.read_bytes()).hexdigest()!=sha:
                raw=get(dep['url'],size)
                if len(raw)!=size or hashlib.sha256(raw).hexdigest()!=sha:raise ValueError('Dependency checksum mismatch: '+name)
                part=wheel.with_suffix('.part');part.write_bytes(raw);os.replace(part,wheel)
            safe_unpack(wheel,stage)
        converter=stage/'UnityPy/export/AudioClipConverter.py'
        source=converter.read_text(encoding='utf8')
        if 'import fmod_toolkit' not in source or '    return fmod_toolkit.raw_to_wav(' not in source:raise ValueError('Unexpected UnityPy audio module')
        source=source.replace('import fmod_toolkit','')
        source=source[:source.index('    return fmod_toolkit.raw_to_wav(')]+"    raise NotImplementedError('Audio conversion is not included in Mod Studio.')\n"
        converter.write_text(source,encoding='utf8')
        (stage/'.dependencies-ready').write_text(identity)
        backup=Path(temp)/'previous';dest.rename(backup)
        try:stage.rename(dest)
        except Exception:
            backup.rename(dest);raise
def check_app(app,home,base=BASE):
    ensure_dependencies(app,home)
    env=app_env(app,home,base)
    r=subprocess.run([str(base/'python/python.exe'),str(app/'selftest.py')],env=env,cwd=app,capture_output=True,text=True,timeout=60,creationflags=subprocess.CREATE_NO_WINDOW)
    if r.returncode:raise RuntimeError('Application self-test failed: '+r.stderr[-800:])
def update(base,home,manifest,archive,public_key,validate=check_app):
    m=verify_envelope(manifest,public_key)
    state=base/'beta-active.json';old=json.loads(state.read_text())['version']
    if version(m['version'])<=version(old):return False
    if len(archive)!=m['size'] or hashlib.sha256(archive).hexdigest()!=m['sha256']:raise ValueError('Release checksum mismatch')
    versions=base/'versions';versions.mkdir(exist_ok=True)
    target=versions/m['version']
    if target.exists():raise ValueError('Version directory already exists; refusing replacement')
    with tempfile.TemporaryDirectory(dir=versions,prefix='.staging-') as tmp:
        dest=Path(tmp)/'app';dest.mkdir();z=Path(tmp)/'package.zip';z.write_bytes(archive)
        safe_unpack(z,dest)
        if json.loads((dest/'version.json').read_text())['version']!=m['version']:raise ValueError('Package version mismatch')
        validate(dest,home,base)
        dest.rename(target)
    atomic(state,{'version':m['version'],'previous':old})
    return True
def adopt_bundled(base,home,config,validate=check_app):
    """An installer may lay down a newer bundled version while retaining old state."""
    state=base/'beta-active.json'
    old=json.loads(state.read_text())['version']
    new=config['initial_version']
    if version(new)<=version(old):return False
    app=base/'versions'/new
    if json.loads((app/'version.json').read_text())['version']!=new:
        raise ValueError('Bundled version mismatch')
    validate(app,home,base)
    atomic(state,{'version':new,'previous':old})
    return True

def game_running():
    # Process names are ASCII; avoid locale-dependent tasklist text decoding.
    r=subprocess.run(['tasklist','/FI','IMAGENAME eq Jibbers.exe','/FO','CSV','/NH'],capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW,timeout=10)
    if r.returncode != 0 or not isinstance(r.stdout,bytes) or not r.stdout.strip():
        raise RuntimeError('Could not check whether Jibbers is running. Close the game and restart the launcher. If this persists, restart Windows.')
    return b'"jibbers.exe"' in r.stdout.lower()
def main():
    import tkinter as tk
    from tkinter import messagebox
    root=tk.Tk();root.withdraw()
    home=Path(os.environ['LOCALAPPDATA'])/'JibbersModStudioCombinedBeta049Data';home.mkdir(exist_ok=True)
    lock=(home/'bootstrap.lock').open('a+b');lock.seek(0);lock.write(b'0');lock.flush();lock.seek(0)
    try:msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
    except OSError:messagebox.showinfo('Mod Studio','Launcher already running.');return
    state=BASE/'beta-active.json';config=json.loads((BASE/'release-config.json').read_text())
    if not state.exists():atomic(state,{'version':config['initial_version']})
    try:
        if not game_running():
            try:adopt_bundled(BASE,home,config)
            except Exception as ex:
                (home/'bundled-update-error.txt').write_text(str(ex),encoding='utf8')
        if config.get('feed') and not game_running():
            try:
                raw=get(config['feed'],100000);m=verify_envelope(raw,config['public_key'])
                if version(m['version'])>version(json.loads(state.read_text())['version']):
                    update(BASE,home,raw,get(m['url'],m['size']),config['public_key'])
            except Exception as ex:
                (home/'update-error.txt').write_text(str(ex),encoding='utf8')
        active=json.loads(state.read_text()) if config.get('feed') else {'version':config['initial_version']}
        app=BASE/'versions'/active['version']
        try:check_app(app,home)
        except Exception:
            if not active.get('previous'):raise
            app=BASE/'versions'/active['previous'];check_app(app,home);atomic(state,{'version':active['previous']})
        env=app_env(app,home)
        if not (home/'profile/runtime/Jibbers.exe').exists() or not (home/'profile/loadout.json').is_file():
            sys.path.insert(0,str(app/'jibbers-hub'));os.environ.update(env)
            from portable_profile import steam_candidates,validate_source
            candidate=next(steam_candidates(),None)
            if candidate is None:
                from tkinter import filedialog
                candidate=filedialog.askdirectory(title='Choose clean Jibbers Steam folder')
                if not candidate:return
            env['JIBBERS_STUDIO_STEAM']=str(validate_source(candidate))
        root.destroy()
        subprocess.run([str(BASE/'python/pythonw.exe'),str(app/'jibbers-hub/launcher.pyw')],cwd=app,env=env)
    except Exception as ex:
        import traceback,time
        detail=traceback.format_exc()
        for key in ('USERPROFILE','LOCALAPPDATA'):
            value=os.environ.get(key)
            if value:detail=re.sub(re.escape(value),'<local path>',detail,flags=re.I)
        detail=re.sub(r'(?i)https?://[^\s"\'<>?]+\?[^\s"\'<>]+','[URL query redacted]',detail)
        detail=re.sub(r'(?i)(api[_ -]?key|token|secret)(["\']?\s*[:=]\s*["\']?)[^\s"\'&,;]+',r'\1\2[redacted]',detail)
        try:
            (home/'startup-error.txt').write_text('JMS-BOOT-01\n'+time.strftime('%Y-%m-%d %H:%M:%S')+'\n'+detail[:24000],encoding='utf8')
        except OSError:pass
        messagebox.showerror('Jibbers Mod Studio - JMS-BOOT-01','Launcher startup failed. Restart Windows and try again. If it persists, send startup-error.txt from your Mod Studio profile folder to support.\n\n'+detail[-1600:])
    finally:lock.close()
if __name__=='__main__':main()

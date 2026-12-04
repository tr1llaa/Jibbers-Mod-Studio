"""Fresh-user bootstrap: no game binaries, seed assets, or credentials shipped."""
import os, json, re, shutil, hashlib, uuid, winreg
from pathlib import Path

APP=Path(os.environ['JIBBERS_STUDIO_APP']).resolve()
HOME=Path(os.environ['JIBBERS_STUDIO_HOME']).resolve()
def steam_candidates():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,r'Software\Valve\Steam') as k:
            steam=Path(winreg.QueryValueEx(k,'SteamPath')[0])
    except OSError:
        steam=Path(os.environ.get('ProgramFiles(x86)',r'C:\Program Files (x86)'))/'Steam'
    libraries=[steam]
    vdf=steam/'steamapps/libraryfolders.vdf'
    if vdf.is_file():
        libraries.extend(Path(x.replace('\\\\','\\')) for x in re.findall(r'"path"\s*"([^"]+)"',vdf.read_text(errors='replace')))
    for library in dict.fromkeys(libraries):
        manifest=library/'steamapps/appmanifest_5430710.acf'
        name='Jibbers Demo'
        if manifest.is_file():
            m=re.search(r'"installdir"\s*"([^"]+)"',manifest.read_text(errors='replace'))
            if m:name=m.group(1)
        p=library/'steamapps/common'/name
        if (p/'Jibbers.exe').is_file():yield p.resolve()
def digest(p,kind='md5'):
    with p.open('rb') as f:return hashlib.file_digest(f,kind).hexdigest()
def validate_source(src):
    src=Path(src).resolve()
    if not (src/'Jibbers.exe').is_file():raise ValueError('Choose the folder containing Jibbers.exe.')
    if src.is_relative_to(HOME):raise ValueError('Select your clean Steam install, not a Mod Studio profile.')
    data=src/'Jibbers_Data'
    hashes={'level3':'b54bab1d3bd6395b90bec4130fa71e35','sharedassets3.assets':'1a504fb84e83069f6f82ae807855245f'}
    for n,h in hashes.items():
        if not (data/n).is_file() or digest(data/n)!=h:
            raise ValueError('Unsupported or modified game build: '+n+'. Use a clean compatible Steam installation.')
    return src
def install_loader(runtime):
    # Only the explicitly packaged mod-loader components are installed.
    loader=APP/'loader'
    import urllib.request, zipfile, tempfile, stat
    url='https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
    expected='5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4'
    cache=HOME/'dependency-cache';cache.mkdir(parents=True,exist_ok=True)
    archive=cache/'bepinex-793.zip'
    if not archive.is_file() or digest(archive,'sha256')!=expected:
        tmp=archive.with_suffix('.part')
        try:
            with urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'Jibbers Mod Studio/0.4.0'}),timeout=30) as resp,tmp.open('wb') as out:
                total=0
                while chunk:=resp.read(1024*1024):
                    total+=len(chunk)
                    if total>100*1024*1024:raise RuntimeError('Loader download too large')
                    out.write(chunk)
            if digest(tmp,'sha256')!=expected:raise RuntimeError('Loader archive failed checksum verification')
            os.replace(tmp,archive)
        finally:tmp.unlink(missing_ok=True)
    with zipfile.ZipFile(archive) as z:
        for i in z.infolist():
            parts=i.filename.rstrip('/').split('/')
            if any(not p or p in ('.','..') or re.search(r'[\\\\:<>|?*"]',p) for p in parts) or stat.S_ISLNK(i.external_attr>>16):raise RuntimeError('Unsafe loader archive')
        z.extractall(runtime)
    shutil.copytree(loader/'BepInEx',runtime/'BepInEx',dirs_exist_ok=True)
def prepare(log=print):
    import launcher_profile as lp
    with lp.exclusive():
        lp.require_closed()
        if lp.STATE.is_file() and (lp.RUNTIME/'Jibbers.exe').is_file():
            try:
                state=lp.read(lp.STATE)
                if isinstance(state,dict) and isinstance(state.get('map'),dict):return
            except (OSError,ValueError):pass
        incomplete=lp.PROFILE.exists()
        src=os.environ.get('JIBBERS_STUDIO_STEAM')
        if not src and incomplete:
            try:src=lp.read(lp.PROFILE/'source.json').get('steam')
            except (OSError,ValueError,AttributeError):pass
        if not src:src=next(steam_candidates(),None)
        if not src:raise RuntimeError('Jibbers not detected. Choose its Steam folder when starting Mod Studio.')
        src=validate_source(src)
        stage=HOME/('setup-'+uuid.uuid4().hex)
        stage.mkdir(parents=True)
        try:
            log('Copying clean game to private profile...')
            runtime=stage/'runtime';shutil.copytree(src,runtime)
            install_loader(runtime)
            snap=stage/'baseline';snap.mkdir()
            hashes={}
            for n in lp.ALL:hashes[n]=lp.copy_verified(runtime/'Jibbers_Data'/n,snap/n)
            lp.atomic(snap/'hashes.json',hashes)
            lp.atomic(stage/'loadout.json',lp.initial())
            lp.atomic(stage/'source.json',{'steam':str(src)})
            backup=None
            if incomplete:
                # Keep all existing files, including any interrupted mod changes.
                # Never invent a loadout for an unknown runtime.
                key=lp.PROFILE/'modio-key.dpapi'
                if key.is_file():lp.copy_verified(key,stage/key.name)
                backup=HOME/('profile-recovery-'+uuid.uuid4().hex)
                log('Incomplete profile detected. Saving previous profile to '+str(backup))
                os.rename(lp.PROFILE,backup)
            try:os.rename(stage,lp.PROFILE)
            except BaseException:
                if backup is not None and not lp.PROFILE.exists():os.rename(backup,lp.PROFILE)
                raise
            log('Profile initialized successfully.')
        finally:
            if stage.exists():shutil.rmtree(stage)

def sync_plugin(runtime):
    import launcher_profile as lp
    lp.require_closed()
    src=APP/'loader/BepInEx/plugins/JibbersModMenu.dll'
    dst=runtime/'BepInEx/plugins/JibbersModMenu.dll'
    if dst.is_file() and digest(src,'sha256')==digest(dst,'sha256'):return
    if dst.is_file():
        backup=HOME/'plugin-backups'/digest(dst,'sha256')/'JibbersModMenu.dll'
        if not backup.is_file():lp.copy_verified(dst,backup)
    lp.copy_verified(src,dst)

"""Local diagnostic collection and detached launch supervision. No automatic uploads."""
import os,sys,json,time,subprocess,re,platform,zipfile,threading,traceback
from pathlib import Path
import launcher_profile as lp
LOGS=lp.HOME/'logs'
LIMIT=1024*1024
_LOCK=threading.Lock()
def sanitize(value):
    s=str(value)
    secrets=[os.environ.get(k,'') for k in ('JIBBERS_MODIO_KEY','MODIO_KEY','MODIO_API_KEY')]
    try:
        import modio_default as d
        if d.FILE.is_file():secrets.append(d.unprotect(d.FILE.read_bytes()).decode('ascii'))
    except Exception:pass
    try:
        ticket=lp.HOME/'work/multiplayer/room.code'
        if ticket.is_file() and ticket.stat().st_size<=128:secrets.append(ticket.read_text().strip())
    except Exception:pass
    for key in secrets:
        if key:s=s.replace(key,'[redacted]')
    s=re.sub(r'(?i)(authorization\s*[:=]\s*(?:bearer\s+)?|(?:api[_ -]?key|access[_ -]?token|client[_ -]?secret)\s*["\']?\s*[:=]\s*["\']?)[^\s"\'&,;<>]+',r'\1[redacted]',s)
    s=re.sub(r'(?i)(["\']?(?:asset_key|token|room_code|ticket)["\']?\s*[:=]\s*["\']?)[A-Za-z0-9_-]{24,}',r'\1[redacted]',s)
    s=re.sub(r'(?i)https?://[^\s"\'<>?]+\?[^\s"\'<>]+','[URL query redacted]',s)
    for path in (os.environ.get('USERPROFILE',''),os.environ.get('LOCALAPPDATA',''),str(lp.HOME)):
        if path:s=re.sub(re.escape(path),'<local path>',s,flags=re.I)
    s=re.sub(r'(?i)[A-Z]:[\\/]Users[\\/][^\\/\s]+',r'<user home>',s)
    return s
def note(message):
    try:
        with _LOCK:
            LOGS.mkdir(parents=True,exist_ok=True);p=LOGS/'launcher.log'
            if p.exists() and p.stat().st_size>2*LIMIT:os.replace(p,LOGS/'launcher.previous.log')
            with p.open('a',encoding='utf8') as f:f.write(time.strftime('%Y-%m-%d %H:%M:%S ') + sanitize(message)+'\n')
    except Exception:pass
def error_report(exc,stage='Launcher',trace=None):
    from support_codes import classify
    import uuid
    code,title,fix=classify(exc,stage)
    incident=uuid.uuid4().hex[:8]
    ver=Path(__file__).resolve().parents[1]/'version.json'
    try:version=json.loads(ver.read_text())['version']
    except Exception:version='unknown'
    detail=sanitize(trace if trace is not None else ''.join(traceback.format_exception(type(exc),exc,exc.__traceback__)))[:24000]
    report={'code':code,'incident':incident,'title':title,'fix':fix,'stage':sanitize(stage),'version':version,'error':sanitize(str(exc))[:3000],'technical':detail,'time':time.strftime('%Y-%m-%d %H:%M:%S')}
    note('ERROR '+json.dumps(report,ensure_ascii=False))
    try:
        LOGS.mkdir(parents=True,exist_ok=True)
        with _LOCK:
            lp.atomic(LOGS/'last-error.json',report)
    except Exception:pass
    return report
def format_report(r):
    return (f"{r['code']} | Incident {r['incident']}\n{r['title']}\nOperation: {r['stage']}\nVersion: {r['version']}\nTime: {r['time']}\n\nWhat to do:\n{r['fix']}\n\nError:\n{r['error']}\n\nTechnical details:\n{r['technical']}")
def bridge_error(exc,stage):
    r=error_report(exc,stage)
    return r['code']+' / '+r['incident']+': '+r['title']+'. '+r['fix']
def menu_health(text):
    start=text.rfind('[Message: Preloader] BepInEx ')
    if start>=0:text=text[start:]
    if 'Error loading [Jibbers Mod Menu' in text:
        return 'Game menu failed to load: '+('Assembly-CSharp interop dependency' if 'Assembly-CSharp' in text else 'see BepInEx LogOutput.log')
    if 'MENU_CANVAS_OK' in text:return 'ready'
    if 'MENU_LOAD_COMPLETE' in text:return 'plugin initialized'
    return None
def tail(path,limit=LIMIT):
    with path.open('rb') as f:
        size=path.stat().st_size;f.seek(max(0,size-limit));raw=f.read(limit)
    return ('[Earlier content omitted]\n' if size>limit else '')+raw.decode('utf-8',errors='replace')
def status_write(path,data):
    lp.atomic(path,data)
def supervise(argv,cwd,log,status):
    # The supervisor owns the process handle, so exit codes are retained even
    # if the desktop launcher closes or a map restart spawns another game.
    started=time.time();data={'started':time.strftime('%Y-%m-%dT%H:%M:%S%z'),'phase':'starting','log':log.name}
    status_write(status,data)
    try:
        with log.open('wb') as out:
            p=subprocess.Popen(argv,cwd=cwd,env=lp.child_env(),stdin=subprocess.DEVNULL,stdout=out,stderr=subprocess.STDOUT)
            data.update(phase='running',pid=p.pid);status_write(status,data)
            code=p.wait()
        data.update(phase='exited',exit_code=code,exit_hex=f'0x{code & 0xffffffff:08X}',elapsed_seconds=round(time.time()-started,2))
    except Exception as e:
        data.update(phase='failed',error=sanitize(repr(e)),elapsed_seconds=round(time.time()-started,2))
    for name in ('LogOutput.log','ErrorLog.log'):
        try:
            source=Path(cwd)/'BepInEx'/name
            if source.is_file():log.with_name(log.stem+'-'+name).write_text(sanitize(tail(source)),encoding='utf8')
        except Exception:pass
    status_write(status,data);note('Game supervisor: '+json.dumps(data))
    return data
def start_game(exe,logfile):
    LOGS.mkdir(parents=True,exist_ok=True)
    status=logfile.with_suffix('.status.json')
    native=logfile.with_suffix('.native.log')
    python=os.environ['JIBBERS_STUDIO_PYTHON']
    p=subprocess.Popen([python,str(Path(__file__).resolve()),'supervise',str(exe),str(logfile),str(native),str(status)],cwd=lp.RUNTIME,env=lp.child_env(),stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW)
    return p,status
def read_status(path):
    try:return lp.read(path)
    except (OSError,ValueError):return {}
def windows_info():
    script=r"""$ErrorActionPreference='SilentlyContinue'; Get-CimInstance Win32_OperatingSystem | Select Caption,Version,BuildNumber,OSArchitecture | Format-List; Get-CimInstance Win32_Processor | Select Name | Format-List; Get-CimInstance Win32_VideoController | Select Name,DriverVersion | Format-List; Get-WinEvent -FilterHashtable @{LogName='Application';ID=1000,1001,1002;StartTime=(Get-Date).AddDays(-3)} -MaxEvents 250 | Where-Object {$_.Message -match '(?i)Jibbers\.exe'} | Select-Object -First 12 TimeCreated,Id,ProviderName,Message | Format-List"""
    try:
        p=subprocess.run(['powershell.exe','-NoProfile','-NonInteractive','-Command',script],capture_output=True,text=True,errors='replace',timeout=20,creationflags=subprocess.CREATE_NO_WINDOW)
        return ((p.stdout or '')+'\n'+(p.stderr or ''))[-LIMIT:]
    except Exception as e:return 'Windows diagnostic query unavailable: '+str(e)
def export(dest):
    files=[];notes=[]
    recent=sorted(LOGS.glob('player-*.status.json'),key=lambda p:p.stat().st_mtime,reverse=True)[:5]
    for status in recent:
        prefix=status.name.removesuffix('.status.json')
        for p in LOGS.glob(prefix+'.*'):
            if p.is_file() and p.suffix.lower() in ('.log','.json'):files.append(('logs/'+p.name,p))
    # Include previous-version player logs without a status sidecar.
    known={p for _,p in files}
    for p in sorted(LOGS.glob('player-*.log'),key=lambda p:p.stat().st_mtime,reverse=True)[:5]:
        if p not in known:files.append(('logs/'+p.name,p))
    for name in ('launcher.log','launcher.previous.log','last-error.json'):
        files.append(('logs/'+name,LOGS/name))
    for name in ('LogOutput.log','ErrorLog.log'):
        files.append(('BepInEx/'+name,lp.RUNTIME/'BepInEx'/name))
    files.append(('update-error.txt',lp.HOME/'update-error.txt'))
    files.append(('startup-error.txt',lp.HOME/'startup-error.txt'))
    files.append(('profile/loadout.json',lp.STATE))
    # Only text reports explicitly associated with Jibbers. No memory dumps,
    # registry exports, config files, cookies, credentials or environment dumps.
    temp=Path(os.environ.get('TEMP',str(lp.HOME)))
    roots=[LOGS/'unity-crashes',temp/'Jibbers'/'Crashes',temp/'Jibbers Demo'/'Crashes',temp/'Jibbers'/'Jibbers'/'Crashes']
    for root in roots:
        if root.is_dir():
            paths=sorted((p for p in root.rglob('*') if p.is_file() and p.suffix.lower() in ('.log','.txt')),key=lambda p:p.stat().st_mtime,reverse=True)[:5]
            files.extend((f'unity-crash/{len(files)}-{p.name}',p) for p in paths)
    dest=Path(dest);dest.parent.mkdir(parents=True,exist_ok=True)
    tmp=dest.with_name(dest.name+'.part')
    try:
        with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED) as z:
            for name,p in files:
                if not p.is_file():continue
                try:z.writestr(name,sanitize(tail(p)))
                except Exception as e:notes.append(name+': '+sanitize(e))
            version=Path(__file__).resolve().parents[1]/'version.json'
            z.writestr('summary.txt',sanitize('Mod Studio '+(version.read_text() if version.is_file() else 'unknown')+'\n'+platform.platform()+'\n'+time.strftime('%Y-%m-%d %H:%M:%S')+'\nReview before sharing. No dumps or credential files included.\n'+'\n'.join(notes)))
            z.writestr('windows.txt',sanitize(windows_info()))
        os.replace(tmp,dest)
    finally:tmp.unlink(missing_ok=True)
    return dest
if __name__=='__main__':
    if len(sys.argv)==6 and sys.argv[1]=='supervise':
        exe,player,native,status=map(Path,sys.argv[2:])
        crashes=LOGS/'unity-crashes'/player.stem;crashes.mkdir(parents=True,exist_ok=True)
        supervise([str(exe),'-logFile',str(player),'-crash-report-folder',str(crashes)],exe.parent,native,status)
    else:raise SystemExit('Diagnostics helper')

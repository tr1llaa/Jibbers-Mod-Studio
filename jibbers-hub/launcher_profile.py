"""One durable modded game copy. Never write to the seed or the Steam installation."""
import contextlib, errno, csv, hashlib, json, msvcrt, os, pathlib, shutil, subprocess, time, uuid
P=pathlib.Path
HOME=P(os.environ['JIBBERS_STUDIO_HOME']); PROFILE=HOME/'profile'; RUNTIME=PROFILE/'runtime'; DATA=RUNTIME/'Jibbers_Data'; STATE=PROFILE/'loadout.json'; PENDING=PROFILE/'pending.json'
SEED=None
GEAR=('resources.assets','resources.assets.resS'); MAP=('level3','sharedassets1.assets','sharedassets3.assets'); ALL=GEAR+MAP+('globalgamemanagers',)
START={'map':('stock','Demo Map')}
def initial():return {slot:{'id':i,'name':n} for slot,(i,n) in START.items()}
def child_env():
    env={k:v for k,v in os.environ.items() if k.upper() not in ('MODIO_API_KEY','MODIO_KEY','JIBBERS_MODIO_KEY') and not k.upper().startswith('DOORSTOP_')};env.update(SteamAppId='5430710',SteamGameId='5430710',JIBBERS_STUDIO_DIRECT_START='1');return env
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def copy_verified(src,dst):
    dst.parent.mkdir(parents=True,exist_ok=True);tmp=dst.with_name(dst.name+'.'+uuid.uuid4().hex+'.tmp')
    try:
        shutil.copyfile(src,tmp);h=sha(src)
        if sha(tmp)!=h:raise IOError('Copy verification failed: '+src.name)
        os.replace(tmp,dst);return h
    finally:tmp.unlink(missing_ok=True)
def atomic(p,s):
    tmp=p.with_suffix('.new');tmp.write_text(json.dumps(s,indent=2),encoding='utf8');os.replace(tmp,p)
def read(p):return json.loads(p.read_bytes())
@contextlib.contextmanager
def exclusive():
    HOME.mkdir(exist_ok=True,parents=True)
    with (HOME/'launcher.lock').open('a+b') as f:
        if not f.tell():f.write(b'0');f.flush()
        f.seek(0)
        try:msvcrt.locking(f.fileno(),msvcrt.LK_NBLCK,1)
        except OSError:raise RuntimeError('Another launcher operation is in progress.') from None
        try:yield
        finally:f.seek(0);msvcrt.locking(f.fileno(),msvcrt.LK_UNLCK,1)
def game_running():
    r=subprocess.run(['tasklist','/FI','IMAGENAME eq Jibbers.exe','/FO','CSV','/NH'],capture_output=True,timeout=15,check=True,creationflags=subprocess.CREATE_NO_WINDOW)
    if not isinstance(r.stdout,bytes) or not r.stdout.strip():raise RuntimeError('Could not check running game processes. Restart Windows and retry.')
    return b'"jibbers.exe"' in r.stdout.lower()
def require_closed():
    if game_running():raise RuntimeError('Close Jibbers before activating mods, restoring, or launching another copy. Downloads are still available.')
def prepare(log=print):
    from portable_profile import prepare as fn
    return fn(log)
def with_slots(old,slots,mid,name):
    if not slots or not all(isinstance(s,str) and s for s in slots):raise ValueError('No activatable slots in this package.')
    return {**old,**{s:{'id':str(mid),'name':name} for s in slots}}
def is_enabled(loadout,slot):
    rec=(loadout or {}).get(str(slot));return bool(rec.get('enabled',True)) if isinstance(rec,dict) else False
def _toggles():return PROFILE/'toggles'
def _toggle_slot(slot):
    import launcher_toggle as toggle
    slot=str(slot or '').strip().lower()
    if slot=='map':raise RuntimeError('Maps cannot be deactivated or reactivated here. Use Restore starting loadout to change the map.')
    if not toggle.supports(slot):toggle.refusal(slot)
    return slot,toggle
def _toggle_record(loadout,slot,expected_id):
    rec=loadout.get(slot)
    if not isinstance(rec,dict) or not rec.get('id'):raise ValueError('Slot %r is not in the active loadout.'%slot)
    if str(rec['id'])!=str(expected_id):
        raise RuntimeError('Loadout changed since this view was shown: %s is now %r (%s). Refresh and try again.'%(slot,rec.get('name') or rec['id'],rec['id']))
    return rec
def _mark_pending(operation,slot,rec):
    atomic(PENDING,{'operation':operation,'slot':slot,'id':str(rec['id']),'time':time.time()})
def deactivate(slot,expected_id,log=print):
    """Restore one gear slot to verified stock bytes, keeping its mod bytes."""
    slot,toggle=_toggle_slot(slot)
    with exclusive():
        require_closed()
        if PENDING.exists():raise RuntimeError('An earlier change was interrupted. Choose Restore starting loadout before continuing.')
        if not STATE.is_file():raise RuntimeError('No launcher profile was found. Start the launcher again.')
        loadout=read(STATE);rec=_toggle_record(loadout,slot,expected_id)
        if rec.get('enabled',True) is False:
            log('Slot %s is already inactive.'%slot);return 'Already inactive: %s.'%(rec.get('name') or slot)
        _mark_pending('deactivate',slot,rec)
        try:
            toggle.deactivate_slot(slot,DATA,_toggles(),mod_id=str(rec['id']),name=rec.get('name'),log=log)
        except toggle.ToggleRollbackError:
            raise
        except BaseException:
            PENDING.unlink(missing_ok=True);raise
        new=dict(loadout);new[slot]={**rec,'enabled':False}
        try:
            atomic(STATE,new)
        except BaseException:
            try:toggle.reactivate_slot(slot,DATA,_toggles(),mod_id=str(rec['id']),log=log)
            except Exception:pass
            PENDING.unlink(missing_ok=True);raise
        PENDING.unlink(missing_ok=True)
        return 'Deactivated %s (%s); stock bytes restored for that slot only.'%(rec.get('name') or rec['id'],slot)
def reactivate(slot,expected_id,log=print):
    """Write the exact saved mod bytes for one slot back into the profile."""
    slot,toggle=_toggle_slot(slot)
    with exclusive():
        require_closed()
        if PENDING.exists():raise RuntimeError('An earlier change was interrupted. Choose Restore starting loadout before continuing.')
        if not STATE.is_file():raise RuntimeError('No launcher profile was found. Start the launcher again.')
        loadout=read(STATE);rec=_toggle_record(loadout,slot,expected_id)
        if rec.get('enabled',True) is not False:
            log('Slot %s is already active.'%slot);return 'Already active: %s.'%(rec.get('name') or slot)
        _mark_pending('reactivate',slot,rec)
        try:
            toggle.reactivate_slot(slot,DATA,_toggles(),mod_id=str(rec['id']),log=log)
        except toggle.ToggleRollbackError:
            raise
        except BaseException:
            PENDING.unlink(missing_ok=True);raise
        new=dict(loadout);new[slot]={k:v for k,v in rec.items() if k!='enabled'}
        try:
            atomic(STATE,new)
        except BaseException:
            try:toggle.deactivate_slot(slot,DATA,_toggles(),mod_id=str(rec['id']),name=rec.get('name'),log=log)
            except Exception:pass
            PENDING.unlink(missing_ok=True);raise
        PENDING.unlink(missing_ok=True)
        return 'Reactivated %s (%s).'%(rec.get('name') or rec['id'],slot)
def reset(log=print):
    with exclusive():
        require_closed(); hashes=read(PROFILE/'baseline/hashes.json');snap=PROFILE/'baseline'
        if not all(sha(snap/n)==hashes[n] for n in ALL):raise RuntimeError('Baseline verification failed. Profile retained for support.')
        growth=0; required=0
        for n in ALL:
            size=(snap/n).stat().st_size
            previous=(DATA/n).stat().st_size if (DATA/n).is_file() else 0
            required=max(required,growth+size)
            growth+=size-previous
        required+=256*1024*1024
        free=shutil.disk_usage(PROFILE).free
        if free<required:raise OSError(errno.ENOSPC,'Not enough disk space to restore profile. Free at least %.2f GB more and retry. Profile and backups were kept.'%((required-free)/1e9))
        if PENDING.exists():
            journal=PROFILE/'recovery-journals'/('pending-'+sha(PENDING)+'.json')
            if not journal.exists():copy_verified(PENDING,journal)
            elif sha(journal)!=sha(PENDING):raise RuntimeError('Recovery journal backup verification failed. Profile retained for support.')
        atomic(PENDING,{'operation':'restore'});log('Restoring the original launcher loadout…')
        for n in ALL:copy_verified(snap/n,DATA/n)
        atomic(STATE,initial());shutil.rmtree(_toggles(),ignore_errors=True);PENDING.unlink();return 'Restored the starting map and outfit.'
def restore_map(log=print):
    with exclusive():
        require_closed()
        if PENDING.exists():raise RuntimeError('Profile recovery required.')
        before=read(STATE);snap=PROFILE/'baseline';hashes=read(snap/'hashes.json')
        if not all(sha(snap/n)==hashes[n] for n in MAP):raise RuntimeError('Invalid baseline map.')
        work=HOME/'work';work.mkdir(exist_ok=True);txn=work/('map-restore-'+uuid.uuid4().hex);txn.mkdir()
        marked=False
        try:
            for n in MAP:copy_verified(DATA/n,txn/n)
            atomic(PENDING,{'operation':'restore-map'});marked=True
            for n in MAP:copy_verified(snap/n,DATA/n)
            atomic(STATE,{**before,'map':initial()['map']});PENDING.unlink();marked=False
            return 'Stock map restored; gear preserved.'
        except BaseException:
            if marked:
                for n in MAP:copy_verified(txn/n,DATA/n)
                atomic(STATE,before);PENDING.unlink();marked=False
            raise
        finally:
            if not marked:shutil.rmtree(txn,ignore_errors=True)
def activate(item,src,log=print):
    import launcher_maps, launcher_gear
    mid=int(item['id']);ismap='map' in {s.lower() for s in item.get('tags',[])} or any(src.rglob('*.jbrmap'));files=MAP if ismap else GEAR
    with exclusive():
        require_closed()
        if PENDING.exists():raise RuntimeError('An earlier change was interrupted. Choose Restore starting loadout before continuing.')
        before=read(STATE);work=HOME/'work';work.mkdir(exist_ok=True);txn=work/('transaction-'+uuid.uuid4().hex);txn.mkdir();marked=False
        try:
            log('Saving current profile before activation…');
            for n in files:copy_verified(DATA/n,txn/n)
            require_closed();atomic(PENDING,{'operation':'activate','id':mid});marked=True
            mod=launcher_maps if ismap else launcher_gear; result=mod.activate(mid,src,DATA,work/('maps' if ismap else 'gear'),log=log);slots=result.get('slots')
            notes=[str(e.get('reason') or e.get('limitation')) for e in result.get('entries',[]) if e.get('reason') or e.get('limitation')]
            if not slots or result.get('ok') is False:
                message=result.get('message') or '; '.join(notes) or 'No supported content in this package.'
                if ismap: message=f"Map {mid} ({item['name']}): {message}"
                raise ValueError(message)
            new=with_slots(before,slots,mid,item['name']);atomic(STATE,new);PENDING.unlink();marked=False
            for s in slots:shutil.rmtree(_toggles()/str(s),ignore_errors=True)
            return 'Active: '+item['name']+' ('+', '.join(slots)+')'+(' — '+'; '.join(notes) if notes else '')
        except Exception:
            if marked:
                log('Activation did not finish; restoring previous profile…');require_closed()
                for n in files:copy_verified(txn/n,DATA/n)
                atomic(STATE,before);PENDING.unlink();marked=False
            raise
        finally:
            if not marked:shutil.rmtree(txn,ignore_errors=True)
def launch(log=print):
    with exclusive():
        require_closed()
        if PENDING.exists():raise RuntimeError('Profile recovery required. Choose Restore starting loadout.')
        from portable_profile import sync_plugin
        sync_plugin(RUNTIME)
        import ingame_menu_bridge
        ingame_menu_bridge.export()
        from diagnostics import start_game,read_status,note
        exe=RUNTIME/'Jibbers.exe';logs=HOME/'logs';logs.mkdir(exist_ok=True);logfile=logs/('player-'+time.strftime('%Y%m%d-%H%M%S')+'-'+uuid.uuid4().hex[:6]+'.log');p,status=start_game(exe,logfile);log('Starting the modded profile…')
        for _ in range(480):
            state=read_status(status)
            if state.get('phase') in ('failed','exited') or p.poll() is not None:raise RuntimeError('Private game exited at startup: '+str(state.get('exit_hex',state.get('error','unknown')))+'. Click Export diagnostics.')
            if logfile.is_file() and str(DATA).replace('\\','/').lower()+'/unitysubsystems' in logfile.read_text(errors='replace')[:18000].replace('\\','/').lower():return 'Modded game running (PID %s).'%state.get('pid','starting')
            time.sleep(.25)
        raise RuntimeError('Game started but its data path was not confirmed. See '+str(logfile))

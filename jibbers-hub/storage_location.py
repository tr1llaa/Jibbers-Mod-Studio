"""Verified relocation of the private data root, retaining its legacy Windows path."""
import contextlib, ctypes, hashlib, msvcrt, os, shutil, stat, subprocess, sys, time, uuid
from pathlib import Path

FOLDER = 'JibbersModStudioData'
LOCKS = {'bootstrap.lock', 'launcher.lock'}
MARKER = '.jms-relocated-data'
def reparse(p):
    return bool(p.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)
def physical(home):
    return Path(home).resolve(strict=True)
def game_running():
    r = subprocess.run(['tasklist','/FI','IMAGENAME eq Jibbers.exe','/FO','CSV','/NH'],
                       capture_output=True, check=True, timeout=15, creationflags=subprocess.CREATE_NO_WINDOW)
    if not r.stdout.strip(): raise RuntimeError('Could not check running game processes.')
    return b'"jibbers.exe"' in r.stdout.lower()
def check_closed():
    if game_running(): raise RuntimeError('Close Jibbers before moving its data.')
@contextlib.contextmanager
def lock(path, wait=0):
    with path.open('a+b') as f:
        if not f.tell(): f.write(b'0'); f.flush()
        deadline=time.monotonic()+wait
        while True:
            f.seek(0)
            try: msvcrt.locking(f.fileno(),msvcrt.LK_NBLCK,1); break
            except OSError:
                if time.monotonic()>=deadline: raise RuntimeError('Another launcher is still running. Close all launchers and retry.')
                time.sleep(.2)
        try: yield
        finally: f.seek(0); msvcrt.locking(f.fileno(),msvcrt.LK_UNLCK,1)
def inventory(root):
    """Refuse reparse points instead of following them outside the data root."""
    files={}; dirs=[]
    def fail(e): raise e
    for b,ds,fs in os.walk(root,followlinks=False,onerror=fail):
        base=Path(b)
        for n in ds:
            p=base/n
            if reparse(p): raise RuntimeError('Linked directory inside data: '+str(p))
            dirs.append(p.relative_to(root))
        for n in fs:
            p=base/n; rel=p.relative_to(root)
            if len(rel.parts)==1 and n in LOCKS: continue
            if reparse(p): raise RuntimeError('Linked file inside data: '+str(p))
            s=p.stat()
            if not stat.S_ISREG(s.st_mode): raise RuntimeError('Unsupported file: '+str(p))
            files[rel]=(s.st_size,s.st_mtime_ns)
    return files, sorted(dirs)
def digest(p):
    with p.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()
def destination(home,parent):
    source=physical(home); parent=Path(parent).resolve(strict=True)
    if not parent.is_dir(): raise ValueError('Choose an existing local folder.')
    if ctypes.windll.kernel32.GetDriveTypeW(str(parent.anchor))!=3:
        raise ValueError('Choose a fixed local drive, not a network or removable drive.')
    dest=parent/FOLDER
    if dest==source or dest.is_relative_to(source) or source.is_relative_to(dest):
        raise ValueError('Choose a folder outside the current data location.')
    if dest.exists() or os.path.lexists(dest): raise ValueError('Destination already exists. Choose a different parent folder.')
    if any(c in str(dest) for c in '%!&|<>^\r\n"'): raise ValueError('Choose a path without command-shell special characters.')
    return dest
def junction(alias,target):
    if any(c in str(alias)+str(target) for c in '%!&|<>^\r\n"'):
        raise ValueError('Unsupported special character in relocation path.')
    # mklink /J uses a local directory junction, not an elevated symlink.
    cmd=f'mklink /J "{alias}" "{target}"'
    exe=os.environ.get('COMSPEC',r'C:\Windows\System32\cmd.exe')
    r=subprocess.run(f'"{exe}" /d /v:off /c {cmd}',executable=exe,
                     capture_output=True,timeout=30,creationflags=subprocess.CREATE_NO_WINDOW)
    if r.returncode or not alias.is_dir() or not reparse(alias) or physical(alias)!=target:
        raise RuntimeError('Could not create the data compatibility junction.')
def relocate(home,parent,progress=print):
    alias=Path(os.path.abspath(home)); source=physical(alias)
    dest=destination(alias,parent)
    if not (source/'profile/loadout.json').is_file() or not (source/'profile/runtime/Jibbers.exe').is_file():
        raise RuntimeError('No complete private game profile was found.')
    if (source/'profile/pending.json').exists():
        raise RuntimeError('An interrupted profile change must be repaired before moving data.')
    linked=reparse(alias)
    if linked and not (source/MARKER).is_file():
        raise RuntimeError('Existing external data link is not managed by Mod Studio. Move it manually.')
    token=uuid.uuid4().hex
    stage=dest.with_name(dest.name+'.moving-'+token)
    backup=alias.with_name(alias.name+'.previous-'+token)
    committed=False; renamed=False; staged=False; promoted=False
    with lock(alias.parent/(alias.name+'.migration.lock')):
        try:
            with lock(source/'bootstrap.lock',wait=30),lock(source/'launcher.lock',wait=10):
                check_closed()
                files,dirs=inventory(source); total=sum(s[0] for s in files.values())
                if shutil.disk_usage(dest.parent).free < total+64*1024**2:
                    raise RuntimeError('Not enough free space at destination for a verified copy.')
                stage.mkdir(); staged=True
                for rel in dirs: (stage/rel).mkdir(parents=True,exist_ok=True)
                done=0
                for rel,(size,mtime) in files.items():
                    src=source/rel; dst=stage/rel
                    dst.parent.mkdir(parents=True,exist_ok=True)
                    shutil.copy2(src,dst)
                    if digest(src)!=digest(dst): raise IOError('Copy verification failed: '+str(rel))
                    done+=size
                    progress(f'Verifying data: {done/2**30:.2f} / {total/2**30:.2f} GiB')
                if inventory(source)!=(files,dirs): raise RuntimeError('Source changed during copy. Retry with all launchers closed.')
                (stage/MARKER).write_text('Jibbers Mod Studio relocation\n',encoding='utf8')
                check_closed()
            # The legacy bootstrap holds its lock in the data folder, so close
            # both file handles before renaming. A new lock holder blocks rename.
            if inventory(source)!=(files,dirs): raise RuntimeError('Data changed before switch.')
            check_closed()
            if os.path.lexists(dest): raise RuntimeError('Destination appeared during copy.')
            stage.rename(dest); promoted=True
            alias.rename(backup); renamed=True
            junction(alias,dest)
            committed=True
            progress('Verified new location. Reclaiming old storage...')
            try:
                if linked:
                    # Preserve absolute paths previously exported using the physical root.
                    old=source.with_name(source.name+'.previous-'+token)
                    source.rename(old)
                    try: junction(source,dest)
                    except BaseException:
                        if os.path.lexists(source) and reparse(source): source.rmdir()
                        if not os.path.lexists(source): old.rename(source)
                        raise
                    backup.rmdir()
                    shutil.rmtree(old)
                else: shutil.rmtree(backup)
            except Exception as e:
                return dest, f'Data moved successfully, but some old files remain near {source if linked else backup}. {e}'
            return dest, 'Data moved successfully. Restart Mod Studio.'
        except BaseException:
            if renamed and not committed:
                if os.path.lexists(alias) and reparse(alias) and physical(alias)==dest: alias.rmdir()
                if not os.path.lexists(alias): backup.rename(alias)
                else: raise RuntimeError('Original data preserved at '+str(backup)+'; contact support before restarting.')
            raise
        finally:
            if staged and not committed:
                if stage.exists(): shutil.rmtree(stage,ignore_errors=True)
                # Only remove the verified destination if the original alias
                # was restored (never destroy the only accessible copy).
                if promoted and dest.exists() and os.path.lexists(alias) and physical(alias)==source and not backup.exists():
                    shutil.rmtree(dest,ignore_errors=True)

def helper(home,parent):
    import tkinter as tk
    from tkinter import ttk,messagebox
    import queue,threading
    r=tk.Tk();r.title('Jibbers Mod Studio — Move data');r.geometry('540x230');r.resizable(False,False)
    ttk.Label(r,text='Moving your private game data',font=('Segoe UI',16,'bold')).pack(pady=(20,10))
    msg=tk.StringVar(value='Waiting for the launcher to close...')
    ttk.Label(r,textvariable=msg,wraplength=500).pack(padx=20,pady=10)
    bar=ttk.Progressbar(r,mode='indeterminate',length=470);bar.pack(pady=8);bar.start(12)
    q=queue.Queue();r.protocol('WM_DELETE_WINDOW',lambda:None)
    def work():
        try:q.put(('done',relocate(home,parent,lambda s:q.put(('progress',s)))))
        except Exception as e:q.put(('error',str(e)))
    def poll():
        while not q.empty():
            kind,value=q.get()
            if kind=='progress':msg.set(value);continue
            bar.stop()
            if kind=='done':messagebox.showinfo('Storage location',str(value[0])+'\n\n'+value[1],parent=r)
            else:messagebox.showerror('Storage move failed',value+'\n\nOriginal data is retained unless the message says otherwise.',parent=r)
            r.destroy();return
        r.after(100,poll)
    threading.Thread(target=work,daemon=False).start();r.after(100,poll);r.mainloop()
if __name__=='__main__':
    helper(sys.argv[1],sys.argv[2])

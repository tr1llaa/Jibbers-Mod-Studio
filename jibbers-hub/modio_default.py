"""User-scoped DPAPI credential; plaintext exists only in launcher process memory."""
import ctypes as c
from ctypes import wintypes as w
import os
import tempfile
from pathlib import Path
# Fixed, per-Windows-user location independent of install/version/profile.
# Do not require a game installation or import game profile code.
FILE=Path(os.environ['LOCALAPPDATA'])/'JibbersModStudio'/'credentials'/'modio-key.dpapi'
def legacy_file():
    home=os.environ.get('JIBBERS_STUDIO_HOME')
    return Path(home)/'profile'/'modio-key.dpapi' if home else None
KEYS=('JIBBERS_MODIO_KEY','MODIO_API_KEY','MODIO_KEY')
class Blob(c.Structure):
    _fields_=[('cbData',w.DWORD),('pbData',c.POINTER(c.c_ubyte))]
def _crypt(data,encrypt):
    buf=(c.c_ubyte*len(data)).from_buffer_copy(data)
    src=Blob(len(data),buf);dst=Blob()
    lib=c.WinDLL('crypt32',use_last_error=True)
    fn=lib.CryptProtectData if encrypt else lib.CryptUnprotectData
    fn.argtypes=[c.POINTER(Blob),c.c_void_p,c.c_void_p,c.c_void_p,c.c_void_p,w.DWORD,c.POINTER(Blob)]
    fn.restype=w.BOOL
    if not fn(c.byref(src),None,None,None,None,1,c.byref(dst)):
        raise OSError('Windows credential encryption/decryption failed')
    try:return c.string_at(dst.pbData,dst.cbData)
    finally:
        c.memset(dst.pbData,0,dst.cbData)
        free=c.WinDLL('kernel32').LocalFree
        free.argtypes=[c.c_void_p];free.restype=c.c_void_p
        free(dst.pbData)
def protect(data):return _crypt(data,True)
def unprotect(data):return _crypt(data,False)

def _validate(key):
    key=key.strip()
    if not key or len(key)>256 or not key.isascii() or any(ch.isspace() or ord(ch)<33 or ord(ch)>126 for ch in key):
        raise ValueError('Invalid API key format')
    return key

def _install(blob,replace):
    FILE.parent.mkdir(parents=True,exist_ok=True)
    fd,tmp=tempfile.mkstemp(prefix='modio-',suffix='.new',dir=FILE.parent)
    try:
        with os.fdopen(fd,'wb') as f:
            f.write(blob);f.flush();os.fsync(f.fileno())
        if replace:os.replace(tmp,FILE)
        else:
            # On Windows rename is atomic and refuses an existing destination.
            # Concurrent migration must never replace a launcher-saved key.
            try:os.rename(tmp,FILE)
            except FileExistsError:pass
    finally:Path(tmp).unlink(missing_ok=True)

def _read(path):
    if not path.is_file() or path.stat().st_size>65536:
        raise ValueError('Invalid credential file')
    return _validate(unprotect(path.read_bytes()).decode('ascii'))

def _publish(key):
    # Only this Python helper/launcher process receives the plaintext.
    os.environ[KEYS[0]]=key
    return True

def save_default(key):
    key=_validate(key)
    _install(protect(key.encode('ascii')),replace=True)
    _publish(key)

def load_default():
    # Canonical key always wins over stale environment/profile data.
    # Reread it each time so existing helpers see key changes across versions.
    if FILE.exists():
        try:return _publish(_read(FILE))
        except (OSError,UnicodeError,ValueError):
            for name in KEYS:os.environ.pop(name,None)
            return False
    old=legacy_file()
    if old is not None and old.is_file():
        try:
            key=_read(old)
            _install(protect(key.encode('ascii')),replace=False)
            return _publish(_read(FILE))
        except (OSError,UnicodeError,ValueError):
            for name in KEYS:os.environ.pop(name,None)
            return False
    for name in KEYS:
        try:return _publish(_validate(os.environ.get(name,'')))
        except ValueError:continue
    return False

if __name__=='__main__':
    import sys
    if sys.argv[1:]==['set-stdin']:
        save_default(sys.stdin.readline())
        print('Default credential saved with Windows DPAPI',flush=True)
    else:raise SystemExit('Use set-stdin')

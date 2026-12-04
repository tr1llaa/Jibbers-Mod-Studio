"""User-scoped DPAPI credential; plaintext exists only in launcher process memory."""
import ctypes as c
from ctypes import wintypes as w
import os
from pathlib import Path
import launcher_profile as lp

FILE=lp.PROFILE/'modio-key.dpapi'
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

def save_default(key):
    key=key.strip()
    if not key or len(key)>256 or not key.isascii() or any(ch.isspace() for ch in key):
        raise ValueError('Invalid API key format')
    FILE.parent.mkdir(parents=True,exist_ok=True)
    tmp=FILE.with_suffix('.new')
    tmp.write_bytes(protect(key.encode('ascii')))
    os.replace(tmp,FILE)
    os.environ[KEYS[0]]=key
def load_default():
    if any(os.environ.get(k,'').strip() for k in KEYS):return True
    if not FILE.is_file():return False
    try:
        os.environ[KEYS[0]]=unprotect(FILE.read_bytes()).decode('ascii')
        return True
    except (OSError,UnicodeError):return False
if __name__=='__main__':
    import sys
    if sys.argv[1:]==['set-stdin']:
        save_default(sys.stdin.readline())
        print('Default credential saved with Windows DPAPI',flush=True)
    else:raise SystemExit('Use set-stdin')

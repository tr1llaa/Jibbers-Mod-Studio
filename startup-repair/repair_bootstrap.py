from pathlib import Path
import ast, os, shutil, sys
OLD = """def game_running():
    r=subprocess.run(['tasklist','/FI','IMAGENAME eq Jibbers.exe','/FO','CSV','/NH'],capture_output=True,text=True,creationflags=subprocess.CREATE_NO_WINDOW,timeout=10)
    return '"jibbers.exe"' in r.stdout.casefold()
"""
NEW = """def game_running():
    # Process names are ASCII; avoid locale-dependent tasklist text decoding.
    r=subprocess.run(['tasklist','/FI','IMAGENAME eq Jibbers.exe','/FO','CSV','/NH'],capture_output=True,creationflags=subprocess.CREATE_NO_WINDOW,timeout=10)
    if r.returncode != 0 or not isinstance(r.stdout,bytes) or not r.stdout.strip():
        raise RuntimeError('Could not check whether Jibbers is running. Close the game and restart the launcher. If this persists, restart Windows.')
    return b'"jibbers.exe"' in r.stdout.lower()
"""
def repair(p):
    original=p.read_bytes()
    bom=original.startswith(b'\xef\xbb\xbf')
    s=original.decode('utf-8-sig')
    crlf='\r\n' in s
    s=s.replace('\r\n','\n')
    if NEW in s:
        print('Launcher already repaired.')
        return False
    if s.count(OLD)!=1:
        raise RuntimeError('Unrecognized launcher version. No changes made.')
    updated=s.replace(OLD,NEW,1)
    compile(updated,str(p),'exec')
    backup=p.with_name(p.name+'.before-casefold-repair.bak')
    if not backup.exists():
        with backup.open('xb') as f:f.write(original)
    target=p.with_name(p.name+'.casefold-repair.tmp')
    target.write_bytes(updated.replace('\n','\r\n' if crlf else '\n').encode('utf-8-sig' if bom else 'utf-8'))
    os.replace(target,p)
    print('Launcher repaired. Saved maps, outfits and settings were not touched.')
    return True
if __name__=='__main__':
    repair(Path(__file__).resolve().with_name('bootstrap.pyw'))

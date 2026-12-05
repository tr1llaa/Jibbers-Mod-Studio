
import sys,os,errno,json,zipfile,types
from pathlib import Path
from urllib.error import HTTPError
sys.path.insert(0,os.environ['JIBBERS_STUDIO_APP']+'/jibbers-hub')
import diagnostics as d
from support_codes import classify
n=0
def check(ok,label):
 global n
 assert ok,label
 n+=1
 print('PASS',label)
for exc,expected in [
 (OSError(errno.ENOSPC,'Disk full'),'JMS-DISK-01'),
 (RuntimeError('[WinError 112] localized error'),'JMS-DISK-01'),
 (PermissionError('Access denied'),'JMS-FILE-01'),
 (RuntimeError('another activation holds maps.activate.lock'),'JMS-LOCK-01'),
 (HTTPError('https://example.invalid',401,'Unauthorized',{},None),'JMS-API-401'),
 (HTTPError('https://example.invalid',403,'Forbidden',{},None),'JMS-API-403'),
 (HTTPError('https://example.invalid',429,'Rate limited',{},None),'JMS-API-429'),
 (RuntimeError('Assembly-CSharp interop dependency failed'),'JMS-MENU-01'),
 (RuntimeError('Game menu failed to load: see log'),'JMS-MENU-04'),
 (RuntimeError('Map version differs'),'JMS-MAP-02'),
 (RuntimeError('unsupported .jbrmap version 0.9'),'JMS-MAP-03'),
 (RuntimeError('Map references 2 missing mesh reference(s) absent from mesh-library'),'JMS-MAP-04'),
 (RuntimeError('Private game exited at startup'),'JMS-GAME-01'),
 (RuntimeError('Profile recovery required'),'JMS-PROFILE-01'),
 (RuntimeError('Certificate changed'),'JMS-NET-02'),
 (TimeoutError('timed out'),'JMS-NET-01'),
 (RuntimeError('Session disappeared or is full'),'JMS-MP-06'),
 (ValueError('Unexpected test failure'),'JMS-UNKNOWN-01')]:
 check(classify(exc)[0]==expected,expected)
os.environ['MODIO_API_KEY']='synthetic_secret_key_1234567890'
secret=os.environ['MODIO_API_KEY'];asset='a'*48
try:raise ValueError('api_key='+secret+' asset_key='+asset+' URL https://example.invalid?token=hidden-test '+os.environ['USERPROFILE'])
except Exception as exc:r=d.error_report(exc,'Test operation')
formatted=d.format_report(r)
check(secret not in formatted and asset not in formatted and 'hidden-test' not in formatted,'credentials removed from report')
check(os.environ['USERPROFILE'].lower() not in formatted.lower(),'local username path redacted')
check('ValueError' in formatted and 'Test operation' in formatted and json.loads((Path(os.environ['JIBBERS_STUDIO_APP'])/'version.json').read_text())['version'] in formatted,'technical traceback and version preserved')
check((d.LOGS/'last-error.json').is_file() and r['incident'] in (d.LOGS/'launcher.log').read_text(encoding='utf8'),'incident recorded locally')
check(d.menu_health('Error loading [Jibbers Mod Menu 0.4.4]: Assembly-CSharp')=='Game menu failed to load: Assembly-CSharp interop dependency','menu dependency failure detected')
check(d.menu_health('MENU_LOAD_COMPLETE')=='plugin initialized','plugin init distinct from canvas')
check(d.menu_health('Error loading [Jibbers Mod Menu]\n[Message: Preloader] BepInEx 6\nMENU_CANVAS_OK')=='ready','old menu failure ignored')
d.windows_info=lambda:'synthetic system report'
dest=d.export(d.LOGS/'test-diagnostics.zip')
with zipfile.ZipFile(dest) as z:
 check('logs/last-error.json' in z.namelist(),'diagnostics includes last error')
 data=''.join(z.read(name).decode('utf8') for name in z.namelist())
 check(secret not in data and asset not in data,'export credential redaction')
check(d.menu_health('ordinary game log') is None,'no false ready state')
print(n,'support regression checks passed')

"""Session discovery and transactional map selection shared by both menus."""
import hashlib,json,re,socket,ssl,time
from pathlib import Path
import launcher_profile as lp
import launcher_library as lib
import modio_default
ROOT=lp.HOME/'work/multiplayer'
AUTO=ROOT/'auto-join.json'
HOST='45.151.153.75'
PORT=47646
PIN='B7606565E6E0D6BEB3E6B1447CBB67870AB8077AF3D134D16FC46A95B266D5DC'
def validate(row):
    if not isinstance(row,dict):raise ValueError('Invalid session')
    mid=row.get('map_id');digest=row.get('map');name=row.get('map_name')
    if not isinstance(mid,str) or not re.fullmatch(r'stock|[1-9][0-9]{0,15}',mid):raise ValueError('Invalid map ID')
    if not isinstance(digest,str) or not re.fullmatch(r'[a-f0-9]{64}',digest):raise ValueError('Invalid map version')
    if not isinstance(name,str) or not 1<=len(name)<=100 or any(ord(c)<32 or ord(c)==127 for c in name):raise ValueError('Invalid map name')
    return dict(map_id=mid,map=digest,map_name=name)
def beta_access():
    try:code=(ROOT/'room.code').read_text(encoding='ascii').strip()
    except (OSError,UnicodeError):raise RuntimeError('Set your multiplayer beta access code in Settings first.') from None
    if not re.fullmatch(r'[A-Za-z0-9_-]{32,128}',code):raise RuntimeError('Invalid beta access code. Update it in Settings.')
    return code
def save_beta_access(code):
    if not isinstance(code,str) or not re.fullmatch(r'[A-Za-z0-9_-]{32,128}',code.strip()):raise ValueError('Invalid beta access code.')
    ROOT.mkdir(parents=True,exist_ok=True)
    target=ROOT/'room.code';tmp=ROOT/'room.code.new'
    try:
        tmp.write_text(code.strip(),encoding='ascii')
        tmp.replace(target)
    finally:tmp.unlink(missing_ok=True)
def sessions():
    token=beta_access()
    tls=ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    tls.minimum_version=ssl.TLSVersion.TLSv1_2
    tls.load_verify_locations(cafile=str(Path(__file__).with_name('relay.crt')))
    with socket.create_connection((HOST,PORT),timeout=8) as raw:
        with tls.wrap_socket(raw,server_hostname=HOST) as s:
            if hashlib.sha256(s.getpeercert(binary_form=True)).hexdigest().upper()!=PIN:raise RuntimeError('Relay certificate changed')
            s.sendall((json.dumps(dict(type='sessions',version=1,token=token))+'\n').encode())
            with s.makefile('rb') as stream:line=stream.readline(16385)
    if not line.endswith(b'\n') or len(line)>16384:raise RuntimeError('Invalid session response')
    reply=json.loads(line)
    if reply.get('type')!='sessions':raise RuntimeError('Session browser unavailable on this relay version.')
    result=[]
    for row in reply.get('rooms',[])[:16]:
        item=validate(row)
        if type(row.get('players')) is not int or not 1<=row['players']<=8 or row.get('capacity')!=8:raise ValueError('Invalid population')
        result.append(dict(item,players=row['players'],capacity=8))
    return sorted(result,key=lambda x:(-x['players'],x['map_name'].casefold()))
def stock_hash(base):
    h=hashlib.sha256(b'Jibbers stock map v1')
    for name in lp.MAP:h.update(bytes.fromhex(lp.sha(base/name)))
    return h.hexdigest()
def source_hash(src):
    paths=list(src.rglob('*.jbrmap'))
    if len(paths)!=1:raise RuntimeError('Map archive must contain exactly one map.')
    return lp.sha(paths[0])
def maps(refresh=False):
    result={str(x['id']):dict(x,downloaded=True) for x in lib.library() if 'map' in [t.casefold() for t in x['tags']]}
    try:
        for x in lib.catalog('Map',refresh=refresh):
            result.setdefault(str(x['id']),dict(x,downloaded=False))
    except RuntimeError:
        if refresh:raise
    return [dict(id='stock',name='Demo Map',downloaded=True,tags=['Map'])]+sorted(result.values(),key=lambda x:x['name'].casefold())
def prepare_map(mid,expected=None,log=print):
    if mid=='stock':
        digest=stock_hash(lp.PROFILE/'baseline')
        if expected and expected!=digest:raise RuntimeError('Stock map version does not match the session.')
        return dict(id='stock',name='Demo Map',tags=['Map']),None,digest
    if not re.fullmatch(r'[1-9][0-9]{0,15}',str(mid)):raise ValueError('Invalid map ID')
    mid=int(mid)
    item=next((x for x in maps() if str(x['id'])==str(mid)),None)
    if item is None:
        modio_default.load_default()
        item=lib._fetch_mod(mid)
    if 'map' not in [t.casefold() for t in item['tags']]:raise RuntimeError('Selected mod is not a map.')
    log('Checking map download...')
    src=lib.acquire(mid,log=log)
    digest=source_hash(src)
    if expected and digest!=expected:raise RuntimeError('Map version differs from this session. No map was switched.')
    return item,src,digest
def activate_prepared(prepared,log=print):
    item,src,digest=prepared
    lp.require_closed()
    if src is not None:
        if source_hash(src)!=digest:raise RuntimeError('Map source changed after verification.')
        return lp.activate(item,src,log)
    return lp.restore_map(log)
def launch_map(mid,room=None,log=print):
    lp.prepare(log);lp.require_closed()
    AUTO.unlink(missing_ok=True)
    if room:
        beta_access()
        room=validate(room)
        live=next((r for r in sessions() if r['map']==room['map'] and r['map_id']==room['map_id']),None)
        if not live or live['players']>=live['capacity']:raise RuntimeError('Session disappeared or is full. Refresh sessions.')
        if room['map_id']!=str(mid):raise ValueError('Session map mismatch')
    prepared=prepare_map(str(mid),room['map'] if room else None,log)
    activate_prepared(prepared,log)
    if room:
        ROOT.mkdir(parents=True,exist_ok=True);lp.atomic(AUTO,dict(room,expires=time.time()+900))
    try:return lp.launch(log)
    except BaseException:
        AUTO.unlink(missing_ok=True);raise
def start_map(mid,log=print):
    beta_access()
    lp.prepare(log);lp.require_closed();AUTO.unlink(missing_ok=True)
    prepared=prepare_map(mid,log=log);item,src,digest=prepared
    activate_prepared(prepared,log)
    ROOT.mkdir(parents=True,exist_ok=True)
    lp.atomic(AUTO,dict(map_id=str(mid),map=digest,map_name=item['name'],expires=time.time()+900))
    try:return lp.launch(log)
    except BaseException:
        AUTO.unlink(missing_ok=True);raise

"""Read-only MoveSet inventory and verified acquisition. Never changes native poses."""
import json, math, re, uuid
from pathlib import Path
import launcher_library as ll
MAX_FILE=256*1024
MAX_PACKAGE=4*1024*1024
GROUPS=('poses','left-grabs','right-grabs','double-grabs','special-actions')

def unique(pairs):
    out={}
    for k,v in pairs:
        if k in out:raise ValueError('Duplicate JSON key')
        out[k]=v
    return out

def load(path):
    if path.is_symlink() or not 0<path.stat().st_size<=MAX_FILE:raise ValueError('Invalid moveset file size')
    return json.loads(path.read_text(encoding='utf-8-sig'),object_pairs_hook=unique,parse_constant=lambda _:(_ for _ in ()).throw(ValueError('Nonfinite JSON')))

def ident(x):
    if not isinstance(x,str) or str(uuid.UUID(x))!=x.lower():raise ValueError('Invalid pose identifier')
    return x.lower()

def number(x,lo,hi):
    if type(x) not in (int,float) or not math.isfinite(x) or not lo<=x<=hi:raise ValueError('Invalid numeric value')
    return x

def values(x,key,limit=256):
    n=x[key+'-count'];v=x[key]
    if type(n)!=int or not 0<=n<=limit or not isinstance(v,dict) or set(v)!={f'value-{i}' for i in range(n)}:raise ValueError('Invalid '+key+' array')
    return [v[f'value-{i}'] for i in range(n)]

POSE_VERSIONS={'0.1','0.1.2','0.2','0.2.0.1','0.2.1','0.2.1.100','0.2.1.200','0.3.0.1','0.3.0.2','0.3.2','0.3.4','0.4','0.4.0.1','0.4.1','0.5','0.5.1'}
SET_VERSIONS={'0.3.6','0.4.1','0.5','0.5.1','0.5.2'}

def normalize_pose(x):
    x=dict(x)
    if x['version'] not in POSE_VERSIONS:raise ValueError('Unknown pose version '+str(x['version']))
    ident(x['id'])
    if not isinstance(x['name'],str) or not 0<len(x['name'])<=160:raise ValueError('Invalid pose name')
    for g in ('data','left-tweak-data','right-tweak-data','enter-pose-data','exit-pose-data'):
        if g!='data' and g not in x and g+'-count' not in x and x['version'] in {'0.1','0.1.2','0.2','0.2.1'}:
            x[g]={};x[g+'-count']=0
        seq=values(x,g)
        if len(seq)!=57 and not (g!='data' and not seq):raise ValueError('Incompatible pose array length')
        for v in seq:number(v,-10,10)
    for g in ('enter-duration','exit-duration'):
        if g not in x and x['version'] in {'0.1','0.1.2','0.2','0.2.1'}:x[g]=0
        number(x[g],0,60)
    return x

def inspect(root, activation=False):
    root=Path(root).resolve();poses={};sets=[];files=list(root.rglob('*'))
    if len(files)>512:raise ValueError('Too many files')
    for p in files:
        if not p.is_file():continue
        if not p.resolve().is_relative_to(root) or p.is_symlink():raise ValueError('Unsafe path')
        if p.suffix.lower() not in ('.jbrset','.jbrpose'):continue
        x=load(p);key=ident(x['id']);name=x['name']
        if not isinstance(name,str) or not 0<len(name)<=160:raise ValueError('Invalid name')
        if p.suffix.lower()=='.jbrpose':
            if key in poses:raise ValueError('Duplicate pose ID')
            x=normalize_pose(x)
            poses[key]=x
        else:sets.append((key,name,x))
    if not sets or len(sets)>32:raise ValueError('No supported moveset or too many sets')
    out=[];seen=set()
    for key,name,x in sets:
        if key in seen:raise ValueError('Duplicate moveset ID')
        seen.add(key)
        if x['version'] not in SET_VERSIONS:raise ValueError('Unsupported moveset version '+str(x['version']))
        if type(x['type'])!=int or x['type'] not in (0,1):raise ValueError('Unsupported rider type')
        refs=set();counts={}
        for g in GROUPS:
            seq=values(x,g);counts[g]=len(seq)
            for item in seq:
                ref=item['reference'];pid=ref['pose-id']
                if pid!='none':refs.add(ident(pid))
                elif g not in ('special-actions','double-grabs'):raise ValueError('Empty reference outside optional actions')
                if type(ref['mirrored'])!=bool or type(ref['mask'])!=int or not 0<=ref['mask']<=8:raise ValueError('Invalid pose flags')
                number(ref['weight'],0,4)
                if g.endswith('grabs'):
                    number(item['direction-angle'],-720,720);number(item['max-angle'],0,360);lo=number(item['magnitude-min'],0,1);hi=number(item['magnitude-max'],0,1)
                    if lo>hi:raise ValueError('Invalid grab magnitude')
        out.append(dict(name=name,version=x['version'],sport=x['type'],pose_count=counts['poses'],grab_count=sum(counts[g] for g in GROUPS[1:4]),custom_count=len(refs&poses.keys()),external_count=len(refs-poses.keys()),set_id=key))
    if activation:
        return {"sets":[x for _,_,x in sets],"poses":poses}
    return out

def browse(refresh=True):
    # Preserve mod.io ranking; do not reuse the general catalog's date sort.
    rows=[]
    if refresh:
        raw=ll._api_get(ll._GAME_PATH+'/mods',**{'tags-in':'MoveSet','_sort':'-ratings_weighted_aggregate','_limit':100})
        for x in raw.get('data',[]):
            item=ll._normalise(x)
            if 'moveset' in {t.casefold() for t in item['tags']}:rows.append(item)
    return rows

def acquire(mid):
    item=ll._fetch_mod(mid)
    if 'moveset' not in {t.casefold() for t in item['tags']}:raise ValueError('Not a MoveSet')
    f=item['file'];size=f['size']
    if not 0<size<=MAX_PACKAGE or not re.fullmatch(r'[0-9a-fA-F]{32}',f.get('md5','')):raise ValueError('MoveSet requires a bounded, publisher-verified archive')
    return inspect(ll.acquire(mid,log=lambda _:None))

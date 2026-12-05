from pathlib import Path
import json,math,hashlib
MAX_PIECE=1024*1024
PIECES={'top':(2778,'TShirt',1),'pants':(2775,'Pants',0)}
def validate_piece(path,slot):
    path=Path(path)
    layers={'top':1,'pants':0,'accessory':0}
    if slot not in layers or path.is_symlink() or not path.is_file() or path.stat().st_size>MAX_PIECE:raise ValueError('Unsupported cloth file')
    data=json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(data,dict) or data.get('layer')!=layers[slot]:raise ValueError('Cloth layer differs from stock slot')
    if slot=='accessory' and 'angle-pins-count' not in data and 'angle-pins' not in data:
        data['angle-pins-count']=0;data['angle-pins']={}
    for key,limit in [('panels',16),('seams',64),('pins',64),('angle-pins',64)]:
        count=data.get(key+'-count');items=data.get(key)
        if type(count) is not int or not 0<=count<=limit or not isinstance(items,dict) or len(items)!=count or any('item-'+str(i) not in items for i in range(count)):raise ValueError('Invalid '+key+' structure')
    if data['panels-count']<1:raise ValueError('Empty cloth')
    for key in ('size-x','size-y','mask-step'):
        x=data.get(key)
        if type(x) not in (float,int) or not math.isfinite(x) or not (0<x<=4):raise ValueError('Invalid cloth dimensions')
    if data['mask-step']<.006:raise ValueError('Cloth resolution exceeds preview budget')
    def walk(v,depth=0):
        if depth>20:raise ValueError('Excessive nesting')
        if isinstance(v,dict):
            if len(v)>16000:raise ValueError('Oversized object')
            for x in v.values():walk(x,depth+1)
        elif isinstance(v,list):
            if len(v)>16000:raise ValueError('Oversized array')
            for x in v:walk(x,depth+1)
        elif type(v) in (float,int):
            if not math.isfinite(v) or abs(v)>1000000:raise ValueError('Invalid cloth value')
        elif isinstance(v,str) and len(v)>8192:raise ValueError('Oversized cloth string')
    walk(data)
    return data
def stage_piece(source,baseline,piece,slot,destination):
    """Generate same-length private asset candidate; no source mutation."""
    import UnityPy
    source=Path(source);baseline=Path(baseline);destination=Path(destination)
    if destination.exists() or source.resolve()==destination.resolve():raise ValueError('Candidate must be a new file')
    pid,name,layer=PIECES[slot]
    def obj(path):
        env=UnityPy.load(Path(path).read_bytes())
        item=next(x for x in env.objects if x.path_id==pid and x.type.name=='TextAsset')
        d=item.read()
        if d.m_Name!=name:raise ValueError('Unexpected native cloth asset')
        payload=d.m_Script.encode('utf8') if isinstance(d.m_Script,str) else bytes(d.m_Script)
        return payload
    before=obj(source);stock=obj(baseline)
    if len(before)!=len(stock):raise ValueError('Native cloth layout changed')
    data=json.loads(stock) if piece is None else validate_piece(piece,slot)
    compact=json.dumps(data,separators=(',',':'),ensure_ascii=True,allow_nan=False).encode()
    if len(compact)>len(stock):raise ValueError('Cloth definition exceeds native slot capacity')
    payload=compact[:-1]+b' '*(len(stock)-len(compact))+b'}' if piece is not None else stock
    assert json.loads(payload)==data
    raw=source.read_bytes()
    if raw.count(before)!=1:raise ValueError('Cloth asset not uniquely bound')
    off=raw.index(before);after=raw[:off]+payload+raw[off+len(before):]
    assert len(after)==len(raw)
    destination.write_bytes(after)
    if obj(destination)!=payload:destination.unlink();raise ValueError('Candidate re-read failed')
    return {'slot':slot,'path_id':pid,'bytes':len(payload),'panels':data['panels-count'],'sha256':hashlib.sha256(after).hexdigest()}

def equip_top(entry):
    """Local native garment transaction. Call only after the game exits."""
    import launcher_profile as lp,os,shutil,uuid
    if entry.get('slot')!='top' or entry.get('compatibility') not in ('cloth-model','cloth-skin'):raise ValueError('Not a supported top')
    geometry=entry.get('geometry') or ''
    piece=Path(geometry) if geometry else None
    with lp.exclusive():
        lp.require_closed()
        if lp.PENDING.exists():raise RuntimeError('Profile needs recovery before changing clothing.')
        baseline=lp.PROFILE/'baseline/resources.assets'
        if lp.sha(baseline)!=lp.read(baseline.parent/'hashes.json')['resources.assets']:raise RuntimeError('Baseline assets failed verification')
        source=lp.DATA/'resources.assets'
        before=lp.read(lp.STATE)
        work=lp.HOME/'work';work.mkdir(exist_ok=True)
        txn=work/('cloth-transaction-'+uuid.uuid4().hex);txn.mkdir()
        marked=False
        try:
            candidate=txn/'candidate.assets'
            if piece:
                cache=(lp.HOME/'work/ingame-menu/cloth-models').resolve()
                if not piece.resolve().is_relative_to(cache) or piece.is_symlink() or hashlib.sha256(piece.read_bytes()).hexdigest()!=piece.stem.split('-')[-1]:raise ValueError('Garment definition failed integrity check')
            result=stage_piece(source,baseline,piece,'top',candidate)
            import gc;gc.collect()
            lp.copy_verified(source,txn/'original.assets')
            lp.atomic(lp.PENDING,{'operation':'cloth-top','id':entry['id'],'transaction':txn.name});marked=True
            lp.require_closed()
            os.replace(candidate,source)
            if lp.sha(source)!=result['sha256']:raise RuntimeError('Native garment readback failed')
            new=dict(before)
            if entry.get('kind')=='stock':new.pop('top',None)
            else:new['top']={'id':str(entry['id']),'name':entry['name'],'cloth_parent':entry['parent'],'cloth_choice':entry['choice']}
            lp.atomic(lp.STATE,new);lp.PENDING.unlink();marked=False
            return 'Equipped native top: '+entry['name']
        except BaseException:
            if marked:
                if lp.sha(source)!=lp.sha(txn/'original.assets'):lp.copy_verified(txn/'original.assets',source)
                lp.atomic(lp.STATE,before);lp.PENDING.unlink();marked=False
            raise
        finally:
            if not marked:shutil.rmtree(txn,ignore_errors=True)

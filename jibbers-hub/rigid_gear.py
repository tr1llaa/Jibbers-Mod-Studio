"""Bounded, local-only preparation of model geometry. No game asset writes."""
from pathlib import Path
import json,math,re,uuid
MAX_FILE=16*1024*1024
MAX_VERTICES=60000
MAX_INDICES=360000
def _number(x,limit):
    x=float(x)
    if not math.isfinite(x) or abs(x)>limit:raise ValueError('Out-of-range model coordinate')
    return x
def _vector(d,stem,default,limit):
    return [_number(d.get(stem+'-'+axis,default),limit) for axis in 'xyz']
def _index(text,n,optional=False):
    if not text and optional:return -1
    x=int(text);i=x-1 if x>0 else n+x
    if x==0 or not 0<=i<n:raise ValueError('OBJ index out of range')
    return i
def _local_file(root,name,suffix):
    if not isinstance(name,str) or not name or len(name)>160 or '/' in name or chr(92) in name or ':' in name:raise ValueError('Invalid model file name')
    p=root/name
    if p.is_symlink() or p.suffix.lower()!=suffix or not p.is_file() or not p.resolve().is_relative_to(root.resolve()) or p.stat().st_size>MAX_FILE:raise ValueError('Invalid or oversized model file')
    return p
def read_obj(path):
    if path.stat().st_size>MAX_FILE:raise ValueError('OBJ too large')
    v=[];uv=[];normal=[];corners={};positions=[];texcoords=[];normals=[];indices=[];missing_normals=False
    with path.open(encoding='utf-8-sig') as f:
        for line in f:
            if len(line)>8192:raise ValueError('OBJ line too long')
            bits=line.partition('#')[0].split()
            if not bits:continue
            tag=bits[0]
            if tag in ('v','vt','vn'):
                count=2 if tag=='vt' else 3
                if len(bits)<count+1:raise ValueError('Malformed OBJ vector')
                dest=v if tag=='v' else uv if tag=='vt' else normal
                if len(dest)>=MAX_VERTICES:raise ValueError('Too many OBJ source vertices')
                dest.append([_number(x,10000) for x in bits[1:count+1]])
            elif tag=='f':
                if not 4<=len(bits)<=129:raise ValueError('Unsupported face size')
                face=[]
                for token in bits[1:]:
                    fields=token.split('/')
                    if len(fields)>3:raise ValueError('Malformed OBJ face')
                    fields+=['']*(3-len(fields))
                    key=(_index(fields[0],len(v)),_index(fields[1],len(uv),True),_index(fields[2],len(normal),True))
                    if key not in corners:
                        if len(corners)>=MAX_VERTICES:raise ValueError('Too many mesh corners')
                        corners[key]=len(corners);a,b,c=key
                        positions.append(v[a]);texcoords.append(uv[b] if b>=0 else [0,0]);normals.append(normal[c] if c>=0 else [0,0,0]);missing_normals|=c<0
                    face.append(corners[key])
                for i in range(1,len(face)-1):
                    if len(indices)+3>MAX_INDICES:raise ValueError('Too many mesh indices')
                    indices.extend((face[0],face[i+1],face[i]))
    if not positions or not indices:raise ValueError('OBJ contains no mesh')
    return {'positions':positions,'uv':texcoords,'normals':None if missing_normals else normals,'indices':indices}
def prepare_rigid(config):
    config=Path(config)
    if config.is_symlink() or config.stat().st_size>256*1024:raise ValueError('Invalid model config')
    data=json.loads(config.read_text(encoding='utf-8-sig'))
    ident=str(uuid.UUID(data['id']))
    rawslot=str(data.get('slot','')).strip().lower()
    slot={'hat':'helmet','helmet':'helmet','glasses':'goggles','goggles':'goggles','':'accessory','accessory':'accessory'}.get(rawslot)
    if slot is None or data.get('attach-point')!='head' or (config.parent/'piece.json').exists():raise ValueError('Not a supported rigid head model')
    parts=data.get('parts')
    if not isinstance(parts,dict) or not 1<=len(parts)<=8 or data.get('parts-count')!=len(parts):raise ValueError('Invalid model parts')
    setups=data.get('setups') or {}
    setup=setups.get('item-0',{})
    if not isinstance(setup,dict):raise ValueError('Invalid model setup')
    setup_position=_vector(setup,'position',0,4)
    setup_rotation=_vector(setup,'rotation',0,3600)
    setup_scale=_vector(setup,'scale',1,20)
    if any(abs(x)<1e-5 for x in setup_scale):raise ValueError('Invalid setup scale')
    out=[];total_vertices=0;total_indices=0
    for i in range(len(parts)):
        part=parts.get('item-'+str(i))
        if not isinstance(part,dict):raise ValueError('Missing model part')
        path=_local_file(config.parent,part.get('file'),'.obj')
        mesh=read_obj(path)
        total_vertices+=len(mesh['positions']);total_indices+=len(mesh['indices'])
        if total_vertices>MAX_VERTICES or total_indices>MAX_INDICES:raise ValueError('Model exceeds total geometry budget')
        pos=_vector(part,'position',0,4)
        rot=_vector(part,'rotation',0,3600)
        scale=_vector(part,'scale',1,20)
        if any(abs(x)<1e-5 or abs(x)>20 for x in scale):raise ValueError('Invalid model scale')
        if any((abs(v[j]*scale[j])+abs(pos[j]))*max(abs(x) for x in setup_scale)+max(abs(x) for x in setup_position)>8 for v in mesh['positions'] for j in range(3)):raise ValueError('Model bounds exceed rider limit')
        mesh.update(position=pos,rotation=rot,scale=scale)
        out.append(mesh)
    return {'transform_version':2,'setup_position':setup_position,'setup_rotation':setup_rotation,'setup_scale':setup_scale,'id':ident,'slot':slot,'name':str(data.get('name') or ident)[:128],'attach':'head','parts':out,'vertices':total_vertices,'triangles':total_indices//3,'cloth_collider':bool((data.get('cloth-collider') or {}).get('enabled'))}

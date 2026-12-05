import UnityPy,pathlib,json,base64,gzip,struct,copy,numpy as np,time,io
from UnityPy.classes import PPtr
root=pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data'); base=pathlib.Path.home()/'Downloads/JibbersMaps'; back=base/'terrain-test'; stage=base/'fractal-test'; stage.mkdir(exist_ok=True)
j=json.loads((base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text())
e=UnityPy.load(str(back/'sharedassets3.original.assets'))
a=next(o for o in e.objects if o.path_id==686); af=a.assets_file
sc=UnityPy.load(str(back/'level3.original')); os={o.path_id:o for o in sc.objects}
sf=os[94432].assets_file
ids=[93756,93759]; trs=[40506,34276,38240,46437,33999,49310,46844]
childtrs=[34651,39823]; cols=[91332,91335]
count=j['chunks-count']
# Unity cannot auto-connect neighbors with different heightmap resolutions.
resolution_groups={r:i for i,r in enumerate(sorted({c['heightmap-resolution'] for c in j['chunks'].values()}))}
assert count>0 and set(j['chunks'])=={f'value-{i}' for i in range(count)}
def ptr(pid):
    return PPtr(m_FileID=0,m_PathID=pid,assetsfile=sf)
# The shipped terrain hierarchy contains a root behaviour and a child
# MuJoCo HField component in addition to Terrain and TerrainCollider.
# Clone these exact native templates, remapping only component/parent refs.
parent=os[57186].read()
template=(6575,40506,95956,680,34634,94689,697,34651,93756,91332)
nextid=max(os)+1
def extra_terrain(i):
    global nextid
    c=j['chunks'][f'value-{i}']
    remap={pid:nextid+n for n,pid in enumerate(template)}
    nextid+=len(template)
    assert nextid<200000, 'terrain scene object budget exceeded'
    for pid in template:
        src=os[pid]
        q=copy.copy(src); q.path_id=remap[pid]; q.data=None
        if src.type.name=='MonoBehaviour':
            raw=src.get_raw_data()
            fid,gid=struct.unpack_from('<iq',raw)
            assert fid==0 and gid in remap
            raw=struct.pack('<iq',0,remap[gid])+raw[12:]
            if pid==94689:
                # Verified on all seven shipped 228-byte heightfield Geoms:
                # the local Terrain PPtr at byte 100 points to its own child.
                assert len(raw)==228 and struct.unpack_from('<iq',raw,100)==(0,93756)
                raw=raw[:100]+struct.pack('<iq',0,remap[93756])+raw[112:]
            q.set_raw_data(raw)
        else:
            d=q.read()
            if src.type.name=='GameObject':
                for comp in d.m_Component:
                    comp.component=ptr(remap[comp.component.m_PathID])
                d.m_IsActive=True
                if pid==6575: d.m_Name=f'Terrain_{i}'
            elif src.type.name=='Transform':
                d.m_GameObject=ptr(remap[d.m_GameObject.m_PathID])
                d.m_Father=ptr(remap.get(d.m_Father.m_PathID,d.m_Father.m_PathID))
                d.m_Children=[ptr(remap[x.m_PathID]) for x in d.m_Children if x.m_PathID in remap]
                if pid==40506:
                    d.m_LocalPosition.x=c['position-x']+c['size-x']/2
                    d.m_LocalPosition.y=c['position-y']
                    d.m_LocalPosition.z=c['position-z']+c['size-z']/2
                elif pid==34651:
                    d.m_LocalPosition.x=-c['size-x']/2
                    d.m_LocalPosition.z=-c['size-z']/2
            else:
                d.m_GameObject=ptr(remap[d.m_GameObject.m_PathID])
                d.m_TerrainData.m_PathID=1000000+i
                if src.type.name=='Terrain': d.m_GroupingID=resolution_groups[c['heightmap-resolution']];d.m_DrawTreesAndFoliage=True;d.m_TreeDistance=800;d.m_TreeBillboardDistance=100;d.m_TreeMaximumFullLODCount=100
            d.save()
        sf.objects[q.path_id]=q
    parent.m_Children.append(ptr(remap[40506]))
    return remap[40506],remap[34651],remap[93756],remap[91332]

# Allocate all extra objects before editing the templates.
routes=[(trs[i],childtrs[i],ids[i],cols[i]) for i in range(min(count,2))]
routes.extend(extra_terrain(i) for i in range(2,count))
if count>2: parent.save()
for i in range(min(count,2),7):
    tr=os[trs[i]].read(); g=os[tr.m_GameObject.m_PathID].read()
    g.m_IsActive=False; g.save()
g=os[1755].read();g.m_IsActive=False;g.save()

for i,(root_id,child_id,terrain_id,col_id) in enumerate(routes):
    c=j['chunks'][f'value-{i}']; N=c['heightmap-resolution']; side=(N-1)//16
    if N<17 or N>4097 or (N-1)%16 or side & (side-1):
        raise ValueError(f'chunk {i}: unsupported terrain resolution {N}')
    with gzip.GzipFile(fileobj=io.BytesIO(base64.b64decode(c['terrain-data'],validate=True))) as f:
        raw=f.read(N*N*2+1)
    if len(raw)!=N*N*2: raise ValueError(f'chunk {i}: incorrect heightmap byte count')
    src=np.frombuffer(raw,dtype='<u2').reshape(N,N)
    H=(src.astype(np.uint32)*32766//65535).astype(np.int16)
    q=copy.copy(a);q.path_id=700+i if i<2 else 1000000+i;q.data=None
    assert q.path_id not in af.objects
    td=q.read();h=td.m_Heightmap;h.m_Resolution=N;h.m_Levels=side.bit_length()-1
    h.m_Heights=H.ravel().tolist()
    h.m_Scale.x=c['size-x']/(N-1);h.m_Scale.y=c['size-y'];h.m_Scale.z=c['size-z']/(N-1)
    td.m_Name=f'{j["name"]} terrain {i}'
    mi=H[:-1,:-1].reshape(side,16,side,16).min(axis=(1,3))
    ma=H[:-1,:-1].reshape(side,16,side,16).max(axis=(1,3))
    for yshift,xshift in ((0,1),(1,0),(1,1)):
        v=H[yshift:yshift+N-1,xshift:xshift+N-1].reshape(side,16,side,16)
        mi=np.minimum(mi,v.min(axis=(1,3)));ma=np.maximum(ma,v.max(axis=(1,3)))
    pairs=[]; total=0
    while side>=1:
        pairs.extend((np.stack((mi,ma),axis=-1).ravel()/32766.0).tolist());total+=side*side
        if side==1:break
        mi=mi.reshape(side//2,2,side//2,2).min(axis=(1,3));ma=ma.reshape(side//2,2,side//2,2).max(axis=(1,3));side//=2
    h.m_MinMaxPatchHeights=pairs;h.m_PrecomputedError=[0.1]*total
    td.save();af.objects[q.path_id]=q
    # Stock spruce trees use Unity Terrain's native batched instance representation.
    # Reference the stock prefab in resources.assets; do not duplicate its meshes.
    from UnityPy.helpers import TypeTreeHelper
    from UnityPy.streams import EndianBinaryReader
    tree_data=TypeTreeHelper.read_typetree(q._get_typetree_node(),EndianBinaryReader(q.data,endian=q.reader.endian),byte_size=len(q.data),assetsfile=af)
    db=tree_data['m_DetailDatabase']
    db['m_TreeInstances']=[];db['m_TreePrototypes']=[]
    for proto in c.get('tree-prototypes',{}).values():
        if proto.get('object-id')!='tree_spruce' or not proto.get('instances'):continue
        raw=gzip.decompress(base64.b64decode(proto['instances']))
        if len(raw)%28:raise ValueError('Invalid stock tree instance length')
        idx=len(db['m_TreePrototypes'])
        db['m_TreePrototypes'].append({'prefab':{'m_FileID':3,'m_PathID':6094},'bendFactor':0.0,'navMeshLod':0})
        for x,y,z,w,ht,yaw,rgba in struct.iter_unpack('<6fI',raw):
            if not all(np.isfinite(v) for v in (x,y,z,w,ht,yaw)) or not all(-.01<=v<=1.01 for v in (x,y,z)) or not (0<w<20 and 0<ht<20):raise ValueError('Invalid stock tree instance')
            db['m_TreeInstances'].append({'position':{'x':x,'y':y,'z':z},'widthScale':w,'heightScale':ht,'rotation':yaw,'color':{'rgba':rgba},'lightmapColor':{'rgba':4294967295},'index':idx})
    if db['m_TreeInstances']:
        q.save_typetree(tree_data)
        print('Stock terrain trees',i,len(db['m_TreeInstances']),flush=True)
    print('Terrain',i,'resolution',N,'levels',h.m_Levels,'minmax',int(H.min()),int(H.max()),'patches',total,'saved',flush=True)
    if i<2:
        tr=sf.objects[root_id].read()
        tr.m_LocalPosition.x=c['position-x']+c['size-x']/2
        tr.m_LocalPosition.y=c['position-y']
        tr.m_LocalPosition.z=c['position-z']+c['size-z']/2;tr.save()
        ch=sf.objects[child_id].read()
        ch.m_LocalPosition.x=-c['size-x']/2;ch.m_LocalPosition.z=-c['size-z']/2;ch.save()
        ter=sf.objects[terrain_id].read();ter.m_TerrainData.m_PathID=q.path_id;ter.m_GroupingID=resolution_groups[N];ter.m_DrawTreesAndFoliage=True;ter.m_TreeDistance=800;ter.m_TreeBillboardDistance=100;ter.m_TreeMaximumFullLODCount=100;ter.save()
        co=sf.objects[col_id].read();co.m_TerrainData.m_PathID=q.path_id;co.save()
    del H,src,td,h,raw

b=os[94432].get_raw_data();assert b[208:216]==b'Demo Map'; records=[]
def st(s):
    v=s.encode('utf8');return struct.pack('<I',len(v))+v+b'\0'*((-len(v))%4)
for v in j['spawnpoints'].values():
    records.append(st(v['name'])+struct.pack('<9f',*[v['position-'+k] for k in 'xyz'],*[v['rotation-'+k] for k in 'xyz'],*[v['velocity-'+k] for k in 'xyz']))
terrain_ids=[r[2] for r in routes]
new=b[:204]+st(j['name'])+struct.pack('<I',count)+b''.join(struct.pack('<iq',0,i) for i in terrain_ids)+struct.pack('<I',len(records))+b''.join(records)+struct.pack('<3f',*[j['cam-start-position-'+k] for k in 'xyz'])+b[620:]
os[94432].set_raw_data(new)
(stage/'terrain-ids.json').write_text(json.dumps(terrain_ids))
(stage/'sharedassets3.assets').write_bytes(af.save())
(stage/'level3').write_bytes(sf.save())
print('Stage written',[(x.name,x.stat().st_size) for x in stage.iterdir()],flush=True)

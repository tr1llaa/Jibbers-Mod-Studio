"""fractal-build-full.py - build the complete Fractal Point scene:
all 12725 parts (+LOD groups), all 6038 colliders, all 108 spotlights.
Input : fractal-test/level3            (terrain + spawn build, no scenery)
Output: fractal-full/{level3, sharedassets1.assets}

Colliders are realized as MeshCollider components (unit cube / unit capsule mesh scaled per
instance; the map's own mesh for shape 3) because this build's type table has no
BoxCollider/CapsuleCollider entry.  MeshCollider's SerializedType is copied verbatim from the
shipping build's resources.assets so the Unity type-hash matches the real build.
"""
import UnityPy, pathlib, json, copy, math, collections, os, struct
import numpy as np
SKIP = set(filter(None, os.environ.get('KW_SKIP', '').split(',')))
if SKIP:
    print('KW_SKIP =', SKIP, flush=True)
from UnityPy.classes import PPtr
from UnityPy.files.ObjectReader import ObjectReader
from UnityPy.enums import ClassIDType
from UnityPy.helpers.Tpk import get_typetree_node

base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')
stage = base / 'fractal-mesh-stage'
out = base / 'fractal-full'; out.mkdir(exist_ok=True)
G = pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')

print('loading json...', flush=True)
j = json.loads((base / 'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text())
meshids = json.loads((stage / 'mesh-ids.json').read_text())
matids = json.loads((stage / 'material-ids.json').read_text())

# ------------------------------------------------------------ unit collider meshes
def gen_cube():
    quads = [((-0.5, -0.5, -0.5), (-0.5, -0.5, 0.5), (-0.5, 0.5, 0.5), (-0.5, 0.5, -0.5), (-1, 0, 0)),
             ((0.5, -0.5, -0.5), (0.5, 0.5, -0.5), (0.5, 0.5, 0.5), (0.5, -0.5, 0.5), (1, 0, 0)),
             ((-0.5, -0.5, -0.5), (0.5, -0.5, -0.5), (0.5, -0.5, 0.5), (-0.5, -0.5, 0.5), (0, -1, 0)),
             ((-0.5, 0.5, -0.5), (-0.5, 0.5, 0.5), (0.5, 0.5, 0.5), (0.5, 0.5, -0.5), (0, 1, 0)),
             ((-0.5, -0.5, -0.5), (-0.5, 0.5, -0.5), (0.5, 0.5, -0.5), (0.5, -0.5, -0.5), (0, 0, -1)),
             ((0.5, -0.5, 0.5), (0.5, 0.5, 0.5), (-0.5, 0.5, 0.5), (-0.5, -0.5, 0.5), (0, 0, 1))]
    pos, nor, idx = [], [], []
    for a, b, c, d, n in quads:
        k = len(pos); pos += [a, b, c, d]; nor += [n] * 4
        idx += [k, k + 1, k + 2, k, k + 2, k + 3]
    return pos, nor, [(0.0, 0.0)] * len(pos), idx

def gen_capsule(radial=12, rings=5):
    pos, nor, idx, uvs, rows = [], [], [], [], []
    for r in range(rings + 1):
        phi = (math.pi / 2) * r / rings
        rows.append((0.5 + 0.5 * math.cos(phi), 0.5 * math.sin(phi)))
    for r in range(1, rings + 1):
        phi = (math.pi / 2) * r / rings
        rows.append((-0.5 - 0.5 * math.sin(phi), 0.5 * math.cos(phi)))
    for (y, rr) in rows:
        ny = 0.0 if -0.5 <= y <= 0.5 else ((y - 0.5) / 0.5 if y > 0.5 else (y + 0.5) / 0.5)
        for s in range(radial):
            a = 2 * math.pi * s / radial
            pos.append((rr * math.cos(a), y, rr * math.sin(a)))
            v = np.array([math.cos(a), ny, math.sin(a)], float)
            nor.append(tuple(v / max(1e-9, float(np.linalg.norm(v)))))
            uvs.append((s / radial, (y + 1) / 2))
    for r in range(len(rows) - 1):
        for s in range(radial):
            a = r * radial + s; b = r * radial + (s + 1) % radial
            c = (r + 1) * radial + (s + 1) % radial; d = (r + 1) * radial + s
            idx += [a, d, c, a, c, b]
    return pos, nor, uvs, idx

def mesh_payload(pos, nor, uvs, idx):
    n = len(pos)
    tans = np.tile(np.array([1.0, 0.0, 0.0, -1.0], '<f4'), (n, 1))
    data = np.concatenate((np.array(pos, '<f4'), np.array(nor, '<f4'), tans, np.array(uvs, '<f4')), 1).astype('<f4')
    return data.tobytes(), np.array(idx, '<u4').tobytes(), n

print('writing unit collider meshes into sharedassets1...', flush=True)
env1 = UnityPy.load(str(stage / 'sharedassets1.assets'))
af1 = env1.file
mtmpl = next(o for o in env1.objects if o.path_id == 36)
for nm, gen, pid in (('kw_unit_cube', gen_cube(), 102000), ('kw_unit_capsule', gen_capsule(), 102001)):
    pos, nor, uvs, idx = gen
    vb, ib, n = mesh_payload(pos, nor, uvs, idx)
    q = copy.copy(mtmpl); q.path_id = pid; q.data = None; af1.objects[pid] = q
    d = q.read(); d.m_Name = nm
    d.m_VertexData.m_VertexCount = n; d.m_VertexData.m_DataSize = vb
    d.m_IndexFormat = 1; d.m_IsReadable = True; d.m_IndexBuffer = list(ib)
    s = copy.deepcopy(d.m_SubMeshes[0])
    s.firstByte = 0; s.indexCount = len(idx); s.firstVertex = 0; s.vertexCount = n; s.baseVertex = 0; s.topology = 0
    d.m_SubMeshes = [s]
    d.m_MeshLodInfo.m_SubMeshes = [copy.deepcopy(d.m_MeshLodInfo.m_SubMeshes[0])]
    for k in 'xyz':
        setattr(d.m_LocalAABB.m_Center, k, 0.0)
        setattr(d.m_LocalAABB.m_Extent, k, 1.0 if nm.endswith('capsule') else 0.5)
    d.save()
    print('   ', nm, 'verts', n, 'tris', len(idx) // 3, flush=True)
(out / 'sharedassets1.assets').write_bytes(af1.save())
del env1, af1
print('sharedassets1 written', (out / 'sharedassets1.assets').stat().st_size, flush=True)

# ------------------------------------------------------------ scene
print('loading level3...', flush=True)
envL = UnityPy.load(str(base / 'fractal-test/level3'))
af = envL.file
os_ = {o.path_id: o for o in envL.objects}
PARENT, GO_T, TR_T, MF_T, MR_T, LG_T, LIGHT_T = 40762, 1, 33956, 79364, 67554, 91340, 91169
for pid in (PARENT, GO_T, TR_T, MF_T, MR_T, LG_T, LIGHT_T):
    assert pid in os_, ('missing template', pid)
assert max(os_) < 200000
assert set(c.component.m_PathID for c in os_[GO_T].read().m_Component) == {TR_T, MF_T, MR_T}

NODE_LG = get_typetree_node(205, af.version)
TID_MC = None
MC_TMPL = None
if 'colliders' not in SKIP:
    envR = UnityPy.load(str(G / 'resources.assets'))
    st64 = next((copy.copy(t) for t in envR.file.types if t.class_id == 64), None)
    assert st64 is not None
    st64.node = None
    af.types.append(st64)
    TID_MC = len(af.types) - 1
    NODE_MC = get_typetree_node(64, af.version)
    print('MeshCollider type_id', TID_MC, 'hash', st64.old_type_hash.hex(), flush=True)
    mco = next(o for o in envR.objects if o.type.name == 'MeshCollider')
    MC_TMPL = mco.read_typetree(nodes=NODE_MC)
    print('REAL MeshCollider template:', json.dumps(MC_TMPL), flush=True)
    del envR

newid = 300000
def nid():
    global newid
    newid += 1
    return newid - 1
def ptr(i, f=0):
    return PPtr(m_FileID=f, m_PathID=i, assetsfile=af)
def clone(o):
    q = copy.copy(o); q.path_id = nid(); q.data = None; af.objects[q.path_id] = q
    return q, q.read()
def mul(a, b):
    x, y, z, w = a; X, Y, Z, W = b
    return (w*X + x*W + y*Z - z*Y, w*Y - x*Z + y*W + z*X, w*Z + x*Y - y*X + z*W, w*W - x*X - y*Y - z*Z)
def quat_deg(rx, ry, rz):
    a, b, c = [math.radians(v) / 2 for v in (rx, ry, rz)]
    return mul(mul((0, math.sin(b), 0, math.cos(b)), (math.sin(a), 0, 0, math.cos(a))), (0, 0, math.sin(c), math.cos(c)))
def rot_vec(q, v):
    x, y, z, w = q
    tx, ty, tz = 2*(y*v[2] - z*v[1]), 2*(z*v[0] - x*v[2]), 2*(x*v[1] - y*v[0])
    return (v[0] + w*tx + (y*tz - z*ty), v[1] + w*ty + (z*tx - x*tz), v[2] + w*tz + (x*ty - y*tx))
def set_local(tr, pos, sca, q):
    for k, v in zip('xyz', pos):
        setattr(tr.m_LocalPosition, k, v)
    for k, v in zip('xyz', sca):
        setattr(tr.m_LocalScale, k, v)
    for k, v in zip('xyzw', q):
        setattr(tr.m_LocalRotation, k, v)

PARENT_CLS = os_[PARENT].read()

def make_root(name):
    rg, g = clone(os_[GO_T]); rt, t = clone(os_[TR_T])
    g.m_IsActive = True; g.m_Name = name; g.m_Layer = 0
    g.m_Component = g.m_Component[:1]; g.m_Component[0].component = ptr(rt.path_id); g.save()
    t.m_GameObject = ptr(rg.path_id); t.m_Father = ptr(PARENT); t.m_Children = []; t.save()
    PARENT_CLS.m_Children.append(ptr(rt.path_id))
    return rt, t

rt_mesh, t_mesh = make_root('Fractal Point custom mesh objects')
rt_lod, t_lod = make_root('Fractal Point LOD groups')
rt_col, t_col = make_root('Fractal Point colliders')
rt_lit, t_lit = make_root('Fractal Point lights')
PARENT_CLS.save()

def make_part(p, parent_tr, parent_tr_cls):
    name = p['mesh'].split('/')[-1]
    if p['mesh'] not in meshids:
        return None, None
    gg, g = clone(os_[GO_T]); tt, tr = clone(os_[TR_T]); ff, f = clone(os_[MF_T]); rr, r = clone(os_[MR_T])
    g.m_Name = name; g.m_IsActive = True; g.m_Layer = 0
    for c in g.m_Component:
        c.component = ptr({TR_T: tt.path_id, MF_T: ff.path_id, MR_T: rr.path_id}[c.component.m_PathID])
    g.save()
    tr.m_GameObject = ptr(gg.path_id); tr.m_Father = ptr(parent_tr); tr.m_Children = []
    set_local(tr, [p['local-position-'+k] for k in 'xyz'], [p['local-scale-'+k] for k in 'xyz'],
              quat_deg(*[p['local-rotation-'+k] for k in 'xyz']))
    tr.save()
    f.m_GameObject = ptr(gg.path_id); f.m_Mesh = ptr(meshids[p['mesh']], 2); f.save()
    r.m_GameObject = ptr(gg.path_id); r.m_Enabled = True; r.m_CastShadows = p['shadow-casting-mode']
    r.m_Materials = [ptr(matids[json.dumps(m, sort_keys=True)], 4) for m in p['materials'].values()]
    n = j['mesh-library'][p['mesh']]['submesh-count']
    if len(r.m_Materials) != n:
        r.m_Materials = (r.m_Materials + [r.m_Materials[-1]] * n)[:n] if r.m_Materials else [ptr(3, 4)] * n
    r.m_LightmapIndex = r.m_LightmapIndexDynamic = 65535
    r.m_StaticBatchInfo.firstSubMesh = 0; r.m_StaticBatchInfo.subMeshCount = 0
    r.m_StaticBatchRoot = ptr(0); r.m_ProbeAnchor = ptr(0)
    r.m_AdditionalVertexStreams = ptr(0); r.m_EnlightenVertexStream = ptr(0)
    r.m_ForceMeshLod = -1
    r.save()
    parent_tr_cls.m_Children.append(ptr(tt.path_id))
    return tt, rr

# ---------------- parts + LOD groups
placed = lodgroups = missing = 0
for c in j['chunks'].values():
    for obj in c['custom-objects'].values():
        grouped = collections.defaultdict(lambda: collections.defaultdict(list))
        ungrouped = []
        for p in obj['parts'].values():
            (grouped[p['lod-group-index']][p['lod-index']] if p['lod-group-index'] >= 0 else ungrouped).append(p)
        for p in ungrouped:
            tt, rr = make_part(p, rt_mesh.path_id, t_mesh)
            placed += 1 if tt else 0
            missing += 0 if tt else 1
        lgs = {} if 'lod' in SKIP else (obj.get('lod-groups') or {})
        for gi in sorted(grouped):
            lg = lgs.get(f'value-{gi}')
            if lg is None:
                for li in grouped[gi]:
                    for p in grouped[gi][li]:
                        tt, rr = make_part(p, rt_mesh.path_id, t_mesh)
                        placed += 1 if tt else 0
                        missing += 0 if tt else 1
                continue
            gg, g = clone(os_[GO_T]); tt, tr = clone(os_[TR_T]); ll, lo = clone(os_[LG_T])
            g.m_Name = obj['parts']['value-0']['mesh'].split('/')[0] + ' LOD'
            g.m_IsActive = True; g.m_Layer = 0
            tre = next(x for x in g.m_Component if x.component.m_PathID == TR_T)
            ote = next(x for x in g.m_Component if x.component.m_PathID != TR_T)
            tre.component = ptr(tt.path_id); ote.component = ptr(ll.path_id)
            g.m_Component = [tre, ote]; g.save()
            tr.m_GameObject = ptr(gg.path_id); tr.m_Father = ptr(rt_lod.path_id); tr.m_Children = []
            set_local(tr, (0, 0, 0), (1, 1, 1), (0, 0, 0, 1))
            lvl = {}
            for li in sorted(grouped[gi]):
                for p in grouped[gi][li]:
                    pt, pr = make_part(p, tt.path_id, tr)
                    placed += 1 if pt else 0
                    missing += 0 if pt else 1
                    if pr is not None:
                        lvl.setdefault(li, []).append(pr.path_id)
            tr.save()
            ll.save_typetree({'m_GameObject': {'m_FileID': 0, 'm_PathID': gg.path_id},
                              'm_LocalReferencePoint': {'x': lg['local-reference-point-x'], 'y': lg['local-reference-point-y'], 'z': lg['local-reference-point-z']},
                              'm_Size': lg['size'], 'm_FadeMode': lg['fade-mode'],
                              'm_AnimateCrossFading': lg['animate-crossfading'], 'm_LastLODIsBillboard': False,
                              'm_LODs': [{'screenRelativeHeight': lg[f'transition-{i}'],
                                          'fadeTransitionWidth': lg[f'fade-width-{i}'],
                                          'renderers': [{'renderer': {'m_FileID': 0, 'm_PathID': rp}} for rp in lvl.get(i, [])]}
                                         for i in range(lg['transition-count'])],
                              'm_Enabled': True}, nodes=NODE_LG)
            t_lod.m_Children.append(ptr(tt.path_id))
            lodgroups += 1
print('parts placed', placed, 'LOD groups', lodgroups, 'missing-mesh', missing, flush=True)

# Decode Unity Terrain TreeInstance records: normalized XYZ, width/height,
# yaw in radians, packed RGBA. Place original model LODs at source positions.
import base64,gzip
tree_count=0
for chunk in j['chunks'].values():
    for proto in chunk.get('tree-prototypes',{}).values():
        if not proto.get('instances'):continue
        if proto.get('object-id'):
            if proto['object-id']!='tree_spruce':print('Unsupported stock tree prototype',proto['object-id'],flush=True)
            continue
        if not proto.get('parts') or not proto.get('lod-groups'):
            print('Incomplete custom tree prototype skipped',flush=True);continue
        raw=gzip.decompress(base64.b64decode(proto['instances']))
        if len(raw)%28:raise ValueError('Unknown tree instance layout')
        for x,y,z,w,h,yaw,rgba in struct.iter_unpack('<6f4s',raw):
            if not all(math.isfinite(v) for v in (x,y,z,w,h,yaw)) or not all(-.01<=v<=1.01 for v in (x,y,z)) or not (0<w<20 and 0<h<20):raise ValueError('Invalid tree instance')
            pos=tuple(chunk['position-'+k]+v*chunk['size-'+k] for k,v in zip('xyz',(x,y,z)))
            q=quat_deg(0,math.degrees(yaw),0)
            gg,g=clone(os_[GO_T]);tt,tr=clone(os_[TR_T]);ll,lo=clone(os_[LG_T])
            g.m_Name='Imported tree';g.m_IsActive=True;g.m_Layer=0
            tre=next(c for c in g.m_Component if c.component.m_PathID==TR_T);ote=next(c for c in g.m_Component if c.component.m_PathID!=TR_T)
            tre.component=ptr(tt.path_id);ote.component=ptr(ll.path_id);g.m_Component=[tre,ote];g.save()
            tr.m_GameObject=ptr(gg.path_id);tr.m_Father=ptr(rt_lod.path_id);tr.m_Children=[]
            set_local(tr,pos,(w,h,w),q)
            lvl={}
            for p in proto['parts'].values():
                pt,pr=make_part(p,tt.path_id,tr)
                if pr is not None:lvl.setdefault(p['lod-index'],[]).append(pr.path_id)
            tr.save();t_lod.m_Children.append(ptr(tt.path_id))
            lg=next(iter(proto['lod-groups'].values()))
            ll.save_typetree({'m_GameObject':{'m_FileID':0,'m_PathID':gg.path_id},
                'm_LocalReferencePoint':{k:lg['local-reference-point-'+k] for k in 'xyz'},
                'm_Size':lg['size'],'m_FadeMode':0,'m_AnimateCrossFading':False,'m_LastLODIsBillboard':False,
                'm_LODs':[{'screenRelativeHeight':lg['transition-'+str(i)],'fadeTransitionWidth':0.0,
                'renderers':[{'renderer':{'m_FileID':0,'m_PathID':rp}} for rp in lvl.get(i,[])]} for i in range(lg['transition-count'])],
                'm_Enabled':True},nodes=NODE_LG)
            # Native tree collision: retain prototype primitives, transformed into world space.
            tc={}
            for key,col in proto.get('colliders',{}).items():
                if col['shape'] not in (0,2):continue
                col=copy.deepcopy(col)
                offset=rot_vec(q,[col['local-position-x']*w,col['local-position-y']*h,col['local-position-z']*w])
                for k,v,s in zip('xyz',offset,(w,h,w)):
                    col['local-position-'+k]=pos['xyz'.index(k)]+v
                    col['local-scale-'+k]*=s
                col['local-rotation-y']+=math.degrees(yaw)
                tc[key]=col
            chunk['custom-objects']['kw-tree-'+str(tree_count)]={'parts':{},'colliders':tc,'lights':{}}
            tree_count+=1
print('Imported tree instances',tree_count,flush=True)

# ---------------- colliders
def make_meshcollider(go_pid, mesh_file, mesh_pid, convex):
    o = ObjectReader(assets_file=af, reader=os_[TR_T].reader, path_id=nid(), type_id=TID_MC,
                     serialized_type=af.types[TID_MC], class_id=64, type=ClassIDType.MeshCollider,
                     byte_start=0, byte_size=0, is_destroyed=0, is_stripped=0, data=None)
    tree = copy.deepcopy(MC_TMPL)
    tree['m_GameObject'] = {'m_FileID': 0, 'm_PathID': go_pid}
    tree['m_Mesh'] = {'m_FileID': mesh_file, 'm_PathID': mesh_pid}
    tree['m_Convex'] = bool(convex)
    tree['m_Enabled'] = True
    o.save_typetree(tree, nodes=NODE_MC)
    af.objects[o.path_id] = o
    return o.path_id

# Stock rail parent component g: metadata field order and the shipped
# 56-byte rail_long/sign_billboard instances agree on this exact layout.
assist_template = os_[104279]
assist_raw = assist_template.get_raw_data()
assert len(assist_raw)==56 and struct.unpack_from('<q',assist_raw,20)[0]==2082
assert struct.unpack_from('<5i',assist_raw,32)==(1,1,1,1,3)
def make_rail_parent(obj):
    go,g=clone(os_[GO_T]); tt,tr=clone(os_[TR_T])
    mb=copy.copy(assist_template); mb.path_id=nid(); mb.data=None
    raw=bytearray(assist_raw)
    struct.pack_into('<q',raw,4,go.path_id)
    struct.pack_into('<5i',raw,32,1,int(obj['can-stabilize']),int(obj['can-rotate']),
                     int(obj['can-magnetize']),int(obj['intended-up-method']))
    mb.set_raw_data(bytes(raw)); af.objects[mb.path_id]=mb
    g.m_Name='Grind assist frame'; g.m_IsActive=True; g.m_Layer=0
    tre=next(x for x in g.m_Component if x.component.m_PathID==TR_T)
    ote=next(x for x in g.m_Component if x.component.m_PathID!=TR_T)
    tre.component=ptr(tt.path_id); ote.component=ptr(mb.path_id)
    g.m_Component=[tre,ote];g.save()
    tr.m_GameObject=ptr(go.path_id);tr.m_Father=ptr(rt_col.path_id);tr.m_Children=[]
    pos=[obj['position-'+k] for k in 'xyz']
    rot=quat_deg(*[obj['rotation-'+k] for k in 'xyz'])
    set_local(tr,pos,(1,1,1),rot)
    t_col.m_Children.append(ptr(tt.path_id))
    return tt,tr,pos,(-rot[0],-rot[1],-rot[2],rot[3])

"""Fit native grindable primitive colliders to individual source rail mesh pieces.
Each source segment gets its own tight oriented box, not one box for an entire curved rail.
The original render mesh is untouched. This is an approximation, not a mesh solver.
"""
import base64,gzip,math
import numpy as np
def quat_matrix(m):
    # Stable rotation matrix -> quaternion xyzw.
    q=np.empty(4)
    tr=np.trace(m)
    if tr>0:
        s=math.sqrt(tr+1)*2;q[:]=[(m[2,1]-m[1,2])/s,(m[0,2]-m[2,0])/s,(m[1,0]-m[0,1])/s,s/4]
    else:
        i=int(np.argmax(np.diag(m)));j=(i+1)%3;k=(i+2)%3
        s=math.sqrt(max(0,1+m[i,i]-m[j,j]-m[k,k]))*2
        q[i]=s/4;q[j]=(m[j,i]+m[i,j])/s;q[k]=(m[k,i]+m[i,k])/s;q[3]=(m[k,j]-m[j,k])/s
    return tuple(q/np.linalg.norm(q))
def fit(mesh,scale):
    a=np.frombuffer(gzip.decompress(base64.b64decode(mesh['vertices'])),dtype='<f4').reshape(-1,3).astype(float)
    a*=np.asarray(scale)
    if len(a)<4 or not np.isfinite(a).all():raise ValueError('Invalid rail mesh vertices')
    # Deduplication prevents extra UV seam vertices from biasing PCA.
    u=np.unique(np.round(a,5),axis=0)
    _,_,v=np.linalg.svd(u-u.mean(0),full_matrices=False)
    if np.linalg.det(v)<0:v[-1]*=-1
    local=a@v.T
    lo,hi=local.min(0),local.max(0)
    size=np.maximum(hi-lo,.01);center=((lo+hi)/2)@v
    # PCA axes are the columns of the local-to-source rotation matrix.
    return tuple(center),tuple(size),quat_matrix(v.T)

rail_fitted=0
ncol = collections.Counter(); dirs = collections.Counter(); nzcenter = 0
rail_parents=0
for c in ([] if 'colliders' in SKIP else j['chunks'].values()):
    for obj in c['custom-objects'].values():
        rail_frame=None
        for ci, col in enumerate(obj.get('colliders', {}).values()):
            shape = col['shape']
            rail=col.get('surface-type')==2
            qa = quat_deg(*[col['local-rotation-' + k] for k in 'xyz'])
            ls = [col['local-scale-' + k] for k in 'xyz']
            cen = [col['center-' + k] for k in 'xyz']
            fitted_offset=None
            if rail and shape==3 and col['mesh-ref'] in j['mesh-library']:
                center,sca,fit_q=fit(j['mesh-library'][col['mesh-ref']],ls)
                fitted_offset=rot_vec(qa,center)
                qa=mul(qa,fit_q)
                shape=0
                mesh_file,mesh_pid,convex=2,102000,True
                rail_fitted+=1
            elif shape == 0:
                mesh_file, mesh_pid, convex = 2, 102000, True
                sca = [col['size-' + 'xyz'[k]] * ls[k] for k in range(3)]
            elif shape == 2:
                dirs[col['direction']] += 1
                r, h = col['radius'], col['height']
                extra = {0: quat_deg(0, 0, -90), 2: quat_deg(90, 0, 0)}.get(col['direction'], (0, 0, 0, 1))
                qa = mul(extra, qa)
                mesh_file, mesh_pid, convex = 2, 102001, True
                sca = [2 * r * ls[0], (h / 2) * ls[1], 2 * r * ls[2]]
            else:
                if col['mesh-ref'] not in meshids:
                    ncol['skipped-mesh'] += 1
                    continue
                mesh_file, mesh_pid, convex = 2, meshids[col['mesh-ref']], False
                sca = list(ls)
            if any(abs(v) > 1e-6 for v in cen):
                nzcenter += 1
            go, g = clone(os_[GO_T]); tt, tr = clone(os_[TR_T]); mc = make_meshcollider(go.path_id, mesh_file, mesh_pid, convex)
            g.m_Name = f'{"rail " if rail else ""}collider {shape}'; g.m_IsActive = True; g.m_Layer = 0
            tre = next(x for x in g.m_Component if x.component.m_PathID == TR_T)
            ote = next(x for x in g.m_Component if x.component.m_PathID != TR_T)
            tre.component = ptr(tt.path_id); ote.component = ptr(mc)
            g.m_Component = [tre, ote]; g.save()
            base_pos = [col['local-position-' + k] for k in 'xyz']
            off = fitted_offset if fitted_offset is not None else rot_vec(qa, [cen[k] * sca[k] for k in range(3)])
            world_pos=[base_pos[k]+off[k] for k in range(3)]
            tr.m_GameObject=ptr(go.path_id); tr.m_Children=[]
            if rail:
                if rail_frame is None:
                    rail_frame=make_rail_parent(obj); rail_parents+=1
                rt,frame,pos,inv=rail_frame
                tr.m_Father=ptr(rt.path_id)
                set_local(tr,rot_vec(inv,[world_pos[k]-pos[k] for k in range(3)]),sca,mul(inv,qa))
                frame.m_Children.append(ptr(tt.path_id))
            else:
                tr.m_Father=ptr(rt_col.path_id)
                set_local(tr,world_pos,sca,qa)
                t_col.m_Children.append(ptr(tt.path_id))
            tr.save()
            ncol[f'shape{shape}'] += 1
        if rail_frame is not None: rail_frame[1].save()
print('rail assist parents',rail_parents,'fitted mesh rail pieces',rail_fitted,flush=True)
# Inserted in scene builder after native custom collider construction.
# Clone only native static visuals and proven physics/assist components.
# Do not clone LOD manager, custom colour scripts or scene registrations.
def clone_stock_rail(source_tr, parent_id, obj=None):
    orig_tr=os_[source_tr].read()
    orig_go=os_[orig_tr.m_GameObject.m_PathID].read()
    gg,g=clone(os_[orig_tr.m_GameObject.m_PathID]); tt,tr=clone(os_[source_tr])
    g.m_Name='Builtin rail / '+orig_go.m_Name;g.m_IsActive=True
    tr.m_GameObject=ptr(gg.path_id);tr.m_Father=ptr(parent_id);tr.m_Children=[]
    if obj is not None:
        set_local(tr,[obj['position-'+k] for k in 'xyz'],[obj['scale-'+k] for k in 'xyz'],quat_deg(*[obj['rotation-'+k] for k in 'xyz']))
    components=[]
    for cp in orig_go.m_Component:
        src=os_[cp.component.m_PathID]; kind=src.type.name
        if kind=='Transform':dest=tt.path_id
        elif kind in ('MeshFilter','MeshRenderer'):
            q,d=clone(src);d.m_GameObject=ptr(gg.path_id)
            if kind=='MeshRenderer':
                d.m_StaticBatchInfo.firstSubMesh=0;d.m_StaticBatchInfo.subMeshCount=0;d.m_StaticBatchRoot=ptr(0)
                d.m_LightmapIndex=d.m_LightmapIndexDynamic=65535;d.m_ProbeAnchor=ptr(0)
            d.save();dest=q.path_id
        elif kind=='MonoBehaviour':
            raw=bytearray(src.get_raw_data())
            if len(raw)<28 or struct.unpack_from('<q',raw,20)[0] not in (2521,1798,2082):continue
            q=copy.copy(src);q.path_id=nid();q.data=None;struct.pack_into('<q',raw,4,gg.path_id)
            q.set_raw_data(bytes(raw));af.objects[q.path_id]=q;dest=q.path_id
        else:continue
        nc=copy.copy(cp);nc.component=ptr(dest);components.append(nc)
    g.m_Component=components;g.save()
    for ch in orig_tr.m_Children:
        if os_[ch.m_PathID].type.name!='Transform':continue
        tr.m_Children.append(ptr(clone_stock_rail(ch.m_PathID,tt.path_id)))
    tr.save();return tt.path_id
# Instantiate static stock scenery from the original resources file.
# Copy only visual and known static physics components, not moving lift logic.
res=UnityPy.load(str(G/'resources.assets'));ro={x.path_id:x for x in res.objects}
res_templates={'floodlight':9276,'snowcannon':8535,'shotgun_long':11596,'spine_box':12176,'sign_piste':12255,'tube_long':11477,'shotgun_dfd':11694,'s_rail':11494,'dfd_tube':9610,'street_kinked_rail':10963,'quad_kink_rail':11405,'donkeydick_rail':10994,'flat_box':11732,'picnic_table':11470,'street_rail_long':11430,'up_down_box':11457,'rail_long2':12391,'banana_box':12456,'battleship_box':11773,'tube':9241,'t_box':12198,'sign_piste_direction':12125,'donkeydick_tube_short':9417,'donkeydick_tube':9798,'firecracker_rail':12455,'tube_long_raised':9374,'street_rail_short':9774,'teardrop_rail':10239,'stairs_short':10417,'c_rail':9816,'stairs_long':10571,'wave_rail_4_donkey':10095,'wave_rail_3':10703,'wave_rail_5':8645,'rainbow_box':10238,'tube_long2':11922}
res_shell={}
for x in os_.values():
    if x.type.name=='MonoBehaviour':
        b=x.get_raw_data()
        if len(b)>=28:res_shell.setdefault((len(b),struct.unpack_from('<q',b,20)[0]),x)
    else:res_shell.setdefault(x.type.name,x)
def resource_ptr(p):
    if not p.m_PathID:return ptr(0)
    fmap={0:3,1:1,2:5,3:6}
    if p.m_FileID not in fmap:raise ValueError('Unsupported prefab asset file '+str(p.m_FileID))
    return ptr(p.m_PathID,fmap[p.m_FileID])
def clone_resource_component(src):
    shell=res_shell[src.type.name]
    q=copy.copy(shell);q.path_id=nid();q.data=None
    d=src.read();d.set_object_reader(q);af.objects[q.path_id]=q
    return q,d
def clone_resource_static(source_tr,parent_id,obj=None,params=None):
    params=params or {};st=ro[source_tr].read();sg=ro[st.m_GameObject.m_PathID].read()
    gg,g=clone(os_[GO_T]);tt,tr=clone(os_[TR_T])
    g.m_Name='Builtin rail / '+sg.m_Name;g.m_IsActive=sg.m_IsActive;g.m_Layer=sg.m_Layer
    tr.m_GameObject=ptr(gg.path_id);tr.m_Father=ptr(parent_id);tr.m_Children=[]
    if obj is not None:
        g.m_IsActive=True
        set_local(tr,[obj['position-'+k] for k in 'xyz'],[obj['scale-'+k] for k in 'xyz'],quat_deg(*[obj['rotation-'+k] for k in 'xyz']))
    else:
        set_local(tr,[getattr(st.m_LocalPosition,k) for k in 'xyz'],[getattr(st.m_LocalScale,k) for k in 'xyz'],[getattr(st.m_LocalRotation,k) for k in 'xyzw'])
    components=[]
    for cp in sg.m_Component:
        src=ro[cp.component.m_PathID];kind=src.type.name
        if kind=='Transform':dest=tt.path_id
        elif kind in ('MeshFilter','MeshRenderer','Light'):
            q,d=clone_resource_component(src);d.m_GameObject=ptr(gg.path_id)
            if kind=='MeshFilter':d.m_Mesh=resource_ptr(d.m_Mesh)
            elif kind=='MeshRenderer':
                d.m_Materials=[resource_ptr(p) for p in d.m_Materials]
                if sg.m_Name=='Sign' and params.get('color')=='black':d.m_Materials=[ptr(19,3)]
                d.m_StaticBatchInfo.firstSubMesh=0;d.m_StaticBatchInfo.subMeshCount=0
                d.m_StaticBatchRoot=ptr(0);d.m_ProbeAnchor=ptr(0);d.m_LightmapIndex=d.m_LightmapIndexDynamic=65535
            else:
                color=params.get('light-color','#FFFFFF')
                if isinstance(color,str) and len(color)==7:
                    d.m_Color.r,d.m_Color.g,d.m_Color.b=[int(color[i:i+2],16)/255 for i in (1,3,5)]
                d.m_Intensity*=float(params.get('light-intensity',1))
                # The original controller switches these at night; until that
                # controller is supported, keep imported lamps off in daylight.
                d.m_Enabled=False
            d.save();dest=q.path_id
        elif kind=='MonoBehaviour':
            raw=bytearray(src.get_raw_data())
            if len(raw)<28:continue
            sid=struct.unpack_from('<q',raw,20)[0]
            if sid not in (2521,1798,2082):continue
            shell=res_shell.get((len(raw),sid))
            if shell is None:raise ValueError('No scene physics template '+str(sid))
            if sid==2521 and struct.unpack_from('<i',raw,32)[0]==6:
                # Native MuJoCo mesh pointer at offset 88 references resources.
                file_id,mesh_id=struct.unpack_from('<iq',raw,88)
                if mesh_id:struct.pack_into('<i',raw,88,resource_ptr(ptr(mesh_id,file_id)).m_FileID)
            q=copy.copy(shell);q.path_id=nid();q.data=None;struct.pack_into('<q',raw,4,gg.path_id)
            q.set_raw_data(bytes(raw));af.objects[q.path_id]=q;dest=q.path_id
        else:continue
        nc=copy.copy(os_[GO_T].read().m_Component[0]);nc.component=ptr(dest);components.append(nc)
    g.m_Component=components;g.save()
    if sg.m_Name in ('MeshUp1','MeshUp2','MeshDown','MeshFlat'):
        desired={'up1':'MeshUp1','up2':'MeshUp2','down':'MeshDown','flat':'MeshFlat'}.get(params.get('direction'),'MeshUp2')
        g.m_IsActive=sg.m_Name==desired;g.save()
    for ch in st.m_Children:
        if ro[ch.m_PathID].type.name=='Transform':
            tr.m_Children.append(ptr(clone_resource_static(ch.m_PathID,tt.path_id,params=params)))
    tr.save();return tt.path_id

stock_templates={'rail_short':65923,'rail_long':64937,'sign_billboard':66083}
stock_counts=collections.Counter()
# Reconstruct static lift stations and masts from source-local route coordinates.
# This is visual infrastructure only; do not imply boarding/transport support.
def lift_static(ob):
    lift=ob.get('lift')
    if not lift:return 0
    root=np.array([ob['position-'+k] for k in 'xyz'],dtype=float)
    rot=quat_deg(*[ob['rotation-'+k] for k in 'xyz'])
    sca=np.array([ob['scale-'+k] for k in 'xyz'])
    loc=[np.zeros(3)]
    for i in range(lift['masts-count']):
        loc.append(np.array([lift['masts'][f'value-{i}-{k}'] for k in 'xyz']))
    loc.append(np.array([lift['end-position-'+k] for k in 'xyz']))
    pts=[root+np.array(rot_vec(rot,v*sca)) for v in loc]
    for i,point in enumerate(pts):
        if i==0:template=8002
        elif i==len(pts)-1:template=8048
        else:template=10974
        tangent=pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)]
        yaw=math.degrees(math.atan2(tangent[0],tangent[2]))
        inst={**ob}
        for k,v,s in zip('xyz',point,sca):
            inst['position-'+k]=float(v);inst['scale-'+k]=float(s)
            inst['rotation-'+k]=yaw if k=='y' else 0.0
        t_col.m_Children.append(ptr(clone_resource_static(template,rt_col.path_id,inst,{})))
    return len(pts)-2

stock_missing=collections.Counter()
lift_masts=0
for ch in j['chunks'].values():
    for ob in ch.get('objects',{}).values():
        key=ob['id']
        if key=='chairlift' and ob.get('lift'):
            lift_masts+=lift_static(ob)
        elif key in res_templates:
            t_col.m_Children.append(ptr(clone_resource_static(res_templates[key],rt_col.path_id,ob,ob.get('parameters'))))
        elif key in stock_templates:
            t_col.m_Children.append(ptr(clone_stock_rail(stock_templates[key],rt_col.path_id,ob)))
        else:
            stock_missing[key]+=1;continue
        stock_counts[key]+=1
print('lift masts',lift_masts,flush=True)
print('builtin rail instances',dict(stock_counts),'other builtin objects not imported',dict(stock_missing),flush=True)

print('colliders', dict(ncol), 'capsule directions', dict(dirs), 'nonzero-center', nzcenter, flush=True)

# ---------------- lights
nlit = 0
light_enabled=0
light_suppressed=0
for c in ([] if 'lights' in SKIP else j['chunks'].values()):
    for obj in c['custom-objects'].values():
        for lt in obj.get('lights', {}).values():
            ll, lo = clone(os_[LIGHT_T])
            go, g = clone(os_[GO_T]); tt, tr = clone(os_[TR_T])
            g.m_Name = 'map light'; g.m_IsActive = True; g.m_Layer = 0
            tre = next(x for x in g.m_Component if x.component.m_PathID == TR_T)
            ote = next(x for x in g.m_Component if x.component.m_PathID != TR_T)
            tre.component = ptr(tt.path_id); ote.component = ptr(ll.path_id)
            g.m_Component = [tre, ote]; g.save()
            tr.m_GameObject = ptr(go.path_id); tr.m_Father = ptr(rt_lit.path_id); tr.m_Children = []
            set_local(tr, [lt['local-position-' + k] for k in 'xyz'], (1, 1, 1),
                      quat_deg(*[lt['local-rotation-' + k] for k in 'xyz']))
            tr.save()
            lo.m_GameObject = ptr(go.path_id)
            typ=int(lt['type']);intensity=float(lt['intensity']);radius=float(lt['range'])
            safe=typ in (0,2) and math.isfinite(intensity) and 0<=intensity<=10 and math.isfinite(radius) and 0<radius<=40 and light_enabled<16
            lo.m_Enabled=int(safe);light_enabled+=int(safe);light_suppressed+=int(not safe)
            lo.m_Type = typ if typ in (0,2) else 0
            lo.m_Color.r = lt['color-r']; lo.m_Color.g = lt['color-g']; lo.m_Color.b = lt['color-b']; lo.m_Color.a = 1.0
            lo.m_Intensity = max(0,min(intensity,10)) if math.isfinite(intensity) else 0; lo.m_Range = max(.01,min(radius,40)) if math.isfinite(radius) else .01
            lo.m_SpotAngle = lt['spot-angle']; lo.m_InnerSpotAngle = lt['inner-spot-angle']
            lo.m_Shadows.m_Type = lt['shadows']; lo.m_Shadows.m_Strength = lt['shadow-strength']
            lo.m_CullingMask.m_Bits = 0xFFFFFFFF
            lo.m_Lightmapping = 4          # Realtime, as the game's own map lights use
            lo.m_UseColorTemperature = False
            lo.m_BounceIntensity = 1.0
            lo.save()
            t_lit.m_Children.append(ptr(tt.path_id))
            nlit += 1
print('lights', nlit,'daylight enabled',light_enabled,'suppressed',light_suppressed,flush=True)

t_mesh.save(); t_lod.save(); t_col.save(); t_lit.save()
(out / 'level3').write_bytes(af.save())
print('SCENE WRITTEN objects', len(af.objects), 'bytes', (out / 'level3').stat().st_size, flush=True)

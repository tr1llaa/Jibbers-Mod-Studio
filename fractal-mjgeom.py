"""fractal-mjgeom.py - mechanism test for the collision root cause.

The game's interactable colliders are MuJoCo `MjGeom` MonoBehaviours (script (1,2521))
on layer 6, not PhysX MeshColliders. This script byte-clones the demo's OWN MjGeom
templates onto each of our 6038 collider GameObjects, patching ONLY the m_GameObject
PPtr (and choosing the template by shape). No geometry field is invented.

Input : the live installed level3 (vflip snow + full scene + our colliders)
Output: fractal-full/level3.mjgeom   (installed separately; original preserved)
"""
import UnityPy, pathlib, struct, copy, collections, os

LAYER6 = int(os.environ.get('LAYER6', '1'))   # 0 = leave collider GOs on Default; isolates the NRE
print('LAYER6', LAYER6, flush=True)

base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')
GAME = pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')
ORIG = base / 'terrain-test' / 'level3.original'
SRC = base / 'fractal-full' / 'level3'      # pre-MjGeom full scene + vflip snow (md5 2e8f2c7e)
DST = base / 'fractal-full' / os.environ.get('MJ_OUT', 'level3.mjgeom')

def raw(x):
    f = getattr(x, 'get_raw_data', None)
    try: return f() if f else None
    except Exception: return None
def pid(p):
    if p is None: return None
    return p['m_PathID'] if isinstance(p, dict) else getattr(p, 'm_PathID', None)
def comps(go):
    out = []
    for cp in (go.m_Component or []):
        p = getattr(cp, 'component', None)
        if p is None and isinstance(cp, dict): p = cp.get('component', cp)
        q = pid(p)
        out.append((q, cp))
    return out

# --- 1. pull exact working templates out of the demo's original level3 ---
oe = UnityPy.load(str(ORIG))
oo = {x.path_id: x for x in oe.objects}
gon = {x.path_id: getattr(x.read(), 'm_Name', '') for x in oe.objects if x.type.name == 'GameObject'}

def template_for(name, script):
    for x in oe.objects:
        if x.type.name != 'GameObject' or gon.get(x.path_id) != name: continue
        go = x.read()
        for q, _ in comps(go):
            if q not in oo or oo[q].type.name != 'MonoBehaviour': continue
            b = raw(oo[q])
            if b and len(b) >= 28 and struct.unpack_from('<q', b, 20)[0] == script:
                return b
    raise RuntimeError(f'no template {name} script {script}')

T_RAIL = template_for('Rail', 2521)          # 228 bytes, capsule geom
T_BOX = template_for('BoxCollider', 2521)    # 228 bytes, box geom
# Stock grindable box (sign_billboard/Box) is a separate template from
# the ordinary BoxCollider. Validate its actual shape and marker.
rail_box=oo[32413].read()
rail_box_mbs={struct.unpack_from('<q',oo[q].get_raw_data(),20)[0]:oo[q].get_raw_data()
              for q,_ in comps(rail_box) if oo[q].type.name=='MonoBehaviour'}
T_GRIND_BOX=rail_box_mbs[2521]
assert len(T_GRIND_BOX)==228 and struct.unpack_from('<i',T_GRIND_BOX,32)[0]==4
assert len(rail_box_mbs[1798])==32
T_RK = template_for('Rail', 1798)            # 32 bytes, grind marker
assert len(T_RAIL) == 228 and len(T_BOX) == 228 and len(T_RK) == 32
print('templates: rail(228, type=%d) box(228, type=%d) rk(32)' %
      (struct.unpack_from('<i', T_RAIL, 32)[0], struct.unpack_from('<i', T_BOX, 32)[0]), flush=True)

# --- 2. load the live scene ---
env = UnityPy.load(str(SRC))
af = env.files[str(SRC)]
o = {x.path_id: x for x in env.objects}
print('loaded level3 objects', len(o), flush=True)

# shape -> (template, add rk?) ; mesh shape 3 is skipped (needs a MuJoCo mesh asset)
SHAPES = {0: T_BOX, 2: T_RAIL}
counts = collections.Counter()

# fresh path_ids start above the current max
next_id = max(o) + 1

# a real ComponentPair and PPtr to clone the shape from
sample_go = next(x for x in env.objects if x.type.name == 'GameObject')
sample_cp = sample_go.read().m_Component[0]
sample_pptr = getattr(sample_cp, 'component', None)

# stable source objects to clone the object shell from (one per template length)
shells = {}
for x in oe.objects:
    if x.type.name == 'MonoBehaviour':
        b = raw(x)
        if b and len(b)>=28: shells.setdefault((len(b),struct.unpack_from('<q',b,20)[0]), x)

def new_mb(template, go_id):
    global next_id
    q = copy.copy(shells[(len(template),struct.unpack_from('<q',template,20)[0])])
    q.path_id = next_id
    next_id += 1
    b = bytearray(template)
    struct.pack_into('<q', b, 4, go_id)          # m_GameObject pathID (only patch)
    q.set_raw_data(bytes(b))
    af.objects[q.path_id] = q
    return q.path_id

def add_component(go, go_obj, mb_id):
    cp = copy.copy(sample_cp)
    pp = copy.copy(sample_pptr)
    pp.m_FileID = 0
    pp.m_PathID = mb_id
    cp.component = pp
    go.m_Component = list(go.m_Component or []) + [cp]
    go.save()

made = 0
for x in list(env.objects):
    if x.type.name != 'MeshCollider': continue
    mc = x.read()
    g = pid(mc.m_GameObject)
    if g not in o: continue
    go = o[g].read()
    name = go.m_Name or ''
    # collider GOs are named "collider {shape}"
    try: shape = int(name.rsplit(' ', 1)[1])
    except (ValueError, IndexError): shape = None
    if shape not in SHAPES: counts['skipped_' + str(shape)] += 1; continue
    # Classification comes from source surface-type, not geometry shape.
    with_rk=name.startswith('rail collider ')
    templ=T_GRIND_BOX if with_rk and shape==0 else SHAPES[shape]
    mid = new_mb(templ, g)
    add_component(go, o[g], mid)
    if with_rk:
        rid = new_mb(T_RK, g)
        add_component(go, o[g], rid)
    if LAYER6:
        go.m_Layer = 6                          # demo's MjGeom colliders are on layer 6 (Jib)
    go.save()
    counts['shape' + str(shape)] += 1
    made += 1
    if made % 1000 == 0: print('  processed', made, flush=True)

print('collider GOs converted', made, dict(counts), flush=True)
DST.write_bytes(af.save())
print('WROTE', DST, DST.stat().st_size, flush=True)

# --- 3. fresh-load verification ---
v = UnityPy.load(str(DST))
vo = {y.path_id: y for y in v.objects}
c = collections.Counter(y.type.name for y in v.objects)
print('VERIFY objects', len(vo), 'MonoBehaviour', c['MonoBehaviour'], flush=True)
scripts = collections.Counter()
for y in v.objects:
    if y.type.name == 'MonoBehaviour':
        b = raw(y)
        if b and len(b) >= 28:
            scripts[struct.unpack_from('<q', b, 20)[0]] += 1
print('VERIFY script counts', dict(scripts), flush=True)
# layer check on collider GOs
mcg = set()
for y in v.objects:
    if y.type.name == 'MeshCollider':
        try: mcg.add(pid(y.read().m_GameObject))
        except Exception: pass
print('VERIFY collider GO layers',
      dict(collections.Counter(vo[g].read().m_Layer for g in mcg if g in vo)), flush=True)
# spot-check one GO has an MjGeom pointing back at it
for g in list(mcg)[:1]:
    cs = comps(vo[g].read())
    print('VERIFY sample GO', g, 'components',
          [(q, vo[q].type.name if q in vo else '?') for q, _ in cs], flush=True)

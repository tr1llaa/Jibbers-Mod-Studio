"""fractal-mjgeom-fix.py - reset MjGeom shape fields to MuJoCo plugin defaults
so our existing collider GO transform scales drive geometry.

Evidence (MuJoCo Unity plugin source, google-deepmind/mujoco unity/Runtime/Components/Shapes):
  MjShapeComponent.ShapeTypes: Sphere=0 Capsule=1 Ellipsoid=2 Cylinder=3 Box=4 Plane=5 Mesh=6 HField=7
  Serialized field order after ShapeType (int @ +32):
    +36 Sphere.Radius            = 0.5
    +40 Capsule.Radius           = 0.5
    +44 Capsule.HalfHeight       = 0.5
    +48 Cylinder.Radius          = 0.5
    +52 Cylinder.HalfHeight      = 1.0
    +56/60/64 Box.Extents        = 0.5, 0.5, 0.5
    +68/72/76 Ellipsoid radii    = 0.5, 0.5, 0.5
  MjCylinderShape.ToMjcf: size = Radius*lossyScale.x, HalfHeight*lossyScale.y
  MjBoxShape.ToMjcf:      size = Vector3.Scale(Extents, lossyScale)

Our collider GO scales are the map's dimensions:
  capsule (shape 2) -> (2r, h/2, 2r)   => 0.5*2r = r ; 1.0*(h/2) = h/2   [cylinder]
  box     (shape 0) -> (size-x, size-y, size-z) => 0.5*size = half-extents [box]

The demo template carried 0.22/9.6 (cylinder) and 7.0/1.12/0.11 (box), producing
~65 m colliders. Reset ONLY +36..+76; keep ShapeType, Mass/Density/Settings and all
other objects byte-identical. This is one variable.

Input : fractal-full/level3.mjgeom0 (fc1af45f)
Output: fractal-full/level3.mjgeom_fixed
"""
import UnityPy, pathlib, struct, collections, os

base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')
SRC = base / 'fractal-full' / 'level3.mjgeom0'
DST = base / 'fractal-full' / os.environ.get('MJ_OUT', 'level3.mjgeom_fixed')

DEFAULTS = (0.5, 0.5, 0.5, 0.5, 1.0, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5)
assert len(DEFAULTS) == 11

def raw(x):
    f = getattr(x, 'get_raw_data', None)
    try: return f() if f else None
    except Exception: return None

env = UnityPy.load(str(SRC))
af = env.files[str(SRC)]
counts = collections.Counter()
byid={o.path_id:o for o in env.objects}
for x in list(env.objects):
    if x.type.name != 'MonoBehaviour': continue
    b = raw(x)
    if not b or len(b) < 80 or struct.unpack_from('<q', b, 20)[0] != 2521: continue
    g = struct.unpack_from('<q', b, 4)[0]
    if g < 300000 or byid[g].read().m_Name.startswith('Builtin rail / '): continue
    typ = struct.unpack_from('<i', b, 32)[0]
    if typ not in (3, 4): counts['skip_type_' + str(typ)] += 1; continue
    nb = bytearray(b)
    for k, v in enumerate(DEFAULTS):
        struct.pack_into('<f', nb, 36 + 4 * k, v)
    x.set_raw_data(bytes(nb))
    counts['type' + str(typ)] += 1

print('reset', dict(counts), flush=True)
DST.write_bytes(af.save())
print('WROTE', DST, DST.stat().st_size, flush=True)

# fresh-load verification
v = UnityPy.load(str(DST))
vo={o.path_id:o for o in v.objects}
vals = collections.defaultdict(set)
n = collections.Counter()
for y in v.objects:
    if y.type.name != 'MonoBehaviour': continue
    b = raw(y)
    if not b or len(b) < 80 or struct.unpack_from('<q', b, 20)[0] != 2521: continue
    g = struct.unpack_from('<q', b, 4)[0]
    if g < 300000 or vo[g].read().m_Name.startswith('Builtin rail / '): continue
    typ = struct.unpack_from('<i', b, 32)[0]
    got = tuple(round(struct.unpack_from('<f', b, 36 + 4 * k)[0], 4) for k in range(11))
    vals[typ].add(got)
    n[typ] += 1
print('VERIFY counts', dict(n))
for typ, s in vals.items():
    print('  type', typ, 'distinct shape rows', len(s), '->', list(s)[:2])

# byte diff vs source: only +36..+76 of our geoms may differ
a = UnityPy.load(str(SRC)); ao = {x.path_id: x for x in a.objects}
bo = {y.path_id: y for y in v.objects}
changed = 0
bad = []
for k in ao.keys() & bo.keys():
    ra, rb = raw(ao[k]), raw(bo[k])
    if ra == rb: continue
    d = [i for i in range(min(len(ra), len(rb))) if ra[i] != rb[i]]
    if ao[k].type.name != 'MonoBehaviour' or min(d) < 36 or max(d) > 79:
        bad.append((k, ao[k].type.name, min(d), max(d)))
    changed += 1
print('VERIFY changed objects', changed, 'out-of-range diffs', len(bad), bad[:5])

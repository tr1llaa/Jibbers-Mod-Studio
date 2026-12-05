"""launcher_maps.py - isolated map activation for Jibbers Hub.

Public contract
---------------
    activate(mid, src, game_data, work, log=print) -> dict
        - ``src`` is a ``pathlib.Path`` to a ``.jbrmap`` (v0.5 or validated v0.2), or ``None``
          to restore the baseline captured before the first activation.
        - ``game_data`` is the private copy of ``Jibbers_Data`` to write.
        - ``work`` is a private scratch/state directory (never inside game_data).
        - Always returns a dict; ``slots`` is ``['map']``.

Usage
-----
    import launcher_maps
    r = launcher_maps.activate(6553995, Path('fractal.jbrmap'),
                               Path('E:/private/Jibbers_Data'),
                               Path('E:/private/map-work'))
    if not r['ok']:
        print(r['error'], r['message'])       # unsupported or malformed maps are refused
    launcher_maps.activate(None, None, game_data, work)   # restore baseline

    py -3.14 launcher_maps.py inspect MAP.jbrmap
    py -3.14 launcher_maps.py import  --mid 6553995 --src MAP --work W \
        --level3 FILE --sharedassets1 FILE --sharedassets3 FILE
    py -3.14 launcher_maps.py build   --mid 6553995 --src MAP --game-data GD --work W
    py -3.14 launcher_maps.py activate --mid 6553995 --src MAP --game-data GD --work W
    py -3.14 launcher_maps.py restore --game-data GD --work W

Supported schema: v0.5, variable terrain chunk count, gzip +
base64 uint16 heightmaps, primary and optional secondary snow masks, custom-objects +
mesh-library + texture-library, and a demo-stock level3/sharedassets3 to build
against. A validated v0.2 adapter supports single-chunk raw uint16 terrain, raw RGBA32 snow masks and native objects. Other versions and malformed schemas are refused. LOD levels are computed per chunk.

Baseline vs. stock: there is no stock-map download or hidden stock switch.
The first activation copies the target's three map files to
``work/baseline`` with a manifest (path, md5, size, timestamp); ``activate``
with ``src=None`` restores exactly that snapshot.  Bundle provenance and the
stock input hashes live in ``work/bundles/<md5>/manifest.json`` and
``work/base-assets/provenance.json``.

Why this exists
---------------
The proven ``fractal-*.py`` scripts hard-code three paths: the Steam game root,
``C:\\Users\\Example\\Downloads\\JibbersMaps`` and the map filename
``c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap``.  They also write their
intermediates to fixed project folders, so re-running them can mix a previous
map's meshes/scene into a new build.  This module does not edit those scripts in
place.  It copies them into a per-build directory, rewrites only those literals
to environment variables (failing loudly if a pattern no longer matches), and
runs them with a private build root.  The canonical project, the Steam install
and any existing game output are only ever read.

Outputs of the pipeline (``level3``, ``sharedassets1.assets``,
``sharedassets3.assets``) are staged into a content-addressed bundle under
``work/bundles/<map-md5>/``.  A bundle is reused only if every file still
matches the md5 recorded when it was created, so stale builds cannot be
installed silently.

Evidence for the pipeline constants
-----------------------------------
* format 0.5: indexed terrain chunks, ``custom-objects``, ``mesh-library`` and
  ``texture-library``, gzip+base64 uint16 heightmaps.  v0.2 maps (single chunk,
  raw base64 terrain, ``objects`` instead of ``custom-objects``, no libraries)
  are normalized by the legacy adapter; no custom geometry is fabricated.
* ``fractal-snow.py`` must use ``SNOW_MAT=2`` (Material_Terrain_0).  The built
  material 5000 in the verified vflip artifact has ``_SnowMask2=(0,7)`` and
  ``_FlowFromMask2=1.0``, which matches stock material 2, not material 6.
  ``VFLIP=1`` is the verified snow orientation (md5 e150cd1c...).
* ``fractal-mjgeom.py`` uses ``LAYER6=0`` in the proven install.
* Only ``level3``, ``sharedassets1.assets`` and ``sharedassets3.assets`` are
  installed.  ``resources.assets`` / ``resources.assets.resS`` (gear) are never
  opened for writing; their hashes are reported before and after.
"""

from __future__ import annotations

import argparse
import base64
import gzip
import io
import math
import datetime
import hashlib
import json
import mmap
import os
import pathlib
import re
import shutil
import subprocess
import sys
import time
import uuid

HUB = pathlib.Path(__file__).resolve().parent
PROJECT = HUB.parent
SCRIPTS_DIR = pathlib.Path(os.environ.get('KW_SCRIPTS_DIR') or PROJECT)
PYLIBS = pathlib.Path(os.environ.get('KW_PYLIBS') or (PROJECT / 'pylibs'))
DEFAULT_WORK = HUB / 'hub-data' / 'map-work'

MAP_VERSION = '0.5'
# Published compatible schema families, not mod.io release version numbers.
MODERN_VERSIONS = frozenset(('0.4', '0.5', '0.5.1'))
INSTALL_FILES = ('level3', 'sharedassets1.assets', 'sharedassets3.assets')
MIN_BYTES = {'level3': 1 << 20, 'sharedassets1.assets': 10 << 20,
             'sharedassets3.assets': 10 << 20}

# Order matters: terrain -> meshes -> materials -> full scene -> snow -> MjGeom.
# SNOW_MAT=2 is the verified material (see module docstring).  SNOW_OUT keeps
# the good variant separate from the rejected no-flip file.
PIPELINE = (
    ('fractal-terrain.py', {}),
    ('fractal-meshes.py', {}),
    ('fractal-materials.py', {}),
    ('fractal-build-full.py', {}),
    ('fractal-snow.py', {'VFLIP': '1', 'SNOW_MAT': '2', 'A_MIX': '0.0',
                         'SNOW_OUT': 'sharedassets3.assets'}),
    ('fractal-mjgeom.py', {'LAYER6': '0', 'MJ_OUT': 'level3.mjgeom0'}),
    ('fractal-mjgeom-fix.py', {'MJ_OUT': 'level3.mjgeom_fixed'}),
)

STOCK_MD5 = {
    'level3.original': 'b54bab1d3bd6395b90bec4130fa71e35',
    'sharedassets3.original.assets': '1a504fb84e83069f6f82ae807855245f',
}

FORBIDDEN_LITERALS = ('SteamLibrary', 'Jibbers Demo', 'Downloads/JibbersMaps',
                      'c4010c05-63e4-48b0-a790-02e0ac692bbf')

# Exact, whitespace-sensitive fragments from the current scripts.  A missing
# fragment aborts the build instead of running a script that still points at
# the developer's machine.
REWRITES = {
    'fractal-terrain.py': [
        (r"""root=pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data'); base=pathlib.Path.home()/'Downloads/JibbersMaps'""",
         """root=pathlib.Path(os.environ['KW_GAME']); base=pathlib.Path(os.environ['KW_BUILD'])"""),
        ("""(base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap')""",
         """(pathlib.Path(os.environ['KW_MAP']))"""),
    ],
    'fractal-meshes.py': [
        (r"""root=pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data'); base=pathlib.Path.home()/'Downloads/JibbersMaps'""",
         """root=pathlib.Path(os.environ['KW_GAME']); base=pathlib.Path(os.environ['KW_BUILD'])"""),
        ("""(base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap')""",
         """(pathlib.Path(os.environ['KW_MAP']))"""),
    ],
    'fractal-materials.py': [
        ("""base=pathlib.Path.home()/'Downloads/JibbersMaps';stage=base/'fractal-mesh-stage';j=json.loads((base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text())""",
         """base=pathlib.Path(os.environ['KW_BUILD']);stage=base/'fractal-mesh-stage';j=json.loads((pathlib.Path(os.environ['KW_MAP'])).read_text())"""),
    ],
    'fractal-build-full.py': [
        (r"""base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')""",
         """base = pathlib.Path(os.environ['KW_BUILD'])"""),
        (r"""G = pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')""",
         """G = pathlib.Path(os.environ['KW_GAME'])"""),
        ("""(base / 'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap')""",
         """(pathlib.Path(os.environ['KW_MAP']))"""),
    ],
    'fractal-snow.py': [
        (r"""base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')""",
         """base = pathlib.Path(os.environ['KW_BUILD'])"""),
        ("""(base / 'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap')""",
         """(pathlib.Path(os.environ['KW_MAP']))"""),
    ],
    'fractal-mjgeom.py': [
        (r"""base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')""",
         """base = pathlib.Path(os.environ['KW_BUILD'])"""),
        (r"""GAME = pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')""",
         """GAME = pathlib.Path(os.environ['KW_GAME'])"""),
    ],
    'fractal-mjgeom-fix.py': [
        (r"""base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')""",
         """base = pathlib.Path(os.environ['KW_BUILD'])"""),
    ],
}


class BuildError(RuntimeError):
    pass


class InstallError(RuntimeError):
    pass


# --------------------------------------------------------------------- helpers
def _now():
    return datetime.datetime.now(datetime.timezone.utc).isoformat(timespec='seconds')


def _md5(path, chunk=1 << 22):
    h = hashlib.md5()
    with open(path, 'rb') as f:
        while True:
            b = f.read(chunk)
            if not b:
                break
            h.update(b)
    return h.hexdigest()


def _write_json(path, obj):
    path = pathlib.Path(path)
    tmp = path.with_name(path.name + '.tmp-' + uuid.uuid4().hex[:6])
    tmp.write_text(json.dumps(obj, indent=2, sort_keys=False), encoding='utf-8')
    os.replace(tmp, path)


def _read_json(path, default=None):
    try:
        return json.loads(pathlib.Path(path).read_text(encoding='utf-8'))
    except Exception:
        return default


def _result(**kw):
    d = {'ok': False, 'slots': ['map'], 'supported': False}
    d.update(kw)
    return d


def _refuse(code, message, **kw):
    return _result(ok=False, error=code, message=message, **kw)


def _looks_like_steam(path):
    p = str(pathlib.Path(path).resolve()).lower().replace('/', '\\')
    parts = set(p.split('\\'))
    return ('steamapps' in parts or 'steamlibrary' in parts or 'steam' in parts
            or 'steamapps' in p or 'steamlibrary' in p)


def _check_private_target(game_data):
    gd = pathlib.Path(game_data)
    if not gd.is_dir():
        return _refuse('target-missing', 'game_data directory does not exist: %s' % gd)
    if _looks_like_steam(gd):
        return _refuse(
            'refused-steam',
            'refusing to write to a Steam install (%s). Point game_data at a '
            'private copy of Jibbers_Data; map activation never installs to Steam.' % gd)
    if gd.name.lower() != 'jibbers_data':
        return _refuse('target-not-jibbers-data',
                       'game_data must be the Jibbers_Data directory, got %s' % gd.name)
    missing = [f for f in INSTALL_FILES if not (gd / f).exists()]
    if missing:
        return _refuse('target-incomplete',
                       'target is missing required map files: %s' % ', '.join(missing))
    return None


def _game_running():
    if os.name != 'nt':
        return False
    try:
        r = subprocess.run(['tasklist'], capture_output=True, text=True, timeout=30)
        return 'jibbers' in (r.stdout or '').lower()
    except Exception:
        return False


def _lock(work, timeout=30):
    """Best-effort single-writer lock; stale after six hours."""
    lock = work / '.activate.lock'
    t0 = time.time()
    while True:
        try:
            fd = os.open(str(lock), os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            os.write(fd, json.dumps({'pid': os.getpid(), 'time': time.time()}).encode())
            os.close(fd)
            return lock
        except FileExistsError:
            try:
                age = time.time() - lock.stat().st_mtime
            except OSError:
                age = 0
            if age > 6 * 3600:
                try:
                    lock.unlink()
                    continue
                except OSError:
                    pass
            if time.time() - t0 > timeout:
                raise InstallError('another activation holds %s' % lock)
            time.sleep(0.5)


def _unlock(lock):
    try:
        pathlib.Path(lock).unlink()
    except OSError:
        pass


# ---------------------------------------------------------------- map inspect
def _scan(path):
    """Return (mmap, size).  Caller must close."""
    f = open(path, 'rb')
    try:
        m = mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ)
    except Exception:
        f.close()
        raise
    return m, len(m), f


def _re_first(pattern, data, limit=None):
    m = re.search(pattern, data if limit is None else data[:limit])
    return m.group(1).decode('utf-8', 'replace') if m else None


def _count(data, needle, cap):
    n = i = 0
    while n < cap:
        i = data.find(needle, i)
        if i < 0:
            break
        n += 1
        i += 1
    return n


def _indexed(value, count, label):
    if type(count) is not int or count < 0 or not isinstance(value, dict) or len(value) != count or any(f'value-{i}' not in value for i in range(count)):
        raise ValueError(f'{label}: invalid indexed records')
    return value


def _legacy_document(doc, convert=False):
    """Translate the verified v0.2 raw little-endian heightmap/RGBA32 schema.
    No custom geometry is invented; native objects retain their source IDs.
    """
    if doc.get('version') != '0.2':
        raise ValueError('not a v0.2 document')
    if doc.get('chunks-count') != 1:
        raise ValueError('legacy adapter supports exactly one terrain chunk')
    chunks = _indexed(doc.get('chunks'), 1, 'chunks')
    _indexed(doc.get('spawnpoints'), doc.get('spawnpoints-count'), 'spawnpoints')
    c = chunks['value-0']
    if any(c.get(k) for k in ('custom-objects', 'tree-prototypes', 'snow-mask-2')) or any(doc.get(k) for k in ('mesh-library', 'texture-library')):
        raise ValueError('legacy map contains unverified geometry or mask fields')
    if c.get('repeats', 1) != 1:
        raise ValueError('legacy repeated terrain not verified')
    n = c['heightmap-resolution']
    if type(n) is not int or n < 17 or n > 4097 or (n-1)%16 or ((n-1)//16)&(((n-1)//16)-1):
        raise ValueError('unsupported legacy terrain resolution')
    for axis in 'xyz':
        for field in ('position-', 'size-'):
            v = c[field+axis]
            if type(v) not in (float,int) or not math.isfinite(v) or (field == 'size-' and v <= 0):
                raise ValueError('invalid legacy terrain transform')
    heights = base64.b64decode(c['terrain-data'], validate=True)
    if len(heights) != n*n*2:
        raise ValueError('legacy raw heightmap byte count mismatch')
    mask = c['snow-mask']
    w,h = mask['width'],mask['height']
    if mask['format'] != 4 or type(w) is not int or type(h) is not int or not (0 < w <= 4096 and 0 < h <= 4096) or mask.get('mipmaps'):
        raise ValueError('unsupported legacy snow mask format/dimensions')
    rgba = base64.b64decode(mask['data'], validate=True)
    if len(rgba) != w*h*4:
        raise ValueError('legacy raw RGBA32 snow mask byte count mismatch')
    objects = _indexed(c.get('objects'), c.get('objects-count'), 'objects')
    for obj in objects.values():
        if not isinstance(obj.get('id'), str) or not obj['id']:
            raise ValueError('legacy native object ID missing')
        for field in ('position-', 'rotation-', 'scale-'):
            for axis in 'xyz':
                v=obj[field+axis]
                if type(v) not in (float,int) or not math.isfinite(v):
                    raise ValueError('invalid legacy native object transform')
    if not convert:
        return doc
    from PIL import Image
    # Unity raw RGBA32 is bottom-up; the existing PNG importer flips it back.
    image = Image.frombytes('RGBA',(w,h),rgba).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    png = io.BytesIO()
    image.save(png,format='PNG')
    c['terrain-data'] = base64.b64encode(gzip.compress(heights,mtime=0)).decode('ascii')
    c['snow-mask'] = dict(format=4,width=w,height=h,encoding='png',linear=True,mipmaps=False,compression=0,data=base64.b64encode(gzip.compress(png.getvalue(),mtime=0)).decode('ascii'))
    c.update({'snow-mask-4channel':False,'snow-mask-2':{},'custom-objects-count':0,'custom-objects':{},'tree-prototypes-count':0,'tree-prototypes':{}})
    doc.update({'version':MAP_VERSION,'mesh-library':{},'texture-library':{}})
    return doc


def _validate_modern_layout(doc):
    """Verify the structures the existing converter consumes; preserve all source fields.

    0.4 and inline-material 0.5.1 exports use the same indexed chunks, compressed
    terrain, inline material dictionaries, mesh library and texture library.
    Refuse unfamiliar material representations rather than silently dropping them.
    """
    if doc.get('version') not in MODERN_VERSIONS:
        raise ValueError('unrecognized modern version')
    chunks = _indexed(doc.get('chunks'), doc.get('chunks-count'), 'chunks')
    if not chunks:
        raise ValueError('no terrain chunks')
    _indexed(doc.get('spawnpoints'), doc.get('spawnpoints-count'), 'spawnpoints')
    for k in ('mesh-library','texture-library'):
        if not isinstance(doc.get(k),dict):
            raise ValueError(f'{k} must be an object')
    if doc.get('material-library') and not isinstance(doc['material-library'],dict):
        raise ValueError('material-library must be an object')
    for ck,c in chunks.items():
        n=c['heightmap-resolution']
        if type(n) is not int or n < 17 or n > 4097 or (n-1)%16 or ((n-1)//16)&(((n-1)//16)-1):
            raise ValueError(f'{ck}: unsupported terrain resolution {n}')
        for field in ('position-','size-'):
            for axis in 'xyz':
                v=c[field+axis]
                if type(v) not in (int,float) or not math.isfinite(v) or (field=='size-' and v<=0):
                    raise ValueError(f'{ck}: invalid terrain transform')
        for mk in ('snow-mask','snow-mask-2'):
            mask=c.get(mk,{})
            if mk=='snow-mask-2' and not mask:
                continue
            if not isinstance(mask,dict) or not {'format','width','height','data','linear'}<=mask.keys() or mask['format']!=4 or mask.get('mipmaps') or mask.get('encoding')!='png':
                raise ValueError(f'{ck}/{mk}: unsupported compressed snow-mask layout')
        for collection in ('objects','custom-objects','tree-prototypes'):
            if collection not in c:
                if collection=='objects' or collection=='tree-prototypes':
                    continue
                raise ValueError(f'{ck}: missing {collection}')
            items=c[collection]
            if not isinstance(items,dict):
                raise ValueError(f'{ck}/{collection}: expected indexed object')
            if collection=='objects':
                continue
            for ok,obj in items.items():
                if not isinstance(obj,dict) or not isinstance(obj.get('parts'),dict):
                    raise ValueError(f'{ck}/{collection}/{ok}: invalid parts')
                for pk,part in obj['parts'].items():
                    if not isinstance(part,dict) or not isinstance(part.get('materials'),dict):
                        raise ValueError(f'{ck}/{collection}/{ok}/{pk}: unsupported material representation')
                    for material in part['materials'].values():
                        if not isinstance(material,dict):
                            raise ValueError(f'{ck}/{collection}/{ok}/{pk}: material reference not inline; export needs a material-library adapter')


def _missing_meshes(doc):
    """Report exact references and indexed locations before any Unity build."""
    library = doc['mesh-library']
    if not isinstance(library, dict):
        raise ValueError('mesh-library must be an object')
    missing=[]
    for ck,c in doc['chunks'].items():
        for collection in ('custom-objects','tree-prototypes'):
            for ok,obj in c.get(collection,{}).items():
                for pk,part in obj.get('parts',{}).items():
                    ref=part['mesh']
                    if ref not in library:
                        missing.append(dict(reference=ref,location=f'{ck}/{collection}/{ok}/parts/{pk}',kind='render'))
                if collection == 'custom-objects':
                    for pk,col in obj.get('colliders',{}).items():
                        if col['shape'] not in (0,2) and col.get('mesh-ref') not in library:
                            missing.append(dict(reference=col.get('mesh-ref'),location=f'{ck}/{collection}/{ok}/colliders/{pk}',kind='collision'))
    return missing


def inspect_map(path, hash_file=True):
    """Structural preflight.  Reads with mmap; never mutates the file."""
    p = pathlib.Path(path)
    if not p.is_file():
        return _refuse('source-missing', '.jbrmap not found: %s' % p)
    if p.suffix.lower() != '.jbrmap':
        return _refuse('not-jbrmap', 'expected a .jbrmap file, got %s' % p.name)
    size = p.stat().st_size
    if size < 128:
        return _refuse('not-json', 'file is too small to be a .jbrmap (%d bytes)' % size)
    try:
        m, size, fh = _scan(p)
    except Exception as e:
        return _refuse('unreadable', 'cannot open %s: %s' % (p, e))
    try:
        head = m[:65536]
        if not head.lstrip().startswith(b'{'):
            return _refuse('not-json', 'not a JSON .jbrmap (first bytes: %r)' % head[:16])
        ver = _re_first(rb'"version"\s*:\s*"([^"]+)"', head)
        if ver is None:
            return _refuse('no-version', 'no top-level "version" string in the first 64 KiB')
        map_id = _re_first(rb'"id"\s*:\s*"([^"]+)"', head) or p.stem
        map_name = _re_first(rb'"name"\s*:\s*"([^"]+)"', head) or p.stem
        if ver == '0.2':
            try:
                doc = _legacy_document(json.loads(p.read_bytes()))
                resolution=doc['chunks']['value-0']['heightmap-resolution']
            except (ValueError, TypeError, KeyError, AttributeError, OSError) as exc:
                return _refuse('legacy-schema',f'Unsupported legacy .jbrmap schema: {exc}',version=ver,source=str(p),map_id=map_id,name=map_name)
            return _result(ok=True,supported=True,source=str(p),name=map_name,map_id=map_id,version=ver,chunks=1,size=size,terrain_resolution=resolution,md5=_md5(p) if hash_file else None,adapter='legacy-v02')
        if ver not in MODERN_VERSIONS:
            return _refuse('unsupported-version',
                           'unsupported .jbrmap version %r (validated schemas: 0.2, 0.4, 0.5, 0.5.1)' % ver,
                           version=ver, source=str(p), map_id=map_id, name=map_name)
        required = [b'"chunks"', b'"custom-objects"', b'"mesh-library"',
                    b'"texture-library"', b'"spawnpoints"',
                    b'"heightmap-resolution"', b'"terrain-data"',
                    b'"size-x"', b'"position-x"', b'"cam-start-position-x"']
        missing = [k.decode() for k in required if m.find(k) < 0]
        if missing:
            return _refuse('missing-schema-keys',
                           'Map version %s is missing required keys: %s' % (ver, ', '.join(missing)),
                           version=ver, source=str(p), map_id=map_id, name=map_name)
        cc = _re_first(rb'"chunks-count"\s*:\s*(\d+)', head)
        chunks = int(cc) if cc else None
        if not chunks:
            return _refuse('chunk-count', 'map must declare at least one terrain chunk',
                           version=ver, source=str(p), map_id=map_id, name=map_name)
        try:
            doc = json.loads(p.read_bytes())
        except (ValueError, OSError) as exc:
            return _refuse('not-json', 'invalid map JSON: %s' % exc)
        chunk_data = doc.get('chunks')
        if (not isinstance(chunk_data, dict) or len(chunk_data) != chunks
                or any(f'value-{i}' not in chunk_data for i in range(chunks))):
            return _refuse('chunk-count', 'declared chunk count does not match indexed chunks',
                           version=ver, source=str(p), map_id=map_id, name=map_name)
        for i in range(chunks):
            c = chunk_data[f'value-{i}']
            if not isinstance(c, dict) or not isinstance(c.get('snow-mask'), dict):
                return _refuse('missing-schema-keys', f'chunk {i} missing snow-mask')
            if not isinstance(c.get('terrain-data'), str) or not c['terrain-data'].startswith('H4sI'):
                return _refuse('terrain-encoding', f'chunk {i} terrain-data is not base64-gzip')
        try:
            if ver != MAP_VERSION:
                _validate_modern_layout(doc)
            missing_refs = _missing_meshes(doc)
        except (ValueError, TypeError, KeyError, AttributeError) as exc:
            return _refuse('missing-schema-keys',f'Invalid map mesh schema: {exc}',version=ver,source=str(p),map_id=map_id,name=map_name)
        if missing_refs:
            details = '; '.join(f"{r['kind']} {r['reference']!r} at {r['location']}" for r in missing_refs[:12])
            return _refuse('missing-mesh',f'Map references {len(missing_refs)} missing mesh reference(s) absent from mesh-library: {details}. No bundle was created.',missing_meshes=missing_refs,version=ver,source=str(p),map_id=map_id,name=map_name)
        del doc, chunk_data
        ti = m.find(b'"terrain-data"')
        if ti < 0 or not m[ti:ti + 40].lstrip().startswith(b'"terrain-data"'):
            return _refuse('terrain-encoding', 'cannot locate "terrain-data"', version=ver)
        seg = m[ti:ti + 64]
        if b'H4sI' not in seg:
            return _refuse('terrain-encoding',
                           'terrain-data is not base64-gzip (H4sI...); this is not the '
                           'supported compressed terrain encoding', version=ver, map_id=map_id, name=map_name)
        if m.find(b'"snow-mask"') < 0:
            return _refuse('missing-schema-keys', 'map has no "snow-mask" data',
                           version=ver, map_id=map_id, name=map_name)
        for key in (b'"terrain-data"', b'"snow-mask"'):
            if _count(m, key, chunks) < chunks:
                return _refuse('missing-schema-keys',
                               'expected one %s per terrain chunk (%d chunks)' %
                               (key.decode(), chunks),
                               version=ver, map_id=map_id, name=map_name)
        res = _re_first(rb'"heightmap-resolution"\s*:\s*(\d+)', head)
        resolution = int(res) if res else None
        md5 = _md5(p) if hash_file else None
        return _result(ok=True, supported=True, source=str(p), name=map_name,
                       map_id=map_id, version=ver, chunks=chunks, size=size,
                       terrain_resolution=resolution, md5=md5,
                       schema='modern-inline')
    finally:
        m.close()
        fh.close()


# ------------------------------------------------------------- script routing
def _materialize_scripts(dst):
    dst = pathlib.Path(dst)
    dst.mkdir(parents=True, exist_ok=True)
    written = {}
    for name, pairs in REWRITES.items():
        src = SCRIPTS_DIR / name
        if not src.is_file():
            raise BuildError('pipeline script missing: %s' % src)
        text = src.read_text(encoding='utf-8-sig').lstrip('\ufeff')
        for old, new in pairs:
            if text.count(old) != 1:
                raise BuildError('%s: expected exactly one occurrence of %r, found %d; '
                                 'the script changed - refusing to guess a route'
                                 % (name, old[:70], text.count(old)))
            text = text.replace(old, new)
        if not text.startswith('import os'):
            text = 'import os\n' + text
        for bad in FORBIDDEN_LITERALS:
            if bad in text:
                raise BuildError('%s still contains hard-coded route %r after rewrite'
                                 % (name, bad))
        if 'KW_BUILD' not in text:
            raise BuildError('%s was not routed to KW_BUILD' % name)
        out = dst / name
        out.write_text(text, encoding='utf-8')
        written[name] = out
    return written


# --------------------------------------------------------------- stock assets
def _link_or_copy(src, dst):
    dst = pathlib.Path(dst)
    if dst.exists():
        return
    try:
        os.link(src, dst)
    except OSError:
        shutil.copy2(src, dst)


def ensure_base_assets(work, game_data, log=print):
    """Capture immutable inputs once.

    level3.original / sharedassets3.original.assets come from the project's
    terrain-test (verified stock md5s).  sharedassets1.assets and resources.assets
    are copied from the target because no pristine copy exists on this machine;
    the lineage is recorded and a warning is returned when it already contains
    map-injected objects.
    """
    work = pathlib.Path(work)
    base = work / 'base-assets'
    base.mkdir(parents=True, exist_ok=True)
    prov_path = base / 'provenance.json'
    prov = _read_json(prov_path)
    if prov:
        for name, rec in prov['files'].items():
            f = base / name
            if not f.is_file() or f.stat().st_size != rec['size'] or _md5(f) != rec['md5']:
                raise BuildError('base asset %s no longer matches its provenance; '
                                 'refusing to build from an unknown state' % name)
        return base, prov

    sources = {
        'level3.original': pathlib.Path(os.environ['JIBBERS_STUDIO_HOME']) / 'profile/baseline/level3',
        'sharedassets3.original.assets': pathlib.Path(os.environ['JIBBERS_STUDIO_HOME']) / 'profile/baseline/sharedassets3.assets',
        'sharedassets1.assets': pathlib.Path(os.environ['JIBBERS_STUDIO_HOME']) / 'profile/baseline/sharedassets1.assets',
        'resources.assets': pathlib.Path(os.environ['JIBBERS_STUDIO_HOME']) / 'profile/baseline/resources.assets',
    }
    files, warnings = {}, []
    for name, src in sources.items():
        if not src.is_file():
            raise BuildError('cannot build: required base asset missing: %s' % src)
        dst = base / name
        if not dst.exists():
            shutil.copy2(src, dst)
        digest = _md5(dst)
        expected = STOCK_MD5.get(name)
        verified = bool(expected and digest == expected)
        if expected and not verified:
            raise BuildError('%s is not the verified stock file (md5 %s, expected %s)'
                             % (src, digest, expected))
        if name == 'sharedassets1.assets' and not verified:
            note = ('base sharedassets1.assets copied from %s; no pristine copy exists '
                    'on this machine, so this file may already contain meshes from an '
                    'earlier map build. Stale objects are unreferenced by a fresh scene, '
                    'but the lineage is not stock.' % src)
            # Cheap lineage check without loading 196 MB into UnityPy.
            try:
                with open(dst, 'rb') as f:
                    blob = f.read()
                if b'Fractal Point' in blob:
                    note += ' It contains "Fractal Point" strings.'
            except Exception:
                pass
            warnings.append(note)
            log('WARN ' + note)
        files[name] = {'source': str(src), 'md5': digest, 'size': dst.stat().st_size,
                       'stock_verified': verified}
        log('  base %-30s md5=%s stock=%s' % (name, digest[:12], verified))

    prov = {'created': _now(), 'files': files, 'warnings': warnings,
            'level3_stock': True, 'sharedassets3_stock': True}
    _write_json(prov_path, prov)
    return base, prov


# --------------------------------------------------------------------- build
def _run_step(script, extra, buildroot, log, timeout):
    env = os.environ.copy()
    env['PYTHONPATH'] = str(PYLIBS)
    env['PYTHONDONTWRITEBYTECODE'] = '1'
    env.update(extra)
    log('  RUN %s%s' % (script.name, (' ' + ' '.join('%s=%s' % kv for kv in extra.items()))
                        if extra else ''))
    t0 = time.time()
    try:
        r = subprocess.run([sys.executable, str(script)], cwd=str(buildroot), env=env,
                           capture_output=True, text=True, timeout=timeout)
    except subprocess.TimeoutExpired:
        raise BuildError('%s timed out after %ss' % (script.name, timeout))
    out = (r.stdout or '') + (('\n[stderr]\n' + r.stderr) if r.stderr else '')
    logdir = buildroot / 'logs'
    logdir.mkdir(exist_ok=True)
    (logdir / (script.stem + '.log')).write_text(out, encoding='utf-8')
    lines = out.strip().splitlines()
    for line in lines[-12:]:
        log('    ' + line[:300])
    if r.returncode != 0:
        tail = '\n'.join(lines[-25:])
        raise BuildError('%s exited %d\n%s' % (script.name, r.returncode, tail[-2500:]))
    log('  ok %s (%.1fs)' % (script.name, time.time() - t0))


def verify_terrain(src, files, log):
    """Reopen final serialized assets and compare every terrain to source."""
    import UnityPy, numpy as np, gzip, base64, math, struct
    doc=json.loads(pathlib.Path(src).read_text(encoding='utf8'))
    ae=UnityPy.load(str(files['sharedassets3.assets']));ao={o.path_id:o for o in ae.objects}
    se=UnityPy.load(str(files['level3']));so={o.path_id:o for o in se.objects}
    routes={}
    for o in se.objects:
        if o.type.name=='Terrain':
            t=o.read();routes[t.m_TerrainData.m_PathID]=t
    count=0;trees=0
    for i in range(doc['chunks-count']):
        c=doc['chunks'][f'value-{i}'];n=c['heightmap-resolution'];tid=700+i if i<2 else 1000000+i
        td=ao[tid].read();h=td.m_Heightmap
        expected=np.frombuffer(gzip.decompress(base64.b64decode(c['terrain-data'])),dtype='<u2')
        expected=(expected.astype(np.uint32)*32766//65535).astype(np.int16)
        actual=np.asarray(h.m_Heights,dtype=np.int16)
        if h.m_Resolution!=n or not np.array_equal(actual,expected):
            raise BuildError(f'Terrain {i}: final serialized heightmap differs from source')
        want=(c['size-x']/(n-1),c['size-y'],c['size-z']/(n-1))
        if not all(math.isclose(getattr(h.m_Scale,k),v,rel_tol=1e-5,abs_tol=1e-5) for k,v in zip('xyz',want)):
            raise BuildError(f'Terrain {i}: incorrect heightmap scale')
        g=so[routes[tid].m_GameObject.m_PathID].read()
        tr=so[g.m_Component[0].component.m_PathID].read();pos=np.zeros(3)
        for depth in range(20):
            pos+=np.array([getattr(tr.m_LocalPosition,k) for k in 'xyz'])
            if not tr.m_Father.m_PathID:break
            tr=so[tr.m_Father.m_PathID].read()
        if not np.allclose(pos,[c['position-'+k] for k in 'xyz'],rtol=0,atol=.01):
            raise BuildError(f'Terrain {i}: incorrect scene position {pos}')
        expected_trees=sum(len(gzip.decompress(base64.b64decode(t['instances'])))//28 for t in c.get('tree-prototypes',{}).values() if t.get('object-id')=='tree_spruce' and t.get('instances'))
        actual_trees=len(ao[tid].read_typetree()['m_DetailDatabase']['m_TreeInstances'])
        if actual_trees!=expected_trees:raise BuildError(f'Terrain {i}: incorrect stock tree count')
        trees+=actual_trees;count+=1
    log(f'TERRAIN ROUNDTRIP PASS: {count} chunks, {trees} stock trees; height samples, scales and origins verified')
    return {'chunks':count,'stock_trees':trees}


def build_bundle(mid, src, game_data, work, log=print, name=None, timeout=3600,
                 force=False):
    """Run the proven pipeline in a private build root and stage a bundle."""
    work = pathlib.Path(work)
    insp = inspect_map(src)
    if not insp.get('ok'):
        return insp
    key = insp['md5'][:12]
    bdir = work / 'bundles' / key
    manifest = bdir / 'manifest.json'
    if not force and manifest.is_file():
        got = load_bundle(work, insp['md5'], verify=True)
        if got.get('ok'):
            log('REUSE bundle %s (%s)' % (key, got['manifest'].get('created')))
            return got

    base_assets, prov = ensure_base_assets(work, game_data, log)
    run_id = datetime.datetime.now().strftime('%Y%m%d-%H%M%S') + '-' + uuid.uuid4().hex[:4]
    root = work / 'build' / ('%s-%s' % (key, run_id))
    root.mkdir(parents=True, exist_ok=False)
    log('BUILD %s v%s -> %s' % (insp['name'], insp['version'], root))

    scripts = _materialize_scripts(root / 'scripts')
    stub = root / 'gamestub'
    stub.mkdir()
    _link_or_copy(base_assets / 'sharedassets1.assets', stub / 'sharedassets1.assets')
    _link_or_copy(base_assets / 'resources.assets', stub / 'resources.assets')
    tdir = root / 'terrain-test'
    tdir.mkdir()
    _link_or_copy(base_assets / 'level3.original', tdir / 'level3.original')
    _link_or_copy(base_assets / 'sharedassets3.original.assets',
                  tdir / 'sharedassets3.original.assets')
    mapcopy = root / 'map.jbrmap'
    if insp.get('adapter') == 'legacy-v02':
        normalized = _legacy_document(json.loads(pathlib.Path(src).read_bytes()),convert=True)
        _write_json(mapcopy,normalized)
        del normalized
        log('LEGACY v0.2 -> v0.5: raw heightmap and snow mask converted; stock object IDs retained')
    else:
        _link_or_copy(pathlib.Path(src), mapcopy)

    env_common = {'KW_BUILD': str(root), 'KW_GAME': str(stub), 'KW_MAP': str(mapcopy)}
    for script_name, extra in PIPELINE:
        _run_step(scripts[script_name], dict(extra, **env_common), root, log, timeout)

    warnings = []
    full_log = root / 'logs' / 'fractal-build-full.log'
    if full_log.is_file():
        txt = full_log.read_text(encoding='utf-8', errors='replace')
        m = re.search(r'missing-mesh (\d+)', txt)
        if m and int(m.group(1)):
            raise BuildError('map references %s mesh(es) absent from mesh-library; the '
                             'scene would have invisible parts, so no bundle was created'
                             % m.group(1))
        m = re.search(r"'skipped-mesh': (\d+)", txt)
        if m and int(m.group(1)):
            raise BuildError('map references %s missing mesh collider(s) absent from mesh-library; no bundle was created' % m.group(1))
    terr_log = root / 'logs' / 'fractal-terrain.log'
    if terr_log.is_file():
        resolutions = sorted(set(map(int, re.findall(r'resolution (\d+)', terr_log.read_text(encoding='utf-8', errors='replace')))))
        if any(r not in (513, 4097) for r in resolutions):
            warnings.append('terrain resolutions %s include resolutions not yet live-tested' % resolutions)

    # Report what actually made it through the converter. Keep unsupported
    # feature counts distinct from successfully serialized geometry.
    import ast
    compatibility={'status':'converted_not_gameplay_verified','warnings':[]}
    scene=full_log.read_text(encoding='utf-8',errors='replace') if full_log.is_file() else ''
    terrain=terr_log.read_text(encoding='utf-8',errors='replace') if terr_log.is_file() else ''
    for field,pattern in [('custom_trees',r'Imported tree instances (\d+)'),('model_parts',r'parts placed (\d+)'),('fitted_rails',r'fitted mesh rail pieces (\d+)'),('lift_masts',r'lift masts (\d+)'),('suppressed_lights',r'suppressed (\d+)')]:
        match=re.search(pattern,scene)
        if match:compatibility[field]=int(match.group(1))
    compatibility['stock_trees']=sum(map(int,re.findall(r'Stock terrain trees \d+ (\d+)',terrain)))
    for field,pattern in [('stock_objects',r'builtin rail instances (\{[^\n]*?\})'),('unsupported_stock_objects',r'other builtin objects not imported (\{[^\n]*?\})')]:
        match=re.search(pattern,scene)
        if match:compatibility[field]=ast.literal_eval(match.group(1))
    if compatibility.get('unsupported_stock_objects'):warnings.append('Unsupported stock objects: '+str(compatibility['unsupported_stock_objects']))
    if compatibility.get('lift_masts'):warnings.append('Lifts are static; transport and cables not implemented.')
    if compatibility.get('suppressed_lights'):warnings.append('Unsupported or invalid custom light definitions were disabled; supported imported lamps are night-only.')
    compatibility['warnings']=list(warnings)
    log('COMPATIBILITY '+json.dumps(compatibility,sort_keys=True))
    produced = {
        'level3': root / 'fractal-full' / 'level3.mjgeom_fixed',
        'sharedassets1.assets': root / 'fractal-full' / 'sharedassets1.assets',
        'sharedassets3.assets': root / 'fractal-full' / 'sharedassets3.assets',
    }
    for fname, p in produced.items():
        if not p.is_file():
            raise BuildError('pipeline did not produce %s (%s)' % (fname, p))
        if p.stat().st_size < MIN_BYTES[fname]:
            raise BuildError('pipeline output %s is implausibly small (%d bytes)'
                             % (fname, p.stat().st_size))

    compatibility['terrain_verified']=verify_terrain(mapcopy,produced,log)
    if insp.get('adapter'): compatibility['adapter']=insp['adapter']
    # Stage under a temporary directory, then commit by writing the manifest last.
    tmp = bdir.with_name(bdir.name + '.tmp-' + uuid.uuid4().hex[:6])
    (tmp / 'files').mkdir(parents=True)
    files = {}
    for fname, p in produced.items():
        dst = tmp / 'files' / fname
        shutil.copy2(p, dst)
        files[fname] = {'md5': _md5(dst), 'size': dst.stat().st_size}
        log('  staged %-22s %10d bytes md5=%s' % (fname, dst.stat().st_size,
                                                  files[fname]['md5'][:12]))
    manifest_doc = {
        'importer_revision': IMPORTER_REVISION,
        'bundle_key': key, 'created': _now(),
        'mid': str(mid), 'name': name or insp['name'], 'map_id': insp['map_id'],
        'source': {'path': str(src), 'md5': insp['md5'], 'size': insp['size'],
                   'version': insp['version'], 'chunks': insp['chunks']},
        'files': files,
        'pipeline': [s for s, _ in PIPELINE],
        'constants': {'SNOW_MAT': '2', 'VFLIP': '1', 'A_MIX': '0.0', 'LAYER6': '0'},
        'base_assets': prov,
        'buildroot': str(root),
        'warnings': warnings,
        'compatibility': compatibility,
        'provenance': 'built in an isolated build root from the source .jbrmap',
    }
    _write_json(tmp / 'manifest.json', manifest_doc)
    previous=None
    if bdir.exists():
        previous=bdir.with_name(bdir.name+'.previous-'+uuid.uuid4().hex[:8]);os.rename(bdir,previous)
    try:os.replace(tmp,bdir)
    except BaseException:
        if previous is not None and not bdir.exists():os.rename(previous,bdir)
        raise
    log('BUNDLE %s ready' % key)
    return {'ok': True, 'supported': True, 'manifest': manifest_doc,
            'bundle_dir': str(bdir), 'reused': False}


IMPORTER_REVISION='scenery-material-5-night-lights'

def load_bundle(work, src_md5, verify=True):
    bdir = pathlib.Path(work) / 'bundles' / src_md5[:12]
    man = _read_json(bdir / 'manifest.json')
    if not man:
        return _refuse('no-bundle', 'no bundle for map md5 %s' % src_md5)
    if man.get('importer_revision') != IMPORTER_REVISION:
        return _refuse('bundle-revision','Cached map was built by an older importer; rebuild required')
    if man.get('source', {}).get('md5') != src_md5:
        return _refuse('bundle-mismatch',
                       'bundle %s belongs to a different source map' % bdir.name)
    if verify:
        for fname, rec in man['files'].items():
            f = bdir / 'files' / fname
            if not f.is_file():
                return _refuse('bundle-incomplete', 'bundle file missing: %s' % f)
            if f.stat().st_size != rec['size'] or _md5(f) != rec['md5']:
                return _refuse('bundle-stale',
                               'bundle file %s does not match its recorded md5' % fname)
    return {'ok': True, 'supported': True, 'manifest': man, 'bundle_dir': str(bdir),
            'reused': True}


def import_bundle(mid, src, files, work, name=None, notes='', log=print):
    """Register proven artifacts as a bundle so activate() can reuse them.

    ``files`` must map the three install names to existing files.  The source
    .jbrmap is still schema-validated; nothing is built.
    """
    work = pathlib.Path(work)
    insp = inspect_map(src)
    if not insp.get('ok'):
        return insp
    missing = [f for f in INSTALL_FILES if f not in files]
    if missing:
        return _refuse('bundle-missing-files', 'missing install files: %s' % ', '.join(missing))
    key = insp['md5'][:12]
    bdir = work / 'bundles' / key
    tmp = bdir.with_name(bdir.name + '.tmp-' + uuid.uuid4().hex[:6])
    (tmp / 'files').mkdir(parents=True)
    recs = {}
    for fname in INSTALL_FILES:
        p = pathlib.Path(files[fname])
        if not p.is_file():
            return _refuse('bundle-missing-files', 'artifact not found: %s' % p)
        dst = tmp / 'files' / fname
        shutil.copy2(p, dst)
        recs[fname] = {'md5': _md5(dst), 'size': dst.stat().st_size}
        if dst.stat().st_size < MIN_BYTES[fname]:
            return _refuse('bundle-suspicious',
                           'artifact %s is implausibly small (%d bytes)'
                           % (fname, dst.stat().st_size))
        log('  imported %-22s %10d bytes md5=%s' % (fname, dst.stat().st_size,
                                                    recs[fname]['md5'][:12]))
    man = {
        'bundle_key': key, 'created': _now(), 'mid': str(mid),
        'name': name or insp['name'], 'map_id': insp['map_id'],
        'source': {'path': str(src), 'md5': insp['md5'], 'size': insp['size'],
                   'version': insp['version'], 'chunks': insp['chunks']},
        'files': recs, 'pipeline': [s for s, _ in PIPELINE],
        'constants': {'SNOW_MAT': '2', 'VFLIP': '1', 'A_MIX': '0.0', 'LAYER6': '0'},
        'provenance': notes or 'imported from previously verified artifacts',
    }
    _write_json(tmp / 'manifest.json', man)
    if bdir.exists():
        old = _read_json(bdir / 'manifest.json')
        if old and old.get('files') != recs:
            shutil.rmtree(bdir)
        else:
            shutil.rmtree(tmp)
            return {'ok': True, 'supported': True, 'manifest': old,
                    'bundle_dir': str(bdir), 'reused': True}
    os.replace(tmp, bdir)
    log('IMPORTED bundle %s' % key)
    return {'ok': True, 'supported': True, 'manifest': man,
            'bundle_dir': str(bdir), 'reused': False}


# -------------------------------------------------------------------- install
def _atomic_copy(src, dst):
    dst = pathlib.Path(dst)
    tmp = dst.with_name(dst.name + '.kw-tmp-' + uuid.uuid4().hex[:8])
    try:
        shutil.copy2(src, tmp)
        with open(tmp, 'rb+') as f:
            os.fsync(f.fileno())
        os.replace(tmp, dst)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass


def _file_sig(path):
    p = pathlib.Path(path)
    if not p.is_file():
        return None
    return {'md5': _md5(p), 'size': p.stat().st_size}


def _snapshot(game_data, dest, names):
    dest = pathlib.Path(dest)
    dest.mkdir(parents=True, exist_ok=False)
    recs = {}
    for fname in names:
        live = pathlib.Path(game_data) / fname
        rec = {'file': fname, 'present': live.is_file()}
        if rec['present']:
            shutil.copy2(live, dest / fname)
            rec.update(md5=_md5(dest / fname), size=(dest / fname).stat().st_size)
        recs[fname] = rec
    _write_json(dest / 'manifest.json', {'created': _now(), 'files': recs,
                                         'target': str(game_data)})
    return recs


def _ensure_baseline(game_data, work, log):
    base = pathlib.Path(work) / 'baseline'
    man = _read_json(base / 'manifest.json')
    if man:
        return base, man
    log('BASELINE capture current target files (restore point)')
    recs = _snapshot(game_data, base, INSTALL_FILES)
    man = _read_json(base / 'manifest.json')
    return base, man


def install_bundle(bundle, game_data, work, label=None, log=print,
                   check_running=True):
    """Write the three map files atomically, with a full backup and rollback."""
    manifest = bundle['manifest']
    bdir = pathlib.Path(bundle['bundle_dir'])
    files_dir = pathlib.Path(bundle.get('files_dir') or (bdir / 'files'))
    game_data = pathlib.Path(game_data)
    work = pathlib.Path(work)
    label = label or manifest.get('mid') or 'map'
    if check_running and _game_running():
        return _refuse('game-running',
                       'Jibbers.exe is running; close the game before activating a map')

    resources_before = {n: _file_sig(game_data / n)
                        for n in ('resources.assets', 'resources.assets.resS')}
    base_dir, _ = _ensure_baseline(game_data, work, log)
    stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
    backup = work / 'backups' / ('%s-%s-%s' % (stamp, re.sub(r'[^A-Za-z0-9_.-]', '_', str(label)),
                                               uuid.uuid4().hex[:4]))
    backup.mkdir(parents=True, exist_ok=False)
    log('BACKUP -> %s' % backup)
    prior = {}
    for fname in INSTALL_FILES:
        live = game_data / fname
        rec = {'file': fname, 'present': live.is_file()}
        if rec['present']:
            shutil.copy2(live, backup / fname)
            rec.update(md5=_md5(backup / fname), size=(backup / fname).stat().st_size)
        prior[fname] = rec
    _write_json(backup / 'manifest.json', {'created': _now(), 'files': prior,
                                           'target': str(game_data)})

    installed, done = [], []
    try:
        for fname in INSTALL_FILES:
            rec = manifest['files'].get(fname)
            live = game_data / fname
            if rec is None:
                # Baseline restore of a file that did not exist originally.
                if live.exists():
                    live.unlink()
                done.append(fname)
                installed.append({'file': fname, 'removed': True})
                log('  removed %-22s (absent in baseline)' % fname)
                continue
            src = files_dir / fname
            if not src.is_file():
                raise InstallError('bundle file missing: %s' % src)
            if _md5(src) != rec['md5']:
                raise InstallError('bundle file %s changed after verification' % fname)
            expected_size = src.stat().st_size
            _atomic_copy(src, game_data / fname)
            got = _file_sig(game_data / fname)
            if got is None or got['md5'] != rec['md5'] or got['size'] != expected_size:
                raise InstallError('verification failed for %s (got %s, expected %s)'
                                   % (fname, got and got['md5'], rec['md5']))
            done.append(fname)
            installed.append({'file': fname, 'md5': got['md5'], 'size': got['size']})
            log('  installed %-22s md5=%s' % (fname, got['md5']))
    except Exception as e:
        log('INSTALL FAILED: %s - rolling back' % e)
        restore = []
        for fname in INSTALL_FILES:
            live = game_data / fname
            rec = prior[fname]
            try:
                if rec['present']:
                    _atomic_copy(backup / fname, live)
                    got = _file_sig(live)
                    if got['md5'] != rec['md5']:
                        raise InstallError('rollback verify failed for %s' % fname)
                    restore.append({'file': fname, 'md5': got['md5'], 'restored': True})
                elif live.exists():
                    live.unlink()
                    restore.append({'file': fname, 'restored': 'removed'})
            except Exception as re_:
                restore.append({'file': fname, 'restored': False, 'error': str(re_)})
        resources_after = {n: _file_sig(game_data / n)
                           for n in ('resources.assets', 'resources.assets.resS')}
        return _refuse('install-failed', str(e), backup=str(backup),
                       rolled_back=restore, resources_unchanged=(resources_before == resources_after))

    resources_after = {n: _file_sig(game_data / n)
                       for n in ('resources.assets', 'resources.assets.resS')}
    if resources_before != resources_after:
        return _refuse('resources-changed',
                       'resources.assets/.resS changed during map install; this should be '
                       'impossible and is reported as a failure',
                       files=installed, backup=str(backup), slots=['map'])
    return {'ok': True, 'supported': True, 'slots': ['map'], 'action': 'installed',
            'files': installed, 'backup': str(backup), 'baseline': str(base_dir),
            'resources_unchanged': True,
            'resources': {n: resources_after[n]['md5'] if resources_after[n] else None
                          for n in resources_after}}


def restore_baseline(game_data, work, log=print, check_running=True):
    """Put the target back to the files captured before the first activation."""
    work = pathlib.Path(work)
    base = work / 'baseline'
    man = _read_json(base / 'manifest.json')
    if not man:
        return _refuse('no-baseline',
                       'no baseline snapshot in %s; nothing to restore. The baseline is '
                       'captured on the first activation, before any file is written.' % base)
    files = {}
    for fname in INSTALL_FILES:
        rec = man['files'][fname]
        p = base / fname
        if rec.get('present'):
            if not p.is_file() or _md5(p) != rec['md5']:
                return _refuse('baseline-corrupt', 'baseline file %s is missing or changed' % fname)
            files[fname] = p
        else:
            files[fname] = None
    if check_running and _game_running():
        return _refuse('game-running',
                       'Jibbers.exe is running; close the game before restoring a map')
    # Reuse the install path but with baseline artifacts at the baseline root.
    fake = {'manifest': {'mid': 'baseline', 'name': 'baseline', 'files': {}},
            'bundle_dir': str(base), 'files_dir': str(base)}
    for fname, p in files.items():
        if p is not None:
            fake['manifest']['files'][fname] = {'md5': _md5(p), 'size': p.stat().st_size}
    inst = install_bundle(fake, game_data, work, label='restore-baseline',
                          log=log, check_running=False)
    if inst.get('ok'):
        inst['action'] = 'restored'
        inst['restored_from'] = str(base)
    return inst


# ------------------------------------------------------------------ activation
def activate(mid, src, game_data, work=None, log=print, name=None,
             build_timeout=3600, check_running=True, force_build=False):
    """Activate a supported .jbrmap (or restore the baseline when ``src is None``)."""
    work = pathlib.Path(work or DEFAULT_WORK)
    game_data = pathlib.Path(game_data)
    work.mkdir(parents=True, exist_ok=True)
    if work.resolve() == game_data.resolve() or game_data.resolve() in work.resolve().parents:
        return _refuse('work-inside-target',
                       'work must not live inside game_data (would modify the install)')

    guard = _check_private_target(game_data)
    if guard:
        return guard

    if src is None or (isinstance(src, str) and src.lower() in
                       ('', 'stock', 'baseline', 'previous', 'restore')):
        lock = _lock(work)
        try:
            return restore_baseline(game_data, work, log=log, check_running=check_running)
        finally:
            _unlock(lock)

    src = pathlib.Path(src)
    if src.is_dir():
        hits = sorted(src.rglob('*.jbrmap'))
        if len(hits) != 1:
            return _refuse('source-ambiguous',
                           'expected exactly one .jbrmap under %s, found %d'
                           % (src, len(hits)))
        src = hits[0]
    insp = inspect_map(src)
    if not insp.get('ok'):
        insp['mid'] = str(mid)
        return insp

    if check_running and _game_running():
        return _refuse('game-running',
                       'Jibbers.exe is running; close the game before activating a map')

    lock = _lock(work)
    try:
        bundle = load_bundle(work, insp['md5'], verify=True)
        if force_build or not bundle.get('ok'):
            log('NO verified bundle for %s: %s' % (insp['md5'][:12], bundle.get('message')))
            if os.environ.get('KW_NO_BUILD') == '1':
                return _refuse('build-required',
                               'no verified bundle and KW_NO_BUILD=1 is set',
                               source=str(src), md5=insp['md5'])
            try:
                bundle = build_bundle(str(mid), src, game_data, work, log=log,
                                      name=name or insp['name'], timeout=build_timeout,
                                      force=force_build)
            except (BuildError, OSError) as e:
                log('BUILD FAILED: %s' % e)
                return _refuse('build-failed', str(e), source=str(src),
                               md5=insp['md5'], target=str(game_data))
            if not bundle.get('ok'):
                return bundle
        inst = install_bundle(bundle, game_data, work,
                              label='%s-%s' % (mid, insp['md5'][:8]),
                              log=log, check_running=check_running)
        if not inst.get('ok'):
            return inst
        state = _read_json(work / 'state.json', {}) or {}
        entry = {
            'mid': str(mid), 'name': name or insp['name'], 'map_id': insp['map_id'],
            'source': str(src), 'source_md5': insp['md5'], 'version': insp['version'],
            'importer_revision': IMPORTER_REVISION,
            'bundle_key': insp['md5'][:12], 'installed': _now(),
            'files': {r['file']: r['md5'] for r in inst['files']},
            'backup': inst['backup'],
        }
        state.setdefault('history', []).append(entry)
        state['active'] = entry
        _write_json(work / 'state.json', state)
        return {'ok': True, 'supported': True, 'slots': ['map'],
                'action': 'reused+installed' if bundle.get('reused') else 'built+installed',
                'mid': str(mid), 'name': entry['name'], 'map_id': insp['map_id'],
                'version': insp['version'], 'source': str(src), 'source_md5': insp['md5'],
                'target': str(game_data), 'bundle_dir': bundle['bundle_dir'],
                'bundle_reused': bool(bundle.get('reused')),
                'files': inst['files'], 'backup': inst['backup'],
                'baseline': inst['baseline'], 'resources_unchanged': True,
                'resources': inst['resources'],
                'warnings': ((bundle['manifest'].get('base_assets', {}) or {}).get('warnings', [])
                             + (bundle['manifest'].get('warnings') or []))}
    finally:
        _unlock(lock)


# ------------------------------------------------------------------------ CLI
def _cli():
    ap = argparse.ArgumentParser(prog='launcher_maps.py')
    sub = ap.add_subparsers(dest='cmd', required=True)

    p = sub.add_parser('inspect'); p.add_argument('map')

    p = sub.add_parser('build')
    p.add_argument('--mid', default='local'); p.add_argument('--src', required=True)
    p.add_argument('--game-data', required=True); p.add_argument('--work', required=True)

    p = sub.add_parser('import')
    p.add_argument('--mid', required=True); p.add_argument('--src', required=True)
    p.add_argument('--work', required=True); p.add_argument('--name', default=None)
    p.add_argument('--level3', required=True)
    p.add_argument('--sharedassets1', required=True)
    p.add_argument('--sharedassets3', required=True)

    p = sub.add_parser('activate')
    p.add_argument('--mid', required=True); p.add_argument('--src', default=None)
    p.add_argument('--game-data', required=True); p.add_argument('--work', required=True)
    p.add_argument('--name', default=None); p.add_argument('--force-build', action='store_true')

    p = sub.add_parser('restore')
    p.add_argument('--game-data', required=True); p.add_argument('--work', required=True)

    a = ap.parse_args()
    rc = 2
    if a.cmd == 'inspect':
        d = inspect_map(a.map)
        print(json.dumps(d, indent=2))
        rc = 0 if d.get('ok') else 2
    elif a.cmd == 'build':
        r = build_bundle(a.mid, pathlib.Path(a.src), pathlib.Path(a.game_data),
                         pathlib.Path(a.work))
        print(json.dumps(r, indent=2, default=str))
        rc = 0 if r.get('ok') else 2
    elif a.cmd == 'import':
        r = import_bundle(a.mid, a.src, {'level3': a.level3,
                                        'sharedassets1.assets': a.sharedassets1,
                                        'sharedassets3.assets': a.sharedassets3},
                          a.work, name=a.name)
        print(json.dumps(r, indent=2, default=str))
        rc = 0 if r.get('ok') else 2
    elif a.cmd == 'activate':
        r = activate(a.mid, a.src, a.game_data, a.work, name=a.name,
                     force_build=a.force_build)
        print(json.dumps(r, indent=2, default=str))
        rc = 0 if r.get('ok') else 2
    elif a.cmd == 'restore':
        r = restore_baseline(a.game_data, a.work)
        print(json.dumps(r, indent=2, default=str))
        rc = 0 if r.get('ok') else 2
    return rc


if __name__ == '__main__':
    sys.exit(_cli())

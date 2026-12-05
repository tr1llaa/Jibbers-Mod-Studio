"""Private launcher gear/skin activation service.

This module is the only code allowed to mutate an *isolated private runtime*
(``game_data``).  It never touches the Steam install, the global hub backups
(``installer.GEAR_ORIGINALS``) or ``installer.seed_originals()``; every byte
offset is derived from the ``game_data`` passed to :func:`activate` at call
time.

What it can bind safely
-----------------------
* Textures that already exist in the private runtime for known gear slots
  (board, helmet, mittens, skis, bindings, poles, pants).  These are
  texture-only installs: the stock mesh is retained.
* The private runtime's inline top texture ``310002`` **only** for skins whose
  parent is the ``Jacket HoodDown`` model (``aaebf323-...``).  The runtime's
  binding chain ``17613 -> 310001 -> 310002`` is verified before writing.
* The private runtime's inline goggles texture ``311002`` **only** for skins
  whose parent is the ``Rimless Goggles`` model (``6ccc65aa-...``).  The chain
  ``17607 -> 17763 -> 311002`` is verified before writing.

Any other custom mesh model is never reported as a mesh activation.  If its
slot has a built-in texture (pants, board, ...), the skin art is bound
**texture-only** and the result carries an explicit ``limitation`` naming the
missing model and retained stock mesh.  Slots with no built-in texture
(boots, accessories, ...) are refused with ``unsupported-model`` /
``unsupported-slot``.  If a mod bundles several different skins for one slot,
pass the specific skin directory; the whole mod is refused as ``ambiguous``.

Safety model
------------
``activate`` performs pre-flight validation, snapshots every region it is about
to overwrite, writes only fixed asset filenames under ``game_data``, reads the
bytes back, reloads the assets file to prove the Texture2D decodes to the new
art, and restores the snapshot automatically if anything fails.  Successful
activations are recorded in ``work/launcher-state.json`` and keep the previous
outfit in the active map plus its snapshots, so the prior outfit can be
restored with :func:`restore`.

Reused proven pieces
--------------------
Slot aliases / built-in slot texture ids are the proven tables from
``installer.py``.  The encoder is the proven UnityPy sequence: read the target
Texture2D, ``set_image`` with the target format and mip count, then pad the
mip tail to the engine's exact stream size.
"""
from __future__ import annotations

import copy
import hashlib
import json
import os
import shutil
import struct
import time
import uuid
import zipfile
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable, Iterable, Optional

__all__ = [
    'activate', 'restore', 'active_outfit', 'classify',
    'ActivationError', 'PreflightError', 'RollbackError',
    'TOP_TEXTURE_PID', 'GOGGLES_TEXTURE_PID',
    'JACKET_HOODDOWN_UUID', 'RIMLESS_GOGGLES_UUID',
]

Log = Callable[[str], None]

_HUB = Path(__file__).resolve().parent
_PROJECT = _HUB.parent
_CACHE_ROOTS = (_PROJECT / 'gear-mods', _HUB / 'hub-data' / 'downloads', Path(os.environ['JIBBERS_STUDIO_HOME']) / 'library/mods')

# The demo install that must never be written by this service.  The caller is
# expected to pass an isolated private runtime copy, but an exact match is an
# immediate red flag and refuses before opening any file.
_STEAM_GAME = Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')

# Fixed asset filenames only.  Anything else reported by m_StreamData is
# rejected in pre-flight.
_ALLOWED_FILES = frozenset({'resources.assets', 'resources.assets.resS'})

# Private runtime bindings installed by the private launcher build.
JACKET_HOODDOWN_UUID = 'aaebf323-598f-4f68-927a-3e69c6040107'
RIMLESS_GOGGLES_UUID = '6ccc65aa-d917-44b1-800d-18c6bf4e6c7f'

TOP_TEXTURE_PID = 310002        # Oakley_Bark_Top_Base (DXT5 2048, 12 mips, inline)
TOP_SKIN_MB_PID = 310001        # Skin MB -> 310002
TOP_PIECE_PID = 17613           # top CustomizablePiece -> 310001
GOGGLES_TEXTURE_PID = 311002    # RimlessGoggles_Base (DXT1 1024, 1 mip, inline)
GOGGLES_SKIN_MB_PID = 17763     # Skin MB -> 311002 albedo (+311003 normal)
GOGGLES_PIECE_PID = 17607       # glasses CustomizablePiece -> 17763

# Model uuid -> private slot binding.  These two are hard requirements: the
# private runtime has the model's mesh and its skin texture wired, so any skin
# for these parents can be bound safely.  They resolve even if the model's
# config.json is not present in a local cache.
_SPECIAL_MODEL_SLOTS = {
    JACKET_HOODDOWN_UUID: ('top', 'Jacket HoodDown'),
    RIMLESS_GOGGLES_UUID: ('goggles', 'Rimless Goggles'),
}

_FALLBACK_ALIASES = {
    'board': 'board', 'snowboard': 'board', 'boards': 'board',
    'helmet': 'helmet', 'hat': 'helmet', 'hats': 'helmet',
    'mittens': 'mittens', 'gloves': 'mittens', 'glove': 'mittens',
    'skis': 'skis', 'ski': 'skis',
    'goggles': 'goggles', 'glasses': 'goggles', 'visor': 'goggles',
    'bindings': 'bindings', 'binding': 'bindings',
    'poles': 'poles', 'pole': 'poles',
    'top': 'top', 'tshirt': 'top', 't-shirt': 'top', 'jacket': 'top',
    'pants': 'pants', 'trousers': 'pants',
    'boots': 'boots', 'boot': 'boots',
    'accessory': 'accessory', 'accessories': 'accessory',
    'hoodie': 'top', 'hoodies': 'top', 'longsleeve': 'top', 'long sleeve': 'top', 'jacket hooddown': 'top', 'jacket hoodup': 'top',
    'tops': 'top', 'jackets': 'top', 'shirt': 'top', 'sweater': 'top',
    'snowpants': 'pants', 'snow pants': 'pants', 'trouser': 'pants',
    'beanie': 'helmet', 'cap': 'helmet', 'mitts': 'mittens',
    'ski boots': 'boots', 'snowboard boots': 'boots', 'board boots': 'boots',
    'ski bindings': 'bindings', 'board bindings': 'bindings',
    'balaclava': 'accessory', 'backpack': 'accessory',
}
_FALLBACK_SLOTS = {
    'board': [123, 136, 240, 259, 365, 412, 425, 464],
    'helmet': [264],
    'mittens': [349],
    'skis': [265],
    'bindings': [217],
    'poles': [362],
    'pants': [226, 318],
    'top': [],
    'goggles': [278],
    'boots': [461],
    'accessory': [],
}


class ActivationError(RuntimeError):
    """A hard failure while activating; the runtime was restored if written."""


class PreflightError(ActivationError):
    """Validation failed before any byte was written."""


class RollbackError(ActivationError):
    """The activation failed *and* the automatic restore also failed."""


# --------------------------------------------------------------------------- utils
def _is_uuid(value: Any) -> bool:
    try:
        uuid.UUID(str(value))
        return True
    except (ValueError, AttributeError, TypeError):
        return False


def _md5(data: bytes) -> str:
    return hashlib.md5(data).hexdigest()


def _proven_tables() -> tuple[dict, dict]:
    """Reuse the proven alias/slot tables from installer.py when importable."""
    try:
        import installer  # noqa: WPS433 - deliberate reuse of proven tables
        return {**dict(installer.ALIASES), **_FALLBACK_ALIASES}, {**dict(installer.SLOTS), **_FALLBACK_SLOTS}
    except Exception:  # pragma: no cover - fallback keeps the service standalone
        return dict(_FALLBACK_ALIASES), dict(_FALLBACK_SLOTS)


_ALIASES, _SLOTS = _proven_tables()


# ------------------------------------------------------------------------ classify
@dataclass
class ConfigEntry:
    path: Path
    cfg: dict
    slot: Optional[str]
    name: str
    png: Optional[Path]
    parent: str
    parent_is_model: bool
    model_uuid: Optional[str]
    model_name: Optional[str]
    kind: str  # 'skin' | 'model-skin'


def _load_configs(root: Path, log: Log) -> list[tuple[Path, dict]]:
    out: list[tuple[Path, dict]] = []
    try:
        paths = sorted(root.rglob('config.json'))
    except OSError as exc:
        log('  cannot scan %s: %s' % (root, exc))
        return out
    for p in paths:
        try:
            d = json.loads(p.read_text(encoding='utf-8-sig'))
        except Exception as exc:
            log('  skip unreadable %s: %s' % (p, exc))
            continue
        if isinstance(d, dict):
            out.append((p, d))
    return out


def _find_base_png(folder: Path) -> Optional[Path]:
    for q in sorted(folder.iterdir()):
        if q.is_file() and q.name.lower() == 'base.png':
            return q
    return None


def _model_registry(root: Path, log: Log) -> dict[str, dict]:
    """uuid -> model config (slot defined, no parent), local src first."""
    reg: dict[str, dict] = {}
    roots: list[Path] = [root]
    roots.extend(r for r in _CACHE_ROOTS if r.is_dir() and r != root)
    # A relocated launcher library must participate in parent resolution too.
    try:
        import launcher_library
        cache=launcher_library.cache_root()/'mods'
        if cache.is_dir() and cache not in roots:roots.append(cache)
    except (ImportError,OSError,ValueError):pass
    for base in roots:
        try:
            configs = _load_configs(base, lambda _m: None)
        except Exception:
            continue
        for _p, d in configs:
            mid = d.get('id')
            if mid and 'slot' in d and 'parent' not in d:
                reg.setdefault(str(mid).lower(), d)
    return reg


def classify(root: Path, log: Log = print, registry=None) -> tuple[list[ConfigEntry], bool]:
    """Return (entries, is_model_mod).  Mirrors installer.classify semantics."""
    root = Path(root)
    configs = _load_configs(root, log)
    local_models = {
        str(d['id']).lower(): d for _p, d in configs
        if d.get('id') and 'slot' in d and 'parent' not in d
    }
    registry = dict(registry) if registry is not None else _model_registry(root, log)
    registry.update(local_models)
    try:
        is_model_mod = bool(local_models) or any(root.rglob('*.obj')) or any(root.rglob('piece.json'))
    except Exception:
        is_model_mod = bool(local_models)

    entries: list[ConfigEntry] = []
    for p, d in configs:
        if 'parent' not in d:
            continue
        parent = str(d.get('parent', ''))
        puuid = parent.lower() if _is_uuid(parent) else None
        model = registry.get(puuid) if puuid else None
        if puuid:
            special = _SPECIAL_MODEL_SLOTS.get(puuid)
            if special:
                slot, special_name = special
                model_name = (model or {}).get('name') or special_name
            else:
                raw_slot = str((model or {}).get('slot') or '').lower()
                slot = _ALIASES.get(raw_slot.strip()) or ('accessory' if model is not None and raw_slot == '' else None)
                model_name = (model or {}).get('name')
        else:
            slot = _ALIASES.get(parent.lower().strip())
            model_name = None
        png = _find_base_png(p.parent)
        entries.append(ConfigEntry(
            path=p, cfg=d, slot=slot, name=str(d.get('name') or 'Skin'), png=png,
            parent=parent, parent_is_model=bool(puuid), model_uuid=puuid,
            model_name=model_name,
            kind='model-skin' if puuid else 'skin',
        ))
    return entries, is_model_mod


# --------------------------------------------------------------------- pre-flight
def _prepare_src(src: Path, work: Path, mid: str, log: Log) -> Path:
    src = Path(src)
    if src.is_dir():
        return src
    if src.is_file() and zipfile.is_zipfile(src):
        with open(src, 'rb') as f:
            digest = _md5(f.read(4096))
        dest = work / '_src' / ('%s-%s-%d' % (mid, digest[:10], src.stat().st_size))
        if (dest / '.complete').is_file():
            return dest
        if dest.exists():
            shutil.rmtree(dest, ignore_errors=True)
        tmp = dest.with_name(dest.name + '.extracting')
        shutil.rmtree(tmp, ignore_errors=True)
        tmp.mkdir(parents=True, exist_ok=True)
        with zipfile.ZipFile(src) as zf:
            for info in zf.infolist():
                name = info.filename.replace('\\', '/')
                parts = [x for x in name.split('/') if x not in ('', '.')]
                if (name.startswith('/') or '..' in parts or
                        Path(name).is_absolute() or (len(name) > 1 and name[1] == ':')):
                    raise PreflightError('zip member escapes extraction root: %r' % info.filename)
                zf.extract(info, tmp)
        (tmp / '.complete').write_text('ok', encoding='ascii')
        os.replace(tmp, dest)
        return dest
    raise PreflightError('src is neither a directory nor a zip archive: %s' % src)


def _validate_game_data(game_data: Path) -> Path:
    gd = Path(game_data)
    try:
        if gd.resolve() == _STEAM_GAME.resolve():
            raise PreflightError('refusing to activate against the Steam install: %s' % gd)
    except OSError:
        pass
    if not gd.is_dir():
        raise PreflightError('game_data is not a directory: %s' % gd)
    assets = gd / 'resources.assets'
    if not assets.is_file():
        raise PreflightError('missing private runtime asset: %s' % assets)
    if assets.stat().st_size <= 0:
        raise PreflightError('private runtime asset is empty: %s' % assets)
    # Lock probe: opening for update without writing only fails when another
    # process holds the file.  It never changes bytes.
    try:
        with open(assets, 'r+b'):
            pass
    except OSError as exc:
        raise PreflightError('private runtime asset is not writable (%s): %s' % (exc, assets))
    return gd.resolve()


def _load_env(assets: Path):
    try:
        import UnityPy
    except Exception as exc:  # pragma: no cover
        raise PreflightError('UnityPy is not importable (set PYTHONPATH to pylibs): %s' % exc)
    try:
        env = UnityPy.load(str(assets))
        objects = list(env.objects)
    except Exception as exc:
        raise PreflightError('cannot parse %s: %s' % (assets, exc))
    if not objects:
        raise PreflightError('no objects in %s' % assets)
    return env, objects, {o.path_id: o for o in objects}


@dataclass
class Target:
    file: Path
    file_name: str
    offset: int
    size: int
    pid: int
    texture: str
    fmt: int
    width: int
    height: int
    mips: int
    inline: bool
    before_md5: str = ''
    file_size_before: int = 0


def _inline_offset(obj) -> tuple[int, bytes]:
    """Absolute file offset of an inline Texture2D's image bytes.

    The image data is the final byte array of the serialized Texture2D; its
    first 64 bytes are *not* unique inside 2048x2048 DXT art, so locate the
    complete image and require it to occur exactly once.
    """
    try:
        d = obj.read()
        img = bytes(d.get_image_data())
        raw = obj.get_raw_data()
    except Exception as exc:
        raise PreflightError('cannot read inline texture pid %d: %s' % (obj.path_id, exc))
    if not img:
        raise PreflightError('inline texture pid %d has no image data' % obj.path_id)
    idx = raw.find(img)
    if idx < 0 or raw.find(img, idx + 1) >= 0:
        raise PreflightError('inline texture pid %d image data is not unique in its object'
                             % obj.path_id)
    if idx + len(img) > len(raw):
        raise PreflightError('inline texture pid %d image overruns object' % obj.path_id)
    start = int(obj.byte_start) + idx
    if start <= 0:
        raise PreflightError('inline texture pid %d has no file offset' % obj.path_id)
    return start, img


def _target_for(pid: int, objs: dict, game_data: Path) -> Target:
    ob = objs.get(pid)
    if ob is None:
        raise PreflightError('private runtime is missing required texture pid %d' % pid)
    if ob.type.name != 'Texture2D':
        raise PreflightError('pid %d is %s, expected Texture2D' % (pid, ob.type.name))
    d = ob.read()
    name = getattr(d, 'm_Name', str(pid))
    fmt = int(getattr(d, 'm_TextureFormat', -1))
    width = int(getattr(d, 'm_Width', 0))
    height = int(getattr(d, 'm_Height', 0))
    mips = int(getattr(d, 'm_MipCount', 0))
    sd = getattr(d, 'm_StreamData', None)
    if fmt not in (10, 12):
        raise PreflightError('pid %d %s has unsupported texture format %d' % (pid, name, fmt))
    if width <= 0 or height <= 0 or mips <= 0:
        raise PreflightError('pid %d %s has invalid dimensions %dx%d mips %d'
                             % (pid, name, width, height, mips))
    if sd is not None and getattr(sd, 'path', ''):
        fname = Path(str(sd.path)).name
        if str(sd.path) != fname or fname not in _ALLOWED_FILES:
            raise PreflightError('pid %d streams from disallowed path %r' % (pid, sd.path))
        if fname != 'resources.assets.resS':
            raise PreflightError('pid %d streams from unexpected asset %r' % (pid, fname))
        stream = game_data / fname
        if not stream.is_file():
            raise PreflightError('missing streamed asset %s' % stream)
        try:
            with open(stream, 'r+b'):
                pass
        except OSError as exc:
            raise PreflightError('streamed asset is not writable (%s): %s' % (exc, stream))
        off, size = int(sd.offset), int(sd.size)
        if off < 0 or size <= 0 or off + size > stream.stat().st_size:
            raise PreflightError('pid %d stream range %d+%d is outside %s'
                                 % (pid, off, size, stream))
        target = Target(stream, fname, off, size, pid, str(name), fmt,
                        width, height, mips, False,
                        file_size_before=stream.stat().st_size)
    else:
        off, img = _inline_offset(ob)
        target = Target(game_data / 'resources.assets', 'resources.assets', off, len(img),
                        pid, str(name), fmt, width, height, mips, True,
                        file_size_before=(game_data / 'resources.assets').stat().st_size)
        if off + target.size > target.file.stat().st_size:
            raise PreflightError('inline pid %d range overruns assets' % pid)
    with open(target.file, 'rb') as f:
        f.seek(target.offset)
        target.before_md5 = _md5(f.read(target.size))
    return target


def _check_binding(objs: dict, source_pid: int, target_pid: int, label: str) -> None:
    ob = objs.get(source_pid)
    if ob is None:
        raise PreflightError('private runtime is missing binding object %d (%s)' % (source_pid, label))
    raw = ob.get_raw_data()
    needle = struct.pack('<iq', 0, target_pid)
    if raw.count(needle) != 1:
        raise PreflightError('private runtime binding %s (%d -> %d) was not found exactly once'
                             % (label, source_pid, target_pid))


# ----------------------------------------------------------------------- encoding
def _encode_texture(obj, png: Path, target: Target, log: Log) -> bytes:
    """Proven encoder: resize -> set_image(fmt, mips) -> pad mip tail to size."""
    from PIL import Image
    try:
        src = Image.open(png).convert('RGBA')
    except Exception as exc:
        raise ActivationError('cannot read %s: %s' % (png, exc))
    want = target.size
    img = src.resize((target.width, target.height), Image.LANCZOS) \
        if (target.width, target.height) != src.size else src
    q = copy.copy(obj)
    q.data = None
    try:
        t = q.read()
        t.set_image(img, target_format=target.fmt, mipmap_count=target.mips)
        data = bytearray(t.image_data)
    except Exception as exc:
        raise ActivationError('failed to encode %s as fmt=%d %dx%d mips=%d: %s'
                             % (png.name, target.fmt, target.width, target.height,
                                target.mips, exc))
    block = 8 if target.fmt == 10 else 16
    if len(data) < want:
        tail = bytes(data[-block:]) if len(data) >= block else b'\x00' * block
        while len(data) + block <= want:
            data.extend(tail)
        if len(data) < want:
            data.extend(tail[:want - len(data)])
    if len(data) != want:
        raise ActivationError('encoded %s produced %d bytes, pid %d expects %d'
                             % (png.name, len(data), target.pid, want))
    log('  encoded %s -> pid=%d %s %dx%d fmt=%d mips=%d (%d bytes)'
        % (png.name, target.pid, target.texture, target.width, target.height,
           target.fmt, target.mips, len(data)))
    return bytes(data)


# -------------------------------------------------------------------- state/snap
def _state_path(work: Path) -> Path:
    return work / 'launcher-state.json'


def _load_state(work: Path) -> dict:
    p = _state_path(work)
    if p.is_file():
        try:
            s = json.loads(p.read_text(encoding='utf-8'))
            if isinstance(s, dict):
                s.setdefault('version', 1)
                s.setdefault('active', {})
                s.setdefault('history', [])
                return s
        except Exception:
            pass
    return {'version': 1, 'active': {}, 'history': []}


def _save_state(work: Path, state: dict) -> None:
    p = _state_path(work)
    tmp = p.with_suffix('.json.tmp')
    tmp.write_text(json.dumps(state, indent=2, sort_keys=True), encoding='utf-8')
    os.replace(tmp, p)


def _norm_path(path: Path) -> str:
    return os.path.normcase(str(Path(path).resolve()))


_FINGERPRINT_BYTES = 4 * 1024 * 1024


def _assets_fingerprint(assets: Path) -> str:
    """Structural fingerprint: size + the serialized header/object table.

    Texture pixels live far past this prefix, so ordinary outfit activations
    keep the fingerprint stable, while a rebuilt assets file (new/changed
    objects or data offsets) changes it and invalidates recorded offsets.
    """
    h = hashlib.sha256()
    with open(assets, 'rb') as f:
        h.update(f.read(_FINGERPRINT_BYTES))
    h.update(str(assets.stat().st_size).encode('ascii'))
    return h.hexdigest()


def _check_state_matches(state: dict, game_data: Path) -> None:
    """Refuse to reuse a work dir whose offsets belong to another runtime build.

    Recorded offsets are only valid for the exact private runtime layout that
    produced them; this is the guard that replaces installer.py's global backup
    offsets.
    """
    assets = Path(game_data) / 'resources.assets'
    prev_fp = state.get('assets_fingerprint')
    if prev_fp:
        if _assets_fingerprint(assets) != prev_fp:
            raise PreflightError('work state was recorded for a different private runtime '
                                 'build (assets fingerprint mismatch); refusing stale offsets')
        return
    # Backward compatibility for state files written before the fingerprint.
    prev = state.get('game_data')
    if prev and _norm_path(Path(prev)) != _norm_path(Path(game_data)):
        raise PreflightError('work state belongs to %s, not %s; use a work directory '
                             'for this private runtime' % (prev, game_data))
    prev_size = state.get('assets_size')
    if prev_size and assets.stat().st_size != prev_size:
        raise PreflightError('work state was recorded for an assets file of %d bytes, '
                             'runtime has %d; refusing stale offsets'
                             % (prev_size, assets.stat().st_size))


def _read_region(target: Target) -> bytes:
    with open(target.file, 'rb') as f:
        f.seek(target.offset)
        return f.read(target.size)


def _write_region(target: Target, data: bytes) -> None:
    if len(data) != target.size:
        raise ActivationError('region pid %d size mismatch: %d != %d'
                              % (target.pid, len(data), target.size))
    with open(target.file, 'r+b') as f:
        f.seek(target.offset)
        f.write(data)
        f.flush()
        os.fsync(f.fileno())


def _snapshot(targets: Iterable[Target], work: Path, act_id: str, log: Log) -> tuple[list[dict], Path]:
    snap_dir = work / 'snapshots' / act_id
    snap_dir.mkdir(parents=True, exist_ok=False)
    records: list[dict] = []
    for t in targets:
        before = _read_region(t)
        if _md5(before) != t.before_md5:
            raise ActivationError('pid %d changed between pre-flight and snapshot' % t.pid)
        (snap_dir / ('%d.bin' % t.pid)).write_bytes(before)
        records.append({
            'pid': t.pid, 'texture': t.texture, 'file': t.file_name,
            'offset': t.offset, 'size': t.size, 'md5_before': t.before_md5,
            'sha256_before': hashlib.sha256(before).hexdigest(), 'inline': t.inline,
        })
        log('  snapshot pid=%d %s %s@%d (%d bytes)' % (t.pid, t.texture, t.file_name,
                                                       t.offset, t.size))
    (snap_dir / 'manifest.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
    return records, snap_dir


def _restore_region(game_data: Path, rec: dict, data: bytes) -> None:
    fname = str(rec.get('file', ''))
    if fname not in _ALLOWED_FILES or Path(fname).name != fname:
        raise RollbackError('snapshot names a disallowed asset %r' % fname)
    target = game_data / fname
    if len(data) != rec['size']:
        raise RollbackError('snapshot pid %d size mismatch' % rec['pid'])
    with open(target, 'r+b') as f:
        f.seek(rec['offset'])
        f.write(data)
        f.flush()
        os.fsync(f.fileno())
    with open(target, 'rb') as f:
        f.seek(rec['offset'])
        if _md5(f.read(rec['size'])) != rec['md5_before']:
            raise RollbackError('restore verify failed for pid %d' % rec['pid'])


def _verify_after_write(game_data: Path, items: list[tuple[Target, bytes]],
                        expected_object_count: int) -> None:
    """Read back every region and reload the assets to prove the art decodes."""
    for t, data in items:
        if t.file.stat().st_size != t.file_size_before:
            raise ActivationError('pid %d file size changed from %d to %d'
                                  % (t.pid, t.file_size_before, t.file.stat().st_size))
        got = _read_region(t)
        if _md5(got) != _md5(data):
            raise ActivationError('verify failed for pid %d (%s@%d)'
                                  % (t.pid, t.file_name, t.offset))
    _env, objects, objs = _load_env(game_data / 'resources.assets')
    if len(objects) != expected_object_count:
        raise ActivationError('object count changed after write: %d != %d'
                              % (len(objects), expected_object_count))
    for t, data in items:
        ob = objs.get(t.pid)
        if ob is None or ob.type.name != 'Texture2D':
            raise ActivationError('pid %d missing after write' % t.pid)
        d = ob.read()
        try:
            got = bytes(d.get_image_data())
        except Exception as exc:
            raise ActivationError('pid %d image_data unreadable after write: %s' % (t.pid, exc))
        if _md5(got) != _md5(data):
            raise ActivationError('pid %d texture does not decode to the encoded art' % t.pid)
        if int(getattr(d, 'm_Width', 0)) != t.width or int(getattr(d, 'm_Height', 0)) != t.height:
            raise ActivationError('pid %d dimensions changed after write' % t.pid)


# ------------------------------------------------------------------------- plans
@dataclass
class SlotPlan:
    slot: str
    entry: ConfigEntry
    status: str = 'pending'      # installed | already-active | refused
    code: Optional[str] = None   # unsupported-model | unsupported-slot | ...
    reason: Optional[str] = None
    targets: list[Target] = field(default_factory=list)
    targets_info: list[dict] = field(default_factory=list)
    texture_only: bool = True
    mesh_available: bool = False
    limitation: Optional[str] = None

    def public(self) -> dict:
        rec = {'slot': self.slot, 'skin': self.entry.name, 'status': self.status,
               'kind': self.entry.kind, 'parent': self.entry.parent,
               'texture_only': self.texture_only, 'mesh_available': self.mesh_available}
        if self.code:
            rec['code'] = self.code
        if self.reason:
            rec['reason'] = self.reason
        if self.limitation:
            rec['limitation'] = self.limitation
        if self.entry.model_uuid:
            rec['model'] = {'id': self.entry.model_uuid, 'name': self.entry.model_name}
        if self.targets_info:
            rec['targets'] = list(self.targets_info)
        return rec


def _refuse(plan: SlotPlan, code: str, reason: str) -> SlotPlan:
    plan.status, plan.code, plan.reason = 'refused', code, reason
    return plan


def _plan_entry(entry: ConfigEntry, objs: dict, game_data: Path) -> SlotPlan:
    slot = entry.slot or 'unknown'
    plan = SlotPlan(slot=slot, entry=entry)
    if entry.png is None:
        return _refuse(plan, 'no-base-png', 'skin has no base.png')
    if slot == 'top':
        if entry.parent_is_model and entry.model_uuid == JACKET_HOODDOWN_UUID and TOP_TEXTURE_PID in objs:
            plan.mesh_available = True
            plan.targets = [_target_for(TOP_TEXTURE_PID, objs, game_data)]
            return plan
        if entry.parent_is_model:
            return _refuse(plan, 'unsupported-model',
                           'top skin is for model %s (%s); the private runtime only binds '
                           'inline top texture %d to Jacket HoodDown (%s)'
                           % (entry.model_uuid, entry.model_name, TOP_TEXTURE_PID,
                              JACKET_HOODDOWN_UUID))
        return _refuse(plan, 'unsupported-slot',
                       'top texture %d is only bound for Jacket HoodDown skins; parent %r '
                       'is not that model' % (TOP_TEXTURE_PID, entry.parent))
    if slot == 'goggles':
        if entry.parent_is_model and entry.model_uuid == RIMLESS_GOGGLES_UUID and GOGGLES_TEXTURE_PID in objs:
            _check_binding(objs,GOGGLES_SKIN_MB_PID,GOGGLES_TEXTURE_PID,'custom goggles skin -> texture')
            plan.mesh_available = True
            plan.targets = [_target_for(GOGGLES_TEXTURE_PID, objs, game_data)]
            return plan
        if entry.parent_is_model:
            return _refuse(plan,'unsupported-model','This skin needs its exact goggles model; stock UVs are not equivalent.')
        _check_binding(objs,17763,278,'stock goggles Skin -> albedo')
        if objs[278].read().m_Name!='Goggles_Base_Blue':raise PreflightError('Unexpected stock goggles texture')
        plan.targets=[_target_for(278,objs,game_data)]
        return plan
    if slot == 'boots':
        if entry.parent_is_model:
            return _refuse(plan,'unsupported-model','This skin needs its exact boot model.')
        _check_binding(objs,17762,461,'stock boots Skin -> albedo')
        if objs[461].read().m_Name!='blackouts_BaseColor':raise PreflightError('Unexpected stock boot texture')
        plan.targets=[_target_for(461,objs,game_data)]
        return plan
    if slot in ('accessory', 'unknown'):
        return _refuse(plan, 'unsupported-model' if entry.parent_is_model else 'unsupported-slot',
                       'the private runtime has no built-in texture for slot %r' % slot)
    if entry.parent_is_model:
        pids = _SLOTS.get(slot) or []
        if not pids:
            return _refuse(plan, 'unsupported-model',
                           'custom model %s (%s) is not installed in the private runtime '
                           'and slot %r has no built-in texture'
                           % (entry.model_uuid, entry.model_name, slot))
        # The mesh is not installed, but this slot has stock textures.  Bind
        # the art texture-only and say so explicitly; never claim the model
        # mesh is active.
        plan.texture_only = True
        plan.mesh_available = False
        plan.limitation = ('texture-only: custom model %s (%s) is not installed; the art is '
                           'bound to the stock %s textures and the stock mesh is retained'
                           % (entry.model_uuid, entry.model_name, slot))
        plan.targets = [_target_for(pid, objs, game_data) for pid in pids]
        return plan
    pids = _SLOTS.get(slot) or []
    if not pids:
        return _refuse(plan, 'unsupported-slot',
                       'the private runtime has no built-in texture for slot %r' % slot)
    plan.limitation = 'texture-only install; the stock %s mesh is retained' % slot
    plan.targets = [_target_for(pid, objs, game_data) for pid in pids]
    return plan


def _group_ambiguous(plans: list[SlotPlan], log: Log) -> list[SlotPlan]:
    """Refuse slots where one mod offers several different arts for one slot."""
    groups: dict[str, list[SlotPlan]] = {}
    for p in plans:
        groups.setdefault(p.slot, []).append(p)
    out: list[SlotPlan] = []
    for slot, group in groups.items():
        actionable = [p for p in group if p.status == 'pending']
        if len(actionable) > 1:
            hashes = {}
            for p in actionable:
                try:
                    hashes.setdefault(_md5(p.entry.png.read_bytes()), []).append(p)
                except Exception:
                    pass
            if len(hashes) > 1:
                for p in actionable:
                    _refuse(p, 'ambiguous',
                            'mod contains %d different skins for slot %r; pass the specific '
                            'skin directory as src' % (len(actionable), slot))
                log('  REFUSE slot %s: %d different skins in one mod' % (slot, len(actionable)))
        # identical duplicates: keep the first actionable
        seen = None
        for p in group:
            if p.status != 'pending':
                out.append(p)
            elif seen is None:
                seen = p
                out.append(p)
            else:
                log('  duplicate skin %r for slot %s ignored' % (p.entry.name, slot))
    return out


# -------------------------------------------------------------------- activation
def _activation_id() -> str:
    return time.strftime('%Y%m%d-%H%M%S') + '-' + uuid.uuid4().hex[:8]


def activate(mid: Any, src: Path, game_data: Path, work: Path, log: Log = print) -> dict:
    """Activate a gear/skin mod inside ``game_data``.

    Parameters are exactly the launcher contract: ``mid`` (mod id), ``src``
    (extracted mod root or zip), ``game_data`` (isolated private runtime
    ``Jibbers_Data``), ``work`` (private state directory) and ``log``.

    Returns a dict with ``'slots'`` (the activated slot names, e.g. ``['top']``,
    matching launcher_profile/launcher_maps), an optional ``'name'`` and
    ``'entries'`` with the per-skin detail.  A slot is only reported
    ``installed`` after the written texture was read back and re-decoded;
    refused slots carry a ``code``/``reason`` and never change bytes.
    ``'active'`` means the private outfit now holds the requested art
    (verified), ``'changed'`` means this call wrote bytes, and ``'installed'``
    means at least one slot was newly written.  Hard failures raise
    :class:`ActivationError` after restoring the snapshot.
    """
    mid = str(mid)
    log = log or (lambda _m: None)
    work = Path(work)
    work.mkdir(parents=True, exist_ok=True)
    gd = _validate_game_data(Path(game_data))
    state = _load_state(work)
    _check_state_matches(state, gd)

    root = _prepare_src(Path(src), work, mid, log)
    entries, is_model_mod = classify(root, log)
    if not entries:
        log('  no skin config.json found')
        return {'mid': mid, 'name': mid, 'active': False, 'changed': False,
                'installed': False, 'partial': False, 'status': 'refused',
                'slots': [], 'entries': [],
                'reason': 'no skin config.json found in %s' % root,
                'is_model_mod': is_model_mod}

    log('activate %s from %s (%d entries, model_mod=%s)'
        % (mid, root, len(entries), is_model_mod))
    env, objects, objs = _load_env(gd / 'resources.assets')
    object_count = len(objects)

    plans = [_plan_entry(e, objs, gd) for e in entries]
    plans = _group_ambiguous(plans, log)

    # Verify the private binding chains before any encoding/writing.
    if any(p.status == 'pending' and p.slot == 'top' for p in plans):
        _check_binding(objs, TOP_SKIN_MB_PID, TOP_TEXTURE_PID, 'top Skin MB -> texture')
        _check_binding(objs, TOP_PIECE_PID, TOP_SKIN_MB_PID, 'top piece -> Skin MB')
        log('  verified top binding %d -> %d -> %d'
            % (TOP_PIECE_PID, TOP_SKIN_MB_PID, TOP_TEXTURE_PID))
    if any(p.status == 'pending' and p.slot == 'goggles' and p.entry.parent_is_model for p in plans):
        _check_binding(objs, GOGGLES_SKIN_MB_PID, GOGGLES_TEXTURE_PID, 'goggles Skin MB -> texture')
        _check_binding(objs, GOGGLES_PIECE_PID, GOGGLES_SKIN_MB_PID, 'glasses piece -> Skin MB')
        log('  verified goggles binding %d -> %d -> %d'
            % (GOGGLES_PIECE_PID, GOGGLES_SKIN_MB_PID, GOGGLES_TEXTURE_PID))

    # Encode everything first; decide per target whether a write is needed.
    work_items: list[tuple[Target, bytes]] = []
    encode_cache: dict[tuple, bytes] = {}
    for plan in plans:
        if plan.status != 'pending':
            continue
        plan.status = 'already-active'
        for target in plan.targets:
            key = (str(plan.entry.png), target.fmt, target.width, target.height,
                   target.mips, target.size)
            data = encode_cache.get(key)
            if data is None:
                data = _encode_texture(objs[target.pid], plan.entry.png, target, log)
                encode_cache[key] = data
            new_md5 = _md5(data)
            plan.targets_info.append({
                'pid': target.pid, 'texture': target.texture, 'file': target.file_name,
                'offset': target.offset, 'size': target.size, 'md5': new_md5,
                'md5_before': target.before_md5, 'inline': target.inline,
            })
            if target.before_md5 == new_md5:
                log('  pid=%d %s already holds this art' % (target.pid, target.texture))
                continue
            plan.status = 'installed'
            work_items.append((target, data))

    # Release the parsed assets before mutating the file on disk.
    del objs, objects, env

    statuses = [p.public() for p in plans]
    active_plans = [p for p in plans if p.status in ('installed', 'already-active')]
    slot_names = sorted({p.slot for p in active_plans})
    result_name = next((p.entry.name for p in active_plans),
                       plans[0].entry.name if plans else mid)
    if not active_plans:
        log('  nothing activated: %d slot(s) refused' % len(plans))
        return {'mid': mid, 'name': result_name,
                'active': False, 'changed': False, 'installed': False,
                'partial': False, 'status': 'refused',
                'slots': [], 'entries': statuses,
                'is_model_mod': is_model_mod}

    # Snapshot + write + verify, all-or-nothing.
    act_id = _activation_id()
    snaps: list[dict] = []
    snap_dir: Optional[Path] = None
    wrote = False
    previous_active = copy.deepcopy(state.get('active') or {})
    try:
        if work_items:
            snaps, snap_dir = _snapshot([t for t, _d in work_items], work, act_id, log)
            for target, data in work_items:
                # Mark first: a partial write must still be rolled back.
                wrote = True
                _write_region(target, data)
                log('  wrote pid=%d %s %s@%d' % (target.pid, target.texture,
                                                 target.file_name, target.offset))
            _verify_after_write(gd, work_items, object_count)
            log('  verified %d region(s)' % len(work_items))

        now = time.time()
        new_active = dict(previous_active)
        for plan in plans:
            if plan.status not in ('installed', 'already-active'):
                continue
            target = plan.targets[0]
            record = {'mid': mid, 'name': plan.entry.name, 'slot': plan.slot,
                      'pid': target.pid, 'texture': target.texture,
                      'file': target.file_name, 'offset': target.offset,
                      'size': target.size, 'time': now, 'activation_id': act_id,
                      'texture_only': plan.texture_only, 'kind': plan.entry.kind,
                      'mesh_available': plan.mesh_available,
                      'model': plan.entry.model_uuid}
            # A slot with several texture ids (board/pants) records the first
            # target; all regions are listed in the history snapshot.
            record['md5'] = plan.targets_info[0]['md5'] if plan.targets_info else target.before_md5
            new_active[plan.slot] = record

        state['active'] = new_active
        if work_items or any(p.status == 'already-active' for p in plans):
            state['history'].append({
                'id': act_id, 'time': now, 'mid': mid,
                'name': result_name,
                'game_data': str(gd.resolve()), 'assets_size': (gd / 'resources.assets').stat().st_size,
                'assets_fingerprint': _assets_fingerprint(gd / 'resources.assets'),
                'changed': bool(work_items), 'slots': statuses,
                'previous_active': previous_active,
                'snapshots': snaps, 'snapshot': act_id if snaps else None,
            })
        state['game_data'] = str(gd.resolve())
        state['assets_size'] = (gd / 'resources.assets').stat().st_size
        state['assets_fingerprint'] = _assets_fingerprint(gd / 'resources.assets')
        _save_state(work, state)
    except BaseException as exc:
        rollback_errors = []
        if wrote and snaps and snap_dir is not None:
            for rec in reversed(snaps):
                try:
                    _restore_region(gd, rec, (snap_dir / ('%d.bin' % rec['pid'])).read_bytes())
                except Exception as rb:
                    rollback_errors.append('pid %s: %s' % (rec.get('pid'), rb))
            if rollback_errors:
                raise RollbackError('activation failed (%s) AND rollback failed (%s)'
                                    % (exc, '; '.join(rollback_errors))) from exc
            log('  rolled back %d region(s) after failure' % len(snaps))
        if not isinstance(exc, Exception):
            raise
        if isinstance(exc, ActivationError):
            raise
        raise ActivationError('%s: %s' % (type(exc).__name__, exc)) from exc

    changed = bool(work_items)
    refused = any(p.status == 'refused' for p in plans)
    summary = ('partial' if (changed and refused) else
               'installed' if changed else 'already-active')
    log('  active slots: %s (%s)' % (', '.join(sorted(new_active)) or 'none', summary))
    return {'mid': mid, 'name': result_name,
            'active': True, 'changed': changed,
            'installed': any(p.status == 'installed' for p in plans),
            'partial': refused, 'status': summary,
            'slots': slot_names, 'entries': statuses,
            'activation_id': act_id, 'snapshot': str(snap_dir) if snap_dir else None,
            'active_slots': sorted(new_active), 'is_model_mod': is_model_mod}


# ----------------------------------------------------------------------- restore
def active_outfit(work: Path) -> dict:
    """Current private active map (slot -> record)."""
    return copy.deepcopy(_load_state(Path(work)).get('active') or {})


def restore(work: Path, game_data: Path, activation_id: Optional[str] = None,
            log: Log = print) -> dict:
    """Restore the private outfit snapshot taken by an ``activate`` call.

    Defaults to the most recent activation that actually changed bytes.  The
    snapshot is verified before and after writing, and the active map is set
    back to the state that existed before that activation, preserving all
    other slots.
    """
    work = Path(work)
    log = log or (lambda _m: None)
    gd = _validate_game_data(Path(game_data))
    state = _load_state(work)
    _check_state_matches(state, gd)
    history = state.get('history') or []
    record = None
    if activation_id:
        for rec in history:
            if rec.get('id') == activation_id:
                record = rec
                break
        if record is None:
            raise PreflightError('unknown activation id %r' % activation_id)
    else:
        for rec in reversed(history):
            if rec.get('snapshots') and rec.get('changed') and not rec.get('restored'):
                record = rec
                break
    if record is None:
        raise PreflightError('no changed activation snapshot to restore')
    if not record.get('snapshots'):
        raise PreflightError('activation %r changed no bytes; nothing to restore'
                             % record.get('id'))
    if record.get('assets_fingerprint'):
        if _assets_fingerprint(gd / 'resources.assets') != record['assets_fingerprint']:
            raise PreflightError('private runtime assets fingerprint changed since snapshot')
    else:
        if record.get('game_data') and _norm_path(Path(record['game_data'])) != _norm_path(gd):
            raise PreflightError('snapshot belongs to %s, not %s'
                                 % (record['game_data'], gd.resolve()))
        if record.get('assets_size') and (gd / 'resources.assets').stat().st_size != record['assets_size']:
            raise PreflightError('private runtime asset size changed since snapshot')

    snap_dir = work / 'snapshots' / record['id']
    restored = []
    errors = []
    for rec in reversed(record.get('snapshots') or []):
        try:
            data = (snap_dir / ('%d.bin' % rec['pid'])).read_bytes()
            _restore_region(gd, rec, data)
        except Exception as exc:
            errors.append('pid %s: %s' % (rec.get('pid'), exc))
            continue
        restored.append({'pid': rec['pid'], 'file': rec['file'], 'offset': rec['offset']})
        log('  restored pid=%d %s@%d' % (rec['pid'], rec['file'], rec['offset']))
    if errors:
        raise RollbackError('restore failed for %s' % '; '.join(errors))
    state['active'] = copy.deepcopy(record.get('previous_active') or {})
    record['restored'] = time.time()
    record['restored_at'] = time.time()
    state.setdefault('history', []).append({
        'id': _activation_id(), 'time': time.time(), 'restore_of': record['id'],
        'changed': False, 'snapshots': [], 'previous_active': {},
    })
    _save_state(work, state)
    return {'restored': restored, 'restored_from': record['id'],
            'active_slots': sorted(state['active'])}

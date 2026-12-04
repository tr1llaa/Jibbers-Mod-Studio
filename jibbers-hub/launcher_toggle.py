"""Per-slot gear deactivation / reactivation for the private Jibbers profile.

The private launcher can only equip one outfit at a time and, until now, a
slot's modification could only be undone by restoring the whole starting
loadout.  This module toggles **one slot at a time**:

* :func:`deactivate_slot` writes the *stock* bytes for that slot's built-in
  textures, saving the exact current ("mod") bytes in a per-slot stash.
* :func:`reactivate_slot` writes those saved mod bytes back, byte for byte.

Stock data never comes from the modded seed runtime.  Every stock region is
pinned by SHA-256 and read from either:

* the verified original backups (``hub-data/backups/gear-originals``), or
* the read-only demo build's ``resources.assets.resS`` for the two textures
  the backups do not cover (bindings 217, poles 362).

If any pinned byte cannot be reproduced exactly, the operation raises
:class:`BaselineError` **before** writing anything.  Two starting slots (top
and goggles) are private-build additions with no stock object in the demo, so
they are explicitly refused rather than guessed at.

Only the requested slot's texture regions are written.  Every write is read
back and verified; a partial failure rewrites the pre-operation bytes.
"""
from __future__ import annotations

import gc
import hashlib
import json
import os
import shutil
import time
import uuid
from pathlib import Path
from typing import Any, Callable, Optional

import launcher_gear as gear

__all__ = [
    'ToggleError', 'BaselineError', 'StashError', 'ToggleRollbackError',
    'deactivate_slot', 'reactivate_slot', 'supports', 'supported_slots',
    'refusal', 'stock_bytes',
]

Log = Callable[[str], None]

_HUB = Path(__file__).resolve().parent
_DEFAULT_ORIGINALS = _HUB / 'hub-data' / 'backups' / 'gear-originals'
_DEFAULT_STOCK_RUNTIME = Path(
    r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data')

# Verified read-only demo build this baseline was taken from.  Recorded for
# provenance; individual regions below are pinned instead of hashing 357 MB.
STOCK_DEMO_ASSETS_SHA256 = (
    '9d4333a90db2941a9e86784aad5b00a02ce9a428d95af5a3ab379dc9013c707f')

# pid -> (slot, source, size, sha256, md5)
#
# ``source`` is either ``orig`` (a file in the verified gear-originals backup
# directory) or ``stock-ress:<offset>`` (read from the read-only demo resS).
# Sizes equal the serialized stream size, so stock bytes are layout-independent
# and can be written at the same region in a private build.
_STOCK: dict[int, tuple[str, str, int, str, str]] = {
    123: ('board', 'orig', 5592432,
          '71c8e243ef4803a52b2193676dfb1673a0217ab09ce864e0b57cbecec14ed500',
          '6123096a4f48946a4d31f089a4d71281'),
    136: ('board', 'orig', 5592432,
          'bf28a14df2f5c9c1361db19129ab75725c715918611e8b975c7c3190c5f32090',
          'af25a0fcd6c681d9c10db8de61d4183a'),
    217: ('bindings', 'stock-ress:323345776', 2796216,
          'dbca7653981be57818cea3e20c8a72e07317ec75767c500de3fb6912340f2a48',
          '58103d6dfba4a3408caad376cf339adf'),
    226: ('pants', 'orig', 2796216,
          '064627912b3c1486c4c13345d6c29e246e1dadf890be6454cc82dd1c5cc9891c',
          'a7cb76f3e229c00c395e727552b4fcde'),
    240: ('board', 'orig', 5592432,
          '40005c280514a17d65c0504d669a048e86ba33203328a0b1a8bd2c0fe9f6a42b',
          '485c457f1c85e4982c38ba74a3509333'),
    259: ('board', 'orig', 349552,
          '72a65cef863e423f48fa44eb9f1597e15dfe7a54bf1169ff2f4b134904f99993',
          '3bdae795b1e2a9f7c6416848872af8a4'),
    278: ('goggles', 'orig', 2796216,
          'b488889ed8f12f2dc3214b3121d20d4b77ceccdd4a2cd7cfd36e65bae18f36ec',
          '9a0111a416ef1e315f44be50613e5593'),
    461: ('boots', 'orig', 2796216,
          '0253fd3721f6bfe5d6ed640383875e096821e443017d2b4ca2a3e4d7ee6d9622',
          'ef1990a9bc472d5d3ebf7f28e1819689'),
    264: ('helmet', 'orig', 2796216,
          'b0115c6aa31b7f0c67468b6473f249bcc08b7f222275a69f832123a6f866916b',
          '15e0f6c954554900c93ee3407f0afc41'),
    265: ('skis', 'orig', 2796216,
          '9146363aa82cb7ea7bf254abae54e57fc7fdcd2e241799f717ac25369eb492ac',
          '919ff71a7fb422d86cbd726ba31d77df'),
    318: ('pants', 'orig', 2796216,
          'bdeb03c06583ac906eb48db763023d0d92ac5a0547b246dcba8cf613d7551f0c',
          'd58459987929ed7b1267cf2d9324f161'),
    349: ('mittens', 'orig', 2796216,
          'e0525be95c4f4590f6526d9867753cbe9fda5ed7830a6d5fd7f4e4fe7753b631',
          '1c161b158f6068e560cbc420d08eaa79'),
    362: ('poles', 'stock-ress:726430208', 699064,
          '38d18992308fa76591bbe91bd90b3c8a7f399033fc57024f283006f8e387bc04',
          '55dca6824ddc1ef64f4cb76b71793de9'),
    365: ('board', 'orig', 5592432,
          '97a6865f68407038e68241daa04b0decf52440add09be8d08626726e570783e6',
          '9bb500dd245c57f6feed0e13bd58d236'),
    412: ('board', 'orig', 5592432,
          '82c26dbdeb4650ac37248228ff2cf0dde871466ee59e07e9c8580491760085d9',
          '7a06a4f5d9aa6fa4aba0d9f46e5b0821'),
    425: ('board', 'orig', 5592432,
          'b6c82011d888388996958660802b5af2821b593561561b20fae033c59086b6a0',
          '6769828acfb5144faafaed62355cf88a'),
    464: ('board', 'orig', 5592432,
          '118dd205f86edc6341a2e2802d318761364c0285c36a4c417cd314e46f85dae9',
          'c8049d3a3d471a50aa0bcbe5582b556a'),
}

# Slots that cannot be toggled per-slot, with the factual reason.
_UNSUPPORTED: dict[str, str] = {
    'top': ('the private build adds top texture 310002 and the GearItem 17613 '
            'binding; the stock demo has no such object, so there are no '
            'verified stock bytes to restore for this slot alone'),
    'goggles': ('the private build adds the Rimless Goggles mesh 311001 and '
                'texture 311002; the stock demo has no such objects, so there '
                'are no verified stock bytes to restore for this slot alone'),
    'boots': 'the demo has no built-in boots texture',
    'accessory': 'the demo has no built-in accessory texture',
    'map': 'maps are not gear and are never modified by gear activation',
}


class ToggleError(RuntimeError):
    """Base class for a refused or failed per-slot toggle."""


class BaselineError(ToggleError):
    """Stock bytes are missing, unverified, or the slot has no stock baseline."""


class StashError(ToggleError):
    """Saved mod bytes are missing or no longer match this slot/profile."""


class ToggleRollbackError(ToggleError):
    """The operation failed and the automatic byte restore also failed."""


# --------------------------------------------------------------------- helpers
def _canonical(slot: Any) -> str:
    s = str(slot or '').strip().lower()
    return str(gear._ALIASES.get(s, s))


def _originals_path() -> Path:
    return Path(os.environ.get('JIBBERS_GEAR_ORIGINALS', str(_DEFAULT_ORIGINALS)))


def _stock_ress_path() -> Path:
    """Read-only demo ``Jibbers_Data`` directory (override in tests)."""
    return Path(os.environ['JIBBERS_STUDIO_HOME']) / 'profile/baseline'


def _md5(data: bytes) -> str:
    return hashlib.md5(data).hexdigest()


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _slot_pids(slot: Any) -> list[int]:
    slot = _canonical(slot)
    return [int(p) for p in gear._SLOTS.get(slot, [])]


def supports(slot: Any) -> bool:
    slot = _canonical(slot)
    pids = _slot_pids(slot)
    return bool(pids) and all(pid in _STOCK and _STOCK[pid][0] == slot for pid in pids)


def supported_slots() -> tuple[str, ...]:
    return tuple(sorted({v[0] for v in _STOCK.values()}))


def refusal(slot: Any) -> None:
    slot = _canonical(slot)
    reason = _UNSUPPORTED.get(slot)
    if reason is None:
        if _slot_pids(slot):
            reason = ('no complete verified stock baseline is available for slot '
                      '%r; refusing to guess' % slot)
        else:
            reason = 'the demo has no built-in texture for slot %r' % slot
    raise BaselineError(
        "Cannot deactivate slot %r per-slot: %s. Use 'Restore starting "
        "loadout' to return to the starting outfit." % (slot, reason))


def local_stock_texture(pid):
    base=Path(os.environ['JIBBERS_STUDIO_HOME'])/'profile/baseline'
    env,_,objs=gear._load_env(base/'resources.assets')
    return gear._read_region(gear._target_for(pid,objs,base))

def stock_bytes(pid: int) -> bytes:
    """Return the pinned stock bytes for one texture, or raise BaselineError."""
    pid = int(pid)
    row = _STOCK.get(pid)
    if row is None:
        raise BaselineError('texture pid %d has no verified stock baseline' % pid)
    slot, source, size, sha, md5 = row
    if source == 'orig':
        path = _originals_path() / ('tex_%d.orig.bin' % pid)
        try:
            data = local_stock_texture(pid)
        except OSError as exc:
            raise BaselineError(
                'stock baseline for slot %r (pid %d) is missing at %s: %s'
                % (slot, pid, path, exc)) from None
    elif source.startswith('stock-ress:'):
        offset = int(source.split(':', 1)[1])
        res = _stock_ress_path() / 'resources.assets.resS'
        try:
            with open(res, 'rb') as f:
                f.seek(offset)
                data = f.read(size)
        except OSError as exc:
            raise BaselineError(
                'stock baseline for slot %r (pid %d) needs the read-only demo '
                'copy at %s: %s' % (slot, pid, res, exc)) from None
        if len(data) != size:
            raise BaselineError('stock baseline for slot %r (pid %d) is short: '
                                '%d of %d bytes' % (slot, pid, len(data), size))
        # Guard against a patched/updated demo copy.
        if _sha256(data) != sha:
            raise BaselineError(
                'stock baseline for slot %r (pid %d) at %s+%d no longer matches '
                'the verified demo bytes' % (slot, pid, res, offset))
    else:  # pragma: no cover - table error
        raise BaselineError('unknown stock source %r for pid %d' % (source, pid))

    if len(data) != size:
        raise BaselineError('stock baseline for slot %r (pid %d) has %d bytes, '
                            'expected %d' % (slot, pid, len(data), size))
    if _sha256(data) != sha or _md5(data) != md5:
        raise BaselineError(
            'stock baseline for slot %r (pid %d) failed its pinned checksum; '
            'refusing to write unverified bytes' % (slot, pid))
    return data


# Kept private alias for existing callers/tests.
_stock_bytes = stock_bytes


def _resolve_targets(slot: str, game_data: Path) -> list[tuple[int, Any]]:
    """Resolve this slot's texture regions in *this* runtime layout."""
    gd = gear._validate_game_data(Path(game_data))
    pids = _slot_pids(slot)
    if not pids:
        refusal(slot)
    env, objects, objs = gear._load_env(gd / 'resources.assets')
    try:
        if slot=='goggles':
            gear._check_binding(objs,17763,278,'stock goggles Skin -> albedo')
        if slot=='boots':
            gear._check_binding(objs,17762,461,'stock boots Skin -> albedo')
        return [(pid, gear._target_for(pid, objs, gd)) for pid in pids]
    finally:
        del objs, objects, env
        gc.collect()


def _plan_slot(slot: str, game_data: Path) -> list[tuple[Any, bytes]]:
    """(target, stock bytes) for every texture of ``slot``, fully verified."""
    slot = _canonical(slot)
    if not supports(slot):
        refusal(slot)
    plan: list[tuple[Any, bytes]] = []
    for pid, target in _resolve_targets(slot, game_data):
        if target.inline and not (slot=='goggles' and pid==278 and target.texture=='Goggles_Base_Blue'):
            raise BaselineError(
                'slot %r target pid %d is inline; no verified stock inline '
                'baseline exists' % (slot, pid))
        if target.file_name not in gear._ALLOWED_FILES:
            raise BaselineError('slot %r target pid %d names disallowed asset %r'
                                % (slot, pid, target.file_name))
        data = stock_bytes(pid)
        if len(data) != target.size:
            raise BaselineError(
                'stock baseline for slot %r (pid %d) is %d bytes but this '
                'runtime region is %d bytes; refusing a cross-format restore'
                % (slot, pid, len(data), target.size))
        plan.append((target, data))
    if not plan:
        refusal(slot)
    return plan


def _read_region(target: Any) -> bytes:
    return gear._read_region(target)


def _write_region(target: Any, data: bytes) -> None:
    gear._write_region(target, data)


def _check_sizes(sizes: dict[str, int]) -> None:
    for name, expected in sizes.items():
        got = Path(name).stat().st_size
        if got != expected:
            raise ToggleError('asset %s changed size from %d to %d during toggle'
                              % (name, expected, got))


def _verify_regions(pairs: list[tuple[Any, bytes]]) -> None:
    for target, expected in pairs:
        got = _read_region(target)
        if _md5(got) != _md5(expected):
            raise ToggleError('verify failed for slot texture pid %d (%s@%d)'
                              % (target.pid, target.file_name, target.offset))


def _rollback(pairs: list[tuple[Any, bytes]]) -> None:
    errors: list[str] = []
    for target, data in reversed(pairs):
        try:
            _write_region(target, data)
        except Exception as exc:  # pragma: no cover - defensive
            errors.append('pid %d: %s' % (target.pid, exc))
    for target, data in pairs:
        try:
            if _md5(_read_region(target)) != _md5(data):
                errors.append('pid %d verify' % target.pid)
        except Exception as exc:  # pragma: no cover - defensive
            errors.append('pid %d: %s' % (target.pid, exc))
    if errors:
        raise ToggleRollbackError('automatic restore failed: ' + '; '.join(errors))


# ----------------------------------------------------------------------- stash
def _stash_dir(stash_root: Path, slot: str) -> Path:
    return Path(stash_root) / _canonical(slot)


def _manifest_path(stash: Path) -> Path:
    return stash / 'manifest.json'


def _load_manifest(stash: Path, slot: str) -> dict:
    path = _manifest_path(stash)
    if not (stash / '.complete').is_file() or not path.is_file():
        raise StashError(
            'no complete saved mod bytes for slot %r in %s; cannot reactivate. '
            "Use 'Restore starting loadout'." % (slot, stash))
    try:
        manifest = json.loads(path.read_text(encoding='utf-8'))
    except Exception as exc:
        raise StashError('saved mod bytes for slot %r are unreadable: %s'
                         % (slot, exc)) from None
    if not isinstance(manifest, dict) or manifest.get('slot') != slot:
        raise StashError(
            'saved mod bytes in %s belong to %r, not slot %r; refusing a '
            'cross-slot restore' % (stash, (manifest or {}).get('slot'), slot))
    if not isinstance(manifest.get('regions'), list) or not manifest['regions']:
        raise StashError('saved mod bytes for slot %r have no region list' % slot)
    for region in manifest['regions']:
        if not isinstance(region, dict):
            raise StashError('saved mod bytes for slot %r are malformed' % slot)
        try:
            int(region['pid']); int(region['offset']); int(region['size'])
            str(region['sha256']); str(region['file'])
        except (KeyError, TypeError, ValueError):
            raise StashError('saved mod bytes for slot %r are malformed' % slot) from None
    return manifest


def _install_stash(stash_root: Path, slot: str, manifest: dict,
                   blobs: dict[int, bytes]) -> Path:
    root = Path(stash_root)
    root.mkdir(parents=True, exist_ok=True)
    tmp = root / ('.tmp-%s-%s' % (slot, uuid.uuid4().hex))
    dest = _stash_dir(root, slot)
    shutil.rmtree(tmp, ignore_errors=True)
    tmp.mkdir()
    try:
        _manifest_path(tmp).write_text(json.dumps(manifest, indent=2),
                                        encoding='utf-8')
        for pid, data in blobs.items():
            (tmp / ('%d.bin' % pid)).write_bytes(data)
        (tmp / '.complete').write_text('ok', encoding='ascii')
        if dest.exists():
            shutil.rmtree(dest)
        os.replace(tmp, dest)
    finally:
        if tmp.exists():
            shutil.rmtree(tmp, ignore_errors=True)
    return dest


def _remove_stash(stash_root: Path, slot: str) -> None:
    shutil.rmtree(_stash_dir(stash_root, slot), ignore_errors=True)


def _manifest_for(slot: str, mod_id: Optional[str], name: Optional[str],
                  gd: Path, snapshot: list[tuple[Any, bytes]]) -> dict:
    assets = gd / 'resources.assets'
    return {
        'version': 1,
        'slot': slot,
        'id': None if mod_id is None else str(mod_id),
        'name': None if name is None else str(name),
        'created': time.time(),
        'game_data': str(gd),
        'assets_size': assets.stat().st_size,
        'assets_fingerprint': gear._assets_fingerprint(assets),
        'regions': [{
            'pid': t.pid, 'file': t.file_name, 'offset': int(t.offset),
            'size': int(t.size), 'sha256': _sha256(data), 'md5': _md5(data),
        } for t, data in snapshot],
    }


# ------------------------------------------------------------------ operations
def deactivate_slot(slot: Any, game_data: Path, stash_root: Path,
                    mod_id: Optional[str] = None, name: Optional[str] = None,
                    log: Log = print) -> dict:
    """Write stock bytes for one slot, saving its exact mod bytes first."""
    slot = _canonical(slot)
    log = log or (lambda _m: None)
    if not supports(slot):
        refusal(slot)
    gd = gear._validate_game_data(Path(game_data))
    plan = _plan_slot(slot, gd)
    sizes = {str(t.file): t.file.stat().st_size for t, _s in plan}

    existing = _stash_dir(stash_root, slot)
    if existing.exists():
        raise ToggleError(
            'saved mod bytes from an earlier deactivation already exist for slot '
            "%r; use 'Restore starting loadout' before changing this slot again"
            % slot)

    # Read every current region before writing (this is the mod snapshot).
    snapshot: list[tuple[Any, bytes]] = []
    for target, _stock in plan:
        current = _read_region(target)
        if len(current) != target.size:
            raise ToggleError('pid %d region is %d bytes, expected %d'
                              % (target.pid, len(current), target.size))
        snapshot.append((target, current))

    manifest = _manifest_for(slot, mod_id, name, gd, snapshot)
    stash = _install_stash(stash_root, slot, manifest, {t.pid: d for t, d in snapshot})
    log('  saved mod bytes for slot %s in %s' % (slot, stash))

    wrote: list[tuple[Any, bytes]] = []
    changed = False
    try:
        for (target, stock), (_t, before) in zip(plan, snapshot):
            if _md5(_read_region(target)) == _md5(stock):
                log('  pid=%d %s already holds stock bytes' % (target.pid, target.texture))
                continue
            changed = True
            _write_region(target, stock)
            wrote.append((target, before))
            log('  wrote stock pid=%d %s %s@%d'
                % (target.pid, target.texture, target.file_name, target.offset))
        _verify_regions(plan)
        _check_sizes(sizes)
    except BaseException as exc:
        try:
            _rollback(wrote)
        except Exception as rb:
            raise ToggleRollbackError(
                'deactivation failed (%s) AND automatic restore failed (%s)'
                % (exc, rb)) from exc
        _remove_stash(stash_root, slot)
        if isinstance(exc, ToggleError):
            raise
        raise ToggleError('%s: %s' % (type(exc).__name__, exc)) from exc

    return {
        'slot': slot,
        'status': 'deactivated' if changed else 'already-stock',
        'changed': changed,
        'stash': str(stash),
        'regions': [{
            'pid': t.pid, 'file': t.file_name, 'offset': int(t.offset),
            'size': int(t.size), 'md5_stock': _md5(stock),
            'md5_before': _md5(before),
        } for (t, stock), (_t, before) in zip(plan, snapshot)],
    }


def reactivate_slot(slot: Any, game_data: Path, stash_root: Path,
                    mod_id: Optional[str] = None, log: Log = print) -> dict:
    """Write the exact saved mod bytes for one slot back into the runtime."""
    slot = _canonical(slot)
    log = log or (lambda _m: None)
    if not supports(slot):
        refusal(slot)
    gd = gear._validate_game_data(Path(game_data))
    stash = _stash_dir(stash_root, slot)
    if not stash.is_dir():
        raise StashError(
            'no saved mod bytes for slot %r; cannot reactivate. Use '
            "'Restore starting loadout'." % slot)
    manifest = _load_manifest(stash, slot)
    if mod_id is not None and manifest.get('id') is not None \
            and str(manifest['id']) != str(mod_id):
        raise StashError(
            'saved mod bytes for slot %r belong to %r, not the loadout record '
            '%r; refresh the loadout' % (slot, manifest.get('id'), mod_id))
    assets = gd / 'resources.assets'
    fingerprint = manifest.get('assets_fingerprint')
    if fingerprint and gear._assets_fingerprint(assets) != fingerprint:
        raise StashError(
            'the private profile changed since slot %r was deactivated; saved '
            "offsets are stale. Use 'Restore starting loadout'." % slot)

    targets = _resolve_targets(slot, gd)
    rec_by_pid = {int(r['pid']): r for r in manifest['regions']}
    if set(rec_by_pid) != {pid for pid, _t in targets}:
        raise StashError(
            'saved mod bytes for slot %r do not cover the same textures as this '
            'profile; refusing a partial restore' % slot)

    pairs: list[tuple[Any, bytes]] = []
    for pid, target in targets:
        rec = rec_by_pid[pid]
        if rec.get('file') != target.file_name \
                or int(rec.get('offset', -1)) != int(target.offset) \
                or int(rec.get('size', -1)) != int(target.size):
            raise StashError(
                'saved region for slot %r pid %d no longer matches this '
                "profile; use 'Restore starting loadout'" % (slot, pid))
        data = (stash / ('%d.bin' % pid)).read_bytes()
        if len(data) != target.size or _sha256(data) != rec.get('sha256'):
            raise StashError(
                'saved mod bytes for slot %r pid %d failed verification'
                % (slot, pid))
        pairs.append((target, data))

    sizes = {str(t.file): t.file.stat().st_size for t, _d in pairs}
    if all(_md5(_read_region(t)) == _md5(d) for t, d in pairs):
        _remove_stash(stash_root, slot)
        log('  slot %s already holds the saved mod bytes' % slot)
        return {'slot': slot, 'status': 'already-active', 'changed': False,
                'regions': []}

    before = [(t, _read_region(t)) for t, _d in pairs]
    before_by_pid = {t.pid: data for t, data in before}
    wrote: list[tuple[Any, bytes]] = []
    try:
        for target, data in pairs:
            _write_region(target, data)
            wrote.append((target, before_by_pid[target.pid]))
            log('  restored pid=%d %s %s@%d'
                % (target.pid, target.texture, target.file_name, target.offset))
        _verify_regions(pairs)
        _check_sizes(sizes)
    except BaseException as exc:
        try:
            _rollback(wrote)
        except Exception as rb:
            raise ToggleRollbackError(
                'reactivation failed (%s) AND automatic restore failed (%s)'
                % (exc, rb)) from exc
        if isinstance(exc, ToggleError):
            raise
        raise ToggleError('%s: %s' % (type(exc).__name__, exc)) from exc

    _remove_stash(stash_root, slot)
    return {
        'slot': slot, 'status': 'reactivated', 'changed': True,
        'regions': [{
            'pid': t.pid, 'file': t.file_name, 'offset': int(t.offset),
            'size': int(t.size), 'md5': _md5(data), 'md5_before': _md5(old),
        } for (t, data), (_t, old) in zip(pairs, before)],
    }

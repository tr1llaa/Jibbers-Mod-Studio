"""Verified, launcher-facing mod library for Jibbers.

Public API
----------
catalog(tag, refresh=False) -> list[dict]
    Mods in the existing ``modio_client.norm`` schema.  ``tag`` is one of
    ``Map`` / ``Skin`` / ``Model`` (case-insensitive) or ``None``/``""`` for
    every mod.  Cached catalog data is used with no API key; ``refresh=True``
    needs a key.

acquire(mid, log=print) -> pathlib.Path
    Return the ``src`` directory of a verified, safely extracted mod inside
    the launcher cache.  Prior downloads made by the old Hub are reused when
    their md5 matches the cached catalog.  Network downloads require a key.

library() -> list[dict]
    Persisted acquisitions as ``{"id", "name", "tags"}`` dictionaries.  Works
    after a restart because each item carries ``.jibbers-acquired.json``.

Safety
------
* Published MD5 is checked when present. Published maps with genuinely absent MD5 may use authenticated CDN transport, exact metadata size, ZIP CRC checks and local SHA256 cache integrity (not a publisher checksum).
* ZIPs are vetted before extraction: no absolute paths, ``..`` traversal,
  symlinks/special files, Windows device names, drive/UNC/ADS paths, duplicate
  or case-colliding names, or oversized/bomb-like archives.
* Extraction is manual (never ``extractall``), files are written with ``xb``
  and no executable bits.  Nothing downloaded is ever executed or imported.
* The cache root is ``E:/Jibbers-Launcher/library`` by default (override with
  ``JIBBERS_LAUNCHER_LIBRARY`` or ``configure(root=...)``).  Layout::
      catalog/Map.json, Skin.json, Model.json, all.json (+ .meta.json)
      mods/<id>/archive/<verified>.zip
      mods/<id>/src/...                 (returned by acquire)
      mods/<id>/.jibbers-acquired.json  (persisted library metadata)
* API keys are read from the environment on every call, first match wins:
  ``JIBBERS_MODIO_KEY``, ``MODIO_API_KEY``, ``MODIO_KEY``.  They are never
  logged, cached, or written to disk.  Signed download URLs are used once and
  never logged or persisted.
"""
from __future__ import annotations

import hashlib
import json
import os
import pathlib
import re
import shutil
import stat
import threading
import time
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
import uuid
import zipfile

# Reuse the existing normaliser when the module is available.  The fallback is
# byte-for-byte the same schema, so this module also works if it is copied into
# the launcher without modio_client.py beside it.
try:  # pragma: no cover - exercised implicitly when the Hub tree is present
    import modio_client as _modio_client
except Exception:  # pragma: no cover
    _modio_client = None

__all__ = ("catalog", "acquire", "library", "configure", "cache_root",
           "has_key", "safe_extract", "TAGS")

TAGS = ("Map", "Skin", "Model", "Clothing")
GAME = 14229
_GAME_PATH = "/games/%d" % GAME
# Game-specific host first: it is the endpoint the old Hub proved out.  The
# generic host is only a fallback for the same /games/14229/... paths.
API_BASES = ("https://g-14229.modapi.io/v1",)
KEY_ENVS = ("JIBBERS_MODIO_KEY", "MODIO_API_KEY", "MODIO_KEY")
USER_AGENT = "JibbersLauncher/1.0"
MAX_CATALOG_ITEMS = 5000

_GIB = 1024 ** 3
LIMITS = {
    "max_archive_bytes": 2 * _GIB,
    "max_entries": 20000,
    "max_total_uncompressed": 4 * _GIB,
    "max_file_uncompressed": 2 * _GIB,
    "max_ratio": 1000,
    "max_path_length": 250,
}

_RESERVED = {
    "CON", "PRN", "AUX", "NUL",
    "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
    "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³",
    "CONIN$", "CONOUT$", "CLOCK$",
}
_ALLOWED_METHODS = {zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED,
                    zipfile.ZIP_BZIP2, zipfile.ZIP_LZMA}

_ROOT = None
_LEGACY_HUB_DATA = None
_LOCKS = {}
_LOCKS_GUARD = threading.Lock()


# --------------------------------------------------------------------- config
def _project_hub_data():
    env = os.environ.get("JIBBERS_HUB_DATA")
    if env:
        return pathlib.Path(env).expanduser()
    return pathlib.Path(__file__).resolve().parent / "hub-data"


def default_root():
    env = os.environ.get("JIBBERS_LAUNCHER_LIBRARY")
    if env:
        return pathlib.Path(env).expanduser()
    if os.name == "nt" and pathlib.Path("E:/").exists():
        return pathlib.Path("E:/Jibbers-Launcher/library")
    base = os.environ.get("LOCALAPPDATA") or os.environ.get("XDG_CACHE_HOME")
    if not base:
        base = str(pathlib.Path.home())
    return pathlib.Path(base) / "JibbersLauncher" / "library"


def configure(root=None, legacy_hub_data=None):
    """Point the library at a different cache / legacy Hub data directory.

    Intended for tests and for the launcher's settings screen.  Passing
    ``None`` restores the environment/default behaviour.
    """
    global _ROOT, _LEGACY_HUB_DATA
    _ROOT = pathlib.Path(root).expanduser() if root is not None else None
    _LEGACY_HUB_DATA = (pathlib.Path(legacy_hub_data).expanduser()
                        if legacy_hub_data is not None else None)
    with _LOCKS_GUARD:
        _LOCKS.clear()


def cache_root():
    return _ROOT if _ROOT is not None else default_root()


def hub_data():
    return _LEGACY_HUB_DATA if _LEGACY_HUB_DATA is not None else _project_hub_data()


def _layout():
    root = cache_root()
    return {
        "root": root,
        "catalog": root / "catalog",
        "mods": root / "mods",
        "trash": root / ".trash",
    }


def _ensure_layout():
    lay = _layout()
    for key in ("catalog", "mods", "trash"):
        lay[key].mkdir(parents=True, exist_ok=True)
    return lay


# ------------------------------------------------------------------ key / API
def has_key():
    return any((os.environ.get(name) or "").strip() for name in KEY_ENVS)


def _key():
    for name in KEY_ENVS:
        value = (os.environ.get(name) or "").strip()
        if value:
            return value
    raise RuntimeError(
        "No mod.io API key. Set MODIO_API_KEY (or MODIO_KEY / "
        "JIBBERS_MODIO_KEY) in the launcher environment.")


def _api_bases():
    return API_BASES


def _api_get(path, **params):
    """GET a mod.io path, trying the game-specific host first.

    Error messages contain the HTTP status and path only: never the request
    URL, query string, or API key.
    """
    key = _key()
    last = "mod.io request failed for %s" % path
    for base in _api_bases():
        query = dict(params)
        query["api_key"] = key
        url = base + path + "?" + urllib.parse.urlencode(query, doseq=True)
        req = urllib.request.Request(url, headers={
            "Accept": "application/json",
            "User-Agent": USER_AGENT,
        })
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                raw = resp.read()
        except urllib.error.HTTPError as exc:
            last = "mod.io HTTP %s for %s" % (exc.code, path)
            try:
                exc.close()
            except Exception:
                pass
            continue
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            reason = getattr(exc, "reason", exc)
            last = "mod.io network error (%s) for %s" % (
                type(reason).__name__, path)
            continue
        try:
            data = json.loads(raw)
        except Exception:
            last = "mod.io returned invalid JSON for %s" % path
            continue
        if isinstance(data, dict) and isinstance(data.get("error"), dict):
            last = "mod.io API error %s for %s" % (
                data["error"].get("code"), path)
            continue
        return data
    raise RuntimeError(last)


def _sanitize(exc):
    """Short, log-safe exception text (defence in depth)."""
    text = "%s: %s" % (type(exc).__name__, exc)
    text = re.sub(r"https?://\S+", "<url>", text)
    text = re.sub(r"(?i)\b(api_key|key|token|signature)=[^&\s]+",
                  r"\1=<redacted>", text)
    return text[:300]


def _fallback_norm(mod):
    modfile = mod.get("modfile") or {}
    return {
        "id": mod["id"],
        "name": mod["name"],
        "slug": mod.get("name_id", ""),
        "summary": mod.get("summary", ""),
        "tags": [t.get("name") for t in (mod.get("tags") or [])
                 if isinstance(t, dict) and t.get("name")],
        "thumb": ((mod.get("logo") or {}).get("thumb_320x180") or ""),
        "downloads": mod.get("downloads", 0),
        "subscribers": mod.get("subscribers", 0),
        "updated": mod.get("date_updated", 0),
        "live": mod.get("date_live", 0),
        "author": ((mod.get("submitted_by") or {}).get("username") or ""),
        "file": {
            "id": modfile.get("id"),
            "name": modfile.get("filename"),
            "size": modfile.get("filesize"),
            "md5": ((modfile.get("filehash") or {}).get("md5") or ""),
            "version": modfile.get("version"),
        },
    }


def _normalise(mod):
    if _modio_client is not None:
        try:
            data = _modio_client.norm(mod)
        except Exception:
            data = _fallback_norm(mod)
    else:
        data = _fallback_norm(mod)
    if not isinstance(data, dict) or data.get("id") is None:
        raise ValueError("mod record has no id")
    data["id"] = int(data["id"])
    data["name"] = str(data.get("name") or data["id"])
    data["tags"] = [str(t) for t in (data.get("tags") or [])]
    file_meta = data.get("file") or {}
    try:
        size = int(file_meta.get("size") or 0)
    except (TypeError, ValueError):
        size = 0
    data["file"] = {
        "id": file_meta.get("id"),
        "name": str(file_meta.get("name") or ""),
        "size": size,
        "md5": str(file_meta.get("md5") or "").lower(),
        "version": file_meta.get("version"),
    }
    return data


def _fetch_mod(mid):
    data = _api_get("%s/mods/%s" % (_GAME_PATH, mid))
    if isinstance(data, dict) and isinstance(data.get("data"), dict):
        data = data["data"]
    return _normalise(data)


def _latest_file(mid):
    data = _api_get("%s/mods/%s/files" % (_GAME_PATH, mid),
                    _limit=100, _sort="-date_added")
    files = data.get("data") if isinstance(data, dict) else None
    if not files:
        raise RuntimeError("mod %s has no downloadable files" % mid)
    newest = files[0]
    filehash = newest.get("filehash") or {}
    download = newest.get("download") or {}
    md5 = str(filehash.get("md5") or "").lower()
    url = str(download.get("binary_url") or "")
    fallback = False
    if not re.fullmatch(r"[0-9a-f]{32}", md5):
        if md5:
            raise RuntimeError("mod %s has malformed MD5; refusing" % mid)
        # Never downgrade a malformed or mismatching hash. Confirm the exact
        # current, accepted map file independently via the mod detail endpoint.
        raw = _api_get("%s/mods/%s" % (_GAME_PATH, mid))
        if isinstance(raw.get("data"), dict):
            raw = raw["data"]
        active = raw.get("modfile") or {}
        published_md5 = str((active.get("filehash") or {}).get("md5") or "").lower()
        tags = {str(t.get("name", "")).casefold() for t in raw.get("tags", []) if isinstance(t, dict)}
        if (str(raw.get("id")) != str(mid) or raw.get("status") != 1
                or "map" not in tags or str(newest.get("mod_id")) != str(mid)
                or str(active.get("mod_id")) != str(mid)
                or not isinstance(newest.get("id"), int) or newest["id"] <= 0
                or active.get("id") != newest.get("id")
                or active.get("filesize") != newest.get("filesize")
                or active.get("filename") != newest.get("filename")
                or any(f.get("virus_status") != 1 or f.get("virus_positive") != 0 for f in (active, newest))):
            raise RuntimeError("mod %s has no verified current map file metadata" % mid)
        if published_md5:
            if not re.fullmatch(r"[0-9a-f]{32}", published_md5):
                raise RuntimeError("mod %s has malformed current-file MD5" % mid)
            md5 = published_md5
        else:
            fallback = True
            _check_map_cdn_url(url)
    if not url:
        raise RuntimeError("mod %s has no binary download URL" % mid)
    try:
        size = int(newest.get("filesize") or 0)
    except (TypeError, ValueError):
        size = 0
    return ({
        "id": newest.get("id"),
        "name": str(newest.get("filename") or ""),
        "size": size,
        "md5": md5,
        "version": newest.get("version"),
        "origin_only": fallback,
    }, url)


# ------------------------------------------------------------- catalog cache
def _canon_tag(tag):
    if tag is None:
        return None
    text = str(tag).strip()
    if not text or text.lower() == "all":
        return None
    for known in TAGS:
        if text.lower() == known.lower():
            return known
    raise ValueError("unknown mod tag %r; expected one of %s"
                     % (tag, ", ".join(TAGS)))


def _read_json(path):
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def _atomic_write_bytes(path, data):
    path = pathlib.Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(".%s.tmp-%s" % (path.name, uuid.uuid4().hex))
    try:
        with open(tmp, "wb") as fh:
            fh.write(data)
            fh.flush()
            os.fsync(fh.fileno())
        _replace(tmp, path)
    finally:
        if tmp.exists():
            try:
                tmp.unlink()
            except OSError:
                pass


def _catalog_filename(tag):
    return (tag or "all") + ".json"


def _valid_catalog(data):
    if not isinstance(data, list):
        return None
    out = []
    for mod in data:
        if not isinstance(mod, dict) or mod.get("id") is None:
            continue
        try:
            item = dict(mod)
            item["id"] = int(item["id"])
            item["name"] = str(item.get("name") or item["id"])
            item["tags"] = [str(t) for t in (item.get("tags") or [])]
            file_meta = item.get("file") if isinstance(item.get("file"), dict) else {}
            item["file"] = {
                "id": file_meta.get("id"),
                "name": str(file_meta.get("name") or ""),
                "size": int(file_meta.get("size") or 0),
                "md5": str(file_meta.get("md5") or "").lower(),
                "version": file_meta.get("version"),
            }
        except (TypeError, ValueError):
            continue
        out.append(item)
    if data and not out:
        return None
    return out


def _read_catalog_file(directory, tag):
    data = _read_json(pathlib.Path(directory) / _catalog_filename(tag))
    return _valid_catalog(data)


def _read_cached(tag, seed_legacy=True):
    """Read a cached tag list; seed the launcher cache from the old Hub once."""
    lay = _layout()
    data = _read_catalog_file(lay["catalog"], tag)
    if data is not None:
        return data

    legacy_dir = hub_data() / "catalog"
    if tag is None:
        # An aggregate can be assembled from complete per-tag caches without
        # touching the network (the launcher cache is written per tag).
        merged, found = [], 0
        for known in TAGS:
            part = _read_catalog_file(lay["catalog"], known)
            if part is None:
                part = _read_catalog_file(legacy_dir, known)
            if part is None:
                continue
            found += 1
            merged.extend(part)
        if found != len(TAGS):
            return None
        data = _dedupe(merged)
    else:
        data = _read_catalog_file(legacy_dir, tag)
    if data is None:
        return None
    if seed_legacy:
        try:
            _write_catalog(tag, data, source="legacy-hub-cache")
        except OSError:
            pass
    return data


def _dedupe(items):
    seen, out = set(), []
    for mod in items:
        mid = mod.get("id")
        if mid in seen:
            continue
        seen.add(mid)
        out.append(mod)
    return out


def _write_catalog(tag, items, source):
    lay = _ensure_layout()
    path = lay["catalog"] / _catalog_filename(tag)
    body = json.dumps(items, ensure_ascii=False).encode("utf-8")
    _atomic_write_bytes(path, body)
    meta = {
        "schema": 1,
        "tag": tag or "all",
        "count": len(items),
        "fetched_at": int(time.time()),
        "source": source,
    }
    try:
        _atomic_write_bytes(path.with_suffix(".meta.json"),
                            json.dumps(meta, indent=2).encode("utf-8"))
    except OSError:
        pass


def _fetch_catalog(tag):
    items, offset, total = [], 0, None
    while offset < MAX_CATALOG_ITEMS:
        params = {"_limit": 100, "_offset": offset, "_sort": "-date_updated"}
        if tag:
            params["tags"] = tag
        data = _api_get("%s/mods" % _GAME_PATH, **params)
        if not isinstance(data, dict):
            raise RuntimeError("mod.io catalog response is not an object")
        batch = data.get("data") or []
        if not isinstance(batch, list):
            raise RuntimeError("mod.io catalog data is not a list")
        try:
            total = int(data.get("result_total") or 0)
        except (TypeError, ValueError):
            total = 0
        for raw in batch:
            try:
                items.append(_normalise(raw))
            except Exception:
                continue
        offset += len(batch)
        if not batch or len(batch) < 100 or (total and offset >= total):
            break
    return _dedupe(items)


def catalog(tag, refresh=False):
    """Return the normalized mod list for a tag, using cache when possible."""
    canon = _canon_tag(tag)
    if not refresh:
        cached = _read_cached(canon)
        if cached is not None:
            return cached
    if not has_key():
        raise RuntimeError(
            "No cached catalog for tag %r and no mod.io API key is set; "
            "cannot refresh offline." % (canon or "all"))
    items = _fetch_catalog(canon)
    _write_catalog(canon, items, source="mod.io")
    return items


# ---------------------------------------------------------- archive vetting
def _md5_file(path):
    digest = hashlib.md5()
    with open(path, "rb") as fh:
        while True:
            chunk = fh.read(1 << 20)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def _limits(overrides=None):
    result = dict(LIMITS)
    if overrides:
        result.update(overrides)
    return result


def _is_reserved(part):
    base = unicodedata.normalize("NFC", part).split(".")[0].rstrip(" ").upper()
    return base in _RESERVED


def _clean_rel(name, max_len=200):
    """Normalize and vet a ZIP member name; raise ValueError when unsafe."""
    if not isinstance(name, str) or not name:
        raise ValueError("empty ZIP member name")
    if "\x00" in name:
        raise ValueError("NUL byte in ZIP member name")
    text = name.replace("\\", "/")
    if text.startswith("/"):
        raise ValueError("absolute or UNC ZIP member path: %r" % name)
    if re.match(r"^[A-Za-z]:", text):
        raise ValueError("drive-letter ZIP member path: %r" % name)
    parts = []
    for raw in text.split("/"):
        if raw in ("", "."):
            continue
        if raw == "..":
            raise ValueError("path traversal in ZIP member: %r" % name)
        if raw.endswith(".") or raw.endswith(" "):
            raise ValueError("Windows-ambiguous ZIP member: %r" % name)
        if ":" in raw:
            raise ValueError("drive/ADS colon in ZIP member: %r" % name)
        if any(ord(ch) < 32 for ch in raw):
            raise ValueError("control character in ZIP member: %r" % name)
        if _is_reserved(raw):
            raise ValueError("Windows device name in ZIP member: %r" % name)
        if len(raw) > 255:
            raise ValueError("ZIP member component too long: %r" % name)
        parts.append(unicodedata.normalize("NFC", raw))
    if not parts:
        raise ValueError("empty ZIP member path: %r" % name)
    rel = "/".join(parts)
    if len(rel) > max_len:
        raise ValueError("ZIP member path too long: %r" % name)
    return rel


def _vet_archive(zip_path, limits, dest=None):
    """Inspect every ZIP member before any bytes are expanded."""
    zip_path = pathlib.Path(zip_path)
    try:
        archive_size = zip_path.stat().st_size
    except OSError as exc:
        raise RuntimeError("cannot stat archive %s: %s"
                           % (zip_path.name, exc.__class__.__name__))
    if archive_size > limits["max_archive_bytes"]:
        raise RuntimeError("archive exceeds the size budget (%d bytes)" % archive_size)

    vetted, keys, file_keys = [], {}, set()
    total = 0
    try:
        zf = zipfile.ZipFile(zip_path)
    except (OSError, zipfile.BadZipFile) as exc:
        raise RuntimeError("invalid ZIP archive: %s" % exc.__class__.__name__)
    with zf:
        infos = zf.infolist()
        if not infos:
            raise RuntimeError("archive is empty")
        if len(infos) > limits["max_entries"]:
            raise RuntimeError("archive has too many entries (%d)" % len(infos))
        for info in infos:
            if info.flag_bits & 0x1:
                raise RuntimeError("encrypted ZIP members are not supported")
            if info.compress_type not in _ALLOWED_METHODS:
                raise RuntimeError("unsupported ZIP compression method %r"
                                   % info.compress_type)
            try:
                rel = _clean_rel(info.filename)
            except ValueError as exc:
                raise RuntimeError(str(exc))
            is_dir = info.is_dir()
            mode = (info.external_attr >> 16) & 0xFFFF
            if info.create_system == 3 and mode:
                if not (stat.S_ISREG(mode) or stat.S_ISDIR(mode)):
                    raise RuntimeError("special file in archive: %r" % info.filename)
            if not is_dir:
                try:
                    file_size = int(info.file_size)
                    compressed = int(info.compress_size)
                except (TypeError, ValueError):
                    raise RuntimeError("invalid ZIP size fields")
                if file_size < 0 or compressed < 0:
                    raise RuntimeError("negative ZIP size fields")
                if file_size > limits["max_file_uncompressed"]:
                    raise RuntimeError("ZIP member too large: %r" % info.filename)
                if (file_size > (1 << 20) and compressed > 0
                        and (file_size / compressed) > limits["max_ratio"]):
                    raise RuntimeError("ZIP member compression ratio too high: %r"
                                       % info.filename)
                total += file_size
                if total > limits["max_total_uncompressed"]:
                    raise RuntimeError("archive expands beyond the size budget")
            key = rel.casefold()
            if key in keys:
                raise RuntimeError("duplicate/case-colliding ZIP member: %r"
                                   % info.filename)
            keys[key] = is_dir
            if not is_dir:
                file_keys.add(key)
            if dest is not None:
                target = pathlib.Path(dest) / pathlib.PurePosixPath(rel)
                if len(str(target)) > limits["max_path_length"]:
                    raise RuntimeError("ZIP member path exceeds the path budget: %r"
                                       % info.filename)
            vetted.append((info, rel, is_dir))

        # A file cannot also be a parent directory of another member.
        for _info, rel, is_dir in vetted:
            if is_dir:
                continue
            parent = rel.rsplit("/", 1)[0] if "/" in rel else ""
            while parent:
                if parent.casefold() in file_keys:
                    raise RuntimeError("ZIP member used as both file and directory: %r"
                                       % rel)
                parent = parent.rsplit("/", 1)[0] if "/" in parent else ""
    return vetted, total


def safe_extract(zip_path, dest, limits=None):
    """Vet and extract a ZIP into an empty destination directory.

    Returns ``{"path": Path, "files": int, "bytes": int}``.  The destination
    must not already contain files, so a half-written extraction can never be
    mistaken for a complete one.
    """
    dest = pathlib.Path(dest)
    if dest.is_symlink():
        raise RuntimeError("extraction destination is a symlink")
    if dest.exists() and not dest.is_dir():
        raise RuntimeError("extraction destination is not a directory")
    if dest.exists() and any(dest.iterdir()):
        raise RuntimeError("extraction destination is not empty")
    limits = _limits(limits)
    vetted, total = _vet_archive(zip_path, limits, dest=dest)
    dest.mkdir(parents=True, exist_ok=True)
    root = dest.resolve()
    written = 0
    files = 0
    with zipfile.ZipFile(zip_path) as zf:
        for info, rel, is_dir in vetted:
            target = dest.joinpath(*rel.split("/"))
            resolved = target.resolve(strict=False)
            try:
                resolved.relative_to(root)
            except ValueError:
                raise RuntimeError("ZIP member escapes the destination: %r" % rel)
            if is_dir:
                target.mkdir(parents=True, exist_ok=True)
                continue
            target.parent.mkdir(parents=True, exist_ok=True)
            try:
                with zf.open(info, "r") as src, open(target, "xb") as out:
                    while True:
                        chunk = src.read(1 << 20)
                        if not chunk:
                            break
                        written += len(chunk)
                        if written > limits["max_total_uncompressed"]:
                            raise RuntimeError("archive expands beyond the size budget")
                        out.write(chunk)
            except FileExistsError:
                raise RuntimeError("duplicate ZIP member on disk: %r" % rel)
            if target.stat().st_size != int(info.file_size):
                raise RuntimeError("extracted size mismatch for %r" % rel)
            files += 1
    if files == 0:
        raise RuntimeError("archive contains no files")
    return {"path": dest, "files": files, "bytes": written}


# --------------------------------------------------------------- filesystem
def _safe_filename(name, mid):
    text = str(name or "").replace("\\", "/").split("/")[-1]
    text = "".join(ch if (ord(ch) >= 32 and ch not in '<>:"/\\|?*') else "_"
                   for ch in text)
    text = text.strip().rstrip(". ")
    if not text or text in (".", "..") or _is_reserved(text):
        text = "mod-%s.zip" % mid
    if not text.lower().endswith(".zip"):
        text += ".zip"
    if len(text) > 120:
        text = text[:-4][:110] + ".zip"
    return text


def _display_name(name):
    text = str(name or "")
    text = "".join(ch if (ord(ch) >= 32 and ord(ch) != 127) else "?"
                   for ch in text)
    return text[:120]


def _replace(src, dst, attempts=6):
    src, dst = str(src), str(dst)
    last = None
    for attempt in range(attempts):
        try:
            os.replace(src, dst)
            return
        except PermissionError as exc:
            last = exc
            time.sleep(0.15 * (attempt + 1))
    raise last


def _trash_dir():
    path = _ensure_layout()["trash"]
    return path


def _check_map_cdn_url(url, final=False):
    p = urllib.parse.urlsplit(url)
    if (p.scheme != "https" or p.hostname not in ({"binary.modcdn.io"} if final else {"g-14229.modapi.io", "binary.modcdn.io"})
            or p.port not in (None, 443) or p.username or p.password):
        raise RuntimeError("missing-MD5 map requires the official HTTPS download host")


class _MapCdnRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        _check_map_cdn_url(newurl)
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def _download_origin_map(url, dest, expected_size, limits, log):
    """Verified TLS origin + size, not publisher hash verification.

    Only called for a fresh matching approved map file with blank MD5.
    Return local digests; caller must successfully vet/extract the ZIP before
    promoting it. A local hash is never substituted for a published MD5.
    """
    _check_map_cdn_url(url)
    if not isinstance(expected_size, int) or not 0 < expected_size <= limits["max_archive_bytes"]:
        raise RuntimeError("missing-MD5 map requires a bounded exact download size")
    dest = pathlib.Path(dest); dest.parent.mkdir(parents=True, exist_ok=True)
    part = dest.with_name(dest.name + ".part")
    md5, sha = hashlib.md5(), hashlib.sha256()
    got = 0
    log("Publisher MD5 missing; using official HTTPS, exact size and ZIP CRC checks")
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept-Encoding": "identity"})
    try:
        with urllib.request.build_opener(_MapCdnRedirect()).open(req, timeout=300) as resp, part.open("xb") as out:
            _check_map_cdn_url(resp.url, final=True)
            if resp.status != 200 or resp.headers.get("Content-Encoding", "identity").lower() != "identity":
                raise RuntimeError("unexpected map download response")
            if int(resp.headers.get("Content-Length", "0")) != expected_size:
                raise RuntimeError("map CDN length differs from metadata")
            while chunk := resp.read(1 << 20):
                got += len(chunk)
                if got > expected_size:
                    raise RuntimeError("map download exceeds metadata size")
                md5.update(chunk); sha.update(chunk); out.write(chunk)
        if got != expected_size:
            raise RuntimeError("map download is incomplete")
        _replace(part, dest)
        return md5.hexdigest(), sha.hexdigest()
    except urllib.error.HTTPError as exc:
        raise RuntimeError("map download failed with HTTP %s" % exc.code) from None
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        raise RuntimeError("map download failed (%s)" % type(exc).__name__) from None
    finally:
        part.unlink(missing_ok=True)


def _download_verified(url, dest, expected_md5, expected_size, limits, log):
    parsed = urllib.parse.urlsplit(url)
    if parsed.scheme not in ("http", "https") or not parsed.hostname:
        raise RuntimeError("download URL is not http(s)")
    dest = pathlib.Path(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    part = dest.with_name(dest.name + ".part")
    digest = hashlib.md5()
    got = 0
    log("downloading %s (%s bytes)" % (dest.name, expected_size or "?"))
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    try:
        with urllib.request.urlopen(req, timeout=300) as resp, open(part, "wb") as out:
            while True:
                chunk = resp.read(1 << 20)
                if not chunk:
                    break
                got += len(chunk)
                if got > limits["max_archive_bytes"]:
                    raise RuntimeError("download exceeds the size budget")
                if expected_size and got > expected_size:
                    raise RuntimeError("download is larger than the catalog size")
                digest.update(chunk)
                out.write(chunk)
    except urllib.error.HTTPError as exc:
        raise RuntimeError("download failed with HTTP %s" % exc.code)
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        reason = getattr(exc, "reason", exc)
        try:
            part.unlink()
        except OSError:
            pass
        raise RuntimeError("download failed (%s)" % type(reason).__name__)
    if expected_size and got != expected_size:
        try:
            part.unlink()
        except OSError:
            pass
        raise RuntimeError("download size mismatch: got %d, expected %d"
                           % (got, expected_size))
    actual = digest.hexdigest()
    if actual != expected_md5:
        try:
            part.unlink()
        except OSError:
            pass
        raise RuntimeError("download md5 mismatch: got %s, expected %s"
                           % (actual, expected_md5))
    _replace(part, dest)
    log("md5 OK %s" % actual)
    return dest


def _copy_verified(source, dest, expected_md5, limits, log):
    source, dest = pathlib.Path(source), pathlib.Path(dest)
    size = source.stat().st_size
    if size > limits["max_archive_bytes"]:
        raise RuntimeError("prior archive exceeds the size budget")
    dest.parent.mkdir(parents=True, exist_ok=True)
    digest = hashlib.md5()
    part = dest.with_name(dest.name + ".part")
    log("importing verified prior download %s" % _display_name(source.name))
    with open(source, "rb") as src, open(part, "wb") as out:
        while True:
            chunk = src.read(1 << 20)
            if not chunk:
                break
            digest.update(chunk)
            out.write(chunk)
    actual = digest.hexdigest()
    if actual != expected_md5:
        try:
            part.unlink()
        except OSError:
            pass
        raise RuntimeError("prior download md5 mismatch: got %s, expected %s"
                           % (actual, expected_md5))
    _replace(part, dest)
    log("md5 OK %s" % actual)
    return dest


def _find_prior_archive(mid, expected_md5, limits, log):
    candidates = []
    lay = _layout()
    archive_dir = lay["mods"] / str(mid) / "archive"
    if archive_dir.is_dir():
        candidates.extend(sorted(archive_dir.glob("*.zip")))
    legacy = hub_data() / "downloads" / str(mid)
    if legacy.is_dir():
        candidates.extend(sorted(legacy.glob("*.zip")))
    for path in candidates:
        try:
            if path.is_symlink() or not path.is_file():
                continue
            if path.stat().st_size > limits["max_archive_bytes"]:
                continue
            if _md5_file(path) == expected_md5:
                return path
        except OSError:
            continue
    if candidates:
        log("cached archives for mod %s do not match the catalog md5" % mid)
    return None


# ------------------------------------------------------- manifest / library
def _load_manifest(mid, verify_md5=False, require_archive=True):
    base = cache_root() / "mods" / str(mid)
    if base.is_symlink() or not base.is_dir():
        return None
    path = base / ".jibbers-acquired.json"
    if path.is_symlink() or not path.is_file():
        return None
    data = _read_json(path)
    if not isinstance(data, dict):
        return None
    if str(data.get("id")) != str(mid) or not str(data.get("id")).isdigit():
        return None
    src = base / "src"
    if src.is_symlink() or not src.is_dir():
        return None
    try:
        src.resolve().relative_to(base.resolve())
    except (OSError, ValueError):
        return None
    md5 = str(data.get("md5") or "").lower()
    if not re.fullmatch(r"[0-9a-f]{32}", md5):
        return None
    origin_only = data.get("integrity") == "https-size-zip-crc-local-sha256"
    if origin_only and (not re.fullmatch(r"[0-9a-f]{64}", str(data.get("sha256") or ""))
                        or data.get("publisher_md5") is not None):
        return None
    archive_rel = str(data.get("archive") or "")
    if archive_rel:
        try:
            clean = _clean_rel(archive_rel)
        except ValueError:
            return None
        archive = base.joinpath(*clean.split("/"))
        if archive.is_symlink():
            return None
        if not archive.is_file():
            if require_archive or verify_md5:
                return None
        else:
            try:
                expected = int(data.get("size") or 0)
            except (TypeError, ValueError):
                return None
            if expected and archive.stat().st_size != expected:
                if require_archive or verify_md5:
                    return None
            if verify_md5 and _md5_file(archive) != md5:
                return None
            if verify_md5 and origin_only:
                with archive.open("rb") as fh:
                    if hashlib.file_digest(fh, "sha256").hexdigest() != data["sha256"]:
                        return None
    elif require_archive or verify_md5:
        return None
    return data


def library(verify=False):
    """Return acquired mods as ``{"id", "name", "tags"}`` dictionaries.

    ``verify=True`` re-hashes each stored archive against its manifest.  The
    default is a fast existence/manifest check suitable for UI refreshes.
    """
    mods_dir = cache_root() / "mods"
    if not mods_dir.is_dir():
        return []
    out = []
    for entry in sorted(mods_dir.iterdir(), key=lambda p: p.name):
        if not entry.is_dir() or entry.is_symlink() or not entry.name.isdigit():
            continue
        data = _load_manifest(entry.name, verify_md5=verify,
                              require_archive=False)
        if not data:
            continue
        tags = data.get("tags")
        if not isinstance(tags, list):
            tags = []
        out.append({
            "id": int(data.get("id")),
            "name": str(data.get("name") or entry.name),
            "tags": [str(t) for t in tags],
        })
    out.sort(key=lambda item: (item["name"].casefold(), item["id"]))
    return out


# ------------------------------------------------------------------ acquire
def _norm_mid(mid):
    text = str(mid).strip()
    if not text.isdigit():
        raise ValueError("mod id must be numeric: %r" % mid)
    value = int(text)
    if value <= 0:
        raise ValueError("mod id must be positive: %r" % mid)
    return value


def _mid_lock(mid):
    with _LOCKS_GUARD:
        lock = _LOCKS.get(mid)
        if lock is None:
            lock = threading.RLock()
            _LOCKS[mid] = lock
        return lock


def _cached_entry(mid):
    # The aggregate cache is what catalog(None) writes; check it first so an
    # acquire after a full catalog refresh still works offline.
    items = _read_cached(None)
    if items:
        for mod in items:
            if str(mod.get("id")) == str(mid):
                return mod
    for tag in TAGS:
        items = _read_cached(tag)
        if not items:
            continue
        for mod in items:
            if str(mod.get("id")) == str(mid):
                return mod
    return None


def _entry_file(entry):
    file_meta = entry.get("file") or {}
    try:
        size = int(file_meta.get("size") or 0)
    except (TypeError, ValueError):
        size = 0
    return {
        "id": file_meta.get("id"),
        "name": str(file_meta.get("name") or ""),
        "size": size,
        "md5": str(file_meta.get("md5") or "").lower(),
        "version": file_meta.get("version"),
    }


def _write_manifest(path, data):
    _atomic_write_bytes(path, json.dumps(data, indent=2).encode("utf-8"))


def _promote(staging, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    trash = None
    if target.exists() or target.is_symlink():
        trash = _trash_dir() / ("%s-%s" % (target.name, uuid.uuid4().hex))
        _replace(target, trash)
    try:
        _replace(staging, target)
    except Exception:
        if trash is not None and not target.exists():
            try:
                _replace(trash, target)
            except OSError:
                pass
        raise
    if trash is not None:
        shutil.rmtree(trash, ignore_errors=True)


def acquire(mid, log=print):
    """Acquire mod ``mid`` and return the extracted ``src`` directory."""
    if log is None:
        log = lambda *_args, **_kwargs: None
    mid_int = _norm_mid(mid)
    mid_text = str(mid_int)
    limits = _limits()

    with _mid_lock(mid_text):
        existing = _load_manifest(mid_text, verify_md5=True, require_archive=True)
        if existing:
            log("already acquired %s (%s)" % (mid_text,
                                              _display_name(existing.get("name", ""))))
            return cache_root() / "mods" / mid_text / "src"

        entry = _cached_entry(mid_text)
        cached_file = _entry_file(entry) if entry is not None else {}
        md5 = str(cached_file.get("md5") or "").lower()

        # A verified prior archive needs no network at all.  This is what makes
        # old Hub downloads usable offline even when a key happens to be set.
        prior = None
        if re.fullmatch(r"[0-9a-f]{32}", md5):
            prior = _find_prior_archive(mid_text, md5, limits, log)

        live_file = None
        download_url = None
        if prior is None and has_key():
            try:
                live_file, download_url = _latest_file(mid_text)
            except Exception as exc:
                log("mod.io file lookup unavailable: %s" % _sanitize(exc))
                download_url = None
            if entry is None:
                try:
                    entry = _fetch_mod(mid_text)
                except Exception as exc:
                    log("mod.io metadata unavailable: %s" % _sanitize(exc))

        if entry is None:
            if not has_key():
                raise RuntimeError(
                    "Mod %s is not in the cached catalog and no API key is set; "
                    "cannot acquire it offline." % mid_text)
            raise RuntimeError("Could not resolve mod %s from mod.io." % mid_text)

        if live_file is not None:
            live_md5 = str(live_file.get("md5") or "").lower()
            if live_md5 != md5:
                # The catalog entry was stale; only the live hash counts.
                md5 = live_md5
                prior = None
                if re.fullmatch(r"[0-9a-f]{32}", md5):
                    prior = _find_prior_archive(mid_text, md5, limits, log)
        file_meta = live_file or _entry_file(entry)
        md5 = str(md5 or file_meta.get("md5") or "").lower()
        origin_only = bool(live_file and live_file.get("origin_only") and not md5 and download_url)
        if not origin_only and not re.fullmatch(r"[0-9a-f]{32}", md5):
            raise RuntimeError(
                "Mod %s has no md5 in the catalog/mod.io metadata; refusing an "
                "unverifiable archive." % mid_text)

        name = str(entry.get("name") or mid_text)
        tags = [str(t) for t in (entry.get("tags") or [])]
        try:
            expected_size = int(file_meta.get("size") or 0)
        except (TypeError, ValueError):
            expected_size = 0
        filename = _safe_filename(file_meta.get("name"), mid_text)

        prior = None if origin_only else _find_prior_archive(mid_text, md5, limits, log)
        if prior is None and not download_url:
            raise RuntimeError(
                "Mod %s is not cached locally and no download URL is available "
                "(offline)." % mid_text)

        lay = _ensure_layout()
        for old in lay["mods"].glob(".staging-%s-*" % mid_text):
            shutil.rmtree(old, ignore_errors=True)
        staging = lay["mods"] / (".staging-%s-%s" % (mid_text, uuid.uuid4().hex))
        try:
            archive = staging / "archive" / filename
            local_sha256 = None
            if origin_only:
                md5, local_sha256 = _download_origin_map(download_url, archive, expected_size, limits, log)
                source = "mod.io-download-no-publisher-md5"
            elif prior is not None:
                _copy_verified(prior, archive, md5, limits, log)
                source = ("prior-hub-download" if "downloads" in prior.parts
                          else "launcher-cache")
            else:
                _download_verified(download_url, archive, md5,
                                   expected_size, limits, log)
                source = "mod.io-download"

            result = safe_extract(archive, staging / "src", limits=limits)
            log("extracted %d files (%d bytes)" % (result["files"], result["bytes"]))
            manifest = {
                "schema": 1,
                "id": mid_int,
                "name": name,
                "tags": tags,
                "md5": md5,
                "size": archive.stat().st_size,
                "archive": "archive/" + filename,
                "file_name": filename,
                "version": str(file_meta.get("version") or ""),
                "acquired_at": int(time.time()),
                "source": source,
                "files": result["files"],
                "uncompressed": result["bytes"],
            }
            if origin_only:
                # Verify ZIP CRC via safe_extract above; label digest provenance.
                manifest.update(integrity="https-size-zip-crc-local-sha256",
                                publisher_md5=None, sha256=local_sha256,
                                file_id=file_meta["id"])
            _write_manifest(staging / ".jibbers-acquired.json", manifest)
            _promote(staging, lay["mods"] / mid_text)
            log("acquired %s (%s)" % (_display_name(name), mid_text))
            return lay["mods"] / mid_text / "src"
        except Exception:
            shutil.rmtree(staging, ignore_errors=True)
            raise

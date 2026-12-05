"""Bounded UI thumbnail cache. Art is local or retrieved from the existing public mod.io metadata, never from credentials."""
import io, json, os, urllib.request, urllib.parse
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
from PIL import Image, ImageOps
class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):return None
def prepare(rows, home):
    home=Path(home).resolve(); out=home/'work/ingame-menu/ui-thumbnails';out.mkdir(parents=True,exist_ok=True)
    def save(im,dest,size):
        if min(im.size)<1 or max(im.size)>8192:return
        im=ImageOps.exif_transpose(im).convert('RGB');im.thumbnail(size)
        import uuid
        tmp=dest.with_suffix('.'+uuid.uuid4().hex+'.tmp')
        try:im.save(tmp,'JPEG',quality=85);tmp.replace(dest)
        finally:tmp.unlink(missing_ok=True)
    try:
        steam=Path(os.environ.get('ProgramFiles(x86)',r'C:\Program Files (x86)'))/'Steam/appcache/librarycache/5430710'
        if not (out/'demo.jpg').exists():
            hero=next(steam.rglob('library_hero.jpg'),None)
            if hero:
                with Image.open(hero) as im:save(im,out/'demo.jpg',(1440,810))
    except (OSError,ValueError):pass
    meta={}
    for p in (home/'library/catalog').glob('*.json'):
        if p.name.endswith('.meta.json'):continue
        try:
            for item in json.loads(p.read_text(encoding='utf8')):
                if isinstance(item,dict):meta[int(item['id'])]=item.get('thumb','')
        except (OSError,ValueError,KeyError,TypeError):pass
    ids={int(x['id']) for x in rows if int(x.get('id',0))>0}
    def fetch(mid):
        dest=out/f'mod-{mid}.jpg'
        if dest.exists():return
        url=meta.get(mid,'');parsed=urllib.parse.urlparse(url)
        if parsed.scheme=='https' and parsed.hostname=='thumb.modcdn.io' and parsed.port in (None,443) and not parsed.username and not parsed.password:
            try:
                req=urllib.request.Request(url,headers={'User-Agent':'Jibbers Mod Studio'})
                with urllib.request.build_opener(NoRedirect()).open(req,timeout=2) as resp:
                    final=urllib.parse.urlparse(resp.geturl())
                    if final.scheme!='https' or final.hostname!='thumb.modcdn.io':raise ValueError('Unexpected thumbnail host')
                    blob=resp.read(1024*1024+1)
                if len(blob)<=1024*1024:
                    with Image.open(io.BytesIO(blob)) as im:save(im,dest,(640,360))
                if dest.exists():return
            except (OSError,ValueError):pass
        # A local skin texture is an honest fallback, not a rendered garment.
        for row in rows:
            if row.get('id')!=mid or not row.get('path'):continue
            try:
                p=Path(row['path']).resolve()
                if p.is_relative_to(home/'library') and p.is_file() and p.stat().st_size<=32*1024*1024:
                    with Image.open(p) as im:save(im,dest,(384,384))
                    if dest.exists():return
            except (OSError,ValueError):pass
    with ThreadPoolExecutor(max_workers=6) as pool:list(pool.map(fetch,sorted(ids)[:36]))
    return sum(1 for p in out.glob('*.jpg'))

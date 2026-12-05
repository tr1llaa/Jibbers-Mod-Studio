"""Offline library bridge. Never writes game assets until Jibbers has exited."""
import json,os,sys,time,traceback
from pathlib import Path
import launcher_profile as lp
import launcher_library as ll
import launcher_gear as lg

ROOT=lp.HOME/'work/ingame-menu'
CAT=ROOT/'catalog.json'
STATUS=ROOT/'switch-status.json'
STORE=ROOT/'store.json'
JOB=ROOT/'store-status.json'
RESUME=ROOT/'resume-menu.json'
def store_rows(items,downloaded):
    out={}
    for item in items:
        mid=map_id(item['id'])
        tags={str(t).casefold() for t in item.get('tags',[])}
        kind=next((t for t in ('Map','Skin','Model') if t.casefold() in tags),None)
        if kind is None and 'clothing' in tags:kind='Model'
        if kind is None:continue
        if mid not in out:
            out[mid]={'id':mid,'name':str(item.get('name') or mid),'kind':kind,
                      'downloaded':mid in downloaded,'tags':', '.join(item.get('tags',[]))}
    return sorted(out.values(),key=lambda x:(x['kind'],x['name'].casefold(),x['id']))
def store(refresh=False):
    import modio_default
    modio_default.load_default()
    ROOT.mkdir(parents=True,exist_ok=True)
    items=[]
    for kind in ('Map','Skin','Model','Clothing'):
        try:items.extend(ll.catalog(kind,refresh=refresh))
        except RuntimeError:
            if kind!='Clothing':raise
    rows=store_rows(items,{x['id'] for x in ll.library()})
    lp.atomic(STORE,{'entries':rows})
    return rows
def store_job(action,mid=None):
    import modio_default
    modio_default.load_default()
    ROOT.mkdir(parents=True,exist_ok=True)
    lp.atomic(JOB,{'status':'working','message':'Fetching mod.io catalog...' if action=='browse' else 'Downloading and verifying archive...'})
    try:
        if action=='browse':
            if not modio_default.load_default():raise RuntimeError('Set your mod.io API key once in launcher Settings, then refresh.')
            rows=store(refresh=True);message=f'{len(rows)} mods available.'
        elif action=='configure-key':
            if not modio_default.load_default():raise RuntimeError('Set your mod.io API key once in launcher Settings, then refresh.')
            rows=store(refresh=True);message=f'Using shared launcher API key. {len(rows)} mods available.'
        else:
            mid=map_id(mid)
            ll.acquire(mid,log=lambda s:lp.atomic(JOB,{'status':'working','message':ll._sanitize(s)}))
            notes=''
            try:
                count=acquire_model_dependencies(mid)
                if count:notes=f' {count} matching model dependencies downloaded.'
            except Exception as ex:notes=' Model dependency check: '+ll._sanitize(ex)
            export()
            try:store()
            except Exception:pass
            message='Download complete. Open Skins to view variants and compatibility, or Maps for mountains.'+notes
        lp.atomic(JOB,{'status':'complete','message':message})
    except Exception as exc:
        lp.atomic(JOB,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'In-game bridge')})
        return False
    return True
def acquire_model_dependencies(mid):
    """Resolve only explicit, verified dependencies; support skins in mixed model packs."""
    items=ll.library()
    item=next((x for x in items if int(x['id'])==int(mid)),None)
    if not item:return 0
    tags={str(t).casefold() for t in item['tags']}
    if 'map' in tags or not tags&{'skin','model','clothing'}:return 0
    src=ll.cache_root()/'mods'/str(mid)/'src'
    parents={str(e.model_uuid).lower() for e in lg.classify(src,lambda _:None,registry={})[0] if e.parent_is_model and e.model_uuid}
    if not parents:return 0
    def ids(root):
        return {str(cfg.get('id')).lower() for _,cfg in lg._load_configs(root,lambda _:None)
                if lg._is_uuid(cfg.get('id')) and 'slot' in cfg and 'parent' not in cfg}
    known=set()
    downloaded=set()
    for row in items:
        if 'map' in {str(t).casefold() for t in row['tags']}:continue
        candidate=int(row['id']);downloaded.add(candidate)
        known.update(ids(ll.cache_root()/'mods'/str(candidate)/'src'))
    missing=parents-known
    if not missing:return 0
    # Larger explicit dependency sets are common with multi-piece packs.
    # Bound total download size and candidate count; never guess by display name.
    dep=ll._api_get('%s/mods/%s/dependencies'%(ll._GAME_PATH,mid),_limit=32)
    count=0;budget=64*1024*1024;seen=set()
    for row in dep.get('data',[])[:32]:
        try:candidate=map_id(row.get('mod_id'))
        except (TypeError,ValueError):continue
        if candidate==mid or candidate in seen or candidate in downloaded:continue
        seen.add(candidate)
        meta=ll._fetch_mod(candidate);tags={str(t).casefold() for t in meta['tags']}
        size=int((meta.get('file') or {}).get('size') or 0)
        if not {'model','clothing','skin'}&tags or 'map' in tags or not 0<size<=budget:continue
        lp.atomic(JOB,{'status':'working','message':'Downloading required model: '+meta['name']})
        root=ll.acquire(candidate,log=lambda _:None);budget-=size
        matched=ids(root)&missing
        if matched:count+=1;missing-=matched
        if not missing:return count
    if missing:raise RuntimeError('Required parent model not available: '+', '.join(sorted(missing))[:512]+'. Install the exact model from the mod.io dependencies and retry.')
    return count

def map_id(value):
    x=str(value)
    if not x.isascii() or not x.isdecimal() or int(x)<=0:raise ValueError('Invalid map ID')
    return int(x)
def local_maps(items):
    return [{'id':map_id(x['id']),'name':x['name'],'kind':'map','slot':'map','path':''} for x in items if 'map' in {str(y).casefold() for y in x['tags']}]
def safe_png(p,root):
    return p.is_file() and not p.is_symlink() and p.suffix.lower()=='.png' and p.resolve().is_relative_to(root.resolve()) and p.stat().st_size<=32*1024*1024
def _slot_hint(tags):
    found={lg._ALIASES.get(str(t).strip().lower()) for t in tags}
    found.discard(None)
    return next(iter(found)) if len(found)==1 else 'other'
def _material_value(value,default):
    import math
    try:
        value=float(value)
        return min(1,max(0,value)) if math.isfinite(value) else default
    except (ValueError,TypeError):return default
def gear_rows(roots,preview_root=None):
    """Inventory every verified package; distinguish unsupported geometry from usable art."""
    registry={};prepared={};cloth_prepared={};prepare_errors={}
    for mid,root,tags,title in roots:
        for p,c in lg._load_configs(root,lambda _:None):
            if c.get('id') and 'slot' in c and 'parent' not in c:
                key=str(c['id']).lower()
                registry.setdefault(key,c)
                if preview_root is not None and mid>0 and key not in prepared and key not in cloth_prepared:
                    try:
                        from rigid_gear import prepare_rigid,MAX_CACHE
                        if not p.resolve().is_relative_to(root.resolve()):raise ValueError('Model configuration outside package')
                        if (p.parent/'piece.json').is_file():
                            cloth_slot=lg._ALIASES.get(str(c.get('slot') or '').strip().lower()) or ('accessory' if not c.get('slot') else '')
                            if cloth_slot not in ('top','pants','accessory'):raise ValueError('Native cloth model for this slot is not implemented')
                            from native_cloth import validate_piece
                            import hashlib
                            piece=validate_piece(p.parent/'piece.json',cloth_slot)
                            if cloth_slot=='accessory':
                                if not (preview_root.parent.parent/'enable-additive-cloth-diagnostics').is_file():raise ValueError('Simulated accessory temporarily disabled: native cloth interference')
                                if c.get('attach-point')!='head' or not piece.get('pins') or any(pin.get('pin-to')!='neck' for pin in piece['pins'].values()):raise ValueError('Only verified neck-pinned additive cloth is supported')
                            blob=json.dumps(piece,separators=(',',':'),ensure_ascii=True,allow_nan=False).encode()
                            # Keep the legacy top restart path capacity; live pants use the native serializer.
                            if len(blob)>(175289 if cloth_slot=='top' else 1024*1024):raise ValueError('Garment exceeds current definition budget')
                            if c.get('blocked-slots-count',0):raise ValueError('Model requires native blocked-slot support')
                            if (c.get('cloth-collider') or {}).get('enabled'):raise ValueError('Model requires native cloth collider support')
                            cache=preview_root.parent/'cloth-models';cache.mkdir(parents=True,exist_ok=True)
                            target=cache/(hashlib.sha256(blob).hexdigest()+'.json')
                            if not target.exists() or target.read_bytes()!=blob:
                                tmp=target.with_suffix('.tmp');tmp.write_bytes(blob);tmp.replace(target)
                            cloth_prepared[key]=str(target.resolve())
                            continue
                        mesh=prepare_rigid(p)
                        if mesh['cloth_collider']:raise ValueError('Model requires native cloth collider support')
                        if c.get('blocked-slots-count',0):raise ValueError('Model requires native blocked-slot support')
                        import hashlib
                        blob=json.dumps(mesh,separators=(',',':'),allow_nan=False).encode()
                        if len(blob)>MAX_CACHE:raise ValueError("Prepared geometry exceeds 32 MiB cache budget")
                        preview_root.mkdir(parents=True,exist_ok=True)
                        target=preview_root/(mesh['id']+'-'+hashlib.sha256(blob).hexdigest()+'.json')
                        if not target.exists() or hashlib.sha256(target.read_bytes()).hexdigest()!=hashlib.sha256(blob).hexdigest():
                            tmp=target.with_suffix('.tmp')
                            tmp.write_bytes(blob);tmp.replace(target)
                        prepared[key]=(str(target.resolve()),mesh['slot'])
                    except (OSError,ValueError,TypeError,KeyError,OverflowError) as exc:prepare_errors[key]=ll._sanitize(exc)[:300]
    rows=[];seen=set()
    for mid,root,tags,title in roots:
        entries,model=lg.classify(root,lambda _:None,registry=registry)
        for e in entries:
            slot=e.slot or _slot_hint(tags)
            ident=(mid,str(e.path.resolve()))
            if ident in seen:continue
            seen.add(ident)
            ok=bool(e.png and safe_png(e.png,root))
            if ok:
                from PIL import Image
                try:
                    with Image.open(e.png) as im:
                        if im.format!='PNG' or min(im.size)<1 or max(im.size)>4096:raise ValueError('Image dimensions')
                        im.verify()
                except (OSError,ValueError,Image.DecompressionBombError):ok=False
            known_top=e.model_uuid==lg.JACKET_HOODDOWN_UUID
            known_goggles=e.model_uuid==lg.RIMLESS_GOGGLES_UUID
            compatibility='live' if ok and (slot in ('board','helmet','mittens','skis','bindings','poles','pants') or slot=='top' and known_top or slot=='goggles' and (known_goggles or not e.parent_is_model) or slot=='boots' and not e.parent_is_model) and (not e.parent_is_model or e.slot is not None) else 'unsupported'
            if e.parent_is_model and str(e.model_uuid).lower() not in registry:reason='Parent model not available; download the required model ('+str(e.model_uuid)+').'
            elif not ok:reason='Invalid or oversized base PNG (maximum 4096 pixels).' if e.png else 'Missing base PNG; skin variant has no usable albedo.'
            elif compatibility=='unsupported':reason='No verified texture or mesh binding for this model.'
            elif e.parent_is_model and not (known_top or known_goggles):reason='Texture only; custom mesh is not imported.'
            else:reason='Live texture replacement; requires the matching equipped piece.'
            import re
            color_only=not e.png and isinstance(e.cfg.get('color'),str) and bool(re.fullmatch(r'#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?',e.cfg['color']))
            if not e.parent_is_model and ((slot=='top' and e.parent.casefold()=='tshirt') or (slot=='pants' and e.parent.casefold()=='pants')) and (ok or color_only):
                compatibility='cloth-skin';reason='Native garment material; preserves cloth simulation.'
            if slot=='top' and e.parent.casefold()=='longsleeve':
                compatibility='unsupported';reason='Requires LongSleeve cloth geometry; stock demo only includes TShirt.'
            preview=prepared.get(e.model_uuid or '')
            if preview and (ok or not e.png):
                slot=preview[1];compatibility='rigid';reason='Experimental local model preview with exact parent geometry.'
            elif not preview and e.parent_is_model and e.slot and str(e.model_uuid).lower() in registry:
                compatibility='unsupported';reason=prepare_errors.get(str(e.model_uuid).lower(),'Requires matching supported model geometry.')
            if compatibility=='unsupported' and e.model_uuid in prepare_errors and (ok or not e.png):
                reason=prepare_errors[e.model_uuid]
            cloth=cloth_prepared.get(e.model_uuid or '')
            if cloth and slot in ('top','pants','accessory') and (ok or not e.png):
                compatibility='cloth-accessory' if slot=='accessory' else 'cloth-model';reason='Native additive cloth accessory (development).' if slot=='accessory' else 'Native cloth model with matching skin.'
            rows.append({'id':mid,'name':e.name,'kind':'skin','slot':slot,'path':str(e.png.resolve()) if ok else '',
                         'geometry':preview[0] if compatibility=='rigid' else cloth if compatibility in ('cloth-model','cloth-accessory') else '', 'color':str(e.cfg.get('color') or '#FFFFFF'),'roughness':_material_value(e.cfg.get('roughness'),1),'metallic':_material_value(e.cfg.get('metallic'),0),
                         'compatibility':compatibility,'reason':reason,'parent':e.parent,'package':title})
        for p,c in lg._load_configs(root,lambda _:None):
            if not c.get('id') or 'slot' not in c or 'parent' in c:continue
            slot=lg._ALIASES.get(str(c.get('slot') or '').strip().lower()) or (_slot_hint(tags) if c.get('slot') else 'accessory')
            preview=prepared.get(str(c['id']).lower());cloth=cloth_prepared.get(str(c['id']).lower())
            rows.append({'id':mid,'name':str(c.get('name') or title),'kind':'model','slot':preview[1] if preview else slot,'path':'',
                         'geometry':preview[0] if preview else cloth or '', 'color':'#FFFFFF',
                         'compatibility':'rigid' if preview else ('cloth-accessory' if slot=='accessory' else 'cloth-model') if cloth else 'unsupported','reason':'Experimental local model preview; choose a matching skin for color and texture.' if preview else ('Native additive cloth accessory (development).' if slot=='accessory' else 'Native cloth geometry.') if cloth else prepare_errors.get(str(c['id']).lower(),'Custom model geometry is not supported for this piece.'),
                         'parent':str(c['id']),'package':title})
        if not entries and not any(x['id']==mid and x['package']==title for x in rows):
            rows.append({'id':mid,'name':title,'kind':'model' if model or any(str(t).lower()=='model' for t in tags) else 'skin','slot':_slot_hint(tags),'path':'','compatibility':'unsupported','reason':'No recognizable model or skin configuration found.','parent':'','package':title})
    import hashlib
    for row in rows:
        if row.get('compatibility') in ('cloth-model','cloth-skin','cloth-accessory'):
            identity=[row['id'],row['kind'],row['name'],row['parent']]
            for key in ('geometry','path'):
                path=row.get(key) or ''
                identity.append(hashlib.sha256(Path(path).read_bytes()).hexdigest() if path else '')
            row['choice']=hashlib.sha256(json.dumps(identity,ensure_ascii=True,separators=(',',':')).encode()).hexdigest()
    return rows
def export():
    ROOT.mkdir(parents=True,exist_ok=True)
    items=ll.library()
    rows=local_maps(items)
    roots=[(x['id'],ll.cache_root()/'mods'/str(x['id'])/'src',x['tags'],x['name']) for x in items if 'map' not in {str(t).casefold() for t in x['tags']}]
    legacy=Path(__file__).parent/'hub-data/downloads'
    if legacy.is_dir(): roots.extend((int(x.name),x,[],x.name) for x in legacy.iterdir() if x.is_dir() and x.name.isdigit() and not any(r[0]==int(x.name) for r in roots))
    gear=Path(__file__).parent.parent/'gear-mods'
    roots.extend((0,x,[],x.name) for x in (gear.iterdir() if gear.is_dir() else []) if x.is_dir() and (x/'Skins').is_dir())
    rows.extend(gear_rows(roots,ROOT/'rigid-models'))
    rows.sort(key=lambda x:(x['kind'],x['slot'],x['name'].casefold(),x['id']))
    lp.atomic(CAT,{'entries':rows,'loadout':lp.read(lp.STATE)})
    try:
        import ui_thumbnails
        ui_thumbnails.prepare(rows,lp.HOME)
    except Exception:
        pass # Artwork is optional; never prevent launch or activation.
    return rows
def switch(mid):
    mid=map_id(mid);ROOT.mkdir(parents=True,exist_ok=True)
    item=next((x for x in ll.library() if int(x['id'])==mid and 'map' in {str(t).casefold() for t in x['tags']}),None)
    if not item:raise ValueError('Map is not in the verified local library')
    lp.atomic(STATUS,{'status':'waiting for private game to close','map':item['name']})
    for i in range(120):
        if not lp.game_running():break
        time.sleep(1)
    else:raise RuntimeError('Game did not close; nothing was installed')
    lp.require_closed()
    src=ll.cache_root()/'mods'/str(mid)/'src'
    lp.atomic(STATUS,{'status':'activating','map':item['name']})
    try:
        result=lp.activate(item,src,log=print)
        export()
        lp.atomic(STATUS,{'status':'complete','map':item['name'],'message':result})
    except Exception as exc:
        lp.atomic(STATUS,{'status':'failed','map':item['name'],'message':__import__('diagnostics').bridge_error(exc,'Switch map')})
        print(traceback.format_exc(),flush=True)
    finally:
        if not lp.PENDING.exists():
            lp.atomic(RESUME,{'open':True,'time':time.time()})
            lp.launch()
def browse_sessions():
    import session_browser as sb
    try:
        rows=sb.sessions()
        lp.atomic(ROOT/'sessions.json',{'rooms':rows,'status':'complete','message':f'{len(rows)} active sessions'})
    except Exception as exc:
        lp.atomic(ROOT/'sessions.json',{'rooms':[],'status':'failed','message':__import__('diagnostics').bridge_error(exc,'In-game bridge')})
def join_session(mid,digest):
    import session_browser as sb
    status=ROOT/'session-join.json'
    try:
        lp.atomic(status,{'status':'working','message':'Checking session and map version...'})
        row=next((r for r in sb.sessions() if r['map_id']==mid and r['map']==digest),None)
        if not row:raise RuntimeError('Session no longer exists. Refresh and try again.')
        if row['players']>=row['capacity']:raise RuntimeError('Session is full.')
        modio_default_import=__import__('modio_default');modio_default_import.load_default()
        prepared=sb.prepare_map(mid,digest,lambda m:lp.atomic(status,{'status':'working','message':ll._sanitize(m)}))
        lp.atomic(status,{'status':'ready','message':'Map verified. Restarting into session...'})
        for _ in range(120):
            if not lp.game_running():break
            time.sleep(1)
        else:raise RuntimeError('Game did not close; map was not changed.')
        sb.activate_prepared(prepared)
        sb.ROOT.mkdir(parents=True,exist_ok=True);lp.atomic(sb.AUTO,dict(sb.validate(row),expires=time.time()+900))
        lp.atomic(status,{'status':'complete','message':'Session map installed.'})
        try:lp.launch()
        except BaseException:sb.AUTO.unlink(missing_ok=True);raise
    except Exception as exc:
        lp.atomic(status,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'In-game bridge')})
def gear_restart(action,mid,slot='',digest='',variant=''):
    import session_browser as sb
    status=ROOT/'session-join.json'
    try:
        lp.atomic(status,{'status':'working','message':'Checking gear package...'})
        mid=map_id(mid)
        item=next((x for x in ll.library() if int(x['id'])==mid),None)
        if not item or not any(t.casefold() in ('skin','model','clothing') for t in item['tags']) or any(t.casefold()=='map' for t in item['tags']):
            raise RuntimeError('Selected item is not verified gear.')
        if action=='cloth-reset':
            if digest or slot!='top':raise RuntimeError('Native garment changes are singleplayer only.')
            rec=lp.read(lp.STATE).get('top',{})
            if str(rec.get('id'))!=str(mid) or not rec.get('cloth_parent'):raise RuntimeError('No installed native top to reset.')
            cloth_entry={'id':mid,'slot':'top','name':'Stock T-shirt','kind':'stock','parent':'TShirt','choice':'','compatibility':'cloth-skin','geometry':''}
        elif action=='cloth-equip':
            if digest:raise RuntimeError('Native garment changes are singleplayer-only until multiplayer model sync is validated.')
            matches=[e for e in export() if e.get('id')==mid and e.get('slot')=='top' and e.get('choice')==variant and e.get('compatibility') in ('cloth-model','cloth-skin')]
            if len(matches)!=1:raise RuntimeError('Selected native garment is missing or ambiguous.')
            cloth_entry=matches[0]
        elif action=='install':
            src=ll.acquire(mid)
            if any(src.rglob('*.jbrmap')):raise RuntimeError('Map files cannot be installed as gear.')
            if variant:
                import hashlib,re
                if not re.fullmatch('[a-f0-9]{64}',variant) or slot not in lg._SLOTS:raise ValueError('Invalid selected variant')
                choices=[]
                for entry in lg.classify(src,lambda _:None)[0]:
                    if entry.slot!=slot or not entry.png or not safe_png(entry.png,src):continue
                    if hashlib.sha256(entry.png.read_bytes()).hexdigest()==variant:choices.append(entry)
                if len(choices)!=1:raise RuntimeError('Selected skin variant is missing or ambiguous.')
                chosen=choices[0];src=chosen.path.parent;item={**item,'name':chosen.name}
        elif action in ('deactivate','reactivate'):
            lp._toggle_slot(slot)
            lp._toggle_record(lp.read(lp.STATE),slot,mid)
        else:raise ValueError('Invalid gear action')
        lp.atomic(status,{'status':'ready','message':'Gear verified. Restarting game...'})
        for _ in range(120):
            if not lp.game_running():break
            time.sleep(1)
        else:raise RuntimeError('Game did not close; nothing was changed.')
        try:
            if action in ('cloth-equip','cloth-reset'):
                from native_cloth import equip_top
                result=equip_top(cloth_entry)
            elif action=='install':result=lp.activate(item,src)
            else:result=(lp.deactivate if action=='deactivate' else lp.reactivate)(slot,mid)
            lp.atomic(status,{'status':'complete','message':result})
        except Exception as exc:
            lp.atomic(status,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'In-game bridge')})
        if not lp.PENDING.exists():
            if digest:
                current=lp.read(lp.STATE)['map'];room=sb.validate(dict(map_id=str(current['id']),map=digest,map_name=current['name']))
                sb.ROOT.mkdir(parents=True,exist_ok=True);lp.atomic(sb.AUTO,dict(room,expires=time.time()+900))
            lp.atomic(RESUME,{'open':True,'time':time.time(),'tab':0})
            try:lp.launch()
            except BaseException:sb.AUTO.unlink(missing_ok=True);raise
    except Exception as exc:
        lp.atomic(status,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'In-game bridge')})
def resolve_peer_skin(slot,mid,digest):
    import hashlib,re,shutil
    from PIL import Image
    import modio_default
    slots={'board','helmet','mittens','skis','bindings','poles','pants','top','goggles','boots'}
    if slot not in slots or not re.fullmatch(r'[1-9][0-9]{0,9}',mid) or not re.fullmatch('[a-f0-9]{64}',digest):raise ValueError('Invalid peer appearance')
    mid=int(mid)
    cache=lp.HOME/'work/multiplayer/appearance';cache.mkdir(parents=True,exist_ok=True)
    dest=cache/f'{slot}-{mid}-{digest}.png'
    def sha(p):
        with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
    if dest.is_file() and not dest.is_symlink() and dest.stat().st_size<=32*1024*1024 and sha(dest)==digest:return
    # Remote packets identify approved skin packages, never paths, URLs or executable content.
    item=next((x for x in ll.library() if int(x['id'])==mid),None)
    if item is None:
        if not modio_default.load_default():raise RuntimeError('Set your mod.io API key in launcher Settings to resolve remote skins.')
        item=ll._fetch_mod(mid)
        file=item.get('file') or {}
        if not 0<int(file.get('size') or 0)<=32*1024*1024:raise RuntimeError('Peer skin exceeds download limit.')
    tags={str(t).casefold() for t in item['tags']}
    if 'map' in tags or not ('skin' in tags or 'model' in tags or slot=='top' and 'clothing' in tags and 'top' in tags):raise RuntimeError('Unsupported peer appearance package.')
    src=ll.acquire(mid,log=lambda _:None)
    for e in lg.classify(src,lambda _:None)[0]:
        if e.slot!=slot or not e.png or not safe_png(e.png,src):continue
        if slot=='top' and e.model_uuid!=lg.JACKET_HOODDOWN_UUID:continue
        if slot=='goggles' and e.parent_is_model and e.model_uuid!=lg.RIMLESS_GOGGLES_UUID:continue
        if slot=='boots' and e.parent_is_model:continue
        if sha(e.png)!=digest:continue
        with Image.open(e.png) as im:
            if im.format!='PNG' or max(im.size)>4096 or min(im.size)<1:raise RuntimeError('Unsupported skin image.')
            im.verify()
        tmp=dest.with_suffix('.tmp')
        try:
            shutil.copyfile(e.png,tmp)
            if sha(tmp)!=digest:raise RuntimeError('Peer texture changed.')
            tmp.replace(dest)
        finally:tmp.unlink(missing_ok=True)
        return
    raise RuntimeError('Exact peer skin version is unavailable.')
def resolve_stock_skin(name):
    import UnityPy
    allowed={'Board_Base_Red','Board_Base_Cat','Board_Base_Wave','Board_Base_Striped','Board_Base_Striped_Black','Board_Base_RisingSun','Board_Base_Striped_Red','Board_Base_Trees','Helmet_Base_Black','Mittens_Base_Black','Skis_Base_Red','Bindings_Base_Black','Poles_Base_Brown','Black_BaseColor','Ouites_BaseColor','Oakley_Bark_Top_Base','RimlessGoggles_Base','Goggles_Base_Blue','blackouts_BaseColor'}
    if name not in allowed:raise ValueError('Unrecognized stock texture')
    base=lp.PROFILE/'baseline';cache=lp.HOME/'work/multiplayer/appearance';cache.mkdir(parents=True,exist_ok=True)
    dest=cache/f'stock-{name}.png'
    if dest.is_file():return
    env=UnityPy.load(str(base/'resources.assets'))
    for obj in env.objects:
        if obj.type.name!='Texture2D':continue
        tex=obj.read()
        if tex.m_Name!=name:continue
        im=tex.image
        if min(im.size)<1 or max(im.size)>4096:raise RuntimeError('Unsupported stock texture size')
        tmp=dest.with_suffix('.tmp')
        try:im.save(tmp,format='PNG');tmp.replace(dest)
        finally:tmp.unlink(missing_ok=True)
        return
    raise RuntimeError('Stock texture unavailable')
def resolve_peer_garment(slot,mid,parent,digest):
    """Prepare exact model definition in an independent cache; never equip it."""
    import hashlib,re,uuid,modio_default
    from native_cloth import validate_piece
    if slot not in ('top','pants') or not re.fullmatch('[1-9][0-9]{0,9}',mid) or not re.fullmatch('[a-f0-9]{64}',digest) or str(uuid.UUID(parent))!=parent:raise ValueError('Invalid garment identity')
    mid=int(mid)
    cache=lp.HOME/'work/multiplayer/garments';cache.mkdir(parents=True,exist_ok=True)
    dest=cache/f'{slot}-{parent}-{digest}.json'
    def prepare_topology(blob):
        from garment_topology import topology
        target=dest.with_suffix('.topology.json')
        result=topology(json.loads(blob))
        result['source_sha256']=digest
        encoded=json.dumps(result,separators=(',',':'),ensure_ascii=True,allow_nan=False).encode()
        if len(encoded)>2*1024*1024:raise ValueError('Topology cache exceeds limit')
        tmp=target.with_suffix('.tmp')
        try:tmp.write_bytes(encoded);tmp.replace(target)
        finally:tmp.unlink(missing_ok=True)
    if dest.is_file() and not dest.is_symlink() and dest.stat().st_size<=1024*1024 and hashlib.sha256(dest.read_bytes()).hexdigest()==digest:
        prepare_topology(dest.read_bytes())
        return dest
    item=next((x for x in ll.library() if x['id']==mid),None)
    if item is None:
        if not modio_default.load_default():raise RuntimeError('Set your mod.io API key in launcher Settings to resolve remote garments.')
        item=ll._fetch_mod(mid)
        size=int((item.get('file') or {}).get('size') or 0)
        if not 0<size<=32*1024*1024:raise RuntimeError('Garment download exceeds limit.')
    tags={str(t).lower() for t in item['tags']}
    if 'map' in tags or not tags&{'clothing','model'}:raise ValueError('Not a garment model package')
    src=ll.acquire(mid,log=lambda _:None)
    for path,c in lg._load_configs(src,lambda _:None):
        if not path.resolve().is_relative_to(src.resolve()) or str(c.get('id','')).lower()!=parent or 'parent' in c or c.get('slot')!=slot:continue
        piece=path.parent/'piece.json'
        if not piece.resolve().is_relative_to(src.resolve()):continue
        data=validate_piece(piece,slot)
        blob=json.dumps(data,separators=(',',':'),ensure_ascii=True,allow_nan=False).encode()
        if hashlib.sha256(blob).hexdigest()!=digest:continue
        prepare_topology(blob)
        tmp=dest.with_suffix('.tmp')
        try:tmp.write_bytes(blob);tmp.replace(dest)
        finally:tmp.unlink(missing_ok=True)
        return dest
    raise RuntimeError('Exact garment version unavailable')
def resolve_peer_rigid(slot,mid,parent,digest,skinmid,skinsha):
    """Resolve exact authored model + optional texture; never install into the rider."""
    import hashlib,re,uuid,modio_default
    from rigid_gear import prepare_rigid,MAX_CACHE
    from PIL import Image
    if slot not in ('helmet','goggles','accessory') or not re.fullmatch('[1-9][0-9]{0,9}',mid) or str(uuid.UUID(parent))!=parent or not re.fullmatch('[a-f0-9]{64}',digest):raise ValueError('Invalid rigid model identity')
    if not re.fullmatch('[1-9][0-9]{0,9}',skinmid) or not re.fullmatch('[a-f0-9]{64}',skinsha):raise ValueError('Invalid rigid skin identity')
    cache=lp.HOME/'work/multiplayer/rigid';cache.mkdir(parents=True,exist_ok=True)
    model=cache/f'{parent}-{digest}.json'
    texture=cache/f'{parent}-{skinmid}-{skinsha}.png'
    def valid(p,sha,limit):
        return p.is_file() and not p.is_symlink() and 0<p.stat().st_size<=limit and hashlib.sha256(p.read_bytes()).hexdigest()==sha
    def acquire(mid,allowed):
        mid=int(mid)
        item=next((x for x in ll.library() if int(x['id'])==mid),None)
        if item is None:
            if not modio_default.load_default():raise RuntimeError('Set your mod.io API key in launcher Settings to resolve remote headgear')
            item=ll._fetch_mod(mid)
            if not 0<int((item.get('file') or {}).get('size') or 0)<=32*1024*1024:raise RuntimeError('Remote package exceeds limit')
        tags={str(t).lower() for t in item['tags']}
        if 'map' in tags or not tags&allowed:raise ValueError('Unexpected remote package type')
        return ll.acquire(mid,log=lambda _:None)
    def write(p,blob):
        tmp=p.with_suffix('.tmp')
        try:tmp.write_bytes(blob);tmp.replace(p)
        finally:tmp.unlink(missing_ok=True)
    if not valid(model,digest,MAX_CACHE):
        root=acquire(mid,{'model','clothing','skin'})
        for p,c in lg._load_configs(root,lambda _:None):
            if str(c.get('id','')).lower()!=parent or 'parent' in c or not p.resolve().is_relative_to(root.resolve()):continue
            mesh=prepare_rigid(p)
            if mesh['slot']!=slot or mesh['cloth_collider'] or c.get('blocked-slots-count',0):continue
            blob=json.dumps(mesh,separators=(',',':'),allow_nan=False).encode()
            if len(blob)<=MAX_CACHE and hashlib.sha256(blob).hexdigest()==digest:write(model,blob);break
        else:raise RuntimeError('Exact remote model version unavailable')
    if skinsha!='0'*64 and not valid(texture,skinsha,32*1024*1024):
        root=acquire(skinmid,{'skin','model','clothing'})
        for p,c in lg._load_configs(root,lambda _:None):
            if str(c.get('parent','')).lower()!=parent or not p.resolve().is_relative_to(root.resolve()):continue
            png=lg._find_base_png(p.parent)
            if not png or not safe_png(png,root) or not valid(png,skinsha,32*1024*1024):continue
            with Image.open(png) as im:
                if im.format!='PNG' or min(im.size)<1 or max(im.size)>4096:raise ValueError('Unsupported texture')
                im.verify()
            blob=png.read_bytes()
            if hashlib.sha256(blob).hexdigest()!=skinsha:raise ValueError('Texture changed')
            write(texture,blob);break
        else:raise RuntimeError('Exact remote texture unavailable')
    return model
def moveset_job(action,mid=None):
    import moveset_library as ml, modio_default
    path=ROOT/'movesets.json';ROOT.mkdir(parents=True,exist_ok=True)
    try:
        if not modio_default.load_default():raise RuntimeError('Set your mod.io API key in launcher Settings.')
        lp.atomic(JOB,{'status':'working','message':'Checking MoveSet library...'})
        if action=='moveset-browse':
            rows=[]
            for item in ml.browse():
                info=[]
                src=ll.cache_root()/'mods'/str(item['id'])/'src'
                if ll._load_manifest(item['id'],verify_md5=True,require_archive=True):
                    try:info=ml.inspect(src)
                    except (ValueError,OSError,KeyError):pass
                rows.append({'id':item['id'],'name':item['name'],'sets':info})
        else:
            mid=map_id(mid);rows=json.loads(path.read_text(encoding='utf8'))['entries'];row=next(x for x in rows if x['id']==mid);row['sets']=ml.acquire(mid)
        lp.atomic(path,{'entries':rows});lp.atomic(JOB,{'status':'complete','message':'MoveSet library updated. Riding activation is not yet supported.'});return True
    except Exception as exc:
        lp.atomic(JOB,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'MoveSet library')});return False

def moveset_prepare(mid):
    import moveset_library as ml,hashlib,tempfile,zipfile
    try:
        mid=map_id(mid)
        manifest=ll._load_manifest(mid,verify_md5=True,require_archive=True)
        if not manifest or 'moveset' not in {t.casefold() for t in manifest.get('tags',[])}:raise ValueError('Verified MoveSet archive required')
        base=ll.cache_root()/'mods'/str(mid)
        # Re-extract verified archive rather than trusting mutable cached source files.
        archives=list((base/'archive').glob('*.zip'))
        if len(archives)!=1:raise ValueError('Expected one cached archive')
        archive=archives[0]
        if archive.stat().st_size>ml.MAX_PACKAGE:raise ValueError('MoveSet archive too large')
        with tempfile.TemporaryDirectory() as tmp:
            dest=Path(tmp)/'src';ll.safe_extract(archive,dest,limits={'max_archive_bytes':ml.MAX_PACKAGE,'max_entries':512,'max_file_uncompressed':ml.MAX_FILE,'max_total_uncompressed':8*1024*1024})
            data=ml.inspect(dest,activation=True)
        # Resolve external IDs only from verified, locally downloaded MoveSet archives.
        # The selected package wins; ambiguous external data remains unresolved.
        wanted={v['reference']['pose-id'].lower() for x in data['sets'] for g in ml.GROUPS for v in x[g].values()}-set(data['poses'])-{'none'}
        candidates={};conflicts=set()
        for row in ll.library():
            other=row['id']
            if other==mid or 'moveset' not in {t.casefold() for t in row['tags']}:continue
            if not ll._load_manifest(other,verify_md5=True,require_archive=True):continue
            files=list((ll.cache_root()/'mods'/str(other)/'archive').glob('*.zip'))
            if len(files)!=1 or files[0].stat().st_size>ml.MAX_PACKAGE:continue
            try:
                with tempfile.TemporaryDirectory() as tmp:
                    dst=Path(tmp)/'src';ll.safe_extract(files[0],dst,limits={'max_archive_bytes':ml.MAX_PACKAGE,'max_entries':512,'max_file_uncompressed':ml.MAX_FILE,'max_total_uncompressed':8*1024*1024})
                    for p in dst.rglob('*.jbrpose'):
                        x=ml.load(p);pid=ml.ident(x['id'])
                        if pid not in wanted:continue
                        x=ml.normalize_pose(x)
                        payload={k:v for k,v in x.items() if k not in ('name','version','mod-version')}
                        if pid in candidates and candidates[pid][0]!=payload:conflicts.add(pid)
                        else:candidates[pid]=(payload,x)
            except (ValueError,RuntimeError,KeyError,OSError):continue
        data['external_poses']={k:v[1] for k,v in candidates.items() if k not in conflicts}
        data['external_conflicts']=sorted(conflicts)
        ROOT.mkdir(parents=True,exist_ok=True);lp.atomic(ROOT/f'moveset-ready-{mid}.json',data)
        lp.atomic(JOB,{'status':'complete','message':'MoveSet verified; checking live rider...'})
        return True
    except Exception as exc:
        lp.atomic(JOB,{'status':'failed','message':__import__('diagnostics').bridge_error(exc,'MoveSet preparation')});return False

if __name__=='__main__':
    if len(sys.argv)==8 and sys.argv[1]=='resolve-peer-rigid':
        try:resolve_peer_rigid(*sys.argv[2:])
        except Exception as exc:
            __import__('diagnostics').error_report(exc,'Remote asset: '+sys.argv[1]);sys.exit(1)
    elif len(sys.argv)==6 and sys.argv[1]=='resolve-peer-garment':
        try:resolve_peer_garment(*sys.argv[2:])
        except Exception as exc:
            __import__('diagnostics').error_report(exc,'Remote asset: '+sys.argv[1]);sys.exit(1)
    elif len(sys.argv)==3 and sys.argv[1]=='resolve-stock-skin':
        try:resolve_stock_skin(sys.argv[2])
        except Exception as exc:
            __import__('diagnostics').error_report(exc,'Remote asset: '+sys.argv[1]);sys.exit(1)
    elif len(sys.argv)==5 and sys.argv[1]=='resolve-peer-skin':
        try:resolve_peer_skin(*sys.argv[2:])
        except Exception as exc:
            __import__('diagnostics').error_report(exc,'Remote asset: '+sys.argv[1]);sys.exit(1)
    elif len(sys.argv)==2 and sys.argv[1]=='export':
        r=export();print('exported',len(r),'items')
    elif len(sys.argv)==2 and sys.argv[1]=='sessions':
        browse_sessions()
    elif len(sys.argv) in (6,7) and sys.argv[1]=='gear-restart':
        gear_restart(*sys.argv[2:])
    elif len(sys.argv)==4 and sys.argv[1]=='join-session':
        join_session(sys.argv[2],sys.argv[3])
    elif len(sys.argv)==3 and sys.argv[1]=='switch':
        switch(sys.argv[2])
    elif len(sys.argv)==2 and sys.argv[1]=='configure-key':
        sys.exit(0 if store_job('configure-key') else 1)
    elif len(sys.argv)==2 and sys.argv[1]=='moveset-browse':
        sys.exit(0 if moveset_job('moveset-browse') else 1)
    elif len(sys.argv)==3 and sys.argv[1]=='moveset-prepare':
        sys.exit(0 if moveset_prepare(sys.argv[2]) else 1)
    elif len(sys.argv)==3 and sys.argv[1]=='moveset-download':
        sys.exit(0 if moveset_job('moveset-download',sys.argv[2]) else 1)
    elif len(sys.argv)==2 and sys.argv[1]=='browse':
        sys.exit(0 if store_job('browse') else 1)
    elif len(sys.argv)==3 and sys.argv[1]=='download':
        sys.exit(0 if store_job('download',sys.argv[2]) else 1)
    else:raise SystemExit('usage: export | switch MAP_ID | browse | download MOD_ID')

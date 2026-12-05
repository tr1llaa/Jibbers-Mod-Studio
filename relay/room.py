"""Private multiplayer transport prototype. Loopback by default; no public discovery."""
import asyncio, base64, binascii, hashlib, hmac, json, math, re, secrets, ssl, struct, time
VERSION=1
MAX_FRAME=8192
MAX_RESPONSE=49152
MAX_CLOTH=640*1024
MAX_SPORT=640*1024
MAX_SPORT_TOTAL=16*1024*1024
MAX_ASSET_CONNECTIONS=16
LOOK_SLOTS={"board","helmet","mittens","skis","bindings","poles","pants","top","goggles","boots"}
MAX_PLAYERS=8
MAX_OBJECTS=12
OBJECT_KINDS={"box","rail_short","rail_long","tube_long","shotgun_long","spine_box"}
MAX_ROOMS=16
MAX_TOTAL_PLAYERS=64
RATE=20
PUSH_RATE=30
MANIFEST_FIELDS=('parts','look','equipment','equipment2','garments','rigid','cloth','sport')
MAP_RE=re.compile(r'[a-f0-9]{64}')
NAME_RE=re.compile(r'[A-Za-z0-9 _-]{1,24}')
MAP_ID_RE=re.compile(r'(?:stock|[1-9][0-9]{0,15})')
def map_hash(path):
    with open(path,'rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
async def receive(reader,limit=MAX_FRAME):
    raw=await asyncio.wait_for(reader.readline(),timeout=10)
    if not raw:raise EOFError()
    if len(raw)>limit:raise ValueError('frame too large')
    obj=json.loads(raw)
    if not isinstance(obj,dict):raise ValueError('invalid message')
    return obj
async def send(writer,obj):
    raw=json.dumps(obj,separators=(',',':'),allow_nan=False).encode()+b'\n'
    if len(raw)>MAX_RESPONSE:raise ValueError('response too large')
    writer.write(raw);await asyncio.wait_for(writer.drain(),2)
def vector(value,n,limit):
    if not isinstance(value,list) or len(value)!=n:raise ValueError('invalid vector')
    if any(type(x) not in (float,int) or not math.isfinite(x) or abs(x)>limit for x in value):raise ValueError('invalid coordinate')
    return [float(x) for x in value]
def pose(msg,extended=False):
    pos=vector(msg.get('position'),3,100000)
    rot=vector(msg.get('rotation'),4,1.01);norm=math.sqrt(sum(x*x for x in rot))
    if not .95<=norm<=1.05:raise ValueError('invalid rotation')
    out={'position':pos,'rotation':[x/norm for x in rot]}
    seq=msg.get('seq')
    if seq is not None:
        if type(seq) is not int or not 0<=seq<=9007199254740991:raise ValueError('invalid pose sequence')
        out['seq']=seq
    for field in ('rig','rig2'):
        rig=msg.get(field)
        if rig is not None:
            cap=96 if extended and field=='rig2' else 64
            if not isinstance(rig,str) or len(rig)>cap*24:raise ValueError('invalid rig length')
            try:raw=base64.b64decode(rig,validate=True)
            except (ValueError,binascii.Error):raise ValueError('invalid rig encoding') from None
            if not raw or len(raw)%18 or len(raw)>cap*18:raise ValueError('invalid rig frame')
            seen=set()
            for ident,x,y,z,qx,qy,qz,qw in struct.iter_unpack('<I7h',raw):
                if ident in seen or max(abs(x),abs(y),abs(z))>1000:raise ValueError('invalid rig bone')
                seen.add(ident)
                norm2=sum(q*q for q in (qx,qy,qz,qw))/(32767**2)
                if not .90<=norm2<=1.10:raise ValueError('invalid rig rotation')
            out[field]=base64.b64encode(raw).decode('ascii')
    parts=msg.get('parts')
    if parts is not None:
        if not isinstance(parts,str) or len(parts)>432:raise ValueError('invalid visual parts')
        try:data=base64.b64decode(parts,validate=True)
        except (ValueError,binascii.Error):raise ValueError('invalid visual parts') from None
        if not data or len(data)%8 or len(data)>320:raise ValueError('invalid visual parts')
        ids=[x[0] for x in struct.iter_unpack('<II',data)]
        if len(ids)!=len(set(ids)):raise ValueError('duplicate visual part')
        out['parts']=base64.b64encode(data).decode('ascii')
    look=msg.get('look')
    if look is not None:
        if not isinstance(look,str) or len(look)>900:raise ValueError('invalid appearance')
        slots=set()
        for item in look.split(';') if look else []:
            fields=item.split(':')
            if len(fields)!=3:raise ValueError('invalid appearance')
            slot,mid,digest=fields
            if slot not in LOOK_SLOTS or slot in slots or not re.fullmatch('[1-9][0-9]{0,9}',mid) or not MAP_RE.fullmatch(digest):raise ValueError('invalid appearance')
            slots.add(slot)
        out['look']=look
    # Versioned independent equipment manifest: mesh identity and signed scale.
    equipment=msg.get('equipment')
    if equipment is not None:
        if not isinstance(equipment,str) or len(equipment)>800:raise ValueError('invalid equipment')
        try:raw=base64.b64decode(equipment,validate=True)
        except (ValueError,binascii.Error):raise ValueError('invalid equipment') from None
        if not raw or len(raw)%14 or len(raw)>560:raise ValueError('invalid equipment')
        seen=set()
        for ident,mesh,x,y,z in struct.iter_unpack('<II3h',raw):
            if ident in seen or not mesh or any(abs(v)<1 or abs(v)>20000 for v in (x,y,z)):raise ValueError('invalid equipment part')
            seen.add(ident)
        out['equipment']=base64.b64encode(raw).decode('ascii')
    equipment2=msg.get('equipment2')
    if equipment2 is not None:
        if not extended or not isinstance(equipment2,str) or len(equipment2)>1068:raise ValueError('invalid wide equipment')
        try:raw=base64.b64decode(equipment2,validate=True)
        except (ValueError,binascii.Error):raise ValueError('invalid wide equipment') from None
        if not raw or len(raw)%20 or len(raw)>800:raise ValueError('invalid wide equipment')
        seen=set()
        for ident,mesh,x,y,z in struct.iter_unpack('<II3f',raw):
            if ident in seen or not mesh or any(not math.isfinite(v) or not .000001<=abs(v)<=1000 for v in (x,y,z)):raise ValueError('invalid wide equipment scale')
            seen.add(ident)
        out['equipment2']=base64.b64encode(raw).decode('ascii')
    garments=msg.get('garments')
    if garments is not None:
        if not isinstance(garments,str) or len(garments)>256:raise ValueError('invalid garments')
        slots=set()
        for row in garments.split(';') if garments else []:
            f=row.split(':')
            if len(f)!=4:raise ValueError('invalid garment')
            slot,mid,parent,digest=f
            if slot not in ('top','pants') or slot in slots or not re.fullmatch('[1-9][0-9]{0,9}',mid) or not re.fullmatch('[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}',parent) or not MAP_RE.fullmatch(digest):raise ValueError('invalid garment')
            slots.add(slot)
        out['garments']=garments
    rigid=msg.get('rigid')
    if rigid is not None:
        if not isinstance(rigid,str) or len(rigid)>444:raise ValueError('invalid rigid manifest')
        try:raw=base64.b64decode(rigid,validate=True)
        except (ValueError,binascii.Error):raise ValueError('invalid rigid manifest') from None
        if len(raw)%111 or len(raw)>333:raise ValueError('invalid rigid manifest length')
        slots=set()
        for slot,mid,parent,geom,skin,tex,x,y,z,qx,qy,qz,qw,scale,*rgba in struct.iter_unpack('<BI16s32sI32s3h4hH6B',raw):
            if slot>2 or slot in slots or not 0<mid<=2147483647 or not 0<skin<=2147483647 or not any(parent) or not any(geom) or max(abs(x),abs(y),abs(z))>500 or not 750<=scale<=1250 or abs(sum(v*v for v in (qx,qy,qz,qw))/32767**2-1)>.02:raise ValueError('invalid rigid model')
            slots.add(slot)
        out['rigid']=base64.b64encode(raw).decode('ascii')
    tick=msg.get('tick')
    if tick is not None:
        if type(tick) is not int or not 0<=tick<=9007199254740991:raise ValueError('invalid sample clock')
        out['tick']=tick
    return out
def validate_cloth(raw):
    if not 6<=len(raw)<=MAX_CLOTH or raw[:4] not in (b'JGC1',b'JGC2'):raise ValueError('invalid cloth payload')
    bones,pieces=raw[4:6]
    if not 5<=bones<=64 or not 1<=pieces<=2:raise ValueError('invalid cloth counts')
    off=6;seen=set()
    for _ in range(bones):
        if off+24>len(raw):raise ValueError('truncated cloth joint')
        ident,x,y,z,qx,qy,qz,qw,sx,sy,sz=struct.unpack_from('<I10h',raw,off);off+=24
        if ident in seen or max(abs(x),abs(y),abs(z))>3000 or any(not 1<=abs(v)<=20000 for v in (sx,sy,sz)) or abs(sum(v*v for v in (qx,qy,qz,qw))/32767**2-1)>.02:raise ValueError('invalid cloth joint')
        seen.add(ident)
    total=0;layers=set()
    for _ in range(pieces):
        if off+9>len(raw):raise ValueError('truncated cloth piece')
        layer,n,count=struct.unpack_from('<Bii',raw,off);off+=9;total+=n
        if raw[:4]==b'JGC2':off+=6
        if layer not in (0,1) or layer in layers or not 10<=n<=12000 or total>24000 or not 3<=count<=72000 or count%3 or off+n*10+count*2>len(raw):raise ValueError('invalid cloth piece')
        layers.add(layer)
        for x,y,z,u,v in struct.iter_unpack('<5h',raw[off:off+n*10]):
            if max(abs(x),abs(y),abs(z))>3000 or max(abs(u),abs(v))>32000:raise ValueError('invalid cloth vertex')
        off+=n*10
        if any(i>=n for i, in struct.iter_unpack('<H',raw[off:off+count*2])):raise ValueError('invalid cloth index')
        off+=count*2
    if off!=len(raw):raise ValueError('trailing cloth data')
def validate_sport(raw):
    if len(raw)<5 or len(raw)>MAX_SPORT or raw[:4]!=b'JSG1' or raw[4] not in (1,2):raise ValueError('invalid sport mesh')
    off=5;nodes=set()
    def read(fmt):
        nonlocal off
        size=struct.calcsize(fmt)
        if off+size>len(raw):raise ValueError('truncated sport mesh')
        result=struct.unpack_from(fmt,raw,off);off+=size;return result
    def valid(values,limit):return all(math.isfinite(v) and abs(v)<=limit for v in values)
    def scale(values):return valid(values,1000) and all(abs(v)>=.000001 for v in values)
    for _ in range(raw[4]):
        node,slot,x,y,z,nb,nv,ns=read('<IB3fBHB')
        if node in nodes or slot>1 or not scale((x,y,z)) or not 1<=nb<=64 or not 3<=nv<=8000 or not 1<=ns<=4:raise ValueError('invalid sport identity')
        nodes.add(node)
        if off+nb*80+nv*68+ns*10>len(raw):raise ValueError('truncated sport arrays')
        for _ in range(nb):
            bone=read('<I19f')
            if not scale(bone[1:4]) or not valid(bone[4:],1000000):raise ValueError('invalid sport bind')
        for _ in range(nv):
            v=read('<12f4B4f')
            if not valid(v[:3],100) or not valid(v[3:10],10) or not valid(v[10:12],100) or any(i>=nb for i in v[12:16]) or not valid(v[16:],1) or min(v[16:])<0 or abs(sum(v[16:])-1)>.02:raise ValueError('invalid sport vertex')
        for _ in range(ns):
            count,=read('<I')
            if not 3<=count<=48000 or count%3 or off+count*2>len(raw):raise ValueError('invalid sport triangles')
            if any(i[0]>=nv for i in struct.iter_unpack('<H',raw[off:off+count*2])):raise ValueError('invalid sport index')
            off+=count*2
    if off!=len(raw):raise ValueError('trailing sport data')
class Room:
    def __init__(self,digest=None,token=None,*,allow_anonymous=False,ticket_hashes=None,performance_reports=None):
        if digest is not None and (not isinstance(digest,str) or not MAP_RE.fullmatch(digest)):raise ValueError('expected SHA256 map hash')
        self.performance_reports=performance_reports;self.digest=digest;self.token=token or secrets.token_urlsafe(24);self.allow_anonymous=allow_anonymous;self.ticket_hashes=frozenset(ticket_hashes or ())
        self.players={};self.rooms={};self.metadata={};self.server=None;self.pending=0;self.asset_pending=0;self.asset_keys={};self.cloth={};self.asset_last={};self.asset_download_last={};self.objects={};self.object_revision={};self.object_capable=set();self.public_pending={};self.public_players={};self.sport={};self.sport_clients=set();self.sport_last={}
    async def start(self,host='127.0.0.1',port=0,tls=None):
        if host!='127.0.0.1' and host!='::1' and tls is None:raise ValueError('Non-loopback hosting requires TLS')
        options={'ssl':tls,'ssl_handshake_timeout':5,'ssl_shutdown_timeout':2} if tls else {}
        self.server=await asyncio.start_server(self.handle,host,port,limit=MAX_FRAME,backlog=16,**options)
        return self.server.sockets[0].getsockname()
    async def handle(self,reader,writer):
        ident=None;digest=None;players=None;push_task=None
        if self.pending>=(MAX_PLAYERS*2 if self.digest is not None else MAX_TOTAL_PLAYERS+16):
            writer.close();return
        peer=writer.get_extra_info('peername')
        ip=peer[0] if peer else 'unknown'
        # Public limits apply only when the owner deliberately enables public access.
        if self.allow_anonymous and self.public_pending.get(ip,0)>=16:
            writer.close();return
        self.pending+=1
        if self.allow_anonymous:self.public_pending[ip]=self.public_pending.get(ip,0)+1
        counted_player=False
        try:
            hello=await receive(reader)
            token=hello.get('token')
            # Protected mode remains the default. Open mode is a server-owner
            # decision, not a client-side bypass of an authenticated relay.
            valid_token=isinstance(token,str) and token.isascii() and hmac.compare_digest(token,self.token)
            if self.ticket_hashes:
                valid_token=isinstance(token,str) and bool(re.fullmatch(r'[A-Za-z0-9_-]{43}',token)) and hashlib.sha256(token.encode('ascii')).hexdigest() in self.ticket_hashes
            anonymous=self.allow_anonymous and token in (None,'') and hello.get('type') in ('join','sessions','cloth-put','cloth-get','sport-put','sport-get','performance-report')
            if hello.get('version')!=VERSION or not (valid_token or anonymous):raise ValueError('join rejected')
            if hello.get('type')=='performance-report':
                result='performance-report-unavailable'
                if self.performance_reports is not None:
                    result=await self.performance_reports.submit(ip,hello.get('report'))
                await send(writer,{'type':result});return
            if hello.get('type') in ('cloth-put','cloth-get','sport-put','sport-get'):
                await self.asset(hello,reader,writer);return
            if hello.get('type')=='sessions':
                await send(writer,{'type':'sessions','rooms':[{'map':d,**self.metadata[d],'players':len(p),'capacity':MAX_PLAYERS} for d,p in self.rooms.items() if p and d in self.metadata]})
                return
            if hello.get('type')!='join':raise ValueError('join rejected')
            digest=hello.get('map')
            if not isinstance(digest,str) or not MAP_RE.fullmatch(digest):raise ValueError('invalid map hash')
            if self.digest is not None and digest!=self.digest:raise ValueError('map mismatch')
            name=hello.get('name')
            if not isinstance(name,str) or not NAME_RE.fullmatch(name):raise ValueError('invalid name')
            if sum(len(r) for r in self.rooms.values())>=MAX_TOTAL_PLAYERS:raise ValueError('server full')
            if self.allow_anonymous and self.public_players.get(ip,0)>=8:raise ValueError('source player limit')
            if digest not in self.rooms and len(self.rooms)>=MAX_ROOMS:raise ValueError('map room limit')
            players=self.rooms.setdefault(digest,{})
            if len(players)>=MAX_PLAYERS:raise ValueError('room full')
            mid=hello.get('map_id'); title=hello.get('map_name')
            if mid is not None:
                if not isinstance(mid,str) or not MAP_ID_RE.fullmatch(mid) or not isinstance(title,str) or not 1<=len(title)<=100 or any(ord(c)<32 or ord(c)==127 for c in title):raise ValueError('invalid map metadata')
                known=self.metadata.get(digest)
                if known and known['map_id']!=mid:raise ValueError('map metadata mismatch')
                if not known:self.metadata[digest]={'map_id':mid,'map_name':title}
            visual=hello.get('visual')==2
            pipeline=visual and hello.get('pipeline')==1
            push=visual and hello.get('push')==1
            independent=push and hello.get('independent')==1
            appearance=independent and hello.get('appearance')==1
            rigid=appearance and hello.get('rigid')==1
            extended=independent and hello.get('extended_rig')==1
            sport=appearance and extended and hello.get('sport_mesh')==1
            manifest_cache=independent and hello.get('manifest_cache')==1
            sent_manifests={}
            object_capable=push and hello.get('objects')==1
            if self.objects.get(digest) and not object_capable:raise ValueError('update required for room objects')
            ident=secrets.token_hex(6)
            while ident in self.players:ident=secrets.token_hex(6)
            players[ident]=self.players[ident]={'id':ident,'name':name,'pose':None}
            if self.allow_anonymous:
                self.public_players[ip]=self.public_players.get(ip,0)+1;counted_player=True
            if object_capable:self.object_capable.add(ident)
            if appearance:self.asset_keys[ident]=(digest,secrets.token_hex(24))
            if sport:self.sport_clients.add(ident)
            await send(writer,{'type':'welcome','id':ident,'version':VERSION,'visual':2 if visual else 1,'pipeline':1 if pipeline else 0,'push':int(push),'independent':int(independent),'rigid':int(rigid),'extended_rig':int(extended),'objects':int(object_capable),**({'sport_mesh':1} if sport else {}),**({'manifest_cache':1} if manifest_cache else {}),**({'appearance':1,'asset_key':self.asset_keys[ident][1]} if appearance else {})})
            object_ack=None;last_object_send=None;last_object_op=-100.0;last_request=0
            def snapshot():
                nonlocal last_object_send

                rows=[p for i,p in players.items() if i!=ident and p['pose'] is not None]
                if manifest_cache:
                    active={p['id'] for p in rows}
                    for stale in sent_manifests.keys()-active:
                        del sent_manifests[stale]
                omit=set()
                if not independent:omit.update(('equipment','tick','garments'))
                if not rigid:omit.add('rigid')
                if not extended:omit.add('equipment2')
                def visible(p):
                    excluded=omit|({'rig'} if independent and p['pose'].get('rig2') else set())
                    result={**p,'pose':{k:v for k,v in p['pose'].items() if k not in excluded}}
                    if extended and result['pose'].get('equipment2'):result['pose'].pop('equipment',None)
                    if not extended and len(result['pose'].get('rig2',''))>1536:result['pose']['rig2']=result['pose']['rig2'][:1536]
                    if appearance and p['id'] in self.cloth:result['pose']['cloth']=self.cloth[p['id']][0]
                    if sport and p['id'] in self.sport:result['pose']['sport']=self.sport[p['id']][0]
                    if manifest_cache:
                        static={k:result['pose'].pop(k) for k in MANIFEST_FIELDS if k in result['pose']}
                        if p['id'] not in sent_manifests or sent_manifests[p['id']]!=static:
                            result['manifest']=static
                            sent_manifests[p['id']]=static
                    return result
                if not visual:omit.update(('look','parts','rig2','seq'))
                result={'type':'snapshot','players':[visible(p) for p in rows]}
                if object_capable:
                    ready=all(i in self.object_capable for i in players)
                    revision=self.object_revision.get(digest,0)
                    signature=(revision,ready,object_ack and object_ack['request'])
                    if signature!=last_object_send:
                        result['objects']={'revision':revision,'ready':ready,'items':list(self.objects.get(digest,{}).values()),'ack':object_ack}
                        last_object_send=signature
                return result
            async def broadcast():
                # One writer per connection. No accumulated application-level snapshot queue.
                while True:
                    await send(writer,snapshot())
                    await asyncio.sleep(1/PUSH_RATE)
            if push:
                push_task=asyncio.create_task(broadcast())
                push_task.add_done_callback(lambda t:writer.close() if not t.cancelled() else None)
            last=0.0;credit=8.0
            while True:
                msg=await receive(reader);now=time.monotonic()
                if pipeline or push:
                    credit=min(8.0,credit+max(0,now-last)*(PUSH_RATE+5 if push else RATE))
                    if credit<1:raise ValueError('rate exceeded')
                    credit-=1
                elif now-last<1/RATE-.003:raise ValueError('rate exceeded')
                last=now
                if msg.get('type')=='pose':self.players[ident]['pose']=pose(msg,extended)
                elif msg.get('type')=='idle':self.players[ident]['pose']=None
                elif msg.get('type')=='object' and object_capable:
                    request=msg.get('request')
                    if type(request) is not int or not last_request<request<=9007199254740991:raise ValueError('invalid object request')
                    last_request=request
                    try:
                        if now-last_object_op<.45:raise ValueError('object cooldown')
                        last_object_op=now
                        if not all(i in self.object_capable for i in players):raise ValueError('all riders must update')
                        objects=self.objects.setdefault(digest,{})
                        if msg.get('op')=='place':
                            kind=msg.get('kind')
                            if not isinstance(kind,str) or kind not in OBJECT_KINDS:raise ValueError('unknown object')
                            if len(objects)>=MAX_OBJECTS:raise ValueError('room object limit')
                            pos=vector(msg.get('position'),3,10000)
                            rot=vector(msg.get('rotation'),4,1.01)
                            norm=math.sqrt(sum(x*x for x in rot))
                            if not .95<=norm<=1.05:raise ValueError('invalid rotation')
                            oid=secrets.token_hex(12)
                            while oid in objects:oid=secrets.token_hex(12)
                            objects[oid]={'id':oid,'owner':ident,'kind':kind,'position':pos,'rotation':[x/norm for x in rot]}
                        elif msg.get('op')=='undo':
                            oid=msg.get('id')
                            if not isinstance(oid,str) or oid not in objects or objects[oid]['owner']!=ident:raise ValueError('not your object')
                            del objects[oid]
                        else:raise ValueError('invalid object operation')
                        self.object_revision[digest]=self.object_revision.get(digest,0)+1
                        object_ack={'request':request,'ok':True,'message':'Room updated'}
                    except (ValueError,OverflowError) as e:
                        object_ack={'request':request,'ok':False,'message':str(e)[:100]}
                else:raise ValueError('invalid message type')
                if not push:await send(writer,snapshot())
        except (ValueError,TimeoutError,ConnectionError,EOFError,RecursionError,OverflowError,asyncio.IncompleteReadError,ssl.SSLError) as e:
            if push_task is not None:
                push_task.cancel();await asyncio.gather(push_task,return_exceptions=True);push_task=None
            try:await send(writer,{'type':'error','message':str(e)[:100]})
            except Exception:pass
        finally:
            if push_task is not None:
                push_task.cancel();await asyncio.gather(push_task,return_exceptions=True)
            if ident:
                self.players.pop(ident,None);self.asset_keys.pop(ident,None);self.cloth.pop(ident,None);self.asset_last.pop(ident,None);self.asset_download_last.pop(ident,None);self.sport.pop(ident,None);self.sport_clients.discard(ident);self.sport_last.pop(ident,None)
                players.pop(ident,None)
                self.object_capable.discard(ident)
                objects=self.objects.get(digest,{})
                owned=[oid for oid,item in objects.items() if item['owner']==ident]
                for oid in owned:del objects[oid]
                if owned:self.object_revision[digest]=self.object_revision.get(digest,0)+1
            if players is not None and not players:
                self.rooms.pop(digest,None);self.metadata.pop(digest,None);self.objects.pop(digest,None);self.object_revision.pop(digest,None)
            if self.allow_anonymous:
                for counts,release in ((self.public_pending,True),(self.public_players,counted_player)):
                    if release:
                        remaining=counts.get(ip,1)-1
                        if remaining>0:counts[ip]=remaining
                        else:counts.pop(ip,None)
            self.pending-=1;writer.close()
            try:await writer.wait_closed()
            except Exception:pass
    async def asset(self,hello,reader,writer):
        # Short-lived authenticated side connection, independent of pose traffic.
        if self.asset_pending>=MAX_ASSET_CONNECTIONS:raise ValueError('asset busy')
        self.asset_pending+=1
        try:
            ident=hello.get('id');key=hello.get('asset_key')
            auth=self.asset_keys.get(ident) if isinstance(ident,str) else None
            if auth is None or not isinstance(key,str) or not key.isascii() or not hmac.compare_digest(key,auth[1]):raise ValueError('asset authorization failed')
            digest=hello.get('sha256')
            if not isinstance(digest,str) or not MAP_RE.fullmatch(digest):raise ValueError('invalid asset digest')
            is_sport=hello['type'].startswith('sport-')
            if is_sport and ident not in self.sport_clients:raise ValueError('sport capability required')
            records=self.sport if is_sport else self.cloth
            upload_last=self.sport_last if is_sport else self.asset_last
            kind='sport' if is_sport else 'cloth'
            if hello['type'].endswith('-put'):
                size=hello.get('size')
                if type(size) is not int or not 6<=size<=(MAX_SPORT if is_sport else MAX_CLOTH):raise ValueError('invalid asset size')
                now=time.monotonic()
                if now-upload_last.get(ident,-100)<5:raise ValueError('asset upload cooldown')
                upload_last[ident]=now
                raw=await asyncio.wait_for(reader.readexactly(size),10)
                if hashlib.sha256(raw).hexdigest()!=digest:raise ValueError('invalid cloth digest')
                if is_sport:await asyncio.to_thread(validate_sport,raw)
                else:validate_cloth(raw)
                if self.asset_keys.get(ident)!=auth:raise ValueError('session ended')
                if is_sport and sum(len(v[1]) for k,v in records.items() if k!=ident)+len(raw)>MAX_SPORT_TOTAL:raise ValueError('sport storage full')
                records[ident]=(digest,raw)
                await send(writer,{'type':kind+'-ok','sha256':digest})
            else:
                now=time.monotonic()
                if now-self.asset_download_last.get(ident,-100)<.25:raise ValueError('asset download cooldown')
                self.asset_download_last[ident]=now
                peer=hello.get('peer')
                if not isinstance(peer,str) or peer==ident or peer not in self.rooms.get(auth[0],{}):raise ValueError('peer not in room')
                record=records.get(peer)
                if record is None or record[0]!=digest:raise ValueError('asset unavailable')
                raw=record[1]
                await send(writer,{'type':kind+'-data','sha256':digest,'size':len(raw)})
                writer.write(raw);await asyncio.wait_for(writer.drain(),10)
        finally:self.asset_pending-=1
class Client:
    def __init__(self):self.reader=None;self.writer=None;self.id=None
    async def connect(self,host,port,token,digest,name,tls=None,server_name=None):
        if host not in ('127.0.0.1','::1') and tls is None:raise ValueError('Remote connections require TLS')
        options={'ssl':tls,'server_hostname':server_name or host,'ssl_handshake_timeout':5,'ssl_shutdown_timeout':2} if tls else {}
        self.reader,self.writer=await asyncio.wait_for(asyncio.open_connection(host,port,limit=16384,**options),8)
        try:
            await send(self.writer,{'type':'join','version':VERSION,'token':token,'map':digest,'name':name})
            msg=await receive(self.reader)
            if msg.get('type')!='welcome':raise ValueError(msg.get('message','join failed'))
            self.id=msg['id']
        except BaseException:
            await self.close();raise
    async def update(self,position,rotation):
        msg={'type':'pose','position':position,'rotation':rotation}
        pose(msg)
        await send(self.writer,msg)
        result=await receive(self.reader,16384)
        if result.get('type')!='snapshot':raise ValueError(result.get('message','invalid response'))
        return result['players']
    async def close(self):
        if self.writer:
            self.writer.close()
            try:await self.writer.wait_closed()
            except Exception:pass
            self.writer=None

import asyncio,base64,struct,time,unittest
from room import Room,send,receive,pose
H='a'*64;Q=[0,0,0,1]
G="top:6486320:12345678-1234-1234-1234-123456789abc:"+"a"*64
E=base64.b64encode(struct.pack('<II3h',1,123,1000,1000,1000)).decode()
def packet(seq=1,**kwargs):
 return dict(type='pose',position=[seq,0,0],rotation=Q,seq=seq,tick=seq*34,equipment=E,**kwargs)
def rigid_record(slot=0,model=6483033,scale=1000):
 return struct.pack('<BI16s32sI32s3h4hH6B',slot,model,b'a'*16,b'b'*32,model,b'c'*32,0,20,30,0,0,0,32767,scale,255,255,255,255,100,0)
R=base64.b64encode(b''.join(rigid_record(i) for i in range(3))).decode()
class IndependentTests(unittest.IsolatedAsyncioTestCase):
 def test_rigid_validation(self):
  self.assertEqual(pose(packet(rigid=R))['rigid'],R)
  self.assertEqual(pose(packet(rigid=''))['rigid'],'')
  for raw in (rigid_record()+rigid_record(),rigid_record(3),rigid_record(scale=2000),rigid_record(model=0),b'x'):
   with self.assertRaises(ValueError):pose(packet(rigid=base64.b64encode(raw).decode()))
 def test_garment_validation(self):
  self.assertEqual(pose(packet(garments=G))['garments'],G)
  for bad in (G+';'+G,G.replace('top:','../top:'),G.replace('6486320','0'),G.replace('12345678-1234-1234-1234-123456789abc','../file'),G[:-1]+'z','a'*257):
   with self.assertRaises(ValueError):pose(packet(garments=bad))
 def test_wide_equipment_validation(self):
  raw=struct.pack('<II3f',1,123,.0001,100,-.002)
  value=base64.b64encode(raw).decode()
  self.assertEqual(pose(packet(equipment2=value),True)['equipment2'],value)
  with self.assertRaises(ValueError):pose(packet(equipment2=value))
  for bad in (raw+raw,struct.pack('<II3f',1,123,float('nan'),1,1),struct.pack('<II3f',1,123,0,1,1),struct.pack('<II3f',1,123,1001,1,1),b'x'):
   with self.assertRaises(ValueError):pose(packet(equipment2=base64.b64encode(bad).decode()),True)
 def test_equipment_validation(self):
  self.assertEqual(pose(packet())['equipment'],E)
  for raw in (b'x',struct.pack('<II3h',1,0,1000,1000,1000),struct.pack('<II3h',1,1,0,1000,1000),struct.pack('<II3h',1,1,1000,1000,1000)*2):
   bad=packet();bad['equipment']=base64.b64encode(raw).decode()
   with self.assertRaises(ValueError):pose(bad)
  for tick in (True,-1,1.5):
   bad=packet();bad['tick']=tick
   with self.assertRaises(ValueError):pose(bad)
 async def test_push_without_observer_requests(self):
  room=Room(H);host,port=await room.start();writers=[]
  async def join(name,ind=True):
   r,w=await asyncio.open_connection(host,port,limit=32768);writers.append(w)
   await send(w,dict(type='join',version=1,token=room.token,map=H,name=name,visual=2,pipeline=1,push=int(ind),independent=int(ind)))
   welcome=await receive(r);self.assertEqual(welcome['push'],int(ind));return r,w
  async def until(r,fn):
   async def loop():
    while True:
     v=await receive(r,32768)
     if fn(v):return v
   return await asyncio.wait_for(loop(),2)
  try:
   ar,aw=await join('Ski');br,bw=await join('Board')
   # No pose or idle request from the observer.
   await send(aw,packet(1,garments=G,rigid=R))
   first=await until(br,lambda v:any(p['name']=='Ski' for p in v['players']))
   self.assertEqual(first['players'][0]['pose']['equipment'],E)
   self.assertEqual(first['players'][0]['pose']['tick'],34)
   self.assertEqual(first['players'][0]['pose']['garments'],G);self.assertNotIn('rigid',first['players'][0]['pose'])
   times=[]
   async def producer():
    for seq in range(2,32):
     await send(aw,packet(seq,garments=G,rigid=R));await asyncio.sleep(.034)
   async def consumer():
    last=1
    while last<31:
     v=await receive(br,32768)
     s=v['players'][0]['pose']['seq']
     if s>last:times.append(time.monotonic());last=s
   await asyncio.wait_for(asyncio.gather(producer(),consumer()),3)
   self.assertGreaterEqual(len(times),20)
   print('PUSH LOCAL:',len(times),'distinct snapshots in',round(times[-1]-times[0],3),'seconds',flush=True)
   cr,cw=await join('Legacy',False);await send(cw,dict(type='idle'))
   legacy=await receive(cr,32768)
   self.assertNotIn('equipment',legacy['players'][0]['pose']);self.assertNotIn('tick',legacy['players'][0]['pose']);self.assertNotIn('garments',legacy['players'][0]['pose']);self.assertNotIn('rigid',legacy['players'][0]['pose'])
   aw.close();await aw.wait_closed()
   await until(br,lambda v:not any(p['name']=='Ski' for p in v['players']))
  finally:
   for w in writers:w.close()
   await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
   room.server.close();await room.server.wait_closed()

 async def test_maximum_independent_room(self):
  room=Room(H);host,port=await room.start();writers=[];readers=[]
  from test_visual_sync import frame,FULL_LOOK,PARTS
  equip=base64.b64encode(b''.join(struct.pack('<II3h',i,i+100,1000,1000,1000) for i in range(40))).decode()
  try:
   for i in range(8):
    r,w=await asyncio.open_connection(host,port,limit=32768);writers.append(w);readers.append(r)
    await send(w,dict(type='join',version=1,token=room.token,map=H,name='Rider'+str(i),visual=2,push=1,independent=1,appearance=1,rigid=1))
    welcome=await receive(r);self.assertEqual(welcome['independent'],1);self.assertEqual(welcome['rigid'],1)
    msg=packet(i+1,rig=frame(),rig2=frame(),look=FULL_LOOK,parts=PARTS,garments=G+";"+G.replace("top:","pants:"));msg['equipment']=equip;msg['rigid']=R
    await send(w,msg)
   async def full():
    while True:
     reply=await receive(readers[-1],32768)
     if len(reply['players'])==7:return reply
   reply=await asyncio.wait_for(full(),2)
   for peer in reply['players']:
    self.assertEqual(peer['pose']['equipment'],equip)
    self.assertEqual(peer['pose']['rigid'],R)
    self.assertEqual(peer['pose']['rig2'],frame())
    self.assertNotIn('rig',peer['pose'])
    self.assertEqual(peer['pose']['garments'],G+';'+G.replace('top:','pants:'))
  finally:
   for w in writers:w.close()
   await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
   room.server.close();await room.server.wait_closed()

 async def test_mixed_equipment_identities(self):
  room=Room(H);host,port=await room.start();writers=[]
  async def join(name):
   r,w=await asyncio.open_connection(host,port,limit=32768);writers.append(w)
   await send(w,dict(type='join',version=1,token=room.token,map=H,name=name,visual=2,push=1,independent=1,appearance=1,rigid=1))
   self.assertEqual((await receive(r))['independent'],1)
   return r,w
  def b64(raw):return base64.b64encode(raw).decode()
  # Distinct sender part identities and joints for skis and snowboard.
  def make(seq,ids):
   parts=b64(b''.join(struct.pack('<II',i,100+i) for i in ids))
   rig=b64(b''.join(struct.pack('<I7h',i,0,0,0,0,0,0,32767) for i in ids))
   return packet(seq,parts=parts,rig2=rig),parts
  async def until(r,name):
   while True:
    v=await receive(r,32768)
    for peer in v['players']:
     if peer['name']==name:return peer['pose']
  try:
   ar,aw=await join('Skier');br,bw=await join('Snowboarder')
   a,ap=make(1,[1,2,3,4,5]);b,bp=make(1,[6,7,8])
   await send(aw,a);await send(bw,b)
   received_a,received_b=await asyncio.wait_for(asyncio.gather(until(br,'Skier'),until(ar,'Snowboarder')),2)
   self.assertEqual(received_a['parts'],ap);self.assertEqual(received_b['parts'],bp)
   self.assertEqual(received_a['rig2'],a['rig2']);self.assertEqual(received_b['rig2'],b['rig2'])
   self.assertNotEqual(received_a['parts'],received_b['parts'])
  finally:
   for w in writers:w.close()
   await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
   room.server.close();await room.server.wait_closed()

 async def test_extended_skier_full_room(self):
  from test_visual_sync import frame,FULL_LOOK,PARTS
  self.assertEqual(pose(packet(rig2=frame(96)),True)['rig2'],frame(96))
  for n,extended in ((65,False),(97,True)):
   with self.assertRaises(ValueError):pose(packet(rig2=frame(n)),extended)
  room=Room(H);host,port=await room.start();writers=[];readers=[]
  equip=base64.b64encode(b''.join(struct.pack('<II3h',i,i+100,1000,1000,1000) for i in range(40))).decode()
  try:
   for i in range(8):
    extended=i!=0
    r,w=await asyncio.open_connection(host,port,limit=49152 if extended else 32768);writers.append(w);readers.append(r)
    await send(w,dict(type='join',version=1,token=room.token,map=H,name='Rider'+str(i),visual=2,push=1,independent=1,appearance=1,rigid=1,extended_rig=int(extended)))
    self.assertEqual((await receive(r))['extended_rig'],int(extended))
    msg=packet(i+1,rig=frame(),rig2=frame(96 if extended else 64),look=FULL_LOOK,parts=PARTS,garments=G+';'+G.replace('top:','pants:'),rigid=R)
    msg['equipment']=equip
    if extended:msg['equipment2']=base64.b64encode(b''.join(struct.pack('<II3f',j,j+100,.0001,100,1) for j in range(40))).decode()
    await send(w,msg)
   async def full(index,limit):
    while True:
     result=await receive(readers[index],limit)
     if len(result['players'])==7:return result
   old,new=await asyncio.wait_for(asyncio.gather(full(0,32768),full(7,49152)),2)
   self.assertTrue(all(len(p['pose']['rig2'])==1536 and 'equipment2' not in p['pose'] for p in old['players']))
   self.assertEqual(sum('equipment2' in p['pose'] and 'equipment' not in p['pose'] for p in new['players']),6)
   self.assertEqual(sum(len(p['pose']['rig2'])==2304 for p in new['players']),6)
   print('EXTENDED SKIER ROOM PASS: 96 joints; legacy capped at 64',flush=True)
  finally:
   for w in writers:w.close()
   await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
   room.server.close();await room.server.wait_closed()

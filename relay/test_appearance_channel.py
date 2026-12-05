import asyncio,hashlib,unittest,struct
from room import Room,send,receive,MAX_CLOTH,validate_cloth
H='a'*64;Q=[0,0,0,1]
def sample_cloth(version=1):
 raw=bytearray((b'JGC2' if version==2 else b'JGC1')+bytes([20,2]))
 for i in range(20):raw+=struct.pack('<I10h',i,0,0,0,0,0,0,32767,1000,1000,1000)
 for layer in (0,1):
  n=9540;count=57000
  raw+=struct.pack('<Bii',layer,n,count)
  if version==2:raw+=bytes([180,210,120,255,64,0])
  raw+=struct.pack('<5h',10,20,30,0,1000)*n
  raw+=struct.pack('<3H',0,1,2)*(count//3)
 return bytes(raw)
class AppearanceTests(unittest.IsolatedAsyncioTestCase):
 def test_payload_validation(self):
  raw=sample_cloth();validate_cloth(raw);validate_cloth(sample_cloth(2))
  for bad in (raw[:-1],raw+b'x',raw[:4]+bytes([0,2])+raw[6:],raw[:6]+raw[6:30]+raw[6:30]+raw[54:]):
   with self.assertRaises(ValueError):validate_cloth(bad)
 async def test_separate_asset_channel(self):
  room=Room();host,port=await room.start();writers=[]
  async def conn():
   r,w=await asyncio.open_connection(host,port,limit=32768);writers.append(w);return r,w
  async def join(name,map=H,enabled=True):
   r,w=await conn()
   await send(w,dict(type='join',version=1,token=room.token,map=map,name=name,visual=2,push=1,independent=1,appearance=int(enabled)))
   reply=await receive(r)
   return r,w,reply
  async def asset(hello,raw=None):
   r,w=await conn();await send(w,dict(version=1,token=room.token,**hello))
   if raw is not None:w.write(raw);await w.drain()
   reply=await receive(r)
   data=await r.readexactly(reply['size']) if reply['type']=='cloth-data' else None
   w.close();await w.wait_closed();return reply,data
  def auth(welcome):return dict(id=welcome['id'],asset_key=welcome['asset_key'])
  try:
   ar,aw,a=await join('Sender');br,bw,b=await join('Receiver');cr,cw,c=await join('Other','b'*64)
   lr,lw,legacy=await join('Legacy',enabled=False)
   self.assertNotIn('asset_key',legacy)
   raw=sample_cloth(2);digest=hashlib.sha256(raw).hexdigest()
   up=dict(type='cloth-put',sha256=digest,size=len(raw),**auth(a))
   # Deliberately leave the asset transfer incomplete while motion continues.
   ur,uw=await conn();await send(uw,dict(version=1,token=room.token,**up))
   uw.write(raw[:1024]);await uw.drain()
   for i in range(5):
    await send(aw,dict(type='pose',position=[i,0,0],rotation=Q,seq=i))
    await asyncio.sleep(.04)
   async def until(r,fn):
    while True:
     result=await receive(r,32768)
     if fn(result):return result
   before=await asyncio.wait_for(until(br,lambda v:any(p['pose']['seq']==4 for p in v['players'])),2)
   self.assertNotIn('cloth',before['players'][0]['pose'])
   uw.write(raw[1024:]);await uw.drain()
   self.assertEqual((await receive(ur))['type'],'cloth-ok')
   uw.close();await uw.wait_closed()
   after=await asyncio.wait_for(until(br,lambda v:any(p['pose'].get('cloth')==digest for p in v['players'])),2)
   self.assertEqual(after['players'][0]['pose']['cloth'],digest)
   self.assertNotIn('cloth',(await asyncio.wait_for(until(lr,lambda v:bool(v['players'])),2))['players'][0]['pose'])
   reply,data=await asset(dict(type='cloth-get',peer=a['id'],sha256=digest,**auth(b)))
   self.assertEqual(data,raw)
   self.assertEqual((await asset(dict(type='cloth-get',peer=a['id'],sha256=digest,**auth(c))))[0]['type'],'error')
   self.assertEqual((await asset(dict(type='cloth-get',peer=a['id'],sha256=digest,id=b['id'],asset_key='wrong')))[0]['type'],'error')
   self.assertEqual((await asset(dict(type='cloth-put',sha256=digest,size=MAX_CLOTH+1,**auth(b))))[0]['type'],'error')
   self.assertEqual((await asset(dict(type='cloth-put',sha256='0'*64,size=6,**auth(b)),b'JGC1xx'))[0]['type'],'error')
   aw.close();await aw.wait_closed()
   await asyncio.wait_for(until(br,lambda v:not any(p['id']==a['id'] for p in v['players'])),2)
   self.assertNotIn(a['id'],room.cloth)
   print('APPEARANCE SIDE CHANNEL PASS bytes=',len(raw),flush=True)
  finally:
   for w in writers:w.close()
   await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
   room.server.close();await room.server.wait_closed()

import asyncio, hashlib, json, unittest
from pathlib import Path
from room import Room, send, receive, validate_sport
FIXTURE=Path('../tests/bin/Release/net6.0/ski-test.bin').read_bytes()
BOARD=Path('../tests/bin/Release/net6.0/board-test.bin').read_bytes()
TOKEN='test-only-local-room'
class SportTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room(token=TOKEN)
        _,self.port=await self.room.start()
        self.connections=[]
    async def asyncTearDown(self):
        for w in self.connections:
            w.close()
            try:await w.wait_closed()
            except Exception:pass
        self.room.server.close();await self.room.server.wait_closed()
        await asyncio.sleep(.05)
    async def connect(self,kind=True,digest='a'*64):
        r,w=await asyncio.open_connection('127.0.0.1',self.port);self.connections.append(w)
        hello=dict(type='join',version=1,token=TOKEN,map=digest,name='SyntheticRider',visual=2,pipeline=1,push=1,independent=1,appearance=1,rigid=1,extended_rig=1,manifest_cache=1)
        if kind:hello['sport_mesh']=1
        await send(w,hello);ack=await receive(r)
        self.assertEqual(ack['type'],'welcome')
        self.assertEqual(ack.get('sport_mesh'),1 if kind else None)
        return r,w,ack
    async def side(self,ack,kind,raw=None,peer=None,digest=None):
        r,w=await asyncio.open_connection('127.0.0.1',self.port);self.connections.append(w)
        msg=dict(type=kind,version=1,token=TOKEN,id=ack['id'],asset_key=ack['asset_key'],sha256=digest or hashlib.sha256(raw).hexdigest())
        if peer is not None:msg['peer']=peer
        if raw is not None:msg['size']=len(raw)
        await send(w,msg)
        if raw is not None:w.write(raw);await w.drain()
        reply=await receive(r)
        body=await r.readexactly(reply['size']) if reply['type']=='sport-data' else None
        w.close();await w.wait_closed()
        return reply,body
    async def test_roundtrip_and_legacy_isolation(self):
        r1,w1,a=await self.connect()
        r2,w2,b=await self.connect()
        r3,w3,legacy=await self.connect(False)
        r4,w4,other=await self.connect(True,'b'*64)
        sha=hashlib.sha256(FIXTURE).hexdigest()
        reply,_=await self.side(a,'sport-put',FIXTURE)
        self.assertEqual(reply['type'],'sport-ok')
        await send(w1,dict(type='pose',position=[0,0,0],rotation=[0,0,0,1]))
        async def manifest(reader):
            for _ in range(12):
                obj=await receive(reader)
                for row in obj.get('players',[]):
                    if row['id']==a['id']:return row
            self.fail('Rider not visible')
        row=await manifest(r2);self.assertEqual(row['manifest']['sport'],sha)
        row=await manifest(r3);self.assertNotIn('sport',row.get('manifest',{}));self.assertNotIn('sport',row['pose'])
        reply,body=await self.side(b,'sport-get',peer=a['id'],digest=sha)
        self.assertEqual(reply['type'],'sport-data');self.assertEqual(body,FIXTURE)
        reply,_=await self.side(other,'sport-get',peer=a['id'],digest=sha)
        self.assertEqual(reply['type'],'error')
        reply,_=await self.side(legacy,'sport-get',peer=a['id'],digest=sha)
        self.assertEqual(reply['type'],'error')
        w1.close();await w1.wait_closed()
        for _ in range(10):
            if a['id'] not in self.room.sport:break
            await asyncio.sleep(.05)
        self.assertNotIn(a['id'],self.room.sport);self.assertNotIn(a['id'],self.room.sport_clients)
    async def test_invalid_upload(self):
        _,_,a=await self.connect()
        reply,_=await self.side(a,'sport-put',FIXTURE[:-1])
        self.assertEqual(reply['type'],'error');self.assertNotIn(a['id'],self.room.sport)
    def test_cross_language_codec(self):
        validate_sport(FIXTURE);validate_sport(BOARD)
        for bad in (FIXTURE[:-1],FIXTURE+b'\0',b'bad'):
            with self.assertRaises(ValueError):validate_sport(bad)
if __name__=='__main__':unittest.main()

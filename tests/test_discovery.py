import asyncio,unittest
from room import Room,send,receive
A='a'*64;B='b'*64
class DiscoveryTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room();self.host,self.port=await self.room.start();self.writers=[]
    async def asyncTearDown(self):
        for w in self.writers:
            w.close()
            try:await w.wait_closed()
            except OSError:pass
        self.room.server.close();await self.room.server.wait_closed();await asyncio.sleep(.05)
    async def request(self,kind,**fields):
        r,w=await asyncio.open_connection(self.host,self.port,limit=16384);self.writers.append(w)
        await send(w,dict(type=kind,version=1,token=self.room.token,**fields))
        return await receive(r,16384),w
    async def join(self,digest,mid,name):
        result,w=await self.request('join',map=digest,map_id=mid,map_name=name,name='Rider')
        self.assertEqual(result['type'],'welcome');return w
    async def listing(self):
        result,w=await self.request('sessions')
        self.assertEqual(result['type'],'sessions');return result['rooms']
    async def test_discovery_population_and_removal(self):
        self.assertEqual(await self.listing(),[])
        a=await self.join(A,'123','Mountain A');b=await self.join(A,'123','Mountain A');c=await self.join(B,'456','Mountain B')
        rows={x['map']:x for x in await self.listing()}
        self.assertEqual(rows[A]['players'],2);self.assertEqual(rows[B]['players'],1)
        self.assertEqual(rows[A]['map_id'],'123')
        self.assertNotIn('name',rows[A])
        a.close();b.close();await a.wait_closed();await b.wait_closed();await asyncio.sleep(.1)
        self.assertEqual([x['map'] for x in await self.listing()],[B])
    async def test_bad_metadata_cannot_create_room(self):
        for mid in ('../evil','0','123/456'):
            r,w=await self.request('join',map=A,map_id=mid,map_name='Mountain',name='Rider')
            self.assertEqual(r['type'],'error')
        await asyncio.sleep(.05);self.assertEqual(self.room.rooms,{})
    async def test_conflicting_map_identity_rejected(self):
        await self.join(A,'123','Mountain')
        r,w=await self.request('join',map=A,map_id='456',map_name='Fake',name='Rider')
        self.assertEqual(r['type'],'error')
        self.assertEqual((await self.listing())[0]['map_id'],'123')
    async def test_unauthenticated_discovery(self):
        r,w=await asyncio.open_connection(self.host,self.port);self.writers.append(w)
        await send(w,dict(type='sessions',version=1,token='wrong'))
        self.assertEqual((await receive(r))['type'],'error')
if __name__=='__main__':unittest.main()

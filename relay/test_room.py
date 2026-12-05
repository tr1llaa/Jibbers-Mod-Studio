import asyncio, unittest
from room import Room,Client,send,receive
MAP='a'*64
Q=[0,0,0,1]
class Tests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room(MAP)
        self.host,self.port=await self.room.start()
        self.clients=[]
    async def asyncTearDown(self):
        for c in self.clients:await c.close()
        self.room.server.close();await self.room.server.wait_closed()
        await asyncio.sleep(.05)
    async def client(self,name='Rider',digest=MAP,token=None):
        c=Client();self.clients.append(c)
        await c.connect(self.host,self.port,token or self.room.token,digest,name)
        return c
    async def test_two_clients(self):
        a=await self.client('Host');b=await self.client('Friend')
        self.assertNotEqual(a.id,b.id)
        self.assertEqual(await a.update([1,2,3],Q),[])
        p=await b.update([10,20,30],Q)
        self.assertEqual(p[0]['pose']['position'],[1,2,3])
        await asyncio.sleep(.06)
        p=await a.update([2,3,4],Q)
        self.assertEqual(p[0]['pose']['position'],[10,20,30])
        await b.close();await asyncio.sleep(.1)
        self.assertEqual(await a.update([3,4,5],Q),[])
    async def test_map_mismatch(self):
        with self.assertRaisesRegex(ValueError,'map mismatch'):await self.client(digest='b'*64)
    async def test_wrong_token(self):
        with self.assertRaisesRegex(ValueError,'join rejected'):await self.client(token='incorrect')
    async def test_invalid_pose(self):
        a=await self.client()
        await send(a.writer,{'type':'pose','position':[1e9,0,0],'rotation':Q})
        self.assertEqual((await receive(a.reader))['type'],'error')
    async def test_bad_rotation(self):
        a=await self.client()
        await send(a.writer,{'type':'pose','position':[0,0,0],'rotation':[0,0,0,0]})
        self.assertEqual((await receive(a.reader))['type'],'error')
    async def test_rate_limit(self):
        a=await self.client();await a.update([0,0,0],Q)
        await send(a.writer,{'type':'pose','position':[0,0,0],'rotation':Q})
        self.assertEqual((await receive(a.reader))['type'],'error')
    async def test_room_limit(self):
        for i in range(8):await self.client('Rider'+str(i))
        with self.assertRaisesRegex(ValueError,'room full'):await self.client('Extra')
    async def test_oversized_frame(self):
        a=await self.client();a.writer.write(b'x'*3000+b'\n');await a.writer.drain()
        self.assertEqual((await receive(a.reader))['type'],'error')
if __name__=='__main__':unittest.main(verbosity=2)

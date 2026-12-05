import asyncio, unittest
from room import Room, Client, MAX_ROOMS, MAX_PLAYERS, MAX_TOTAL_PLAYERS
A='a'*64
B='b'*64
Q=[0,0,0,1]
class MultiMapTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room()
        self.host,self.port=await self.room.start()
        self.clients=[]
    async def asyncTearDown(self):
        for c in self.clients:await c.close()
        self.room.server.close()
        await self.room.server.wait_closed()
        await asyncio.sleep(.05)
    async def join(self,digest,name='Rider',token=None):
        c=Client();self.clients.append(c)
        await c.connect(self.host,self.port,token or self.room.token,digest,name)
        return c
    async def test_isolation_and_same_map_exchange(self):
        a=await self.join(A,'A');b=await self.join(B,'B');c=await self.join(A,'C')
        self.assertEqual(await a.update([1,2,3],Q),[])
        self.assertEqual(await b.update([4,5,6],Q),[])
        peers=await c.update([7,8,9],Q)
        self.assertEqual([p['id'] for p in peers],[a.id])
        await asyncio.sleep(.06)
        self.assertEqual([p['id'] for p in await a.update([2,3,4],Q)],[c.id])
        self.assertEqual(await b.update([5,6,7],Q),[])
    async def test_switch_map(self):
        a=await self.join(A,'A');b=await self.join(B,'B')
        await b.update([1,2,3],Q)
        await a.close();await asyncio.sleep(.05)
        self.assertNotIn(A,self.room.rooms)
        c=await self.join(B,'A')
        self.assertEqual([p['id'] for p in await c.update([4,5,6],Q)],[b.id])
    async def test_capacity_per_map(self):
        for i in range(MAX_PLAYERS):await self.join(A)
        with self.assertRaisesRegex(ValueError,'room full'):await self.join(A)
        await self.join(B)
    async def test_invalid_map_and_wrong_token(self):
        for invalid in ('bad','A'*64,''):
            with self.assertRaisesRegex(ValueError,'invalid map hash'):await self.join(invalid)
        with self.assertRaisesRegex(ValueError,'join rejected'):await self.join(A,token='wrong')
        self.assertEqual(self.room.rooms,{})
    async def test_room_bound_and_cleanup(self):
        for i in range(MAX_ROOMS):await self.join(f'{i:064x}')
        with self.assertRaisesRegex(ValueError,'map room limit'):await self.join(A)
        await self.clients[0].close();await asyncio.sleep(.05)
        await self.join(A)
    async def test_global_capacity(self):
        for i in range(MAX_TOTAL_PLAYERS):await self.join(f'{i//MAX_PLAYERS:064x}')
        with self.assertRaisesRegex(ValueError,'server full'):await self.join(B)
if __name__=='__main__':unittest.main()

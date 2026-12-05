import asyncio,unittest
from room import Room,send,receive,MAX_RESPONSE
H="a"*64
class AccessTests(unittest.IsolatedAsyncioTestCase):
    async def exchange(self,room,msg):
        r,w=await asyncio.open_connection(*room.server.sockets[0].getsockname(),limit=MAX_RESPONSE)
        try:
            await send(w,dict(version=1,**msg))
            return await receive(r,MAX_RESPONSE)
        finally:
            w.close();await w.wait_closed()
    async def check_room(self,open_mode):
        room=Room(allow_anonymous=open_mode)
        await room.start()
        try:
            q=dict(type="join",map=H,name="Tester")
            self.assertEqual((await self.exchange(room,q))["type"],"welcome" if open_mode else "error")
            self.assertEqual((await self.exchange(room,dict(type="sessions")))["type"],"sessions" if open_mode else "error")
            self.assertEqual((await self.exchange(room,dict(q,token="not-the-secret")))["type"],"error")
            self.assertEqual((await self.exchange(room,dict(q,token=room.token)))["type"],"welcome")
            self.assertEqual((await self.exchange(room,dict(type="cloth-get",id="abcdef123456",asset_key="0"*48,sha256=H,peer="012345abcdef")))["type"],"error")
            self.assertEqual((await self.exchange(room,dict(type="invalid")))["type"],"error")
            await asyncio.sleep(.1)
            self.assertEqual(room.players,{})
            self.assertEqual(room.pending,0)
        finally:
            room.server.close();await room.server.wait_closed()
    async def test_default_protected(self):
        await self.check_room(False)
    async def test_explicit_no_code(self):
        await self.check_room(True)
    async def test_external_bind_requires_tls(self):
        room=Room(allow_anonymous=True)
        with self.assertRaises(ValueError):
            await room.start(host="0.0.0.0")
    async def test_no_code_two_way_pose(self):
        room=Room(allow_anonymous=True);host,port=await room.start();writers=[]
        try:
            peers=[]
            for name in ("One","Two"):
                r,w=await asyncio.open_connection(host,port,limit=MAX_RESPONSE)
                writers.append(w)
                await send(w,dict(version=1,type="join",map=H,name=name))
                v=await receive(r);self.assertEqual(v["type"],"welcome")
                peers.append((r,w,v["id"]))
            for i,(r,w,_) in enumerate(peers):
                await send(w,dict(type="pose",position=[i,0,0],rotation=[0,0,0,1]))
                await receive(r,MAX_RESPONSE)
            await asyncio.sleep(.08)
            for i,(r,w,_) in enumerate(peers):
                await send(w,dict(type="pose",position=[i,0,0],rotation=[0,0,0,1]))
                reply=await receive(r,MAX_RESPONSE)
                self.assertEqual(reply["players"][0]["id"],peers[1-i][2])
        finally:
            for w in writers:w.close()
            await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
            room.server.close();await room.server.wait_closed()

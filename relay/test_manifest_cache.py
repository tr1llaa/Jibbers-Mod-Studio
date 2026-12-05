import asyncio, unittest
from room import Room,send,receive,MAX_RESPONSE
from manifest_codec import ManifestDecoder
from test_multiplayer_soak import avatar,MAP

class ManifestTests(unittest.IsolatedAsyncioTestCase):
    async def test_mixed_clients_changes_idle_and_late_join(self):
        room=Room();host,port=await room.start();writers=[]
        async def join(seed,cached):
            r,w=await asyncio.open_connection(host,port,limit=MAX_RESPONSE)
            writers.append(w)
            await send(w,dict(type="join",version=1,token=room.token,map=MAP,name=f"P{seed}",visual=2,push=1,independent=1,appearance=1,extended_rig=1,manifest_cache=int(cached)))
            welcome=await receive(r)
            self.assertEqual(welcome.get("manifest_cache",0),int(cached))
            return r,w,welcome["id"]
        async def until(r,predicate,decoder=None):
            async def read():
                while True:
                    raw=await receive(r,MAX_RESPONSE)
                    decoded=decoder.decode(raw) if decoder else raw
                    if predicate(decoded):return raw,decoded
            return await asyncio.wait_for(read(),3)
        try:
            ar,aw,aid=await join(1,False)
            br,bw,bid=await join(2,True);bd=ManifestDecoder()
            cr,cw,cid=await join(3,False)
            first=avatar(1,1)
            await send(aw,first)
            raw,decoded=await until(br,lambda s:bool(s["players"]),bd)
            self.assertIn("manifest",raw["players"][0])
            self.assertEqual(decoded["players"][0]["pose"]["look"],first["look"])
            raw,decoded=await until(br,lambda s:bool(s["players"]),bd)
            self.assertNotIn("manifest",raw["players"][0])
            self.assertEqual(decoded["players"][0]["pose"]["parts"],first["parts"])
            legacy,_=await until(cr,lambda s:bool(s["players"]))
            self.assertIn("look",legacy["players"][0]["pose"])
            self.assertNotIn("manifest",legacy["players"][0])
            changed=avatar(1,2);changed.pop("look");changed["parts"]=avatar(2,2)["parts"]
            await send(aw,changed)
            raw,decoded=await until(br,lambda s:s["players"] and s["players"][0]["pose"]["seq"]==2,bd)
            self.assertIn("manifest",raw["players"][0])
            self.assertNotIn("look",decoded["players"][0]["pose"])
            self.assertEqual(decoded["players"][0]["pose"]["parts"],changed["parts"])
            dr,dw,did=await join(4,True);dd=ManifestDecoder()
            raw,decoded=await until(dr,lambda s:bool(s["players"]),dd)
            self.assertIn("manifest",raw["players"][0])
            await send(aw,{"type":"idle"})
            await until(br,lambda s:not s["players"],bd)
            self.assertEqual(bd.cache,{})
            await asyncio.sleep(.1)
            await send(aw,avatar(1,3))
            raw,decoded=await until(br,lambda s:bool(s["players"]),bd)
            self.assertIn("manifest",raw["players"][0])
            self.assertEqual(decoded["players"][0]["pose"]["look"],first["look"])
        finally:
            for w in writers:w.close()
            await asyncio.gather(*(w.wait_closed() for w in writers),return_exceptions=True)
            room.server.close();await room.server.wait_closed()
    def test_missing_manifest_and_reset(self):
        d=ManifestDecoder();ident="abcdef123456"
        with self.assertRaises(ValueError):d.decode({"type":"snapshot","players":[{"id":ident,"pose":{}}]})
        d.decode({"type":"snapshot","players":[{"id":ident,"pose":{},"manifest":{"look":"x"}}]})
        d.reset()
        with self.assertRaises(ValueError):d.decode({"type":"snapshot","players":[{"id":ident,"pose":{}}]})

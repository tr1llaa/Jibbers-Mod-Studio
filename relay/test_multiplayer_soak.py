import asyncio
import base64
import hashlib
import struct
import time
import statistics
import unittest
from room import Room, send, receive, MAX_RESPONSE

MAP = "a" * 64
OTHER = "b" * 64
Q = [0, 0, 0, 1]

def b64(data):
    return base64.b64encode(data).decode("ascii")

def avatar(seed, seq):
    # Synthetic distinct identities only; no game assets or third-party service.
    n = 83 if seed % 2 else 58
    rig = b64(b"".join(struct.pack("<I7h", seed*1000+i, i, 0, 0, 0, 0, 0, 32767) for i in range(n)))
    parts = b64(b"".join(struct.pack("<II", seed*1000+i, seed*2000+i) for i in range(20)))
    equipment = b64(b"".join(struct.pack("<II3f", seed*1000+i, seed*2000+i, 1, 100, 1) for i in range(20)))
    look = f"top:{1000+seed}:" + hashlib.sha256(f"top-{seed}".encode()).hexdigest()
    return dict(type="pose", seq=seq, tick=seq*34, position=[seed, seq*.02, 0], rotation=Q, rig2=rig, parts=parts, equipment2=equipment, look=look)

def cloth(seed):
    raw = bytearray(b"JGC2"+bytes([5,2]))
    for i in range(5):
        raw += struct.pack("<I10h",seed*1000+i,0,0,0,0,0,0,32767,1000,1000,1000)
    for layer in (0,1):
        n=3500; count=18000
        raw += struct.pack("<Bii",layer,n,count)+bytes([seed,200,100,255,64,0])
        raw += struct.pack("<5h",10,20,30,0,1000)*n
        raw += struct.pack("<3H",0,1,2)*(count//3)
    return bytes(raw)

class Peer:
    def __init__(self, seed, reader, writer, welcome):
        self.seed=seed; self.r=reader; self.w=writer; self.info=welcome
        self.id=welcome["id"]; self.latest={}; self.samples={}; self.received={}
        self.bytes=0; self.frames=0; self.task=asyncio.create_task(self.read())
    async def read(self):
        while True:
            raw=await self.r.readline()
            if not raw: return
            import json
            msg=json.loads(raw)
            if msg["type"]!="snapshot": raise AssertionError(msg)
            self.frames+=1; self.bytes+=len(raw)
            self.latest={p["id"]:p["pose"] for p in msg["players"]}
            now=time.monotonic()
            for ident,p in self.latest.items():
                key=(ident,p["seq"])
                self.received.setdefault(key,now)
                self.samples.setdefault(ident,set()).add(p["seq"])
    async def close(self):
        self.w.close()
        await asyncio.gather(self.w.wait_closed(),return_exceptions=True)
        self.task.cancel()
        await asyncio.gather(self.task,return_exceptions=True)

class MultiplayerSoak(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room(); self.host,self.port=await self.room.start(); self.peers=[]
    async def asyncTearDown(self):
        await asyncio.gather(*(p.close() for p in self.peers),return_exceptions=True)
        self.room.server.close(); await self.room.server.wait_closed()
    async def join(self,seed,digest=MAP):
        r,w=await asyncio.open_connection(self.host,self.port,limit=MAX_RESPONSE)
        await send(w,dict(type="join",version=1,token=self.room.token,map=digest,name=f"Rider{seed}",visual=2,push=1,independent=1,appearance=1,rigid=1,extended_rig=1))
        v=await receive(r); self.assertEqual(v["type"],"welcome")
        p=Peer(seed,r,w,v); self.peers.append(p); return p
    async def asset(self,p,kind,digest,raw=None,peer=None):
        r,w=await asyncio.open_connection(self.host,self.port,limit=MAX_RESPONSE)
        try:
            msg=dict(type=kind,version=1,token=self.room.token,id=p.id,asset_key=p.info["asset_key"],sha256=digest)
            if raw is not None: msg["size"]=len(raw)
            if peer is not None: msg["peer"]=peer
            await send(w,msg)
            if raw is not None: w.write(raw); await w.drain()
            reply=await receive(r)
            data=await r.readexactly(reply["size"]) if reply["type"]=="cloth-data" else None
            return reply,data
        finally:
            w.close(); await w.wait_closed()
    async def until(self,predicate,timeout=3):
        end=time.monotonic()+timeout
        while not predicate():
            if time.monotonic()>end: self.fail("timed out waiting for state")
            await asyncio.sleep(.02)
    async def motion(self,peers,seconds):
        sent={}
        async def produce(p):
            end=time.monotonic()+seconds; seq=0
            while time.monotonic()<end:
                seq+=1; sent[p.id,seq]=time.monotonic()
                await send(p.w,avatar(p.seed,seq))
                await asyncio.sleep(1/30)
        start=time.monotonic()
        await asyncio.gather(*(produce(p) for p in peers))
        await asyncio.sleep(.15)
        elapsed=time.monotonic()-start
        ages=[]; ratios=[]
        for p in peers:
            for other in peers:
                if p is other: continue
                self.assertIn(other.id,p.latest)
                msg=p.latest[other.id]
                for key in ("rig2","parts","equipment2","look"):
                    self.assertEqual(msg[key],avatar(other.seed,msg["seq"])[key])
                expected=sum(1 for ident,seq in sent if ident==other.id)
                unique=len(p.samples[other.id])
                ratio=unique/expected; ratios.append(ratio)
                self.assertGreaterEqual(ratio,.60)
            for key,arrived in p.received.items():
                if key in sent: ages.append((arrived-sent[key])*1000)
            self.assertFalse(p.task.done(),"receiver stopped")
        ages.sort()
        print(f"LOOPBACK peers={len(peers)} duration={elapsed:.2f}s distinct_min={min(ratios):.1%} delivery_ms_p50={statistics.median(ages):.1f} p95={ages[int(.95*(len(ages)-1))]:.1f} mean_receive_kib_s={sum(p.bytes for p in peers)/len(peers)/elapsed/1024:.1f}",flush=True)
    async def test_two_way_appearance_and_reconnect(self):
        a,b=await asyncio.gather(self.join(1),self.join(2))
        outsider=await self.join(3,OTHER)
        blobs={p.id:cloth(p.seed) for p in (a,b)}
        hashes={k:hashlib.sha256(v).hexdigest() for k,v in blobs.items()}
        async def transfer():
            results=await asyncio.gather(*(self.asset(p,"cloth-put",hashes[p.id],raw=blobs[p.id]) for p in (a,b)))
            self.assertTrue(all(r[0]["type"]=="cloth-ok" for r in results))
            for viewer,owner in ((a,b),(b,a)):
                reply,raw=await self.asset(viewer,"cloth-get",hashes[owner.id],peer=owner.id)
                self.assertEqual(reply["type"],"cloth-data");self.assertEqual(raw,blobs[owner.id])
            reply,_=await self.asset(outsider,"cloth-get",hashes[a.id],peer=a.id)
            self.assertEqual(reply["type"],"error")
        await asyncio.gather(self.motion([a,b],3),transfer())
        self.assertEqual(a.latest[b.id]["cloth"],hashes[b.id])
        self.assertEqual(b.latest[a.id]["cloth"],hashes[a.id])
        self.assertEqual(outsider.latest,{})
        await b.close()
        await self.until(lambda:b.id not in a.latest and b.id not in self.room.cloth)
        replacement=await self.join(2)
        self.assertNotEqual(replacement.id,b.id)
        await send(replacement.w,avatar(2,1))
        await self.until(lambda:replacement.id in a.latest)
        self.assertNotIn("cloth",a.latest[replacement.id])
        print("PASS two-way appearance, room isolation, disconnect cleanup, reconnect identity",flush=True)
    async def test_eight_player_motion(self):
        peers=await asyncio.gather(*(self.join(i+1) for i in range(8)))
        await self.motion(peers,4)
        print("PASS eight simultaneous senders and receivers",flush=True)

if __name__=="__main__":
    unittest.main(verbosity=2)

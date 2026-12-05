import asyncio,unittest,base64,struct
from room import Room,send,receive,pose
Q=[0,0,0,1];H='a'*64
LOOK='board:6540716:'+H
PARTS=base64.b64encode(b''.join(struct.pack('<II',i,100+i) for i in range(40))).decode()
FULL_LOOK=';'.join(f'{slot}:1234567890:{H}' for slot in ('board','helmet','mittens','skis','bindings','poles','pants','top','goggles'))
def frame(n=64):return base64.b64encode(b''.join(struct.pack('<I7h',i,1,2,3,0,0,0,32767) for i in range(n))).decode()
def packet(**kw):return dict(type='pose',position=[0,1,2],rotation=Q,rig=frame(),**kw)
class VisualTests(unittest.IsolatedAsyncioTestCase):
    def test_bad_appearance(self):
        for bad in ('../x:1:'+H,'board:0:'+H,'board:1:bad',LOOK+';'+LOOK,'board:12345678901:'+H):
            with self.assertRaises(ValueError):pose(packet(look=bad))
        self.assertEqual(pose(packet(look=LOOK,parts=PARTS))['look'],LOOK)
    def test_bad_parts(self):
        for bad in ('!',base64.b64encode(b'bad').decode(),base64.b64encode(struct.pack('<IIII',1,2,1,3)).decode()):
            with self.assertRaises(ValueError):pose(packet(parts=bad))
    async def test_visual_and_legacy_full_room(self):
        room=Room(H);host,port=await room.start();clients=[]
        try:
            for i in range(8):
                r,w=await asyncio.open_connection(host,port,limit=32768);clients.append((r,w))
                await send(w,dict(type='join',version=1,token=room.token,map=H,name='Rider'+str(i),visual=2 if i<7 else 1))
                welcome=await receive(r);self.assertEqual(welcome['type'],'welcome');self.assertEqual(welcome['visual'],2 if i<7 else 1)
                await send(w,packet(look=FULL_LOOK,parts=PARTS,rig2=frame()))
                reply=await receive(r,32768)
                self.assertEqual(len(reply['players']),i)
                for p in reply['players']:
                    self.assertEqual(p['pose']['rig'],frame())
                    if i<7:self.assertEqual(p['pose']['look'],FULL_LOOK);self.assertEqual(p['pose']['parts'],PARTS);self.assertEqual(p['pose']['rig2'],frame())
                    else:self.assertNotIn('look',p['pose']);self.assertNotIn('parts',p['pose']);self.assertNotIn('rig2',p['pose'])
        finally:
            for r,w in clients:w.close()
            await asyncio.gather(*(w.wait_closed() for r,w in clients),return_exceptions=True)
            room.server.close();await room.server.wait_closed()
if __name__=='__main__':unittest.main()

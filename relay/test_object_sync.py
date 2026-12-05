import asyncio, unittest
from room import Room, send, receive, MAX_RESPONSE
MAP='a'*64
OTHER='b'*64
Q=[0,0,0,1]
class ParkTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.room=Room()
        self.host,self.port=await self.room.start()
        self.writers=[]
    async def asyncTearDown(self):
        for w in self.writers:
            w.close()
            await w.wait_closed()
        self.room.server.close()
        await self.room.server.wait_closed()
        await asyncio.sleep(.05)
    async def join(self,map=MAP,cap=True,expect='welcome'):
        r,w=await asyncio.open_connection(self.host,self.port,limit=MAX_RESPONSE+1)
        self.writers.append(w)
        await send(w,{'type':'join','version':1,'token':self.room.token,'map':map,'name':'Rider','visual':2,'push':1,'objects':int(cap)})
        reply=await receive(r,MAX_RESPONSE)
        self.assertEqual(reply['type'],expect,reply)
        return r,w,reply
    async def state(self,r,predicate=lambda x:True):
        async with asyncio.timeout(3):
            while True:
                msg=await receive(r,MAX_RESPONSE)
                self.assertEqual(msg['type'],'snapshot',msg)
                if 'objects' in msg and predicate(msg['objects']):return msg['objects']
    async def edit(self,w,request=1,op='place',**kw):
        data={'type':'object','request':request,'op':op}
        if op=='place':data.update(kind='rail_short',position=[1,2,3],rotation=Q)
        data.update(kw)
        await send(w,data)
    async def ack(self,r,request):
        return await self.state(r,lambda x:x.get('ack') and x['ack']['request']==request)
    async def test_two_peers_late_join_undo(self):
        a,aw,ar=await self.join()
        b,bw,br=await self.join()
        await self.state(a)
        await self.state(b)
        await self.edit(aw)
        sa=await self.ack(a,1)
        sb=await self.state(b,lambda x:len(x['items'])==1)
        self.assertTrue(sa['ack']['ok'])
        self.assertEqual(sa['items'],sb['items'])
        obj=sa['items'][0]
        self.assertEqual(obj['owner'],ar['id'])
        c,cw,cr=await self.join()
        self.assertEqual((await self.state(c))['items'],sa['items'])
        await self.edit(bw,op='undo',id=obj['id'])
        self.assertFalse((await self.ack(b,1))['ack']['ok'])
        await asyncio.sleep(.5)
        await self.edit(aw,2,op='undo',id=obj['id'])
        self.assertTrue((await self.ack(a,2))['ack']['ok'])
        self.assertEqual((await self.state(b,lambda x:x['revision']==2))['items'],[])
        self.assertEqual((await self.state(c,lambda x:x['revision']==2))['items'],[])
    async def test_map_isolation_and_owner_disconnect(self):
        a,aw,_=await self.join()
        b,bw,_=await self.join()
        c,cw,_=await self.join(OTHER)
        self.assertEqual((await self.state(c))['items'],[])
        await self.edit(aw)
        self.assertTrue((await self.ack(a,1))['ack']['ok'])
        await self.state(b,lambda x:len(x['items'])==1)
        self.assertEqual(self.room.objects.get(OTHER,{}),{})
        aw.close();await aw.wait_closed()
        self.assertEqual((await self.state(b,lambda x:x['revision']==2))['items'],[])
        bw.close();await bw.wait_closed();await asyncio.sleep(.1)
        self.assertNotIn(MAP,self.room.objects)
    async def test_legacy_compatibility(self):
        a,aw,_=await self.join()
        await self.state(a)
        b,bw,_=await self.join(cap=False)
        self.assertFalse((await self.state(a,lambda x:not x['ready']))['ready'])
        await self.edit(aw)
        self.assertFalse((await self.ack(a,1))['ack']['ok'])
        bw.close();await bw.wait_closed()
        self.assertTrue((await self.state(a,lambda x:x['ready']))['ready'])
        await asyncio.sleep(.5)
        await self.edit(aw,2)
        self.assertTrue((await self.ack(a,2))['ack']['ok'])
        _,_,reply=await self.join(cap=False,expect='error')
        self.assertIn('update required',reply['message'])
    async def test_validation_and_rate(self):
        a,aw,_=await self.join()
        await self.state(a)
        bad=[{'kind':'../../file'},{'position':[10001,0,0]},{'rotation':[0,0,0,0]},{'position':[True,0,0]}]
        for i,kw in enumerate(bad,1):
            await self.edit(aw,i,**kw)
            s=await self.ack(a,i)
            self.assertFalse(s['ack']['ok'])
            self.assertEqual(s['items'],[])
            await asyncio.sleep(.46)
        await self.edit(aw,5)
        self.assertTrue((await self.ack(a,5))['ack']['ok'])
        await self.edit(aw,6)
        self.assertFalse((await self.ack(a,6))['ack']['ok'])
    async def test_cap_and_all_kinds(self):
        a,aw,_=await self.join()
        await self.state(a)
        kinds=['box','rail_short','rail_long','tube_long','shotgun_long','spine_box']
        for i in range(12):
            await self.edit(aw,i+1,kind=kinds[i%6])
            self.assertTrue((await self.ack(a,i+1))['ack']['ok'])
            await asyncio.sleep(.46)
        await self.edit(aw,13)
        s=await self.ack(a,13)
        self.assertFalse(s['ack']['ok'])
        self.assertEqual(len(s['items']),12)
if __name__=='__main__':unittest.main()

"""Private relay development console. TLS mandatory for internet deployment."""
import argparse, asyncio, getpass, os, ssl
from room import Room,Client,map_hash
async def host(a):
    tls=None
    if a.cert or a.key:
        if not a.cert or not a.key:raise ValueError('Both TLS certificate and key are required')
        tls=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        tls.minimum_version=ssl.TLSVersion.TLSv1_2
        tls.load_cert_chain(a.cert,a.key)
    token=os.environ.get('JIBBERS_ROOM_CODE')
    if token and len(token)<24:raise ValueError('Room code must be at least 24 characters')
    if a.address not in ('127.0.0.1','::1') and not token:raise ValueError('Set a private room code before remote hosting')
    room=Room(a.map_hash or map_hash(a.map),token)
    address=await room.start(a.address,a.port,tls)
    print('Listening:',address, 'TLS:',bool(tls),flush=True)
    if not token:print('Temporary room code:',room.token,flush=True)
    async with room.server:await room.server.serve_forever()
async def join(a):
    tls=ssl.create_default_context(cafile=a.ca) if a.tls else None
    client=Client()
    await client.connect(a.address,a.port,getpass.getpass('Room code: '),a.map_hash or map_hash(a.map),a.name,tls)
    print('Connected. Synthetic position test; not a game rider.',flush=True)
    try:
        for i in range(100):
            peers=await client.update([float(i),0,0],[0,0,0,1])
            if i%10==0:print([(p['name'],p['pose']['position']) for p in peers],flush=True)
            await asyncio.sleep(.1)
    finally:await client.close()
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('mode',choices=['host','join'])
    maps=p.add_mutually_exclusive_group(required=True)
    maps.add_argument('--map',help='Path to original .jbrmap')
    maps.add_argument('--map-hash',help='SHA256 of original map; no map file required')
    p.add_argument('--address',default='127.0.0.1')
    p.add_argument('--port',type=int,default=47646);p.add_argument('--name',default='Rider')
    p.add_argument('--cert');p.add_argument('--key');p.add_argument('--tls',action='store_true');p.add_argument('--ca')
    a=p.parse_args()
    try:asyncio.run(host(a) if a.mode=='host' else join(a))
    except KeyboardInterrupt:pass

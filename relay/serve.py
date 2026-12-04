"""Dedicated map-scoped server, TLS mandatory."""
import asyncio, ssl, argparse
from pathlib import Path
from room import Room
ROOT=Path(__file__).resolve().parent
async def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--single-map',action='store_true',help='legacy fixed-map mode')
    args=parser.parse_args()
    digest=(ROOT/'map.sha256').read_text().strip() if args.single_map else None
    token=(ROOT/'room.code').read_text().strip()
    if not token.isascii() or len(token)<32:raise ValueError('Invalid room code configuration')
    tls=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.minimum_version=ssl.TLSVersion.TLSv1_2
    tls.load_cert_chain(ROOT/'server.crt',ROOT/'server.key')
    room=Room(digest,token)
    address=await room.start('0.0.0.0',47646,tls)
    print('Jibbers relay listening',address,flush=True)
    async with room.server:await room.server.serve_forever()
if __name__=='__main__':asyncio.run(main())

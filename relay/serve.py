import asyncio,json,ssl,re,os
from performance_report import Reports
from pathlib import Path
from room import Room
ROOT=Path(__file__).resolve().parent
async def main():
    hashes=json.loads((ROOT/'ticket-hashes.json').read_text())
    if not isinstance(hashes,list) or not 1<=len(hashes)<=32 or any(not isinstance(h,str) or not re.fullmatch('[a-f0-9]{64}',h) for h in hashes):raise ValueError('Invalid tester hashes')
    tls=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);tls.minimum_version=ssl.TLSVersion.TLSv1_2
    # Existing owner-controlled certificate valid for this VPS IP; do not copy private key off server.
    tls.load_cert_chain(ROOT.parent/'jibbers-relay/server.crt',ROOT.parent/'jibbers-relay/server.key')
    try:
        reports=Reports(os.environ.get('JIBBERS_PERFORMANCE_WEBHOOK'))
    except ValueError:
        print('Performance reporting disabled: invalid configuration',flush=True)
        reports=Reports()
    room=Room(ticket_hashes=hashes,allow_anonymous=True,performance_reports=reports)
    await room.start('0.0.0.0',47649,tls)
    print('Public multiplayer relay listening on 47649',flush=True)
    async with room.server:await room.server.serve_forever()
if __name__=='__main__':asyncio.run(main())

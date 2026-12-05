"""Reference decoder for negotiated manifest_cache=1 snapshots.
Only consumes ordered, complete snapshots from the current connection.
"""
from room import MANIFEST_FIELDS, MAX_PLAYERS

class ManifestDecoder:
    def __init__(self):
        self.cache={}
    def reset(self):
        self.cache.clear()
    def decode(self,msg):
        if msg.get("type")!="snapshot": raise ValueError("not a snapshot")
        rows=msg.get("players")
        if not isinstance(rows,list) or len(rows)>=MAX_PLAYERS: raise ValueError("bad membership")
        next_cache={}; result=[]
        for row in rows:
            ident=row["id"]
            if not isinstance(ident,str) or len(ident)!=12 or any(c not in "0123456789abcdef" for c in ident) or ident in next_cache:
                raise ValueError("bad identity")
            pose=row["pose"]
            if not isinstance(pose,dict) or any(k in pose for k in MANIFEST_FIELDS):
                raise ValueError("unexpected inline manifest")
            manifest=row.get("manifest",self.cache.get(ident))
            if not isinstance(manifest,dict) or any(k not in MANIFEST_FIELDS or not isinstance(v,str) for k,v in manifest.items()):
                raise ValueError("missing or invalid manifest")
            next_cache[ident]=dict(manifest)
            result.append({k:v for k,v in row.items() if k!="manifest"} | {"pose":pose|manifest})
        self.cache=next_cache
        return {"type":"snapshot","players":result}

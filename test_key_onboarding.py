import os,sys,io,tempfile,contextlib
from pathlib import Path
from urllib.error import HTTPError,URLError
from unittest.mock import patch
root=Path(__file__).resolve().parent
sys.path.insert(0,str(root/'jibbers-hub'))
import key_setup as k, launcher_profile as lp, portable_profile as pp
from support_codes import classify
class Opener:
    def __init__(self,result):self.result=result;self.calls=0
    def open(self,req,timeout):
        self.calls+=1
        assert req.full_url.startswith(k.API+'?') and timeout==12
        if isinstance(self.result,Exception):raise self.result
        return io.BytesIO(self.result)
for status,body in [('ok',b'{"data":[]}'),('network',b'{}'),('network',b'bad'),('network',b'x'*262145),('rejected',HTTPError('https://example.invalid',401,'',{},None)),('rejected',HTTPError('https://example.invalid',403,'',{},None)),('rate',HTTPError('https://example.invalid',429,'',{},None)),('network',URLError('offline'))]:
    assert k.validate('synthetic_key',Opener(body))==status
    print('PASS verification',status)
o=Opener(b'{}');assert k.validate('',o)=='format' and o.calls==0
assert k.validate('invalid key',o)=='format' and o.calls==0
print('PASS missing and malformed blocked')
assert classify(RuntimeError('Close Jibbers before activating mods, restoring, or launching another copy. Downloads are still available.'))[0]=='JMS-GAME-02'
with tempfile.TemporaryDirectory() as d:
    p=Path(d);runtime=p/'runtime';runtime.mkdir();(runtime/'Jibbers.exe').touch();state=p/'loadout.json';state.write_text('{"map":{"id":"stock","name":"Demo Map"}}')
    with patch.multiple(lp,STATE=state,RUNTIME=runtime,PROFILE=p,exclusive=contextlib.nullcontext),patch.object(lp,'require_closed',side_effect=RuntimeError('running')) as guard:
        pp.prepare();guard.assert_not_called()
        state.unlink()
        try:pp.prepare()
        except RuntimeError as e:assert str(e)=='running'
        else:raise AssertionError('fresh profile bypassed guard')
        guard.assert_called_once()
print('PASS existing profile allowed, new profile remains guarded')

import ipaddress,json,re
from pathlib import Path

def private_endpoint(path,default_host,default_port,default_pin):
    path=Path(path)
    if not path.exists():return dict(host=default_host,port=default_port,pin=default_pin,no_code=False)
    if path.stat().st_size>4096:raise ValueError("Oversized test endpoint")
    r=json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(r,dict) or r.get("protocol")!="jibbers-private-game-test-v1" or r.get("no_code") is not True:raise ValueError("Invalid private test endpoint")
    host=r.get("host");port=r.get("port");pin=r.get("pin")
    if not isinstance(host,str) or not isinstance(pin,str) or not re.fullmatch("[a-fA-F0-9]{64}",pin) or type(port) is not int or not 1<=port<=65535:raise ValueError("Invalid private test endpoint")
    ip=ipaddress.IPv4Address(host)
    if str(ip)!=host or not any(ip in ipaddress.ip_network(n) for n in ("127.0.0.0/8","10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","100.64.0.0/10")):raise ValueError("Invalid private test endpoint")
    return dict(host=host,port=port,pin=pin.upper(),no_code=True)

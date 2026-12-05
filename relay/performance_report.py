"""Opt-in performance summaries. No client-controlled URLs, raw logs or user identifiers."""
import asyncio
import json
import math
import os
import re
import time
import urllib.request
import urllib.parse
import uuid
from collections import OrderedDict, deque

TEXT = {"client": 32, "cpu": 100, "gpu": 100}
INT = {"ram_mb": (0, 4194304), "vram_mb": (0, 4194304), "width": (1, 32768),
       "height": (1, 32768), "working_mb": (0, 4194304), "frames": (10, 4096), "peers": (0, 8)}
NUM = {"seconds": (2, 30), "fps": (0, 20000), "low1_fps": (0, 20000),
       "p99_ms": (0, 10000), "plugin_ms": (0, 10000), "mp_ms": (0, 10000), "wardrobe_ms": (0, 10000)}
BOOL = {"multiplayer", "potato", "experimental_clothing"}
FIELDS = set(TEXT) | set(INT) | set(NUM) | BOOL | {"map_id"}


def validate(report):
    if not isinstance(report, dict) or set(report) != FIELDS:
        raise ValueError("invalid report fields")
    for k, size in TEXT.items():
        if not isinstance(report[k], str) or not re.fullmatch(r"[A-Za-z0-9 ()+.,_/\[\]-]{1,%d}" % size, report[k]):
            raise ValueError("invalid report text")
    if not isinstance(report["map_id"], str) or not re.fullmatch(r"stock|unknown|[1-9][0-9]{0,15}", report["map_id"]):
        raise ValueError("invalid map id")
    for k, (lo, hi) in INT.items():
        if type(report[k]) is not int or not lo <= report[k] <= hi:
            raise ValueError("invalid report integer")
    for k, (lo, hi) in NUM.items():
        if type(report[k]) not in (float, int) or not lo <= report[k] <= hi or not math.isfinite(report[k]):
            raise ValueError("invalid report measurement")
    if any(type(report[k]) is not bool for k in BOOL):
        raise ValueError("invalid report flag")
    return report


def payload(report, ident):
    r = validate(report)
    lines = [
        f"**Jibbers performance report {ident}**",
        f"Version {r['client']} | Map {r['map_id']} | {r['seconds']}s / {r['frames']} frames",
        f"CPU: {r['cpu']} | GPU: {r['gpu']}",
        f"RAM: {r['ram_mb']} MB | VRAM: {r['vram_mb']} MB | Game RAM: {r['working_mb']} MB",
        f"Resolution: {r['width']}x{r['height']}",
        f"Average FPS: {r['fps']} | 1% low FPS: {r['low1_fps']} | P99: {r['p99_ms']} ms",
        f"Main-thread plugin ticks: {r['plugin_ms']} ms | MP: {r['mp_ms']} ms | Wardrobe: {r['wardrobe_ms']} ms",
        f"Multiplayer: {r['multiplayer']} | Other riders: {r['peers']} | Potato: {r['potato']} | Experimental clothing: {r['experimental_clothing']}",
        "Timing is sampled during riding; client-reported, not a full CPU/GPU profiler."
    ]
    return {"content": "\n".join(lines), "allowed_mentions": {"parse": []}}


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def webhook_url(value):
    if not value:
        return None
    u = urllib.parse.urlsplit(value)
    if u.scheme != "https" or u.netloc != "discord.com" or u.query or u.fragment or not re.fullmatch(r"/api/webhooks/[0-9]{15,25}/[A-Za-z0-9_-]{40,150}", u.path):
        raise ValueError("invalid performance webhook configuration")
    return value + "?wait=true"


def post(url, data):
    req = urllib.request.Request(url, data=json.dumps(data, allow_nan=False).encode(),
                                 headers={"Content-Type": "application/json", "User-Agent": "JibbersModStudio/Performance"}, method="POST")
    with urllib.request.build_opener(NoRedirect).open(req, timeout=5) as response:
        if response.status != 200:
            return False
        result = json.loads(response.read(65536))
        return isinstance(result, dict) and isinstance(result.get("id"), str)


class Reports:
    def __init__(self, url=None, sender=post, clock=time.monotonic):
        self.url = webhook_url(url)
        self.sender = sender
        self.clock = clock
        self.last = OrderedDict()
        self.global_times = deque()
        self.inflight = 0

    async def submit(self, ip, report):
        if not self.url:
            return "performance-report-unavailable"
        try:
            validate(report)
        except ValueError:
            return "performance-report-invalid"
        now = self.clock()
        while self.global_times and now - self.global_times[0] >= 60:
            self.global_times.popleft()
        while self.last and now - next(iter(self.last.values())) >= 60:
            self.last.popitem(last=False)
        if ip in self.last or len(self.global_times) >= 6 or self.inflight >= 2:
            return "performance-report-rate"
        self.last[ip] = now
        self.global_times.append(now)
        self.inflight += 1
        try:
            ok = await asyncio.to_thread(self.sender, self.url, payload(report, uuid.uuid4().hex[:8]))
            return "performance-report-ok" if ok else "performance-report-unavailable"
        except Exception:
            # Never expose the webhook URL or token in relay logs or client errors.
            return "performance-report-unavailable"
        finally:
            self.inflight -= 1

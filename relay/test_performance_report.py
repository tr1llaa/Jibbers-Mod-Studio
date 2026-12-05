import asyncio
import json
import unittest
from performance_report import Reports, payload, validate, webhook_url
from room import Room, send, receive

URL = "https://discord.com/api/webhooks/" + "1"*18 + "/" + "a"*68

def sample():
    return dict(client="0.4.27", map_id="stock", cpu="Intel Core i5", gpu="NVIDIA RTX 4070",
                ram_mb=16384, vram_mb=12288, width=1920, height=1080, working_mb=5000,
                frames=1000, seconds=15.0, fps=66.67, low1_fps=22.5, p99_ms=40,
                plugin_ms=2.1, mp_ms=1.4, wardrobe_ms=.4, multiplayer=True, peers=2,
                potato=False, experimental_clothing=False)


class PerformanceReports(unittest.IsolatedAsyncioTestCase):
    def test_schema_and_discord_mentions(self):
        r = sample()
        self.assertEqual(validate(r), r)
        self.assertEqual(payload(r, "abc")["allowed_mentions"], {"parse": []})
        for key, val in [("fps", float("nan")), ("fps", -1), ("frames", True),
                         ("cpu", "@everyone"), ("map_id", "some/path"), ("ram_mb", 1e99)]:
            with self.subTest(key=key):
                with self.assertRaises(ValueError): validate(dict(r, **{key: val}))
        with self.assertRaises(ValueError): validate(dict(r, api_key="private"))
        with self.assertRaises(ValueError): validate(dict(r, logs="raw logs"))
        self.assertEqual(webhook_url(URL), URL+"?wait=true")
        for u in ["http://discord.com/api/webhooks/123/a", URL.replace("discord.com", "example.com"),
                  URL+"?wait=true", URL+"#fragment", URL.replace("discord.com", "discord.com@evil.com")]:
            with self.assertRaises(ValueError): webhook_url(u)

    async def test_disabled_and_failed_delivery(self):
        self.assertEqual(await Reports().submit("a", sample()), "performance-report-unavailable")
        self.assertEqual(await Reports(URL, sender=lambda *_: False).submit("a", sample()), "performance-report-unavailable")
        def fail(*_): raise OSError("secret should never reach client")
        self.assertEqual(await Reports(URL, sender=fail).submit("a", sample()), "performance-report-unavailable")

    async def test_cooldown_and_global_rate(self):
        sent=[];now=[1.]
        reports=Reports(URL, sender=lambda u,d: sent.append(d) or True, clock=lambda:now[0])
        self.assertEqual(await reports.submit("a", dict(sample(), cpu="@everyone")), "performance-report-invalid")
        self.assertEqual(await reports.submit("a", sample()), "performance-report-ok")
        self.assertEqual(await reports.submit("a", sample()), "performance-report-rate")
        for i in range(5): self.assertEqual(await reports.submit(str(i), sample()), "performance-report-ok")
        self.assertEqual(await reports.submit("b", sample()), "performance-report-rate")
        self.assertEqual(len(sent), 6)
        now[0]+=61
        self.assertEqual(await reports.submit("b", sample()), "performance-report-ok")
        self.assertNotIn(URL, json.dumps(sent))

    async def test_room_protocol_roundtrip(self):
        sent=[]
        room=Room(allow_anonymous=True, performance_reports=Reports(URL, sender=lambda u,d: sent.append(d) or True))
        host,port=await room.start()
        try:
            async def request(msg):
                r,w=await asyncio.open_connection(host,port)
                try:
                    await send(w,msg)
                    return await receive(r)
                finally:w.close();await w.wait_closed()
            self.assertEqual(await request(dict(type="performance-report",version=1,report=sample())), {"type":"performance-report-ok"})
            self.assertEqual(await request(dict(type="performance-report",version=1,report=sample())), {"type":"performance-report-rate"})
            self.assertEqual(await request(dict(type="sessions",version=1)), {"type":"sessions","rooms":[]})
            self.assertEqual(len(sent),1)
            self.assertEqual(len(room.players),0)
        finally:
            room.server.close();await room.server.wait_closed()

if __name__ == "__main__":
    unittest.main()

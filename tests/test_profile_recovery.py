"""Recovery regression checks using a disposable profile, never the active game."""
import errno
import importlib.util
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest.mock import patch

HUB = Path(__file__).resolve().parents[1] / "jibbers-hub"
sys.path.insert(0, str(HUB))
from support_codes import classify


class ProfileRecoveryTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        spec = importlib.util.spec_from_file_location("profile_recovery_test", HUB / "launcher_profile.py")
        self.p = importlib.util.module_from_spec(spec)
        with patch.dict(os.environ, {"JIBBERS_STUDIO_HOME": self.tmp.name}):
            spec.loader.exec_module(self.p)
        p = self.p
        self.snap = p.PROFILE / "baseline"
        self.snap.mkdir(parents=True)
        p.DATA.mkdir(parents=True)
        for n in p.ALL:
            (self.snap / n).write_bytes(("baseline-" + n).encode())
            (p.DATA / n).write_bytes(b"modified")
        p.atomic(self.snap / "hashes.json", {n: p.sha(self.snap / n) for n in p.ALL})
        self.pending = {"operation": "activate", "id": 123}
        p.atomic(p.PENDING, self.pending)
        p.atomic(p.STATE, {"map": {"id": "123", "name": "Test"}})
        guard = patch.object(p, "require_closed")
        guard.start()
        self.addCleanup(guard.stop)

    def assert_pending_unchanged(self):
        p = self.p
        self.assertEqual(p.read(p.PENDING), self.pending)
        self.assertTrue(all((p.DATA / n).read_bytes() == b"modified" for n in p.ALL))
        self.assertEqual(p.read(p.STATE)["map"]["id"], "123")

    def test_low_space_refuses_without_mutation(self):
        p = self.p
        with patch.object(p.shutil, "disk_usage", return_value=types.SimpleNamespace(free=0)):
            with self.assertRaises(OSError) as raised:
                p.reset()
        self.assertEqual(raised.exception.errno, errno.ENOSPC)
        self.assertEqual(classify(raised.exception)[0], "JMS-DISK-01")
        self.assert_pending_unchanged()

    def test_recovery_restores_verified_files_and_preserves_journal(self):
        p = self.p
        p.reset()
        self.assertFalse(p.PENDING.exists())
        self.assertEqual(p.read(p.STATE), p.initial())
        for n in p.ALL:
            self.assertEqual(p.sha(p.DATA / n), p.sha(self.snap / n))
        self.assertEqual([p.read(f) for f in (p.PROFILE / "recovery-journals").glob("*.json")], [self.pending])
        second = {"operation": "activate", "id": 456}
        p.atomic(p.PENDING, second)
        p.reset()
        self.assertCountEqual([p.read(f) for f in (p.PROFILE / "recovery-journals").glob("*.json")], [self.pending, second])

    def test_corrupt_baseline_refused(self):
        (self.snap / self.p.ALL[0]).write_bytes(b"corrupt")
        with self.assertRaisesRegex(RuntimeError, "Baseline verification failed"):
            self.p.reset()
        self.assert_pending_unchanged()

    def test_failed_restore_leaves_recoverable_pending_marker(self):
        p = self.p
        original_copy = p.copy_verified
        def fail_runtime(src, dst):
            if dst.parent == p.DATA:
                raise OSError(errno.ENOSPC, "simulated full disk")
            return original_copy(src, dst)
        with patch.object(p, "copy_verified", side_effect=fail_runtime):
            with self.assertRaises(OSError):
                p.reset()
        self.assertEqual(p.read(p.PENDING), {"operation": "restore"})
        self.assertEqual([p.read(f) for f in (p.PROFILE / "recovery-journals").glob("*.json")], [self.pending])
        p.reset()
        self.assertFalse(p.PENDING.exists())
        self.assertTrue(all(p.sha(p.DATA / n) == p.sha(self.snap / n) for n in p.ALL))


if __name__ == "__main__":
    unittest.main()

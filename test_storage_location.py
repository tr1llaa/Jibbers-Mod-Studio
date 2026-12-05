import os,sys,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).parent/'jibbers-hub'))
import storage_location as s

class StorageTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory(prefix='jms-storage-test-')
        self.root=Path(self.tmp.name)
        self.home=self.root/'legacy data';self.home.mkdir()
        (self.home/'profile/runtime').mkdir(parents=True)
        (self.home/'profile/runtime/Jibbers.exe').write_bytes(b'fixture only')
        (self.home/'profile/loadout.json').write_text('{}')
        (self.home/'library').mkdir()
        (self.home/'library/save.dat').write_bytes(b'preserved')
        self.parent=self.root/'target';self.parent.mkdir()
        self.parent2=self.root/'target2';self.parent2.mkdir()
        self.p=patch.object(s,'game_running',return_value=False);self.p.start()
    def tearDown(self):
        self.p.stop()
        # Never follow fixture compatibility junctions during test cleanup.
        for p in (self.home,self.parent/s.FOLDER,self.parent2/s.FOLDER):
            if os.path.lexists(p) and s.reparse(p):p.rmdir()
        self.tmp.cleanup()
    def move(self):return s.relocate(self.home,self.parent,lambda _:None)
    def original(self):
        self.assertFalse(s.reparse(self.home))
        self.assertEqual((self.home/'library/save.dat').read_bytes(),b'preserved')
    def test_move_repeat(self):
        d,_=self.move();self.assertEqual(s.physical(self.home),d)
        self.assertEqual((self.home/'library/save.dat').read_bytes(),b'preserved')
        d2,_=s.relocate(self.home,self.parent2,lambda _:None)
        self.assertEqual(s.physical(self.home),d2);self.assertEqual(s.physical(d),d2)
        self.assertEqual((d/'library/save.dat').read_bytes(),b'preserved')
    def test_running_game(self):
        with patch.object(s,'game_running',return_value=True):
            with self.assertRaisesRegex(RuntimeError,'Close Jibbers'):self.move()
        self.original()
    def test_existing_destination(self):
        d=self.parent/s.FOLDER;d.mkdir();(d/'keep').write_text('untouched')
        with self.assertRaises(ValueError):self.move()
        self.original();self.assertEqual((d/'keep').read_text(),'untouched')
    def test_pending(self):
        (self.home/'profile/pending.json').write_text('{}')
        with self.assertRaisesRegex(RuntimeError,'interrupted'):self.move()
        self.original()
    def test_insufficient_space(self):
        with patch.object(s.shutil,'disk_usage',return_value=s.shutil._ntuple_diskusage(1,1,0)):
            with self.assertRaisesRegex(RuntimeError,'free space'):self.move()
        self.original()
    def test_copy_failure(self):
        with patch.object(s.shutil,'copy2',side_effect=OSError('copy failed')):
            with self.assertRaisesRegex(OSError,'copy failed'):self.move()
        self.original();self.assertFalse((self.parent/s.FOLDER).exists())
        self.assertFalse(list(self.parent.glob('*.moving-*')))
    def test_switch_failure(self):
        with patch.object(s,'junction',side_effect=RuntimeError('switch failed')):
            with self.assertRaisesRegex(RuntimeError,'switch failed'):self.move()
        self.original();self.assertFalse((self.parent/s.FOLDER).exists())
    def test_nested_target(self):
        with self.assertRaises(ValueError):s.destination(self.home,self.home/'library')
    def test_linked_child(self):
        s.junction(self.home/'unexpected link',self.parent)
        try:
            with self.assertRaisesRegex(RuntimeError,'Linked directory'):self.move()
            self.original()
        finally:(self.home/'unexpected link').rmdir()
if __name__=='__main__':unittest.main(verbosity=2)

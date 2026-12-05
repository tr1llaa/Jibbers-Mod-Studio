"""Non-mutating smoke test for the installed toolchain and converted scripts."""
import tempfile, sys, os
from pathlib import Path
root=Path(__file__).resolve().parent
sys.path.insert(0,str(root/'jibbers-hub'))
import tkinter, UnityPy, numpy, PIL
import launcher_profile as lp, launcher_library as ll, launcher_gear as lg
import launcher_maps as lm, launcher_toggle, portable_profile, ingame_menu_bridge, modio_default
assert lp.HOME.resolve()==Path(os.environ['JIBBERS_STUDIO_HOME']).resolve()
assert ll.cache_root().resolve()==(lp.HOME/'library').resolve()
assert all(k in lg._SLOTS for k in ('board','helmet','pants','skis','mittens'))
with tempfile.TemporaryDirectory() as tmp:
    scripts=lm._materialize_scripts(Path(tmp)/'scripts')
    assert len(scripts)==7
    for p in scripts.values():compile(p.read_bytes(),str(p),'exec')
assert (root/'loader/BepInEx/plugins/JibbersModMenu.dll').is_file()
import session_browser
assert (root/'jibbers-hub/relay.crt').is_file()
print('PORTABLE_SELFTEST_OK')

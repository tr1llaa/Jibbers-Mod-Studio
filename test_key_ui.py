import sys,tkinter as tk
from pathlib import Path
from tkinter import ttk
from unittest.mock import patch
from PIL import ImageGrab
sys.path.insert(0,str(Path(__file__).parent/'jibbers-hub'))
import key_setup as k
r=tk.Tk();r.withdraw()
def descendants(w):
    for c in w.winfo_children():
        yield c
        yield from descendants(c)
def find(cls,text=None):
    return next(c for c in descendants(r) if isinstance(c,cls) and (text is None or c.cget('text')==text))
def screenshot():
    w=find(tk.Toplevel);w.update_idletasks()
    x,y=w.winfo_rootx(),w.winfo_rooty()
    ImageGrab.grab(bbox=(x,y,x+w.winfo_width(),y+w.winfo_height())).save(Path(__file__).parent/'key-onboarding-preview.png')
def invalid():
    find(ttk.Button,'Verify and continue').invoke()
def check_invalid():
    assert find(ttk.Entry).cget('show')=='*'
    assert any(isinstance(c,tk.Label) and 'Enter your personal API key' in str(c.cget('text')) for c in descendants(r))
    find(ttk.Button,'Exit launcher').invoke()
r.after(350,screenshot);r.after(500,invalid);r.after(1000,check_invalid)
assert not k.setup(r)
print('PASS required gate, masked entry, no blank bypass and exit')
def valid():
    find(ttk.Entry).insert(0,'synthetic_test_key')
    find(ttk.Button,'Verify and continue').invoke()
with patch.object(k,'validate',return_value='ok'),patch.object(k.credentials,'save_default') as save:
    r.after(300,valid)
    assert k.setup(r)
    save.assert_called_once_with('synthetic_test_key')
print('PASS validated key saves before continuation')
with patch.object(k,'validate',return_value='ok'),patch.object(k.credentials,'save_default') as save:
    assert k.setup(r,existing='synthetic_existing_key')
    save.assert_not_called()
print('PASS existing key proceeds without rewriting')
r.destroy()

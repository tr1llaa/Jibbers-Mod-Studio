import os,sys,runpy,time
from pathlib import Path
root=Path(__file__).parent
sys.path.insert(0,str(root/'jibbers-hub'))
import tkinter as tk
import launcher_profile as profile,session_browser as browser
# UI-only smoke: no game activation, no relay connection, no credentials modified.
profile.prepare=lambda log:None
browser.maps=lambda refresh=False:[{'id':'stock','name':'Demo Map','downloaded':True}]+[dict(x,downloaded=True) for x in __import__('launcher_library').library() if 'map' in [t.casefold() for t in x['tags']]]
browser.sessions=lambda:[]
mod=runpy.run_path(str(root/'jibbers-hub/launcher.pyw'))
r=tk.Tk();app=mod['Launcher'](r)
out=Path(os.environ['JIBBERS_STUDIO_HOME'])/'work'/'launcher-visual';out.mkdir(parents=True,exist_ok=True)
def smoke():
    if app.busy:r.after(200,smoke);return
    assert app.selected_map() is not None
    assert app.map_items
    from PIL import ImageGrab
    for page in ('Overview','Mountains','Multiplayer','Settings'):
        app.layout.show(page,False);r.update_idletasks();r.update()
        assert app.layout.pages[page].winfo_ismapped()
        x,y=r.winfo_rootx(),r.winfo_rooty()
        ImageGrab.grab(bbox=(x,y,x+r.winfo_width(),y+r.winfo_height())).save(out/(page+'.png'))
    app.layout.show('Mountains',False);app.query.set('Demo');r.update()
    assert len(app.map_tree.get_children())==1
    app.query.set('');r.update();app.layout.show('Overview',False)
    print('LAUNCHER_UI_SMOKE_OK',len(app.map_items),flush=True)
    r.after(500,r.destroy)
r.after(300,smoke);r.mainloop()

"""Desktop widget behavior and compact window smoke, isolated local test data only."""
import os,sys,runpy,tkinter as tk
from pathlib import Path
from tkinter import ttk
from unittest.mock import patch
from PIL import ImageGrab
root=Path(__file__).parent
sys.path.insert(0,str(root/'jibbers-hub'))
import launcher_profile as profile,session_browser as browser
profile.prepare=lambda log:None
browser.maps=lambda refresh=False:[{'id':'stock','name':'Demo Map','downloaded':True}]
browser.sessions=lambda:[]
mod=runpy.run_path(str(root/'jibbers-hub/launcher.pyw'))
r=tk.Tk();app=mod['Launcher'](r);out=Path(os.environ['JIBBERS_STUDIO_HOME'])/'work/ui-polish';out.mkdir(parents=True,exist_ok=True)
errors=[]
def fail(typ,exc,tb):errors.append(str(exc));r.quit()
r.report_callback_exception=fail
def shot(w,name):
    w.update_idletasks();w.update();x,y=w.winfo_rootx(),w.winfo_rooty()
    ImageGrab.grab(bbox=(x,y,x+w.winfo_width(),y+w.winfo_height())).save(out/(name+'.png'))
def compact():
    if app.busy:r.after(100,compact);return
    assert app.selected_map()
    r.geometry('970x680');r.update()
    for name in ('Overview','Mountains','Multiplayer','Settings'):
        app.layout.show(name,False);r.update()
        assert app.layout.pages[name].winfo_ismapped()
        assert app.layout.status.winfo_ismapped() and app.layout.status.winfo_height()>15
        assert app.layout.status.winfo_rooty()+app.layout.status.winfo_height()<=r.winfo_rooty()+r.winfo_height()
        shot(r,name+'-compact')
    app.layout.show('Mountains',False);app.query.set('zz_no_match');r.update()
    assert not app.selected_map() and app.layout.map_play.instate(['disabled'])
    app.query.set('');r.update();assert app.selected_map() and app.layout.map_play.instate(['!disabled'])
    app.layout.show('Multiplayer',True);r.after(200,rooms)
def rooms():
    if app.busy:r.after(100,rooms);return
    assert 'No active sessions' in app.layout.room_state.cget('text')
    assert app.layout.room_join.instate(['disabled'])
    shot(r,'empty-sessions')
    report={'code':'JMS-GAME-02','title':'Jibbers is already running','stage':'Launch solo','incident':'synthetic','fix':'Close the game before launching another copy. You can still browse content.','version':'0.4.24','time':'test'}
    with patch.object(mod['diagnostics'],'format_report',return_value='Synthetic report; no personal data.'):
        app.show_error(report)
    w=next(c for c in r.winfo_children() if isinstance(c,tk.Toplevel));shot(w,'support')
    def widgets(p):
        for c in p.winfo_children():
            yield c
            yield from widgets(c)
    b=next(x for x in widgets(w) if isinstance(x,ttk.Button) and x.cget('text')=='Technical details');b.invoke();r.update();assert b.cget('text')=='Hide details';shot(w,'support-expanded');b.invoke();assert b.cget('text')=='Technical details';w.destroy()
    report['code']='JMS-PROFILE-01';report['title']='Restore starting loadout'
    with patch.object(mod['diagnostics'],'format_report',return_value='Synthetic recovery report.'):
        app.show_error(report)
    w=next(c for c in r.winfo_children() if isinstance(c,tk.Toplevel));r.update();assert any(isinstance(x,ttk.Button) and x.cget('text')=='Restore starting loadout' for x in widgets(w));shot(w,'recovery');w.destroy()
    print('PASS compact pages, empty states, selection guards, recovery and support disclosure',flush=True);r.quit()
r.after(200,compact);r.mainloop();r.destroy();assert not errors,errors

"""Required personal mod.io setup; no secrets in logs, URLs displayed or exceptions."""
import json, queue, threading, tkinter as tk, webbrowser
from tkinter import ttk
from urllib import request,parse,error
import modio_default as credentials
ACCESS='https://mod.io/me/access'
DOCS='https://docs.mod.io/restapi/introduction'
API='https://g-14229.modapi.io/v1/games/14229/mods'
class NoRedirect(request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):return None
def validate(key,opener=None):
    try:key=credentials._validate(key)
    except ValueError:return 'format'
    try:
        req=request.Request(API+'?'+parse.urlencode({'api_key':key,'_limit':1}),headers={'Accept':'application/json','User-Agent':'Jibbers Mod Studio'})
        with (opener or request.build_opener(NoRedirect())).open(req,timeout=12) as response:
            raw=response.read(262145)
        if len(raw)>262144:return 'network'
        data=json.loads(raw)
        return 'ok' if isinstance(data,dict) and isinstance(data.get('data'),list) else 'network'
    except error.HTTPError as e:
        code=e.code;e.close()
        return 'rejected' if code in (400,401,403) else 'rate' if code==429 else 'network'
    except (OSError,ValueError):return 'network'
MESSAGES={'format':'Enter your personal API key (not your password or OAuth token).','rejected':'mod.io rejected this key. Copy or generate a personal API key and try again.','rate':'mod.io is rate limiting requests. Wait briefly and retry.','network':'Could not verify with mod.io. Check your internet connection and retry.','storage':'Windows could not save your key securely. Retry or contact support.'}
def setup(root,required=True,existing=None):
    from launcher_layout import style,frame,label,card,BG,SURFACE,MUTED,LAVENDER
    w=tk.Toplevel(root);style(w);w.title('Jibbers Mod Studio | Connect mod.io');w.geometry('650x610');w.minsize(620,590)
    if root.winfo_viewable():w.transient(root)
    w.grab_set()
    body=frame(w);body.pack(fill='both',expand=True,padx=28,pady=22)
    label(body,'JIBBERS  /  MOD STUDIO',11,True,LAVENDER).pack(anchor='w')
    label(body,'Connect mod.io',25,True).pack(anchor='w',pady=(8,4))
    label(body,'A personal API key is required to use Mod Studio.',11,color=MUTED).pack(anchor='w',pady=(0,14))
    steps=card(body);steps.pack(fill='x')
    for n,s in [('01','Open the mod.io API Access page below.'),('02','Sign in or create a free mod.io account.'),('03','Accept the API terms if prompted. Find or generate your personal API key.'),('04','Copy the API key and paste it into the box below.')]:
        row=frame(steps,SURFACE);row.pack(fill='x',padx=14,pady=7)
        label(row,n,11,True,LAVENDER,SURFACE).pack(side='left',padx=(0,12))
        label(row,s,10,bg=SURFACE,wraplength=490,justify='left').pack(side='left',fill='x')
    links=frame(body);links.pack(fill='x',pady=12)
    ttk.Button(links,text='Open mod.io API Access',style='Accent.TButton',command=lambda:webbrowser.open(ACCESS)).pack(side='left')
    ttk.Button(links,text='Official API guide',command=lambda:webbrowser.open(DOCS)).pack(side='left',padx=8)
    label(body,'PERSONAL API KEY',10,True,MUTED).pack(anchor='w')
    entry=ttk.Entry(body,show='*');entry.pack(fill='x',pady=(5,8))
    label(body,'Your key is encrypted locally using Windows DPAPI. Never share it with support.',9,color=MUTED,wraplength=560,justify='left').pack(anchor='w')
    status=tk.StringVar(value='Paste your key to continue.')
    label(body,'',10,color=LAVENDER,textvariable=status,wraplength=560,justify='left').pack(anchor='w',pady=(10,8))
    buttons=frame(body);buttons.pack(side='bottom',fill='x')
    result=[False];busy=[False];events=queue.Queue();closed=[False]
    def cancel():
        closed[0]=True;entry.state(['!disabled']);entry.delete(0,'end');w.destroy()
    def submit(value=None,stored=False):
        if busy[0]:return
        key=value if value is not None else entry.get() or existing or ''
        stored=stored or bool(existing and key==existing)
        busy[0]=True;save.state(['disabled']);entry.state(['disabled']);status.set('Verifying access with mod.io...')
        def work():
            outcome=validate(key)
            events.put((outcome,key,stored))
        threading.Thread(target=work,daemon=True).start()
    def poll():
        try:outcome,key,stored=events.get_nowait()
        except queue.Empty:w.after(100,poll);return
        busy[0]=False
        if outcome=='ok' and not stored:
            try:credentials.save_default(key)
            except Exception:outcome='storage'
        if outcome=='ok':
            result[0]=True;cancel();return
        status.set(MESSAGES[outcome]);entry.state(['!disabled']);save.state(['!disabled']);entry.focus_set();w.deiconify()
        w.after(100,poll)
    ttk.Button(buttons,text='Exit launcher' if required else 'Cancel',command=cancel).pack(side='left')
    save=ttk.Button(buttons,text='Verify and continue' if required else 'Verify and save',style='Accent.TButton',command=submit);save.pack(side='right')
    w.protocol('WM_DELETE_WINDOW',cancel);entry.bind('<Return>',lambda _:submit())
    if existing:submit(existing,stored=True)
    else:entry.focus_set()
    w.after(100,poll);root.wait_window(w)
    return result[0]

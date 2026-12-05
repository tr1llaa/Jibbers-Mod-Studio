"""Map and multiplayer session launcher. Cosmetics are managed in-game."""
import os,sys,threading,queue
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pylibs'))
import tkinter as tk
from tkinter import ttk,messagebox,simpledialog,filedialog
import launcher_profile as profile
import session_browser as browser
import modio_default,diagnostics
class Launcher:
    def __init__(self,root):
        self.r=root;self.last_error=None;self.menu_watch=None;self.busy=False;self.events=queue.Queue();self.maps={};self.rooms={};self.buttons=[]
        self.status=tk.StringVar(value='Preparing game profile...');self.active=tk.StringVar()
        self.map_items=[]
        from launcher_layout import HybridLayout
        self.layout=HybridLayout(self)
        root.protocol('WM_DELETE_WINDOW',self.close)
        root.report_callback_exception=self.callback_error;root.after(100,self.drain);self.job(lambda:profile.prepare(self.log),lambda _:self.reload_maps(),stage='Prepare game profile')
    def tree(self,parent,columns):
        frame=ttk.Frame(parent);frame.pack(fill='both',expand=True)
        tree=ttk.Treeview(frame,columns=[c[0] for c in columns],show='headings',selectmode='browse',height=7)
        bar=ttk.Scrollbar(frame,command=tree.yview);tree.configure(yscrollcommand=bar.set)
        bar.pack(side='right',fill='y');tree.pack(fill='both',expand=True)
        for key,title,width in columns:tree.heading(key,text=title);tree.column(key,width=width)
        return tree
    def button(self,parent,label,fn,primary=False):
        b=ttk.Button(parent,text=label,command=fn,style='Accent.TButton' if primary else 'TButton');self.buttons.append(b);return b
    def log(self,msg):
        diagnostics.note(msg);self.events.put(('log',diagnostics.sanitize(msg)))
    def job(self,fn,done=None,stage='Launcher operation'):
        if self.busy:return
        if stage.startswith(('Launch solo','Start multiplayer','Join multiplayer')):
            self.menu_watch=None
            self.menu_before=self.menu_log_stamp()
        self.busy=True;self.status.set('Working: '+stage);diagnostics.note('BEGIN '+stage)
        for b in self.buttons:b.state(['disabled'])
        def work():
            try:
                result=fn();diagnostics.note('COMPLETE '+stage);self.events.put(('done',result,done))
            except Exception as e:self.events.put(('error',diagnostics.error_report(e,stage)))
        threading.Thread(target=work,daemon=False).start()
    def drain(self):
        while not self.events.empty():
            e=self.events.get()
            if e[0]=='log':self.status.set(e[1]);continue
            self.busy=False
            for b in self.buttons:b.state(['!disabled'])
            if e[0]=='error':self.show_error(e[1])
            else:
                if isinstance(e[1],str):self.status.set(e[1])
                if e[2]:e[2](e[1])
            if profile.STATE.is_file():self.active.set('Installed mountain: '+profile.read(profile.STATE)['map']['name'])
        self.r.after(100,self.drain)
    def menu_log_stamp(self):
        p=profile.RUNTIME/'BepInEx/LogOutput.log'
        try:
            st=p.stat();return (st.st_mtime_ns,st.st_size)
        except OSError:return None
    def begin_menu_watch(self):
        import time
        if self.menu_watch is not None:return
        self.menu_watch=time.monotonic()+150
        self.r.after(2000,self.check_menu_health)
    def check_menu_health(self):
        import time
        if self.menu_watch is None:return
        path=profile.RUNTIME/'BepInEx/LogOutput.log'
        try:
            stamp=self.menu_log_stamp()
            if stamp is not None and stamp!=getattr(self,'menu_before',None):
                log=diagnostics.tail(path,256*1024);health=diagnostics.menu_health(log)
                if health and health.startswith('Game menu failed'):
                    self.menu_watch=None;self.show_error(diagnostics.error_report(RuntimeError(health),'In-game menu startup',log[-16000:]));return
                if health=='ready':
                    self.menu_watch=None;diagnostics.note('Menu health: '+health);return
            if time.monotonic()>=self.menu_watch:
                self.menu_watch=None;diagnostics.note('Menu health not confirmed within 150s; use Settings > Export diagnostics if F8 is missing.');return
        except OSError as exc:diagnostics.note('Menu health log unavailable: '+str(exc))
        self.r.after(2000,self.check_menu_health)
    def callback_error(self,typ,exc,tb):
        import traceback
        self.show_error(diagnostics.error_report(exc,'Launcher interface',''.join(traceback.format_exception(typ,exc,tb))))
    def show_error(self,report):
        self.last_error=report;self.status.set(report['code']+': '+report['title'])
        w=tk.Toplevel(self.r);w.title('Mod Studio - '+report['code']);w.transient(self.r);w.geometry('760x510');w.minsize(540,420)
        ttk.Label(w,text=report['title'],font=('Segoe UI',16,'bold'),wraplength=690).pack(anchor='w',padx=16,pady=(14,4))
        ttk.Label(w,text=report['code']+'  |  Incident '+report['incident']+'  |  '+report['stage']).pack(anchor='w',padx=16)
        ttk.Label(w,text=report['fix'],wraplength=680).pack(anchor='w',padx=16,pady=10)
        frame=ttk.Frame(w);frame.pack(fill='both',expand=True,padx=16)
        detail=tk.Text(frame,wrap='word',height=12,bg='#171c29',fg='#eef0fa',font=('Consolas',10))
        bar=ttk.Scrollbar(frame,command=detail.yview);detail.configure(yscrollcommand=bar.set)
        bar.pack(side='right',fill='y');detail.pack(fill='both',expand=True)
        text=diagnostics.format_report(report);detail.insert('1.0',text);detail.configure(state='disabled')
        buttons=ttk.Frame(w);buttons.pack(fill='x',padx=16,pady=12)
        def copy():
            self.r.clipboard_clear();self.r.clipboard_append(text)
        ttk.Button(buttons,text='Copy error details',command=copy).pack(side='left')
        ttk.Button(buttons,text='Export diagnostics',command=self.export).pack(side='left',padx=8)
        ttk.Button(buttons,text='Close',command=w.destroy).pack(side='right')
    def tab_changed(self,_):
        if not self.busy and self.layout.page=='Multiplayer':self.reload_rooms()
    def reload_maps(self,refresh=False):
        def show(items):
            self.map_items=items;self.render_maps();self.status.set('Choose a mountain to play.')
        self.job(lambda:browser.maps(refresh),show,stage='Refresh map catalog')
    def render_maps(self):
        selected=self.selected_map()
        active=str(profile.read(profile.STATE)['map']['id']) if profile.STATE.is_file() else 'stock'
        desired=str(selected['id']) if selected else active
        self.map_tree.delete(*self.map_tree.get_children());self.maps={}
        q=self.query.get().casefold().strip()
        for item in self.map_items:
            if q and q not in item['name'].casefold():continue
            state='Installed' if str(item['id'])==active else 'Ready' if item['downloaded'] else 'Download on play'
            key=self.map_tree.insert('','end',values=(item['name'],state));self.maps[key]=item
            if str(item['id'])==desired:self.map_tree.selection_set(key)
        if not self.map_tree.selection() and self.maps:self.map_tree.selection_set(next(iter(self.maps)))
        self.layout.map_changed()
    def reload_rooms(self):
        def show(items):
            self.room_tree.delete(*self.room_tree.get_children());self.rooms={}
            for item in items:
                key=self.room_tree.insert('','end',values=(item['map_name'],f"{item['players']}/{item['capacity']}",item['map'][:8]));self.rooms[key]=item
            self.status.set('Select a session to join.' if items else 'No active sessions. Start one on your selected map.')
        self.room_tree.delete(*self.room_tree.get_children());self.rooms={}
        self.job(browser.sessions,show,stage='Refresh multiplayer sessions')
    def selected_map(self):return self.maps.get(next(iter(self.map_tree.selection()),None))
    def play_solo(self):
        item=self.selected_map()
        if item:self.job(lambda:browser.launch_map(str(item['id']),log=self.log),done=lambda _:self.begin_menu_watch(),stage='Launch solo map '+str(item['id']))
        else:self.status.set('Select a mountain first.')
    def join(self):
        room=self.rooms.get(next(iter(self.room_tree.selection()),None))
        if not room:return self.status.set('Select a session first.')
        if room['players']>=room['capacity']:return self.status.set('This room is full.')
        self.job(lambda:browser.launch_map(room['map_id'],room,self.log),done=lambda _:self.begin_menu_watch(),stage='Join multiplayer map '+str(room['map_id']))
    def start_room(self):
        item=self.selected_map()
        if not item:return self.status.set('Choose a mountain on the Mountains page first.')
        self.job(lambda:browser.start_map(str(item['id']),self.log),done=lambda _:self.begin_menu_watch(),stage='Start multiplayer map '+str(item['id']))
    def settings(self):self.layout.show('Settings')
    def change_storage(self):
        if self.busy:return
        import storage_location as storage
        import subprocess
        try:
            profile.require_closed()
            canonical=Path(os.environ['LOCALAPPDATA'])/'JibbersModStudioCombinedBeta049Data'
            if Path(os.path.abspath(profile.HOME))!=canonical:
                raise RuntimeError('Storage migration is available for the standard launcher data folder, not a development override.')
            parent=filedialog.askdirectory(parent=self.r,title='Choose a drive or folder for Jibbers data',mustexist=True)
            if not parent:return
            dest=storage.destination(profile.HOME,parent)
            app=Path(os.environ['JIBBERS_STUDIO_APP']).resolve()
            if dest.is_relative_to(app) or (app.parent.name=='versions' and dest.is_relative_to(app.parent.parent)):
                raise ValueError('Choose a data location outside the launcher installation.')
            if not messagebox.askyesno('Move Jibbers data','Move all existing maps, mods, private game files and settings to:\n\n'+str(dest)+'\n\nClose any other Mod Studio launchers first. This launcher will close while files are copied and verified. Keep this drive connected and restart the launcher when the move completes.',parent=self.r):return
            profile.require_closed()
            env={k:v for k,v in os.environ.items() if k.upper() not in ('MODIO_API_KEY','MODIO_KEY','JIBBERS_MODIO_KEY')}
            subprocess.Popen([sys.executable,str(Path(storage.__file__).resolve()),str(profile.HOME),parent],env=env,creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
            self.menu_watch=None;self.r.destroy()
        except Exception as ex:messagebox.showerror('Storage location',str(ex),parent=self.r)
    def key(self):
        if self.busy:return
        import key_setup
        if key_setup.setup(self.r,required=False):
            self.status.set('Personal mod.io API key verified and saved.')
            self.reload_maps(True)
    def view_last_error(self):
        try:r=self.last_error or profile.read(diagnostics.LOGS/'last-error.json')
        except (OSError,ValueError):return messagebox.showinfo('Diagnostics','No recorded error yet.')
        self.show_error(r)
    def open_logs(self):
        diagnostics.LOGS.mkdir(parents=True,exist_ok=True);os.startfile(diagnostics.LOGS)
    def export(self):
        dest=filedialog.asksaveasfilename(parent=self.r,defaultextension='.zip',initialfile='Jibbers-diagnostics.zip')
        if dest:self.job(lambda:str(diagnostics.export(dest)),stage='Export diagnostics')
    def close(self):
        if self.busy:messagebox.showinfo('Working','An operation is in progress.',parent=self.r)
        else:self.r.destroy()
if __name__=='__main__':
    import key_setup
    root=tk.Tk();root.withdraw()
    existing=os.environ.get('JIBBERS_MODIO_KEY') if modio_default.load_default() else None
    if not key_setup.setup(root,required=True,existing=existing):
        root.destroy()
    else:
        Launcher(root);root.deiconify();root.mainloop()

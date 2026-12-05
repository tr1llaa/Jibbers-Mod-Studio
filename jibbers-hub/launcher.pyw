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
        root.report_callback_exception=self.callback_error;root.after(100,self.drain)
        if profile.PENDING.exists():
            self.status.set('Profile recovery required. Restore starting loadout before playing.')
            root.after(200,self.prompt_recovery)
        else:
            self.job(lambda:profile.prepare(self.log),lambda _:self.reload_maps(),stage='Prepare game profile')
    def prompt_recovery(self):
        if profile.PENDING.exists():
            self.show_error(diagnostics.error_report(RuntimeError('An earlier change was interrupted. Choose Restore starting loadout before continuing.'),'Profile recovery'))
    def restore_loadout(self):
        if self.busy:return
        if not messagebox.askyesno('Restore starting loadout','Close Jibbers first. Restore the original map and outfit? Downloaded mods and settings will remain. The active outfit and map will be reset.',parent=self.r):return
        self.job(lambda:profile.reset(self.log),lambda _:self.reload_maps(),stage='Restore starting loadout')
    def tree(self,parent,columns):
        frame=ttk.Frame(parent);frame.pack(fill='both',expand=True)
        tree=ttk.Treeview(frame,columns=[c[0] for c in columns],show='headings',selectmode='browse',height=7)
        bar=ttk.Scrollbar(frame,orient='vertical',style='Studio.Vertical.TScrollbar',command=tree.yview)
        def scroll(first,last):
            bar.set(first,last)
            if float(first)<=0 and float(last)>=1:bar.pack_forget()
            elif not bar.winfo_manager():bar.pack(side='right',fill='y',before=tree)
        tree.configure(yscrollcommand=scroll);tree.pack(fill='both',expand=True)
        for key,title,width in columns:tree.heading(key,text=title,anchor='w');tree.column(key,width=width,minwidth=65)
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
            if profile.STATE.is_file():
                try:self.active.set('Installed mountain: '+profile.read(profile.STATE)['map']['name'])
                except (OSError,ValueError,KeyError,TypeError):self.active.set('Profile state unavailable; recovery may be required.')
            self.layout.sync_actions()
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
        if report['stage']=='Refresh multiplayer sessions':self.layout.room_state.configure(text='Could not refresh sessions. Retry when connected.')
        from launcher_layout import frame,label,card,BG,SURFACE,MUTED,LAVENDER,TEXT
        w=tk.Toplevel(self.r);w.title('Mod Studio · Support');w.transient(self.r);w.configure(bg=BG);w.geometry('710x380');w.minsize(650,350)
        body=frame(w);body.pack(fill='both',expand=True,padx=24,pady=20)
        label(body,'SUPPORT  ·  '+report['code'],11,True,LAVENDER).pack(anchor='w')
        label(body,report['title'],21,True,wraplength=610,justify='left').pack(anchor='w',pady=(7,3))
        label(body,report['stage']+'  ·  Incident '+report['incident'],10,color=MUTED,wraplength=610).pack(anchor='w',pady=(0,14))
        c=card(body);c.pack(fill='x')
        label(c,'What to do',14,True,bg=SURFACE).pack(anchor='w',padx=14,pady=(12,4))
        label(c,report['fix'],11,bg=SURFACE,wraplength=585,justify='left').pack(anchor='w',padx=14,pady=(0,14))
        text=diagnostics.format_report(report)
        controls=frame(body);controls.pack(side='bottom',fill='x',pady=(12,0))
        copied=tk.StringVar(value='')
        label(body,'',10,color=MUTED,textvariable=copied).pack(anchor='w',pady=(5,0))
        def copy():
            self.r.clipboard_clear();self.r.clipboard_append(text);copied.set('Technical details copied.')
        detail_frame=frame(body,SURFACE)
        detail=tk.Text(detail_frame,wrap='word',height=10,bg=SURFACE,fg=TEXT,insertbackground=TEXT,bd=0,padx=8,pady=8,font=('Consolas',10))
        bar=ttk.Scrollbar(detail_frame,orient='vertical',style='Studio.Vertical.TScrollbar',command=detail.yview);detail.pack(fill='both',expand=True)
        def detail_scroll(first,last):
            bar.set(first,last)
            if float(first)<=0 and float(last)>=1:bar.pack_forget()
            elif not bar.winfo_manager():bar.pack(side='right',fill='y',before=detail)
        detail.configure(yscrollcommand=detail_scroll)
        detail.insert('1.0',text);detail.configure(state='disabled')
        def toggle_details():
            if detail_frame.winfo_manager():detail_frame.pack_forget();show.configure(text='Technical details');w.geometry('710x380')
            else:detail_frame.pack(fill='both',expand=True,pady=(5,0));show.configure(text='Hide details');w.geometry('710x620')
        show=ttk.Button(controls,text='Technical details',command=toggle_details);show.pack(side='left')
        ttk.Button(controls,text='Copy',command=copy).pack(side='left',padx=6)
        ttk.Button(controls,text='Export diagnostics',command=self.export).pack(side='left')
        if profile.PENDING.exists() or report['code']=='JMS-PROFILE-01':
            def recover():
                w.destroy();self.restore_loadout()
            ttk.Button(c,text='Restore starting loadout',command=recover).pack(anchor='w',padx=14,pady=(0,14))
        ttk.Button(controls,text='Close',style='Accent.TButton',command=w.destroy).pack(side='right')
        w.bind('<Escape>',lambda _:w.destroy())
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
            self.layout.room_state.configure(text=str(len(items))+' active sessions' if items else 'No active sessions. Start one from Overview, or refresh.')
            self.layout.sync_actions()
            self.status.set('Select a session to join.' if items else 'No active sessions. Start one on your selected map.')
        if self.busy:return
        self.room_tree.delete(*self.room_tree.get_children());self.rooms={}
        self.layout.room_state.configure(text='Looking for sessions…')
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

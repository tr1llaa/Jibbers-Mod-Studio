"""Map and multiplayer session launcher. Cosmetics are managed in-game."""
import os,sys,threading,queue
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'pylibs'))
import tkinter as tk
from tkinter import ttk,messagebox,simpledialog,filedialog
import launcher_profile as profile
import session_browser as browser
import modio_default,diagnostics
modio_default.load_default()
class Launcher:
    def __init__(self,root):
        self.r=root;self.last_error=None;self.menu_watch=None;self.busy=False;self.events=queue.Queue();self.maps={};self.rooms={};self.buttons=[]
        self.status=tk.StringVar(value='Preparing game profile...');self.active=tk.StringVar()
        root.title('Jibbers Mod Studio | Play');root.geometry('940x660');root.minsize(800,570)
        style=ttk.Style(root);style.theme_use('clam')
        bg='#111521';fg='#eef0fa';surface='#1d2333';accent='#7060ea'
        root.configure(bg=bg)
        style.configure('.',background=bg,foreground=fg,font=('Segoe UI',10))
        style.configure('TButton',background=surface,foreground=fg,padding=8,bordercolor='#30394f',lightcolor=surface,darkcolor=surface)
        style.configure('TEntry',fieldbackground=surface,foreground=fg,insertcolor=fg,bordercolor='#30394f',lightcolor=surface,darkcolor=surface,padding=6)
        style.configure('TNotebook',bordercolor='#30394f',lightcolor=bg,darkcolor=bg)
        style.map('TButton',background=[('active',accent)],foreground=[('disabled','#8891aa')])
        style.configure('Accent.TButton',background=accent,foreground='white')
        style.configure('Treeview',background=surface,fieldbackground=surface,foreground=fg,rowheight=33,borderwidth=0,bordercolor='#30394f',lightcolor=surface,darkcolor=surface)
        style.configure('Treeview.Heading',background=bg,foreground='#a8b2ca',padding=6,bordercolor='#30394f',lightcolor=bg,darkcolor=bg)
        style.map('Treeview',background=[('selected','#5144a1')])
        style.configure('TNotebook.Tab',padding=(20,10))
        style.map('TNotebook.Tab',background=[('selected',accent)])
        outer=ttk.Frame(root,padding=20);outer.pack(fill='both',expand=True)
        header=ttk.Frame(outer);header.pack(fill='x')
        ttk.Label(header,text='JIBBERS / MOD STUDIO',font=('Segoe UI',22,'bold')).pack(side='left')
        self.button(header,'Settings',self.settings).pack(side='right')
        ttk.Label(outer,text='Choose a mountain. Ride solo or join friends.').pack(anchor='w',pady=(4,8))
        ttk.Label(outer,textvariable=self.active,foreground='#b6aaff').pack(anchor='w',pady=(0,14))
        self.tabs=ttk.Notebook(outer);self.tabs.pack(fill='both',expand=True)
        solo=ttk.Frame(self.tabs,padding=12);multi=ttk.Frame(self.tabs,padding=12)
        self.tabs.add(solo,text='PLAY SOLO');self.tabs.add(multi,text='MULTIPLAYER SESSIONS')
        self.query=tk.StringVar();search=ttk.Frame(solo);search.pack(fill='x',pady=(0,8))
        ttk.Label(search,text='Search mountains').pack(side='left',padx=(0,8))
        ttk.Entry(search,textvariable=self.query).pack(side='left',fill='x',expand=True)
        self.map_items=[];self.query.trace_add('write',lambda *_:self.render_maps())
        self.map_tree=self.tree(solo,[('name','Mountain',500),('installed','Download',170)])
        self.room_tree=self.tree(multi,[('name','Mountain / session',480),('population','Riders',100),('version','Map version',120)])
        row=ttk.Frame(solo);row.pack(side='bottom',fill='x',pady=(12,0),before=self.map_tree.master)
        self.button(row,'Refresh maps',lambda:self.reload_maps(True)).pack(side='left')
        self.button(row,'Play solo',self.play_solo,True).pack(side='right')
        self.button(row,'Start multiplayer',self.start_room).pack(side='right',padx=8)
        row=ttk.Frame(multi);row.pack(side='bottom',fill='x',pady=(10,0),before=self.room_tree.master)
        self.button(row,'Refresh sessions',self.reload_rooms).pack(side='left')
        self.button(row,'Join selected session',self.join,True).pack(side='right')
        ttk.Label(multi,text='Missing maps download automatically. Matching map versions are required.',wraplength=800).pack(side='bottom',anchor='w',before=self.room_tree.master)
        footer=ttk.Frame(outer);footer.pack(side='bottom',fill='x',before=self.tabs)
        ttk.Separator(footer).pack(fill='x',pady=(12,8))
        ttk.Label(footer,textvariable=self.status,wraplength=850).pack(anchor='w')
        ttk.Label(footer,text='Skins, clothing and equipment: open F8 inside the game.',foreground='#9ba6bd').pack(anchor='w',pady=(6,0))
        self.tabs.bind('<<NotebookTabChanged>>',self.tab_changed);root.protocol('WM_DELETE_WINDOW',self.close)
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
        if not self.busy and self.tabs.index('current')==1:self.reload_rooms()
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
        if not item:return self.status.set('Choose a mountain on the Play Solo tab first.')
        self.job(lambda:browser.start_map(str(item['id']),self.log),done=lambda _:self.begin_menu_watch(),stage='Start multiplayer map '+str(item['id']))
    def settings(self):
        w=tk.Toplevel(self.r);w.title('Settings');w.configure(bg='#111521');w.transient(self.r)
        ttk.Label(w,text='Public multiplayer: no access code required').pack(fill='x',padx=16,pady=8)
        ttk.Button(w,text='Set shared mod.io API key',command=self.key).pack(fill='x',padx=16,pady=8)
        ttk.Button(w,text='Export diagnostics',command=self.export).pack(fill='x',padx=16,pady=8)
        ttk.Button(w,text='View last error',command=self.view_last_error).pack(fill='x',padx=16,pady=8)
        ttk.Button(w,text='Open logs folder',command=self.open_logs).pack(fill='x',padx=16,pady=8)
        ttk.Button(w,text='Close',command=w.destroy).pack(fill='x',padx=16,pady=8)
    def key(self):
        value=simpledialog.askstring('mod.io','Personal API key',show='*',parent=self.r)
        if value:
            try:modio_default.save_default(value);self.status.set('Key saved for all updated Mod Studio versions.')
            except Exception as e:self.show_error(diagnostics.error_report(e,'Save mod.io API key'))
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
    root=tk.Tk();Launcher(root);root.mainloop()

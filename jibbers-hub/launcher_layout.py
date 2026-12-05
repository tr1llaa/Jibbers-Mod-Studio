"""Hybrid desktop shell; application operations remain in launcher.pyw."""
import tkinter as tk
from tkinter import ttk
from pathlib import Path
import os, json
from PIL import Image, ImageTk, ImageOps, ImageEnhance
BG='#101521'; SIDE='#0c101b'; SURFACE='#1b2332'; SOFT='#242e40'; BORDER='#313a4f'; TEXT='#f1f3fa'; MUTED='#9faac0'; ACCENT='#7953da'; LAVENDER='#c0a9ff'; GREEN='#75dcb1'
def style(root):
    root.configure(bg=BG)
    s=ttk.Style(root);s.theme_use('clam')
    s.configure('.',background=BG,foreground=TEXT,font=('Segoe UI',10))
    s.configure('TButton',background=SOFT,foreground=TEXT,padding=(12,9),bordercolor=BORDER,lightcolor=SOFT,darkcolor=SOFT,relief='flat')
    s.map('TButton',background=[('disabled',SURFACE),('active','#39435c')],foreground=[('disabled',MUTED)])
    s.configure('Accent.TButton',background=ACCENT,foreground='white',bordercolor=ACCENT,lightcolor=ACCENT,darkcolor=ACCENT)
    s.map('Accent.TButton',background=[('disabled',SOFT),('active','#906cec')])
    s.configure('TEntry',fieldbackground=SURFACE,foreground=TEXT,insertcolor=TEXT,padding=9,bordercolor=BORDER,lightcolor=SURFACE,darkcolor=SURFACE)
    s.configure('Treeview',background=SURFACE,fieldbackground=SURFACE,foreground=TEXT,rowheight=38,borderwidth=0)
    s.configure('Treeview.Heading',background=SOFT,foreground=MUTED,padding=9,relief='flat')
    s.map('Treeview',background=[('selected','#44346f')],foreground=[('selected',TEXT)])
    s.configure('Vertical.TScrollbar',background=SOFT,troughcolor=BG,bordercolor=BG,arrowcolor=MUTED)
def frame(parent,bg=BG,**kw):return tk.Frame(parent,bg=bg,**kw)
def label(parent,text='',size=10,bold=False,color=TEXT,bg=BG,**kw):
    return tk.Label(parent,text=text,font=('Segoe UI',size,'bold' if bold else 'normal'),fg=color,bg=bg,anchor='w',**kw)
def card(parent):return frame(parent,SURFACE,highlightbackground=BORDER,highlightthickness=1)
def title(parent,name,sub):
    label(parent,name,23,True).pack(anchor='w')
    label(parent,sub,11,color=MUTED).pack(anchor='w',pady=(2,17))
class HybridLayout:
    def __init__(self,owner):
        self.o=owner;self.r=owner.r;self.page='Overview';self.pages={};self.nav={};self.icons={};self.art=None
        style(self.r)
        self.r.title('Jibbers Mod Studio');self.r.geometry('1160x760');self.r.minsize(970,680)
        frame(self.r,ACCENT,height=3).pack(fill='x')
        shell=frame(self.r);shell.pack(fill='both',expand=True)
        side=frame(shell,SIDE,width=222);side.pack(side='left',fill='y');side.pack_propagate(False)
        brand=frame(side,SIDE);brand.pack(fill='x',padx=18,pady=(23,28))
        label(brand,'JIBBERS',23,True,bg=SIDE).pack(anchor='w')
        label(brand,'M O D   S T U D I O',10,color=LAVENDER,bg=SIDE).pack(anchor='w')
        for name,icon in [('Overview','home'),('Mountains','mountain'),('Multiplayer','users'),('Settings','settings')]:
            b=tk.Button(side,text=name,anchor='w',font=('Segoe UI',12,'bold'),fg=TEXT,bg=SIDE,activebackground=SOFT,activeforeground=TEXT,bd=0,padx=16,pady=12,command=lambda n=name:self.show(n),compound='left')
            try:
                im=Image.open(Path(__file__).with_name('launcher-art')/(icon+'.png')).convert('RGBA');im.thumbnail((22,22));self.icons[name]=ImageTk.PhotoImage(im);b.configure(image=self.icons[name],padx=14)
            except Exception:pass
            b.pack(fill='x',padx=12,pady=3);self.nav[name]=b
        version='Development'
        try:version=json.loads((Path(__file__).resolve().parents[1]/'version.json').read_text())['version']
        except Exception:pass
        bottom=frame(side,SIDE);bottom.pack(side='bottom',fill='x',padx=20,pady=22)
        label(bottom,'●  PRIVATE RUNTIME',10,True,GREEN,SIDE).pack(anchor='w')
        label(bottom,'VERSION '+version,10,color=MUTED,bg=SIDE).pack(anchor='w',pady=(7,0))
        label(bottom,'F8  •  In-game Mod Studio',9,color=MUTED,bg=SIDE).pack(anchor='w',pady=(7,0))
        main=frame(shell);main.pack(side='left',fill='both',expand=True,padx=24,pady=20)
        self.body=frame(main);self.body.pack(fill='both',expand=True)
        foot=frame(main,SURFACE);foot.pack(side='bottom',fill='x',pady=(12,0))
        self.status=label(foot,'',10,color=MUTED,bg=SURFACE,textvariable=owner.status,wraplength=680,justify='left');self.status.pack(fill='x',padx=12,pady=10)
        for n in self.nav:self.pages[n]=frame(self.body)
        self.overview();self.mountains();self.multiplayer();self.settings_page();self.show('Overview',False)
    def show(self,name,refresh=True):
        if name not in self.pages:return
        for n,p in self.pages.items():p.pack_forget();self.nav[n].configure(bg=ACCENT if n==name else SIDE)
        self.page=name;self.pages[name].pack(fill='both',expand=True)
        if name=='Multiplayer' and refresh and not self.o.busy:self.o.reload_rooms()
        if name=='Overview':self.update_summary()
    def btn(self,parent,text,action,primary=False,**pack):
        b=self.o.button(parent,text,action,primary);b.pack(**pack);return b
    def overview(self):
        p=self.pages['Overview'];title(p,'Overview','Your mountain. Your rules.')
        hero=card(p);hero.pack(fill='x')
        self.hero=tk.Canvas(hero,bg=SOFT,height=218,highlightthickness=0);self.hero.pack(fill='x')
        self.hero.bind('<Configure>',lambda e:self.paint_hero())
        self.active=label(hero,'',11,False,MUTED,SURFACE,textvariable=self.o.active);self.active.pack(anchor='w',padx=18,pady=9)
        launch=frame(hero,SURFACE);launch.pack(fill='x',padx=18,pady=(0,16))
        self.btn(launch,'Play selected mountain',self.o.play_solo,True,side='left')
        self.btn(launch,'Start multiplayer',self.o.start_room,side='left',padx=9)
        label(p,'Explore Mod Studio',16,True).pack(anchor='w',pady=(20,10))
        row=frame(p);row.pack(fill='x')
        for n,desc in [('Mountains','Discover and install maps'),('Multiplayer','Browse active sessions'),('Settings','Profile, keys and support')]:
            c=card(row);c.pack(side='left',fill='both',expand=True,padx=(0,8));label(c,n,13,True,bg=SURFACE).pack(anchor='w',padx=12,pady=(13,4));label(c,desc,9,color=MUTED,bg=SURFACE,wraplength=160).pack(anchor='w',padx=12);self.btn(c,'Open  ›',lambda n=n:self.show(n),side='bottom',fill='x',padx=12,pady=12)
        self.summary=label(p,'Preparing library…',10,color=MUTED);self.summary.pack(anchor='w',pady=(12,0))
    def update_summary(self):
        if hasattr(self,'summary'):
            items=self.o.map_items;self.summary.configure(text=f'{len(items)} mountains available  •  {sum(bool(i.get("downloaded")) for i in items)} ready to play')
            self.paint_hero()
    def picture(self,item):
        home=Path(os.environ['JIBBERS_STUDIO_HOME']);mid=str(item.get('id','stock'))
        if mid=='stock':
            file=home/'work/ingame-menu/ui-thumbnails/demo.jpg'
            if not file.is_file():
                steam=Path(os.environ.get('ProgramFiles(x86)',r'C:\Program Files (x86)'))/'Steam/appcache/librarycache/5430710'
                file=next(steam.rglob('library_hero.jpg'),file)
        elif mid.isdigit():file=home/'work/ingame-menu/ui-thumbnails'/('mod-'+mid+'.jpg')
        else:return None
        try:
            if file.stat().st_size>4*1024*1024:return None
            with Image.open(file) as im:
                if max(im.size)>8192:return None
                return im.convert('RGB')
        except (OSError,ValueError):return None
    def paint_hero(self):
        if not hasattr(self,'hero'):return
        c=self.hero;w=max(1,c.winfo_width());h=max(1,c.winfo_height())
        if w<20 or h<20:return
        item=self.o.selected_map() or {'id':'stock','name':'Demo Map'}
        c.delete('all');im=self.picture(item)
        if im:
            im=ImageOps.fit(im,(w,h));im=ImageEnhance.Brightness(im).enhance(.48);self.art=ImageTk.PhotoImage(im);c.create_image(0,0,image=self.art,anchor='nw')
        else:
            c.create_rectangle(0,0,w,h,fill=SOFT,outline='');c.create_polygon(w*.40,h,w*.68,12,w*.80,h*.58,w*.90,h*.22,w,h,fill='#344360',outline='')
        c.create_text(22,22,text='SELECTED MOUNTAIN',anchor='nw',fill=LAVENDER,font=('Segoe UI',10,'bold'))
        c.create_text(22,h-78,text=item['name'],width=w-44,anchor='nw',fill=TEXT,font=('Segoe UI',25,'bold'))
        c.create_text(24,h-30,text='Ready to play' if item.get('downloaded',item['id']=='stock') else 'Downloads automatically on play',anchor='nw',fill=GREEN,font=('Segoe UI',10))
    def mountains(self):
        o=self.o;p=self.pages['Mountains'];title(p,'Mountains','Discover community terrain and choose where to ride.')
        tools=frame(p);tools.pack(fill='x',pady=(0,10))
        o.query=tk.StringVar();ttk.Entry(tools,textvariable=o.query).pack(side='left',fill='x',expand=True)
        self.btn(tools,'Refresh maps',lambda:o.reload_maps(True),side='right',padx=(10,0))
        row=frame(p);row.pack(fill='both',expand=True)
        left=frame(row);left.pack(side='left',fill='both',expand=True)
        o.map_tree=o.tree(left,[('name','Mountain',290),('installed','Status',140)])
        right=card(row);right.pack(side='right',fill='y',padx=(12,0));right.configure(width=245);right.pack_propagate(False)
        self.map_pic=tk.Label(right,bg=SOFT,bd=0);self.map_pic.pack(fill='x',padx=12,pady=12)
        self.map_title=label(right,'Select a mountain',16,True,bg=SURFACE,wraplength=215);self.map_title.pack(anchor='w',padx=12)
        self.map_detail=label(right,'',10,color=MUTED,bg=SURFACE,wraplength=215,justify='left');self.map_detail.pack(anchor='w',padx=12,pady=10)
        self.btn(right,'Play solo',o.play_solo,True,side='bottom',fill='x',padx=12,pady=(4,12))
        self.btn(right,'Start multiplayer',o.start_room,side='bottom',fill='x',padx=12,pady=4)
        o.query.trace_add('write',lambda *_:o.render_maps());o.map_tree.bind('<<TreeviewSelect>>',lambda _:self.map_changed())
    def map_changed(self):
        item=self.o.selected_map()
        if not item:self.map_title.configure(text='Select a mountain');self.map_detail.configure(text='Choose a map from the library.');self.map_pic.configure(image='',text='No selection');return
        self.map_title.configure(text=item['name']);self.map_detail.configure(text=('Ready to play' if item.get('downloaded') else 'Download on play')+'\n\n'+str(item.get('summary',''))[:220])
        im=self.picture(item)
        self.detail_art=ImageTk.PhotoImage(ImageOps.fit(im,(219,124))) if im else None
        self.map_pic.configure(image=self.detail_art or '',text='' if im else 'Mountain artwork unavailable')
        self.update_summary()
    def multiplayer(self):
        o=self.o;p=self.pages['Multiplayer'];title(p,'Multiplayer','Find your next session on the mountain.')
        bar=frame(p);bar.pack(fill='x',pady=(0,12));label(bar,'ACTIVE SESSIONS',11,True,LAVENDER).pack(side='left')
        self.btn(bar,'Refresh sessions',o.reload_rooms,side='right')
        o.room_tree=o.tree(p,[('name','Mountain / session',300),('population','Riders',85),('version','Map version',110)])
        c=card(p);c.pack(fill='x',pady=(12,0));label(c,'Join a session',15,True,bg=SURFACE).pack(anchor='w',padx=15,pady=(12,3))
        label(c,'Missing maps download automatically. Matching map versions are required.',10,color=MUTED,bg=SURFACE,wraplength=610).pack(anchor='w',padx=15)
        self.btn(c,'Join selected session',o.join,True,side='right',padx=15,pady=14)
    def settings_page(self):
        o=self.o;p=self.pages['Settings'];title(p,'Settings','Manage your profile, content access and support.')
        import shutil
        home=Path(os.environ['JIBBERS_STUDIO_HOME']).resolve()
        try:space=f'{shutil.disk_usage(home).free/2**30:.1f} GiB free on {home.anchor}'
        except OSError:space='Free space unavailable'
        for heading,desc,items in [('Storage location',str(home)+'\n'+space+'  •  Maps, mods, private runtime and backups.',[('Change storage location',o.change_storage),('Open data folder',lambda:os.startfile(home))]),('Content access','Your API key is stored using the existing protected local credential system.',[('Set mod.io API key',o.key)]),('Diagnostics','Reports stay local unless you choose to share them.',[('Export diagnostics',o.export),('View last error',o.view_last_error),('Open logs folder',o.open_logs)])]:
            c=card(p);c.pack(fill='x',pady=(0,12));label(c,heading,15,True,bg=SURFACE).pack(anchor='w',padx=14,pady=(12,3));label(c,desc,10,color=MUTED,bg=SURFACE,wraplength=620,justify='left').pack(anchor='w',padx=14)
            row=frame(c,SURFACE);row.pack(fill='x',padx=14,pady=12)
            for n,fn in items:self.btn(row,n,fn,side='left',padx=(0,7))

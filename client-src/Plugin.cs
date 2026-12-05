using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Diagnostics;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
using Debug=UnityEngine.Debug;
[BepInPlugin("local.jibbers.modmenu","Jibbers Mod Menu","0.4.4")]
public sealed partial class MenuPlugin : BasePlugin {
 internal static ManualLogSource L=null!;
 static string Root => Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")!,"work","ingame-menu");
 static string Bridge => Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_APP")!,"jibbers-hub","ingame_menu_bridge.py");
 static string Python => Environment.GetEnvironmentVariable("JIBBERS_STUDIO_PYTHON")!;
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd,ref Point p);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out WinRect r);
 [StructLayout(LayoutKind.Sequential)] struct Point {public int X,Y;}
 [StructLayout(LayoutKind.Sequential)] struct WinRect {public int Left,Top,Right,Bottom;}
 static Dictionary<int,bool> keys=new();
 static bool Press(int k){bool n=(GetAsyncKeyState(k)&0x8000)!=0;keys.TryGetValue(k,out bool o);keys[k]=n;return n&&!o;}
 static GameObject? canvas, panel;
 static Text? head,desc,footer;
 static Text[] rows=new Text[9], tabs=new Text[6];
 static Image[] rowbg=new Image[9],tabbg=new Image[6];
 static Font font=null!;
 static Color bg=new(.065f,.082f,.13f,.99f),card=new(.12f,.15f,.21f,.99f),muted=new(.62f,.67f,.77f,1),accent=new(.48f,.32f,.85f,1),white=new(.95f,.96f,1,1);
 static bool open=false,failed=false; static bool oldCursor; static CursorLockMode oldLock; static float confirmAt;
 static int tab=6,index=0,scroll=0;
 static string message="Select an item. F8 toggles the menu.";
 static string currentMap="Unknown";
 static List<Entry> entries=new();
 static List<Action> actions=new();static List<string> labels=new();
 static Dictionary<string,string[]> targets=new(){
  ["board"]=new[]{"Board_Base_Red","Board_Base_Cat","Board_Base_Wave","Board_Base_Striped","Board_Base_Striped_Black","Board_Base_RisingSun","Board_Base_Striped_Red","Board_Base_Trees"},
  ["helmet"]=new[]{"Helmet_Base_Black"},["mittens"]=new[]{"Mittens_Base_Black"},
  ["skis"]=new[]{"Skis_Base_Red"},["bindings"]=new[]{"Bindings_Base_Black"},["poles"]=new[]{"Poles_Base_Brown"},
  ["pants"]=new[]{"Black_BaseColor","Ouites_BaseColor"},["top"]=new[]{"Oakley_Bark_Top_Base"},["goggles"]=new[]{"RimlessGoggles_Base","Goggles_Base_Blue"},["boots"]=new[]{"blackouts_BaseColor"}};
 sealed class Entry {public int id{get;set;} public string name{get;set;}="";public string kind{get;set;}="";public string slot{get;set;}="";public string path{get;set;}="";public string compatibility{get;set;}="live";public string reason{get;set;}="";public string package{get;set;}="";public string parent{get;set;}="";public string geometry{get;set;}="";public string choice{get;set;}="";public string color{get;set;}="#FFFFFF";public float roughness{get;set;}=1;public float metallic{get;set;}=0;}
 sealed class Catalog {public List<Entry> entries{get;set;}=new();public Dictionary<string,JsonElement> loadout{get;set;}=new();}
 sealed class MatChange { public Material mat=null!;public string prop="";public Texture old=null!;public Texture2D tex=null!;}
 sealed class SkinChange {public Skin skin=null!;public Texture2D old=null!;public Texture2D tex=null!;}
 static Dictionary<string,List<MatChange>> mats=new();
 static Dictionary<string,List<SkinChange>> skins=new();
 static Dictionary<string,Texture2D> replacements=new();
 static float speedBase=1, speed=1,gravity=1;
 static IntPtr modelId=IntPtr.Zero; static double[] origG=new double[3];
 static int modelBuild=-1;static bool gravReady=false;
 static bool first=true;
 static string confirm="";
 static float panelX=30,panelY=40;
 public override void Load(){
  L=Log;L.LogInfo("MENU_LOAD_BEGIN");try{PotatoInit(Config);}catch(Exception ex){L.LogWarning("POTATO_INIT "+ex.Message);}
  var h=new Harmony("local.jibbers.modmenu");
  h.Patch(AccessTools.Method(typeof(Mujoco.MjScene),"LateUpdate"),postfix:new HarmonyMethod(typeof(MenuPlugin),nameof(Tick)));
  L.LogInfo("MENU_PATCH_OK");
  try{DirectStartInstall(h);}catch(Exception ex){L.LogError("JMS-MENU-02 optional direct-start hook failed: "+ex);}
  try{DayNightInstall(h);}catch(Exception ex){L.LogError("JMS-MENU-03 optional day/night hook failed: "+ex);}
  L.LogInfo("MENU_LOAD_COMPLETE");
 }
 static Image Box(Transform parent,string name,float x,float y,float w,float h,Color col){
  var g=new GameObject(name);g.transform.SetParent(parent,false);var im=g.AddComponent<Image>();im.color=col;im.raycastTarget=false;Position(im.rectTransform,x,y,w,h);UiRound(im,w,h,name);return im;
 }
 static void Position(RectTransform r,float x,float y,float w,float h){
  r.anchorMin=new(0,1);r.anchorMax=new(0,1);r.pivot=new(0,1);r.anchoredPosition=new(x,-y);r.sizeDelta=new(w,h);
 }
 static Text Label(Transform parent,string name,string value,float x,float y,float w,float h,int sz,Color col,TextAnchor align=TextAnchor.MiddleLeft){
  var go=new GameObject(name);go.transform.SetParent(parent,false);var t=go.AddComponent<Text>();t.font=font;t.text=value;t.fontSize=sz;t.color=col;t.alignment=align;t.raycastTarget=false;t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;Position(t.rectTransform,x,y,w,h);return t;
 }
 static void Create(){
  canvas=new GameObject("Jibbers Mod Menu");Object.DontDestroyOnLoad(canvas);
  var cv=canvas.AddComponent<Canvas>();cv.renderMode=RenderMode.ScreenSpaceOverlay;cv.sortingOrder=30000;menuCanvas=cv;ScaleMenu();
  font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
  var shell=Box(canvas.transform,"Hybrid shell",panelX-220,panelY,1220,760,bg);hybridShell=shell.gameObject;var p=Box(shell.transform,"Panel",220,0,1000,760,bg);panel=p.gameObject;
  Box(panel.transform,"Accent",0,0,1000,4,accent);
  head=Label(panel.transform,"Header","JIBBERS  /  MOD STUDIO",22,13,900,39,30,white);
  desc=Label(panel.transform,"Description","PRIVATE RUNTIME  •  SESSION MODS",24,55,950,28,18,muted);
  string[] ns={"SKINS","MAPS","PHYSICS","STORE","MULTIPLAYER","SYSTEM"};
  for(int i=0;i<6;i++){tabbg[i]=Box(panel.transform,"Tab",22+i*160,98,152,43,card);tabs[i]=Label(tabbg[i].transform,"Title",ns[i],0,0,152,43,17,white,TextAnchor.MiddleCenter);}
  for(int i=0;i<9;i++){rowbg[i]=Box(panel.transform,"Row",22,156+i*47,696,42,card);rows[i]=Label(rowbg[i].transform,"Title","",13,0,670,42,18,white);rowStatus[i]=Label(rowbg[i].transform,"State","",519,0,183,39,14,green,TextAnchor.MiddleRight);}
  footer=Label(panel.transform,"Footer","",24,682,952,65,17,muted);
  CreateBrowser();CreateMouseControls();CreateHybrid();LoadCatalog();LoadStore();CreateHint();Refresh();hybridShell!.SetActive(open);L.LogInfo("MENU_CANVAS_OK");
 }
 static void LoadCatalog(){
  try{var c=JsonSerializer.Deserialize<Catalog>(File.ReadAllText(Path.Combine(Root,"catalog.json")));entries=c?.entries??new();installed=c?.loadout??new();if(c!=null&&c.loadout.TryGetValue("map",out var map)&&map.TryGetProperty("name",out var n))currentMap=n.GetString()??"Unknown";message=$"{entries.Count} local library items • cosmetics save automatically.";}catch(Exception e){message="Catalog unavailable: "+e.Message;L.LogError(e);}
 }
 static void Add(string s,Action a){labels.Add(s);actions.Add(a);statuses.Add("");}
 static void Refresh(){
  labels.Clear();actions.Clear();statuses.Clear();hybridSliders.Clear();
  if(tab==0){
   BuildSkinRows();
  }else if(tab==1){
   if(!entries.Any(e=>e.kind=="map"&&e.name==currentMap))AddStatus(currentMap,"ACTIVE",()=>{message="Current mountain is already loaded.";});foreach(var e in entries.Where(e=>e.kind=="map").OrderByDescending(e=>e.name==currentMap)){var x=e;AddStatus(e.name,e.name==currentMap?"ACTIVE":"TRAVEL / RESTART",()=>SwitchMap(x));}
   Add("REFRESH  /  local library",()=>{LoadCatalog();Refresh();});
  }else if(tab==2){
   HybridPhysicsRows();
  }else if(tab==7&&skyPage){SkyRows();
  }else if(tab==7){
   HybridWorldRows();
  }else if(tab==8){PlacerRows();
  }else if(tab==6){HybridHomeRows();
  }else if(tab==3){BuildCategorizedStore();
  }else if(tab==4){MpRows();
  }else{
   AddStatus("Experimental live clothing models",WardrobeNativeEnabled()?"ON":"OFF",WardrobeToggleNative);
   PotatoRows();
   if(mpTask==null||mpTask.IsCompleted)Add("DEV / independent cloth preview",MpToggleStitchedPreview);
   Add(mpPreviewEnabled?"HIDE / local rider preview":"PREVIEW / remote rider model",MpTogglePreview);
   Add("RELOAD  /  library and loadout",()=>{LoadCatalog();Refresh();});
   Add("DIAGNOSTICS  /  inspect active gear bindings",DumpGear);

  }
  index=Math.Clamp(index,0,Math.Max(0,labels.Count-1));
  if(index<scroll)scroll=index;if(index>=scroll+9)scroll=index-8;
  scroll=Math.Clamp(scroll,0,Math.Max(0,labels.Count-9));
  LayoutBrowser();
  HybridLayout();
  StudioLayout();
  PaintRows();
 }
 static void PaintRows(){
  for(int i=0;i<9;i++){int k=scroll+i;rowbg[i].gameObject.SetActive(k<labels.Count);if(k<labels.Count){rowbg[i].color=k==index?new Color(.20f,.18f,.34f,1):card;rows[i].text=labels[k];rowStatus[i].text=statuses[k];rowStatus[i].color=statuses[k].StartsWith("ACTIVE")?green:statuses[k]=="DOWNLOADED"?blue:muted;}}
  PaintScroll();
  HybridPaint();
  desc!.text=$"{currentMap}   /   {HybridNames[tab]}";
  footer!.text=(message=="Select an item."?"":message)+"\nF8  Close     ↑ ↓  Select     Enter  Activate";
 }
 static void Tab(int v){skyPage=false;draggingScroll=false;tab=(v+9)%9;uiMpTools=false;hybridDrag=-1;tweakCategory=-1;index=scroll=0;confirm="";searching=false;mpEditingName=false;message="Select an item.";if(tab==3){LoadStore();if(online.Count==0)message="Set your mod.io API key in launcher Settings, then refresh.";}Refresh();}
 static void Toggle(){GizmoEnd();if(f3Open)F3Close();draggingScroll=false;open=!open;confirm="";mpEditingName=false;if(hybridShell!=null)hybridShell.SetActive(open);hybridDrag=-1;if(open){oldCursor=Cursor.visible;oldLock=Cursor.lockState;Refresh();Cursor.lockState=CursorLockMode.None;Cursor.visible=true;}else{Cursor.lockState=oldLock;Cursor.visible=oldCursor;}}
 static void InvokeRow(){if(index<0||index>=actions.Count)return;if(StudioActionPage&&StudioActionText(labels[index],statuses[index]).state.Length==0)return;try{actions[index]();}catch(Exception e){message="Failed: "+e.Message;L.LogError(e);}Refresh();}
 static void Click(IntPtr wnd){
  if(!MenuPoint(wnd,out float x,out float y))return;
  if(WardrobeClick(x,y))return;if(HybridClick(x,y))return;if(HybridWorldClick(x,y))return;if(UiPageClick(x,y))return;
  if(MouseControlClick(x,y))return;
  if(BrowseClick(x,y))return;
  float start=IsBrowse?268:156, step=IsBrowse?43:51;
  if(x>=(IsBrowse?266:22)&&x<950&&y>=start&&y<start+9*step){int r=(int)((y-start)/step);if(r<9&&scroll+r<labels.Count){index=scroll+r;InvokeRow();}}
 }
 public static void Tick(){
  if(failed)return;
  try{
   if(first){first=false;L.LogInfo("MENU_TICK_OK");speedBase=Time.timeScale;speed=speedBase;Create();}
   if(hybridDrag<0)UiFlushEdits();ScaleMenu();UpdateGravityState();
   StoreTick();SceneTick();PotatoTick();SkyTick();PlacerSceneTick();PlacerObserveBuild();ParkWorldTick();RigidTick();WardrobeNativeTick();if(!WardrobeTransactionPending){ClothDiagnosticTick();CosmeticRestoreTick();}WardrobeTick();try{MpTick();}catch(Exception e){MpLeave();L.LogWarning("MP_TICK_ERROR "+e.GetType().Name);}var wnd=GetForegroundWindow();GetWindowThreadProcessId(wnd,out uint pid);
   if(pid!=(uint)Environment.ProcessId){GizmoEnd();Press(1);f3Drag=null;hybridDrag=-1;draggingScroll=false;placerRight=false;placerLeftReady=false;return;}
   bool f3Pressed=Press(0x72),f8Pressed=Press(0x77);
   if(f3Open&&lastScene!=3)F3Close();
   if(f3Pressed){if(placerArmed)PlacerExit();F3Toggle();return;}
   if(f8Pressed){if(f3Open)F3Close();if(placerArmed)PlacerExit();Toggle();inputAfter=Time.realtimeSinceStartup+.35f;L.LogInfo("MENU_TOGGLE "+open);}
   if(f3Open){F3Tick(wnd);return;}

   if(!open){if(placerArmed){PlacerTick();return;}foreach(var k in new[]{0x25,0x27,0x26,0x28,0x0D,0x01})Press(k);return;}
   if(Time.realtimeSinceStartup<inputAfter){Press(1);return;}
   if(IsBrowse&&searching){if(Press(0x01)){searching=false;Click(wnd);Refresh();return;}if(SearchTick())return;}else if(IsBrowse)SearchTick();
   if(MpNameTick())return;GizmoDragTick(wnd);if(HybridGallery){if(Press(0x01))Click(wnd);if(Press(0x1B)){skyPage=false;Refresh();return;}if(HybridGallery)StudioSkyKeyboard();return;} if(hybridDrag>=0){HybridDragTick(wnd);return;} MouseScrollTick(wnd);
   if(StudioNative&&Press(0xDB)){tweakCategory=(tweakCategory+ParityGroups.Length-1)%ParityGroups.Length;index=scroll=0;Refresh();}
   if(StudioNative&&Press(0xDD)){tweakCategory=(tweakCategory+1)%ParityGroups.Length;index=scroll=0;Refresh();}
   if(IsBrowse&&Press(0xDB))SelectCategory((Category+(tab==0?12:13))%(tab==0?13:14));
   if(IsBrowse&&Press(0xDD))SelectCategory((Category+1)%(tab==0?13:14));
   if(Press(0x21)){index=Math.Max(0,index-9);Refresh();}
   if(Press(0x22)){index=Math.Min(Math.Max(0,labels.Count-1),index+9);Refresh();}
   if(Press(0x25))Tab(hybridOrder[(Array.IndexOf(hybridOrder,tab)+8)%9]);if(Press(0x27))Tab(hybridOrder[(Array.IndexOf(hybridOrder,tab)+1)%9]);
   if(Press(0x26)){index=Math.Max(0,index-1);Refresh();}
   if(Press(0x28)){index=Math.Min(Math.Max(0,labels.Count-1),index+1);Refresh();}
   if(Press(0xBD))StudioStepSelected(-1);if(Press(0xBB))StudioStepSelected(1);
   if(Press(0x0D))InvokeRow();
   if(Press(0x1B)&&!searching&&!mpEditingName){Toggle();return;}
   if(Press(0x01))Click(wnd);
  }catch(Exception e){failed=true;L.LogError("MENU_DISABLED "+e);if(f3Open)F3Close();if(open){Cursor.lockState=oldLock;Cursor.visible=oldCursor;open=false;}if(canvas!=null)canvas.SetActive(false);}
 }
 static void SetSpeed(float v){speed=Math.Clamp(v,.25f,1.75f);Time.timeScale=speed;message=$"Time scale set to {Time.timeScale:0.00}x (session only).";L.LogInfo("MENU_SPEED "+Time.timeScale);}
 static unsafe void UpdateGravityState(){
  if(!Mujoco.MjScene.InstanceExists)return;var scene=Mujoco.MjScene.Instance;if(scene==null||!scene.HasCreatedScene||scene.Model==null)return;
  var m=scene.Model;var ptr=(IntPtr)m;
  if(ptr==modelId&&scene.FullBuildCount==modelBuild)return;
  modelId=ptr;modelBuild=scene.FullBuildCount;gravReady=false;gravity=1;
  double* g=&m->opt.gravity.FixedElementField;
  var a=new[]{g[0],g[1],g[2]};double norm=Math.Sqrt(a.Sum(x=>x*x));
  if(a.All(double.IsFinite)&&norm>0.1&&norm<100){origG=a;gravReady=true;L.LogInfo($"MENU_GRAVITY_BASE {a[0]} {a[1]} {a[2]}");}
  else L.LogWarning("Gravity layout sanity check failed; control disabled.");
 }
 static unsafe void SetGravity(float v){
  UpdateGravityState();if(!gravReady||!Mujoco.MjScene.InstanceExists){message="Simulation gravity unavailable.";return;}
  var scene=Mujoco.MjScene.Instance;var m=scene.Model;if(m==null||(IntPtr)m!=modelId){message="Simulation reloading.";return;}
  gravity=Math.Clamp(v,.20f,2f);double* g=&m->opt.gravity.FixedElementField;
  for(int i=0;i<3;i++)g[i]=origG[i]*gravity;
  message=$"MuJoCo gravity: {gravity:0.00}x (session only).";L.LogInfo($"MENU_GRAVITY {g[0]} {g[1]} {g[2]}");
 }
 static void ResetPhysics(){SetSpeed(speedBase);SetGravity(1);TweakRestoreAll();message="Original physics restored.";L.LogInfo("MENU_PHYSICS_RESET");}
 static void ResetSkin(string slot){
  if(slot=="top")ResetClothArt();
  RigidReset(slot);
  session.Remove(slot);
  if(mats.Remove(slot,out var a))foreach(var x in a)if(x.mat!=null&&x.mat.GetTexture(x.prop)==x.tex)x.mat.SetTexture(x.prop,x.old);
  if(skins.Remove(slot,out var b))foreach(var x in b)if(x.skin!=null&&x.skin.albedo==x.tex)x.skin.albedo=x.old;
  if(replacements.Remove(slot,out var t)&&t!=null)Object.Destroy(t);
 }
 static void ResetSkins(){ResetClothArt();session.Remove("top");foreach(var k in rigidActive.Keys.ToArray())RigidReset(k);foreach(var k in replacements.Keys.ToArray())ResetSkin(k);message="Session skins reset to installed loadout.";L.LogInfo("MENU_SKINS_RESET");}
 static bool IsTarget(Texture? t,string[] names){return t!=null&&names.Contains(t.name,StringComparer.Ordinal);}
 static void ApplySkin(Entry e){
   if(e.compatibility=="cloth-skin"){ApplyClothSkin(e);return;}
  if(e.compatibility!="live"){message=e.reason;return;}
  if(!targets.TryGetValue(e.slot,out var names)){message="This model has no verified runtime binding.";return;}
  if(!File.Exists(e.path)||new FileInfo(e.path).Length>32*1024*1024){message="Skin PNG missing or too large.";return;}
  var t=new Texture2D(2,2,TextureFormat.RGBA32,true);t.name="JibbersMenu/"+e.slot+"/"+e.name;
  if(!ImageConversion.LoadImage(t,new Il2CppStructArray<byte>(File.ReadAllBytes(e.path)),false)){Object.Destroy(t);message="Could not decode skin.";return;}
  if(!Resources.FindObjectsOfTypeAll<Skin>().Any(x=>x!=null&&(IsTarget(x.albedo,names)||replacements.TryGetValue(e.slot,out var old)&&x.albedo==old))&&!Resources.FindObjectsOfTypeAll<Material>().Any(x=>x!=null&&!x.name.StartsWith("MP material ",StringComparison.Ordinal)&&x.GetTexturePropertyNames().Any(prop=>IsTarget(x.GetTexture(prop),names)||replacements.TryGetValue(e.slot,out var old)&&x.GetTexture(prop)==old))){Object.Destroy(t);message="No matching equipped piece for this skin; previous appearance kept.";return;}
  ResetSkin(e.slot);
  t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Trilinear;
  var mc=new List<MatChange>();var sc=new List<SkinChange>();
  try{
   foreach(var skin in Resources.FindObjectsOfTypeAll<Skin>()){
    if(skin==null||!IsTarget(skin.albedo,names))continue;
    sc.Add(new SkinChange{skin=skin,old=skin.albedo,tex=t});skin.albedo=t;
   }
   foreach(var mat in Resources.FindObjectsOfTypeAll<Material>()){
    if(mat==null||mat.name.StartsWith("MP material ",StringComparison.Ordinal))continue;
    foreach(var prop in mat.GetTexturePropertyNames()){
     var old=mat.GetTexture(prop);if(!IsTarget(old,names))continue;
     mc.Add(new MatChange{mat=mat,prop=prop,old=old,tex=t});mat.SetTexture(prop,t);
    }
   }
   if(sc.Count==0&&mc.Count==0){Object.Destroy(t);message="No matching live binding; equip this gear in launcher first.";L.LogWarning("MENU_SKIN_NO_BIND "+e.slot);return;}
   mats[e.slot]=mc;skins[e.slot]=sc;replacements[e.slot]=t;session[e.slot]=e;
   message=$"{e.name}: {mc.Count(x=>x.mat!=null&&x.mat.GetTexture(x.prop)==t)} verified material bindings, {sc.Count} skin assets.";L.LogInfo($"MENU_SKIN {e.slot} {e.name} materials={mc.Count} skinAssets={sc.Count}");SaveCosmetic(e);
  }catch{foreach(var x in mc)if(x.mat!=null)x.mat.SetTexture(x.prop,x.old);foreach(var x in sc)if(x.skin!=null)x.skin.albedo=x.old;Object.Destroy(t);throw;}
 }
 static void SwitchMap(Entry e){
  if(storeProcess!=null&&!storeProcess.HasExited){message="Wait for the current download to finish.";return;} if(e.name==currentMap){message="Already active.";return;}
  if(confirm!=e.id.ToString()||Time.realtimeSinceStartup-confirmAt>15){confirm=e.id.ToString();confirmAt=Time.realtimeSinceStartup;message="Select again after one second to confirm restart.";return;} if(Time.realtimeSinceStartup-confirmAt<1)return;
  confirm="";MpLeave();ResetSkins();ResetPhysics();
  var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
  psi.ArgumentList.Add(Bridge);psi.ArgumentList.Add("switch");psi.ArgumentList.Add(e.id.ToString());
  psi.Environment["PYTHONPATH"]=Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_APP")!,"pylibs");
  foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
  var p=Process.Start(psi);if(p==null)throw new InvalidOperationException("Map bridge failed to start.");
  L.LogInfo("MENU_MAP_RESTART "+e.id);Application.Quit();
 }
 static void DumpGear(){
  var lines=new List<string>();
  foreach(var s in Resources.FindObjectsOfTypeAll<Skin>())if(s!=null)lines.Add($"Skin {s.name} albedo={s.albedo?.name}");
  foreach(var g in Resources.FindObjectsOfTypeAll<GearSpawner>())if(g!=null){lines.Add("Spawner "+g.name);try{foreach(var e in g.lxo)lines.Add($"  slot={e.Item1} go={e.Item2?.name} mat={e.Item3?.name}");}catch(Exception ex){lines.Add(ex.Message);}}
  foreach(var p in Resources.FindObjectsOfTypeAll<CustomizablePiece>())if(p!=null)try{lines.Add($"Piece {p.id} {p.name}");foreach(var r in p.renderers)if(r!=null)foreach(var m in r.sharedMaterials)if(m!=null)lines.Add($"  {r.name} {m.name} "+string.Join(" ",m.GetTexturePropertyNames().Select(x=>$"{x}={m.GetTexture(x)?.name}")));}catch{}
  File.WriteAllLines(Path.Combine(Root,"gear-runtime.txt"),lines);message="Gear binding diagnostic saved.";L.LogInfo("MENU_DIAGNOSTICS "+lines.Count);
 }
}

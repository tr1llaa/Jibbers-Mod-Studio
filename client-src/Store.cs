using UnityEngine;
using UnityEngine.SceneManagement;
using System.Diagnostics;
using System.Text.Json;
public sealed partial class MenuPlugin {
 sealed class StoreEntry {public int id{get;set;} public string name{get;set;}="";public string kind{get;set;}="";public string tags{get;set;}="";public bool downloaded{get;set;}}
 sealed class StoreCatalog {public List<StoreEntry> entries{get;set;}=new();}
 sealed class StoreStatus {public string status{get;set;}="";public string message{get;set;}="";}
 static List<StoreEntry> online=new();
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
 static Process? storeProcess;
 static string[] filters={"Map","Skin","Model","All"};
 static int filter=0;
 static string search="";
 static bool searching=false, resumePending=false;
 static float inputAfter, nextPoll;
 static int lastScene=-99;
 static GameObject? hint;
 static void LoadStore(){
  try{var path=Path.Combine(Root,"store.json");if(File.Exists(path))online=JsonSerializer.Deserialize<StoreCatalog>(File.ReadAllText(path))?.entries??new();}
  catch(Exception ex){L.LogWarning("Store catalog could not be loaded: "+ex.Message);}
 }
 static void CreateHint(){
  resumePending=File.Exists(Path.Combine(Root,"resume-menu.json"));
  var im=Box(canvas!.transform,"Menu hint",30,40,260,38,bg);hint=im.gameObject;
  Label(hint.transform,"Key","F8  /  MOD STUDIO",12,0,235,38,18,white);
  hint.SetActive(false);
 }
 static void SceneTick(){
  int scene=SceneManager.GetActiveScene().buildIndex;
  bool gameplay=scene==3;
  if(scene!=lastScene){if(moveOriginal!=null)MoveSetRestore();L.LogInfo("MENU_SCENE "+scene);lastScene=scene;
   if(gameplay&&resumePending){
    resumePending=false;int resumeTab=1;try{using var resume=JsonDocument.Parse(File.ReadAllText(Path.Combine(Root,"resume-menu.json")));if(resume.RootElement.TryGetProperty("tab",out var v))resumeTab=Math.Clamp(v.GetInt32(),0,5);}catch{}File.Delete(Path.Combine(Root,"resume-menu.json"));
    if(!open)Toggle();tab=resumeTab;index=scroll=0;message="Game loaded. Mod menu restored.";Refresh();
    inputAfter=Time.realtimeSinceStartup+1.5f;L.LogInfo("MENU_RESUME_OK");
   }
  }
  if(hint!=null&&hint.activeSelf!=(gameplay&&!open&&!f3Open))hint.SetActive(gameplay&&!open&&!f3Open);
 }
 static void BuildStoreRows(){
  Add("CATEGORY  /  "+filters[filter]+"   [click to cycle]",()=>{filter=(filter+1)%filters.Length;index=scroll=0;});
  Add("SEARCH  /  "+(searching?"TYPE NOW: ":"")+(search==""?"All names":search),()=>{searching=!searching;message=searching?"Type to filter; Enter or Esc to finish.":"Search filter applied.";});
  Add("REFRESH  /  "+online.Count+" catalog items",()=>StartStoreJob("browse",0));
  Add("LAUNCHER KEY  /  check shared credential",()=>StartStoreJob("configure-key",0));
  var matches=online.Where(x=>(filters[filter]=="All"||x.kind==filters[filter])&&(search==""||(x.name+" "+x.tags+" "+x.id).Contains(search,StringComparison.OrdinalIgnoreCase)));
  foreach(var item in matches){var x=item;Add((x.downloaded?"OWNED  /  ":"GET  /  ")+x.name,()=>{if(x.downloaded){message="Already downloaded. Use Skins or Maps.";}else StartStoreJob("download",x.id);});}
 }
 static bool SearchTick(){
  if(!searching){for(int k=65;k<=90;k++)Press(k);for(int k=48;k<=57;k++)Press(k);Press(0x20);Press(0x08);Press(0x1B);return false;}
  bool changed=false;
  if(Press(0x0D)||Press(0x1B)){searching=false;message="Search filter applied.";Refresh();return true;}
  if(Press(0x08)&&Query.Length>0){Query=Query[..^1];changed=true;}
  if(Query.Length<64){
   for(int k=65;k<=90;k++)if(Press(k)){Query+=(char)k;changed=true;}
   for(int k=48;k<=57;k++)if(Press(k)){Query+=(char)k;changed=true;}
   if(Press(0x20)){Query+=" ";changed=true;}
  }
  if(changed){index=scroll=0;Refresh();}
  return true;
 }
 static void StartStoreJob(string action,int id){
   if(mpSessionProcess!=null&&!mpSessionProcess.HasExited){message="Finish the current session operation first.";return;}
  if(storeProcess!=null&&!storeProcess.HasExited){message="A download or refresh is already running.";return;}
  storeProcess?.Dispose();storeProcess=null;
  string status=Path.Combine(Root,"store-status.json");if(File.Exists(status))File.Delete(status);
  var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
  psi.ArgumentList.Add(Bridge);psi.ArgumentList.Add(action);if(id>0)psi.ArgumentList.Add(id.ToString());
  psi.Environment["PYTHONPATH"]=Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_APP")!,"pylibs");
  foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
  storeProcess=Process.Start(psi)??throw new InvalidOperationException("Could not start downloader.");
  // Credentials are configured only in the launcher.
  message=action=="configure-key"?"Checking shared launcher credential...":action=="browse"?"Refreshing mod.io catalog...":"Downloading and verifying...";
  L.LogInfo("MENU_STORE_START "+action+" "+id);
 }
 static void StoreTick(){
  if(storeProcess==null||Time.realtimeSinceStartup<nextPoll)return;
  nextPoll=Time.realtimeSinceStartup+.5f;
  try{
   var status=Path.Combine(Root,"store-status.json");
   if(File.Exists(status)){var r=JsonSerializer.Deserialize<StoreStatus>(File.ReadAllText(status));if(r!=null)message=r.message;}
   if(storeProcess.HasExited){
    int code=storeProcess.ExitCode;storeProcess.Dispose();storeProcess=null;
    string result=message;LoadStore();LoadCatalog();message=result;F3LoadMoves();if(movePending>0){int mid=movePending;movePending=0;if(code==0&&f3Open&&f3Moves)MoveApply(mid);}
    L.LogInfo("MENU_STORE_END "+code+" "+message);
   }
   if(open)Refresh();if(f3Open&&f3Moves){f3Notice=message;F3Paint();}
  }catch(Exception ex){L.LogWarning("Store status: "+ex.Message);}
 }
}

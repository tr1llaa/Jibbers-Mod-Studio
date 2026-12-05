using System.Text.Json;
using UnityEngine;
using Mujoco;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 sealed class SharedParkItem {
  public string id{get;set;}="";
  public string owner{get;set;}="";
  public string kind{get;set;}="";
  public float[] position{get;set;}=Array.Empty<float>();
  public float[] rotation{get;set;}=Array.Empty<float>();
 }
 sealed class ParkAck {
  public long request{get;set;}
  public bool ok{get;set;}
  public string message{get;set;}="";
 }
 sealed class ParkState {
  public long revision{get;set;}
  public bool ready{get;set;}
  public SharedParkItem[] items{get;set;}=Array.Empty<SharedParkItem>();
  public ParkAck? ack{get;set;}
 }
 static bool mpParkCapable;
 static string mpParkOwner="";
 static ParkState? mpParkState;
 static object? mpParkOutbound;
 static long mpParkRequest,mpParkPending;
 static readonly Dictionary<string,GameObject> mpParkObjects=new();
 static readonly HashSet<string> mpParkFailed=new();
 static ParkState? mpParkApplied;
 static long mpParkShownAck;
 static float mpParkNextEdit;
 static bool ParkOnline=>mpTask!=null&&!mpTask.IsCompleted;
 static bool ParkCanEdit(){lock(mpLock)return mpStatus=="Connected"&&mpParkCapable&&mpParkState?.ready==true;}
 static int ParkCount(){if(!ParkOnline)return placerObjects.Count;lock(mpLock)return mpParkState?.items.Length??0;}
 static void ParkResetLocked(){mpParkCapable=false;mpParkOwner="";mpParkState=null;mpParkOutbound=null;mpParkPending=0;mpParkRequest=0;}
 static void ParkWelcome(JsonElement reply){
  lock(mpLock){
   ParkResetLocked();
   if(reply.TryGetProperty("objects",out var o)&&o.GetInt32()==1){
    var owner=reply.GetProperty("id").GetString()??"";
    if(owner.Length==12&&owner.All(Uri.IsHexDigit)){mpParkCapable=true;mpParkOwner=owner;}
   }
  }
 }
 static bool ParkValid(SharedParkItem a)=>a!=null&&a.id!=null&&a.id.Length==24&&a.id.All(Uri.IsHexDigit)&&a.owner!=null&&a.owner.Length==12&&a.owner.All(Uri.IsHexDigit)&&a.kind!=null&&(a.kind=="box"||Array.IndexOf(placerPaths,a.kind)>0)&&a.position!=null&&a.position.Length==3&&a.position.All(v=>float.IsFinite(v)&&Math.Abs(v)<=10000)&&a.rotation!=null&&a.rotation.Length==4&&a.rotation.All(v=>float.IsFinite(v)&&Math.Abs(v)<=1.01)&&Math.Abs(a.rotation.Sum(v=>v*v)-1)<.11;
 static void ParkReceive(JsonElement snapshot){
  if(!snapshot.TryGetProperty("objects",out var value))return;
  var state=value.Deserialize<ParkState>();
  if(state==null||state.revision<0||state.items==null||state.items.Length>12||state.items.Any(x=>!ParkValid(x))||state.items.Select(x=>x.id).Distinct().Count()!=state.items.Length)throw new IOException("Invalid park snapshot");
  lock(mpLock){
   if(!mpParkCapable)return;
   if(mpParkState!=null&&state.revision<mpParkState.revision)throw new IOException("Old park revision");
   mpParkState=state;
   if(state.ack?.request==mpParkPending)mpParkPending=0;
  }
 }
 static object? ParkTakeCommand(){lock(mpLock){var cmd=mpParkOutbound;mpParkOutbound=null;return cmd;}}
 static bool ParkQueue(bool undo,Vector3 position,Quaternion rotation){
  lock(mpLock){
   if(mpStatus!="Connected"||!mpParkCapable||mpParkState?.ready!=true){placerNotice=message="Shared editor requires all riders on an updated relay/client.";return false;}
   if(mpParkPending!=0||Time.realtimeSinceStartup<mpParkNextEdit){placerNotice=message="Wait for the previous edit.";return false;}
   string? id=null;
   if(undo){id=mpParkState.items.LastOrDefault(x=>x.owner==mpParkOwner)?.id;if(id==null){placerNotice=message="No shared objects of yours to undo.";return false;}}
   else if(mpParkState.items.Length>=12){placerNotice=message="Room object limit reached.";return false;}
   var request=++mpParkRequest;
   if(undo)mpParkOutbound=new{type="object",op="undo",request,id};
   else mpParkOutbound=new{type="object",op="place",request,kind=placerChoice==0?"box":placerPaths[placerChoice],position=new[]{position.x,position.y,position.z},rotation=new[]{rotation.x,rotation.y,rotation.z,rotation.w}};
   mpParkPending=request;mpParkNextEdit=Time.realtimeSinceStartup+.55f;
   placerNotice=message="Waiting for room confirmation...";return true;
  }
 }
 static void ParkRemove(GameObject root){if(root!=null){root.SetActive(false);Object.Destroy(root);}}
 static void ParkClearWorld(){
  foreach(var root in mpParkObjects.Values)ParkRemove(root);
  mpParkObjects.Clear();mpParkFailed.Clear();mpParkApplied=null;mpParkShownAck=0;mpParkNextEdit=0;
 }
 static void ParkWorldTick(){
  ParkState? state;lock(mpLock)state=mpParkCapable&&mpStatus=="Connected"?mpParkState:null;
  if(lastScene!=3||state==null){if(mpParkApplied!=null||mpParkObjects.Count>0)ParkClearWorld();return;}
  if(!MjScene.InstanceExists||MjScene.Instance==null||!MjScene.Instance.HasCreatedScene)return;
  if(ReferenceEquals(state,mpParkApplied))return;
  var ids=state.items.Select(x=>x.id).ToHashSet();
  foreach(var id in mpParkObjects.Keys.Where(x=>!ids.Contains(x)).ToArray()){ParkRemove(mpParkObjects[id]);mpParkObjects.Remove(id);L.LogInfo("PARK_REMOTE_REMOVE "+id);}
  mpParkFailed.RemoveWhere(x=>!ids.Contains(x));
  foreach(var item in state.items){
   if(mpParkObjects.ContainsKey(item.id)||mpParkFailed.Contains(item.id))continue;
   try{
    var choice=item.kind=="box"?0:Array.IndexOf(placerPaths,item.kind);
    var p=item.position;var q=item.rotation;
    var root=PlacerCreate(choice,new Vector3(p[0],p[1],p[2]),new Quaternion(q[0],q[1],q[2],q[3]));
    mpParkObjects.Add(item.id,root);L.LogInfo("PARK_REMOTE_ADD "+item.id+" "+item.kind);
   }catch(Exception e){mpParkFailed.Add(item.id);L.LogError("PARK_REMOTE_FAILED "+item.id+" "+e);placerNotice=message="Shared object failed to load; leaving room for safety.";MpLeave();return;}
  }
  mpParkApplied=state;
  if(state.ack!=null&&state.ack.request>mpParkShownAck){mpParkShownAck=state.ack.request;placerNotice=message=state.ack.message;L.LogInfo("PARK_ACK "+state.ack.request+" "+state.ack.ok+" "+state.ack.message);}
 }
}

using UnityEngine;
using System.Text.Json;
using System.Diagnostics;
public sealed partial class MenuPlugin {
 sealed class MpRoom {
   public string map_id{get;set;}="";
   public string map{get;set;}="";
   public string map_name{get;set;}="";
   public int players{get;set;}
   public int capacity{get;set;}
 }
 sealed class MpRoomStatus {
   public string status{get;set;}="";
   public string message{get;set;}="";
   public MpRoom[] rooms{get;set;}=Array.Empty<MpRoom>();
 }
 static bool mpBrowsingSessions,mpAutoChecked;
 static Process? mpSessionProcess;
 static bool mpSwitchingSession;
 static float mpSessionPoll;
 static MpRoom[] mpRooms=Array.Empty<MpRoom>();
 static bool MpRoomValid(MpRoom r)=>r.map_id=="stock"||r.map_id.Length is >=1 and <=16&&r.map_id[0]!='0'&&r.map_id.All(c=>c>='0'&&c<='9');
 static bool MpHashValid(string h)=>h.Length==64&&h.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');
 static void MpSessionRows(){
   Add("BACK  /  multiplayer",()=>{mpBrowsingSessions=false;index=scroll=0;});
   Add("REFRESH  /  active sessions",MpBrowseSessions);
   foreach(var room in mpRooms)Add(room.map_name+"  /  "+room.players+"/"+room.capacity+" riders"+(room.players>=room.capacity?"  FULL":""),()=>MpSelectSession(room));
   if(mpRooms.Length==0)Add("No sessions listed",()=>{message="Refresh to find active rooms." ;});
 }
 static void MpBrowseSessions(){
   mpBrowsingSessions=true;index=scroll=0;
   if(mpSessionProcess!=null&&!mpSessionProcess.HasExited)return;
   MpSessionStart(false,"sessions");message="Fetching active sessions...";
 }
 static void MpSessionStart(bool switching,params string[] args){
   if(storeProcess!=null&&!storeProcess.HasExited){message="Finish the current store operation first.";return;}
   if(mpSessionProcess!=null&&!mpSessionProcess.HasExited){message="Session operation already running.";return;}
   mpSessionProcess?.Dispose();mpSessionProcess=null;mpSwitchingSession=switching;
   var status=Path.Combine(Root,switching?"session-join.json":"sessions.json");
   if(File.Exists(status))File.Delete(status);
   var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
   psi.ArgumentList.Add(Bridge);foreach(var arg in args)psi.ArgumentList.Add(arg);
   foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
   mpSessionProcess=Process.Start(psi)??throw new InvalidOperationException("Session helper unavailable.");
 }
 static void MpSelectSession(MpRoom room){
   if(room.players>=room.capacity){message="Room is full.";return;}
   if(!MpRoomValid(room)||!MpHashValid(room.map)){message="Invalid session data.";return;}
   string? connected;lock(mpLock)connected=mpConnectedHash;
   if(connected==room.map){message="You are already in this session.";return;}
   if(mpTask==null||mpTask.IsCompleted){
     try{
       using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")!,"profile","loadout.json")));
       if(doc.RootElement.GetProperty("map").GetProperty("id").GetString()==room.map_id){MpJoinExpected(room.map);mpBrowsingSessions=false;message="Joining current mountain...";return;}
     }catch(Exception){}
   }
   if(confirm!="session:"+room.map||Time.realtimeSinceStartup-confirmAt>15){confirm="session:"+room.map;confirmAt=Time.realtimeSinceStartup;message="Select again to join. Missing maps download before restart.";return;}
   confirm="";MpSessionStart(true,"join-session",room.map_id,room.map);message="Preparing selected session...";
 }
 static void MpGearRestart(string action,int id,string slot="",string variant=""){
   string request="gear:"+action+":"+id+":"+slot+":"+variant;
   if(confirm!=request||Time.realtimeSinceStartup-confirmAt>15){confirm=request;confirmAt=Time.realtimeSinceStartup;message="Select again to confirm gear installation and restart.";return;}
   confirm="";string digest;lock(mpLock)digest=mpConnectedHash??"";
   MpSessionStart(true,"gear-restart",action,id.ToString(),slot,digest,variant);
 }
 static void MpSessionTick(){
   if(lastScene==3&&!mpAutoChecked){
     mpAutoChecked=true;
     var path=Path.Combine(MpConfig,"auto-join.json");
     if(File.Exists(path)){
       try{
         using var doc=JsonDocument.Parse(File.ReadAllText(path));File.Delete(path);
         var obj=doc.RootElement;
         var room=obj.Deserialize<MpRoom>();
         if(room!=null&&MpRoomValid(room)&&MpHashValid(room.map)&&obj.GetProperty("expires").GetDouble()>DateTimeOffset.UtcNow.ToUnixTimeSeconds()){
           MpJoinExpected(room.map);L.LogInfo("MP_AUTO_JOIN_REQUEST");
         }
       }catch(Exception ex){L.LogWarning("MP_AUTO_JOIN_INVALID "+ex.GetType().Name);}
     }
   }
   if(mpSessionProcess==null||Time.realtimeSinceStartup<mpSessionPoll)return;
   mpSessionPoll=Time.realtimeSinceStartup+.5f;
   try{
     var path=Path.Combine(Root,mpSwitchingSession?"session-join.json":"sessions.json");
     if(File.Exists(path)){
       var status=JsonSerializer.Deserialize<MpRoomStatus>(File.ReadAllText(path));
       if(status!=null){
         message=status.message;
         if(!mpSwitchingSession)mpRooms=status.rooms.Where(r=>MpRoomValid(r)&&MpHashValid(r.map)&&r.players>=1&&r.players<=r.capacity&&r.capacity==8).Take(16).ToArray();
         if(mpSwitchingSession&&status.status=="ready"){MpLeave();ResetSkins();ResetPhysics();Application.Quit();return;}
       }
     }
     if(mpSessionProcess.HasExited){mpSessionProcess.Dispose();mpSessionProcess=null;}
     if(open&&tab==4)Refresh();
   }catch(Exception ex){L.LogWarning("MP_SESSION_STATUS "+ex.GetType().Name);}
 }
}

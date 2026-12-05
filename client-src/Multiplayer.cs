using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 const string MpHost="45.151.153.75";
 const string MpPin="B7606565E6E0D6BEB3E6B1447CBB67870AB8077AF3D134D16FC46A95B266D5DC";
 static string MpConfig=>Path.Combine(Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")!,"work","multiplayer");
 static readonly object mpLock=new();
 static CancellationTokenSource? mpCancel;
 static Task? mpTask;
 static string mpStatus="Disconnected"; static string? mpConnectedHash;
 static long mpPoseSeq,mpSampleTick; static string? mpEquipmentFrame,mpWideEquipmentFrame,mpGarmentFrame,mpRigidFrame; static float[]? mpPosition,mpRotation; static string? mpPartsFrame,mpLookFrame,mpStableFrame;
 static Peer[] mpPeers=Array.Empty<Peer>();
 static readonly Dictionary<string,GameObject> mpMarkers=new();
 static float mpNextRefresh;
 static bool mpPoseLogged;
 static Transform? mpRider;
 static float mpNextScan,mpNextPoseLog;
 static Transform? MpFindRider(){
   if(mpRider!=null&&mpRider.gameObject.activeInHierarchy)return mpRider;
   if(Time.realtimeSinceStartup<mpNextScan)return null;
   mpNextScan=Time.realtimeSinceStartup+1;
   foreach(var controller in Resources.FindObjectsOfTypeAll<RagdollController>()){
     if(controller==null||!controller.gameObject.activeInHierarchy||!controller.gameObject.scene.IsValid()||!controller.enabled)continue;
     var root=controller.transform;
     L.LogInfo($"MP_ACTIVE_RAGDOLL {root.name} pos={root.position}");
     foreach(var child in root.GetComponentsInChildren<Transform>(false)){
       if(child==null||!child.gameObject.activeInHierarchy)continue;
       var n=child.name.ToLowerInvariant();
       if(n.Contains("hip")||n.Contains("pelvis")||n.Contains("torso"))L.LogInfo($"MP_ACTIVE_BONE {child.name} pos={child.position}");
       if(n=="quickrigcharacter_hips"||n=="hips"||n=="pelvis"){mpRider=child;return child;}
     }
     if(root.position.sqrMagnitude>1){mpRider=root;return root;}
   }
   return null;
 }
 sealed class Peer {
   public string id{get;set;}="";
   public string name{get;set;}="";
   public Pose? pose{get;set;} public double received;
 }
 sealed class Pose {
   public float[] position{get;set;}=Array.Empty<float>();
   public float[] rotation{get;set;}=Array.Empty<float>();
   public long? seq{get;set;} public long? tick{get;set;} public string? equipment{get;set;} public string? equipment2{get;set;} public string? garments{get;set;} public string? cloth{get;set;} public string? sport{get;set;} public string? rigid{get;set;} public string? rig{get;set;} public string? rig2{get;set;} public string? parts{get;set;} public string? look{get;set;}
 }
 static bool ValidPose(Pose? p)=>p!=null&&p.position!=null&&p.rotation!=null&&p.position.Length==3&&p.rotation.Length==4&&p.position.All(x=>float.IsFinite(x)&&Math.Abs(x)<=100000)&&p.rotation.All(x=>float.IsFinite(x)&&Math.Abs(x)<=1.01)&&Math.Abs(p.rotation.Sum(x=>x*x)-1)<.11;
 static void MpRows(){
   if(mpBrowsingSessions){MpSessionRows();return;}
   if(uiMpTools)Add("Back to session dashboard",()=>{uiMpTools=false;index=scroll=0;});
   string state;Peer[] peers;
   lock(mpLock){state=mpStatus;peers=mpPeers;}
   Add("STATUS  /  "+state+"  |  "+peers.Length+" other riders",()=>{message="Public multiplayer room / current map.";});
   Add(mpEditingName?"PLAYER NAME  /  "+mpNameDraft+"_":"PLAYER NAME  /  "+MpPlayerName(),MpEditName); if(mpTask==null||mpTask.IsCompleted)Add("JOIN  /  current map",MpJoin);
   else Add("LEAVE  /  disconnect",MpLeave);
   Add("SESSION BROWSER  /  find other mountains",MpBrowseSessions);
   if(mpTask==null||mpTask.IsCompleted)Add("DEV / independent cloth preview",MpToggleStitchedPreview);
   Add("NAMEPLATES  /  "+(mpShowNames?"ON":"OFF"),()=>{mpShowNames=!mpShowNames;message="Rider nameplates "+(mpShowNames?"enabled.":"disabled.");}); if(peers.Length==0)Add("OTHER RIDERS  /  none currently riding",()=>{message="Connected riders appear here when they spawn.";});
   foreach(var p in peers.OrderBy(x=>x.name).ThenBy(x=>x.id))Add("TELEPORT  /  "+p.name+(confirm=="mp:"+p.id?"  [confirm]":""),()=>MpTeleport(p.id));
 }
 static void MpJoin(){MpJoinExpected(null);}
 static void MpJoinExpected(string? expected){
   if(WardrobeTransactionPending){message="Wait for the garment change to finish.";return;}
   if(WardrobeHasNative("pants")){message="Restore starting pants before multiplayer (new geometry unverified).";return;}
   if(wardrobeAccessoryActive!=null||wardrobeAccessoryPending!=null){message="Remove the local simulated accessory before multiplayer.";return;}
   if(rigidActive.Values.Count(x=>x.entry.slot=="accessory")>1||rigidActive.Values.Any(x=>x.entry.slot is "poles" or "bindings")){message="Remove expanded local gear before multiplayer (sync pending).";return;}
   if(placerObjects.Count>0){message="Undo test objects before joining multiplayer.";return;}
   if(lastScene!=3){message="Load a map first.";return;}
   if(mpTask!=null&&!mpTask.IsCompleted)return;
   if(!MoveSetRestore()){message="Restore default moveset or restart before multiplayer.";return;}if(!TweakRestoreAll()){message="Restore physics or restart before multiplayer.";return;}SetSpeed(speedBase);if(gravReady)SetGravity(1);
   lock(mpLock)ParkResetLocked();ParkClearWorld();mpPoseLogged=false;mpCancel=new CancellationTokenSource();
   lock(mpLock){mpStatus="Connecting";mpPeers=Array.Empty<Peer>();}
   mpTask=Task.Run(()=>MpConnect(mpCancel.Token,expected));
 }
 static void MpLeave(){
   mpCancel?.Cancel();lock(mpLock)ParkResetLocked();ParkClearWorld();mpSportCapable=false;MpCancelPendingAvatar();
   lock(mpLock)mpClothSession=null;
   lock(mpLock){mpPeers=Array.Empty<Peer>();mpPosition=null;mpRotation=null;mpRigFrame=null;mpStableFrame=null;mpPartsFrame=null;mpLookFrame=null;mpEquipmentFrame=null;mpWideEquipmentFrame=null;mpGarmentFrame=null;mpRigidFrame=null;mpRigidCapable=false;mpStatus="Disconnected";mpConnectedHash=null;}
   foreach(var go in mpMarkers.Values)if(go!=null)MpDestroyVisual(go);
   mpMarkers.Clear();MpClearTracks();mpTextureCache.Trim(true);mpClothMeshCache.Trim(true);
 }
 static bool MpVerify(X509Certificate? cert,SslPolicyErrors errors,string expectedPin){
   if(cert==null||(errors&(SslPolicyErrors.RemoteCertificateNameMismatch|SslPolicyErrors.RemoteCertificateNotAvailable))!=0)return false;
   using var c=new X509Certificate2(cert);
   return DateTime.UtcNow>=c.NotBefore.ToUniversalTime()&&DateTime.UtcNow<=c.NotAfter.ToUniversalTime()&&Convert.ToHexString(SHA256.HashData(c.RawData))==expectedPin;
 }
 static async Task MpSend(Stream s,object value,CancellationToken ct){
   byte[] b=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)+"\n");
   await s.WriteAsync(b,ct);await s.FlushAsync(ct);
 }
 sealed class MpReader {
   readonly Stream stream;readonly byte[] buffer=new byte[8192];int start,end;
   public MpReader(Stream stream){this.stream=stream;}
   // One decoder per ordered connection, enabled only by negotiated welcome.
   public MultiplayerProtocol.ManifestDecoder? ManifestDecoder;

   public async Task<JsonDocument> Read(CancellationToken ct){
     using var frame=new MemoryStream(4096);
     while(frame.Length<49152){
       if(start==end){end=await stream.ReadAsync(buffer.AsMemory(),ct);start=0;if(end==0)throw new IOException("Relay disconnected");}
       int newline=Array.IndexOf(buffer,(byte)10,start,end-start);
       int stop=newline<0?end:newline;
       if(frame.Length+stop-start>49152)throw new IOException("Oversized relay message");
       frame.Write(buffer,start,stop-start);start=stop+(newline<0?0:1);
       if(newline>=0)return JsonDocument.Parse(frame.ToArray());
     }
     throw new IOException("Oversized relay message");
   }
 }
 static async Task MpTransmit(Stream ssl,bool visual,CancellationToken ct,bool pipeline=false,bool independent=false,bool rigidCapable=false,bool extendedRig=false){
   var parkCommand=ParkTakeCommand();if(parkCommand!=null){await MpSend(ssl,parkCommand,ct);return;}
   float[]? pos,rot;string? rig,rig2,parts,look,equipment,equipment2,garments,rigid;long seq,tick;
   lock(mpLock){pos=mpPosition;rot=mpRotation;rig=mpRigFrame;rig2=mpStableFrame;parts=mpPartsFrame;look=mpLookFrame;seq=mpPoseSeq;tick=mpSampleTick;equipment=mpEquipmentFrame;equipment2=mpWideEquipmentFrame;garments=mpGarmentFrame;rigid=mpRigidFrame;}
   if(!extendedRig&&rig2!=null&&rig2.Length>1536)rig2=rig2[..1536];
   if(pos==null||rot==null){await MpSend(ssl,new{type="idle"},ct);return;}
   if(visual&&!pipeline&&look!=null)look=string.Join(";",look.Split(';').Where(x=>!x.StartsWith("boots:",StringComparison.Ordinal)));
   if(extendedRig&&rigidCapable)await MpSend(ssl,new{type="pose",position=pos,rotation=rot,rig,rig2,parts,look,seq,tick,equipment,garments,rigid,equipment2},ct);
   else if(rigidCapable)await MpSend(ssl,new{type="pose",position=pos,rotation=rot,rig,rig2,parts,look,seq,tick,equipment,garments,rigid},ct);
   else if(independent)await MpSend(ssl,new{type="pose",position=pos,rotation=rot,rig,rig2,parts,look,seq,tick,equipment,garments},ct);
   else if(visual)await MpSend(ssl,new{type="pose",position=pos,rotation=rot,rig,rig2,parts,look,seq},ct);
   else await MpSend(ssl,new{type="pose",position=pos,rotation=rot,rig},ct);
 }
 static async Task MpReceiveSnapshot(MpReader reader,CancellationToken ct){
   using var r=await reader.Read(ct);
   if(r.RootElement.GetProperty("type").GetString()!="snapshot")throw new IOException("Invalid relay response");
   ParkReceive(r.RootElement);
   // Decode before the latest-state handoff; the main thread may skip frames.
   using var decoded=reader.ManifestDecoder==null?null:JsonDocument.Parse(reader.ManifestDecoder.Decode(r.RootElement.GetRawText()));
   var list=(decoded??r).RootElement.GetProperty("players").Deserialize<Peer[]>()??Array.Empty<Peer>();
   double received=MpClock;foreach(var peer in list)peer.received=received;
   lock(mpLock)mpPeers=list.Where(p=>ValidPose(p.pose)&&p.id!=null&&p.id.Length==12&&p.id.All(Uri.IsHexDigit)&&p.name!=null&&MpValidName(p.name)).Take(7).ToArray();
 }
 static async Task MpPipeline(Stream ssl,MpReader reader,CancellationToken ct,bool push=false,bool independent=false,bool rigidCapable=false,bool extendedRig=false){
   using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
   using var permits=new SemaphoreSlim(8,8);
   async Task Writer(){
     while(!linked.IsCancellationRequested){
       using var deadline=CancellationTokenSource.CreateLinkedTokenSource(linked.Token);deadline.CancelAfter(5000);
       if(!push)await permits.WaitAsync(deadline.Token);await MpTransmit(ssl,true,deadline.Token,true,independent,rigidCapable,extendedRig);
       await Task.Delay(push?34:67,linked.Token);
     }
   }
   async Task Reader(){
     while(!linked.IsCancellationRequested){
       using var deadline=CancellationTokenSource.CreateLinkedTokenSource(linked.Token);deadline.CancelAfter(5000);
       await MpReceiveSnapshot(reader,deadline.Token);if(!push)permits.Release();
     }
   }
   var write=Writer();var read=Reader();
   try{var done=await Task.WhenAny(write,read);await done;}
   finally{linked.Cancel();try{await Task.WhenAll(write,read);}catch(OperationCanceledException){}}
 }
 static async Task MpConnect(CancellationToken ct,string? expected){
   string stage="configuration";
   try{
     string app=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_APP")??throw new IOException("Missing application directory");
     var endpoint=new MultiplayerProtocol.RelayEndpoint(MpHost,47649,MpPin,true);
     string token="";
     string home=Environment.GetEnvironmentVariable("JIBBERS_STUDIO_HOME")!;
     using var load=JsonDocument.Parse(File.ReadAllText(Path.Combine(home,"profile","loadout.json")));
     var mapRecord=load.RootElement.GetProperty("map");string id=mapRecord.GetProperty("id").GetString()!;string mapName=mapRecord.GetProperty("name").GetString()??id;
     string hash;
     if(id=="stock"){
       using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
       digest.AppendData(Encoding.UTF8.GetBytes("Jibbers stock map v1"));
       var dir=Path.Combine(home,"profile","runtime","Jibbers_Data");
       foreach(var file in new[]{"level3","sharedassets1.assets","sharedassets3.assets"}){
         using var input=File.OpenRead(Path.Combine(dir,file));
         using var part=SHA256.Create();digest.AppendData(part.ComputeHash(input));
       }
       hash=Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant();
     }else{
       if(string.IsNullOrEmpty(id)||id.Length>16||!id.All(c=>c>='0'&&c<='9'))throw new IOException("Invalid map identifier");
       string[] paths=Directory.GetFiles(Path.Combine(home,"library","mods",id),"*.jbrmap",SearchOption.AllDirectories);
       if(paths.Length!=1)throw new IOException("Map source not unique");
       using var f=File.OpenRead(paths[0]);using var sha=SHA256.Create();hash=Convert.ToHexString(sha.ComputeHash(f)).ToLowerInvariant();
     }
     if(expected!=null&&hash!=expected)throw new IOException("Selected session map version differs");
     stage="tcp";L.LogInfo("MP_TCP_BEGIN");using var tcp=new TcpClient();using var connectDeadline=CancellationTokenSource.CreateLinkedTokenSource(ct);connectDeadline.CancelAfter(8000);await tcp.ConnectAsync(endpoint.Host,endpoint.Port,connectDeadline.Token);tcp.NoDelay=true;
     stage="tls";L.LogInfo("MP_TCP_OK");using var ssl=new SslStream(tcp.GetStream(),false,(_,cert,_,errors)=>MpVerify(cert,errors,endpoint.Pin));
     await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=endpoint.Host,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13},connectDeadline.Token);
     stage="join";L.LogInfo("MP_TLS_OK");string name=MpPlayerName();
     await MpSend(ssl,new{type="join",version=1,token,map=hash,name,map_id=id,map_name=mapName,visual=2,pipeline=1,push=1,independent=1,appearance=1,rigid=1,extended_rig=1,manifest_cache=1,sport_mesh=1,objects=1},connectDeadline.Token);
     var reader=new MpReader(ssl);bool visual=false,pipeline=false,push=false,independent=false,extendedRig=false;using(var reply=await reader.Read(connectDeadline.Token)){
       if(reply.RootElement.GetProperty("type").GetString()!="welcome")throw new IOException("Join rejected");
       ParkWelcome(reply.RootElement);
       visual=reply.RootElement.TryGetProperty("visual",out var v)&&v.GetInt32()==2;
       pipeline=visual&&reply.RootElement.TryGetProperty("pipeline",out var pl)&&pl.GetInt32()==1;
       push=visual&&reply.RootElement.TryGetProperty("push",out var pu)&&pu.GetInt32()==1;
       independent=push&&reply.RootElement.TryGetProperty("independent",out var ind)&&ind.GetInt32()==1;
       mpRigidCapable=independent&&reply.RootElement.TryGetProperty("rigid",out var rc)&&rc.GetInt32()==1;
       extendedRig=independent&&reply.RootElement.TryGetProperty("extended_rig",out var er)&&er.GetInt32()==1;
       mpSportCapable=extendedRig&&reply.RootElement.TryGetProperty("sport_mesh",out var sm)&&sm.GetInt32()==1;
       if(independent&&reply.RootElement.TryGetProperty("manifest_cache",out var mc)&&mc.GetInt32()==1){
         reader.ManifestDecoder=new MultiplayerProtocol.ManifestDecoder();
         L.LogInfo("MP_MANIFEST_CACHE_NEGOTIATED");
       }
       if(independent&&reply.RootElement.TryGetProperty("appearance",out var ap)&&ap.GetInt32()==1){
         var sid=reply.RootElement.GetProperty("id").GetString();var key=reply.RootElement.GetProperty("asset_key").GetString();
         if(sid!=null&&sid.Length==12&&sid.All(Uri.IsHexDigit)&&key!=null&&key.Length==48&&key.All(Uri.IsHexDigit))lock(mpLock)mpClothSession=new ClothSession(token,sid,key,ct,endpoint);
       }
     }
     stage="sync";lock(mpLock){mpStatus="Connected";mpConnectedHash=hash;}
     L.LogInfo("MP_CONNECTED");
     if(push||pipeline){L.LogInfo(push?"MP_PUSH_SYNC_30HZ":"MP_PIPELINED_SYNC");await MpPipeline(ssl,reader,ct,push,independent,mpRigidCapable,extendedRig);}
     else while(!ct.IsCancellationRequested){
       using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(5000);
       await MpTransmit(ssl,visual,deadline.Token);await MpReceiveSnapshot(reader,deadline.Token);await Task.Delay(65,ct);
     }
    }catch(OperationCanceledException){if(!ct.IsCancellationRequested){L.LogWarning("JMS-MP-01 MP_TIMEOUT stage="+stage+"; retry or export diagnostics");lock(mpLock)mpStatus="JMS-MP-01 Timeout / "+stage+" - retry";}}
   catch(Exception e){
     string code=stage=="tls"?"JMS-MP-02":stage=="join"?"JMS-MP-03":stage=="configuration"?"JMS-MP-04":"JMS-MP-05";
     // Export diagnostics redacts local paths and credentials. Avoid printing
     // network payloads or session keys; exception details only.
     L.LogWarning(code+" MP_CONNECTION_ERROR stage="+stage+" type="+e.GetType().Name+" detail="+e.Message+" stack="+e.StackTrace);
     lock(mpLock)mpStatus=code+" Failed / "+stage+" - export diagnostics";
   }
   finally{lock(mpLock){ParkResetLocked();mpSportCapable=false;mpRigidCapable=false;mpClothSession=null;mpConnectedHash=null;mpPeers=Array.Empty<Peer>();if(mpStatus=="Connected"||mpStatus=="Connecting")mpStatus="Disconnected";}L.LogInfo("MP_DISCONNECTED");}
 }
 static double mpPerfNext;
 static void MpPerf(string stage,double began){
   double now=MpClock,ms=(now-began)*1000;
   if(ms>=20&&now>=mpPerfNext){mpPerfNext=now+1;L.LogInfo($"MP_PERF_{stage} ms={ms:F1}");}
 }
 static void MpTick(){
   MpPreviewTick();MpStitchPreviewTick();MpVerifyTeleport();MpSessionTick();MpLookTick();MpGarmentTick();MpRemoteRigidTick();
   if(lastScene!=3){if(mpTask!=null&&!mpTask.IsCompleted||mpPendingAvatar!=null||mpMarkers.Count>0)MpLeave();return;}
   if(mpTask!=null&&!mpTask.IsCompleted){
     var rider=MpFindRider();
     if(rider!=null&&rider.position.y>-1000&&rider.position.y<10000&&Math.Abs(rider.position.x)<10000&&Math.Abs(rider.position.z)<10000){
       var p=rider.position;var q=rider.rotation;
       if(Time.realtimeSinceStartup>=mpRigNext){mpRigNext=Time.realtimeSinceStartup+.033f;double captureStarted=MpClock;var frame=MpCaptureRig(rider);var stableFrame=MpCaptureRig(rider,true);var parts=MpCaptureParts();var look=MpLocalLook();var rigid=mpRigidCapable?MpCaptureRigid():null;var garments=MpLocalGarments();lock(mpLock){mpPosition=new[]{p.x,p.y,p.z};mpRotation=new[]{q.x,q.y,q.z,q.w};mpRigFrame=frame;mpStableFrame=stableFrame;mpPartsFrame=parts;mpLookFrame=look;mpEquipmentFrame=MpCaptureEquipment();mpWideEquipmentFrame=MpCaptureWideEquipment();mpGarmentFrame=garments;mpRigidFrame=rigid;mpSampleTick=(long)(MpClock*1000);mpPoseSeq++;}MpPerf("CAPTURE",captureStarted);}
       if(!mpPoseLogged||Time.realtimeSinceStartup>=mpNextPoseLog){mpPoseLogged=true;mpNextPoseLog=Time.realtimeSinceStartup+3;L.LogInfo($"MP_LOCAL_RIDER {rider.name} {p.x:F2} {p.y:F2} {p.z:F2}");}
     }else{lock(mpLock){mpPosition=null;mpRotation=null;mpRigFrame=null;}}
   }
   Peer[] peers;lock(mpLock)peers=mpPeers;
   double transferStarted=MpClock;MpClothTransferTick(peers);MpSportTick(peers);MpPerf("CLOTH",transferStarted);
   foreach(var key in mpMarkers.Keys.ToArray())if(!peers.Any(p=>p.id==key)){if(mpMarkers[key]!=null)MpDestroyVisual(mpMarkers[key]);mpMarkers.Remove(key);MpClearTrack(key);}
   foreach(var key in mpTracks.Keys.ToArray())if(!peers.Any(p=>p.id==key))MpClearTrack(key);
   bool builtThisFrame=MpAdvanceAvatar(peers),appearanceThisFrame=false;
   foreach(var peer in peers){
     var p=peer.pose!;var effective=p.rig2??p.rig;var pos=new Vector3(p.position[0],p.position[1],p.position[2]);
     mpMarkers.TryGetValue(peer.id,out var go);
     if(!mpTracks.TryGetValue(peer.id,out var track))mpTracks[peer.id]=track=new MpTrack();
     string visualKey=track.VisualKey(peer);
     string? reason=go==null?"new":MpRigNeedsRebuild(go,effective,visualKey)?"rig-or-look":MpIndependentChanged(go,p.equipment2??p.equipment,p.equipment2!=null)?"equipment":MpClothNeedsRebuild(go,peer)?"cloth":null;
     // Require a persistent appearance/topology change. A brief respawn or
     // renderer activation change must not rebuild a complete rider.
     string? pending=reason=="rig-or-look"?reason+"|"+visualKey:reason;
     bool settled=track.visualGate.Ready(pending,MpClock,reason=="rig-or-look"?2.5:reason=="equipment"?1.0:0);
     if(reason!=null&&settled&&mpPendingAvatar==null&&!builtThisFrame&&Time.realtimeSinceStartup>=track.nextBuildAttempt&&(go==null||!mpVisualRetry.TryGetValue(go.GetInstanceID(),out var nextBuild)||Time.realtimeSinceStartup>=nextBuild)){
       mpPendingAvatar=new PendingAvatar(peer,reason);
     }
     track.Push(peer);
     if(go==null)continue;
     track.Render(go,MpClock);
     // Appearance resolution is asynchronous but material/texture binding is
     // expensive on the game thread. Retry at most twice per second per peer.
     if(!builtThisFrame&&!appearanceThisFrame&&Time.realtimeSinceStartup>=track.nextAppearance){
       appearanceThisFrame=true;
       track.nextAppearance=Time.realtimeSinceStartup+.5f;
       double began=MpClock;
       MpRetryIndependentEquipment(go,p.equipment2??p.equipment,effective,p.equipment2!=null);
       MpApplyRemoteSport(go,peer);MpApplyRemoteLook(go,track.displayedLook);MpApplyRemoteRigid(go,p.rigid);
       double ms=(MpClock-began)*1000;
       if(ms>=20)L.LogInfo($"MP_PERF_APPEARANCE ms={ms:F1}");
     }
     if(Time.realtimeSinceStartup>=track.nextGarments){track.nextGarments=Time.realtimeSinceStartup+1;MpQueueGarments(p.garments);}
     MpNameplate(track,go,peer.name);
   }
   if(open&&tab==4&&Time.realtimeSinceStartup>mpNextRefresh){mpNextRefresh=Time.realtimeSinceStartup+1;Refresh();}
 }
}

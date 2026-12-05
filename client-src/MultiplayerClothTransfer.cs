using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using UnityEngine;
public sealed partial class MenuPlugin {
 sealed record ClothSession(string token,string id,string key,CancellationToken ct,MultiplayerProtocol.RelayEndpoint endpoint);
 sealed record ClothFetch(string peer,string hash,byte[] bytes);
 static ClothSession? mpClothSession,mpClothSeen;
 static Task<string>? mpClothUpload;
 static Task<ClothFetch>? mpClothFetch;
 static readonly Dictionary<string,(string hash,MpClothSnapshot snapshot)> mpClothCache=new();
 static readonly Dictionary<int,string> mpRenderedCloth=new();
 static readonly Dictionary<string,float> mpClothRetry=new();
 static readonly Dictionary<string,(string hash,float until)> mpClothRenderRetry=new();
 static string? mpClothLocalKey;
 static float mpClothCaptureAt;
 static async Task<JsonDocument> MpReadAssetHeader(Stream stream,CancellationToken ct){
   using var buf=new MemoryStream();var b=new byte[1];
   while(buf.Length<2048){
     if(await stream.ReadAsync(b.AsMemory(),ct)==0)throw new IOException("Asset connection closed");
     if(b[0]==10)return JsonDocument.Parse(buf.ToArray());
     buf.WriteByte(b[0]);
   }
   throw new IOException("Oversize asset header");
 }
 static async Task<T> MpWithAsset<T>(ClothSession session,Func<SslStream,CancellationToken,Task<T>> work){
   using var deadline=CancellationTokenSource.CreateLinkedTokenSource(session.ct);deadline.CancelAfter(20000);
   var ct=deadline.Token;
   using var tcp=new TcpClient();await tcp.ConnectAsync(session.endpoint.Host,session.endpoint.Port,ct);tcp.NoDelay=true;
   using var ssl=new SslStream(tcp.GetStream(),false,(_,cert,_,errors)=>MpVerify(cert,errors,session.endpoint.Pin));
   await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=session.endpoint.Host,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13},ct);
   return await work(ssl,ct);
 }
 static Task<string> MpUploadCloth(ClothSession session,byte[] bytes)=>MpWithAsset(session,async(ssl,ct)=>{
   var hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
   await MpSend(ssl,new{type="cloth-put",version=1,token=session.token,id=session.id,asset_key=session.key,sha256=hash,size=bytes.Length},ct);
   await ssl.WriteAsync(bytes.AsMemory(),ct);await ssl.FlushAsync(ct);
   using var reply=await MpReadAssetHeader(ssl,ct);
   if(reply.RootElement.GetProperty("type").GetString()!="cloth-ok"||reply.RootElement.GetProperty("sha256").GetString()!=hash)throw new IOException("Cloth upload rejected");
   return hash;
 });
 static Task<ClothFetch> MpFetchCloth(ClothSession session,string peer,string hash)=>MpWithAsset(session,async(ssl,ct)=>{
   await MpSend(ssl,new{type="cloth-get",version=1,token=session.token,id=session.id,asset_key=session.key,peer,sha256=hash},ct);
   using var reply=await MpReadAssetHeader(ssl,ct);var r=reply.RootElement;
   if(r.GetProperty("type").GetString()!="cloth-data"||r.GetProperty("sha256").GetString()!=hash)throw new IOException("Cloth not available");
   int size=r.GetProperty("size").GetInt32();if(size<6||size>MpClothMaxBytes)throw new IOException("Cloth size invalid");
   var bytes=new byte[size];int off=0;
   while(off<size){int n=await ssl.ReadAsync(bytes.AsMemory(off,size-off),ct);if(n==0)throw new IOException("Truncated cloth");off+=n;}
   if(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()!=hash)throw new IOException("Cloth digest mismatch");
   return new ClothFetch(peer,hash,bytes);
 });
 static void MpClothTransferTick(Peer[] peers){
   ClothSession? session;lock(mpLock)session=mpClothSession;
   if(!ReferenceEquals(session,mpClothSeen)){
     // Observe any old tasks before dropping the references.
     if(mpClothUpload!=null)_=mpClothUpload.ContinueWith(t=>{_ = t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
     if(mpClothFetch!=null)_=mpClothFetch.ContinueWith(t=>{_ = t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
     mpClothUpload=null;mpClothFetch=null;mpClothCache.Clear();mpClothRetry.Clear();mpClothRenderRetry.Clear();mpClothLocalKey=null;mpClothCaptureAt=Time.realtimeSinceStartup+2;mpClothSeen=session;
   }
   if(session==null||session.ct.IsCancellationRequested)return;
   foreach(var id in mpClothCache.Keys.ToArray())if(!peers.Any(p=>p.id==id))mpClothCache.Remove(id);
   foreach(var id in mpClothRenderRetry.Keys.ToArray())if(!peers.Any(p=>p.id==id))mpClothRenderRetry.Remove(id);
   foreach(var id in mpClothRetry.Keys.ToArray())if(!peers.Any(p=>p.id==id))mpClothRetry.Remove(id);
   if(mpClothUpload!=null&&mpClothUpload.IsCompleted){
     try{var hash=mpClothUpload.GetAwaiter().GetResult();L.LogInfo("MP_CLOTH_UPLOADED "+hash[..12]);}
     catch{mpClothLocalKey=null;mpClothCaptureAt=Time.realtimeSinceStartup+10;L.LogWarning("MP_CLOTH_UPLOAD_FAILED");}
     mpClothUpload=null;
   }
   if(mpClothFetch!=null&&mpClothFetch.IsCompleted){
     try{
       var fetched=mpClothFetch.GetAwaiter().GetResult();
       if(peers.Any(p=>p.id==fetched.peer&&p.pose?.cloth==fetched.hash)){
         var snapshot=MpDecodeStitch(fetched.bytes);mpClothCache[fetched.peer]=(fetched.hash,snapshot);
         L.LogInfo($"MP_CLOTH_DOWNLOADED bytes={fetched.bytes.Length} pieces={snapshot.pieces.Count}");
       }
     }catch(Exception ex){L.LogWarning("MP_CLOTH_FETCH_FAILED "+ex.GetType().Name);}
     mpClothFetch=null;
   }
   if(!WardrobeTransactionPending&&mpClothUpload==null&&Time.realtimeSinceStartup>=mpClothCaptureAt){
     var hips=MpFindRider();string key=MpLocalGarments()+"|"+MpLocalLook()+"|"+(clothSessionChoice?.choice??"");
     mpClothCaptureAt=Time.realtimeSinceStartup+1;
     if(hips!=null&&key!=mpClothLocalKey){
       mpClothCaptureAt=Time.realtimeSinceStartup+6;
       try{
         var bytes=MpEncodeStitch(MpCaptureStitchedCloth(hips));MpDecodeStitch(bytes);
         mpClothLocalKey=key;mpClothUpload=Task.Run(()=>MpUploadCloth(session,bytes));
       }catch(Exception ex){L.LogWarning("MP_CLOTH_CAPTURE_DEFERRED "+ex.GetType().Name);}
     }
   }
   if(mpClothFetch==null){
     foreach(var p in peers){
       var hash=p.pose?.cloth;
       if(hash==null||!MpDigest(hash)||mpClothCache.TryGetValue(p.id,out var existing)&&existing.hash==hash||mpClothRetry.TryGetValue(p.id,out var retry)&&Time.realtimeSinceStartup<retry)continue;
       mpClothRetry[p.id]=Time.realtimeSinceStartup+10;var peer=p.id;
       mpClothFetch=Task.Run(()=>MpFetchCloth(session,peer,hash));break;
     }
   }
 }
 static MpClothSnapshot? MpPeerCloth(Peer peer){
   if(peer.pose?.cloth==null||mpClothRenderRetry.TryGetValue(peer.id,out var retry)&&retry.hash==peer.pose.cloth&&Time.realtimeSinceStartup<retry.until)return null;
   return mpClothCache.TryGetValue(peer.id,out var x)&&x.hash==peer.pose.cloth?x.snapshot:null;
 }
 static bool MpClothNeedsRebuild(GameObject go,Peer peer){
   var ready=MpPeerCloth(peer);return ready!=null&&(!mpRenderedCloth.TryGetValue(go.GetInstanceID(),out var hash)||hash!=peer.pose!.cloth);
 }
}

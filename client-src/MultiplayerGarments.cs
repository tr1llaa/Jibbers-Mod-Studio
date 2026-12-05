using UnityEngine;
using System.Diagnostics;
using System.Security.Cryptography;
public sealed partial class MenuPlugin {
 static float mpGarmentNext,mpGarmentJobTime;
 static string mpGarments="";
 static Process? mpGarmentJob;
 static readonly Queue<(string slot,int mid,string parent,string hash)> mpGarmentQueue=new();
 static readonly HashSet<string> mpGarmentRequested=new();
 static bool MpDigest(string x)=>x.Length==64&&x.All(c=>c is >= '0' and <= '9'||c is >= 'a' and <= 'f');
 static string MpLocalGarments(){if(WardrobeTransactionPending)return mpGarments;
   if(Time.realtimeSinceStartup<mpGarmentNext)return mpGarments;
   mpGarmentNext=Time.realtimeSinceStartup+2;
   var rows=new List<string>();
   foreach(var slot in new[]{"top","pants"}){
     string? parentValue=slot=="top"&&wardrobeNativeChoice!=null?wardrobeNativeChoice.parent:installed.TryGetValue(slot,out var record)&&record.TryGetProperty("cloth_parent",out var p)?p.GetString():null;
     if(!Guid.TryParse(parentValue,out var id))continue;
     var parent=id.ToString("D");
     var entry=entries.FirstOrDefault(e=>e.kind=="model"&&e.slot==slot&&e.compatibility=="cloth-model"&&e.id>0&&string.Equals(e.parent,parent,StringComparison.OrdinalIgnoreCase));
     if(entry==null||!File.Exists(entry.geometry)||new FileInfo(entry.geometry).Length>1024*1024)continue;
     try{
       var info=new FileInfo(entry.geometry);
       if(!mpLocalSkinHashes.TryGetValue(entry.geometry,out var cached)||cached.ticks!=info.LastWriteTimeUtc.Ticks||cached.length!=info.Length){
         cached=(info.LastWriteTimeUtc.Ticks,info.Length,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry.geometry))).ToLowerInvariant());
         mpLocalSkinHashes[entry.geometry]=cached;
       }
       var hash=cached.hash;
       rows.Add(slot+":"+entry.id+":"+parent+":"+hash);
     }catch(IOException){}
   }
   return mpGarments=string.Join(";",rows);
 }
 static string MpGarmentPath(string slot,string parent,string hash)=>Path.Combine(MpConfig,"garments",slot+"-"+parent+"-"+hash+".json");
 static void MpQueueGarments(string? manifest){
   if(string.IsNullOrEmpty(manifest)||manifest.Length>256)return;
   var seen=new HashSet<string>();
   foreach(var row in manifest.Split(';')){
     var f=row.Split(':');
     if(f.Length!=4||f[0]!="top"&&f[0]!="pants"||!seen.Add(f[0])||!int.TryParse(f[1],out var mid)||mid<=0||!Guid.TryParse(f[2],out var id)||id.ToString("D")!=f[2]||!MpDigest(f[3]))continue;
     var path=MpGarmentPath(f[0],f[2],f[3]);
     if(File.Exists(path)&&File.Exists(Path.ChangeExtension(path,".topology.json")))continue;
     if(mpGarmentRequested.Count<16&&mpGarmentRequested.Add(row))mpGarmentQueue.Enqueue((f[0],mid,f[2],f[3]));
   }
 }
 static void MpGarmentTick(){
   if(mpGarmentJob!=null){
     if(!mpGarmentJob.HasExited){if(Time.realtimeSinceStartup-mpGarmentJobTime>90)try{mpGarmentJob.Kill();}catch{}return;}
     L.LogInfo(mpGarmentJob.ExitCode==0?"MP_GARMENT_READY":"MP_GARMENT_UNAVAILABLE");
     mpGarmentJob.Dispose();mpGarmentJob=null;
   }
   if(mpTask==null||mpTask.IsCompleted){mpGarmentQueue.Clear();mpGarmentRequested.Clear();return;}
   if(mpGarmentQueue.Count==0||mpRigidJob!=null&&!mpRigidJob.HasExited||mpLookJob!=null&&!mpLookJob.HasExited||storeProcess!=null&&!storeProcess.HasExited||mpSessionProcess!=null&&!mpSessionProcess.HasExited)return;
   var (slot,mid,parent,hash)=mpGarmentQueue.Dequeue();
   try{
     var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
     foreach(var arg in new[]{Bridge,"resolve-peer-garment",slot,mid.ToString(),parent,hash})psi.ArgumentList.Add(arg);
     foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
     mpGarmentJob=Process.Start(psi);mpGarmentJobTime=Time.realtimeSinceStartup;
   }catch(Exception){L.LogWarning("MP_GARMENT_HELPER_FAILED");}
 }
}

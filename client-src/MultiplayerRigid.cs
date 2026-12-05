using UnityEngine;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
public sealed partial class MenuPlugin {
 static volatile bool mpRigidCapable;
 static float mpRigidCaptureAt;
 static string mpRigidLocal="";
 static readonly string[] mpRigidSlots={"helmet","goggles","accessory"};
 sealed record RemoteRigid(string slot,int model,Guid parent,string geometry,int skin,string texture,Vector3 pos,Quaternion rot,float scale,Color32 tint,float rough,float metal){
   public string Key=>slot+":"+model+":"+parent.ToString("D")+":"+geometry+":"+skin+":"+texture;
 }
 static readonly Dictionary<int,(string manifest,List<RigidInstance> models)> mpRemoteRigid=new();
 static readonly Dictionary<string,float> mpRigidRetry=new();
 static readonly Dictionary<int,float> mpRigidRenderRetry=new();
 static Process? mpRigidJob;
 static float mpRigidJobAt;
 static bool MpIsCustomRigid(Renderer renderer)=>rigidActive.Values.Any(r=>r.root!=null&&renderer.transform.IsChildOf(r.root.transform));
 static string MpCaptureRigid(){
   if(Time.realtimeSinceStartup<mpRigidCaptureAt)return mpRigidLocal;
   mpRigidCaptureAt=Time.realtimeSinceStartup+1;
   using var stream=new MemoryStream();using var w=new BinaryWriter(stream);var sentSlots=new HashSet<int>();
   foreach(var pair in rigidActive.OrderBy(x=>x.Key)){
     var r=pair.Value;var e=r.entry;int slot=Array.IndexOf(mpRigidSlots,e.slot);
     if(slot<0||r.root==null||r.attach==null||!r.attach.name.StartsWith("QuickRigCharacter_",StringComparison.Ordinal)||!Guid.TryParse(e.parent,out var parent)||e.id<=0)continue;
     var model=entries.FirstOrDefault(x=>x.kind=="model"&&x.geometry==e.geometry&&x.parent==e.parent&&x.id>0);
     if(model==null)continue;
     string hash=Path.GetFileNameWithoutExtension(e.geometry).Split('-').Last();
     if(!MpDigest(hash))continue;
     var t=r.root.transform;var p=t.localPosition;var q=t.localRotation.normalized;float scale=t.localScale.x;
     if(!MpFinite(p,.5f)||!float.IsFinite(scale)||scale<.75f||scale>1.25f)continue;
     try{
       var tex=new byte[32];
       if(e.path.Length>0){var info=new FileInfo(e.path);if(!info.Exists||info.Length>32*1024*1024)continue;
         if(!mpLocalSkinHashes.TryGetValue(e.path,out var cached)||cached.ticks!=info.LastWriteTimeUtc.Ticks||cached.length!=info.Length){
           cached=(info.LastWriteTimeUtc.Ticks,info.Length,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(e.path))).ToLowerInvariant());mpLocalSkinHashes[e.path]=cached;
         }tex=Convert.FromHexString(cached.hash);}
       ColorUtility.TryParseHtmlString(e.color,out var tint);Color32 c=tint;
       byte Unit(float v)=>(byte)Mathf.RoundToInt((float.IsFinite(v)?Math.Clamp(v,0,1):0)*255);
       if(!sentSlots.Add(slot))continue;w.Write((byte)slot);w.Write(model.id);w.Write(parent.ToByteArray());w.Write(Convert.FromHexString(hash));w.Write(e.id);w.Write(tex);
       foreach(float v in new[]{p.x,p.y,p.z})w.Write((short)Mathf.RoundToInt(v*1000));
       foreach(float v in new[]{q.x,q.y,q.z,q.w})w.Write((short)Mathf.RoundToInt(v*32767));
       w.Write((ushort)Mathf.RoundToInt(scale*1000));w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);w.Write(Unit(e.roughness));w.Write(Unit(e.metallic));
     }catch(Exception ex){L.LogWarning("MP_RIGID_CAPTURE_FAILED "+ex.GetType().Name);}
   }
   return mpRigidLocal=Convert.ToBase64String(stream.ToArray());
 }
 static List<RemoteRigid> MpDecodeRigid(string manifest){
   var result=new List<RemoteRigid>();
   if(manifest.Length>444)throw new InvalidDataException("Rigid manifest size");
   var bytes=Convert.FromBase64String(manifest);
   if(bytes.Length%111!=0||bytes.Length>333)throw new InvalidDataException("Rigid manifest length");
   using var r=new BinaryReader(new MemoryStream(bytes));var slots=new HashSet<int>();
   while(r.BaseStream.Position<bytes.Length){
     int slot=r.ReadByte(),mid=r.ReadInt32();var parent=new Guid(r.ReadBytes(16));string geom=Convert.ToHexString(r.ReadBytes(32)).ToLowerInvariant();int skin=r.ReadInt32();string tex=Convert.ToHexString(r.ReadBytes(32)).ToLowerInvariant();
     var p=new Vector3(r.ReadInt16()/1000f,r.ReadInt16()/1000f,r.ReadInt16()/1000f);
     var q=new Quaternion(r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f);
     float scale=r.ReadUInt16()/1000f;var tint=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());float rough=r.ReadByte()/255f,metal=r.ReadByte()/255f;
     if(slot>=3||!slots.Add(slot)||mid<=0||skin<=0||parent==Guid.Empty||geom.All(c=>c=='0')||!MpFinite(p,.5f)||scale<.75f||scale>1.25f||Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)>.02f)throw new InvalidDataException("Invalid rigid record");
     result.Add(new(mpRigidSlots[slot],mid,parent,geom,skin,tex,p,q.normalized,scale,tint,rough,metal));
   }
   return result;
 }
 static string MpRigidModel(RemoteRigid r)=>Path.Combine(MpConfig,"rigid",r.parent.ToString("D")+"-"+r.geometry+".json");
 static string MpRigidTexture(RemoteRigid r)=>r.texture.All(c=>c=='0')?"":Path.Combine(MpConfig,"rigid",r.parent.ToString("D")+"-"+r.skin+"-"+r.texture+".png");
 static bool MpRigidReady(RemoteRigid r)=>File.Exists(MpRigidModel(r))&&(MpRigidTexture(r).Length==0||File.Exists(MpRigidTexture(r)));
 static bool MpVerifiedRigidFile(string path,string hash,int limit){
   var info=new FileInfo(path);if(!info.Exists||info.Length<1||info.Length>limit||(info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
   return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(hash,StringComparison.OrdinalIgnoreCase);
 }
 static void MpRigidResolve(RemoteRigid r){
   if(mpRigidRetry.Count>=64||mpRigidRetry.TryGetValue(r.Key,out var retry)&&Time.realtimeSinceStartup<retry||mpRigidJob!=null||mpLookJob!=null&&!mpLookJob.HasExited||mpGarmentJob!=null&&!mpGarmentJob.HasExited||storeProcess!=null&&!storeProcess.HasExited||mpSessionProcess!=null&&!mpSessionProcess.HasExited)return;
   mpRigidRetry[r.Key]=Time.realtimeSinceStartup+20;
   try{
     var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
     foreach(var arg in new[]{Bridge,"resolve-peer-rigid",r.slot,r.model.ToString(),r.parent.ToString("D"),r.geometry,r.skin.ToString(),r.texture})psi.ArgumentList.Add(arg);
     foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
     mpRigidJob=Process.Start(psi);mpRigidJobAt=Time.realtimeSinceStartup;
   }catch{L.LogWarning("MP_RIGID_RESOLVE_FAILED");}
 }
 static void MpRemoteRigidTick(){
   if(mpRigidJob!=null){
     if(!mpRigidJob.HasExited){if(Time.realtimeSinceStartup-mpRigidJobAt>90)try{mpRigidJob.Kill();}catch{}return;}
     L.LogInfo(mpRigidJob.ExitCode==0?"MP_RIGID_CACHE_READY":"MP_RIGID_CACHE_FAILED");mpRigidJob.Dispose();mpRigidJob=null;
   }
   if(mpTask==null||mpTask.IsCompleted){if(mpStitchPreview==null)mpRigidRetry.Clear();}
 }
 static void MpReleaseRigid(int id){
   mpRigidRenderRetry.Remove(id);
   if(mpRemoteRigid.Remove(id,out var state))foreach(var r in state.models)RigidDispose(r);
 }
 static void MpApplyRemoteRigid(GameObject go,string? manifest){
   if(manifest==null)return;
   int id=go.GetInstanceID();
   if(mpRemoteRigid.TryGetValue(id,out var state)&&state.manifest==manifest)return;
   if(mpRigidRenderRetry.TryGetValue(id,out var retry)&&Time.realtimeSinceStartup<retry)return;
   // Until the new set is ready, keep the previous appearance. Never rebuild the body.
   List<RigidInstance> created=new();
   try{
     var records=MpDecodeRigid(manifest);
     if(records.Count==0){MpReleaseRigid(id);mpRemoteRigid[id]=(manifest,created);return;}
     if(!mpRigTargets.TryGetValue(id,out var nodes))return;
     foreach(var record in records)if(!MpRigidReady(record)){MpRigidResolve(record);return;}
     foreach(var record in records){
       string path=MpRigidModel(record),tex=MpRigidTexture(record);
       if(!MpVerifiedRigidFile(path,record.geometry,RigidCacheLimit)||tex.Length>0&&!MpVerifiedRigidFile(tex,record.texture,32*1024*1024))throw new InvalidDataException("Remote rigid checksum mismatch");
       var data=JsonSerializer.Deserialize<RigidData>(File.ReadAllBytes(path))??throw new InvalidDataException("Remote rigid model missing");
       if(data.slot!=record.slot||!RigidAttachmentAllowed(data.slot,data.attach)||data.id!=record.parent.ToString("D")||data.parts.Length<1||data.parts.Length>8)throw new InvalidDataException("Remote rigid identity mismatch");
       CheckRigidRiderBudget(data,created);
       var e=new Entry{slot=record.slot,parent=data.id,name=data.id,geometry=path,path=tex,color=$"#{record.tint.r:X2}{record.tint.g:X2}{record.tint.b:X2}{record.tint.a:X2}",roughness=record.rough,metallic=record.metal};
       // Resolve the same native attachment on this build, then use its exact tracked peer joint.
       string joint="QuickRigCharacter_Head";
       if(data.attach!="head"){
         var localAnchor=FindRigidAnchor(data.attach,out _);
         if(localAnchor==null||!localAnchor.name.StartsWith("QuickRigCharacter_",StringComparison.Ordinal))throw new InvalidDataException("Native "+data.attach+" joint unavailable");
         joint=localAnchor.name;
       }
       if(!nodes.TryGetValue(MpHashText("joint/"+joint),out var anchor)||anchor==null)throw new InvalidDataException("Remote "+data.attach+" joint unavailable");
       var instance=new RigidInstance{entry=e,attach=anchor,root=new GameObject("Remote custom "+record.slot)};created.Add(instance);
       instance.root.SetActive(false);var t=instance.root.transform;t.SetParent(anchor,false);t.localPosition=record.pos;t.localRotation=record.rot;t.localScale=Vector3.one*record.scale;
       BuildRigidParts(instance,data,e);
     }
     MpReleaseRigid(id);foreach(var r in created)r.root.SetActive(true);
     mpRemoteRigid[id]=(manifest,created);L.LogInfo("MP_RIGID_RENDER models="+created.Count);
   }catch(Exception ex){foreach(var r in created)RigidDispose(r);mpRigidRenderRetry[id]=Time.realtimeSinceStartup+10;L.LogWarning("MP_RIGID_RENDER_FAILED "+ex);}
 }
}

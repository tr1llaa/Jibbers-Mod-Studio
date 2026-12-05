using UnityEngine;
using System.Security.Cryptography;
using System.Diagnostics;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 static string? mpPartTable,mpLastLook;
 static float mpNextLook;
 static readonly Dictionary<string,(long ticks,long length,string hash)> mpLocalSkinHashes=new();
 static readonly Dictionary<int,string> mpAppliedLooks=new();
 static readonly Dictionary<int,Dictionary<string,Texture2D>> mpLookTextures=new();
 // Preserve original pixels, mipmaps, sampling and texture names. Reference
 // ownership is per avatar; unused entries are bounded and reused on rebuild.
 static readonly MultiplayerProtocol.SharedAssetCache<Texture2D> mpTextureCache=new(256L*1024*1024,32,t=>{if(t!=null)Object.Destroy(t);});
 static Texture2D? MpAcquireLookTexture(int id,string key,string path,string textureName,string? hash=null){
   if(!mpLookTextures.TryGetValue(id,out var owned))mpLookTextures[id]=owned=new();
   var info=new FileInfo(path);if(!info.Exists||info.Length<=0||info.Length>32*1024*1024)return null;
   // A verified custom texture is keyed by its content digest. Stock files
   // have no advertised digest, so include local identity and modification.
   string cacheKey=hash!=null?"custom:"+key+":"+hash:"stock:"+path+":"+info.Length+":"+info.LastWriteTimeUtc.Ticks+":"+textureName;
   if(owned.TryGetValue(cacheKey,out var existing)&&existing!=null)return existing;
   var tex=mpTextureCache.Acquire(cacheKey);
   if(tex!=null){owned.Add(cacheKey,tex);return tex;}
   var bytes=File.ReadAllBytes(path);
   if(hash!=null&&!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash,StringComparison.OrdinalIgnoreCase))return null;
   tex=new Texture2D(2,2,TextureFormat.RGBA32,true);
   try{
     if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(bytes),false)||tex.width>4096||tex.height>4096){Object.Destroy(tex);return null;}
     tex.name=textureName;tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;
     // Account conservatively for both readable CPU and GPU mip chains.
     mpTextureCache.Add(cacheKey,tex,(long)tex.width*tex.height*12);
     owned.Add(cacheKey,tex);return tex;
   }catch{if(tex!=null)Object.Destroy(tex);throw;}
 }
 static readonly HashSet<string> mpRequestedLooks=new();
 static readonly Queue<(string slot,int id,string hash)> mpLookQueue=new();
 static Process? mpLookJob;
 static float mpLookJobStarted;
 static string MpVisualKey(string? frame,string? parts,string? look)=>(parts??MpRigKey(MpDecodeRig(frame).Keys))+"|"+look;
 static void MpRememberVisual(GameObject go,string? frame,string? parts,string? look){mpVisualRigKeys[go.GetInstanceID()]=MpVisualKey(frame,parts,look);mpVisualRetry[go.GetInstanceID()]=Time.realtimeSinceStartup+2;}
 static uint MpHashText(string text){uint h=2166136261;foreach(char c in text){h^=c;h=unchecked(h*16777619);}return h;}
 static uint MpMeshId(Renderer r){
   Mesh? mesh=null;var skin=r.TryCast<SkinnedMeshRenderer>();
   if(skin!=null)mesh=skin.sharedMesh;else{var filter=r.GetComponent<MeshFilter>();if(filter!=null)mesh=filter.sharedMesh;}
   return mesh==null?0:MpHashText(mesh.name+"|"+mesh.vertexCount);
 }
 static void MpCapturePartTable(){
   if(mpRigController==null){mpPartTable=null;return;}
   var root=mpRigController.transform;var parts=new Dictionary<uint,uint>();
   foreach(var r in mpRigController.GetComponentsInChildren<Renderer>(false)){
     if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||MpIsCustomRigid(r))continue;
     uint id=MpStableBoneId(r.transform,root),mesh=MpMeshId(r);
     if(mesh!=0&&mpStableSources.ContainsKey(id)&&parts.Count<40)parts[id]=mesh;
   }
   using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
   foreach(var pair in parts.OrderBy(x=>x.Key)){writer.Write(pair.Key);writer.Write(pair.Value);}
   mpPartTable=stream.Length==0?null:Convert.ToBase64String(stream.ToArray());
 }
 static string? MpCaptureParts()=>mpPartTable;
 static Dictionary<uint,uint>? MpDecodeParts(string? frame){
   if(string.IsNullOrEmpty(frame)||frame.Length>432)return null;
   try{var raw=Convert.FromBase64String(frame);if(raw.Length==0||raw.Length%8!=0||raw.Length>320)return null;
     using var reader=new BinaryReader(new MemoryStream(raw));var result=new Dictionary<uint,uint>();
     while(reader.BaseStream.Position<raw.Length)if(!result.TryAdd(reader.ReadUInt32(),reader.ReadUInt32()))return null;
     return result;
   }catch{return null;}
 }
 static string? MpLocalLook(){if(WardrobeTransactionPending)return mpLastLook;
   if(Time.realtimeSinceStartup<mpNextLook)return mpLastLook;
   mpNextLook=Time.realtimeSinceStartup+2;
   var records=new List<string>();
   foreach(var slot in targets.Keys.OrderBy(x=>x)){
     try{
       Entry? item=null;
       if(slot=="top"&&clothSessionChoice!=null)item=clothSessionChoice;
       else if(session.TryGetValue(slot,out var s))item=s;
       else if(installed.TryGetValue(slot,out var rec)&&rec.TryGetProperty("cloth_choice",out var choice)){
         item=entries.FirstOrDefault(x=>x.kind=="skin"&&x.slot==slot&&x.choice.Length>0&&x.choice==choice.GetString());
       }
       else if(InstalledEnabled(slot)){
         var id=InstalledId(slot);var options=entries.Where(x=>x.kind=="skin"&&x.slot==slot&&x.id==id).ToList();
         item=options.FirstOrDefault(x=>x.name==InstalledName(slot));if(item==null&&options.Count==1)item=options[0];
       }
       if(item==null||item.id<=0||!File.Exists(item.path)||new FileInfo(item.path).Length>32*1024*1024)continue;
       var info=new FileInfo(item.path);if(!mpLocalSkinHashes.TryGetValue(item.path,out var cached)||cached.ticks!=info.LastWriteTimeUtc.Ticks||cached.length!=info.Length){using var f=File.OpenRead(item.path);using var sha=SHA256.Create();cached=(info.LastWriteTimeUtc.Ticks,info.Length,Convert.ToHexString(sha.ComputeHash(f)).ToLowerInvariant());mpLocalSkinHashes[item.path]=cached;}var hash=cached.hash;
       records.Add(slot+":"+item.id+":"+hash);
     }catch(Exception ex){L.LogWarning("MP_LOOK_CAPTURE_FAILED "+slot+" "+ex.GetType().Name);}
   }
   mpLastLook=string.Join(";",records);return mpLastLook;
 }
 static IEnumerable<(string slot,int id,string hash)> MpParseLook(string? look){
   if(string.IsNullOrEmpty(look)||look.Length>900)yield break;
   var seen=new HashSet<string>();
   foreach(var row in look.Split(';')){
     var f=row.Split(':');
     if(f.Length!=3||!targets.ContainsKey(f[0])||!seen.Add(f[0])||!int.TryParse(f[1],out int id)||id<=0||f[2].Length!=64||!f[2].All(c=>c is >= '0' and <= '9'||c is >= 'a' and <= 'f'))continue;
     yield return(f[0],id,f[2]);
   }
 }
 static string MpLookPath(string slot,int id,string hash)=>Path.Combine(MpConfig,"appearance",slot+"-"+id+"-"+hash+".png");
 static void MpLookTick(){
   if(mpLookJob!=null){
     if(!mpLookJob.HasExited){if(Time.realtimeSinceStartup-mpLookJobStarted<90)return;try{mpLookJob.Kill();}catch{}return;}
     if(mpLookJob.ExitCode!=0)L.LogWarning("MP_APPEARANCE_ACQUIRE_FAILED");
     mpLookJob.Dispose();mpLookJob=null;
   }
   if(mpLookQueue.Count==0||mpRigidJob!=null&&!mpRigidJob.HasExited||mpGarmentJob!=null&&!mpGarmentJob.HasExited||storeProcess!=null&&!storeProcess.HasExited||mpSessionProcess!=null&&!mpSessionProcess.HasExited)return;
   var (slot,id,hash)=mpLookQueue.Dequeue();
   try{
     var psi=new ProcessStartInfo(Python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Bridge)!};
     foreach(var arg in id==0?new[]{Bridge,"resolve-stock-skin",slot}:new[]{Bridge,"resolve-peer-skin",slot,id.ToString(),hash})psi.ArgumentList.Add(arg);
     foreach(var key in new[]{"MODIO_KEY","MODIO_API_KEY","JIBBERS_MODIO_KEY"})psi.Environment.Remove(key);
     mpLookJob=Process.Start(psi);mpLookJobStarted=Time.realtimeSinceStartup;
   }catch(Exception){L.LogWarning("MP_APPEARANCE_HELPER_FAILED");}
 }
 static void MpApplyRemoteLook(GameObject go,string? look){
   if(look==null||!mpOwnedMaterials.TryGetValue(go.GetInstanceID(),out var materials))return;
   var id=go.GetInstanceID();
   var requested=MpParseLook(look).ToArray();
   // The captured cloth mesh has a fresh shader material, not the native
   // stock pants texture. Restore the supported stock default when the sender
   // has not advertised a custom pants skin.
   if(!requested.Any(x=>x.slot=="pants")){
     const string key="cloth-stock:Black_BaseColor";
     if(!mpAppliedLooks.TryGetValue(id,out var prior)||!prior.Split(';').Contains(key)){
       var pants=materials.Where(m=>m!=null&&m.name=="MP independent cloth pants"&&m.HasProperty("_BaseMap")).ToArray();
       if(pants.Length>0){
         const string name="Black_BaseColor";string path=Path.Combine(MpConfig,"appearance","stock-"+name+".png");
         if(!File.Exists(path)){if(mpRequestedLooks.Count<32&&mpRequestedLooks.Add("stock:"+name))mpLookQueue.Enqueue((name,0,""));}
         else try{
           var tex=MpAcquireLookTexture(id,key,path,"MP stock pants");
           if(tex!=null){
               foreach(var mat in pants){
                 mat.SetTexture("_BaseMap",tex);
                 if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",Color.white);
                 if(mat.HasProperty("_Color"))mat.SetColor("_Color",Color.white);
               }
               mpAppliedLooks[id]=(prior??"")+";"+key;L.LogInfo("MP_CLOTH_STOCK_PANTS_APPLIED");return;
           }
         }catch(Exception ex){L.LogWarning("MP_CLOTH_STOCK_PANTS_FAILED "+ex.GetType().Name);}
       }
     }
   }
   // Generated sport geometry uses a locally available native material.
   // Apply the stock texture for the sender's sport, not the observer's.
   foreach(var sportSlot in new[]{"skis","board"}){
     if(requested.Any(x=>x.slot==sportSlot))continue;
     string key="generated-stock:"+sportSlot;
     if(mpAppliedLooks.TryGetValue(id,out var priorSport)&&priorSport.Split(';').Contains(key))continue;
     var sportMats=materials.Where(m=>m!=null&&m.name=="MP generated sport "+sportSlot).Select(m=>(mat:m,prop:MpSportTextureProperty(m))).Where(x=>x.prop!=null).ToArray();
     if(sportMats.Length==0)continue;
     string stock=targets[sportSlot][0],path=Path.Combine(MpConfig,"appearance","stock-"+stock+".png");
     if(!File.Exists(path)){if(mpRequestedLooks.Count<32&&mpRequestedLooks.Add("stock:"+stock))mpLookQueue.Enqueue((stock,0,""));continue;}
     try{
       var tex=MpAcquireLookTexture(id,key,path,"MP stock "+stock);if(tex==null)continue;
       foreach(var mat in sportMats)mat.mat.SetTexture(mat.prop!,tex);
       mpAppliedLooks[id]=(priorSport??"")+";"+key;return;
     }catch(Exception ex){L.LogWarning("MP_SPORT_STOCK_FAILED "+ex.GetType().Name);}
   }
   // An explicit default look must not inherit this observer's installed mod.
   foreach(var slot in targets.Keys){
     if(!InstalledEnabled(slot)||requested.Any(x=>x.slot==slot))continue;
     foreach(var name in targets[slot]){
       string key="stock:"+name;
       if(mpAppliedLooks.TryGetValue(id,out var applied)&&applied.Split(';').Contains(key))continue;
       var bindings=new List<(Material mat,string prop)>();
       foreach(var mat in materials){
         if(mat==null)continue;
         foreach(var prop in mat.GetTexturePropertyNames()){
           var old=mat.GetTexture(prop);if(old!=null&&old.name==name)bindings.Add((mat,prop));
         }
       }
       if(bindings.Count==0){mpAppliedLooks[id]=(applied??"")+";"+key;continue;}
       var path=Path.Combine(MpConfig,"appearance","stock-"+name+".png");
       if(!File.Exists(path)){
         if(mpRequestedLooks.Count<32&&mpRequestedLooks.Add(key))mpLookQueue.Enqueue((name,0,""));
         continue;
       }
       try{
         var tex=MpAcquireLookTexture(id,key,path,"MP stock "+name);if(tex==null)continue;
         foreach(var b in bindings)b.mat.SetTexture(b.prop,tex);
         mpAppliedLooks[id]=(applied??"")+";"+key;
         L.LogInfo("MP_APPEARANCE_STOCK "+name);return;
       }catch(Exception){L.LogWarning("MP_APPEARANCE_STOCK_FAILED");}
     }
   }
   foreach(var (slot,mid,hash) in requested){
     var key=slot+":"+mid+":"+hash;
     if(mpAppliedLooks.TryGetValue(id,out var done)&&done.Split(';').Contains(key))continue;
     string path=MpLookPath(slot,mid,hash);
     if(!File.Exists(path)){
       var local=entries.FirstOrDefault(e=>e.slot==slot&&e.id==mid&&e.path.Length>0&&mpLocalSkinHashes.TryGetValue(e.path,out var known)&&known.hash==hash);
       if(local!=null&&File.Exists(local.path))path=local.path;
     }
     if(!File.Exists(path)){
       if(mpRequestedLooks.Count<32&&mpRequestedLooks.Add(key))mpLookQueue.Enqueue((slot,mid,hash));
       continue;
     }
     try{
       var bindings=new List<(Material mat,string prop)>();
       foreach(var mat in materials){
         if(mat==null)continue;
         if(mat.name=="MP generated sport "+slot){var prop=MpSportTextureProperty(mat);if(prop!=null)bindings.Add((mat,prop));continue;}
         if(mat.name=="MP independent cloth "+slot&&mat.HasProperty("_BaseMap")){bindings.Add((mat,"_BaseMap"));continue;}
         foreach(var prop in mat.GetTexturePropertyNames()){
           var old=mat.GetTexture(prop);if(old!=null&&(IsTarget(old,targets[slot])||old.name.StartsWith("JibbersMenu/"+slot+"/",StringComparison.Ordinal)))bindings.Add((mat,prop));
         }
       }
       if(bindings.Count==0){mpAppliedLooks[id]=(done??"")+";"+key;L.LogWarning("MP_APPEARANCE_NO_BINDING "+slot);continue;}
       var tex=MpAcquireLookTexture(id,key,path,"MP remote "+slot,hash);if(tex==null)continue;
       foreach(var binding in bindings){
         binding.mat.SetTexture(binding.prop,tex);
         // Native cloth and URP Lit do not necessarily interpret tint identically.
         // A pants skin is a full diffuse image, including its own printed colors.
         if(slot=="pants"&&binding.mat.name=="MP independent cloth pants"){
           if(binding.mat.HasProperty("_BaseColor"))binding.mat.SetColor("_BaseColor",Color.white);
           if(binding.mat.HasProperty("_Color"))binding.mat.SetColor("_Color",Color.white);
           L.LogInfo($"MP_PANTS_TEXTURE material={binding.mat.name} size={tex.width}x{tex.height} neutralTint=true");
         }
       }
       mpAppliedLooks[id]=(done??"")+";"+key;
       L.LogInfo($"MP_APPEARANCE_APPLIED {slot} mod={mid} bindings={bindings.Count}");return;
     }catch(Exception){L.LogWarning("MP_APPEARANCE_APPLY_FAILED "+slot);}
   }
 }
 static void MpReleaseLook(int id){
   mpAppliedLooks.Remove(id);
   if(mpLookTextures.Remove(id,out var list))foreach(var key in list.Keys)mpTextureCache.Release(key);
 }
 static Il2CppReferenceArray<Material> MpCloneMaterials(Il2CppReferenceArray<Material> source,List<Material> owned){
   var result=new Il2CppReferenceArray<Material>(source.Length);
   for(int i=0;i<source.Length;i++){
     var m=source[i];if(m==null)continue;var copy=new Material(m);copy.name="MP material "+m.name;
     // Undo local live overrides on the clone, without touching local materials.
     foreach(var changes in mats.Values)foreach(var change in changes)if(change.mat==m&&copy.HasProperty(change.prop)&&copy.GetTexture(change.prop)==change.tex)copy.SetTexture(change.prop,change.old);
     owned.Add(copy);result[i]=copy;
   }
   return result;
 }
}

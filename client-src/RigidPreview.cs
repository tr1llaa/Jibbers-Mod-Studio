using UnityEngine;
using UnityEngine.Rendering;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 sealed class RigidPart {
   public float[][] positions{get;set;}=Array.Empty<float[]>();
   public float[][] uv{get;set;}=Array.Empty<float[]>();
   public float[][]? normals{get;set;}
   public int[] indices{get;set;}=Array.Empty<int>();
   public float[] position{get;set;}=Array.Empty<float>();
   public float[] rotation{get;set;}=Array.Empty<float>();
   public float[] scale{get;set;}=Array.Empty<float>();
 }
 sealed class RigidData {
   public string id{get;set;}=""; public string slot{get;set;}=""; public string attach{get;set;}="";
   public int transform_version{get;set;} public float[] setup_position{get;set;}=Array.Empty<float>(); public float[] setup_rotation{get;set;}=Array.Empty<float>(); public float[] setup_scale{get;set;}=Array.Empty<float>();
   public RigidPart[] parts{get;set;}=Array.Empty<RigidPart>();
 }
 sealed class RigidInstance {
   public Entry entry=null!;public GameObject root=null!; public Transform attach=null!;
   public List<Mesh> meshes=new(); public List<Material> mats=new(); public List<Texture2D> textures=new();
   public List<Renderer> hidden=new();
   public int vertexCount,indexCount;public Vector3 autoPosition;public Quaternion autoRotation=Quaternion.identity;public string fitIdentity="";public Vector3 poleAxis=Vector3.up,polePivot=Vector3.zero;public bool poleAxisVerified;
 }
 const int RigidCacheLimit=32*1024*1024, RigidVertexLimit=220000, RigidIndexLimit=540000;
 const int RigidRiderVertexLimit=280000, RigidRiderIndexLimit=720000;
 static readonly Dictionary<string,RigidInstance> rigidActive=new();
 static void CheckRigidRiderBudget(RigidData data,IEnumerable<RigidInstance> existing){
   long vertices=data.parts.Sum(x=>(long)x.positions.Length),indices=data.parts.Sum(x=>(long)x.indices.Length);
   if(vertices>RigidVertexLimit||indices>RigidIndexLimit)throw new InvalidDataException("Model exceeds mesh budget");
   foreach(var item in existing){vertices+=item.vertexCount;indices+=item.indexCount;}
   if(vertices>RigidRiderVertexLimit||indices>RigidRiderIndexLimit)throw new InvalidDataException("Combined outfit exceeds geometry budget; remove another model first");
 }
 static Vector3 RigidVec(float[] v,float limit){
   if(v.Length!=3||v.Any(x=>!float.IsFinite(x)||Math.Abs(x)>limit))throw new InvalidDataException("Invalid vector");
   return new(v[0],v[1],v[2]);
 }
 static void RigidDispose(RigidInstance r){
   foreach(var rend in r.hidden)if(rend!=null)rend.enabled=true;
   if(r.root!=null){r.root.SetActive(false);Object.Destroy(r.root);}
   foreach(var x in r.meshes)if(x!=null)Object.Destroy(x);
   foreach(var x in r.mats)if(x!=null)Object.Destroy(x);
   foreach(var x in r.textures)if(x!=null)Object.Destroy(x);
 }
 static string RigidKey(Entry e)=>e.slot=="accessory"&&Guid.TryParse(e.parent,out var id)?"accessory:"+id.ToString("D"):e.slot;
 static void RigidReset(string slot){if(slot=="accessory"){foreach(var key in rigidActive.Keys.Where(k=>k=="accessory"||k.StartsWith("accessory:",StringComparison.Ordinal)).ToArray())RigidResetOne(key);return;}RigidResetOne(slot);}
 static void RigidResetOne(string slot){if(rigidActive.Remove(slot,out var r)){RigidDispose(r);mpRigRescan=0;mpRigidCaptureAt=0;L.LogInfo("RIGID_RESET "+slot);}}
 static void RigidTick(){
   foreach(var pair in rigidActive.ToArray())
     if(lastScene!=3||pair.Value.root==null||pair.Value.attach==null||!pair.Value.attach.gameObject.activeInHierarchy||mpTask!=null&&!mpTask.IsCompleted&&!mpRigidCapable&&mpStatus=="Connected")RigidReset(pair.Key);
 }
 static int BuildRigidParts(RigidInstance candidate,RigidData data,Entry e){
     var shader=Shader.Find("Universal Render Pipeline/Lit");
     if(shader==null)throw new InvalidOperationException("Model shader unavailable");
     var material=new Material(shader);material.name="Local rigid "+e.name;candidate.mats.Add(material);
     if(ColorUtility.TryParseHtmlString(e.color,out var color)&&material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",color);
     if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",1-Math.Clamp(e.roughness,0,1));
     if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",Math.Clamp(e.metallic,0,1));
     if(e.path.Length>0){
       var info=new FileInfo(e.path);if(!info.Exists||info.Length>32*1024*1024)throw new InvalidDataException("Skin unavailable");
       var tex=new Texture2D(2,2,TextureFormat.RGBA32,true);candidate.textures.Add(tex);
       if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(File.ReadAllBytes(e.path)),false)||tex.width>4096||tex.height>4096)throw new InvalidDataException("Invalid skin");
       tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;material.SetTexture("_BaseMap",tex);
     }
     // Author setup is a parent transform, not component-wise addition of Euler angles.
     Transform partParent=candidate.root.transform;
     if(data.transform_version==2){
       var setupObject=new GameObject("Model setup");setupObject.transform.SetParent(partParent,false);partParent=setupObject.transform;
       partParent.localPosition=RigidVec(data.setup_position,4);partParent.localRotation=Quaternion.Euler(RigidVec(data.setup_rotation,3600));partParent.localScale=RigidVec(data.setup_scale,20);
     }
     int count=0,indexCount=0;
     foreach(var part in data.parts){
       count+=part.positions.Length;indexCount+=part.indices.Length;
       if(count>RigidVertexLimit||indexCount>RigidIndexLimit||part.positions.Length==0||part.uv.Length!=part.positions.Length||part.indices.Length==0||part.indices.Length%3!=0||part.indices.Any(x=>x<0||x>=part.positions.Length))throw new InvalidDataException("Invalid mesh budget");
       var mesh=new Mesh();candidate.meshes.Add(mesh);mesh.name="Rigid "+e.name;mesh.indexFormat=IndexFormat.UInt32;
       var vertices=new Il2CppStructArray<Vector3>(part.positions.Length);var uvs=new Il2CppStructArray<Vector2>(part.positions.Length);
       for(int i=0;i<part.positions.Length;i++){vertices[i]=RigidVec(part.positions[i],10000);var uv=part.uv[i];if(uv.Length!=2||uv.Any(x=>!float.IsFinite(x)||Math.Abs(x)>10000))throw new InvalidDataException("Invalid UV");uvs[i]=new(uv[0],uv[1]);}
       mesh.vertices=vertices;mesh.uv=uvs;mesh.triangles=new Il2CppStructArray<int>(part.indices);
       if(part.normals!=null&&part.normals.Length==part.positions.Length){var normals=new Il2CppStructArray<Vector3>(part.normals.Length);for(int i=0;i<normals.Length;i++)normals[i]=RigidVec(part.normals[i],10000).normalized;mesh.normals=normals;}else mesh.RecalculateNormals();
       mesh.RecalculateBounds();mesh.RecalculateTangents();
       var go=new GameObject("Model part");go.transform.SetParent(partParent,false);
       go.transform.localPosition=RigidVec(part.position,8);go.transform.localRotation=Quaternion.Euler(RigidVec(part.rotation,7200));go.transform.localScale=RigidVec(part.scale,20);
       go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
     }
     candidate.vertexCount=count;candidate.indexCount=indexCount;return count;
 }
 static bool RigidAttachmentAllowed(string slot,string attach)=>slot switch{"helmet" or "goggles"=>attach=="head","accessory"=>attach is "head" or "chest" or "left hand" or "right hand" or "left forearm" or "right forearm" or "left shoulder" or "right shoulder","poles"=>attach is "left hand" or "right hand" or "left forearm" or "right forearm","bindings"=>attach is "left binding" or "right binding",_=>false};
 static Transform? FindRigidAnchor(string attach,out GearSpawner? spawner){
   spawner=null;
   var hips=MpFindRider();var rider=hips==null?null:hips.GetComponentInParent<RagdollController>();
   if(rider==null)return null;
   foreach(var sp in rider.GetComponentsInChildren<GearSpawner>(false)){
     if(sp==null||sp.attachPoints==null)continue;
     foreach(var point in sp.attachPoints){
       if(point!=null&&string.Equals(point.name,attach,StringComparison.OrdinalIgnoreCase)&&point.transform!=null&&point.transform.IsChildOf(rider.transform)){
         spawner=sp;return point.transform;
       }
     }
   }
   return null;
 }
 static void ApplyRigid(Entry e){
   if(lastScene!=3||mpTask!=null&&!mpTask.IsCompleted&&!mpRigidCapable){message="This relay does not support custom model sync.";return;}
   RigidInstance? candidate=null;
   if(e.kind=="model"){
     var variant=entries.Where(x=>x.kind=="skin"&&x.id==e.id&&x.compatibility=="rigid"&&x.geometry==e.geometry)
       .OrderByDescending(x=>x.path.Length>0).ThenByDescending(x=>x.name=="Default").FirstOrDefault();
     if(variant!=null)e=variant;
   }
   string key=RigidKey(e);if(rigidActive.TryGetValue(key,out var current)&&current.root!=null&&current.entry.geometry==e.geometry&&current.entry.name==e.name&&current.entry.path==e.path){message=e.name+" is already active.";return;}
   try{
     string path=Path.GetFullPath(e.geometry),cache=Path.GetFullPath(Path.Combine(Root,"rigid-models"))+Path.DirectorySeparatorChar;
     if(!path.StartsWith(cache,StringComparison.OrdinalIgnoreCase)||!File.Exists(path)||new FileInfo(path).Length>RigidCacheLimit)throw new InvalidDataException("Model preview unavailable");
     var bytes=File.ReadAllBytes(path);
     var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
     if(!Path.GetFileNameWithoutExtension(path).EndsWith("-"+digest,StringComparison.Ordinal))throw new InvalidDataException("Model checksum mismatch");
     var data=JsonSerializer.Deserialize<RigidData>(bytes)??throw new InvalidDataException("Empty model");
     if(data.slot!=e.slot||!RigidAttachmentAllowed(data.slot,data.attach)||!string.Equals(data.id,e.parent,StringComparison.OrdinalIgnoreCase)||data.parts.Length<1||data.parts.Length>8)throw new InvalidDataException("Wrong model identity");
     if(e.slot=="accessory"&&!rigidActive.ContainsKey(key)&&rigidActive.Values.Count(x=>x.entry.slot=="accessory")>=6)throw new InvalidOperationException("Maximum six simultaneous accessories");
     if(mpTask!=null&&!mpTask.IsCompleted&&(e.slot is "poles" or "bindings"||e.slot=="accessory"&&rigidActive.Values.Any(x=>x.entry.slot=="accessory"&&RigidKey(x.entry)!=key)))throw new InvalidOperationException("Expanded gear is local-only until multiplayer sync is updated");
     CheckRigidRiderBudget(data,rigidActive.Where(x=>x.Key!=key).Select(x=>x.Value));
     var hips=MpFindRider();var rider=hips==null?null:hips.GetComponentInParent<RagdollController>();
     if(rider==null)throw new InvalidOperationException("No local rider");
     var anchor=FindRigidAnchor(data.attach,out var spawner);
     if(anchor==null||spawner==null)throw new InvalidOperationException("Native "+data.attach+" attachment not found");
     if(mpTask!=null&&!mpTask.IsCompleted&&!anchor.name.StartsWith("QuickRigCharacter_",StringComparison.Ordinal))throw new InvalidOperationException("Attachment is not a synchronized rider joint");
     // Only replace an explicitly identified stock slot; never disable body or unrelated renderers.
     var stock=new List<Renderer>();string native=e.slot=="helmet"?"hat":e.slot=="goggles"?"glasses":"";
     if(native.Length>0){
       foreach(var item in spawner.lxo){
         if(item.Item2==null||!(string.Equals(item.Item1,native,StringComparison.OrdinalIgnoreCase)||string.Equals(item.Item1,e.slot,StringComparison.OrdinalIgnoreCase)))continue;
         foreach(var r in item.Item2.GetComponentsInChildren<Renderer>(true))if(r!=null&&r.transform.IsChildOf(rider.transform)){var skin=r.TryCast<SkinnedMeshRenderer>();if(skin==null||skin.sharedMesh==null||skin.sharedMesh.name!="Body")stock.Add(r);}
       }
       if(stock.Count==0){
         // Some stock pieces are registered as CustomizablePiece rather than spawned OBJ gear.
         foreach(var piece in rider.GetComponentsInChildren<CustomizablePiece>(true)){
           if(piece==null||piece.renderers==null)continue;
           foreach(var r in piece.renderers){
             if(r==null||!r.transform.IsChildOf(rider.transform))continue;
             var skin=r.TryCast<SkinnedMeshRenderer>();
             if(skin!=null&&skin.sharedMesh!=null&&skin.sharedMesh.name=="Body")continue;
             if(!targets.TryGetValue(e.slot,out var names))continue;
             if(r.sharedMaterials.Any(mat=>mat!=null&&mat.GetTexturePropertyNames().Any(prop=>IsTarget(mat.GetTexture(prop),names))))stock.Add(r);
           }
         }
       }
       if(stock.Count==0)throw new InvalidOperationException("No exact stock slot to replace; equip stock gear first");
     }
     candidate=new RigidInstance{entry=e,attach=anchor,root=new GameObject("Local rigid "+e.name)};
     candidate.root.SetActive(false);candidate.root.transform.SetParent(anchor,false);
     candidate.fitIdentity=data.id+"-"+digest;
     int count=BuildRigidParts(candidate,data,e);
     // Compare authored geometry to the native stock attachment, without changing its dimensions.
     if(e.slot=="poles"&&data.attach.EndsWith("forearm",StringComparison.Ordinal)){
       var hand=FindRigidAnchor(data.attach.Replace("forearm","hand"),out _);
       if(hand!=null){var local=anchor.InverseTransformPoint(hand.position);if(local.sqrMagnitude>.0001f){candidate.poleAxisVerified=true;candidate.poleAxis=local.normalized;candidate.polePivot=local;L.LogInfo($"RIGID_POLE_AXIS {data.attach} hand={local} axis={candidate.poleAxis}");}}
     }
     InitializeRigidFit(candidate,stock);
     // User reported this exact authored shovel is facing behind the rider. Reverse around the forearm/hand axis, not the body origin.
     if(data.id=="7a3d412f-6a33-4bd6-ba10-6e61fa26ffa3"&&candidate.poleAxisVerified&&GetRigidFit(candidate).version<3){var fit=GetRigidFit(candidate);fit.reverseFacing=true;fit.version=3;ApplyRigidFit(candidate);SaveRigidFits();L.LogInfo("RIGID_SHOVEL_FACING_CORRECTION");}
     // Commit only after the new mesh and material have been built successfully.
     RigidResetOne(key);
     foreach(var r in stock.Distinct())if(r!=null&&r.enabled){candidate.hidden.Add(r);r.enabled=false;}
     candidate.root.SetActive(true);rigidActive[key]=candidate;candidate=null;mpRigRescan=0;mpRigidCaptureAt=0;
     message=e.name+" equipped (local model preview).";L.LogInfo($"RIGID_APPLIED {e.slot} {data.id} verts={count} anchor={anchor.name}");SaveCosmetic(e);
   }catch(Exception ex){if(candidate!=null)RigidDispose(candidate);message="Model preview failed: "+ex.Message;L.LogWarning("RIGID_FAILED "+ex.Message);}
 }
}

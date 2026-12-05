using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 // Independent static equipment descriptors identify game-local meshes, never remote paths or executable assets.
 sealed class MpEquipmentPart {
   public uint node,mesh;public Vector3 scale;
 }
 static string? mpEquipmentTable,mpEquipmentWideTable;
 static readonly Dictionary<int,(string equipment,bool wide)> mpIndependentKeys=new();
 static readonly Dictionary<int,float> mpMissingEquipment=new();
 static readonly Dictionary<int,HashSet<uint>> mpEquipmentBuilt=new();
 static readonly Dictionary<uint,Mesh> mpMeshAssets=new();
 static readonly Dictionary<uint,Il2CppReferenceArray<Material>> mpMaterialTemplates=new();
 static readonly Dictionary<(uint node,uint mesh),MeshFilter> mpExactEquipmentTemplates=new();
 static float mpAssetScan;static string mpStaticAudit="";
 static uint MpMeshIdentity(Mesh m)=>MpHashText(m.name+"|"+m.vertexCount);
 static void MpCaptureEquipmentTable(){
   if(mpRigController==null){mpEquipmentTable=null;mpEquipmentWideTable=null;return;}
   using var ms=new MemoryStream();using var w=new BinaryWriter(ms);using var wide=new MemoryStream();using var ww=new BinaryWriter(wide);
   var root=mpRigController.transform;var seen=new HashSet<uint>();var audit=new List<string>();
   foreach(var r in mpRigController.GetComponentsInChildren<MeshRenderer>(false)){
     if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||MpIsCustomRigid(r))continue;
     var f=r.GetComponent<MeshFilter>();if(f==null||f.sharedMesh==null)continue;
     var id=MpStableBoneId(r.transform,root);
     if(!mpStableSources.ContainsKey(id)||!seen.Add(id))continue;
     var scale=r.transform.lossyScale;
     if(!MpFinite(scale,1000)||new[]{scale.x,scale.y,scale.z}.Any(x=>Math.Abs(x)<.00001f)){audit.Add(f.sharedMesh.name+":rejected-scale="+scale);continue;}
     audit.Add(f.sharedMesh.name+":scale="+scale);
     var mid=MpMeshIdentity(f.sharedMesh);if(mid==0)continue;
     ww.Write(id);ww.Write(mid);ww.Write(scale.x);ww.Write(scale.y);ww.Write(scale.z);
     if(new[]{scale.x,scale.y,scale.z}.All(x=>Math.Abs(x)>=.001f&&Math.Abs(x)<=20)){
       w.Write(id);w.Write(mid);
       foreach(float v in new[]{scale.x,scale.y,scale.z})w.Write((short)Mathf.RoundToInt(v*1000));
     }
     if(wide.Length>=800)break;
   }
   mpEquipmentTable=ms.Length==0?null:Convert.ToBase64String(ms.ToArray());
   mpEquipmentWideTable=wide.Length==0?null:Convert.ToBase64String(wide.ToArray());
   var auditKey=string.Join(",",audit);if(auditKey!=mpStaticAudit){mpStaticAudit=auditKey;L.LogInfo("MP_STATIC_GEAR "+auditKey);}
 }
 static string? MpCaptureEquipment()=>mpEquipmentTable;
 static string? MpCaptureWideEquipment()=>mpEquipmentWideTable;
 static List<MpEquipmentPart> MpDecodeEquipment(string? value,bool wide=false){
   var result=new List<MpEquipmentPart>();
   if(string.IsNullOrEmpty(value)||value.Length>(wide?1068:800))return result;
   try{
     var bytes=Convert.FromBase64String(value);
     int stride=wide?20:14;if(bytes.Length==0||bytes.Length%stride!=0||bytes.Length>stride*40)return result;
     using var r=new BinaryReader(new MemoryStream(bytes));var seen=new HashSet<uint>();
     while(r.BaseStream.Position<r.BaseStream.Length){
       uint node=r.ReadUInt32(),mesh=r.ReadUInt32();
       var scale=wide?new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()):new Vector3(r.ReadInt16()/1000f,r.ReadInt16()/1000f,r.ReadInt16()/1000f);
       if(!seen.Add(node)||mesh==0||!MpFinite(scale,wide?1000:20)||new[]{scale.x,scale.y,scale.z}.Any(v=>Math.Abs(v)<(wide?.000001f:.001f)))return new();
       result.Add(new(){node=node,mesh=mesh,scale=scale});
     }
   }catch{return new();}
   return result;
 }
 static bool MpIndependentChanged(GameObject go,string? equipment,bool wide){
   var id=go.GetInstanceID();
   if(!mpIndependentKeys.TryGetValue(id,out var installed))return !string.IsNullOrEmpty(equipment);
   if(installed.wide==wide&&installed.equipment==(equipment??""))return false;
   if(!MultiplayerProtocol.EquipmentIdentity.Equivalent(installed.equipment,installed.wide,equipment,wide,false))return true;
   // Same mesh/node topology: update the existing transform instead of reconstructing the rider.
   if(mpRigTargets.TryGetValue(id,out var nodes)){
     foreach(var part in MpDecodeEquipment(equipment,wide)){
       if(!nodes.TryGetValue(part.node,out var node)||node==null)continue;
       var old=node.localScale;
       if(Math.Sign(old.x)!=Math.Sign(part.scale.x)||Math.Sign(old.y)!=Math.Sign(part.scale.y)||Math.Sign(old.z)!=Math.Sign(part.scale.z)||
          Math.Abs(old.x-part.scale.x)>Math.Max(.000001f,Math.Abs(old.x)*.005f)||
          Math.Abs(old.y-part.scale.y)>Math.Max(.000001f,Math.Abs(old.y)*.005f)||
          Math.Abs(old.z-part.scale.z)>Math.Max(.000001f,Math.Abs(old.z)*.005f))node.localScale=part.scale;
     }
   }
   mpIndependentKeys[id]=(equipment??"",wide);
   return false;
 }
 static void MpIndexAssets(){
   if(Time.realtimeSinceStartup<mpAssetScan)return;
   mpAssetScan=Time.realtimeSinceStartup+4;
   mpMeshAssets.Clear();mpMaterialTemplates.Clear();mpExactEquipmentTemplates.Clear();
   foreach(var mesh in Resources.FindObjectsOfTypeAll<Mesh>()){
     if(mesh==null||mesh.vertexCount<=0||mesh.vertexCount>200000||mesh.name.StartsWith("Rigid ",StringComparison.Ordinal))continue;
     var id=MpMeshIdentity(mesh);if(!mpMeshAssets.ContainsKey(id))mpMeshAssets[id]=mesh;
   }
   // Prefer inactive, stock template renderers. Mesh identity is independent of the active rider's hierarchy.
   foreach(var filter in Resources.FindObjectsOfTypeAll<MeshFilter>().Where(f=>f!=null&&f.sharedMesh!=null).OrderBy(f=>f.gameObject.activeInHierarchy)){
     if(filter.transform.name.StartsWith("MP ",StringComparison.Ordinal)||filter.sharedMesh.name.StartsWith("Rigid ",StringComparison.Ordinal))continue;
     var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null)continue;
     var mats=renderer.sharedMaterials;
     if(mats.Length==0||mats.Any(m=>m!=null&&(m.name.StartsWith("MP material ",StringComparison.Ordinal)||m.name.StartsWith("Local rigid ",StringComparison.Ordinal))))continue;
     uint key=MpMeshIdentity(filter.sharedMesh);
     var controller=filter.GetComponentInParent<RagdollController>();
     if(controller!=null){
       var identity=(MpStableBoneId(filter.transform,controller.transform),key);
       // Prefer the exact native renderer, including material partition and slot.
       // Its live texture overrides are undone on the cloned material below.
       if(!mpExactEquipmentTemplates.ContainsKey(identity)||filter.gameObject.activeInHierarchy&&renderer.enabled)mpExactEquipmentTemplates[identity]=filter;
     }
     if(!mpMaterialTemplates.ContainsKey(key))mpMaterialTemplates[key]=mats;
   }
 }
 static void MpRetryIndependentEquipment(GameObject go,string? equipment,string? frame,bool wide){
   int id=go.GetInstanceID();
   if(!mpMissingEquipment.TryGetValue(id,out var retry)||Time.realtimeSinceStartup<retry)return;
   if(!mpIndependentKeys.TryGetValue(id,out var installed)||!MultiplayerProtocol.EquipmentIdentity.Equivalent(installed.equipment,installed.wide,equipment,wide,false))return;
   MpInstallIndependentEquipment(go,equipment,frame,wide,true);
 }
 static void MpInstallIndependentEquipment(GameObject go,string? equipment,string? frame,bool wide=false,bool retryOnly=false){
   int id=go.GetInstanceID();mpIndependentKeys[id]=(equipment??"",wide);mpMissingEquipment.Remove(id);
   if(!retryOnly||!mpEquipmentBuilt.TryGetValue(id,out var installedNodes))mpEquipmentBuilt[id]=installedNodes=new();
   int previouslyBuilt=installedNodes.Count;
   if(equipment==null)return;
   var parts=MpDecodeEquipment(equipment,wide);var pose=MpDecodeRig(frame);
   if(parts.Count==0)return;
   if(!mpRigTargets.TryGetValue(id,out var nodes))mpRigTargets[id]=nodes=new();
   if(!mpOwnedMaterials.TryGetValue(id,out var materials))mpOwnedMaterials[id]=materials=new();
   MpIndexAssets();
   foreach(var part in parts){
     if(installedNodes.Contains(part.node))continue;
     if(!pose.TryGetValue(part.node,out var transform)){L.LogInfo("MP_STATIC_MISSING_POSE "+part.node.ToString("x8"));continue;}
     if(!mpMeshAssets.TryGetValue(part.mesh,out var mesh)||mesh==null||!mpMaterialTemplates.TryGetValue(part.mesh,out var source)){L.LogInfo("MP_STATIC_MISSING_TEMPLATE "+part.mesh.ToString("x8"));continue;}
     if(mpExactEquipmentTemplates.TryGetValue((part.node,part.mesh),out var exact)&&exact!=null&&exact.sharedMesh!=null){
       var exactRenderer=exact.GetComponent<MeshRenderer>();
       if(exactRenderer!=null){mesh=exact.sharedMesh;source=exactRenderer.sharedMaterials;}
     }
     // Existing render nodes can be reused, but no local transform or equipment selection is required.
     if(!nodes.TryGetValue(part.node,out var node)||node==null){
       node=new GameObject("Remote equipment node").transform;node.SetParent(go.transform,false);nodes[part.node]=node;
     }
     node.SetParent(go.transform,false);node.localPosition=transform.p;node.localRotation=transform.q;node.localScale=part.scale;
     var child=new GameObject("Independent equipment "+mesh.name);child.transform.SetParent(node,false);
     child.AddComponent<MeshFilter>().sharedMesh=mesh;var cloned=MpCloneMaterials(source,materials);child.AddComponent<MeshRenderer>().sharedMaterials=cloned;
     foreach(var mat in cloned){
       if(mat==null)continue;
       string texNames=string.Join(",",mat.GetTexturePropertyNames().Select(prop=>prop+"="+(mat.GetTexture(prop)?.name??"none")));
       L.LogInfo($"MP_STATIC_MATERIAL node={part.node:x8} mesh={mesh.name} material={mat.name} textures={texNames}");
     }
     installedNodes.Add(part.node);
   }
   if(installedNodes.Count<parts.Count)mpMissingEquipment[id]=Time.realtimeSinceStartup+(retryOnly?20:8);
   if(retryOnly&&installedNodes.Count>previouslyBuilt){mpAppliedLooks.Remove(id);L.LogInfo($"MP_EQUIPMENT_REPAIRED added={installedNodes.Count-previouslyBuilt}");}
   if(!retryOnly||installedNodes.Count>previouslyBuilt)L.LogInfo($"MP_INDEPENDENT_EQUIPMENT matched={installedNodes.Count}/{parts.Count}");
 }
}

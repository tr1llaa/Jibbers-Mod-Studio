using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 const int MpStableJointLimit=96;
 static Transform? mpRigHips;
 static RagdollController? mpRigController;
 static readonly Dictionary<uint,Transform> mpRigSources=new();
 static readonly Dictionary<uint,Transform> mpStableSources=new();
 static readonly Dictionary<int,Dictionary<uint,Transform>> mpRigTargets=new();
 static string? mpRigFrame;
 static float mpRigNext,mpRigRescan;
 static string mpLastGearAudit="";
 static readonly Dictionary<int,string> mpVisualRigKeys=new();
 static readonly Dictionary<int,float> mpVisualRetry=new();
 static string MpRigKey(IEnumerable<uint> ids)=>string.Join(",",ids.OrderBy(x=>x));
 static bool MpRigNeedsRebuild(GameObject go,string? frame,string visualKey){
   if(frame==null)return false;
   var id=go.GetInstanceID();
   if(!mpRigTargets.ContainsKey(id)&&mpVisualRetry.TryGetValue(id,out var retry)&&Time.realtimeSinceStartup>=retry&&MpFindRider()!=null)return true;
   return mpVisualRigKeys.TryGetValue(id,out var key)&&key!=visualKey;
 }
 static uint MpBoneId(Transform t,Transform root){
   var path=t.name+"#"+t.GetSiblingIndex();
   for(var p=t.parent;p!=null&&p!=root;p=p.parent)path=p.name+"#"+p.GetSiblingIndex()+"/"+path;
   uint hash=2166136261;
   foreach(char c in path){hash^=c;hash=unchecked(hash*16777619);}
   return hash;
 }
 static uint MpStableBoneId(Transform t,Transform root){
   if(t.name.StartsWith("QuickRigCharacter_",StringComparison.Ordinal))return MpHashText("joint/"+t.name);
   string Part(Transform n){
     int ordinal=0;var parent=n.parent;
     if(parent!=null)for(int i=0;i<n.GetSiblingIndex();i++)if(parent.GetChild(i).name==n.name)ordinal++;
     return n.name+"#"+ordinal;
   }
   string path=Part(t);for(var p=t.parent;p!=null&&p!=root;p=p.parent)path=Part(p)+"/"+path;
   return MpHashText("part/"+path);
 }
 static bool MpRigSource(Transform hips){
   if(mpRigHips==hips&&mpRigController!=null&&mpRigSources.Count>0&&Time.realtimeSinceStartup<mpRigRescan)return true;
   mpRigRescan=Time.realtimeSinceStartup+1.5f;
   mpRigHips=hips;mpRigController=hips.GetComponentInParent<RagdollController>();mpRigSources.Clear();mpStableSources.Clear();
   if(mpRigController==null)return false;
   var root=mpRigController.transform;
   var candidates=new Dictionary<uint,(Transform t,int rank)>();
   void Add(Transform? t,int rank){
     if(t==null)return;
     uint id=MpBoneId(t,root);
     if(!candidates.TryGetValue(id,out var old)||rank<old.rank)candidates[id]=(t,rank);
   }
   foreach(var r in mpRigController.GetComponentsInChildren<Renderer>(false)){
     if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||MpIsCustomRigid(r))continue;
     var skin=r.TryCast<SkinnedMeshRenderer>();
     bool body=skin!=null&&skin.sharedMesh!=null&&skin.sharedMesh.name=="Body";
     bool sport=skin!=null&&skin.sharedMesh!=null&&skin.sharedMesh.name=="SkiMesh";
     if(skin!=null){foreach(var b in skin.bones)Add(b,body?-3:sport?-2:b!=null&&b.name.Contains("QuickRig")?0:1);Add(skin.rootBone,body?-3:sport?-2:0);}
     Add(r.transform,body?-3:sport?-2:skin!=null?1:2);
   }
   foreach(var kv in candidates.OrderBy(x=>x.Value.rank).ThenBy(x=>x.Key).Take(64))mpRigSources[kv.Key]=kv.Value.t;
   foreach(var t in candidates.OrderBy(x=>x.Value.rank).ThenBy(x=>x.Key).Take(MpStableJointLimit).Select(x=>x.Value.t)){var id=MpStableBoneId(t,root);if(!mpStableSources.TryAdd(id,t))L.LogWarning("MP_STABLE_ID_COLLISION "+t.name);}
   MpCapturePartTable();MpCaptureEquipmentTable();
   var audit=new List<string>();
   foreach(var r in mpRigController.GetComponentsInChildren<SkinnedMeshRenderer>(false)){
     if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||r.sharedMesh==null)continue;
     var id=MpStableBoneId(r.transform,root);
     int missing=r.bones.Count(b=>b!=null&&!mpStableSources.ContainsKey(MpStableBoneId(b,root)));
     audit.Add(r.sharedMesh.name+":"+id.ToString("x8")+":"+(mpStableSources.ContainsKey(id)?"sent":"omitted")+":missing="+missing);
   }
   string key=$"candidates={candidates.Count} stable={mpStableSources.Count} "+string.Join(",",audit.OrderBy(x=>x));
   if(mpLastGearAudit!=key){mpLastGearAudit=key;L.LogInfo("MP_LOCAL_SKINNED_GEAR "+key);}
   return mpRigSources.Count>0;
 }
 static string? MpCaptureRig(Transform hips,bool stable=false){
   if(!MpRigSource(hips))return null;
   using var ms=new MemoryStream(MpStableJointLimit*18);using var w=new BinaryWriter(ms);
   var inv=Quaternion.Inverse(hips.rotation);var origin=hips.position;
   short Q(float f)=>(short)Math.Clamp(Mathf.RoundToInt(f*32767),-32767,32767);
   foreach(var kv in stable?mpStableSources:mpRigSources){
     var t=kv.Value;if(t==null||!stable&&!t.gameObject.activeInHierarchy)continue;
     var p=inv*(t.position-origin);var q=inv*t.rotation;
     if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)||Math.Abs(p.x)>10||Math.Abs(p.y)>10||Math.Abs(p.z)>10)continue;
     if(!float.IsFinite(q.x)||!float.IsFinite(q.y)||!float.IsFinite(q.z)||!float.IsFinite(q.w))continue;
     w.Write(kv.Key);w.Write((short)Mathf.RoundToInt(p.x*100));w.Write((short)Mathf.RoundToInt(p.y*100));w.Write((short)Mathf.RoundToInt(p.z*100));
     w.Write(Q(q.x));w.Write(Q(q.y));w.Write(Q(q.z));w.Write(Q(q.w));
   }
   return ms.Length==0?null:Convert.ToBase64String(ms.ToArray());
 }
 static void MpApplyRig(GameObject go,string? frame,float blend){
   if(frame==null||frame.Length>MpStableJointLimit*24||!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))return;
   byte[] data;
   try{data=Convert.FromBase64String(frame);}catch(FormatException){return;}
   if(data.Length==0||data.Length%18!=0||data.Length>MpStableJointLimit*18)return;
   using var rd=new BinaryReader(new MemoryStream(data));
   while(rd.BaseStream.Position<rd.BaseStream.Length){
     var id=rd.ReadUInt32();
     var p=new Vector3(rd.ReadInt16()/100f,rd.ReadInt16()/100f,rd.ReadInt16()/100f);
     var q=new Quaternion(rd.ReadInt16()/32767f,rd.ReadInt16()/32767f,rd.ReadInt16()/32767f,rd.ReadInt16()/32767f);
     if(p.sqrMagnitude>300||Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)>.1f)continue;
     if(nodes.TryGetValue(id,out var t)&&t!=null&&t.parent==go.transform){t.localPosition=Vector3.Lerp(t.localPosition,p,blend);t.localRotation=Quaternion.Slerp(t.localRotation,q,blend);}
   }
 }
 static Dictionary<uint,(Vector3 p,Quaternion q)> MpDecodeRig(string? frame){
   var result=new Dictionary<uint,(Vector3,Quaternion)>();
   if(frame==null||frame.Length>MpStableJointLimit*24)return result;
   byte[] data;try{data=Convert.FromBase64String(frame);}catch(FormatException){return result;}
   if(data.Length==0||data.Length%18!=0||data.Length>MpStableJointLimit*18)return result;
   using var rd=new BinaryReader(new MemoryStream(data));
   while(rd.BaseStream.Position<rd.BaseStream.Length){
     uint id=rd.ReadUInt32();var p=new Vector3(rd.ReadInt16()/100f,rd.ReadInt16()/100f,rd.ReadInt16()/100f);
     var q=new Quaternion(rd.ReadInt16()/32767f,rd.ReadInt16()/32767f,rd.ReadInt16()/32767f,rd.ReadInt16()/32767f);
     if(p.sqrMagnitude<=300&&Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)<=.1f)result[id]=(p,q);
   }
   return result;
 }
 static void MpInterpolateRig(GameObject go,Dictionary<uint,(Vector3 p,Quaternion q)> a,Dictionary<uint,(Vector3 p,Quaternion q)> b,float t){
   MpInterpolateSport(go,a,b,t);
   if(!mpRigTargets.TryGetValue(go.GetInstanceID(),out var nodes))return;

   foreach(var item in nodes){
     bool ha=a.TryGetValue(item.Key,out var v),hb=b.TryGetValue(item.Key,out var w);
     if(!ha&&!hb||item.Value==null||item.Value.parent!=go.transform)continue;
     if(!ha)v=w;if(!hb)w=v;
     item.Value.localPosition=Vector3.Lerp(v.p,w.p,t);item.Value.localRotation=Quaternion.Slerp(v.q,w.q,t);
   }
 }
 static GameObject? MpBuildRig(string name,Transform? hips,HashSet<uint>? remoteIds=null,Dictionary<uint,uint>? remoteParts=null,bool stable=false,bool independent=false,string? senderFrame=null,bool skipCloth=false){
   if(hips==null||!MpRigSource(hips)||mpRigController==null)return null;
   var go=new GameObject(name);var nodes=new Dictionary<uint,Transform>();
   var senderPose=MpDecodeRig(senderFrame);
   var localRoot=mpRigController.transform;var sourceRoot=localRoot;var inv=Quaternion.Inverse(hips.rotation);
   uint Id(Transform t)=>stable?MpStableBoneId(t,sourceRoot):MpBoneId(t,sourceRoot);
   Transform Node(Transform t){
     var id=Id(t);
     if(nodes.TryGetValue(id,out var n))return n;
     n=new GameObject("Rig "+t.name).transform;n.SetParent(go.transform,false);
     if(independent&&senderPose.TryGetValue(id,out var sent)){n.localPosition=sent.p;n.localRotation=sent.q;}
     else{n.localPosition=inv*(t.position-hips.position);n.localRotation=inv*t.rotation;}
     n.localScale=t.lossyScale;
     nodes.Add(id,n);
     if(remoteIds!=null&&!remoteIds.Contains(id)){
       for(var ancestor=t.parent;ancestor!=null&&ancestor!=sourceRoot;ancestor=ancestor.parent){
         if(!remoteIds.Contains(Id(ancestor)))continue;
         var parent=Node(ancestor);n.SetParent(parent,true);break;
       }
     }
     return n;
   }
   var owned=new List<Mesh>();var materials=new List<Material>();mpOwnedMaterials[go.GetInstanceID()]=materials;string stage="start";
   bool Matches(Transform t)=>remoteIds==null||remoteIds.Contains(Id(t));
   int unmatched=0;
   try{
     int skins=0,staticMeshes=0;
     var renderers=new List<(Renderer renderer,Transform root)>();
     foreach(var r in mpRigController.GetComponentsInChildren<Renderer>(remoteIds!=null).Where(r=>r!=null).OrderByDescending(r=>r.enabled&&r.gameObject.activeInHierarchy))renderers.Add((r,localRoot));
     if(remoteParts!=null){
       int templates=0;
       foreach(var candidate in Resources.FindObjectsOfTypeAll<RagdollController>()){
         if(candidate==null||candidate==mpRigController||templates++>=32)continue;
         foreach(var r in candidate.GetComponentsInChildren<Renderer>(true))if(r!=null&&renderers.Count<400)renderers.Add((r,candidate.transform));
       }
     }
     var built=new HashSet<uint>();
     bool bodyBuilt=independent&&MpBuildIndependentBody(go,senderPose,nodes,materials);
     if(bodyBuilt)skins++;
     foreach(var pair in renderers){
       var r=pair.renderer;sourceRoot=pair.root;
       if(r==null||skins+staticMeshes>=40||MpIsCustomRigid(r))continue;
       if(remoteIds==null&&(!r.enabled||!r.gameObject.activeInHierarchy||(r.bounds.center-hips.position).sqrMagnitude>36))continue;
       var skin=r.TryCast<SkinnedMeshRenderer>();
       bool body=skin!=null&&skin.sharedMesh!=null&&skin.sharedMesh.name=="Body";
       // A compatible stock body is mandatory. Do not drop the entire body for
       // one missing renderer ID or a cosmetic/template mismatch.
       if(body){if(bodyBuilt||sourceRoot!=localRoot)continue;}
       else{
         if(!Matches(r.transform)){unmatched++;continue;}
         if(remoteParts!=null&&(!remoteParts.TryGetValue(Id(r.transform),out var part)||part!=MpMeshId(r))){unmatched++;continue;}
       }
       if(built.Contains(Id(r.transform)))continue;
       if(skin!=null&&skin.sharedMesh!=null&&skin.sharedMesh.vertexCount<=200000&&skin.bones.Length>0){
         if(!body&&remoteIds!=null&&skin.bones.Any(b=>b!=null&&!Matches(b))){
           L.LogInfo("MP_SKINNED_GEAR_MISSING_JOINT "+skin.sharedMesh.name);unmatched++;continue;
         }
         stage=r.name+" node";var n=Node(r.transform);
         stage=r.name+" component";var renderGo=new GameObject("Mesh "+r.name);renderGo.transform.SetParent(n,false);var dst=renderGo.AddComponent<SkinnedMeshRenderer>();
         if(dst==null)throw new InvalidOperationException("Skinned renderer unavailable");
         stage=r.name+" bones";var srcBones=skin.bones;var bones=new Il2CppReferenceArray<Transform>(srcBones.Length);
         for(int i=0;i<bones.Length;i++){var b=srcBones[i];bones[i]=b==null?n:Node(b);}
         stage=r.name+" mesh";dst.sharedMesh=skin.sharedMesh;
         stage=r.name+" bindings";dst.bones=bones;dst.rootBone=skin.rootBone!=null?Node(skin.rootBone):n;
         stage=r.name+" material";dst.sharedMaterials=MpCloneMaterials(skin.sharedMaterials,materials);dst.localBounds=skin.localBounds;dst.updateWhenOffscreen=true;skins++;built.Add(Id(r.transform));if(body){bodyBuilt=true;L.LogInfo("MP_BODY_RENDERED matched="+srcBones.Count(b=>b!=null&&Matches(b))+"/"+srcBones.Length);}
         L.LogInfo($"MP_RIG_RENDER {r.name} mesh={skin.sharedMesh.name} vertices={skin.sharedMesh.vertexCount} bones={srcBones.Length} world={r.bounds.center} shader={string.Join(",",skin.sharedMaterials.Select(x=>x==null?"null":x.shader.name))}");
       }else if(!independent&&r.TryCast<MeshRenderer>()!=null){
         var filter=r.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
         var n=Node(r.transform);var renderGo=new GameObject("Mesh "+r.name);renderGo.transform.SetParent(n,false);renderGo.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
         renderGo.AddComponent<MeshRenderer>().sharedMaterials=MpCloneMaterials(r.sharedMaterials,materials);staticMeshes++;built.Add(Id(r.transform));
       }
     }
     sourceRoot=localRoot;stage="clothing";int clothes=skipCloth?0:MpAddClothing(go,hips,Node,owned);
     if(skins==0)throw new InvalidOperationException("No skinned meshes");
     if(!bodyBuilt)L.LogWarning("MP_BODY_TEMPLATE_MISSING");
     mpOwnedMeshes[go.GetInstanceID()]=owned;
     mpRigTargets[go.GetInstanceID()]=nodes;

     if(independent&&remoteParts!=null){
       
       // Count only actually rendered parts; body and static manifests have their own diagnostics.
       var missing=remoteParts.Where(p=>!built.Contains(p.Key)&&!nodes.ContainsKey(p.Key)).ToArray();
       L.LogInfo($"MP_SKINNED_GEAR_AUDIT skins={skins} unresolved={missing.Length} expected={remoteParts.Count} ids={string.Join(",",missing.Select(x=>x.Key.ToString("x8")+":"+x.Value.ToString("x8")))}");
     }
     L.LogInfo($"MP_PART_MATCH matched={built.Count} expected={remoteParts?.Count??built.Count}");
     L.LogInfo($"MP_RIG_MATCH matched={nodes.Keys.Count(k=>remoteIds==null||remoteIds.Contains(k))} remote={remoteIds?.Count??nodes.Count} skipped={unmatched}");
     L.LogInfo($"MP_ANIMATED_VISUAL skins={skins} static={staticMeshes} nodes={nodes.Count}");
     return go;
   }catch(Exception e){mpOwnedMaterials.Remove(go.GetInstanceID());foreach(var mat in materials)if(mat!=null)Object.Destroy(mat);foreach(var m in owned)if(m!=null)Object.Destroy(m);Object.Destroy(go);L.LogWarning("MP_RIG_FALLBACK "+stage+" "+e);return null;}
 }
}

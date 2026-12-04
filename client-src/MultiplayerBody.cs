using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
public sealed partial class MenuPlugin {
 // Only reference built-in mesh and bind data. Create no native gameplay controller,
 // rigidbody, collider, input or camera on a remote avatar.
 static bool MpBuildIndependentBody(GameObject root,Dictionary<uint,(Vector3 p,Quaternion q)> pose,Dictionary<uint,Transform> nodes,List<Material> materials){
   if(pose.Count==0)return false;
   var candidates=Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()
     .Where(s=>s!=null&&s.sharedMesh!=null&&s.sharedMesh.name=="Body"&&s.sharedMesh.vertexCount<=200000&&s.bones.Length>0&&s.bones.Length<=128&&s.GetComponentInParent<RagdollController>()!=null)
     .OrderByDescending(s=>s.bones.Count(b=>b!=null&&pose.ContainsKey(MpHashText("joint/"+b.name))))
     .ThenBy(s=>s.gameObject.activeInHierarchy).ToArray();
   foreach(var source in candidates){
     var controller=source.GetComponentInParent<RagdollController>();if(controller==null)continue;
     var src=source.bones;uint Id(Transform t)=>MpStableBoneId(t,controller.transform);
     int matches=src.Count(b=>b!=null&&pose.ContainsKey(Id(b)));
     if(matches<5||matches<src.Length/2)continue;
     var created=new Dictionary<uint,Transform>();var newMats=new List<Material>();
     GameObject? visual=null;
     try{
       Transform Bind(Transform t){
         uint id=Id(t);if(created.TryGetValue(id,out var existing))return existing;
         if(nodes.TryGetValue(id,out existing))return existing;
         var n=new GameObject("Independent joint "+t.name).transform;n.SetParent(root.transform,false);created.Add(id,n);
         if(pose.TryGetValue(id,out var q)){n.localPosition=q.p;n.localRotation=q.q;n.localScale=t.lossyScale;return n;}
         // Untransmitted auxiliary bones follow their nearest transmitted ancestor.
         var parent=t.parent;
         while(parent!=null&&parent!=controller.transform&&!pose.ContainsKey(Id(parent)))parent=parent.parent;
         if(parent!=null&&parent!=controller.transform){
           var ancestor=Bind(parent);n.SetParent(ancestor,false);
           n.localPosition=parent.InverseTransformPoint(t.position);
           n.localRotation=Quaternion.Inverse(parent.rotation)*t.rotation;
           var scale=parent.lossyScale;var child=t.lossyScale;
           n.localScale=new Vector3(child.x/scale.x,child.y/scale.y,child.z/scale.z);
         }else throw new InvalidOperationException("Unbound body joint "+t.name);
         return n;
       }
       var bones=new Il2CppReferenceArray<Transform>(src.Length);
       for(int i=0;i<src.Length;i++){if(src[i]==null)throw new InvalidOperationException("Null body bone");bones[i]=Bind(src[i]);}
       var anchor=source.rootBone!=null?Bind(source.rootBone):bones[0];
       visual=new GameObject("Independent body");visual.transform.SetParent(root.transform,false);
       if(pose.TryGetValue(Id(source.transform),out var body)){visual.transform.localPosition=body.p;visual.transform.localRotation=body.q;visual.transform.localScale=source.transform.lossyScale;}
       var renderer=visual.AddComponent<SkinnedMeshRenderer>();
       renderer.sharedMesh=source.sharedMesh;renderer.bones=bones;renderer.rootBone=anchor;
       renderer.sharedMaterials=MpCloneMaterials(source.sharedMaterials,newMats);
       renderer.localBounds=new Bounds(Vector3.zero,new Vector3(8,8,8));renderer.updateWhenOffscreen=true;
       foreach(var pair in created)nodes.Add(pair.Key,pair.Value);
       materials.AddRange(newMats);
       L.LogInfo($"MP_INDEPENDENT_BODY matched={matches}/{src.Length} mesh={source.sharedMesh.name} nodes={created.Count}");
       return true;
     }catch(Exception ex){
       if(visual!=null)Object.Destroy(visual);
       foreach(var n in created.Values)if(n!=null)Object.Destroy(n.gameObject);
       foreach(var mat in newMats)if(mat!=null)Object.Destroy(mat);
       L.LogWarning("MP_INDEPENDENT_BODY_FAILED "+ex.Message);
     }
   }
   return false;
 }
}

using UnityEngine;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 static readonly Dictionary<int,List<Mesh>> mpOwnedMeshes=new();
 static GameObject? mpPreview;
 static bool mpPreviewEnabled;
 static GameObject MpMakeVisual(string name,Transform? hips,HashSet<uint>? remoteIds=null,Dictionary<uint,uint>? remoteParts=null,bool stable=false,bool independent=false,string? senderFrame=null,bool skipCloth=false){
   var animated=MpBuildRig(name,hips,remoteIds,remoteParts,stable,independent,senderFrame,skipCloth);if(animated!=null)return animated;
   if(remoteParts!=null){var placeholder=new GameObject(name);L.LogWarning("MP_VISUAL_INCOMPATIBLE_RIG");return placeholder;}
   var go=new GameObject(name);
   var owned=new List<Mesh>();int count=0;
   try{
     if(hips==null)throw new InvalidOperationException("No active rider");
     var controller=hips.GetComponentInParent<RagdollController>();
     if(controller==null)throw new InvalidOperationException("No active ragdoll");
     var inv=Quaternion.Inverse(hips.rotation);
     foreach(var r in controller.GetComponentsInChildren<Renderer>(false)){
       if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||count>=40)continue;
       if((r.bounds.center-hips.position).sqrMagnitude>36)continue;
       Mesh? mesh=null;
       var skin=r.TryCast<SkinnedMeshRenderer>();
       if(skin!=null&&skin.sharedMesh!=null){
         if(skin.sharedMesh.vertexCount>200000)continue;
         mesh=new Mesh();owned.Add(mesh);skin.BakeMesh(mesh,false);
       }else if(r.TryCast<MeshRenderer>()!=null){
         var filter=r.GetComponent<MeshFilter>();
         if(filter!=null)mesh=filter.sharedMesh;
       }
       if(mesh==null||mesh.vertexCount==0)continue;
       var child=new GameObject("Visual "+r.name);child.transform.SetParent(go.transform,false);
       var rot=r.transform.rotation;
       var scale=r.transform.lossyScale;
       // Baked skinned geometry can already contain scale. Choose the
       // representation whose projected bounds match the source renderer.
       if(skin!=null){
         Vector3 TargetSize=r.bounds.size;
         float Err(Vector3 s){
           var e=mesh.bounds.extents;
           var x=rot*new Vector3(e.x*s.x,0,0);
           var y=rot*new Vector3(0,e.y*s.y,0);
           var z=rot*new Vector3(0,0,e.z*s.z);
           var size=new Vector3(Math.Abs(x.x)+Math.Abs(y.x)+Math.Abs(z.x),Math.Abs(x.y)+Math.Abs(y.y)+Math.Abs(z.y),Math.Abs(x.z)+Math.Abs(y.z)+Math.Abs(z.z))*2;
           return (size-TargetSize).sqrMagnitude;
         }
         if(Err(Vector3.one)<Err(scale))scale=Vector3.one;
       }
       var worldCenter=r.bounds.center;
       var offset=rot*Vector3.Scale(mesh.bounds.center,scale);
       child.transform.localPosition=inv*(worldCenter-offset-hips.position);
       child.transform.localRotation=inv*rot;
       child.transform.localScale=scale;
       L.LogInfo($"MP_MESH {r.name} source={r.bounds.size} mesh={mesh.bounds.size} scale={scale}");
       child.AddComponent<MeshFilter>().sharedMesh=mesh;
       child.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
       count++;
     }
     if(count==0)throw new InvalidOperationException("No visible rider meshes");
     mpOwnedMeshes[go.GetInstanceID()]=owned;
     L.LogInfo($"MP_VISUAL_CREATED meshes={count} baked={owned.Count}");
     return go;
   }catch(Exception e){
     foreach(var m in owned)if(m!=null)Object.Destroy(m);
     Object.Destroy(go);L.LogWarning("MP_VISUAL_FALLBACK "+e.GetType().Name);
     go=GameObject.CreatePrimitive(PrimitiveType.Capsule);go.name=name;
     var c=go.GetComponent<Collider>();if(c!=null){c.enabled=false;Object.Destroy(c);}
     return go;
   }
 }
 static void MpDestroyVisual(GameObject go){
   if(go==null)return;
   MpReleaseSport(go.GetInstanceID());MpReleaseRigid(go.GetInstanceID());mpRenderedCloth.Remove(go.GetInstanceID());mpIndependentKeys.Remove(go.GetInstanceID());mpMissingEquipment.Remove(go.GetInstanceID());mpEquipmentBuilt.Remove(go.GetInstanceID());mpRigTargets.Remove(go.GetInstanceID());mpVisualRigKeys.Remove(go.GetInstanceID());mpVisualRetry.Remove(go.GetInstanceID());MpReleaseLook(go.GetInstanceID());MpReleaseClothMeshes(go.GetInstanceID());
   if(mpOwnedMaterials.Remove(go.GetInstanceID(),out var materials))foreach(var m in materials)if(m!=null)Object.Destroy(m);
   if(mpOwnedMeshes.Remove(go.GetInstanceID(),out var owned))foreach(var m in owned)if(m!=null)Object.Destroy(m);
   Object.Destroy(go);
 }
 static void MpTogglePreview(){
   if(lastScene!=3){message="Load a map first.";return;}
   mpPreviewEnabled=!mpPreviewEnabled;
   if(!mpPreviewEnabled&&mpPreview!=null){MpDestroyVisual(mpPreview);mpPreview=null;}
   message=mpPreviewEnabled?"Local rendering preview only (not sent to server).":"Rendering preview disabled.";
 }
 static void MpPreviewTick(){
   if(!mpPreviewEnabled||lastScene!=3){
     if(mpPreview!=null){MpDestroyVisual(mpPreview);mpPreview=null;}
     if(lastScene!=3)mpPreviewEnabled=false;
     return;
   }
   var rider=MpFindRider();if(rider==null)return;
   if(mpPreview==null)mpPreview=MpMakeVisual("MP local preview",rider);
   var cam=Camera.main;
   var right=cam!=null?cam.transform.right:Vector3.right;
   mpPreview.transform.position=rider.position+right*2.5f;
   mpPreview.transform.rotation=rider.rotation;
   MpApplyRig(mpPreview,MpCaptureRig(rider),1);
 }
}

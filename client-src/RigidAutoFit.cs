using UnityEngine;
public sealed partial class MenuPlugin {
 // All author part/setup transforms are retained. Registration is in the attachment
 // coordinate system, never world-space renderer bounds or the current camera.
 static bool FitBounds(IEnumerable<(Mesh mesh,Transform transform)> sources,Transform anchor,out Bounds result){
   result=new Bounds();bool found=false;
   foreach(var (mesh,t) in sources){
     if(mesh==null||t==null)continue;
     var b=mesh.bounds;
     if(!MpFinite(b.center,10000)||!MpFinite(b.extents,10000))continue;
     for(int i=0;i<8;i++){
       var p=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
       p=anchor.InverseTransformPoint(t.TransformPoint(p));
       if(!MpFinite(p,1))return false;
       if(!found){result=new Bounds(p,Vector3.zero);found=true;}else result.Encapsulate(p);
     }
   }
   return found&&result.size.x>.025f&&result.size.y>.015f&&result.size.z>.015f&&result.size.x<.65f&&result.size.y<.65f&&result.size.z<.65f;
 }
 static IEnumerable<(Mesh mesh,Transform transform)> FitSource(IEnumerable<Renderer> renderers){
   foreach(var renderer in renderers){
     if(renderer==null)continue;
     var skin=renderer.TryCast<SkinnedMeshRenderer>();
     if(skin!=null&&skin.sharedMesh!=null){yield return (skin.sharedMesh,skin.transform);continue;}
     var f=renderer.GetComponent<MeshFilter>();if(f!=null&&f.sharedMesh!=null)yield return (f.sharedMesh,f.transform);
   }
 }
 static float FitDeadband(float d,float threshold,float limit)=>Math.Abs(d)<=threshold?0:Math.Clamp(d,-limit,limit);
 static float FitScore(Bounds model,Bounds target,bool glasses){
   // Face-facing extent is a stronger orientation clue than a symmetric overall AABB.
   float front=Math.Abs(model.max.z-target.max.z);
   float center=Math.Abs(model.center.z-target.center.z);
   float back=Math.Abs(model.min.z-target.min.z);
   return glasses?front*2+center+back*.25f:front+center*2+back;
 }
 static void InitializeRigidFit(RigidInstance r,List<Renderer> stock){
   r.autoPosition=Vector3.zero;r.autoRotation=Quaternion.identity;
   var root=r.root.transform;root.localPosition=Vector3.zero;root.localRotation=Quaternion.identity;root.localScale=Vector3.one;
   var source=FitSource(r.root.GetComponentsInChildren<Renderer>(true)).ToArray();
   bool glasses=r.entry.slot=="goggles";
   Bounds reference=new();
   var active=stock.Where(x=>x!=null&&x.gameObject.activeInHierarchy).ToList();
   bool eligible=(glasses||r.entry.slot=="helmet")&&FitBounds(FitSource(active.Count>0?active:stock),r.attach,out reference);
   if(eligible&&FitBounds(source,r.attach,out var author)){
     root.localRotation=Quaternion.Euler(0,180,0);
     if(FitBounds(source,r.attach,out var reverse)&&FitScore(reverse,reference,glasses)+.025f<FitScore(author,reference,glasses)){
       r.autoRotation=root.localRotation;author=reverse;
     }
     root.localRotation=r.autoRotation;
     // Only small registration shifts. Do not force oversized hats or narrow glasses
     // to match the size of an unrelated stock model.
     r.autoPosition=new Vector3(FitDeadband(reference.center.x-author.center.x,.004f,.015f),
       glasses?FitDeadband(reference.center.y-author.center.y,.012f,.025f):0,
       glasses?FitDeadband(reference.max.z-author.max.z,.008f,.035f):FitDeadband(reference.center.z-author.center.z,.015f,.025f));
     L.LogInfo($"RIGID_AUTO_FIT {r.entry.parent} slot={r.entry.slot} yaw={r.autoRotation.eulerAngles.y:F0} shift={r.autoPosition} authored={author} stock={reference}");
   }else L.LogInfo("RIGID_AUTO_FIT author-frame "+r.entry.parent);
   // User-confirmed reverse-facing lenses for this exact prepared geometry.
   // Rotate around the authored mesh centre, preserving its forward placement.
   if(r.fitIdentity=="3a7dafae-f43f-40a6-b8a1-e09ef2ae53f9-ae567a978d3be13338bdb16ef0700628cdbd53da099a958e262fb9e7ad0493f9"){
     root.localRotation=r.autoRotation;root.localPosition=r.autoPosition;
     if(FitBounds(source,r.attach,out var fitted)){
       var pivot=fitted.center-r.autoPosition;
       var delta=Quaternion.Euler(0,180,0);
       r.autoPosition+=pivot-delta*pivot;r.autoRotation=delta*r.autoRotation;
       L.LogInfo("RIGID_LENS_ORIENTATION corrected SunglassesRound");
     }
   }
   ApplyRigidFit(r);
 }
}

using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// A separate visual-only rig and render target. No gameplay camera, physics or network objects.
public sealed partial class MenuPlugin {
 static GameObject? wardrobePanel,wardrobeStage,wardrobeRig;
 static Camera? wardrobeCamera;
 static RenderTexture? wardrobeTexture;
 static RawImage? wardrobeImage;
 static Text? wardrobeInfo;
 static float wardrobeNext,wardrobeRebuildAt,wardrobeYaw=160;
 static string wardrobeKey="";
 static List<(Transform source,Transform copy)> wardrobeRigidParts=new();
 static int wardrobeLayer=-1;
 static readonly List<(Camera camera,int original,int changed)> wardrobeMasks=new();
 static bool WardrobeVisible=>open&&tab==0&&lastScene==3;
 static void WardrobeCreateUi(){
   if(wardrobePanel!=null)return;
   wardrobePanel=Box(panel!.transform,"Live wardrobe",1008,0,344,760,bg).gameObject;
   var t=wardrobePanel.transform;Box(t,"Accent",0,0,344,4,accent);
   Label(t,"Heading","LIVE CHARACTER",16,16,312,35,23,white);
   Label(t,"Subtitle","Current outfit / real-time pose",16,52,312,26,15,muted);
   var imageGo=new GameObject("Live character render");imageGo.transform.SetParent(t,false);
   wardrobeImage=imageGo.AddComponent<RawImage>();wardrobeImage.raycastTarget=false;Position(wardrobeImage.rectTransform,12,90,320,550);
   wardrobeInfo=Label(t,"Preview status","Loading character...",15,646,314,42,15,muted);
   var left=Box(t,"Rotate left",16,700,148,42,card);Label(left.transform,"Left","< Rotate",0,0,148,42,16,white,TextAnchor.MiddleCenter);
   var right=Box(t,"Rotate right",180,700,148,42,card);Label(right.transform,"Right","Rotate >",0,0,148,42,16,white,TextAnchor.MiddleCenter);
 }
 static bool WardrobeClick(float x,float y){
   if(!WardrobeVisible||x<1008||x>=1352||y<0||y>=760)return false;
   if(GizmoClick(x,y))return true;
   if(y>=700&&y<742){wardrobeYaw+=(x<1180?-30:30);WardrobePoseCamera();}
   return true;
 }
 static void WardrobePoseCamera(){
   if(wardrobeCamera==null||wardrobeStage==null)return;
   var target=wardrobeStage.transform.position+Vector3.up*.22f;
   var direction=Quaternion.Euler(8,wardrobeYaw,0)*new Vector3(0,0,-3.5f);
   wardrobeCamera.transform.position=target+direction;
   wardrobeCamera.transform.rotation=Quaternion.LookRotation(target-wardrobeCamera.transform.position,Vector3.up);
 }
 static void WardrobeCreateStage(){
   if(wardrobeStage!=null)return;
   var occupied=Object.FindObjectsOfType<Renderer>().Where(r=>r!=null&&r.gameObject.activeInHierarchy).Select(r=>r.gameObject.layer).ToHashSet();
   wardrobeLayer=Enumerable.Range(24,8).Reverse().FirstOrDefault(x=>!occupied.Contains(x),-1);
   if(wardrobeLayer<0)throw new InvalidOperationException("No isolated preview rendering layer");
   int mask=1<<wardrobeLayer;
   wardrobeStage=new GameObject("JMS wardrobe render stage");wardrobeStage.transform.position=new Vector3(9000,9000,9000);
   wardrobeStage.layer=wardrobeLayer;
   wardrobeTexture=new RenderTexture(768,1320,24,RenderTextureFormat.ARGB32);wardrobeTexture.name="JMS Wardrobe";wardrobeTexture.antiAliasing=4;wardrobeTexture.filterMode=FilterMode.Bilinear;wardrobeTexture.Create();
   var cameraGo=new GameObject("JMS wardrobe camera");cameraGo.transform.SetParent(wardrobeStage.transform,false);
   wardrobeCamera=cameraGo.AddComponent<Camera>();wardrobeCamera.enabled=false;wardrobeCamera.cullingMask=mask;
   wardrobeCamera.clearFlags=CameraClearFlags.SolidColor;wardrobeCamera.backgroundColor=new Color(.075f,.085f,.12f,1);
   wardrobeCamera.orthographic=true;wardrobeCamera.orthographicSize=1.4f;wardrobeCamera.nearClipPlane=.1f;wardrobeCamera.farClipPlane=12;wardrobeCamera.targetTexture=wardrobeTexture;
   wardrobeCamera.allowHDR=false;wardrobeCamera.allowMSAA=true;wardrobeCamera.depth=-100;
   var lightGo=new GameObject("JMS wardrobe key");lightGo.transform.SetParent(wardrobeStage.transform,false);lightGo.transform.rotation=Quaternion.Euler(35,-35,0);
   var light=lightGo.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.0f;light.cullingMask=mask;
   var fillGo=new GameObject("JMS wardrobe fill");fillGo.transform.SetParent(wardrobeStage.transform,false);fillGo.transform.rotation=Quaternion.Euler(15,145,0);var fill=fillGo.AddComponent<Light>();fill.type=LightType.Directional;fill.intensity=.55f;fill.cullingMask=mask;
   foreach(var cam in Object.FindObjectsOfType<Camera>()){
     if(cam==null||cam==wardrobeCamera||(cam.cullingMask&mask)==0)continue;
     int old=cam.cullingMask,changed=old&~mask;cam.cullingMask=changed;wardrobeMasks.Add((cam,old,changed));
   }
   wardrobeImage!.texture=wardrobeTexture;WardrobePoseCamera();wardrobeCamera.enabled=true;
 }
 static void WardrobeRelease(){
   GizmoEnd();if(gizmoOverlay!=null)gizmoOverlay.SetActive(false);
   if(wardrobePanel!=null)wardrobePanel.SetActive(false);
   if(wardrobeRig!=null){wardrobeRig.SetActive(false);MpDestroyVisual(wardrobeRig);wardrobeRig=null;}
   if(wardrobeCamera!=null){wardrobeCamera.enabled=false;wardrobeCamera.targetTexture=null;}
   foreach(var state in wardrobeMasks)if(state.camera!=null&&state.camera.cullingMask==state.changed)state.camera.cullingMask=state.original;
   wardrobeMasks.Clear();
   if(wardrobeImage!=null)wardrobeImage.texture=null;
   if(wardrobeTexture!=null){wardrobeTexture.Release();Object.Destroy(wardrobeTexture);wardrobeTexture=null;}
   if(wardrobeStage!=null){Object.Destroy(wardrobeStage);wardrobeStage=null;}
   WardrobeClearCloth();wardrobeRigidParts.Clear();wardrobeCamera=null;wardrobeKey="";wardrobeLayer=-1;
 }
 static string WardrobeFingerprint(Transform hips)=>hips.GetInstanceID()+"|"+string.Join(";",session.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value.choice+":"+x.Value.path))+"|"+string.Join(";",rigidActive.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value.root.GetInstanceID()))+"|"+(clothSessionChoice?.choice??"");
 static void WardrobeBuild(Transform hips,string key){
   var candidate=MpBuildRig("Wardrobe live rider",hips,null,null,true,false,null,true)??throw new InvalidOperationException("Live rider render unavailable");
   try{
     candidate.SetActive(false);candidate.transform.SetParent(wardrobeStage!.transform,false);
     // Copy local custom rigid meshes directly: no peer download, no extra simulation.
     var parts=new List<(Transform source,Transform copy)>();
     foreach(var r in rigidActive.Values){
       if(r.root==null||r.attach==null)continue;
       foreach(var src in r.root.GetComponentsInChildren<MeshRenderer>(false)){
         var filter=src.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
         var dst=new GameObject("Wardrobe rigid model");dst.transform.SetParent(candidate.transform,false);
         parts.Add((src.transform,dst.transform));
         dst.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;dst.AddComponent<MeshRenderer>().sharedMaterials=src.sharedMaterials;
       }
     }
     WardrobeBuildCloth(candidate,hips);
     foreach(var t in candidate.GetComponentsInChildren<Transform>(true))t.gameObject.layer=wardrobeLayer;
     candidate.transform.localPosition=Vector3.zero;candidate.transform.localRotation=Quaternion.identity;
     MpApplyRig(candidate,MpCaptureRig(hips,true),1);
     if(wardrobeRig!=null){wardrobeRig.SetActive(false);MpDestroyVisual(wardrobeRig);}
     wardrobeRigidParts=parts;WardrobePoseRigid(hips);wardrobeRig=candidate;candidate.SetActive(true);wardrobeKey=key;L.LogInfo("WARDROBE_RIGID_PARTS count="+parts.Count);
     L.LogInfo("WARDROBE_RENDER_READY renderers="+candidate.GetComponentsInChildren<Renderer>(false).Length);
   }catch{MpDestroyVisual(candidate);throw;}
 }
 static void WardrobePoseRigid(Transform hips){var inv=Quaternion.Inverse(hips.rotation);foreach(var pair in wardrobeRigidParts){if(pair.source==null||pair.copy==null)continue;pair.copy.localPosition=inv*(pair.source.position-hips.position);pair.copy.localRotation=inv*pair.source.rotation;pair.copy.localScale=pair.source.lossyScale;}}
 static void WardrobeTick(){
   if(!WardrobeVisible){if(wardrobeStage!=null||wardrobePanel!=null&&wardrobePanel.activeSelf)WardrobeRelease();return;}
   try{
     WardrobeCreateUi();wardrobePanel!.SetActive(true);if(WardrobeTransactionPending){wardrobeInfo!.text="Updating garment...";return;}
     if(Time.realtimeSinceStartup<wardrobeNext)return;wardrobeNext=Time.realtimeSinceStartup+.10f;
     var hips=MpFindRider();if(hips==null){wardrobeInfo!.text="Waiting for character...";return;}
     WardrobeCreateStage();
     string key=WardrobeFingerprint(hips);
     if((wardrobeRig==null||key!=wardrobeKey)&&Time.realtimeSinceStartup>=wardrobeRebuildAt){
       wardrobeRebuildAt=Time.realtimeSinceStartup+.35f;WardrobeBuild(hips,key);
     }
     if(wardrobeRig!=null){MpApplyRig(wardrobeRig,MpCaptureRig(hips,true),1);WardrobeUpdateCloth(hips);WardrobePoseRigid(hips);}
     GizmoPaint();wardrobeInfo!.gameObject.SetActive(!GizmoAvailable);wardrobeInfo!.text="Live outfit • "+ActiveName("top")+" / "+ActiveName("helmet");
   }catch(Exception e){WardrobeRelease();wardrobeNext=Time.realtimeSinceStartup+3;L.LogWarning("WARDROBE_PREVIEW_FAILED "+e.Message);}
 }
}

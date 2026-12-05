using UnityEngine;
using UnityEngine.UI;
using Mujoco;
using Object=UnityEngine.Object;

public sealed partial class MenuPlugin {
 static readonly List<GameObject> placerObjects=new();
 static bool placerArmed;
 static int placerScene=-1,placerObservedBuild=-1;
 static readonly Vector3 placerSize=new(1.2f,.45f,3f);
 static Camera? placerCam;
 static FollowCam? placerFollow;
 static MjScene? placerPhysics;
 static Vector3 placerOldPos,placerPos;
 static Quaternion placerOldRot;
 static bool placerOldEnabled,placerOldPause,placerOldCursor,placerRight,placerLeftReady,placerEnteredOnline;
 static CursorLockMode placerOldLock;
 static Point placerMouse;
 static float placerYaw,placerPitch;
 static GameObject? placerHud,placerGhost;
 static Material? placerPreviewMat,placerBoxMat;
 static Text? placerStatus,placerCross,placerSelection;
 static readonly Image?[] placerButtons=new Image?[6];
 static readonly string[] placerNames={"Test box","Short rail","Long rail","Long tube","Shotgun rail","Spine box"};
 static readonly string[] placerPaths={"","rail_short","rail_long","tube_long","shotgun_long","spine_box"};
 static int placerChoice; static GameObject? placerPrefab; static float placerRotation;
 static string placerNotice="";
 static bool Held(int k)=>(GetAsyncKeyState(k)&0x8000)!=0;
 static bool PlacerReady()=>lastScene==3&&MjScene.InstanceExists&&MjScene.Instance!=null&&MjScene.Instance.HasCreatedScene&&(!ParkOnline||ParkCanEdit());
 static void PlacerRows(){
  Add("OBJECT EDITOR / open free camera",PlacerEnter);
  Add($"OBJECT EDITOR / undo ({ParkCount()})",PlacerUndo);
 }
 static void PlacerEnter(){
  if(!PlacerReady()){message="Load a map; shared editing requires all riders to update.";return;}
  var follow=Resources.FindObjectsOfTypeAll<FollowCam>().FirstOrDefault(f=>f!=null&&f.isActiveAndEnabled&&f.gameObject.scene.IsValid()&&f.nmn!=null&&f.nmn.isActiveAndEnabled);
  if(follow==null){message="Active riding camera unavailable.";L.LogWarning("PLACER_NO_FOLLOW_CAMERA");return;}
  var cam=follow.nmn;var scene=MjScene.Instance;
  placerCam=cam;placerFollow=follow;placerPhysics=scene;placerOldEnabled=follow.enabled;placerOldPause=MjScene.IsPaused;placerEnteredOnline=ParkOnline;
  placerOldPos=cam.transform.position;placerOldRot=cam.transform.rotation;placerPos=placerOldPos;
  var angles=cam.transform.eulerAngles;placerYaw=angles.y;placerPitch=Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),-85f,85f);
  if(open)Toggle();placerOldCursor=Cursor.visible;placerOldLock=Cursor.lockState;
  placerArmed=true;placerRight=false;placerLeftReady=false;placerNotice="Fly to your desired location and aim at the snow.";
  try{
   follow.enabled=false;if(!placerEnteredOnline)MjScene.IsPaused=true;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
   var hud=Box(canvas!.transform,"JMS Object Editor HUD",24,24,530,344,bg);placerHud=hud.gameObject;Box(hud.transform,"Accent",0,0,530,4,accent);
   UiIcon(hud.transform,"cube",16,16,24,uiSoft);UiTitle(hud.transform,"Title","Object editor",50,10,464,36,24);
   placerSelection=Label(hud.transform,"Object","",16,48,498,26,18,white);
   Label(hud.transform,"Controls","W A S D  Fly     Q / E  Down / Up     Shift  Fast\nRight mouse drag / Arrows  Look\nLeft click  Place (also while looking)\nBackspace  Undo    R / T  Rotate    Esc  Exit",16,80,498,82,17,muted);
   for(int i=0;i<placerNames.Length;i++){
    float x=16+(i%3)*166,y=174+(i/3)*48;
    var button=Box(hud.transform,"Object "+placerNames[i],x,y,158,42,card);placerButtons[i]=button;
    Label(button.transform,"Name",placerNames[i],4,0,150,42,17,white,TextAnchor.MiddleCenter);
   }
   placerStatus=Label(hud.transform,"Status","",16,280,498,58,17,white);
   placerCross=Label(canvas!.transform,"Crosshair","+",0,0,40,40,30,white,TextAnchor.MiddleCenter);
   PlacerSelect(0);
   L.LogInfo("PLACER_FREECAM_ENTER camera="+cam.name+" paused="+MjScene.IsPaused);
  }catch(Exception e){L.LogError("PLACER_FREECAM_START_ERROR "+e);PlacerExit();message="Could not start free camera; see log.";}
 }
 static void PlacerExit(){
  if(!placerArmed)return;placerArmed=false;
  try{if(placerCam!=null){placerCam.transform.position=placerOldPos;placerCam.transform.rotation=placerOldRot;}if(placerFollow!=null)placerFollow.enabled=placerOldEnabled;if(!placerEnteredOnline)MjScene.IsPaused=placerOldPause;}
  finally{Cursor.lockState=placerOldLock;Cursor.visible=placerOldCursor;if(placerHud!=null)Object.Destroy(placerHud);if(placerCross!=null)Object.Destroy(placerCross.gameObject);if(placerGhost!=null)Object.Destroy(placerGhost);placerHud=null;placerGhost=null;placerStatus=null;placerCross=null;placerSelection=null;Array.Clear(placerButtons,0,placerButtons.Length);placerPrefab=null;placerCam=null;placerFollow=null;placerPhysics=null;L.LogInfo("PLACER_FREECAM_EXIT");}
 }
 static void PlacerSceneTick(){
  if(placerScene!=lastScene){if(placerArmed)PlacerExit();ParkClearWorld();placerScene=lastScene;placerObjects.Clear();if(placerBoxMat!=null)Object.Destroy(placerBoxMat);if(placerPreviewMat!=null)Object.Destroy(placerPreviewMat);placerBoxMat=null;placerPreviewMat=null;}
 }
 static void PlacerObserveBuild(){
  if(!MjScene.InstanceExists||MjScene.Instance==null||!MjScene.Instance.HasCreatedScene)return;var scene=MjScene.Instance;int build=scene.FullBuildCount;if(build==placerObservedBuild)return;placerObservedBuild=build;
  foreach(var root in placerObjects.Concat(mpParkObjects.Values))if(root!=null){foreach(var geom in root.GetComponentsInChildren<MjGeom>(false))L.LogInfo($"PLACER_BUILD {build} {root.name} id={geom.MujocoId} pos={geom.transform.position}");}
 }
 static bool PlacerTarget(out Vector3 position,out Quaternion rotation){
  position=default;rotation=Quaternion.identity;if(placerCam==null)return false;
  var t=placerCam.transform;
  if(!Physics.Raycast(new Ray(t.position,t.forward),out RaycastHit hit,80f))return false;
  if(Vector3.Dot(hit.normal,Vector3.up)<.45f)return false;
  var forward=Vector3.ProjectOnPlane(t.forward,hit.normal);
  if(forward.sqrMagnitude<.01f)forward=Vector3.ProjectOnPlane(Vector3.forward,hit.normal);
  position=hit.point+hit.normal*(placerChoice==0?placerSize.y*.5f:0f);rotation=Quaternion.LookRotation(forward.normalized,hit.normal)*Quaternion.Euler(0,placerRotation,0);return true;
 }
 static void PlacerTick(){
  if(!placerArmed)return;
  try{
   if(placerEnteredOnline!=ParkOnline||!PlacerReady()||placerCam==null||placerFollow==null){PlacerExit();return;}
   if(Press(0x79)||Press(0x1B)){PlacerExit();return;}
   float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);bool right=Held(0x02);
   if(GetCursorPos(out Point pt)){if(right&&placerRight){placerYaw+=(pt.X-placerMouse.X)*.25f;placerPitch+=(pt.Y-placerMouse.Y)*.25f;}placerMouse=pt;}
   placerRight=right;placerYaw+=((Held(0x27)?1:0)-(Held(0x25)?1:0))*95f*dt;placerPitch+=((Held(0x28)?1:0)-(Held(0x26)?1:0))*95f*dt;placerPitch=Mathf.Clamp(placerPitch,-85f,85f);
   var t=placerCam.transform;t.rotation=Quaternion.Euler(placerPitch,placerYaw,0);
   Vector3 dir=t.forward*((Held(0x57)?1:0)-(Held(0x53)?1:0))+t.right*((Held(0x44)?1:0)-(Held(0x41)?1:0))+Vector3.up*((Held(0x45)?1:0)-(Held(0x51)?1:0));
   if(dir.sqrMagnitude>1)dir=dir.normalized;placerPos+=dir*(Held(0x10)?24f:7f)*dt;t.position=placerPos;
   if(Press(0x52))placerRotation-=15f;if(Press(0x54))placerRotation+=15f;
   bool valid=PlacerTarget(out Vector3 pos,out Quaternion rot);
   if(placerGhost!=null){placerGhost.SetActive(valid);if(valid){placerGhost.transform.position=pos;placerGhost.transform.rotation=rot;}}
   if(placerCross!=null){Position(placerCross.rectTransform,Screen.width/uiScale*.5f-20,Screen.height/uiScale*.5f-20,40,40);placerCross.color=valid?green:white;}
   bool left=Held(0x01);bool click=left&&placerLeftReady;placerLeftReady=!left; if(click&&!right&&PlacerCatalogueClick()){}else if(click){if(valid)PlacerPlace(pos,rot);else {placerNotice="No valid snow surface in sight.";L.LogWarning("PLACER_NO_HIT");}}
   if(Press(0x08)){PlacerUndo();placerNotice=message;}
   if(placerStatus!=null)placerStatus.text=(valid?"READY TO PLACE":"AIM AT A SURFACE")+"  /  "+ParkCount()+" of 12  /  "+(placerEnteredOnline?"SHARED":"SOLO")+"\n"+placerNotice;
  }catch(Exception e){L.LogError("PLACER_FREECAM_ERROR "+e);PlacerExit();}
 }
 // While RMB is held, LMB always places at the crosshair, irrespective of cursor position.
 // Without RMB, the entire editor panel consumes clicks; buttons select instead of placing.
 static bool PlacerCatalogueClick(){
  var wnd=GetForegroundWindow();
  if(!GetCursorPos(out var pt)||!ScreenToClient(wnd,ref pt)||!GetClientRect(wnd,out var rr))return true;
  float x=pt.X*(float)Screen.width/Math.Max(1,rr.Right)/uiScale-24;
  float y=pt.Y*(float)Screen.height/Math.Max(1,rr.Bottom)/uiScale-24;
  if(x<0||x>=530||y<0||y>=344)return false;
  for(int i=0;i<placerNames.Length;i++){
   float bx=16+(i%3)*166,by=174+(i/3)*48;
   if(x>=bx&&x<bx+158&&y>=by&&y<by+42){PlacerSelect(i);break;}
  }
  return true;
 }
 static void PlacerSelect(int choice){
  GameObject? prefab=null;
  if(choice>0){prefab=Resources.Load<GameObject>("mapobjects/"+placerPaths[choice]);if(prefab==null){placerNotice="Native asset not available: "+placerNames[choice];L.LogWarning("PLACER_NATIVE_MISSING "+placerPaths[choice]);return;}}
  if(placerGhost!=null)Object.Destroy(placerGhost);placerGhost=null;
  placerChoice=choice;placerPrefab=prefab;placerRotation=0;
  if(prefab==null){placerGhost=PlacerVisual("JMS Placement Preview",true);placerGhost.transform.localScale=placerSize;}
  else{
   placerGhost=new GameObject("JMS Native Preview");
   foreach(var r in prefab.GetComponentsInChildren<MeshRenderer>(true)){
    if(r==null||!r.enabled)continue;var f=r.GetComponent<MeshFilter>();if(f==null||f.sharedMesh==null)continue;
    var node=new GameObject(r.name);node.transform.SetParent(placerGhost.transform,false);node.transform.localPosition=prefab.transform.InverseTransformPoint(r.transform.position);node.transform.localRotation=Quaternion.Inverse(prefab.transform.rotation)*r.transform.rotation;node.transform.localScale=r.transform.lossyScale;node.AddComponent<MeshFilter>().sharedMesh=f.sharedMesh;var dst=node.AddComponent<MeshRenderer>();dst.sharedMaterials=r.sharedMaterials;dst.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
   }
   L.LogInfo($"PLACER_NATIVE_LOADED {placerPaths[choice]} meshes={placerGhost.GetComponentsInChildren<MeshRenderer>(true).Length} geoms={prefab.GetComponentsInChildren<MjGeom>(true).Length}");
  }
  placerGhost.SetActive(false);for(int i=0;i<placerButtons.Length;i++)if(placerButtons[i]!=null)placerButtons[i]!.color=i==choice?accent:card;if(placerSelection!=null)placerSelection.text="Selected: "+placerNames[choice];placerNotice="Aim at the snow and left-click to place.";
 }
 static GameObject PlacerVisual(string name,bool preview){
  var mat=preview?placerPreviewMat:placerBoxMat;
  if(mat==null){
   var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new InvalidOperationException("URP Lit unavailable");
   mat=new Material(shader);mat.name=preview?"JMS preview green":"JMS box orange";mat.SetColor("_BaseColor",preview?new Color(.1f,.9f,.3f,1):new Color(1f,.35f,.04f,1));mat.SetFloat("_Metallic",0);mat.SetFloat("_Smoothness",.2f);
   if(preview)placerPreviewMat=mat;else placerBoxMat=mat;
   L.LogInfo("PLACER_MATERIAL "+shader.name+" supported="+shader.isSupported);
  }
  var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;var r=go.GetComponent<MeshRenderer>();r.sharedMaterial=mat;r.enabled=true;
  if(preview)r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
  var c=go.GetComponent<Collider>();if(c!=null)c.enabled=false;
  return go;
 }
 static void PlacerPlace(Vector3 position,Quaternion rotation){
  if(!PlacerReady()||ParkCount()>=12){placerNotice="Object placer unavailable or limit reached.";return;}
  if(ParkOnline){ParkQueue(false,position,rotation);return;}
  try{placerObjects.Add(PlacerCreate(placerChoice,position,rotation));placerNotice=placerNames[placerChoice]+" added; Backspace undoes.";}
  catch(Exception e){placerNotice="Placement failed; see log.";L.LogError("PLACER_ERROR "+e);}
 }
 static GameObject PlacerCreate(int choice,Vector3 position,Quaternion rotation){
  var root=new GameObject("JMS-Placed-"+placerPaths[choice]+"-"+Guid.NewGuid().ToString("N"));
  try{
   root.SetActive(false);root.transform.position=position;root.transform.rotation=rotation;
   if(choice>0){
    var prefab=Resources.Load<GameObject>("mapobjects/"+placerPaths[choice]);if(prefab==null)throw new InvalidOperationException("Native prefab unavailable");
    var clone=Object.Instantiate(prefab,root.transform,false);clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.identity;
    foreach(var b in clone.GetComponentsInChildren<MonoBehaviour>(true)){if(b==null)continue;if(b.TryCast<MjGeom>()!=null||b.TryCast<MjMeshFilter>()!=null||b.TryCast<g>()!=null||b.TryCast<rk>()!=null)continue;Object.DestroyImmediate(b);}
    if(clone.GetComponentsInChildren<MjGeom>(true).Length==0)throw new InvalidOperationException("Native object has no physics geometry");
    root.SetActive(true);L.LogInfo("PLACER_NATIVE_ADDED "+placerPaths[choice]);return root;
   }
   var geom=root.AddComponent<MjGeom>();geom.ShapeType=MjShapeComponent.ShapeTypes.Box;geom.Box=new MjBoxShape{Extents=placerSize*.5f};geom.Settings=MjGeomSettings.Default;
   var visual=PlacerVisual("Box render",false);visual.transform.SetParent(root.transform,false);visual.transform.localScale=placerSize;
   // Let MjComponent.OnEnable request the standard full rebuild. Do not mix that lifecycle with AddSubtree.
   root.SetActive(true);L.LogInfo($"PLACER_ADDED {root.name} pos={root.transform.position} visual={visual.GetComponent<MeshRenderer>().bounds.size}");return root;
  }catch{Object.Destroy(root);throw;}
 }
 static void PlacerUndo(){
  if(ParkOnline){ParkQueue(true,default,Quaternion.identity);return;}
  if(!PlacerReady()||placerObjects.Count==0){message="No removable test objects.";return;}
  var root=placerObjects[placerObjects.Count-1];
  if(root!=null){root.SetActive(false);Object.Destroy(root);}
  placerObjects.RemoveAt(placerObjects.Count-1);message="Last box removed; physics rebuild pending.";L.LogInfo("PLACER_REMOVED rebuild requested");
 }
}
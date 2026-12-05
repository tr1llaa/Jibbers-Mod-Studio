using UnityEngine;
using UnityEngine.UI;

public sealed partial class MenuPlugin {
 enum FitMode { Move, Rotate, Scale }
 static FitMode gizmoMode;
 static GameObject? gizmoOverlay;
 static Text? gizmoHint;
 static Image[] gizmoButtons=new Image[3];
 static Image[,] gizmoLines=new Image[3,24];
 static Text[] gizmoLabels=new Text[3];
 static Vector2[,] gizmoPoints=new Vector2[3,25];
 static int[] gizmoCounts=new int[3];
 static Color[] gizmoColors={new Color(1,.22f,.22f),new Color(.20f,.96f,.32f),new Color(.22f,.55f,1)};
 static RigidInstance? gizmoTarget,gizmoDragTarget;
 static int gizmoAxis=-1;
 static Vector2 gizmoStart,gizmoDirection;
 static float gizmoStartValue,gizmoUnits;
 static FitMode gizmoDragMode;
 static bool gizmoChanged;
 static string gizmoSlot="";
 static Vector2 gizmoOrigin;
 static Vector3 FitAxis(int i)=>i==0?Vector3.right:i==1?Vector3.up:Vector3.forward;
 static void GizmoCreate(){
   if(gizmoOverlay!=null||wardrobePanel==null)return;
   gizmoOverlay=Box(wardrobePanel.transform,"Transform gizmo overlay",0,0,344,760,new Color(0,0,0,0)).gameObject;
   for(int a=0;a<3;a++){
     for(int i=0;i<24;i++)gizmoLines[a,i]=Box(gizmoOverlay.transform,"Axis "+a+" segment "+i,0,0,1,1,gizmoColors[a]);
     gizmoLabels[a]=Label(gizmoOverlay.transform,"Axis label "+a,"XYZ"[a].ToString(),0,0,22,22,18,gizmoColors[a],TextAnchor.MiddleCenter);
     gizmoButtons[a]=Box(gizmoOverlay.transform,"Transform mode "+a,12+a*108,54,104,32,card);
     Label(gizmoButtons[a].transform,"Mode",((FitMode)a).ToString(),0,0,104,32,16,white,TextAnchor.MiddleCenter);
   }
   gizmoHint=Label(gizmoOverlay.transform,"Fit hint","Drag an axis",12,642,320,46,15,white);
   gizmoOverlay.SetActive(false);
 }
 static bool GizmoAvailable=>WardrobeVisible&&fittingModel&&!WardrobeTransactionPending&&rigidActive.TryGetValue(gizmoSlot,out var r)&&r.root!=null&&r.attach!=null;
 static Vector2 GizmoProject(Vector3 point){
   var p=wardrobeCamera!.WorldToViewportPoint(point);
   return new Vector2(12+p.x*320,90+(1-p.y)*550);
 }
 static Vector3 GizmoWorld(Transform hips,Vector3 point)=>wardrobeStage!.transform.position+Quaternion.Inverse(hips.rotation)*(point-hips.position);
 static void GizmoLine(Image image,Vector2 a,Vector2 b,Color color,float thickness){
   var v=b-a;var r=image.rectTransform;
   Position(r,(a.x+b.x)/2,(a.y+b.y)/2,Math.Max(.1f,v.magnitude),thickness);
   r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=new Vector2((a.x+b.x)/2,-(a.y+b.y)/2);r.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
   image.color=color;image.gameObject.SetActive(true);
 }
 static void GizmoPaint(){
   GizmoCreate();
   if(gizmoOverlay==null)return;
   if(!GizmoAvailable||wardrobeCamera==null||wardrobeStage==null){GizmoEnd();gizmoTarget=null;gizmoOverlay.SetActive(false);return;}
   var hips=MpFindRider();if(hips==null)return;
   gizmoTarget=rigidActive[gizmoSlot];var r=gizmoTarget;
   gizmoOverlay.SetActive(true);
   var origin=GizmoWorld(hips,r.root.transform.position);gizmoOrigin=GizmoProject(origin);
   var basis=Quaternion.Inverse(hips.rotation)*r.attach.rotation;
   if(r.entry.slot=="poles"&&r.poleAxisVerified&&GetRigidFit(r).reverseFacing)basis*=Quaternion.AngleAxis(180,r.poleAxis);
   for(int a=0;a<3;a++){
     gizmoButtons[a].color=(int)gizmoMode==a?accent:card;
     var axis=basis*FitAxis(a);var color=gizmoColors[a];
     if(gizmoAxis==a)color=white;
     int count=gizmoMode==FitMode.Rotate?24:1;gizmoCounts[a]=count;
     if(gizmoMode==FitMode.Rotate){
       var u=basis*FitAxis((a+1)%3);var v=basis*FitAxis((a+2)%3);
       for(int i=0;i<=count;i++){float angle=i*Mathf.PI*2/count;gizmoPoints[a,i]=GizmoProject(origin+.30f*(u*Mathf.Cos(angle)+v*Mathf.Sin(angle)));}
     }else{gizmoPoints[a,0]=gizmoOrigin;gizmoPoints[a,1]=GizmoProject(origin+axis*.42f);}
     for(int i=0;i<24;i++){
       if(i<count)GizmoLine(gizmoLines[a,i],gizmoPoints[a,i],gizmoPoints[a,i+1],color,gizmoAxis==a?5:3);
       else gizmoLines[a,i].gameObject.SetActive(false);
     }
     var end=gizmoPoints[a,gizmoMode==FitMode.Rotate?3:1];Position(gizmoLabels[a].rectTransform,end.x-11,end.y-11,22,22);
     gizmoLabels[a].color=color;gizmoLabels[a].gameObject.SetActive(true);
   }
   var f=GetRigidFit(r);
   gizmoHint!.text=gizmoMode==FitMode.Move?$"Move  X {f.x*100:F1}  Y {f.y*100:F1}  Z {f.z*100:F1} cm":gizmoMode==FitMode.Rotate?$"Rotate  X {f.pitch:F0}  Y {f.yaw:F0}  Z {f.roll:F0}°":$"Uniform scale  {f.scale:F2}x";
 }
 static float GizmoDistance(Vector2 p,Vector2 a,Vector2 b,out float along){
   var d=b-a;along=d.sqrMagnitude<.001f?0:Math.Clamp(Vector2.Dot(p-a,d)/d.sqrMagnitude,0,1);return (p-a-d*along).magnitude;
 }
 static bool GizmoClick(float x,float y){
   if(!GizmoAvailable||gizmoTarget==null||gizmoOverlay==null||!gizmoOverlay.activeSelf)return false;
   var p=new Vector2(x-1008,y);
   if(p.y>=54&&p.y<86&&p.x>=12&&p.x<336){GizmoEnd();gizmoMode=(FitMode)Math.Clamp((int)((p.x-12)/108),0,2);GizmoPaint();return true;}
   if(p.x<12||p.x>332||p.y<90||p.y>640)return false;
   int best=-1,segment=-1;float closest=13;
   for(int a=0;a<3;a++)for(int i=0;i<gizmoCounts[a];i++){
     var a0=gizmoPoints[a,i];var b=gizmoPoints[a,i+1];var length=(b-a0).magnitude;
     if(length<7)continue;
     float dist=GizmoDistance(p,a0,b,out float along);
     if(gizmoMode!=FitMode.Rotate&&along<.15f)continue;
     if(dist<closest){closest=dist;best=a;segment=i;}
   }
   if(best<0)return true;
   var dir=gizmoPoints[best,segment+1]-gizmoPoints[best,segment];float len=dir.magnitude;
   gizmoDragTarget=gizmoTarget;gizmoAxis=best;gizmoStart=p;gizmoDirection=dir/len;gizmoDragMode=gizmoMode;gizmoChanged=false;
   var f=GetRigidFit(gizmoDragTarget);
   gizmoStartValue=gizmoMode==FitMode.Move?(best==0?f.x:best==1?f.y:f.z):gizmoMode==FitMode.Rotate?(best==0?f.pitch:best==1?f.yaw:f.roll):f.scale;
   gizmoUnits=gizmoMode==FitMode.Move?.42f/len:gizmoMode==FitMode.Rotate?15f/len:.5f/Math.Max(20,len);
   L.LogInfo($"WARDROBE_GIZMO_BEGIN mode={gizmoMode} axis={best} value={gizmoStartValue:F4}");
   return true;
 }
 static void GizmoDragTick(IntPtr wnd){
   if(gizmoDragTarget==null)return;
   if(!GizmoAvailable||!ReferenceEquals(gizmoDragTarget,rigidActive[gizmoSlot])||(GetAsyncKeyState(0x01)&0x8000)==0){GizmoEnd();return;}
   if(!MenuPoint(wnd,out float x,out float y))return;
   float delta=Vector2.Dot(new Vector2(x-1008,y)-gizmoStart,gizmoDirection)*gizmoUnits;
   if(!float.IsFinite(delta))return;
   var f=GetRigidFit(gizmoDragTarget);float value=gizmoStartValue+delta;
   switch(gizmoDragMode){
     case FitMode.Move:value=Math.Clamp(value,-.15f,.15f);if(gizmoAxis==0)f.x=value;else if(gizmoAxis==1)f.y=value;else f.z=value;break;
     case FitMode.Rotate:value=Math.Clamp(value,-180,180);if(gizmoAxis==0)f.pitch=value;else if(gizmoAxis==1)f.yaw=value;else f.roll=value;break;
     case FitMode.Scale:f.scale=Math.Clamp(value,.75f,1.25f);break;
   }
   gizmoChanged|=Math.Abs(delta)>.0001f;
   ApplyRigidFit(gizmoDragTarget);var hips=MpFindRider();if(hips!=null)WardrobePoseRigid(hips);
 }
 static void GizmoEnd(){
   if(gizmoDragTarget!=null&&gizmoChanged){
     SaveRigidFits();var f=GetRigidFit(gizmoDragTarget);
     L.LogInfo($"WARDROBE_GIZMO_COMMIT mode={gizmoDragMode} axis={gizmoAxis} pos={f.x:F4},{f.y:F4},{f.z:F4} rot={f.pitch:F1},{f.yaw:F1},{f.roll:F1} scale={f.scale:F3}");
     mpRigidCaptureAt=0;
   }
   gizmoDragTarget=null;gizmoAxis=-1;gizmoChanged=false;
 }
}

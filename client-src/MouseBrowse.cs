using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static Image? scrollTrack,scrollThumb,prevButton,nextButton,closeButton;
 static Text? pageLabel;
 static bool draggingScroll, wheelUnavailable;
 static float dragOffset;
 static int MaxScroll=>Math.Max(0,labels.Count-9);
 static float ListStart=>IsBrowse?268:156;
 static float ListHeight=>IsBrowse?9*43:9*51;
 static float ThumbHeight=>Math.Max(28,ListHeight*9/Math.Max(9,labels.Count));
 static float ThumbY=>ListStart+(MaxScroll==0?0:(ListHeight-ThumbHeight)*scroll/MaxScroll);
 static void CreateMouseControls(){
  var t=panel!.transform;
  scrollTrack=Box(t,"Scrollbar track",958,268,20,387,new Color(.12f,.14f,.20f,1));
  scrollThumb=Box(t,"Scrollbar thumb",961,268,14,28,accent);
  prevButton=Box(t,"Previous page",IsBrowse?266:22,658,112,24,card);
  Label(prevButton.transform,"Previous","< Previous",0,0,112,24,14,white,TextAnchor.MiddleCenter);
  nextButton=Box(t,"Next page",866,658,112,24,card);
  Label(nextButton.transform,"Next","Next >",0,0,112,24,14,white,TextAnchor.MiddleCenter);
  pageLabel=Label(t,"Page range","",390,658,462,24,15,muted,TextAnchor.MiddleCenter);
  closeButton=Box(t,"Close menu",944,13,34,34,card);
  Label(closeButton.transform,"Close","X",0,0,34,34,20,white,TextAnchor.MiddleCenter);
 }
 static void PaintScroll(){
  bool many=MaxScroll>0;
  scrollTrack!.gameObject.SetActive(many);scrollThumb!.gameObject.SetActive(many);
  Position(scrollTrack.rectTransform,958,ListStart,20,ListHeight);
  Position(scrollThumb.rectTransform,961,ThumbY,14,ThumbHeight);
  scrollThumb.color=draggingScroll?white:accent;
  Position(prevButton!.rectTransform,StudioNative?262:IsBrowse?266:22,658,112,24);
  prevButton.color=scroll>0?accent:card;nextButton!.color=scroll<MaxScroll?accent:card;
  pageLabel!.text=labels.Count==0?"0 items":$"{scroll+1}–{Math.Min(scroll+9,labels.Count)} of {labels.Count}";
 }
 static void ScrollTo(int target){
  int old=scroll;scroll=Math.Clamp(target,0,MaxScroll);
  if(scroll==old)return;
  index=Math.Clamp(index,scroll,Math.Min(scroll+8,labels.Count-1));
  confirm="";PaintRows();
  L.LogDebug("MENU_SCROLL "+tab+" "+scroll+"/"+MaxScroll);
 }
 static bool MenuPoint(IntPtr wnd,out float x,out float y){
  x=y=0;if(!GetCursorPos(out var pt)||!ScreenToClient(wnd,ref pt)||!GetClientRect(wnd,out var rr))return false;
  x=pt.X*(float)Screen.width/Math.Max(1,rr.Right)/uiScale-panelX;
  y=pt.Y*(float)Screen.height/Math.Max(1,rr.Bottom)/uiScale-panelY;
  return true;
 }
 static bool MouseControlClick(float x,float y){
  if(x>=944&&x<978&&y>=13&&y<47){Toggle();return true;}
  if(prevButton!.gameObject.activeSelf&&y>=658&&y<682){
   float left=StudioNative?262:IsBrowse?266:22;
   if(x>=left&&x<left+112){ScrollTo(scroll-9);return true;}
   if(x>=866&&x<978){ScrollTo(scroll+9);return true;}
  }
  if(scrollTrack!.gameObject.activeSelf&&MaxScroll>0&&x>=958&&x<978&&y>=ListStart&&y<ListStart+ListHeight){
   draggingScroll=true;dragOffset=y>=ThumbY&&y<ThumbY+ThumbHeight?y-ThumbY:ThumbHeight/2;
   DragScroll(y);PaintScroll();return true;
  }
  return false;
 }
 static void DragScroll(float y){
  float span=ListHeight-ThumbHeight;
  if(span>0)ScrollTo(Mathf.RoundToInt((y-ListStart-dragOffset)/span*MaxScroll));
 }
 static void MouseScrollTick(IntPtr wnd){
  if(draggingScroll){
   if((GetAsyncKeyState(0x01)&0x8000)==0){draggingScroll=false;PaintScroll();}
   else if(MenuPoint(wnd,out _,out var dragY))DragScroll(dragY);
  }
  if(wheelUnavailable||MaxScroll==0||!MenuPoint(wnd,out float x,out float y)||x<(StudioNative?262:IsBrowse?266:22)||x>=980||y<ListStart||y>=ListStart+ListHeight)return;
  try{
   float delta=Input.mouseScrollDelta.y;
   if(float.IsFinite(delta)&&Math.Abs(delta)>.001f)ScrollTo(scroll-Math.Sign(delta)*Math.Clamp(Mathf.CeilToInt(Math.Abs(delta))*3,1,18));
  }catch(Exception e){wheelUnavailable=true;L.LogWarning("Mouse wheel unavailable; use scrollbar or page buttons. "+e.Message);}
 }
}

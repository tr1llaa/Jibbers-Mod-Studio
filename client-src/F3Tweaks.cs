using UnityEngine;
using UnityEngine.UI;
using System.Globalization;
public sealed partial class MenuPlugin {
 // Independent F3 panel: no changes to F8 tabs, list, selection or layout.
 static GameObject? f3Panel;
 static bool f3Open, f3OldCursor;
 static CursorLockMode f3OldLock;
 static int f3Group=0,f3Offset,f3Cursor;
 static bool f3Moves;
 static Image? f3MovesButton;
 static TweakField? f3Drag;
 static float f3InputAfter,f3WriteAfter;
 static string f3Notice="Choose a category. Drag a slider to tune.";
 static Text? f3Header,f3PresetLabel,f3Footer,f3Page;
 static readonly Image[] f3Categories=new Image[15],f3Rows=new Image[12],f3Tracks=new Image[12],f3Fills=new Image[12],f3Thumbs=new Image[12];
 static readonly Text[] f3Names=new Text[12],f3Values=new Text[12],f3Defaults=new Text[12];
 static readonly Image[] f3Resets=new Image[12];
 const float F3ListX=260,F3ListY=132,F3RowStep=43,F3SliderX=300,F3SliderWidth=216;
 static void F3Button(Transform t,string name,string title,float x,float y,float w,float h){var a=Box(t,name,x,y,w,h,card);Label(a.transform,name+" label",title,0,0,w,h,16,white,TextAnchor.MiddleCenter);}
 static void CreateF3(){
  var p=Box(canvas!.transform,"Dedicated tweaks",panelX-110,panelY,1000,760,bg);f3Panel=p.gameObject;var t=p.transform;
  Box(t,"Accent",0,0,1000,4,accent);UiIcon(t,"sliders",22,19,28,uiSoft);UiTitle(t,"Title","JIBBERS  /  TWEAKS",62,13,550,39,30);F3Button(t,"Close","X",944,13,34,34);
  Label(t,"Hint","Quick tuning · shared session values",24,55,940,26,17,muted);
  F3Button(t,"Previous preset","<",260,85,40,34);f3PresetLabel=Label(t,"Preset","DEFAULT",305,85,200,34,18,white,TextAnchor.MiddleCenter);F3Button(t,"Next preset",">",510,85,40,34);F3Button(t,"New preset","Save preset",560,85,120,34);F3Button(t,"Reset","Reset all",690,85,120,34);
  for(int i=0;i<ParityGroups.Length;i++){var a=Box(t,"Category "+i,22,132+i*34,220,31,card);f3Categories[i]=a;Label(a.transform,"Name",StudioName(TweakGroupTitle(ParityGroups[i].group))+" · "+ParityGroups[i].fields.Length,9,0,205,31,14,white);}
  f3MovesButton=Box(t,"MoveSets",22,646,220,38,card);Label(f3MovesButton.transform,"Title","Community MoveSets",9,0,205,38,15,white);
  f3Header=Label(t,"Section","",260,120,716,12,11,muted);
  for(int i=0;i<12;i++){var a=Box(t,"Tweak row",F3ListX,F3ListY+i*F3RowStep,718,40,card);f3Rows[i]=a;f3Names[i]=Label(a.transform,"Parameter","",12,0,280,23,15,white);f3Defaults[i]=Label(a.transform,"Default state","",12,22,280,16,11,muted);f3Tracks[i]=Box(a.transform,"Track",F3SliderX,17,F3SliderWidth,6,new Color(.12f,.14f,.21f,1));f3Fills[i]=Box(a.transform,"Fill",F3SliderX,17,F3SliderWidth,6,accent);f3Thumbs[i]=Box(a.transform,"Thumb",F3SliderX,10,12,20,white);f3Values[i]=Label(a.transform,"Value","",524,0,132,40,14,white,TextAnchor.MiddleRight);f3Resets[i]=Box(a.transform,"Reset field",664,4,50,32,uiNav);Label(f3Resets[i].transform,"Reset","Reset",0,0,50,32,12,muted,TextAnchor.MiddleCenter);}
  F3Button(t,"Previous page","< Previous",260,656,120,28);F3Button(t,"Next page","Next >",858,656,120,28);f3Page=Label(t,"Page","",390,656,450,28,15,muted,TextAnchor.MiddleCenter);
  f3Footer=Label(t,"Status","",24,691,952,55,16,muted);f3Panel.SetActive(false);
 }
 static void F3Paint(){if(f3Panel==null)return;F3MoveHeader();if(f3Moves){F3PaintMoves();return;}f3MovesButton!.color=card;var group=ParityGroups[f3Group];f3Offset=Math.Clamp(f3Offset,0,Math.Max(0,group.fields.Length-12));f3Cursor=Math.Clamp(f3Cursor,f3Offset,Math.Min(f3Offset+11,group.fields.Length-1));
  for(int i=0;i<f3Categories.Length;i++)f3Categories[i].color=i==f3Group?accent:card;
  f3PresetLabel!.text=tweakPreset<0?"CUSTOM":tweakPreset==0?"DEFAULT":"PRESET "+tweakPreset;
  f3Header!.text=TweakGroupTitle(group.group)+"  /  "+group.fields.Length+" CONTROLS";
  f3Page!.text=$"{f3Offset+1}–{Math.Min(f3Offset+12,group.fields.Length)} of {group.fields.Length}";
  for(int i=0;i<12;i++){int n=f3Offset+i;bool show=n<group.fields.Length;f3Rows[i].gameObject.SetActive(show);if(!show)continue;f3Rows[i].color=n==f3Cursor?new Color(.24f,.20f,.39f,1):card;
   var f=new TweakField(group.group,group.fields[n]);f3Names[i].text=StudioName(TweakTitle(f.Name));bool ready=TweakRead(f,out var b,out var value)&&b!=null&&value!=null;bool slider=ready&&value is float;f3Defaults[i].gameObject.SetActive(true);f3Defaults[i].text=!ready?"Unavailable":!TweakEditable?"Solo only":tweakChanged.Contains(f)?"Modified · default "+Convert.ToString(b!.Baseline,CultureInfo.InvariantCulture):"Session default";f3Resets[i].gameObject.SetActive(ready);
   f3Tracks[i].gameObject.SetActive(slider);f3Fills[i].gameObject.SetActive(slider);f3Thumbs[i].gameObject.SetActive(slider);f3Values[i].color=TweakEditable?white:muted;f3Fills[i].color=TweakEditable?accent:muted;f3Thumbs[i].color=TweakEditable?white:muted;
   if(!ready){f3Values[i].text="UNAVAILABLE";continue;}
   if(value is float v){var r=TweakRange(f,(float)b!.Baseline);float q=Mathf.Clamp01((v-r.lo)/(r.hi-r.lo));Position(f3Fills[i].rectTransform,F3SliderX,17,Math.Max(1,q*F3SliderWidth),6);Position(f3Thumbs[i].rectTransform,F3SliderX+q*F3SliderWidth-6,10,12,20);f3Values[i].text=v.ToString("0.######",CultureInfo.InvariantCulture);}
   else f3Values[i].text="< "+(value is bool on?(on?"ON":"OFF"):value!.ToString())+" >";
  }
  f3Footer!.text=(TweakEditable?f3Notice:"Physics locked during multiplayer. Leave your session to edit.")+"\nF3 / Esc close   ·   ↑ ↓ select   ·   ← → adjust   ·   Session only";
 }
 static void F3Close(){if(!f3Open)return;MoveCancelConfirm();f3Open=false;f3Drag=null;f3Panel?.SetActive(false);Cursor.lockState=f3OldLock;Cursor.visible=f3OldCursor;L.LogInfo("F3_TWEAKS_CLOSE");}
 static void F3Toggle(){if(f3Open){F3Close();return;}if(lastScene!=3)return;if(placerArmed)PlacerExit();if(open)Toggle();if(f3Panel==null)CreateF3();f3OldCursor=Cursor.visible;f3OldLock=Cursor.lockState;f3Open=true;f3InputAfter=Time.realtimeSinceStartup+.2f;f3Panel!.SetActive(true);if(f3Moves)F3LoadMoves();Cursor.lockState=CursorLockMode.None;Cursor.visible=true;F3Paint();L.LogInfo("F3_TWEAKS_OPEN");}
 static void F3Action(Action a){string old=message;try{a();f3Notice=message;}catch(Exception e){f3Notice="Tweak action failed.";L.LogWarning("F3_ACTION_FAIL "+e.GetType().Name);}finally{message=old;}F3Paint();}
 static void F3DragAt(float x){if(f3Drag==null||!TweakRead(f3Drag,out var b,out var v)||b==null||v is not float current)return;var r=TweakRange(f3Drag,(float)b.Baseline);float next=Math.Clamp(Mathf.Lerp(r.lo,r.hi,Mathf.Clamp01((x-F3ListX-F3SliderX)/F3SliderWidth)),r.lo,r.hi);if(Time.realtimeSinceStartup<f3WriteAfter)return;f3WriteAfter=Time.realtimeSinceStartup+.05f;if(Math.Abs(next-current)<(r.hi-r.lo)/500)return;if(TweakWrite(f3Drag,next)){tweakPreset=-1;f3Notice=TweakTitle(f3Drag.Name)+": "+next.ToString("0.######",CultureInfo.InvariantCulture);F3Paint();}}
 static void F3Click(float x,float y){
  if(x>=944&&x<978&&y>=13&&y<47){F3Close();return;}
  if(!f3Moves&&y>=85&&y<119){if(!TweakEditable)return;if(x>=260&&x<300)F3Action(()=>TweakSelectPreset(-1));else if(x>=510&&x<550)F3Action(()=>TweakSelectPreset(1));else if(x>=560&&x<680)F3Action(TweakNewPreset);else if(x>=690&&x<810)F3Action(TweakRestore);return;}
  if(x>=22&&x<242&&y>=646&&y<684){f3Moves=true;f3Offset=0;F3LoadMoves();F3Paint();return;}
  if(x>=22&&x<242&&y>=132&&y<132+ParityGroups.Length*34){MoveCancelConfirm();f3Moves=false;f3Group=(int)((y-132)/34);f3Offset=f3Cursor=0;f3Notice="Select a parameter.";F3Paint();return;}
  if(f3Moves){F3MoveClick(x,y);return;}
  if(y>=656&&y<684){if(x>=260&&x<380)f3Offset-=12;else if(x>=858&&x<978)f3Offset+=12;F3Paint();return;}
  if(!TweakEditable){F3Paint();return;}if(x<F3ListX||x>=978||y<F3ListY||y>=F3ListY+12*F3RowStep)return;
  var g=ParityGroups[f3Group];int i=f3Offset+(int)((y-F3ListY)/F3RowStep);if(i>=g.fields.Length)return;f3Cursor=i;var f=new TweakField(g.group,g.fields[i]);if(!TweakRead(f,out _,out var v)||v==null)return;
  if(x>=F3ListX+664){F3Action(()=>{if(TweakRead(f,out var b,out _)&&b!=null&&TweakWrite(f,b.Baseline,true)){tweakPreset=-1;message="Restored session default.";}});return;}
  if(v is float){if(x>=F3ListX+F3SliderX-8&&x<=F3ListX+F3SliderX+F3SliderWidth+8){f3Drag=f;f3WriteAfter=0;F3DragAt(x);}}
  else if(x>=F3ListX+524)F3Action(()=>TweakCycle(f,x<F3ListX+590?-1:1));
 }
 static bool F3Point(IntPtr wnd,out float x,out float y){bool ok=MenuPoint(wnd,out x,out y);x+=110;return ok;}
 static void F3Reposition(){if(f3Panel!=null)Position(f3Panel.GetComponent<RectTransform>(),panelX-110,panelY,1000,760);}
 static void F3Tick(IntPtr wnd){if(lastScene!=3){F3Close();return;}if(Time.realtimeSinceStartup<f3InputAfter){Press(1);return;}
  if(Press(0x1B)){F3Close();return;}if(f3Drag!=null){Press(1);if(!TweakEditable){f3Drag=null;F3Paint();}else if(!Held(1)){if(F3Point(wnd,out float finalX,out _)){f3WriteAfter=0;F3DragAt(finalX);}f3Drag=null;}else if(F3Point(wnd,out float dx,out _))F3DragAt(dx);return;}
  if(!f3Moves){int d=Press(0x26)?-1:Press(0x28)?1:0;if(d!=0){f3Cursor=Math.Clamp(f3Cursor+d,0,ParityGroups[f3Group].fields.Length-1);if(f3Cursor<f3Offset)f3Offset=f3Cursor;if(f3Cursor>=f3Offset+12)f3Offset=f3Cursor-11;F3Paint();}int step=Press(0x25)?-1:Press(0x27)?1:0;if(step!=0&&TweakEditable){var g=ParityGroups[f3Group];F3Action(()=>TweakCycle(new TweakField(g.group,g.fields[f3Cursor]),step));}}
  if(F3Point(wnd,out float x,out float y)){if(Press(1))F3Click(x,y);if(f3Open&&x>=F3ListX&&x<978&&y>=F3ListY&&y<648){try{float delta=Input.mouseScrollDelta.y;if(float.IsFinite(delta)&&Math.Abs(delta)>.001f){f3Offset-=Math.Sign(delta)*3;F3Paint();}}catch{}}}else Press(1);
 }
}

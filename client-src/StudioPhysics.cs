using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static GameObject? studioPhysics;
 static readonly Image[] studioCats=new Image[15];
 static readonly Text[] studioCatLabels=new Text[15],studioChanges=new Text[9];
 static readonly Image[] studioMinus=new Image[9],studioPlus=new Image[9],studioSwitch=new Image[9],studioSwitchThumb=new Image[9];
 static Text? studioTitle,studioPreset,studioNote;
 static bool StudioNative=>tab==2&&hybridGroup==1;
 static float StudioRowX=>StudioNative?262:tab==0&&fittingModel?266:22;
 static float StudioTrackX=>StudioNative?304:tab==0&&fittingModel?250:414;
 static float StudioTrackW=>StudioNative?190:tab==0&&fittingModel?240:330;
 static float StudioResetX=>StudioNative?654:tab==0&&fittingModel?635:872;
 static void StudioCreate(){
  studioPhysics=new GameObject("Physics editor");studioPhysics.transform.SetParent(panel!.transform,false);var t=studioPhysics.transform;
  for(int i=0;i<ParityGroups.Length;i++){
   var b=Box(t,"Physics category",22,156+i*33,228,30,card);studioCats[i]=b;
   studioCatLabels[i]=Label(b.transform,"Category name","",10,0,208,30,14,white);
  }
  studioTitle=UiTitle(t,"Active category","",262,99,270,39,19);
  UiButton(t,"Prior preset","<",536,100,40,36);studioPreset=Label(t,"Preset","",580,100,116,36,14,white,TextAnchor.MiddleCenter);UiButton(t,"Next preset",">",700,100,40,36);
  UiButton(t,"Save preset","Save",748,100,104,36);UiButton(t,"Reset tuning","Reset all",860,100,118,36);
  studioNote=Label(t,"Tuning help","",22,651,228,35,12,muted);
  for(int i=0;i<9;i++){
   var r=rowbg[i].transform;studioChanges[i]=Label(r,"Default state","",12,26,270,18,11,muted);
   studioMinus[i]=Box(r,"Decrease",510,7,38,32,uiNav);Label(studioMinus[i].transform,"Minus","−",0,0,38,32,18,white,TextAnchor.MiddleCenter);
   studioPlus[i]=Box(r,"Increase",610,7,38,32,uiNav);Label(studioPlus[i].transform,"Plus","+",0,0,38,32,18,white,TextAnchor.MiddleCenter);
   studioSwitch[i]=Box(r,"Boolean switch",548,9,64,28,uiNav);studioSwitchThumb[i]=Box(studioSwitch[i].transform,"Switch knob",4,4,20,20,white);studioSwitch[i].gameObject.SetActive(false);studioMinus[i].gameObject.SetActive(false);studioPlus[i].gameObject.SetActive(false);studioChanges[i].gameObject.SetActive(false);
  }
  studioPhysics.SetActive(false);
 }
 static string StudioName(string s)=>System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
 static void StudioNativeRows(){
  if(tweakCategory<0||tweakCategory>=ParityGroups.Length)tweakCategory=0;
  var g=ParityGroups[tweakCategory];
  foreach(var n in g.fields){var f=new TweakField(g.group,n);tweakRowsByIndex[labels.Count]=f;Add(StudioName(TweakTitle(n)),()=>TweakCycle(f,1));}
 }
 static void StudioLayout(){
  studioPhysics!.SetActive(StudioNative);
  if(!StudioNative){for(int i=0;i<2;i++){Position(hybridGroupBg[i].rectTransform,22+i*191,98,184,40);Position(hybridGroupBg[i].transform.GetChild(0).GetComponent<RectTransform>(),0,0,184,40);}return;}
  for(int i=0;i<2;i++){Position(hybridGroupBg[i].rectTransform,22+i*116,98,112,40);Position(hybridGroupBg[i].transform.GetChild(0).GetComponent<RectTransform>(),0,0,112,40);}

  // General mode remains reachable using the fixed left header.
  for(int i=0;i<9;i++){
   Position(rowbg[i].rectTransform,262,156+i*51,688,46);
   Position(rows[i].rectTransform,12,0,280,27);
   Position(rowStatus[i].rectTransform,300,0,330,46);
  }
 }
 static void StudioPaint(){
  bool native=StudioNative;
  for(int i=0;i<9;i++){
   int k=scroll+i;bool field=native&&tweakRowsByIndex.ContainsKey(k);
   studioChanges[i].gameObject.SetActive(field);studioSwitch[i].gameObject.SetActive(false);studioMinus[i].gameObject.SetActive(false);studioPlus[i].gameObject.SetActive(false);
   if(!field){Position(hybridReset[i].transform.GetChild(0).GetComponent<RectTransform>(),0,0,43,32);if(tab==0&&fittingModel&&hybridSliders.ContainsKey(k)){Position(rows[i].rectTransform,12,0,225,39);rows[i].fontSize=15;Position(hybridValue[i].transform.parent.GetComponent<RectTransform>(),505,4,120,30);Position(hybridValue[i].rectTransform,0,0,120,30);Position(hybridReset[i].rectTransform,635,4,43,30);rowStatus[i].gameObject.SetActive(false);}continue;}
   var f=tweakRowsByIndex[k];bool ready=TweakRead(f,out var b,out var v)&&b!=null&&v!=null;
   studioChanges[i].text=!ready?"Unavailable in this scene":!TweakEditable?"Solo only":tweakChanged.Contains(f)?"Modified • default "+Convert.ToString(b!.Baseline,System.Globalization.CultureInfo.InvariantCulture):"Session default";
   studioChanges[i].color=ready&&tweakChanged.Contains(f)?uiSoft:muted;
   Position(rows[i].rectTransform,12,0,280,27);rows[i].fontSize=15;
   bool slider=hybridSliders.ContainsKey(k);if(slider)rowStatus[i].gameObject.SetActive(false);
   if(slider){Position(hybridValue[i].transform.parent.GetComponent<RectTransform>(),548,7,60,32);Position(hybridValue[i].rectTransform,0,0,60,32);hybridValue[i].fontSize=12;studioMinus[i].gameObject.SetActive(true);studioPlus[i].gameObject.SetActive(true);studioMinus[i].color=TweakEditable?uiNav:card;studioPlus[i].color=TweakEditable?uiNav:card;}
   else{rowStatus[i].gameObject.SetActive(true);Position(rowStatus[i].rectTransform,304,0,196,46);rowStatus[i].text=ready?Convert.ToString(v)??"": "Unavailable";hybridReset[i].gameObject.SetActive(ready&&TweakEditable);if(ready&&v is bool on){studioSwitch[i].gameObject.SetActive(true);studioSwitch[i].color=on&&TweakEditable?accent:uiNav;Position(studioSwitchThumb[i].rectTransform,on?40:4,4,20,20);rowStatus[i].text=on?"On":"Off";}else{studioMinus[i].gameObject.SetActive(ready&&TweakEditable);studioPlus[i].gameObject.SetActive(ready&&TweakEditable);}}
   Position(hybridReset[i].rectTransform,654,7,32,32);Position(hybridReset[i].transform.GetChild(0).GetComponent<RectTransform>(),0,0,32,32);
  }
  if(!native)return;
  var g=ParityGroups[tweakCategory];studioTitle!.text=StudioName(TweakGroupTitle(g.group));
  studioPreset!.text=tweakPreset<0?"Custom":tweakPreset==0?"Default":"Preset "+tweakPreset;
  studioNote!.text=TweakEditable?"Solo tuning ? [ ] categories":"Locked in multiplayer";
  for(int i=0;i<ParityGroups.Length;i++){studioCats[i].color=i==tweakCategory?accent:card;studioCatLabels[i].text=StudioName(TweakGroupTitle(ParityGroups[i].group))+"  ·  "+ParityGroups[i].fields.Length;}
 }
 static void StudioStepSelected(int d){if(tab==2&&!TweakEditable)return;if(hybridSliders.TryGetValue(index,out var s)&&s.Enabled){if(StudioNative&&tweakRowsByIndex.TryGetValue(index,out var f))TweakCycle(f,d);else {float v=s.Read();if(float.IsFinite(v))s.Write(Math.Clamp(v+d*(s.Max-s.Min)/100,s.Min,s.Max));}Refresh();}else if(StudioNative&&tweakRowsByIndex.TryGetValue(index,out var f)) {TweakCycle(f,d);Refresh();}}
 static bool StudioClick(float x,float y){
  if(!StudioNative)return false;
  if(x>=22&&x<250&&y>=156&&y<156+ParityGroups.Length*33){int c=(int)((y-156)/33);if((y-156)%33<30){tweakCategory=c;index=scroll=0;Refresh();}return true;}
  if(y>=100&&y<136&&x>=536&&x<978){if(TweakEditable){if(x<576)TweakSelectPreset(-1);else if(x>=700&&x<740)TweakSelectPreset(1);else if(x>=748&&x<852)TweakNewPreset();else if(x>=860)TweakRestore();}else message="Physics is locked during multiplayer.";Refresh();return true;}
  if(x>=262&&x<950&&y>=156&&y<615){if((y-156)%51>=46)return true;int k=scroll+(int)((y-156)/51);if(!tweakRowsByIndex.TryGetValue(k,out var f))return true;
   if(!TweakEditable){message="Physics is locked during multiplayer.";PaintRows();return true;}
   float local=x-262;
   if(local>=654&&local<686){if(TweakRead(f,out var b,out _)&&b!=null&&TweakWrite(f,b.Baseline,true)){tweakPreset=-1;message="Restored session default.";}Refresh();return true;}
   if(TweakRead(f,out _,out var current)&&current is bool&&local>=548&&local<612){TweakCycle(f,1);Refresh();return true;}
   if(local>=510&&local<548||local>=610&&local<648){if(current is bool)return true;TweakCycle(f,local<548?-1:1);Refresh();return true;}
   if(hybridSliders.ContainsKey(k)&&local>=294&&local<=504){hybridDrag=k;hybridLastWrite=float.NaN;hybridWriteTime=0;HybridSetDrag(x);return true;}
   index=k;PaintRows();return true;
  }
  return false;
 }
}

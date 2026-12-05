using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static GameObject? hybridShell,hybridHome;
 static readonly string[] HybridNames={"Appearance","Maps","Physics Studio","Content Browser","Multiplayer","Settings","Overview","World","Object Studio"};
 static readonly int[] hybridOrder={6,4,1,0,2,7,8,3,5};
 static readonly string[] hybridGlyph={"◇","△","≡","▤","◎","⚙","⌂","☼","□"};
 static readonly Image[] hybridNav=new Image[9],hybridGroupBg=new Image[5],hybridTrack=new Image[9],hybridFill=new Image[9],hybridKnob=new Image[9],hybridReset=new Image[9];
 static readonly Text[] hybridValue=new Text[9];
 static Text? hybridHero,hybridSession,hybridSection;
 static readonly Image[] homeAction=new Image[7];
 static int hybridGroup,hybridDrag=-1;static bool uiSkyDirty,uiFitDirty;static float hybridLastWrite=float.NaN,hybridWriteTime;
 static readonly string[] hybridGroups={"General","Native tuning","Equipment","Movement","Advanced"};
 sealed class HybridSlider {public float Min,Max,Default;public Func<float> Read=null!;public Action<float> Write=null!;public bool Enabled=true;}
 static readonly Dictionary<int,HybridSlider> hybridSliders=new();
 static void CreateHybrid(){
  var t=hybridShell!.transform;
  Box(t,"Sidebar",0,0,220,760,new Color(.045f,.055f,.09f,1));
  Box(t,"Sidebar rule",219,0,1,760,new Color(.18f,.20f,.29f,1));
  Box(t,"Brand accent",0,0,220,4,accent);
  UiIcon(t,"mountain",15,18,37,uiSoft);UiTitle(t,"Brand","JIBBERS",59,14,155,36,24);
  Label(t,"Brand detail","MOD STUDIO",60,48,155,20,12,muted);
  for(int i=0;i<9;i++){int k=hybridOrder[i];var b=Box(t,"Navigation "+HybridNames[k],12,94+i*53,196,45,card);hybridNav[k]=b;UiIcon(b.transform,uiIcons[k],13,11,23,white);Label(b.transform,"Name",HybridNames[k],45,0,149,45,17,white);}
  Label(t,"Runtime","●  PRIVATE RUNTIME",18,650,188,24,14,green);
  Label(t,"Build","MIDNIGHT  /  MOD STUDIO",18,677,190,24,12,muted);
  Label(t,"Hint","F8  •  Return to riding",18,710,190,24,13,muted);
  for(int i=0;i<6;i++)tabbg[i].gameObject.SetActive(false);
  for(int i=0;i<5;i++){var b=Box(panel!.transform,"Physics group",22+i*191,98,184,40,card);hybridGroupBg[i]=b;Label(b.transform,"Title",hybridGroups[i],0,0,184,40,16,white,TextAnchor.MiddleCenter);}
  for(int i=0;i<9;i++){var r=rowbg[i].transform;hybridTrack[i]=Box(r,"Slider track",414,20,330,6,new Color(.22f,.25f,.34f,1));hybridFill[i]=Box(r,"Slider fill",414,20,1,6,accent);hybridKnob[i]=Box(r,"Slider handle",414,15,12,16,white);var v=Box(r,"Value background",758,7,102,32,bg);hybridValue[i]=Label(v.transform,"Value","",0,0,102,32,16,white,TextAnchor.MiddleCenter);hybridReset[i]=Box(r,"Reset",872,7,43,32,bg);Label(hybridReset[i].transform,"Reset icon","Reset",0,0,43,32,12,muted,TextAnchor.MiddleCenter);}
  hybridHome=new GameObject("Dashboard");hybridHome.transform.SetParent(panel!.transform,false);var h=hybridHome.transform;
  var hero=Box(h,"Session hero",22,99,956,248,new Color(.12f,.15f,.23f,1));Box(hero.transform,"Hero accent",0,0,6,248,accent);
  uiHeroArt=UiPicture(hero.transform,"Mountain art",0,0,956,248);Box(hero.transform,"Hero tint",0,110,956,138,new Color(.035f,.05f,.085f,.86f));Label(hero.transform,"Eyebrow","CURRENT MOUNTAIN",24,112,880,24,13,uiSoft);
  hybridHero=UiTitle(hero.transform,"Map name","",24,136,890,56,38);
  hybridSession=Label(hero.transform,"Session","",26,190,890,42,17,white);
  UiIcon(hero.transform,"mountain",885,24,43,white);
  Label(h,"Actions title","Quick actions",22,365,900,36,24,white);
  string[] titles={"Join a session","Change map","Customise rider","Tune physics"};
  string[] glyphs={"◎","△","◇","≡"};
  for(int i=0;i<4;i++){var b=Box(h,"Quick action",22+i*241,410,230,125,card);homeAction[i]=b;UiIcon(b.transform,new[]{"users","mountain","shirt","sliders"}[i],96,17,38,uiSoft);Label(b.transform,"Action",titles[i],0,69,230,40,19,white,TextAnchor.MiddleCenter);}
  hybridSection=Label(panel!.transform,"Section context","",22,98,956,40,17,muted);HybridCreateWorld();UiCreatePages();StudioCreate();StudioActionCreate();
  Label(h,"Other title","Explore more",22,550,900,32,22,white);
  string[] more={"World & skyboxes","Object editor","Community content"};
  for(int i=0;i<3;i++){var b=Box(h,"More action",22+i*321,594,310,51,card);homeAction[4+i]=b;Label(b.transform,"Title",more[i],0,0,310,51,17,white,TextAnchor.MiddleCenter);}
 }
 static void HybridHomeRows(){Add("Join a session",()=>Tab(4));Add("Change map",()=>Tab(1));Add("Customise rider",()=>Tab(0));Add("Tune physics",()=>Tab(2));Add("World & skyboxes",()=>Tab(7));Add("Object editor",()=>Tab(8));Add("Community content",()=>Tab(3));}
 static void HybridAddSlider(string name,float min,float max,float def,Func<float> read,Action<float> write,bool enabled=true){
  hybridSliders[labels.Count]=new HybridSlider{Min=min,Max=max,Default=def,Read=read,Write=write,Enabled=enabled};
  Add(name,()=>{if(enabled){float v=read();if(float.IsFinite(v))write(Math.Clamp(v+(max-min)*.05f,min,max));}else message="Control unavailable in this scene.";});
 }
 static void HybridPhysicsRows(){
  tweakRowsByIndex.Clear();
  if(hybridGroup==0){HybridAddSlider("Time scale",.25f,1.75f,speedBase,()=>speed,v=>{if(TweakEditable)SetSpeed(v);},TweakEditable);HybridAddSlider("Gravity",.2f,2f,1f,()=>gravity,v=>{if(TweakEditable)SetGravity(v);},gravReady&&TweakEditable);Add("Restore all original physics",()=>{if(TweakEditable)ResetPhysics();else message="Leave multiplayer to restore physics.";});return;}
  StudioNativeRows();
  foreach(var row in tweakRowsByIndex){
   var f=row.Value;if(!TweakRead(f,out var b,out var value)||b==null||value==null){statuses[row.Key]="UNAVAILABLE";continue;}
   if(value is float cur){var range=TweakRange(f,(float)b.Baseline);if(range.hi<=range.lo)continue;hybridSliders[row.Key]=new HybridSlider{Min=range.lo,Max=range.hi,Default=(float)b.Baseline,Enabled=TweakEditable,Read=()=>TweakRead(f,out _,out var v)&&v is float x?x:float.NaN,Write=v=>{if(TweakWrite(f,v)){tweakPreset=-1;message=TweakTitle(f.Name)+": "+v.ToString("0.######");}}};}
   else{statuses[row.Key]=value is bool on?(on?"ON":"OFF"):value.ToString()??"";}
  }
 }
 static void HybridLayout(){
  head!.text=HybridNames[tab];head.fontSize=30;head.fontStyle=FontStyle.Bold;
  for(int i=0;i<9;i++)hybridNav[i].color=i==tab?accent:uiNav;
  for(int i=0;i<5;i++){hybridGroupBg[i].gameObject.SetActive(tab==2&&i<2);hybridGroupBg[i].color=i==hybridGroup?accent:card;}
  hybridHome!.SetActive(tab==6);hybridSection!.gameObject.SetActive(!UiMpDashboard&&!HybridGallery&&(tab==1||tab==4||tab==7||tab==8||tab==5));hybridSection.text=tab==1?"INSTALLED MOUNTAINS  •  select a map to travel":tab==4?(mpBrowsingSessions?"AVAILABLE SESSIONS   /   MAP                                     OCCUPANCY":"CURRENT SESSION  •  join, leave or browse other mountains"):tab==7?"ENVIRONMENT  •  lighting and custom skies":tab==8?"CREATIVE TOOLS  •  object placement":"SYSTEM  •  maintenance and diagnostics";
 }
 static void HybridPaint(){
  bool home=tab==6;
  if(home){for(int i=0;i<7;i++)homeAction[i].color=i==index?new Color(.24f,.20f,.39f,1):card;hybridHero!.text=currentMap;UiSetPicture(uiHeroArt!,UiMapArt(currentMap));lock(mpLock)hybridSession!.text=mpStatus+"  •  "+mpPeers.Length+" other riders  •  "+entries.Count+" library items";scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);}
  prevButton!.gameObject.SetActive(!home&&MaxScroll>0);nextButton!.gameObject.SetActive(!home&&MaxScroll>0);pageLabel!.gameObject.SetActive(!home&&MaxScroll>0);
  for(int i=0;i<9;i++){int k=scroll+i;bool show=!home&&(tab==2||tab==7||tab==0&&fittingModel)&&hybridSliders.TryGetValue(k,out var sl);if(home)rowbg[i].gameObject.SetActive(false);
   hybridTrack[i].gameObject.SetActive(show);hybridFill[i].gameObject.SetActive(show);hybridKnob[i].gameObject.SetActive(show);hybridValue[i].transform.parent.gameObject.SetActive(show);hybridReset[i].gameObject.SetActive(show);
   rows[i].fontSize=18;Position(hybridValue[i].transform.parent.GetComponent<RectTransform>(),758,7,102,32);Position(hybridValue[i].rectTransform,0,0,102,32);hybridValue[i].fontSize=16;Position(hybridReset[i].rectTransform,872,7,43,32);if(!show){if(!IsBrowse)Position(rows[i].rectTransform,12,0,906,46);if((tab==1||tab==4||tab==5||tab==7||tab==2&&hybridGroup==1)&&k<statuses.Count&&statuses[k].Length>0){rowStatus[i].gameObject.SetActive(true);if(tab==5){Position(rowStatus[i].rectTransform,660,0,245,46);rowStatus[i].color=statuses[k]=="ON"?green:muted;}rows[i].rectTransform.sizeDelta=new Vector2(tab==5?635:690,46);}continue;}var a=hybridSliders[k];float v;try{v=a.Read();}catch{v=float.NaN;}
   float frac=float.IsFinite(v)?Mathf.Clamp01((v-a.Min)/(a.Max-a.Min)):0;Position(hybridTrack[i].rectTransform,StudioTrackX,20,StudioTrackW,6);Position(hybridFill[i].rectTransform,StudioTrackX,20,Math.Max(1,StudioTrackW*frac),6);Position(hybridKnob[i].rectTransform,StudioTrackX-6+StudioTrackW*frac,15,12,16);bool canEdit=a.Enabled&&(tab!=2||TweakEditable);hybridFill[i].color=canEdit?accent:muted;hybridKnob[i].color=canEdit?white:muted;hybridValue[i].text=tab==2&&!TweakEditable?"SOLO ONLY":a.Enabled&&float.IsFinite(v)?v.ToString("0.######"):"Unavailable";rows[i].text=labels[k];Position(rows[i].rectTransform,13,0,394,46);
  }
  StudioPaint();HybridWorldPaint();UiPaintPages();StudioActionPaint();
 }
 static bool HybridClick(float x,float y){
  if(x>=-208&&x<-12&&y>=94&&y<94+9*53){int i=(int)((y-94)/53);if((y-94)%53<45)Tab(hybridOrder[i]);return true;}
  if(tab==2&&y>=98&&y<138&&x>=22&&x<(StudioNative?250:404)){hybridGroup=StudioNative?(x<136?0:1):Math.Clamp((int)((x-22)/191),0,1);tweakCategory=-1;index=scroll=0;hybridDrag=-1;Refresh();return true;}
  if(tab==6){if(y>=410&&y<535&&x>=22&&x<978){if((x-22)%241<230){index=Math.Clamp((int)((x-22)/241),0,3);InvokeRow();}return true;}if(y>=594&&y<645&&x>=22&&x<978){if((x-22)%321<310){index=4+Math.Clamp((int)((x-22)/321),0,2);InvokeRow();}return true;} }
  if(StudioClick(x,y))return true;if(StudioActionClick(x,y))return true;
  if(!HybridGallery&&(tab==2||tab==7||tab==0&&fittingModel)&&y>=(IsBrowse?268:156)&&y<(IsBrowse?268+9*43:156+9*51)){int r=(int)((y-(IsBrowse?268:156))/(IsBrowse?43:51)),k=scroll+r;if(hybridSliders.TryGetValue(k,out var a)){if(x<StudioRowX||x>=950)return false;if(tab==2&&!TweakEditable){message="Leave multiplayer to adjust physics.";PaintRows();return true;}if(!a.Enabled)return true;if(x>=StudioRowX+StudioResetX&&x<StudioRowX+StudioResetX+43){try{if(tab!=2||TweakEditable)a.Write(a.Default);}catch(Exception e){message="Reset failed: "+e.Message;}Refresh();return true;}if(x>=StudioRowX+StudioTrackX-12&&x<=StudioRowX+StudioTrackX+StudioTrackW+12){hybridDrag=k;hybridLastWrite=float.NaN;hybridWriteTime=0;HybridSetDrag(x);return true;}}}
  return false;
 }
 static void HybridSetDrag(float x){if((tab==2&&!TweakEditable)||!hybridSliders.TryGetValue(hybridDrag,out var a)||!a.Enabled)return;float v=Mathf.Lerp(a.Min,a.Max,Mathf.Clamp01((x-StudioRowX-StudioTrackX)/StudioTrackW));if(tab==2&&hybridGroup==0)v=Math.Clamp(Mathf.Round(v*1000)/1000,a.Min,a.Max);if(v==hybridLastWrite||Time.realtimeSinceStartup<hybridWriteTime)return;hybridLastWrite=v;hybridWriteTime=Time.realtimeSinceStartup+.05f;try{a.Write(v);HybridPaint();}catch(Exception e){hybridDrag=-1;message="Slider unavailable: "+e.Message;L.LogWarning("HYBRID_SLIDER "+e.Message);}}
 static void UiFlushEdits(){if(uiSkyDirty){uiSkyDirty=false;SkySave();}if(uiFitDirty){uiFitDirty=false;SaveRigidFits();}}
 static void HybridDragTick(IntPtr wnd){if(hybridDrag<0)return;Press(1);if(tab==2&&!TweakEditable){hybridDrag=-1;Refresh();return;}if(!Held(1)){if(MenuPoint(wnd,out var finalX,out _)){hybridWriteTime=0;HybridSetDrag(finalX);}hybridDrag=-1;UiFlushEdits();Refresh();return;}if(MenuPoint(wnd,out var x,out _))HybridSetDrag(x);}
}
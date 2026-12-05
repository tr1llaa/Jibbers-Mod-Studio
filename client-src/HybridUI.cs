using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static GameObject? hybridShell,hybridHome;
 static readonly string[] HybridNames={"Appearance","Maps","Physics Studio","Content Browser","Multiplayer","Settings","Overview","World","Object Studio"};
 static readonly int[] hybridOrder={6,4,1,0,2,7,8,3,5};
 static readonly string[] hybridGlyph={"◇","△","≡","▤","◎","⚙","⌂","☼","□"};
 static readonly Image[] hybridNav=new Image[9],hybridGroupBg=new Image[5],hybridTrack=new Image[9],hybridFill=new Image[9],hybridKnob=new Image[9],hybridReset=new Image[9];
 static readonly Text[] hybridValue=new Text[9];
 static Text? hybridHero,hybridSession;
 static int hybridGroup,hybridDrag=-1;static float hybridLastWrite=float.NaN,hybridWriteTime;
 static readonly string[] hybridGroups={"General","Movement","Equipment","Advanced","All tweaks"};
 sealed class HybridSlider {public float Min,Max,Default;public Func<float> Read=null!;public Action<float> Write=null!;public bool Enabled=true;}
 static readonly Dictionary<int,HybridSlider> hybridSliders=new();
 static void CreateHybrid(){
  var t=hybridShell!.transform;
  Box(t,"Sidebar",0,0,220,760,new Color(.045f,.055f,.09f,1));
  Box(t,"Sidebar rule",219,0,1,760,new Color(.18f,.20f,.29f,1));
  Box(t,"Brand accent",0,0,220,4,accent);
  Label(t,"Brand","JIBBERS",18,17,180,31,27,white);
  Label(t,"Brand detail","M O D   S T U D I O",19,49,190,24,13,muted);
  for(int i=0;i<9;i++){int k=hybridOrder[i];var b=Box(t,"Navigation "+HybridNames[k],12,94+i*53,196,45,card);hybridNav[k]=b;Label(b.transform,"Icon",hybridGlyph[k],12,0,30,45,20,white);Label(b.transform,"Name",HybridNames[k],45,0,149,45,17,white);}
  Label(t,"Runtime","●  PRIVATE RUNTIME",18,650,188,24,14,green);
  Label(t,"Build","HYBRID  /  DEVELOPMENT",18,677,190,24,12,muted);
  Label(t,"Hint","F8  •  Return to riding",18,710,190,24,13,muted);
  for(int i=0;i<6;i++)tabbg[i].gameObject.SetActive(false);
  for(int i=0;i<5;i++){var b=Box(panel!.transform,"Physics group",22+i*191,98,184,40,card);hybridGroupBg[i]=b;Label(b.transform,"Title",hybridGroups[i],0,0,184,40,16,white,TextAnchor.MiddleCenter);}
  for(int i=0;i<9;i++){var r=rowbg[i].transform;hybridTrack[i]=Box(r,"Slider track",414,20,330,6,new Color(.22f,.25f,.34f,1));hybridFill[i]=Box(r,"Slider fill",414,20,1,6,accent);hybridKnob[i]=Box(r,"Slider handle",414,15,12,16,white);var v=Box(r,"Value background",758,7,102,32,bg);hybridValue[i]=Label(v.transform,"Value","",0,0,102,32,16,white,TextAnchor.MiddleCenter);hybridReset[i]=Box(r,"Reset",872,7,43,32,bg);Label(hybridReset[i].transform,"Reset icon","↺",0,0,43,32,20,muted,TextAnchor.MiddleCenter);}
  hybridHome=new GameObject("Dashboard");hybridHome.transform.SetParent(panel!.transform,false);var h=hybridHome.transform;
  var hero=Box(h,"Session hero",22,99,956,248,new Color(.12f,.15f,.23f,1));Box(hero.transform,"Hero accent",0,0,6,248,accent);
  Label(hero.transform,"Eyebrow","CURRENT MOUNTAIN",24,25,880,26,15,muted);
  hybridHero=Label(hero.transform,"Map name","",24,64,890,70,44,white);
  hybridSession=Label(hero.transform,"Session","",26,145,890,42,19,muted);
  Label(hero.transform,"Hint","Your mountain. Your rules.",26,200,890,32,19,white);
  Label(h,"Actions title","Quick actions",22,365,900,36,24,white);
  string[] titles={"Join a session","Change map","Customise rider","Tune physics"};
  string[] glyphs={"◎","△","◇","≡"};
  for(int i=0;i<4;i++){var b=Box(h,"Quick action",22+i*241,410,230,125,card);Label(b.transform,"Icon",glyphs[i],0,10,230,54,35,new Color(.70f,.60f,1,1),TextAnchor.MiddleCenter);Label(b.transform,"Action",titles[i],0,69,230,40,19,white,TextAnchor.MiddleCenter);}
  HybridCreateWorld();
  Label(h,"Other title","Explore more",22,550,900,32,22,white);
  string[] more={"World & skyboxes","Object editor","Community content"};
  for(int i=0;i<3;i++){var b=Box(h,"More action",22+i*321,594,310,51,card);Label(b.transform,"Title",more[i],0,0,310,51,17,white,TextAnchor.MiddleCenter);}
 }
 static void HybridHomeRows(){Add("Join a session",()=>Tab(4));Add("Change map",()=>Tab(1));Add("Customise rider",()=>Tab(0));Add("Tune physics",()=>Tab(2));Add("World & skyboxes",()=>Tab(7));Add("Object editor",()=>Tab(8));Add("Community content",()=>Tab(3));}
 static void HybridAddSlider(string name,float min,float max,float def,Func<float> read,Action<float> write,bool enabled=true){
  hybridSliders[labels.Count]=new HybridSlider{Min=min,Max=max,Default=def,Read=read,Write=write,Enabled=enabled};
  Add(name,()=>{if(enabled)write(Math.Clamp(read()+(max-min)*.05f,min,max));else message="Control unavailable in this scene.";});
 }
 static void HybridPhysicsRows(){
  if(hybridGroup==0){HybridAddSlider("Time scale",.25f,1.75f,speedBase,()=>speed,SetSpeed);HybridAddSlider("Gravity",.2f,2f,1f,()=>gravity,SetGravity,gravReady);Add("Restore original simulation physics",ResetPhysics);Add("Restore native tweak defaults",TweakRestore);return;}
  if(hybridGroup==4){TweakRows();return;}
  for(int i=0;i<TweakDefs.GetLength(0);i++){
   string g=TweakDefs[i,0],pr=TweakDefs[i,1],name=TweakDefs[i,2];
   int group=g=="SteeringTweak"||g=="OnFootTweak"||g=="JumpTweak"?1:g=="SkiTweak"?2:3;
   if(group!=hybridGroup)continue;var tw=TweakGet(g);if(tw==null)continue;
   try{float cur=TweakRead(tw,pr);if(!float.IsFinite(cur)||cur<0)continue;string key=TKey(g,pr);if(key=="")continue;float def=tweakOrig.TryGetValue(key,out var orig)?orig:cur;
    if(def<=0){Add(name+"  /  zero baseline",()=>{message="Use All tweaks for original controls.";});continue;}
    float max=Math.Min(1000000f,Math.Max(def*2f,cur));
    HybridAddSlider(name,0,max,def,()=>TweakRead(tw,pr),v=>{if(TKey(g,pr)!=key){message="Rider changed; refresh and retry.";return;}if(!tweakOrig.ContainsKey(key))tweakOrig[key]=def;TweakProp(tw,pr)!.SetValue(tw,Math.Clamp(v,0,max));message=name+" set to "+v.ToString("0.###");L.LogInfo("HYBRID_TWEAK "+g+"."+pr+" "+v);});
   }catch(Exception e){L.LogWarning("HYBRID_BIND "+e.Message);}
  }
  if(hybridGroup==3){Add("Toggle landing assistant",()=>TweakToggle("LandingAssistantTweak","assist"));Add("Toggle takeoff stabilizer",()=>TweakToggle("TakeoffStabilizerTweak","enabled"));Add("Toggle butter spin",()=>TweakToggle("SteeringTweak","butterSpin"));}
  Add("Restore native tweak defaults",TweakRestore);
 }
 static void HybridLayout(){
  head!.text=HybridNames[tab];head.fontSize=32;
  for(int i=0;i<9;i++)hybridNav[i].color=i==tab?accent:new Color(.07f,.085f,.13f,1);
  for(int i=0;i<5;i++){hybridGroupBg[i].gameObject.SetActive(tab==2);hybridGroupBg[i].color=i==hybridGroup?accent:card;}
  hybridHome!.SetActive(tab==6);
 }
 static void HybridPaint(){
  bool home=tab==6;
  if(home){hybridHero!.text=currentMap;hybridSession!.text="Local library  •  "+entries.Count+" items";scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);}
  prevButton!.gameObject.SetActive(!home);nextButton!.gameObject.SetActive(!home);pageLabel!.gameObject.SetActive(!home);
  for(int i=0;i<9;i++){int k=scroll+i;bool show=!home&&tab==2&&hybridSliders.TryGetValue(k,out var sl);if(home)rowbg[i].gameObject.SetActive(false);
   hybridTrack[i].gameObject.SetActive(show);hybridFill[i].gameObject.SetActive(show);hybridKnob[i].gameObject.SetActive(show);hybridValue[i].transform.parent.gameObject.SetActive(show);hybridReset[i].gameObject.SetActive(show);
   if(!show)continue;var a=hybridSliders[k];float v;try{v=a.Read();}catch{v=float.NaN;}
   float frac=float.IsFinite(v)?Mathf.Clamp01((v-a.Min)/(a.Max-a.Min)):0;Position(hybridFill[i].rectTransform,414,20,Math.Max(1,330*frac),6);Position(hybridKnob[i].rectTransform,408+330*frac,15,12,16);hybridValue[i].text=a.Enabled&&float.IsFinite(v)?v.ToString("0.###"):"Unavailable";rows[i].text=labels[k];Position(rows[i].rectTransform,13,0,394,46);
  }
  HybridWorldPaint();
 }
 static bool HybridClick(float x,float y){
  if(x>=-208&&x<-12&&y>=94&&y<94+9*53){int i=(int)((y-94)/53);if((y-94)%53<45)Tab(hybridOrder[i]);return true;}
  if(tab==2&&y>=98&&y<138&&x>=22&&x<978){hybridGroup=Math.Clamp((int)((x-22)/191),0,4);index=scroll=0;hybridDrag=-1;Refresh();return true;}
  if(tab==6){if(y>=410&&y<535&&x>=22&&x<978){index=Math.Clamp((int)((x-22)/241),0,3);InvokeRow();return true;}if(y>=594&&y<645&&x>=22&&x<978){index=4+Math.Clamp((int)((x-22)/321),0,2);InvokeRow();return true;} }
  if(tab==2&&y>=156&&y<156+9*51){int r=(int)((y-156)/51),k=scroll+r;if(hybridSliders.TryGetValue(k,out var a)&&a.Enabled){if(x>=22+872&&x<22+915){a.Write(a.Default);Refresh();return true;}if(x>=22+402&&x<=22+756){hybridDrag=k;hybridLastWrite=float.NaN;hybridWriteTime=0;HybridSetDrag(x);return true;}}}
  return false;
 }
 static void HybridSetDrag(float x){if(!hybridSliders.TryGetValue(hybridDrag,out var a)||!a.Enabled)return;float v=Mathf.Lerp(a.Min,a.Max,Mathf.Clamp01((x-436)/330));v=Mathf.Round(v*1000)/1000;if(v==hybridLastWrite||Time.realtimeSinceStartup<hybridWriteTime)return;hybridLastWrite=v;hybridWriteTime=Time.realtimeSinceStartup+.05f;try{a.Write(v);HybridPaint();}catch(Exception e){hybridDrag=-1;message="Slider unavailable: "+e.Message;L.LogWarning("HYBRID_SLIDER "+e.Message);}}
 static void HybridDragTick(IntPtr wnd){if(hybridDrag<0)return;if(!Held(1)){if(MenuPoint(wnd,out var finalX,out _)){hybridWriteTime=0;HybridSetDrag(finalX);}hybridDrag=-1;Refresh();return;}if(MenuPoint(wnd,out var x,out _))HybridSetDrag(x);}
}
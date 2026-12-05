using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
public sealed partial class MenuPlugin {
 static GameObject? hybridSkyRoot;
 static bool hybridSkyAdvanced,hybridSkyLoaded;static int hybridSkyFocus;
 static Image[] hybridSkyCards=new Image[8];
 static Text[] hybridSkyStatus=new Text[8];
 static bool HybridGallery=>tab==7&&skyPage&&!hybridSkyAdvanced;
 static void HybridCreateWorld(){
  hybridSkyRoot=new GameObject("Skybox gallery");hybridSkyRoot.transform.SetParent(panel!.transform,false);
  var t=hybridSkyRoot.transform;
  Label(t,"Heading","Skybox gallery",22,94,720,48,25,white);
  var b=Box(t,"Back",824,103,154,34,card);Label(b.transform,"Title","‹ World",0,0,154,34,16,white,TextAnchor.MiddleCenter);
  for(int i=0;i<8;i++){
   var tile=Box(t,"Sky "+skyNames[i],22+(i%4)*241,154+(i/4)*223,230,210,card);hybridSkyCards[i]=tile;
   var art=Box(tile.transform,"Thumbnail",7,7,216,145,bg);
   if(i==0)Label(art.transform,"Default","MAP DEFAULT",0,0,216,145,17,muted,TextAnchor.MiddleCenter);
   else{var raw=new GameObject("Sky thumbnail");raw.transform.SetParent(art.transform,false);var ri=raw.AddComponent<RawImage>();ri.raycastTarget=false;Position(ri.rectTransform,0,0,216,145);}
   Label(tile.transform,"Name",skyNames[i],10,156,210,28,16,white);
   hybridSkyStatus[i]=Label(tile.transform,"Status","",10,184,210,20,13,muted);
  }
  var more=Box(t,"Advanced",22,614,956,34,card);Label(more.transform,"Title","Advanced sky settings  •  rotation, brightness and custom PNGs",12,0,932,34,16,white);
  hybridSkyRoot.SetActive(false);
 }
 static void HybridLoadSkyThumbs(){
  if(hybridSkyLoaded)return;hybridSkyLoaded=true;
  for(int i=1;i<8;i++)try{using var s=typeof(MenuPlugin).Assembly.GetManifestResourceStream($"JibbersSkyThumb.{i}.jpg");if(s==null)continue;using var m=new MemoryStream();s.CopyTo(m);var tex=new Texture2D(2,2,TextureFormat.RGB24,false);if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(m.ToArray()),true)){UnityEngine.Object.Destroy(tex);continue;}var raw=hybridSkyCards[i].transform.GetChild(0).GetChild(0).GetComponent<RawImage>();raw.texture=tex;}catch(Exception e){L.LogWarning("HYBRID_THUMB "+i+" "+e.Message);}
 }
 static void HybridWorldRows(){
  Add("Browse skyboxes",()=>{skyPage=true;hybridSkyAdvanced=false;hybridSkyFocus=Math.Clamp(skyChoice,0,7);index=scroll=0;});
  bool ready=dayEnabled&&dayEnv!=null&&!dayFailed&&float.IsFinite(dayEnv.dayNightT)&&dayEnv.dayNightT>=0&&dayEnv.dayNightT<=1;
  HybridAddSlider("Time phase (0–1)",0,1,Math.Clamp(dayBaseT,0,1),()=>dayPendingT??(dayEnv!=null?dayEnv.dayNightT:0),v=>{if(dayEnabled&&dayEnv!=null&&!dayFailed){dayPendingT=Mathf.Clamp(v,0,.9999f);dayHold=true;message="Native phase requested (paused).";}},ready);
  DayNightRows();
 }
 static void HybridWorldPaint(){
  bool gallery=HybridGallery;hybridSkyRoot!.SetActive(gallery);
  if(!gallery)return;HybridLoadSkyThumbs();
  for(int i=0;i<8;i++){hybridSkyCards[i].color=skyChoice==i?accent:i==hybridSkyFocus?new Color(.24f,.20f,.39f,1):card;hybridSkyStatus[i].text=skyChoice==i?(skyFailed?"Unavailable":"Selected"):"Select sky";hybridSkyStatus[i].color=skyChoice==i?white:muted;}
  for(int i=0;i<9;i++)rowbg[i].gameObject.SetActive(false);
  scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);prevButton!.gameObject.SetActive(false);nextButton!.gameObject.SetActive(false);pageLabel!.gameObject.SetActive(false);
 }
 static void StudioSkyKeyboard(){int n=hybridSkyFocus;if(Press(0x25))n--;if(Press(0x27))n++;if(Press(0x26))n-=4;if(Press(0x28))n+=4;int previous=hybridSkyFocus;hybridSkyFocus=Math.Clamp(n,0,7);if(Press(0x0D)){SkySelect(hybridSkyFocus);Refresh();}else if(previous!=hybridSkyFocus)HybridWorldPaint();}
 static bool HybridWorldClick(float x,float y){
  if(!HybridGallery)return false;
  if(x>=824&&x<978&&y>=103&&y<137){skyPage=false;index=scroll=0;Refresh();return true;}
  if(x>=22&&x<978&&y>=154&&y<587){int col=(int)((x-22)/241),row=(int)((y-154)/223);if(col<4&&row<2&&(x-22)%241<230&&(y-154)%223<210){hybridSkyFocus=row*4+col;SkySelect(hybridSkyFocus);Refresh();}return true;}
  if(x>=22&&x<978&&y>=614&&y<648){hybridSkyAdvanced=true;index=scroll=0;Refresh();return true;}
  return x>=22&&x<978&&y>=94&&y<650;
 }
}
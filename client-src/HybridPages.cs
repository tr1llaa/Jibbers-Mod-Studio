using UnityEngine;
using UnityEngine.UI;
public sealed partial class MenuPlugin {
 static GameObject? uiMpRoot,uiMapRoot,uiGearRoot;
 static Text? uiMpState,uiMpName,uiMpCount,uiMpJoin,uiMpMap,uiMpNames,uiMpEmpty;
 static Image? uiMpJoinBg,uiMpCurrentTab,uiMpBrowserTab;
 static readonly Image[] uiMpFocus=new Image[5];
 static RawImage? uiMpArt,uiHeroArt;
 static bool uiMpTools;
 static readonly Image[] uiMapCards=new Image[9],uiGearCards=new Image[9];
 static readonly RawImage[] uiMapArt=new RawImage[9],uiGearArt=new RawImage[9];
 static readonly Text[] uiMapTitle=new Text[9],uiMapState=new Text[9],uiGearTitle=new Text[9],uiGearState=new Text[9];
 static readonly Image[] uiMapIcon=new Image[9],uiGearIcon=new Image[9];
 static bool UiMpDashboard=>tab==4&&!mpBrowsingSessions&&!uiMpTools;
 static bool UiMapGrid=>tab==1;
 static bool UiGearGrid=>tab==0&&!fittingModel||tab==3;
 static Image UiFocusButton(Transform parent,string text,float x,float y,float w,float h){var b=Box(parent,text,x,y,w,h,card);Label(b.transform,"Title",text,8,0,w-16,h,16,white,TextAnchor.MiddleCenter);return b;}
 static void UiCreatePages(){
  uiMpRoot=new GameObject("Multiplayer dashboard");uiMpRoot.transform.SetParent(panel!.transform,false);var t=uiMpRoot.transform;
  uiMpCurrentTab=Box(t,"Current session",22,98,184,38,accent);Label(uiMpCurrentTab.transform,"Title","Current session",0,0,184,38,16,white,TextAnchor.MiddleCenter);
  uiMpBrowserTab=Box(t,"Server browser",214,98,184,38,card);uiMpFocus[0]=uiMpBrowserTab;Label(uiMpBrowserTab.transform,"Title","Server browser",0,0,184,38,16,white,TextAnchor.MiddleCenter);

  var hero=Box(t,"Session card",22,150,610,218,uiPanel);
  uiMpArt=UiPicture(hero.transform,"Mountain art",0,0,610,218);Box(hero.transform,"Session tint",0,0,610,218,new Color(.035f,.055f,.09f,.72f));
  Label(hero.transform,"Eyebrow","CURRENT MOUNTAIN",18,14,570,24,13,uiSoft);
  uiMpMap=UiTitle(hero.transform,"Map","",18,46,570,55,35);
  uiMpState=Label(hero.transform,"Connection","",20,101,560,29,18,white);
  uiMpJoinBg=Box(hero.transform,"Join",20,158,264,42,accent);uiMpFocus[1]=uiMpJoinBg;uiMpJoin=Label(uiMpJoinBg.transform,"Title","Join current map",0,0,264,42,17,white,TextAnchor.MiddleCenter);
  Label(hero.transform,"Info","Select Server browser to find other mountains.",294,158,296,42,14,muted);
  var profile=Box(t,"Player profile",644,150,334,218,uiPanel);UiIcon(profile.transform,"users",18,16,30,uiSoft);UiTitle(profile.transform,"Title","Your profile",61,14,256,32,19);
  Label(profile.transform,"Name label","DISPLAY NAME",18,61,292,20,12,muted);
  uiMpName=UiTitle(profile.transform,"Name","",18,84,292,34,23);uiMpFocus[2]=UiFocusButton(profile.transform,"Edit name",18,158,298,42);
  var players=Box(t,"Players",22,380,610,250,uiPanel);UiIcon(players.transform,"users",18,14,25,uiSoft);UiTitle(players.transform,"Heading","Riders in your session",56,10,530,38,20);
  uiMpCount=UiTitle(players.transform,"Count","",20,55,560,66,42);uiMpEmpty=Label(players.transform,"Summary","",20,125,560,65,17,muted);uiMpFocus[3]=UiFocusButton(players.transform,"View riders / teleport",18,196,574,38);
  var opts=Box(t,"Preferences",644,380,334,250,uiPanel);UiTitle(opts.transform,"Heading","Session preferences",18,10,298,40,20);uiMpNames=Label(opts.transform,"Nameplates","",18,66,298,34,17,white);uiMpFocus[4]=UiFocusButton(opts.transform,"Toggle nameplates",18,105,298,38);Label(opts.transform,"Info","Public map-based sessions.\nCustom maps may require a restart.",18,157,298,66,15,muted);
  uiMapRoot=new GameObject("Map gallery");uiMapRoot.transform.SetParent(panel.transform,false);
  uiGearRoot=new GameObject("Gear gallery");uiGearRoot.transform.SetParent(panel.transform,false);
  for(int i=0;i<9;i++){
   var b=Box(uiMapRoot.transform,"Map card",22+(i%3)*321,154+(i/3)*164,310,153,card);uiMapCards[i]=b;
   var pic=Box(b.transform,"Thumbnail",7,7,296,96,bg);uiMapArt[i]=UiPicture(pic.transform,"Map artwork",0,0,296,96);uiMapIcon[i]=UiIcon(pic.transform,"mountain",128,28,40,uiSoft);
   uiMapTitle[i]=UiTitle(b.transform,"Title","",10,104,289,25,16);uiMapState[i]=Label(b.transform,"Status","",10,129,289,19,12,muted);
   var g=Box(uiGearRoot.transform,"Gear card",266+(i%3)*230,268+(i/3)*128,220,120,card);uiGearCards[i]=g;
   var gp=Box(g.transform,"Thumbnail",7,7,206,67,bg);uiGearArt[i]=UiPicture(gp.transform,"Gear artwork",0,0,206,67);uiGearIcon[i]=UiIcon(gp.transform,"shirt",87,17,33,uiSoft);
   uiGearTitle[i]=UiTitle(g.transform,"Title","",9,75,202,24,14);uiGearState[i]=Label(g.transform,"Status","",9,99,202,18,11,muted);
  }
  uiMpRoot.SetActive(false);uiMapRoot.SetActive(false);uiGearRoot.SetActive(false);
 }
 static void UiHideRows(bool hidePager){
  for(int i=0;i<9;i++)rowbg[i].gameObject.SetActive(false);
  if(hidePager){prevButton!.gameObject.SetActive(false);nextButton!.gameObject.SetActive(false);pageLabel!.gameObject.SetActive(false);scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);}
 }
 static void UiPaintPages(){
  bool mp=UiMpDashboard,map=UiMapGrid,gear=UiGearGrid;uiMpRoot!.SetActive(mp);uiMapRoot!.SetActive(map);uiGearRoot!.SetActive(gear);
  if(mp){string st;int count;lock(mpLock){st=mpStatus;count=mpPeers.Length;}bool active=mpTask!=null&&!mpTask.IsCompleted;
   uiMpMap!.text=currentMap;UiSetPicture(uiMpArt!,UiMapArt(currentMap));uiMpState!.text=st;uiMpState.color=st=="Connected"?green:white;uiMpJoin!.text=active?"Leave session":"Join current map";uiMpJoinBg!.color=active?card:accent;
   uiMpName!.text=mpEditingName?mpNameDraft+"_":MpPlayerName();uiMpCount!.text=count.ToString();uiMpEmpty!.text=count==0?"No other riders currently visible.":"Other riders are connected to this mountain.";uiMpNames!.text="Nameplates   "+(mpShowNames?"ON":"OFF");for(int i=0;i<5;i++)uiMpFocus[i].color=i==index?accent:i==1&&!active?new Color(.34f,.22f,.64f,1):card;UiHideRows(true);
  }
  if(map||gear){UiHideRows(false);scrollTrack!.gameObject.SetActive(false);scrollThumb!.gameObject.SetActive(false);
   for(int i=0;i<9;i++){int k=scroll+i;var b=map?uiMapCards[i]:uiGearCards[i];b.gameObject.SetActive(k<labels.Count);if(k>=labels.Count)continue;
    var title=map?uiMapTitle[i]:uiGearTitle[i];var state=map?uiMapState[i]:uiGearState[i];var art=map?uiMapArt[i]:uiGearArt[i];var icon=map?uiMapIcon[i]:uiGearIcon[i];
    b.color=k==index?new Color(.24f,.20f,.39f,1):card;title.text=labels[k];state.text=statuses[k].Length>0?statuses[k]:"Select";state.color=statuses[k].StartsWith("ACTIVE")?green:muted;
    string file=map?UiMapArt(labels[k]):tab==3?UiStoreArtFor(labels[k]):UiGearArtFor(labels[k]);UiSetPicture(art,file);icon.gameObject.SetActive(art.texture==null);
   }
  }
 }
 static string UiStoreArtFor(string label){var e=StoreItems(storeCategory).FirstOrDefault(x=>x.name==label);return e==null?"":"mod-"+e.id+".jpg";}
 static string UiGearArtFor(string label){
  var group=LocalItems(skinCategory).Where(e=>label.StartsWith(e.name,StringComparison.OrdinalIgnoreCase)||label.StartsWith(e.package,StringComparison.OrdinalIgnoreCase)&&e.package.Length>0).FirstOrDefault();
  if(group!=null)return "mod-"+group.id+".jpg";
  var family=LocalItems(skinCategory).GroupBy(FamilyKey).FirstOrDefault(g=>label.StartsWith(FamilyTitle(g),StringComparison.OrdinalIgnoreCase));
  return family==null?"":"mod-"+family.First().id+".jpg";
 }
 static bool UiPageClick(float x,float y){
  if(UiMpDashboard){
   if(x>=214&&x<398&&y>=98&&y<136){index=0;InvokeRow();return true;}

   if(y>=308&&y<350&&x>=42&&x<306){index=1;InvokeRow();return true;}

   if(y>=308&&y<350&&x>=662&&x<960){index=2;InvokeRow();return true;}
   if(y>=576&&y<614&&x>=40&&x<614){index=3;InvokeRow();return true;}
   if(y>=485&&y<523&&x>=662&&x<960){index=4;InvokeRow();return true;}
   return x>=22&&x<978&&y>=98&&y<650;
  }

  bool map=UiMapGrid,gear=UiGearGrid;if(map||gear){
   float left=map?22:266,top=map?154:268,stepX=map?321:230,stepY=map?164:128,w=map?310:220,h=map?153:120;
   if(x>=left&&x<left+3*stepX&&y>=top&&y<top+3*stepY){int c=(int)((x-left)/stepX),r=(int)((y-top)/stepY);int k=scroll+r*3+c;if((x-left)%stepX<w&&(y-top)%stepY<h&&k<labels.Count){index=k;InvokeRow();}return true;}
   if(x>=left&&x<950&&y>=top&&y<650)return true;
  }
  return false;
 }
}

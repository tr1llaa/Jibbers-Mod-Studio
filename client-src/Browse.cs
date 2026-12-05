using UnityEngine;
using UnityEngine.UI;
using System.Text.Json;
public sealed partial class MenuPlugin {
 static readonly string[] categoryNames={"All gear","Snowboards","Skis","Helmets & hats","Goggles","Tops","Pants","Gloves","Bindings","Poles","Boots","Accessories","Other gear","Maps"};
 static readonly string[] categorySlots={"","board","skis","helmet","goggles","top","pants","mittens","bindings","poles","boots","accessory","other","map"};
 static readonly string[][] aliases={new string[0],new[]{"board"},new[]{"skis"},new[]{"hat","hats","helmet","helmets","beanie","cap"},new[]{"glasses","goggles","visor"},new[]{"top","tops","hoodie","hoodies","jacket","jackets","shirt","sweater"},new[]{"pants","trousers","snowpants","snow pants"},new[]{"gloves","mittens","mitts"},new[]{"bindings","board bindings","ski bindings"},new[]{"poles"},new[]{"boots","board boots","ski boots"},new[]{"accessory","accessories","balaclava","backpack"},new string[0],new[]{"map"}};
 static int skinCategory=0,storeCategory=0,storeKind=0,ownership=0;
 static string skinSearch="",storeSearch="";
 static string Query {get=>tab==0?skinSearch:storeSearch;set{if(tab==0)skinSearch=value;else storeSearch=value;}}
 static bool IsBrowse=>tab==0||tab==3;
 static int Category=>tab==0?skinCategory:storeCategory;
 static Dictionary<string,JsonElement> installed=new();
 static Dictionary<string,Entry> session=new();
 static Color green=new(.35f,.83f,.64f,1),blue=new(.49f,.68f,1,1);
 static GameObject? browseRoot;
 static Image[] categoryBg=new Image[14],controlBg=new Image[5];
 static Text[] categoryTitle=new Text[14],categorySub=new Text[14],controlText=new Text[5],rowStatus=new Text[9];
 static Text? browseHeading,browseSummary;
 static Canvas? menuCanvas;
 static float uiScale=1;static int hybridScreenW=-1,hybridScreenH=-1;
 static List<string> statuses=new();
 static bool InstalledEnabled(string slot)=>installed.TryGetValue(slot,out var item)&&item.ValueKind==JsonValueKind.Object&&(!item.TryGetProperty("enabled",out var en)||en.ValueKind!=JsonValueKind.False);
 static string InstalledName(string slot)=>installed.TryGetValue(slot,out var o)&&o.ValueKind==JsonValueKind.Object&&o.TryGetProperty("name",out var n)?n.GetString()??"Default":"Default";
 static int InstalledId(string slot)=>installed.TryGetValue(slot,out var o)&&o.ValueKind==JsonValueKind.Object&&o.TryGetProperty("id",out var n)&&int.TryParse(n.ToString(),out var id)?id:0;
 static string ActiveName(string slot)=>slot=="accessory"&&rigidActive.Values.Any(x=>x.entry.slot==slot)?string.Join(", ",rigidActive.Values.Where(x=>x.entry.slot==slot).Select(x=>x.entry.name)):rigidActive.TryGetValue(slot,out var model)?model.entry.name:session.TryGetValue(slot,out var e)?e.name:InstalledEnabled(slot)?InstalledName(slot):"Default";
 static bool Active(Entry e)=>e.compatibility=="cloth-accessory"?wardrobeAccessoryChoice?.choice==e.choice:rigidActive.ContainsKey(e.slot)&&e.compatibility!="rigid"?false:e.compatibility=="cloth-model"||e.compatibility=="cloth-skin"?(session.TryGetValue(e.slot,out var cloth)?cloth.choice==e.choice:installed.TryGetValue(e.slot,out var record)&&record.TryGetProperty("cloth_choice",out var cc)&&cc.GetString()==e.choice):e.compatibility=="rigid"?rigidActive.TryGetValue(RigidKey(e),out var model)&&model.entry.geometry==e.geometry&&model.entry.path==e.path&&model.entry.name==e.name:e.kind=="skin"&&(session.TryGetValue(e.slot,out var s)?s.id==e.id&&s.path==e.path:InstalledEnabled(e.slot)&&InstalledId(e.slot)>0&&InstalledId(e.slot)==e.id&&(InstalledName(e.slot)==e.name||entries.Count(x=>x.kind=="skin"&&x.slot==e.slot&&x.id==e.id)==1));
 static bool Active(StoreEntry e)=>e.kind=="Map"?InstalledId("map")==e.id:categorySlots.Skip(1).Where(x=>x!="map").Any(slot=>session.TryGetValue(slot,out var s)?s.id==e.id:InstalledEnabled(slot)&&InstalledId(slot)==e.id);
 static string ActiveType(Entry e)=>session.ContainsKey(e.slot)?"SAVED":"INSTALLED";
 static bool TextMatch(string s)=>Query.Length==0||s.Contains(Query,StringComparison.OrdinalIgnoreCase);
 static bool CategoryMatch(StoreEntry e,int cat){
  if(e.kind=="Map")return cat==13;
  if(cat==13)return false;if(cat==0)return true;
  var tags=e.tags.Split(',').Select(x=>x.Trim().ToLowerInvariant()).ToHashSet();
  var hits=Enumerable.Range(1,11).Where(i=>aliases[i].Any(tags.Contains)).ToArray();
  if(hits.Length==0){
   if(tags.Contains("ski")||tags.Contains("snowboard"))hits=new[]{tags.Contains("snowboard")?1:2};
   else {var words=System.Text.RegularExpressions.Regex.Split(e.name.ToLowerInvariant(),"[^a-z]+").ToHashSet();hits=Enumerable.Range(1,11).Where(i=>aliases[i].Any(words.Contains)).ToArray();}
  }
  return cat==12?hits.Length==0:hits.Contains(cat);
 }
 static IEnumerable<Entry> LocalItems(int cat)=>entries.Where(e=>(e.kind=="skin"||e.kind=="model")&&(cat==0||e.slot==categorySlots[cat]));
 static IEnumerable<StoreEntry> StoreItems(int cat)=>online.Where(e=>CategoryMatch(e,cat)&&(cat==13||storeKind==0||e.kind==(storeKind==1?"Skin":"Model"))&&(ownership==0||e.downloaded==(ownership==1)));
 static void AddStatus(string label,string status,Action a){Add(label,a);statuses[^1]=status;}
 static string skinFamily="";
 static bool fittingModel;
 static string FamilyKey(Entry e){
   var parent=e.parent.Trim();
   if(Guid.TryParse(parent,out var id))return e.slot+"|"+id.ToString("D");
   // Stock slot aliases share a family, but distinct native cloth models do not.
   if(e.slot=="top")return e.slot+"|"+(parent.Length==0?"tshirt":parent.ToLowerInvariant());
   return e.slot+"|stock";
 }
 static string FamilyTitle(IEnumerable<Entry> family){
   var first=family.First();var model=family.FirstOrDefault(x=>x.kind=="model");
   if(model!=null)return model.package.Length>0?model.package:model.name;
   if(Guid.TryParse(first.parent,out _))return first.package.Length>0?first.package+" (model required)":"Model required";
   if(first.slot=="top")return first.parent.Equals("LongSleeve",StringComparison.OrdinalIgnoreCase)?"Long sleeve":first.parent.Equals("TShirt",StringComparison.OrdinalIgnoreCase)?"Stock T-shirt":"Stock top";
   int i=Array.IndexOf(categorySlots,first.slot);return "Stock "+(i>0?categoryNames[i].ToLowerInvariant():first.slot);
 }
 static void OpenFamily(string key){skinFamily=key;fittingModel=false;index=scroll=0;skinSearch="";searching=false;message="Choose a variant.";}
 static void BackFamily(){if(fittingModel){fittingModel=false;}else skinFamily="";index=scroll=0;skinSearch="";searching=false;}
 static bool FamilyActive(IEnumerable<Entry> group){
   var first=group.First();
   if(first.compatibility=="cloth-accessory")return wardrobeAccessoryChoice!=null&&FamilyKey(wardrobeAccessoryChoice)==FamilyKey(first);
   if(rigidActive.TryGetValue(RigidKey(first),out var current))return FamilyKey(current.entry)==FamilyKey(first);
   if((first.slot is "top" or "pants")&&first.parent.Length>0&&first.parent.Equals(WardrobeNativeParent(first.slot),StringComparison.OrdinalIgnoreCase))return true;
   return group.Any(Active);
 }
 static bool FamilyMatches(IEnumerable<Entry> group)=>TextMatch(FamilyTitle(group))||group.Any(e=>TextMatch(e.name+" "+e.slot+" "+e.package));
 static void AddSkinVariant(Entry e,string name){
   var item=e;
   string status=e.compatibility=="cloth-accessory"?(Active(e)?"ACTIVE / CLOTH":"LIVE ACCESSORY / DEV"):(e.compatibility=="cloth-model"||e.compatibility=="cloth-skin")?(Active(e)?"ACTIVE / CLOTH":SameNativeCloth(e)?"APPLY LIVE":e.kind=="model"&&string.Equals(WardrobeNativeParent(e.slot),e.parent,StringComparison.OrdinalIgnoreCase)?"MODEL EQUIPPED":(WardrobeNativeEnabled()?"LIVE MODEL / DEV":"EQUIP / RESTART")):e.compatibility=="rigid"?(Active(e)?"MODEL ACTIVE":"LIVE MODEL"):e.kind=="model"?"MODEL / UNSUPPORTED":e.compatibility!="live"&&e.compatibility!="cloth-skin"?"UNSUPPORTED":Active(e)?"ACTIVE / "+ActiveType(e):"APPLY SKIN";
   AddStatus(name,status,()=>{if(item.compatibility=="cloth-accessory"){WardrobeEquipAccessory(item);return;}if(item.compatibility=="rigid"){ApplyRigid(item);return;}if(item.compatibility=="cloth-model"||item.compatibility=="cloth-skin"){SelectNativeCloth(item);return;}if(item.compatibility!="live"&&item.compatibility!="cloth-skin"||item.kind=="model"){if(item.kind=="skin"&&item.id>0&&Guid.TryParse(item.parent,out _)&&item.reason.Contains("Parent model not available")){StartStoreJob("download",item.id);return;}message=item.reason;return;}if(Active(item)){message=item.name+" is already active.";return;}ApplySkin(item);});

 }
 static void BuildSkinRows(){foreach(var slot in new[]{"top","pants"})if(WardrobeHasNative(slot)&&(skinCategory==0||categorySlots[skinCategory]==slot))AddStatus("Restore starting "+slot+" geometry","LIVE RESET",()=>WardrobeReturnNative(null,slot));
   var groups=LocalItems(skinCategory).GroupBy(FamilyKey).OrderByDescending(FamilyActive).ThenBy(g=>FamilyTitle(g),StringComparer.OrdinalIgnoreCase).ToList();
   var current=groups.FirstOrDefault(g=>g.Key==skinFamily);
   if(current==null){skinFamily="";fittingModel=false;}
   if(current==null){
     foreach(var group in groups.Where(FamilyMatches)){
       var g=group;int variants=g.Count(x=>x.kind=="skin");
       string status=FamilyActive(g)?"ACTIVE  /  "+variants+" variants":variants==1?"1 variant  >":variants+" variants  >";
       if(!g.Any(x=>x.compatibility!="unsupported"))status="UNSUPPORTED  >";
       AddStatus(FamilyTitle(g)+(skinCategory==0?"  /  "+g.First().slot.ToUpperInvariant():""),status,()=>OpenFamily(g.Key));
     }
     if(!groups.Any(FamilyMatches))AddStatus("No matching model families","",()=>{skinSearch="";});
   }else{
     AddStatus(fittingModel?"<  Back to variants":"<  All "+categoryNames[skinCategory].ToLowerInvariant(),"BACK",BackFamily);
     if(fittingModel){
       BuildRigidFitRows(RigidKey(current.First()));return;
     }
     var model=current.FirstOrDefault(x=>x.kind=="model");
     if(model!=null){var mod=model;AddStatus("Equip "+FamilyTitle(current),model.compatibility=="unsupported"?"UNSUPPORTED":FamilyActive(current)?"MODEL EQUIPPED":"EQUIP MODEL",()=>{if(FamilyActive(current)){message="Choose a variant below.";return;}if(mod.compatibility=="rigid")ApplyRigid(mod);else if(mod.compatibility=="cloth-accessory")WardrobeEquipAccessory(mod);else if(mod.compatibility=="cloth-model")SelectNativeCloth(mod);else message=mod.reason;});}
     if(rigidActive.TryGetValue(RigidKey(current.First()),out var fit)&&FamilyKey(fit.entry)==current.Key){
       AddStatus("Adjust model fit","3D MOVE / ROTATE / SCALE",()=>{fittingModel=true;index=scroll=0;});
     }
     var variants=current.Where(x=>x.kind=="skin"&&TextMatch(x.name+" "+x.package)).OrderByDescending(Active).ThenBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ToList();
     foreach(var e in variants){
       string name=e.name;
       if(variants.Count(x=>string.Equals(x.name,e.name,StringComparison.OrdinalIgnoreCase))>1)name+=" / "+e.package;
       AddSkinVariant(e,name);
     }
     if(wardrobeAccessoryChoice!=null&&FamilyKey(wardrobeAccessoryChoice)==current.Key)AddStatus("Remove simulated accessory","LIVE RESET",WardrobeRemoveAccessory);
     if(rigidActive.TryGetValue(RigidKey(current.First()),out var activeFit)&&FamilyKey(activeFit.entry)==current.Key){
       var slot=RigidKey(current.First());AddStatus("Remove model","RESET",()=>ResetSavedCosmetic(slot));
     }
   }
  foreach(var slot in installed.Keys.Where(k=>k!="map"&&(skinCategory==0||k==categorySlots[skinCategory])).OrderBy(k=>k)){
    int id=InstalledId(slot);if(id<=0)continue;
    if(current!=null&&!current.Any(e=>e.slot==slot&&e.id==id))continue;
    if(slot=="top"&&installed[slot].TryGetProperty("cloth_parent",out _)){AddStatus("RESTORE STOCK TOP","RESTART",()=>MpGearRestart("cloth-reset",id,"top"));continue;}
    bool enabled=!installed[slot].TryGetProperty("enabled",out var en)||en.ValueKind!=JsonValueKind.False;
    var action=enabled?"deactivate":"reactivate";var key=slot;
    AddStatus((enabled?"DISABLE ":"ENABLE ")+slot.ToUpperInvariant()+" / "+InstalledName(slot),"RESTART",()=>MpGearRestart(action,id,key));
  }
 }
 static void BuildCategorizedStore(){
  var found=StoreItems(storeCategory).Where(e=>TextMatch(e.name+" "+e.tags+" "+e.id)).OrderByDescending(Active).ThenByDescending(e=>e.downloaded).ThenBy(e=>e.name,StringComparer.OrdinalIgnoreCase).ToList();
  foreach(var item in found){var e=item;AddStatus(e.name,Active(e)?"ACTIVE":e.downloaded?(e.kind=="Map"?"DOWNLOADED":"VIEW VARIANTS"):e.kind=="Model"?"GET MODEL":"DOWNLOAD",()=>{if(e.downloaded){if(e.kind=="Map"){message="Open Maps to select this mountain.";return;}skinCategory=storeCategory;skinFamily="";fittingModel=false;skinSearch="";var matches=LocalItems(skinCategory).Where(x=>x.id==e.id).Select(FamilyKey).Distinct().ToArray();if(matches.Length==1)skinFamily=matches[0];Tab(0);message="Select a downloaded skin variant; unsupported models show their reason.";return;}StartStoreJob("download",e.id);});}
  if(found.Count==0)AddStatus(online.Count==0?"Store empty — set key in launcher or refresh":"No matching mods","",()=>{});
 }
 static void SelectCategory(int cat){draggingScroll=false;if(tab==0){skinCategory=cat;skinFamily="";fittingModel=false;skinSearch="";}else storeCategory=cat;index=scroll=0;searching=false;message="Select an item.";Refresh();}
 static void BrowseAction(int i){
  if(i==0){searching=!searching;message=searching?"Type a search term. Enter or Esc to finish.":"Search applied.";}
  if(i==1){if(tab==0){if(skinFamily.Length>0&&!searching&&Query.Length==0)BackFamily();else{Query="";searching=false;}}else{storeKind=(storeKind+1)%3;}}
  if(i==2){if(tab==0){if(skinCategory==0)ResetSavedCosmetics();else ResetSavedCosmetic(categorySlots[skinCategory]);message="Cosmetic overrides reset.";}else ownership=(ownership+1)%3;}
  if(i==3){if(tab==0){LoadCatalog();message="Local library refreshed.";}else StartStoreJob("browse",0);}
  if(i==4){if(tab==0){storeCategory=skinCategory;Tab(3);return;}else StartStoreJob("configure-key",0);}
  index=scroll=0;Refresh();
 }
 static void CreateBrowser(){
  browseRoot=new GameObject("Gear browser");browseRoot.transform.SetParent(panel!.transform,false);
  var tr=browseRoot.transform;
  for(int i=0;i<14;i++){
   categoryBg[i]=Box(tr,"Category",18,151+i*37,228,34,card);
   categoryTitle[i]=Label(categoryBg[i].transform,"Name","",9,0,208,19,15,white);
   categorySub[i]=Label(categoryBg[i].transform,"Detail","",9,18,208,15,11,muted);
  }
  browseHeading=Label(tr,"Category heading","",266,149,706,34,25,white);
  browseSummary=Label(tr,"Category summary","",267,184,706,26,16,muted);
  float[] widths={236,108,111,112,115};float x=266;
  for(int i=0;i<5;i++){controlBg[i]=Box(tr,"Control",x,219,widths[i],38,card);controlText[i]=Label(controlBg[i].transform,"Control text","",5,0,widths[i]-10,38,15,white,TextAnchor.MiddleCenter);x+=widths[i]+5;}
 }
 static bool wardrobeLayoutWide;
 static void ScaleMenu(){
  bool wide=open&&tab==0;if(hybridScreenW==Screen.width&&hybridScreenH==Screen.height&&wardrobeLayoutWide==wide)return;wardrobeLayoutWide=wide;hybridScreenW=Screen.width;hybridScreenH=Screen.height;
  float width=wide?1592f:1220f;float scale=Math.Min(1.5f,Math.Min(Screen.width/(width+60),Screen.height/840f));panelX=220+(Screen.width/scale-width)/2;panelY=(Screen.height/scale-760)/2;if(hybridShell!=null)Position(hybridShell.GetComponent<RectTransform>(),panelX-220,panelY,1220,760);F3Reposition();
  if(menuCanvas!=null&&Math.Abs(scale-uiScale)>.001f){uiScale=scale;menuCanvas.scaleFactor=uiScale;}
 }
 static void LayoutBrowser(){
  bool show=IsBrowse;
  browseRoot!.SetActive(show);
  for(int i=0;i<9;i++){
   Position(rowbg[i].rectTransform,show?266:22,show?268+i*43:156+i*51,show?684:928,show?39:46);
   Position(rows[i].rectTransform,12,0,show?475:906,show?39:46);
   Position(rowStatus[i].rectTransform,show?489:720,0,show?183:224,show?39:46);
   rowStatus[i].gameObject.SetActive(show);
  }
  if(!show)return;
  int cat=Category;
  for(int i=0;i<14;i++){
   categoryBg[i].gameObject.SetActive(tab==3||i<13);
   categoryBg[i].color=i==cat?new Color(.29f,.24f,.55f,1):card;
   int count=tab==0?LocalItems(i).Select(FamilyKey).Distinct().Count():StoreItems(i).Count();
   categoryTitle[i].text=categoryNames[i]+"  "+count;
   categorySub[i].text=tab==0&&i>0&&(targets.ContainsKey(categorySlots[i])||LocalItems(i).Any(x=>x.compatibility=="rigid"))?"Active: "+ActiveName(categorySlots[i]):tab==0&&i>0?"No live binding":i==13?"Custom maps":i==0?(tab==0?"Model families":"Browse everything"):"";
   categorySub[i].color=tab==0&&i>0&&ActiveName(categorySlots[i])!="Default"?green:muted;
  }
  var family=tab==0&&skinFamily.Length>0?LocalItems(cat).Where(e=>FamilyKey(e)==skinFamily).ToList():new List<Entry>();
  browseHeading!.text=family.Count>0?FamilyTitle(family)+(fittingModel?" / Fit":""):categoryNames[cat];
  browseSummary!.text=tab==0?(cat==0?$"{session.Count+rigidActive.Count} saved/live overrides  |  {installed.Keys.Count(x=>x!="map")} installed gear slots":(targets.ContainsKey(categorySlots[cat])||LocalItems(cat).Any(x=>x.compatibility=="rigid"))?"Active: "+ActiveName(categorySlots[cat])+(rigidActive.ContainsKey(categorySlots[cat])?"  (local model preview)":session.ContainsKey(categorySlots[cat])?"  (autosaved)":"  (installed / default)"):"Live activation not supported for this category"):$"{StoreItems(cat).Count()} mods  |  {StoreItems(cat).Count(x=>x.downloaded)} downloaded";
  if(family.Count>0)browseSummary!.text=fittingModel?"Fine adjustment / saved per model":" "+categoryNames[cat]+"  /  "+family.Count(e=>e.kind=="skin")+" variants  |  Active: "+ActiveName(family[0].slot);
  controlText[0].text=(searching?"Type: ":"Search: ")+(Query==""?"All names":Query);
  controlText[1].text=tab==0?(skinFamily.Length>0&&Query.Length==0?"Back":"Clear search"):new[]{"All types","Skins","Models"}[storeKind];
  controlText[2].text=tab==0?"Reset skin":new[]{"All items","Downloaded","Available"}[ownership];
  controlText[3].text="Refresh";controlText[4].text=tab==0?"Open store":"Check key";
  controlBg[0].color=searching?accent:card;
 }
 static bool BrowseClick(float x,float y){
  if(!IsBrowse)return false;
  if(x>=18&&x<246&&y>=151&&y<151+(tab==0?13:14)*37){SelectCategory((int)((y-151)/37));return true;}
  if(y>=219&&y<257&&x>=266&&x<980){float[] widths={236,108,111,112,115};float pos=266;for(int i=0;i<5;i++){if(x>=pos&&x<pos+widths[i]){BrowseAction(i);return true;}pos+=widths[i]+5;}return true;}
  return false;
 }
}
